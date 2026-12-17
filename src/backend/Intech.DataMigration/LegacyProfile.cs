using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Intech.DataMigration;

public sealed record MigrationException(Guid Reference, string Category, string Severity, string ProposedResolution, string ApprovalStatus="PENDING");
public sealed record FieldProfile(string Category, string Field, int Present, int Missing, int Null, string[] Types);
public sealed record DataProfile(int Documents,int Customers,int Opportunities,int Users,int Blocking,
    Dictionary<string,int> Categories,List<FieldProfile> Fields,List<MigrationException> Exceptions,string Evidence="LOCAL ANALYSIS OF PROTECTED SNAPSHOT; no source values emitted");
public static class LegacyProfile
{
    public const string CustomerFields="name unit bu sale industry region taxCode phone address contact position contactPhone email src srcDetail website note createdAt updatedAt createdBy updatedBy log archived";
    public const string DealFields="name cid unit bu sale team svc stage stageAt value close contactName contactPos contactPhone contactEmail src srcDetail request note receivedAt receivedBy createdAt createdBy updatedAt updatedBy next nextDate log quotes cares intake eval evalAt evalBy evalReason surveyDate decider quoteNo quoteDate quoteValue quoteLink quoteFiles nego contractNo contractValue wonDate lostReason lostTo crmId classification archived";
    public static readonly string[] Stages=["moi","khao_sat","bao_gia","cham_soc","thuong_thao","ket_thuc","trung","mat","khong_cs"];
    public static string S(JsonElement e,string key)=>e.ValueKind==JsonValueKind.Object&&e.TryGetProperty(key,out var v)&&v.ValueKind==JsonValueKind.String?v.GetString()!:"";
    public static IEnumerable<JsonElement> A(JsonElement e,string key)=>e.ValueKind==JsonValueKind.Object&&e.TryGetProperty(key,out var v)&&v.ValueKind==JsonValueKind.Array?v.EnumerateArray():[];
    public static bool Money(JsonElement value,out decimal amount)
    {
        var valid=value.ValueKind==JsonValueKind.Number?value.TryGetDecimal(out amount):decimal.TryParse(value.ValueKind==JsonValueKind.String?value.GetString():null,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out amount);
        return valid&&amount>=0&&amount<=999999999999999999.99m&&decimal.Round(amount,2)==amount;
    }
    public static DataProfile Analyze(SortedDictionary<string,string> records,string sourceNamespace)
    {
        if(records.Count>10000)throw new MigrationFault("profile_record_budget");
        var exceptions=new List<MigrationException>();var docs=new Dictionary<string,JsonElement>();var categories=new Dictionary<string,int>();
        void Issue(string path,string category,string severity="BLOCKING")=>exceptions.Add(new(SnapshotHash.Id(sourceNamespace,path+"/"+category),category,severity,"Review protected source and mapping; preserve original; do not silently merge/delete"));
        foreach(var (path,raw)in records)
        {
            if(raw.Length>8*1024*1024)throw new MigrationFault("profile_record_budget");
            try { using var json=JsonDocument.Parse(raw,new JsonDocumentOptions{MaxDepth=48});if(json.RootElement.ValueKind!=JsonValueKind.Object)throw new JsonException();docs[path]=json.RootElement.Clone(); }
            catch(JsonException){Issue(path,"malformed_document");}
        }
        var customers=docs.Where(p=>p.Key.StartsWith("customers/",StringComparison.Ordinal)).ToArray();var deals=docs.Where(p=>p.Key.StartsWith("deals/",StringComparison.Ordinal)).ToArray();
        var staff=docs.TryGetValue("cfg/staff",out var staffDoc)?A(staffDoc,"members").ToArray():[];
        if(staff.Length==0)Issue("cfg/staff","staff_missing_or_invalid");
        foreach(var group in staff.GroupBy(m=>S(m,"key")))if(string.IsNullOrWhiteSpace(group.Key)||group.Count()>1)Issue("staff-key/"+group.Key,"duplicate_or_missing_staff_key");
        foreach(var group in staff.GroupBy(m=>S(m,"username").Trim().ToUpperInvariant()))if(string.IsNullOrWhiteSpace(group.Key)||group.Count()>1)Issue("staff-username/"+group.Key,"duplicate_or_missing_username");
        foreach(var group in staff.GroupBy(m=>S(m,"name")))if(string.IsNullOrWhiteSpace(group.Key)||group.Count()>1)Issue("staff-name/"+group.Key,"ambiguous_employee_name");
        foreach(var m in staff)
        {
            var path="staff/"+S(m,"key");if(!Regex.IsMatch(S(m,"username").Trim(),"^[a-zA-Z0-9_.-]{3,80}$"))Issue(path,"username_policy_gap");
            if(S(m,"co") is not("ISV" or "INSTI" or "BGD"))Issue(path,"company_mapping_unresolved");
            if(S(m,"role") is "director" or "admin"||S(m,"co")=="BGD")Issue(path,"privileged_identity_mapping_requires_approval","REVIEW");
            if(S(m,"bu").Length>0)Issue(path,"business_unit_mapping_requires_review");
        }
        foreach(var group in customers.GroupBy(p=>S(p.Value,"unit")+"|"+S(p.Value,"name").Trim().ToLowerInvariant()))if(group.Count()>1)Issue(group.First().Key,"duplicate_customer_name");
        foreach(var group in customers.Where(p=>S(p.Value,"taxCode").Length>0).GroupBy(p=>S(p.Value,"unit")+"|"+S(p.Value,"taxCode")))if(group.Count()>1)Issue(group.First().Key,"duplicate_tax_code");
        var fields=new List<FieldProfile>();
        foreach(var (name,items,allowed)in new[]{("customer",customers,CustomerFields),("opportunity",deals,DealFields)})
        {
            categories[name]=items.Length;
            foreach(var field in allowed.Split(' '))
            {
                var values=items.Where(p=>p.Value.TryGetProperty(field,out _)).Select(p=>p.Value.GetProperty(field)).ToArray();
                if(values.Length>0)fields.Add(new(name,field,values.Length,items.Length-values.Length,values.Count(v=>v.ValueKind==JsonValueKind.Null),values.Select(v=>v.ValueKind.ToString()).Distinct().Order().ToArray()));
            }
            // Only source-reviewed schema names above may leave the protected workspace.
            // Even an identifier-shaped unknown key may contain a person's name. Its original stays encrypted.
            foreach(var (path,e)in items)
            {
                var seen=new HashSet<string>();foreach(var p in e.EnumerateObject())if(!seen.Add(p.Name))Issue(path,"duplicate_json_field");
                if(e.EnumerateObject().Any(p=>!allowed.Split(' ').Contains(p.Name)))Issue(path,"unknown_custom_field");
                if(S(e,"name").Length==0||S(e,"unit").Length==0)Issue(path,"required_value_missing");
                if(S(e,"createdAt").Length==0)Issue(path,"missing_creation_timestamp");
                if(S(e,"createdBy").Length>0)Issue(path,"historical_creator_label_preserved_in_staging","REVIEW");
                if(S(e,"unit") is not("ISV" or "INSTI"))Issue(path,"company_mapping_unresolved");
                var owners=staff.Where(m=>S(m,"name")==S(e,"sale")).ToArray();if(owners.Length!=1)Issue(path,"missing_or_ambiguous_owner");else if(S(owners[0],"co")!=S(e,"unit"))Issue(path,"owner_company_relationship");
                if(S(e,"bu").Length>0)Issue(path,"business_unit_mapping_requires_review");
                if(name=="opportunity")
                {
                    if(!Stages.Contains(S(e,"stage")))Issue(path,"unknown_opportunity_stage");
                    var cid="customers/"+S(e,"cid");if(!docs.TryGetValue(cid,out var customer))Issue(path,"missing_customer_reference");else if(S(customer,"unit")!=S(e,"unit"))Issue(path,"customer_company_relationship");
                }
                ValidateNested(e,path,Issue);
            }
        }
        var configs=new[]{"cfg/staff","cfg/units","cfg/app","cfg/targets","cfg/mail","cfg/careDone"};
        foreach(var (path,e)in docs.Where(p=>!p.Key.StartsWith("customers/",StringComparison.Ordinal)&&!p.Key.StartsWith("deals/",StringComparison.Ordinal)))
        {
            if(!configs.Contains(path)){Issue(path,"unknown_document_category");categories["unknown"]=categories.GetValueOrDefault("unknown")+1;}else categories[path]=1;
            if(path=="cfg/mail"&&e.TryGetProperty("enabled",out var enabled)&&enabled.ValueKind==JsonValueKind.True)Issue(path,"report_schedule_requires_disabled_import","REVIEW");
            if(path=="cfg/targets")foreach(var year in e.EnumerateObject())foreach(var person in year.Value.ValueKind==JsonValueKind.Object?year.Value.EnumerateObject():[])
            {
                if(!int.TryParse(year.Name,out var y)||y<2000||y>2200||person.Value.ValueKind!=JsonValueKind.Array||person.Value.GetArrayLength()!=12)Issue("targets/"+year.Name+"/"+person.Name,"target_shape_invalid");
                if(staff.Count(m=>S(m,"name")==person.Name)!=1)Issue("targets/"+year.Name+"/"+person.Name,"target_owner_ambiguous");
            }
        }
        return new(records.Count,customers.Length,deals.Length,staff.Length,exceptions.Count(e=>e.Severity=="BLOCKING"),categories,fields,exceptions);
    }
    private static void ValidateNested(JsonElement e,string path,Action<string,string,string> issue,int depth=0)
    {
        if(depth>32){issue(path,"nested_depth_exceeded","BLOCKING");return;}
        foreach(var p in e.EnumerateObject())
        {
            if(p.Name is "value" or "contractValue" or "quoteValue" or "priceAsk" or "priceOffer")
                if(p.Value.ValueKind!=JsonValueKind.Null&&!Money(p.Value,out _))issue(path,"invalid_money_or_precision","BLOCKING");
            if(p.Name is "close" or "stageAt" or "nextDate" or "wonDate" or "surveyDate" or "quoteDate" or "receivedAt" or "evalAt" or "date" or "at")
            {
                if(p.Value.ValueKind==JsonValueKind.String&&p.Value.GetString() is {Length:>0} date&&
                    !DateOnly.TryParseExact(date,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out _)&&
                    !DateTimeOffset.TryParseExact(date,["yyyy-MM-dd'T'HH:mm:ss.FFFK","yyyy-MM-dd'T'HH:mm:ssK","O"],CultureInfo.InvariantCulture,DateTimeStyles.None,out _))issue(path,"invalid_business_date","BLOCKING");
            }
            if(p.Name is "createdAt" or "updatedAt" or "ts")if(p.Value.ValueKind==JsonValueKind.String&&p.Value.GetString() is {Length:>0} date&&!DateTimeOffset.TryParse(date,CultureInfo.InvariantCulture,DateTimeStyles.None,out _))issue(path,"invalid_timestamp","BLOCKING");
            if(p.Value.ValueKind==JsonValueKind.Object)ValidateNested(p.Value,path,issue,depth+1);
            if(p.Value.ValueKind==JsonValueKind.Array)foreach(var child in p.Value.EnumerateArray())if(child.ValueKind==JsonValueKind.Object)ValidateNested(child,path,issue,depth+1);
        }
    }
}
