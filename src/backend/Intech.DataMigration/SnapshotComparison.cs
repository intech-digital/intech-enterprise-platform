using System.Text.RegularExpressions;

namespace Intech.DataMigration;

public sealed record CollectionDifference(string Collection, bool Comparable, int? Added, int? Changed, int? Removed, int? Unchanged);

public sealed record SnapshotDifference(
    string PreviousSnapshot, string Snapshot, DateTimeOffset PreviousEndedAt, DateTimeOffset EndedAt,
    bool PreviousTransactional, bool Transactional, bool CompleteCoverage, IReadOnlyList<CollectionDifference> Collections);

public static class SnapshotComparison
{
    private static readonly string[] Collections = ["docs", "pw", "files", "mailcred", "mailrun", "care", "chg"];

    public static SnapshotDifference Compare(ProtectedWorkspace vault, SourceSnapshot previous, SourceSnapshot current)
    {
        if (!Regex.IsMatch(previous.SourceIdentity, "^[a-f0-9]{64}$", RegexOptions.CultureInvariant) ||
            previous.SourceIdentity != current.SourceIdentity || previous.Namespace != current.Namespace)
            throw new MigrationFault("snapshot_comparison_source_mismatch");
        if (previous.Id != current.Id && previous.EndedAt > current.StartedAt)
            throw new MigrationFault("snapshot_comparison_order_invalid");

        SourceDiscovery.Verify(vault, previous);
        SourceDiscovery.Verify(vault, current);
        var differences = Collections.Select(collection => CompareCollection(vault, previous, current, collection)).ToArray();
        return new(previous.Id, current.Id, previous.EndedAt, current.EndedAt, previous.TransactionalSnapshot,
            current.TransactionalSnapshot, previous.Inventory.CompleteNamespace && current.Inventory.CompleteNamespace &&
            previous.MissingCollections.Length == 0 && current.MissingCollections.Length == 0 && differences.All(x => x.Comparable), differences);
    }

    private static CollectionDifference CompareCollection(ProtectedWorkspace vault, SourceSnapshot previous, SourceSnapshot current, string collection)
    {
        var artifact = collection + ".protected";
        if (!previous.Artifacts.Any(x => x.Name == artifact) || !current.Artifacts.Any(x => x.Name == artifact))
            return new(collection, false, null, null, null, null);

        var before = vault.ReadJson<Dictionary<string, string>>(previous.Id, artifact);
        var after = vault.ReadJson<Dictionary<string, string>>(current.Id, artifact);
        var unchanged = 0;
        var changed = 0;
        foreach (var (key, value) in before)
        {
            if (!after.TryGetValue(key, out var next)) continue;
            if (string.Equals(value, next, StringComparison.Ordinal)) unchanged++;
            else changed++;
        }

        return new(collection, true, after.Count - changed - unchanged, changed, before.Count - changed - unchanged, unchanged);
    }
}
