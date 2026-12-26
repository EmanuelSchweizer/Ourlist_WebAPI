namespace ShoppingList_WebAPI.DTOs.UserDTOs;

public static class PasswordRules
{
    // A special character is anything but a letter a-z or a digit, the same rule the app checks.
    public const string Pattern = @"^(?=.*[a-z])(?=.*[A-Z])(?=.*\d)(?=.*[^a-zA-Z0-9]).+$";
}
