using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Intech.DataMigration;

public sealed class MigrationFault(string code) : Exception(code)
{
    public string Code { get; } = code;
}

public sealed record SourceApproval(string EndpointSha256, string Namespace, bool ReadOnlyTokenConfirmed,
    bool BusinessExport, bool RestrictedExport, bool FileExport, string ApprovalReference);
public sealed record SourceCredentials(string KV_REST_API_URL, string KV_REST_API_READ_ONLY_TOKEN);
public interface IReadOnlyRedis { Task<JsonElement> Read(string[] command, CancellationToken ct = default); }

/// <summary>Explicit extraction CLI only. No reference from the API/Worker and no application safety override.</summary>
public sealed class RedisSource : IReadOnlyRedis, IDisposable
{
    private readonly HttpClient client;
    private readonly SourceCredentials credentials;
    private readonly string prefix;
    private readonly Action<string[], string> demandCommand;
    private int used;
    private long received;
    public int Requests => used;
    public Dictionary<string,int> CommandCounts { get; } = new(StringComparer.Ordinal);
    public const int RequestBudget = 2000;
    public static readonly string[] Known = ["docs", "pw", "files", "mailcred", "mailrun", "care", "rev", "epoch", "chg"];
    public RedisSource(SourceCredentials credentials, SourceApproval approval, HttpMessageHandler? testHandler = null)
        : this(credentials, approval, DemandCommand, testHandler) { }

