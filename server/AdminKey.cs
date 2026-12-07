using System.Security.Cryptography;
using System.Text;

sealed class AdminKey
{
    private readonly byte[]? hash;

    public AdminKey(string? configuredHash)
    {
        if (IsHexKey(configuredHash)) hash = Convert.FromHexString(configuredHash!);
    }

    public bool Enabled => hash is not null;

    public bool IsValid(string key) => hash is not null && IsHexKey(key)
        && CryptographicOperations.FixedTimeEquals(hash, SHA256.HashData(Encoding.ASCII.GetBytes(key)));

    private static bool IsHexKey(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);
}
