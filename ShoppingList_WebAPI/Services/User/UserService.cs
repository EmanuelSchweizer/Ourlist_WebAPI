using Microsoft.EntityFrameworkCore;
using ShoppingList_WebAPI.Data;
using ShoppingList_WebAPI.DTOs.UserDTOs;
using ShoppingList_WebAPI.Models;
using ShoppingList_WebAPI.DTOs.RefreshTokenDTOs;
using ShoppingList_WebAPI.Services.Demo;
using ShoppingList_WebAPI.Services.Tokens;

namespace ShoppingList_WebAPI.Services;

public class UserService(
    AppDbContext context,
    ITokenService tokenService,
    IUserRemovalService userRemoval,
    IDemoService demoService,
    ISystemUserProvider systemUserProvider) : IUserService
{
    public async Task<SignInUserResponse> SignUpAsync(SignUpUserRequest req, CancellationToken ct)
    {
        var user = await context.Users.FirstOrDefaultAsync(x => x.Email == req.Email, ct);
        
        if(user != null)
            throw new InvalidOperationException("User with the same email already exists");
        
        var role = await context.Roles.FirstOrDefaultAsync(x => x.Name == "user", ct);
        
        if(role == null)
            throw new KeyNotFoundException("Role not found");
        
        var newUser = new User
        {
            Name = req.Name,
            Email = req.Email,
            Password = BCrypt.Net.BCrypt.HashPassword(req.Password),
            RoleId = role.Id,
        };
        context.Users.Add(newUser);
        await context.SaveChangesAsync(ct);
        
        newUser.Role = role;
        return await tokenService.CreateSignInResponseAsync(newUser, ct);
    }

    public async Task<SignInUserResponse> SignInAsync(SignInUserRequest req, CancellationToken ct)
    {
        var user = await context.Users
            .Include(x => x.Role)
            .FirstOrDefaultAsync(x => x.Email == req.Email, ct);

        // Placeholder and demo users have no valid hash, so they must be rejected before Verify.
        if (user == null || IsPlaceholderEmail(user.Email) || IsDemoUser(user) ||
            !BCrypt.Net.BCrypt.Verify(req.Password, user.Password))
            throw new UnauthorizedAccessException("Invalid credentials");
        
        return await tokenService.CreateSignInResponseAsync(user, ct);
    }
    
    public async Task<SignInUserResponse> ResolveOrCreateUserAsync(ResolveUserRequest req, CancellationToken ct)
    {
        if (IsPlaceholderEmail(req.Email))
            throw new UnauthorizedAccessException("Invalid credentials");

        var user = await context.Users.Include(x => x.Role).FirstOrDefaultAsync(x => x.Email == req.Email, ct);

        if (user != null && IsDemoUser(user))
            throw new UnauthorizedAccessException("Invalid credentials");

        if (user == null)
        {
            var role = await context.Roles.FirstOrDefaultAsync(x => x.Name == "user", ct);
            if (role == null)
                throw new KeyNotFoundException("Role not found");

            user = new User
            {
                Name = req.Name,
                Email = req.Email,
                // OAuth-only account: random hash
                Password = BCrypt.Net.BCrypt.HashPassword(Guid.NewGuid().ToString()),
                RoleId = role.Id
            };

            context.Users.Add(user);
            await context.SaveChangesAsync(ct);
            user.Role = role;
        }

        return await tokenService.CreateSignInResponseAsync(user, ct);
    }
    
    public async Task<UserResponse> UpdateUserAsync(int adminUserId, int userId, UpdateUserRequest req, CancellationToken ct)
    {
        EnsureNotPlaceholder(userId);

        var user = await context.Users.Include(x => x.Role).FirstOrDefaultAsync(x => x.Id == userId, ct);
    
        if (user == null)
            throw new KeyNotFoundException("User not found");

        var emailTaken = await context.Users.AnyAsync(x => x.Email == req.Email && x.Id != userId, ct);
        if (emailTaken)
            throw new InvalidOperationException("Email is already in use");

        var role = await context.Roles.FirstOrDefaultAsync(x => x.Id == req.RoleId, ct);
        if (role is null)
            throw new KeyNotFoundException("Role not found");
        
        if(userId == adminUserId && role.Id != user.RoleId)
            throw new InvalidOperationException("Admin user can not change his own role");
    
        user.Name = req.Name;
        user.Email = req.Email;
        user.RoleId = req.RoleId;
        user.Role = role;
    
        await context.SaveChangesAsync(ct);
        
        return new UserResponse
        {
            Id = user.Id,
            Name = user.Name,
            Email = user.Email,
            RoleId = user.RoleId,
            RoleName = user.Role.Name
        };
    }

    public async Task UpdatePasswordAsync(int userId, UpdateUserPasswordRequest req, CancellationToken ct)
    {
        EnsureNotPlaceholder(userId);

        var user = await context.Users.FirstOrDefaultAsync(x => x.Id == userId, ct);
        if (user == null)
            throw new KeyNotFoundException("User not found");

        user.Password = BCrypt.Net.BCrypt.HashPassword(req.NewPassword);
        await context.SaveChangesAsync(ct);
        
        await RevokeAllRefreshTokensAsync(userId, ct);
    }

    public async Task DeleteUserAsync(int adminUserId, int userId, CancellationToken ct)
    {
        if (userId == adminUserId)
            throw new InvalidOperationException("Admin user can't delete his own user");

        EnsureNotPlaceholderDeletion(userId);

        await FindUserAsync(userId, ct);
        await userRemoval.RemoveAsync([userId], ct);
    }

    public async Task DeleteOwnAccountAsync(int userId, CancellationToken ct)
    {
        EnsureNotPlaceholderDeletion(userId);

        var user = await FindUserAsync(userId, ct);
        if (user.Role.Name is "admin" or "demoAdmin")
            throw new InvalidOperationException("Admin accounts can't be deleted");

        await userRemoval.RemoveAsync([userId], ct);
    }

    public async Task<RefreshTokenResponse> RefreshTokenAsync(RefreshTokenRequest req, CancellationToken ct)
    {
        var tokenHash = tokenService.HashRefreshToken(req.RefreshToken);
        
        var existingToken = await context.RefreshTokens
            .Include(x => x.User)
            .ThenInclude(x => x.Role)
            .FirstOrDefaultAsync(x => x.TokenHash == tokenHash, ct);
        
        if (existingToken == null)
            throw new UnauthorizedAccessException("Invalid refresh token");

        if (existingToken.RevokedAt != null)
        {
            //already used Token => suspicion of theft
            //revoke all of the user's tokens
            
            await RevokeAllRefreshTokensAsync(existingToken.UserId, ct);
            throw new UnauthorizedAccessException("Invalid refresh token");
        }

        if (existingToken.ExpiresAt <= DateTime.UtcNow)
            throw new UnauthorizedAccessException("Refresh token is expired");
        
        
        // revoke old token & create new token
        existingToken.RevokedAt = DateTime.UtcNow;
        
        var newRefreshToken = await tokenService.CreateRefreshTokenAsync(existingToken.User, ct);
        var newAcessToken = tokenService.CreateAccessToken(existingToken.User);

        return new RefreshTokenResponse
        {
            Token = newAcessToken,
            RefreshToken = newRefreshToken
        };
    }
    
    public async Task LogoutAsync(RefreshTokenRequest req, CancellationToken ct)
    {
        var tokenHash = tokenService.HashRefreshToken(req.RefreshToken);

        var token = await context.RefreshTokens
            .Include(x => x.User)
            .FirstOrDefaultAsync(x => x.TokenHash == tokenHash, ct);

        if (token == null)
            return;

        if (token.User.DemoSessionId is { } demoSessionId)
        {
            await demoService.DeleteSessionAsync(demoSessionId, ct);
            return;
        }

        token.RevokedAt = DateTime.UtcNow;
        await context.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<UserResponse>> GetAllUsersAsync(CancellationToken ct)
    {
        var users = await context.Users
            .Include(x => x.Role)
            .Select(x => new UserResponse
            {
                Id = x.Id,
                Name = x.Name,
                Email = x.Email,
                RoleId = x.RoleId,
                RoleName = x.Role.Name
            })
            .ToListAsync(ct);

        return users;
    }

    //HELPERS
    
    private static bool IsPlaceholderEmail(string email) => email == SeedData.DeletedUserEmail;

    private static bool IsDemoUser(User user) => user.DemoSessionId != null;

    private void EnsureNotPlaceholder(int userId)
    {
        if (userId == systemUserProvider.DeletedUserId)
            throw new InvalidOperationException("Cannot change the system placeholder user");
    }

    private void EnsureNotPlaceholderDeletion(int userId)
    {
        if (userId == systemUserProvider.DeletedUserId)
            throw new InvalidOperationException("Cannot delete the system placeholder user");
    }

    private async Task<User> FindUserAsync(int userId, CancellationToken ct)
    {
        var user = await context.Users.Include(x => x.Role).FirstOrDefaultAsync(x => x.Id == userId, ct);

        return user ?? throw new KeyNotFoundException("User not found");
    }

        private async Task RevokeAllRefreshTokensAsync(int userId, CancellationToken ct)
    {
        var tokens = await context.RefreshTokens
            .Where(x => x.UserId == userId && x.RevokedAt == null)
            .ToListAsync(ct);

        foreach (var t in tokens)
            t.RevokedAt = DateTime.UtcNow;

        await context.SaveChangesAsync(ct);
    }
}