    internal RedisSource(SourceCredentials credentials, SourceApproval approval, Action<string[], string> demandCommand,
        HttpMessageHandler? testHandler = null)
    {
        Validate(credentials, approval); this.credentials = credentials; prefix = approval.Namespace;
        this.demandCommand = demandCommand;
        client = new HttpClient(testHandler ?? new SocketsHttpHandler
        {
            AllowAutoRedirect = false, UseProxy = false, MaxConnectionsPerServer = 1,
            ConnectTimeout = TimeSpan.FromSeconds(5), PooledConnectionLifetime = TimeSpan.FromMinutes(1),
            ConnectCallback = async (context, ct) =>
            {
                var addresses = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, ct);
                if (addresses.Length == 0 || addresses.Any(a => !IsPublic(a))) throw new MigrationFault("source_dns_denied");
                var socket = new Socket(SocketType.Stream, ProtocolType.Tcp);
                try { await socket.ConnectAsync(addresses[0], context.DnsEndPoint.Port, ct); return new NetworkStream(socket, ownsSocket: true); }
                catch { socket.Dispose(); throw; }
            }
        }) { Timeout = TimeSpan.FromSeconds(12) };
    }
    public static string EndpointIdentity(string url) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(new Uri(url).GetLeftPart(UriPartial.Authority))));
    public static void Validate(SourceCredentials c, SourceApproval a)
    {
        if (!Uri.TryCreate(c.KV_REST_API_URL, UriKind.Absolute, out var u) || u.Scheme != "https" || u.Port != 443 ||
            u.UserInfo.Length > 0 || u.AbsolutePath != "/" || u.Query.Length > 0 || u.Fragment.Length > 0 ||
            !Regex.IsMatch(u.Host, "^[a-z0-9-]+\\.upstash\\.io$", RegexOptions.CultureInvariant) ||
            string.IsNullOrWhiteSpace(c.KV_REST_API_READ_ONLY_TOKEN) || c.KV_REST_API_READ_ONLY_TOKEN.Any(char.IsWhiteSpace) ||
            !a.ReadOnlyTokenConfirmed || a.EndpointSha256 != EndpointIdentity(c.KV_REST_API_URL) ||
            !Regex.IsMatch(a.Namespace, "^[a-z][a-z0-9_-]{0,31}:$", RegexOptions.CultureInvariant) ||
            !Regex.IsMatch(a.ApprovalReference, "^[a-zA-Z0-9_-]{1,80}$", RegexOptions.CultureInvariant)) throw new MigrationFault("source_configuration_denied");
    }
    public static bool IsPublic(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        if (IPAddress.IsLoopback(address)) return false;
        var b = address.GetAddressBytes();
        if (b.Length == 4) return b[0] is not (0 or 10 or 127) && b[0] < 224 &&
            !(b[0] == 169 && b[1] == 254) && !(b[0] == 172 && b[1] is >= 16 and <= 31) &&
            !(b[0] == 192 && (b[1] == 168 || b[1] == 0)) && !(b[0] == 100 && b[1] is >= 64 and <= 127) &&
            !(b[0] == 198 && b[1] is 18 or 19);
        return (b[0] & 0xe0) == 0x20 && !(b[0] == 0x20 && b[1] == 0x01 && b[2] == 0x0d && b[3] == 0xb8);
    }
    public static void DemandCommand(string[] c, string prefix)
    {
        if (c.Length < 2 || c.Any(s => s.Length > 256 || s.Any(char.IsControl))) throw new MigrationFault("redis_command_denied");
        var op = c[0]; var key = c[1];
        if (op == "SCAN")
        {
            if (c.Length == 6 && Regex.IsMatch(key, "^[0-9]{1,20}$") && c[2] == "MATCH" && c[3] == prefix + "*" && c[4] == "COUNT" && c[5] == "20") return;
            throw new MigrationFault("redis_command_denied");
        }
        if (!Known.Select(k => prefix + k).Contains(key) && !Regex.IsMatch(key, "^" + Regex.Escape(prefix) + "aiq:[0-9]{4}-[0-9]{2}-[0-9]{2}:[a-zA-Z0-9_.:@+~-]{1,120}$")) throw new MigrationFault("redis_key_denied");
        if (op is "TYPE" or "TTL" or "HLEN" or "STRLEN" or "ZCARD" && c.Length == 2) return;
        if (op == "GET" && c.Length == 2 && (key == prefix + "rev" || key == prefix + "epoch" || key.StartsWith(prefix + "aiq:", StringComparison.Ordinal))) return;
        if (op == "HSCAN" && c.Length == 5 && Regex.IsMatch(c[2], "^[0-9]{1,20}$") && c[3] == "COUNT" && c[4] == "20" && Known.Take(6).Select(k => prefix + k).Contains(key)) return;
        if (op == "HGET" && c.Length == 3 && key == prefix + "docs" && c[2] is "cfg/staff" or "cfg/units" or "cfg/app" or "cfg/targets" or "cfg/mail" or "cfg/careDone") return;
        if (op == "ZRANGE" && c.Length == 5 && c[4] == "WITHSCORES" && key == prefix + "chg" && int.TryParse(c[2], out var start) && int.TryParse(c[3], out var end) && start >= 0 && end >= start && end - start < 20) return;
        throw new MigrationFault("redis_command_denied");
    }
    public async Task<JsonElement> Read(string[] command, CancellationToken ct = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct); timeout.CancelAfter(TimeSpan.FromSeconds(15)); ct = timeout.Token;
        demandCommand(command, prefix); if (++used > RequestBudget) throw new MigrationFault("source_request_budget");
        CommandCounts[command[0]] = CommandCounts.GetValueOrDefault(command[0]) + 1;
        // Serial caller, no retries: aborts are visible and never produce a silent partial success.
        await Task.Delay(100, ct);
        using var request = new HttpRequestMessage(HttpMethod.Post, credentials.KV_REST_API_URL);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", credentials.KV_REST_API_READ_ONLY_TOKEN);
        request.Headers.UserAgent.ParseAdd("Codex-Intech-Migration/1.0");
        request.Content = new StringContent(JsonSerializer.Serialize(command), Encoding.UTF8, "application/json");
        try
        {
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            if ((int)response.StatusCode is >= 300 and < 400) throw new MigrationFault("source_redirect_denied");
            if (response.Content.Headers.ContentLength > 8 * 1024 * 1024) throw new MigrationFault("source_response_budget");
            await using var stream = await response.Content.ReadAsStreamAsync(ct); using var bytes = new MemoryStream(); var buffer = new byte[16384]; int length;
            while ((length = await stream.ReadAsync(buffer, ct)) > 0)
            {
                received += length; if (received > 256L * 1024 * 1024 || bytes.Length + length > 8 * 1024 * 1024) throw new MigrationFault("source_response_budget");
                bytes.Write(buffer, 0, length);
            }
            using var json = JsonDocument.Parse(bytes.ToArray(), new JsonDocumentOptions { MaxDepth = 64 });
            if (json.RootElement.TryGetProperty("error", out var error))
            {
                var text = error.GetString() ?? "";
                throw new MigrationFault(text.Contains("NOPERM", StringComparison.OrdinalIgnoreCase) || text.Contains("not allowed", StringComparison.OrdinalIgnoreCase) || text.Contains("permission", StringComparison.OrdinalIgnoreCase) ? "source_capability_denied" : "source_command_failed");
            }
            if (!response.IsSuccessStatusCode || !json.RootElement.TryGetProperty("result", out var result)) throw new MigrationFault("source_response_invalid");
            return result.Clone();
        }
        catch (MigrationFault) { throw; }
        catch { throw new MigrationFault("source_transport_failed"); }
    }
    public void Dispose() => client.Dispose();
}
