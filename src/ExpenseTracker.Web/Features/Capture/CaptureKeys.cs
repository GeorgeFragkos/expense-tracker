using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace ExpenseTracker.Web.Features.Capture;

/// <summary>Creates and checks shortcut keys.</summary>
public static class CaptureKeys
{
    /// <summary>Creates a key that cannot be guessed.</summary>
    public static string Create() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));

    /// <summary>A plain hash is enough here, because the key is long and random, unlike a password.</summary>
    public static string Hash(string key) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)));

    /// <summary>Compares in constant time, so the response time reveals nothing about the key.</summary>
    public static bool Matches(string key, string hash) =>
        CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Hash(key)), Encoding.ASCII.GetBytes(hash));
}
