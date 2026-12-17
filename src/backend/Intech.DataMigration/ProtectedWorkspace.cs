using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.DataProtection;

namespace Intech.DataMigration;

public sealed class ProtectedWorkspace
{
    private readonly string root;
    private readonly IDataProtector protector;
    public string Root => root;
    public ProtectedWorkspace(string directory)
    {
        root = Path.GetFullPath(directory);
        // Production snapshots may never enter a repository, build output, or a link to one.
        for (var p = new DirectoryInfo(root); p != null; p = p.Parent)
        {
            if (p.Exists && (p.Attributes & FileAttributes.ReparsePoint) != 0) throw new MigrationFault("staging_link_denied");
            if (Directory.Exists(Path.Combine(p.FullName, ".git")) || p.Name is "artifacts" or "bin" or "obj" or "node_modules") throw new MigrationFault("staging_inside_repository_denied");
        }
        SecureDirectory(root); var keys = Path.Combine(root, "keyring"); SecureDirectory(keys);
        protector = DataProtectionProvider.Create(new DirectoryInfo(keys), b =>
        {
            b.SetApplicationName("Intech.Migration.v1"); if (OperatingSystem.IsWindows()) b.ProtectKeysWithDpapi();
        }).CreateProtector("restricted-snapshot-v1");
    }
    public static void SecureDirectory(string path)
    {
        var d = Directory.CreateDirectory(path);
        if ((d.Attributes & FileAttributes.ReparsePoint) != 0) throw new MigrationFault("staging_link_denied");
        if (OperatingSystem.IsWindows())
        {
            var sid = WindowsIdentity.GetCurrent().User ?? throw new MigrationFault("staging_owner_unavailable");
            var security = new DirectorySecurity(); security.SetAccessRuleProtection(true, false);
            foreach (var id in new[] { sid, new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null) })
                security.AddAccessRule(new FileSystemAccessRule(id, FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
            d.SetAccessControl(security);
        }
        else File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }
    public string NewSnapshot()
    {
        var id = Guid.NewGuid().ToString("N"); SecureDirectory(Path.Combine(root, id)); return id;
    }
    private string Location(string id, string artifact)
    {
        if (!Regex.IsMatch(id, "^[a-f0-9]{32}$") || !Regex.IsMatch(artifact, "^[a-z0-9_-]{1,64}\\.protected$")) throw new MigrationFault("staging_path_denied");
        var directory = Path.Combine(root, id); if (!Directory.Exists(directory) || (File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0) throw new MigrationFault("staging_snapshot_missing");
        var file = Path.Combine(directory, artifact); if (File.Exists(file) && (File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0) throw new MigrationFault("staging_link_denied"); return file;
    }
    public void Write(string id, string artifact, byte[] bytes)
    {
        if (bytes.Length > 128 * 1024 * 1024) throw new MigrationFault("staging_size_budget");
        using var f = new FileStream(Location(id, artifact), FileMode.CreateNew, FileAccess.Write, FileShare.None);
        var encrypted = protector.Protect(bytes); f.Write(encrypted); f.Flush(true);
    }
    public byte[] Read(string id, string artifact)
    {
        var file = Location(id, artifact); if (new FileInfo(file).Length > 140 * 1024 * 1024) throw new MigrationFault("staging_size_budget");
        try { return protector.Unprotect(File.ReadAllBytes(file)); } catch { throw new MigrationFault("staging_integrity_failed"); }
    }
    public string CipherChecksum(string id, string artifact) => SnapshotHash.Bytes(File.ReadAllBytes(Location(id, artifact)));
    public void WriteJson<T>(string id, string artifact, T value) => Write(id, artifact, JsonSerializer.SerializeToUtf8Bytes(value));
    public T ReadJson<T>(string id, string artifact) => JsonSerializer.Deserialize<T>(Read(id, artifact)) ?? throw new MigrationFault("staging_json_invalid");
    public byte[] SealRecord(byte[] bytes) => protector.Protect(bytes);
    public byte[] OpenRecord(byte[] bytes)
    {
        try { return protector.Unprotect(bytes); } catch { throw new MigrationFault("staging_integrity_failed"); }
    }
}
