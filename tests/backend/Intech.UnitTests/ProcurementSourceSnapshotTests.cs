using System.Security.Cryptography;
using System.Text.Json;
using Intech.BuildingBlocks.Core;
using Intech.DataMigration;
using Xunit;

namespace Intech.UnitTests;

public sealed class ProcurementSourceSnapshotTests
{
    [Fact]
    public async Task ReadOnlyCaptureReconcilesEncryptedBusinessDataWithoutReadingVerifiers()
    {
        var directory = Path.Combine(Path.GetTempPath(), "intech-procurement-source-" + Guid.NewGuid().ToString("N"));
        try
        {
            var source = new FakeRedis(false);
            var vault = new ProtectedWorkspace(directory);
            var receipt = await ProcurementSourceSnapshot.Capture(source, vault);
            Assert.Equal(3, receipt.ActiveDocuments);
            Assert.Equal(1, receipt.ExcludedVerifiers);
            Assert.Equal(5, receipt.ChangeIndexEntries);
            Assert.Equal(new ProcurementSourceSnapshot.IdentityCoverage(1, 1, 0, 0, 0, 0, 0), receipt.Identity);
            Assert.Equal(receipt, ProcurementSourceSnapshot.Reconcile(vault, receipt.SnapshotId).Receipt);
            var groups = ProcurementSourceSnapshot.Reconcile(vault, receipt.SnapshotId).Records;
            Assert.Contains(groups, item => item is { Collection: "projects", Status: "project_mapped", Count: 1 });
            Assert.Contains(groups, item => item is { Collection: "cfg", Status: "identity_mapping_required", Count: 1 });
            Assert.DoesNotContain(source.ReadFields, field => field.StartsWith("auth/", StringComparison.Ordinal));
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public async Task AChangedSourceDoesNotPublishASnapshot()
    {
        var directory = Path.Combine(Path.GetTempPath(), "intech-procurement-source-" + Guid.NewGuid().ToString("N"));
        try
        {
            var vault = new ProtectedWorkspace(directory);
            var fault = await Assert.ThrowsAsync<MigrationFault>(() => ProcurementSourceSnapshot.Capture(new FakeRedis(true), vault));
            Assert.Equal("procurement_source_changed", fault.Code);
            Assert.Equal("keyring", Path.GetFileName(Assert.Single(Directory.EnumerateDirectories(directory))));
        }
        finally { Directory.Delete(directory, true); }
    }

    [Theory]
    [InlineData("kmh:", "HSET", "kmh:docs", "projects/synthetic")]
    [InlineData("kmh:", "HMGET", "kmh:docs", "auth/member")]
    [InlineData("kmh:", "HMGET", "qlkd:docs", "projects/synthetic")]
    [InlineData("qlkd:", "HKEYS", "qlkd:docs", "")]
    public void CommandPolicyRejectsWritesCredentialsAndOtherNamespaces(string prefix, string command, string key, string argument)
    {
        string[] request = argument.Length != 0 ? [command, key, argument] : [command, key];
        Assert.Equal("redis_command_denied",
            Assert.Throws<MigrationFault>(() => ProcurementSourceSnapshot.DemandCommand(request, prefix)).Code);
    }

    [Fact]
    public void IdentityCaptureAllowsOnlyApprovedVerifiersAndRevisionChecks()
    {
        string[] allowed = ["auth/member"];
        ProcurementSourceSnapshot.DemandIdentityCommand(["HMGET", "kmh:docs", "auth/member"], "kmh:", allowed);
        ProcurementSourceSnapshot.DemandIdentityCommand(["GET", "kmh:rev"], "kmh:", allowed);
        Assert.Throws<MigrationFault>(() => ProcurementSourceSnapshot.DemandIdentityCommand(["HKEYS", "kmh:docs"], "kmh:", allowed));
        Assert.Throws<MigrationFault>(() => ProcurementSourceSnapshot.DemandIdentityCommand(["HMGET", "kmh:docs", "auth/member", "auth/other"], "kmh:", allowed));
        Assert.Throws<MigrationFault>(() => ProcurementSourceSnapshot.DemandIdentityCommand(["HMGET", "kmh:docs", "projects/test"], "kmh:", allowed));
        Assert.Throws<MigrationFault>(() => ProcurementSourceSnapshot.DemandIdentityCommand(["HSET", "kmh:docs", "auth/member"], "kmh:", allowed));
        Assert.Throws<MigrationFault>(() => ProcurementSourceSnapshot.DemandIdentityCommand(["HMGET", "qlkd:docs", "auth/member"], "qlkd:", allowed));
    }

    [Fact]
    public void UatPreviewUsesConfiguredLegacyCompanyAndProjectPrefixes()
    {
        var snapshot = """
            {"app":"kiem-soat-mua-hang","version":1,"exportedAt":"2026-12-26T02:35:00Z","docs":{
              "cfg/org":{"companies":{"LAB2":{"label":"Lab Synthetic"}}},
              "projects/assigned":{"code":"P1","name":"Assigned","co":"LAB2"},
              "projects/prefix":{"code":"LAB2.P2","name":"Prefix"},
              "projects/orphan":{"code":"P3","name":"Unassigned"}
            }}
            """u8.ToArray();
        var result = ProcurementLegacyImport.PreviewUat(snapshot);
        Assert.True(result.Preview);
        Assert.Equal(2, result.Records.Count(row => row is { Collection: "projects", Status: "project_mapped", TargetId: not null }));
        Assert.Single(result.Records, row => row is { Collection: "projects", Status: "organization_mapping_required", TargetId: null });
    }

    [Fact]
    public void LegacyVerifierWorksWithExistingCoreHasherAndRequestsUpgrade()
    {
        const string password = "Kiểm thử tổng hợp 9!";
        var salt = RandomNumberGenerator.GetBytes(16);
        var digest = Rfc2898DeriveBytes.Pbkdf2(password, salt, 150000, HashAlgorithmName.SHA256, 32);
        var verifier = JsonSerializer.SerializeToElement(new
        {
            salt = Convert.ToBase64String(salt), hash = Convert.ToBase64String(digest), iter = 150000, mustChange = true
        });
        var credential = Assert.IsType<ProcurementLegacyCredential.CredentialHash>(ProcurementLegacyCredential.ConvertVerifier(verifier));
        Assert.True(credential.MustChangePassword);
        Assert.True(Passwords.Verify(new CoreUser(), password, credential.Hash, out var rehash));
        Assert.True(rehash);
        Assert.False(Passwords.Verify(new CoreUser(), password + "x", credential.Hash, out _));
    }

    private sealed class FakeRedis(bool changed) : IReadOnlyRedis
    {
        private int revisionReads;
        public List<string> ReadFields { get; } = [];

        public Task<JsonElement> Read(string[] command, CancellationToken ct = default)
        {
            ProcurementSourceSnapshot.DemandCommand(command, "kmh:");
            object result = command switch
            {
                ["GET", "kmh:rev"] => changed && ++revisionReads > 1 ? "3" : "2",
                ["GET", "kmh:epoch"] => "1",
                ["HLEN", "kmh:docs"] => 3,
                ["ZCARD", "kmh:chg"] => 5,
                ["HKEYS", "kmh:docs"] => new[] { "projects/test", "cfg/staff", "auth/member" },
                ["HMGET", "kmh:docs", .. var fields] => fields.Select(field => ReadDocument(field)).ToArray(),
                _ => throw new InvalidOperationException()
            };
            return Task.FromResult(JsonSerializer.SerializeToElement(result));
        }

        private string ReadDocument(string field)
        {
            ReadFields.Add(field);
            return field switch
            {
                "projects/test" => """{"code":"ISV.TEST","name":"Synthetic","co":"ISV"}""",
                "cfg/staff" => """{"members":[{"key":"member","username":"synthetic"}]}""",
                _ => throw new InvalidOperationException()
            };
        }
    }
}
