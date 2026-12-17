using System.Globalization;
using System.Text.Json;
using Intech.BuildingBlocks.Core;

namespace Intech.DataMigration;

public sealed record LegacyOrg(string Code,string Name,string Line,string Location)
{
    public string Composite=>Code+"|"+Line+"|"+Location;
}
public sealed record MappedOrganization(Guid CompanyId,Guid? BusinessUnitId,string CompanyCode,string LegacyBu,string Rule);
public sealed record MappingCheck(Guid Reference,string OriginalCategory,string Classification,string Status,string Rule);
public sealed record DecisionGroup(Guid Reference,string RootCause,int AffectedEntities,string RecommendedResolution,string Consequences,string RequiredApprover,string ApprovalStatus="PENDING");
public sealed record PrivateMappingPacket(string SnapshotId,string SnapshotChecksum,string MappingVersion,List<MappingCheck> Checks,
    List<DecisionGroup> Decisions,object[] Organizations,object[] Staff,object[] Relationships,object[] Timestamps);
public sealed record MappingSummary(string PacketId,int OriginalBlocking,int ResolvedBlocking,int RemainingBlocking,int OriginalReview,
    int DeterministicallyResolvedReview,int ApprovedReview,int UnresolvedReview,List<DecisionGroup> Decisions,Dictionary<string,int> Resolutions);

