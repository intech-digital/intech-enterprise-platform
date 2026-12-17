using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Org.BouncyCastle.Crypto.Generators;

namespace Intech.BuildingBlocks.Core;

public static class Passwords
{
    private static readonly PasswordHasher<CoreUser> Hasher = new(Options.Create(new PasswordHasherOptions { IterationCount = 210000 }));
    public static bool ValidNew(string? password) => password is not null && password.Length is >= 12 and <= 128 && Encoding.UTF8.GetByteCount(password) <= 512;
    public static string Hash(CoreUser user, string password) => Hasher.HashPassword(user, password);
    public static bool Verify(CoreUser user, string password, string stored, out bool rehash)
    {
        rehash = false;
        if (password is null || stored is null || stored.Length > 512 || Encoding.UTF8.GetByteCount(password) > 1024 || password.Length > 512) return false;
        if (stored.StartsWith("scrypt:", StringComparison.Ordinal))
        {
            if (!System.Text.RegularExpressions.Regex.IsMatch(stored, "^scrypt:[0-9a-f]{32}:[0-9a-f]{64}$")) return false;
            var parts = stored.Split(':');
            // Exact Node24 scrypt defaults: N=16384,r=8,p=1, 16-byte salt and 32-byte output.
            var output = SCrypt.Generate(Encoding.UTF8.GetBytes(password), Convert.FromHexString(parts[1]), 16384, 8, 1, 32);
            var ok = CryptographicOperations.FixedTimeEquals(output, Convert.FromHexString(parts[2]));
            CryptographicOperations.ZeroMemory(output); rehash = ok; return ok;
        }
        try
        {
            var encoded = Convert.FromBase64String(stored);
            // Bound work even if an untrusted/malformed modern hash reaches the verifier.
            if (encoded.Length < 13 || encoded[0] != 1 || System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(encoded.AsSpan(5, 4)) is < 10000 or > 1000000) return false;
            var result = Hasher.VerifyHashedPassword(user, stored, password);
            rehash = result == PasswordVerificationResult.SuccessRehashNeeded;
            return result != PasswordVerificationResult.Failed;
        }
        catch (FormatException) { return false; }
    }
}
