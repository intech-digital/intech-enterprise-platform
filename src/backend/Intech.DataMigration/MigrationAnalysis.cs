using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Intech.DataMigration;

public sealed record IdentityAnalysis(int StaffEntries,int PasswordEntries,int ValidScrypt,int UnsupportedHash,int OrphanHash,int InactiveLegacy,
    int PrivilegedMappings,int DuplicateUsernames,string TargetCredentials="NOT IMPORTED; custody/identity mapping approval pending",string TargetSignIn="DISABLED",string SessionMigration="EXCLUDED");
public sealed record AggregateRow(Guid ScopeReference,string Stage,string Period,int Count,decimal Value,decimal WonValue,decimal QuoteValue,int QuoteRounds,int Cares,int History,string Comparison="NOT VERIFIED: application import blocked");
public sealed record MigrationAnalysisReport(IdentityAnalysis Identity,List<AggregateRow> SourceAggregates,int ConfigurationDocuments,
    int EnabledLegacySchedules,int UnknownSourceFields,int RecordsWithoutCreationTimestamp,int DanglingChanges,int DocumentsMissingChangeIndex,
    string ConfigurationImport="PROTECTED STAGING ONLY; no report/push/ERP replay",string Reconciliation="SOURCE PROFILE + byte-exact staging, not business formula parity acceptance");
public static class MigrationAnalysis
{
    public static MigrationAnalysisReport Analyze(ProtectedWorkspace vault,SourceSnapshot manifest)
    {
        SourceDiscovery.Verify(vault,manifest);var records=vault.ReadJson<SortedDictionary<string,string>>(manifest.Id,"docs.protected");
        var docs=records.ToDictionary(p=>p.Key,p=>JsonDocument.Parse(p.Value).RootElement.Clone());
        var staff=docs.TryGetValue("cfg/staff",out var st)?LegacyProfile.A(st,"members").ToArray():[];
        var passwords=vault.ReadJson<SortedDictionary<string,string>>(manifest.Id,"pw.protected");
        var identity=new IdentityAnalysis(staff.Length,passwords.Count,passwords.Values.Count(p=>Regex.IsMatch(p,"^scrypt:[0-9a-f]{32}:[0-9a-f]{64}$")),passwords.Values.Count(p=>!Regex.IsMatch(p,"^scrypt:[0-9a-f]{32}:[0-9a-f]{64}$")),
            passwords.Keys.Count(k=>!staff.Any(m=>LegacyProfile.S(m,"key")==k)),staff.Count(m=>m.TryGetProperty("active",out var a)&&a.ValueKind==JsonValueKind.False),staff.Count(m=>LegacyProfile.S(m,"role") is "director" or "admin"||LegacyProfile.S(m,"co")=="BGD"),staff.GroupBy(m=>LegacyProfile.S(m,"username").Trim().ToUpperInvariant()).Count(g=>g.Count()>1));
        decimal Money(JsonElement e,string key)=>e.TryGetProperty(key,out var v)&&LegacyProfile.Money(v,out var m)?m:0;
        var rows=new List<AggregateRow>();
        foreach(var group in docs.Where(p=>p.Key.StartsWith("deals/",StringComparison.Ordinal)).GroupBy(p=>new{Co=LegacyProfile.S(p.Value,"unit"),Bu=LegacyProfile.S(p.Value,"bu"),Owner=LegacyProfile.S(p.Value,"sale"),Stage=LegacyProfile.S(p.Value,"stage"),Period=Period(p.Value)}))
        {
            var values=group.Select(p=>p.Value).ToArray();rows.Add(new(SnapshotHash.Id(manifest.SourceIdentity+manifest.Namespace,group.Key.Co+"|"+group.Key.Bu+"|"+group.Key.Owner),LegacyProfile.Stages.Contains(group.Key.Stage)?group.Key.Stage:"UNKNOWN",group.Key.Period,
                values.Length,values.Sum(e=>Money(e,"value")),values.Where(e=>LegacyProfile.S(e,"stage")=="trung").Sum(e=>Money(e,"contractValue")!=0?Money(e,"contractValue"):Money(e,"value")),values.Sum(e=>LegacyProfile.A(e,"quotes").Sum(q=>Money(q,"value"))),values.Sum(e=>LegacyProfile.A(e,"quotes").Count()),values.Sum(e=>LegacyProfile.A(e,"cares").Count()),values.Sum(e=>LegacyProfile.A(e,"log").Count())));
        }
        var changes=manifest.Artifacts.Any(a=>a.Name=="chg.protected")?vault.ReadJson<SortedDictionary<string,string>>(manifest.Id,"chg.protected"):[];
        var unknown=docs.Where(p=>p.Key.StartsWith("customers/",StringComparison.Ordinal)||p.Key.StartsWith("deals/",StringComparison.Ordinal)).Sum(p=>p.Value.EnumerateObject().Count(f=>!(p.Key.StartsWith("customers/",StringComparison.Ordinal)?LegacyProfile.CustomerFields:LegacyProfile.DealFields).Split(' ').Contains(f.Name)));
        return new(identity,rows,docs.Count(p=>p.Key.StartsWith("cfg/",StringComparison.Ordinal)),docs.TryGetValue("cfg/mail",out var mail)&&mail.TryGetProperty("enabled",out var enabled)&&enabled.ValueKind==JsonValueKind.True?1:0,unknown,
            docs.Count(p=>(p.Key.StartsWith("customers/",StringComparison.Ordinal)||p.Key.StartsWith("deals/",StringComparison.Ordinal))&&LegacyProfile.S(p.Value,"createdAt").Length==0),changes.Keys.Count(k=>!docs.ContainsKey(k)),docs.Keys.Count(k=>!changes.ContainsKey(k)));
    }
    private static string Period(JsonElement e)
    {
        // Exactly the legacy wonDate -> stageAt -> updatedAt[:10] precedence; do not invent missing dates.
        var date=LegacyProfile.S(e,"wonDate");if(date.Length==0)date=LegacyProfile.S(e,"stageAt");if(date.Length==0)date=LegacyProfile.S(e,"updatedAt");
        return date.Length>=10&&DateOnly.TryParseExact(date[..10],"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out _)?date[..7]:"UNKNOWN";
    }
}
