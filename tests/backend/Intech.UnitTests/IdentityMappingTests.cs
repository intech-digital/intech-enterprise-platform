using System.Text;
using System.Text.Json.Nodes;
using Intech.DataMigration;
using Intech.BuildingBlocks.Core;
using Xunit;

namespace Intech.UnitTests;
public sealed class IdentityMappingTests
{
    [Fact]
    public void Twelve_stable_user_mappings_preserve_inactive_and_flag_ambiguities()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "business.synthetic.json")); var good = SnapshotValidator.Validate(bytes);
        Assert.True(good.Valid); Assert.Equal(12, good.IdentityMappings.Count); Assert.Equal(2, good.OrganizationMappings.Count);
        Assert.Equal(good.IdentityMappings, SnapshotValidator.Validate(bytes).IdentityMappings);
        Assert.Equal(CoreBootstrap.CompanyId("ISV"), good.OrganizationMappings.Single(m => m.SourcePath == "companies/ISV").TargetId);
        Assert.Equal(CoreBootstrap.CompanyId("INSTI"), good.OrganizationMappings.Single(m => m.SourcePath == "companies/INSTI").TargetId);
        var root = JsonNode.Parse(bytes)!; var members = root["docs"]!["cfg/staff"]!["members"]!.AsArray();
        members[1]!["active"] = false;
        var inactive = SnapshotValidator.Validate(Encoding.UTF8.GetBytes(root.ToJsonString())); Assert.False(inactive.IdentityMappings[1].Active); Assert.Equal(good.IdentityMappings[1].Id, inactive.IdentityMappings[1].Id);
        members[2]!["username"] = members[1]!["username"]!.GetValue<string>().ToUpperInvariant(); members[2]!["name"] = members[1]!["name"]!.GetValue<string>(); members[3]!["co"] = ""; members[4]!["bu"] = "INSTI|Wrong|BU"; members[5]!["role"] = "unknown"; members[6]!["co"] = "BGD"; members[7]!["username"] = "tên-giả";
        var bad = SnapshotValidator.Validate(Encoding.UTF8.GetBytes(root.ToJsonString()));
        foreach (var code in new[] { "duplicate_normalized_username", "ambiguous_display_name", "missing_company_scope", "invalid_unit_company_relationship", "invalid_role", "bgd_policy_unresolved", "unsupported_username_policy" }) Assert.Contains(code, bad.Issues);
    }
}
