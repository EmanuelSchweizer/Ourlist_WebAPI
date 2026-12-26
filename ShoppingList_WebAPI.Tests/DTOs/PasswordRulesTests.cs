using System.ComponentModel.DataAnnotations;
using ShoppingList_WebAPI.DTOs.UserDTOs;

namespace ShoppingList_WebAPI.Tests.DTOs;

public class PasswordRulesTests
{
    [Theory]
    [InlineData("tavmo1-dexpu-rudKip.B")]
    [InlineData("Passwort1-")]
    [InlineData("Passwort1_")]
    [InlineData("Passwort1#")]
    [InlineData("Passwort 1")]
    [InlineData("Passwört1!")]
    public void Passwords_WithAnySpecialCharacter_AreAccepted(string password)
    {
        Assert.Empty(ValidateSignUp(password));
        Assert.Empty(ValidatePasswordChange(password));
    }

    [Theory]
    [InlineData("passwort1-")]
    [InlineData("PASSWORT1-")]
    [InlineData("Passwort--")]
    [InlineData("Passwort12")]
    [InlineData("Pa1-")]
    public void Passwords_MissingARequirement_AreRejected(string password)
    {
        Assert.NotEmpty(ValidateSignUp(password));
        Assert.NotEmpty(ValidatePasswordChange(password));
    }

    private static List<ValidationResult> ValidateSignUp(string password) =>
        Validate(new SignUpUserRequest { Name = "Test", Email = "test@example.com", Password = password });

    private static List<ValidationResult> ValidatePasswordChange(string password) =>
        Validate(new UpdateUserPasswordRequest { NewPassword = password });

    private static List<ValidationResult> Validate(object request)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(request, new ValidationContext(request), results, validateAllProperties: true);
        return results;
    }
}
