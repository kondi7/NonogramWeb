using System.Security.Cryptography;
using System.Text;

namespace NonogramWeb.Services;

public static class PasswordHasher
{
    public static string Hash(string password, string salt)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(salt + ":" + password);
        byte[] hash = SHA256.HashData(bytes);
        return Convert.ToHexString(hash);
    }
}
