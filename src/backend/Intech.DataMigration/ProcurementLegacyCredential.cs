using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Cryptography.KeyDerivation;

namespace Intech.DataMigration;

public static class ProcurementLegacyCredential
{
    public sealed class CredentialHash(string hash, bool mustChangePassword)
    {
        public string Hash { get; } = hash;
        public bool MustChangePassword { get; } = mustChangePassword;
    }

    // Wrap the original PBKDF2-SHA256 salt and verifier in ASP.NET Identity V3 format.
    // Core verifies the submitted password and upgrades the hash through its existing login flow.
    public static CredentialHash? ConvertVerifier(JsonElement document)
    {
        var rounds = ProcurementLegacyFormat.Field(document, "iter");
        var mustChange = ProcurementLegacyFormat.Field(document, "mustChange");
        if (mustChange.ValueKind is not (JsonValueKind.True or JsonValueKind.False or JsonValueKind.Undefined)) return null;
        var iterations = rounds.ValueKind == JsonValueKind.Undefined ? 150000 : ProcurementLegacyFormat.Integer(document, "iter");
        if (iterations is not (>= 10000 and <= 1000000)) return null;
        var salt = ProcurementLegacyFormat.Text(document, "salt", 24);
        var hash = ProcurementLegacyFormat.Text(document, "hash", 44);
        if (salt is null || hash is null) return null;

        Span<byte> encoded = stackalloc byte[61];
        try
        {
            if (!Convert.TryFromBase64String(salt, encoded[13..29], out var saltBytes) || saltBytes != 16 ||
                !Convert.TryFromBase64String(hash, encoded[29..], out var hashBytes) || hashBytes != 32) return null;
            encoded[0] = 1;
            BinaryPrimitives.WriteUInt32BigEndian(encoded[1..5], (uint)KeyDerivationPrf.HMACSHA256);
            BinaryPrimitives.WriteUInt32BigEndian(encoded[5..9], (uint)iterations.Value);
            BinaryPrimitives.WriteUInt32BigEndian(encoded[9..13], (uint)saltBytes);
            return new CredentialHash(Convert.ToBase64String(encoded), mustChange.ValueKind == JsonValueKind.True);
        }
        finally { CryptographicOperations.ZeroMemory(encoded); }
    }
}
