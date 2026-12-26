namespace ShoppingList_WebAPI.DTOs.SharedListDTOs;

public class InviteLinkResponse
{
    public required string Token { get; set; }
    public required DateTime ExpiresAt { get; set; }
}
