using System.Text.Json;
using System.Text.Json.Serialization;

namespace Intech.DataMigration;

internal static class ProcurementLegacyCli
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        WriteIndented = true
    };

    internal static async Task<int> Run(string[] args, TextReader input, TextWriter output)
    {
        try
        {
            if (args[0] == "--procurement-legacy-backup")
            {
                var receipt = ProcurementLegacyBackup.Create(new ProtectedWorkspace(args[2]), await ReadSource(args[1]));
                await output.WriteLineAsync(JsonSerializer.Serialize(receipt, Json));
                return 0;
            }
            var restore = args[0] == "--procurement-legacy-restore";
            var destination = Path.GetFullPath(restore ? args[3] : args[2]);
            await using var resultFile = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            ProcurementLegacyImport.Result result;
            if (args[0] == "--procurement-legacy-preview")
            {
                result = ProcurementLegacyImport.Preview(await ReadSource(args[1]));
            }
            else
            {
                var line = await input.ReadLineAsync();
                var config = line is { Length: > 0 and <= 4096 } ? JsonSerializer.Deserialize<Target>(line, Json) : null;
                if (config is null || !config.Synthetic || string.IsNullOrEmpty(config.ReviewedSha256))
                    throw new InvalidDataException();
                var bytes = restore ? ProcurementLegacyBackup.Read(new ProtectedWorkspace(args[1]), args[2], config.ReviewedSha256)
                    : await ReadSource(args[1]);
                result = await ProcurementLegacyImport.Apply(bytes, config.ReviewedSha256, config.ConnectionString, requireEmpty: restore);
            }
            await JsonSerializer.SerializeAsync(resultFile, result, Json);
            await output.WriteLineAsync(JsonSerializer.Serialize(new { result.Preview, result.Replay, count = result.Records.Length }));
            return 0;
        }
        catch (Exception)
        {
            await output.WriteLineAsync("procurement_legacy_operation_rejected");
            return 1;
        }
    }

    private static async Task<byte[]> ReadSource(string input)
    {
        await using var source = File.OpenRead(Path.GetFullPath(input));
        if (source.Length is < 1 or > ProcurementLegacyFormat.MaxBytes) throw new InvalidDataException();
        var bytes = new byte[(int)source.Length];
        await source.ReadExactlyAsync(bytes);
        return bytes;
    }

    private sealed record Target(bool Synthetic, string ReviewedSha256, string ConnectionString);
}
