using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.IdentityModel.Tokens;
using ShoppingList_WebAPI.Data;
using ShoppingList_WebAPI.DTOs.UserDTOs;
using ShoppingList_WebAPI.Models;

namespace ShoppingList_WebAPI.Services.Tokens;

public class TokenService(AppDbContext context, IConfiguration config) : ITokenService
{
    public async Task<SignInUserResponse> CreateSignInResponseAsync(User user, CancellationToken ct)
    {
        var token = CreateAccessToken(user);
        var refreshToken = await CreateRefreshTokenAsync(user, ct);

        return new SignInUserResponse
        {
            User = new UserResponse
            {
                Id = user.Id,
                Name = user.Name,
                Email = user.Email,
                RoleId = user.RoleId,
                RoleName = user.Role.Name
            },
            Token = token,
            RefreshToken = refreshToken,
            DemoExpiresAt = user.DemoExpiresAt
        };
    }

    public string CreateAccessToken(User user)
    {
        var tokenHandler = new JwtSecurityTokenHandler();
        var secret = config["Jwt:Secret"];
        if (string.IsNullOrEmpty(secret))
            throw new InvalidOperationException("JWT Secret not configured");

        var key = Encoding.ASCII.GetBytes(secret);

        var tokenDescriptor = new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
                new Claim(ClaimTypes.Email, user.Email),
                new Claim(ClaimTypes.Role, user.Role.Name),
                new Claim(ClaimTypes.Name, user.Name)
            }),
            Expires = CapToDemoLifetime(user, DateTime.UtcNow.AddMinutes(15)),
            Issuer = config["Jwt:Issuer"],
            Audience = config["Jwt:Audience"],
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(key),
                SecurityAlgorithms.HmacSha256Signature)
        };

        var token = tokenHandler.CreateToken(tokenDescriptor);
        return tokenHandler.WriteToken(token);
    }

    public async Task<string> CreateRefreshTokenAsync(User user, CancellationToken ct)
    {
        var refreshToken = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));

        context.RefreshTokens.Add(new RefreshToken
        {
            UserId = user.Id,
            TokenHash = HashRefreshToken(refreshToken),
            ExpiresAt = user.DemoExpiresAt ?? DateTime.UtcNow.AddDays(30),
            CreatedAt = DateTime.UtcNow
        });

        await context.SaveChangesAsync(ct);

        return refreshToken;
    }

    private static DateTime CapToDemoLifetime(User user, DateTime expiry) =>
        user.DemoExpiresAt < expiry ? user.DemoExpiresAt.Value : expiry;

    public string HashRefreshToken(string refreshToken)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(refreshToken));
        return Convert.ToBase64String(hash);
    }
}
