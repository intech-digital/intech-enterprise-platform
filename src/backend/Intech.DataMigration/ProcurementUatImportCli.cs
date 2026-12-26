using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using Intech.BuildingBlocks;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace Intech.DataMigration;

internal static class ProcurementUatImportCli
{
    internal static async Task<int> Run(string[] args)
    {
        byte[]? snapshot = null;
        try
        {
            if (args[0] is "--procurement-uat-preview" or "--procurement-uat-package" or "--procurement-uat-identity-package")
            {
                var vault = new ProtectedWorkspace(args[1]);
                var receipt = ProcurementSourceSnapshot.Reconcile(vault, args[2]).Receipt;
                snapshot = vault.Read(args[2], "procurement-capture.protected");
                if (args[0] == "--procurement-uat-identity-package")
                {
                    var identity = vault.ReadJson<ProcurementSourceSnapshot.ProtectedIdentity>(args[2], ProcurementSourceSnapshot.Verifiers);
                    if (identity.SourceSha256 != receipt.SourceSha256 || identity.Revision != receipt.Revision || identity.Epoch != receipt.Epoch)
                        throw new InvalidDataException();
                    var bytes = JsonSerializer.SerializeToUtf8Bytes(new ProcurementUatIdentity.Package(receipt.SourceSha256, identity, snapshot));
                    try
                    {
                        await Package(bytes, args[3], args[4], args[5]);
                        Console.WriteLine(JsonSerializer.Serialize(new { ContentSha256 = SnapshotHash.Bytes(bytes), Accounts = identity.Verifiers.Length }));
                    }
                    finally { CryptographicOperations.ZeroMemory(bytes); }
                    return 0;
                }
                if (args[0] == "--procurement-uat-package") await Package(snapshot, args[3], args[4], args[5]);
                WriteSummary(ProcurementLegacyImport.PreviewUat(snapshot), receipt.SourceSha256);
                return 0;
            }

            if (!Console.IsInputRedirected || Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT") != "Staging")
                throw new InvalidDataException();
            var config = new ConfigurationManager();
            PackagingSafety.Load(config, "Staging");
            if (!ProcurementUatTarget.Matches(config, "Staging", migration: true)) throw new InvalidDataException();
            var size = int.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture);
            var identityImport = args[0] == "--procurement-uat-identity-import";
            if (size < 1 || size > (identityImport ? 24 * 1024 * 1024 : ProcurementLegacyFormat.MaxBytes)) throw new InvalidDataException();
            snapshot = new byte[size];
            using var pipe = Console.OpenStandardInput();
            await pipe.ReadExactlyAsync(snapshot);
            if (pipe.ReadByte() != -1 || SnapshotHash.Bytes(snapshot) != args[1]) throw new InvalidDataException();

            await using var connection = new NpgsqlConnection(config.GetConnectionString("Postgres"));
            await connection.OpenAsync();
            var instance = Guid.ParseExact(config["Deployment:Instance"]!, "N");
            var integrated = config.GetValue<bool>("Procurement:IntegratedStaging");
            if (args[0] == "--procurement-uat-recover-norms")
            {
                if (!integrated) throw new InvalidDataException();
                Console.WriteLine(JsonSerializer.Serialize(await ProcurementLegacyImport.RecoverUatNorms(snapshot, args[1], connection, instance)));
                return 0;
            }
            if (identityImport)
            {
                var package = JsonSerializer.Deserialize<ProcurementUatIdentity.Package>(snapshot) ?? throw new InvalidDataException();
                try
                {
                    Console.WriteLine(JsonSerializer.Serialize(await ProcurementUatIdentity.Apply(package, connection, instance.ToString("N"), integrated)));
                }
                finally { CryptographicOperations.ZeroMemory(package.Snapshot); }
                return 0;
            }
            var result = await ProcurementLegacyImport.ApplyUat(snapshot, args[1], connection, instance, integrated);
            WriteSummary(result, args[1]);
            return 0;
        }
        catch (MigrationFault error) { Console.Error.WriteLine(error.Code); }
        catch (PostgresException error) { Console.Error.WriteLine("procurement_uat_import_database_refused " + error.SqlState); }
        catch (Exception) { Console.Error.WriteLine("procurement_uat_import_refused"); }
        finally { if (snapshot is not null) CryptographicOperations.ZeroMemory(snapshot); }
        return 2;
    }

    private static void WriteSummary(ProcurementLegacyImport.Result result, string expectedSha256)
    {
        if (result.SourceSha256 != expectedSha256) throw new InvalidDataException();
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            result.SourceSha256, result.Preview, result.Replay,
            Records = result.Records.Length,
            Linked = result.Records.Count(row => row.TargetId.HasValue),
            Groups = result.Records.GroupBy(row => (row.Collection, row.Status))
                .Select(group => new { group.Key.Collection, group.Key.Status, Count = group.Count() })
        }));
    }

    private static async Task Package(byte[] snapshot, string certificate, string destination, string openssl)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        var start = new ProcessStartInfo(Path.GetFullPath(openssl))
        {
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false
        };
        foreach (var argument in new[] { "cms", "-encrypt", "-binary", "-outform", "DER", "-aes-256-gcm", Path.GetFullPath(certificate) })
            start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new InvalidOperationException();
        using var encrypted = new MemoryStream();
        var export = process.StandardOutput.BaseStream.CopyToAsync(encrypted, deadline.Token);
        var disposeErrors = process.StandardError.BaseStream.CopyToAsync(Stream.Null, deadline.Token);
        try
        {
            await process.StandardInput.BaseStream.WriteAsync(snapshot, deadline.Token);
            process.StandardInput.Close();
            await process.WaitForExitAsync(deadline.Token);
            await Task.WhenAll(export, disposeErrors);
            if (process.ExitCode != 0 || encrypted.Length <= snapshot.Length) throw new InvalidDataException();
            await using var output = new FileStream(Path.GetFullPath(destination), FileMode.CreateNew, FileAccess.Write, FileShare.None);
            encrypted.Position = 0;
            await encrypted.CopyToAsync(output, deadline.Token);
        }
        finally { if (!process.HasExited) process.Kill(entireProcessTree: true); }
    }
}
