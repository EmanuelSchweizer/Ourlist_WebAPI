using System.ComponentModel.DataAnnotations;

namespace ShoppingList_WebAPI.DTOs.UserDTOs;

public class UpdateUserPasswordRequest
{
    [Required(ErrorMessage = "New password is required")]
    [StringLength(100, MinimumLength = 8, ErrorMessage = "Password must be 8-100 characters")]
    [RegularExpression(
        PasswordRules.Pattern,
        ErrorMessage = "Password must contain at least one uppercase letter, one lowercase letter, one digit, and one special character")]
    public required string NewPassword { get; set; }
}