public sealed class LegacyMappingEvidence
{
    public const string Version="legacy-mapping-v1";
    public string Source {get;}
    public SortedDictionary<string,string> Records {get;}
    public Dictionary<string,JsonElement> Docs {get;}
    public LegacyOrg[] Units {get;}
    public JsonElement[] Staff {get;}
    public LegacyMappingEvidence(SortedDictionary<string,string> records,string source)
    {
        Source=source;Records=records;Docs=records.ToDictionary(p=>p.Key,p=>JsonDocument.Parse(p.Value).RootElement.Clone());
        Units=Docs.TryGetValue("cfg/units",out var units)?LegacyProfile.A(units,"list").Select(e=>new LegacyOrg(S(e,"code"),S(e,"name"),S(e,"line"),S(e,"loc"))).ToArray():[];
        Staff=Docs.TryGetValue("cfg/staff",out var staff)?LegacyProfile.A(staff,"members").ToArray():[];
        if(Units.Any(u=>u.Code=="BGD"))throw new MigrationFault("reserved_bgd_catalog_requires_owner_decision");
        if(Units.Any(u=>u.Code.Length==0||u.Code.Contains('|'))||Units.GroupBy(u=>u.Composite).Any(g=>g.Count()>1))throw new MigrationFault("organization_catalog_ambiguous");
        if(Staff.Any(m=>S(m,"key").Length==0)||Staff.GroupBy(m=>S(m,"key")).Any(g=>g.Count()>1))throw new MigrationFault("staff_identity_key_ambiguous");
    }
    public static string S(JsonElement e,string key)=>LegacyProfile.S(e,key);
    public Guid Id(string key)=>SnapshotHash.Id(Source,key);
    public MappedOrganization? Organization(string company,string bu)
    {
        // Exact producer contract: buId(e)=code+'|'+line+'|'+loc; no first-company fallback.
        var match=bu.Length>0?Units.Where(u=>u.Composite==bu).ToArray():[];
        if(match.Length==1)
        {
            var unit=match[0];if(company!=unit.Code&&company!=unit.Composite)return null;
            return new(CompanyId(unit.Code),unit.Line.Length==0&&unit.Location.Length==0?null:Id("units/"+unit.Composite),unit.Code,bu,"cfg-units-exact-composite");
        }
        if(bu.Length>0)return null;
        var exact=Units.Where(u=>u.Code==company).ToArray();
        if(exact.Length>0)return new(CompanyId(company),null,company,"","cfg-units-company-code");
        var composite=Units.Where(u=>u.Composite==company).ToArray();
        if(composite.Length==1){var u=composite[0];return new(CompanyId(u.Code),u.Line.Length==0&&u.Location.Length==0?null:Id("units/"+u.Composite),u.Code,u.Composite,"legacy-composite-company-field");}
        return null;
    }
    public Guid CompanyId(string code)=>code is "ISV" or "INSTI"?CoreBootstrap.CompanyId(code):Id("companies/"+code);
    public JsonElement? Identity(string label)
    {
        if(label.Length==0)return null;
        var byKey=Staff.Where(m=>S(m,"key")==label).ToArray();if(byKey.Length==1)return byKey[0];
        var byName=Staff.Where(m=>S(m,"name")==label).ToArray();return byName.Length==1?byName[0]:null;
    }
    public bool OwnerMatches(JsonElement record)
    {
        var identity=Identity(S(record,"sale"));if(identity==null)return false;
        var business=Organization(S(record,"unit"),S(record,"bu"));var scope=Organization(S(identity.Value,"co"),S(identity.Value,"bu"));
        return business!=null&&scope!=null&&business.CompanyId==scope.CompanyId&&(scope.BusinessUnitId==null||business.BusinessUnitId==scope.BusinessUnitId);
    }
    public static DateTimeOffset? Creation(JsonElement record)
    {
        var value=S(record,"createdAt");if(value.Length>0&&DateTimeOffset.TryParse(value,CultureInfo.InvariantCulture,DateTimeStyles.None,out var date))return date.ToUniversalTime();
        var events=LegacyProfile.A(record,"log").Where(l=>(S(l,"type")=="Tạo khách hàng"&&S(l,"txt").StartsWith("Khởi tạo khách hàng",StringComparison.Ordinal))||
            (S(l,"type")=="Chuyển giai đoạn"&&S(l,"txt").StartsWith("Tạo mới · ",StringComparison.Ordinal))).ToArray();
        if(events.Length!=1||!DateTimeOffset.TryParse(S(events[0],"ts"),CultureInfo.InvariantCulture,DateTimeStyles.None,out var created))return null;
        if(!DateOnly.TryParseExact(S(events[0],"at"),"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out var day)||DateOnly.FromDateTime(created.ToOffset(TimeSpan.FromHours(7)).DateTime)!=day)return null;
        return created.ToUniversalTime();
    }
    public object Diagnostics()
    {
        var business=Docs.Where(p=>p.Key.StartsWith("customers/",StringComparison.Ordinal)||p.Key.StartsWith("deals/",StringComparison.Ordinal)).ToArray();
        var unresolvedOwners=business.Where(p=>Identity(S(p.Value,"sale"))==null).ToArray();
        var mismatches=business.Where(p=>Identity(S(p.Value,"sale"))!=null&&!OwnerMatches(p.Value)).ToArray();
        var relationships=business.Where(p=>p.Key.StartsWith("deals/",StringComparison.Ordinal)&&Docs.ContainsKey("customers/"+S(p.Value,"cid"))).Select(p=>new{Deal=Organization(S(p.Value,"unit"),S(p.Value,"bu")),Customer=Organization(S(Docs["customers/"+S(p.Value,"cid")],"unit"),S(Docs["customers/"+S(p.Value,"cid")],"bu"))}).ToArray();
        return new
        {
            catalogEntries=Units.Length,companies=Units.Select(u=>u.Code).Distinct().Count(),businessUnits=Units.Count(u=>u.Line.Length>0||u.Location.Length>0),catalogHasReservedBGD=Units.Any(u=>u.Code=="BGD"),
            ownersEmpty=unresolvedOwners.Count(p=>S(p.Value,"sale").Length==0),ownersNotInRoster=unresolvedOwners.Count(p=>S(p.Value,"sale").Length>0),
            scopeMismatchWithLegacyGlobalActor=mismatches.Count(p=>S(Identity(S(p.Value,"sale"))!.Value,"co")=="BGD"||S(Identity(S(p.Value,"sale"))!.Value,"role") is "director" or "admin"),
            scopeMismatchSameCompany=mismatches.Count(p=>{var a=Organization(S(p.Value,"unit"),S(p.Value,"bu"));var m=Identity(S(p.Value,"sale"))!.Value;var b=Organization(S(m,"co"),S(m,"bu"));return a!=null&&b!=null&&a.CompanyId==b.CompanyId;}),
            relationshipsDifferentCompany=relationships.Count(p=>p.Deal!=null&&p.Customer!=null&&p.Deal.CompanyId!=p.Customer.CompanyId),relationshipsSameCompanyDifferentBU=relationships.Count(p=>p.Deal!=null&&p.Customer!=null&&p.Deal.CompanyId==p.Customer.CompanyId&&p.Deal.BusinessUnitId!=p.Customer.BusinessUnitId),
            missingCustomerResolvableByExactPath=business.Count(p=>p.Key.StartsWith("deals/",StringComparison.Ordinal)&&!Docs.ContainsKey("customers/"+S(p.Value,"cid"))&&S(p.Value,"cid").StartsWith("customers/",StringComparison.Ordinal)&&Docs.ContainsKey(S(p.Value,"cid"))),
            missingTimesWithExplicitCreationEventTimestamp=business.Count(p=>S(p.Value,"createdAt").Length==0&&LegacyProfile.A(p.Value,"log").Any(l=>S(l,"type")=="Tạo khách hàng"&&S(l,"ts").Length>0)),
            missingTimesWithCreatedBy=business.Count(p=>S(p.Value,"createdAt").Length==0&&S(p.Value,"createdBy").Length>0),
            missingTimesWithCRMMarker=business.Count(p=>S(p.Value,"createdAt").Length==0&&(S(p.Value,"crmId").Length>0||LegacyProfile.A(p.Value,"log").Any(l=>S(l,"txt").StartsWith("Chuyển từ CRM",StringComparison.Ordinal))))
        };
    }
    public (PrivateMappingPacket Packet,MappingSummary Summary) Analyze(SourceSnapshot snapshot,string packetId)
    {
        var original=LegacyProfile.Analyze(Records,snapshot.Namespace);var checks=new List<MappingCheck>();var remaining=new Dictionary<string,List<string>>(StringComparer.Ordinal);
        var business=Docs.Where(p=>p.Key.StartsWith("customers/",StringComparison.Ordinal)||p.Key.StartsWith("deals/",StringComparison.Ordinal)).ToArray();
        var recordIndex=business.Concat(Staff.Select(m=>new KeyValuePair<string,JsonElement>("staff/"+S(m,"key"),m))).ToDictionary(p=>p.Key,p=>p.Value);
        foreach(var issue in original.Exceptions)
        {
            var candidates=recordIndex.Where(p=>SnapshotHash.Id(snapshot.Namespace,p.Key+"/"+issue.Category)==issue.Reference).ToArray();
            var resolved=false;var rule="requires-owner-disposition";var classification="unresolved-business-or-security-decision";
            if(candidates.Length==1)
            {
                var (path,e)=candidates[0];var staff=path.StartsWith("staff/",StringComparison.Ordinal);var org=Organization(S(e,staff?"co":"unit"),S(e,"bu"));
                switch(issue.Category)
                {
                    case "business_unit_mapping_requires_review":case "company_mapping_unresolved":resolved=org!=null;rule=org?.Rule??"unknown-organization";classification=resolved?"missing-mapper-implementation":"inconsistent-source-organization";break;
                    case "missing_or_ambiguous_owner":resolved=Identity(S(e,"sale"))!=null;rule="staff-key-or-exact-unique-label-to-stable-key";classification=resolved?"deterministic-source-evidence":"unassigned-or-unresolved-owner";break;
                    case "owner_company_relationship":resolved=OwnerMatches(e);rule="exact-company-and-bu-membership";classification=resolved?"missing-mapper-implementation":"ownership-scope-decision";break;
                    case "historical_creator_label_preserved_in_staging":resolved=Identity(S(e,"createdBy"))!=null;rule=resolved?"verified-staff-key-actor":"nullable-uuid-plus-protected-original-label";classification="historical-actor-preservation";break;
                    case "missing_creation_timestamp":resolved=Creation(e)!=null;classification=resolved?"explicit-source-creation-event":"unknown-historical-time-target-incompatibility";rule=resolved?"unique-creation-event-ts-with-vn-business-date-provenance":"never-infer-creation-from-update-stage-or-first-history";break;
                    case "customer_company_relationship":
                        if(Docs.TryGetValue("customers/"+S(e,"cid"),out var customer))
                        {var c=Organization(S(customer,"unit"),S(customer,"bu"));resolved=org!=null&&c!=null&&org.CompanyId==c.CompanyId&&org.BusinessUnitId==c.BusinessUnitId;}
                        classification=resolved?"missing-mapper-implementation":"cross-scope-customer-relationship";rule="exact-customer-company-bu-fk";break;
                }
                if(!resolved){if(!remaining.TryGetValue(issue.Category,out var paths))remaining[issue.Category]=paths=[];paths.Add(path);}
            }
            else if(!resolved){if(!remaining.TryGetValue(issue.Category,out var paths))remaining[issue.Category]=paths=[];paths.Add(issue.Reference.ToString());}
            checks.Add(new(issue.Reference,issue.Category,classification,resolved?"RESOLVED_DETERMINISTIC":"PENDING",rule));
        }
        var decisions=remaining.Select(p=>new DecisionGroup(Id("decision/"+p.Key),p.Key,p.Value.Distinct().Count(),Recommendation(p.Key),Consequences(p.Key),p.Key=="privileged_identity_mapping_requires_approval"?"Identity/security owner":"Business/data owner")).ToList();
        var orgRows=recordIndex.Select(p=>new {sourcePath=p.Key,sourceCompany=S(p.Value,p.Key.StartsWith("staff/",StringComparison.Ordinal)?"co":"unit"),sourceBu=S(p.Value,"bu"),mapping=Organization(S(p.Value,p.Key.StartsWith("staff/",StringComparison.Ordinal)?"co":"unit"),S(p.Value,"bu"))}).Cast<object>().ToArray();
        var staffRows=Staff.Select(m=>new {reference=Id("users/"+S(m,"key")),legacyKey=S(m,"key"),username=S(m,"username"),name=S(m,"name"),sourceRole=S(m,"role"),sourceCompany=S(m,"co"),sourceBu=S(m,"bu"),targetRole="viewer",targetActive=false,credentialImport=false,organization=Organization(S(m,"co"),S(m,"bu")),decisionRequired=S(m,"role") is "director" or "admin"||S(m,"co")=="BGD"}).Cast<object>().ToArray();
        var relationships=business.Where(p=>p.Key.StartsWith("deals/",StringComparison.Ordinal)).Select(p=>new{sourcePath=p.Key,cid=S(p.Value,"cid"),source=p.Value,customerExists=Docs.ContainsKey("customers/"+S(p.Value,"cid")),sameNameCandidates=Docs.Where(c=>c.Key.StartsWith("customers/",StringComparison.Ordinal)&&p.Value.TryGetProperty("intake",out var intake)&&S(c.Value,"name")==S(intake,"customer")).Select(c=>c.Key).ToArray()}).Cast<object>().ToArray();
        var timestamps=business.Where(p=>S(p.Value,"createdAt").Length==0).Select(p=>new{sourcePath=p.Key,source=p.Value,historicalCreatedAt=Creation(p.Value),provenance=Creation(p.Value)!=null?"unique-explicit-creation-event-ts-vn-date":"unknown-preserved; update/stage/earliest-history cannot prove creation"}).Cast<object>().ToArray();
        var packet=new PrivateMappingPacket(snapshot.Id,SnapshotHash.Bytes(JsonSerializer.SerializeToUtf8Bytes(snapshot)),Version,checks,decisions,orgRows,staffRows,relationships,timestamps);
        var resolvedBlocking=checks.Count(c=>c.Status=="RESOLVED_DETERMINISTIC"&&original.Exceptions.Single(e=>e.Reference==c.Reference).Severity=="BLOCKING");var resolvedReview=checks.Count(c=>c.Status=="RESOLVED_DETERMINISTIC"&&original.Exceptions.Single(e=>e.Reference==c.Reference).Severity=="REVIEW");
        return(packet,new(packetId,original.Blocking,resolvedBlocking,original.Blocking-resolvedBlocking,original.Exceptions.Count(e=>e.Severity=="REVIEW"),resolvedReview,0,original.Exceptions.Count(e=>e.Severity=="REVIEW")-resolvedReview,decisions,checks.Where(c=>c.Status=="RESOLVED_DETERMINISTIC").GroupBy(c=>c.OriginalCategory).ToDictionary(g=>g.Key,g=>g.Count())));
    }
    private static string Recommendation(string category)=>category switch
    {
        "missing_creation_timestamp"=>"Preserve unknown historical creation; separate ImportedAt; quarantine pending nullable/provenance representation approval",
        "missing_or_ambiguous_owner"=>"Keep unassigned historical ownership; quarantine pending explicit owner mapping or reviewed nullable-owner model",
        "owner_company_relationship"=>"Do not expand memberships; approve assignment or quarantine with dependent records",
        "missing_customer_reference"=>"Inspect original ID/intake/history privately; approve a verified relationship or quarantine, never synthesize a customer",
        "customer_company_relationship"=>"Preserve relationship; approve cross-company/shared-customer model or quarantine, do not reassign automatically",
        "privileged_identity_mapping_requires_approval"=>"Keep all mapped identities inactive viewer, no credentials/global grants; approve role/custody/activation separately",
        _=>"Review protected source evidence; retain original values and quarantine unresolved dependencies"
    };
    private static string Consequences(string category)=>category=="missing_creation_timestamp"?"Unknown creation must not become new-customer revenue/alert statistics; legacy fallback comparisons require explicit classification":"May affect ownership, scope or access; no silent reassignment, privilege grant or record deletion";
}
