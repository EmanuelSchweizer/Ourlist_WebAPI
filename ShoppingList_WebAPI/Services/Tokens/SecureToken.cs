using System.Security.Cryptography;
using System.Text;

namespace ShoppingList_WebAPI.Services.Tokens;

public static class SecureToken
{
    // Secret tokens are only stored hashed.
    public static string Hash(string token) =>
        Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
