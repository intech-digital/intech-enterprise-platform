using System.Text.Json;
using Intech.BuildingBlocks.Core;
using Xunit;

namespace Intech.UnitTests;

public sealed class CoreSecurityTests
{
    [Theory]
    [InlineData(0)][InlineData(1)][InlineData(2)][InlineData(3)]
    public void Node_scrypt_vectors_match_and_rehash_to_established_hasher(int index)
    {
        var vectors = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "scrypt.synthetic.json")));
        var v = vectors.RootElement[index]; var u = new CoreUser(); var password = v.GetProperty("password").GetString()!;
        if (index is 1 or 3) Assert.Contains(password, c => c > 127);
        Assert.True(Passwords.Verify(u, password, v.GetProperty("hash").GetString()!, out var rehash)); Assert.True(rehash);
        Assert.False(Passwords.Verify(u, password + "wrong", v.GetProperty("hash").GetString()!, out _));
        var modern = Passwords.Hash(u, password); Assert.True(Passwords.Verify(u, password, modern, out rehash)); Assert.False(rehash);
    }
    [Fact]
    public void Malformed_and_expensive_legacy_inputs_are_rejected()
    {
        var u = new CoreUser();
        foreach (var bad in new[] { "scrypt:", "scrypt:zz:aa", "scrypt:" + new string('a', 2048), "scrypt:16384:8:1:bad", "not-base64" })
            Assert.False(Passwords.Verify(u, "synthetic", bad, out _));
        Assert.False(Passwords.Verify(u, new string('x', 2048), "scrypt:invalid", out _));
        var expensive = new byte[61]; expensive[0] = 1; System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(expensive.AsSpan(5, 4), int.MaxValue);
        Assert.False(Passwords.Verify(u, "synthetic", Convert.ToBase64String(expensive), out _));
    }
    [Theory]
    [InlineData("director")][InlineData("admin")][InlineData("manager")][InlineData("sale")][InlineData("viewer")]
    public void Roles_scope_BU_ownership_and_stable_IDs(string role)
    {
        var company = Guid.NewGuid(); var bu = Guid.NewGuid(); var u = new CoreUser { Role = role, DisplayName = "BGD" };
        Membership[] grant = [new() { UserId = u.Id, CompanyId = company, BusinessUnitId = bu }];
        Assert.True(CorePolicy.InScope(u, grant, company, bu));
        Assert.Equal(role == "director", CorePolicy.InScope(u, grant, Guid.NewGuid(), bu));
        Assert.Equal(role == "director", CorePolicy.InScope(u, grant, company, Guid.NewGuid()));
        Assert.False(CorePolicy.InScope(u, grant, Guid.Empty, null));
        Assert.Equal(role == "director", CorePolicy.InScope(u, [], company, bu));
        Assert.Equal(role != "viewer", CorePolicy.CanResource(u, grant, company, bu, u.Id, true));
        Assert.Equal(role is not ("viewer" or "sale"), CorePolicy.CanResource(u, grant, company, bu, Guid.NewGuid(), true));
        var sameName = new CoreUser { Role = "sale", DisplayName = u.DisplayName };
        Assert.False(CorePolicy.CanResource(sameName, [new() { UserId = sameName.Id, CompanyId = company }], company, bu, u.Id, true));
        Assert.False(CorePolicy.CanManage(u, u));
        Assert.Equal(role == "director", CorePolicy.CanManage(u, new CoreUser { Role = "director" }));
    }
}
