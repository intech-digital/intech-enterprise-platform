using System.Globalization;
using System.Text.Json;
using Intech.BuildingBlocks.Core;
using Intech.Sales.Domain;

namespace Intech.DataMigration;

public sealed record PlannedOrigin(Guid Reference,string SourcePath,string Category,string State,string[] Reasons,
    DateTimeOffset? HistoricalCreatedAt,string CreationProvenance,string RawSourceSha256);
public sealed record PlannedFile(Guid Reference,string LegacyId,string Sha256,long Bytes,string ContentType,Guid[] QuoteIds,bool Orphan);
public sealed record LegacyPlanSummary(string SnapshotId,string SnapshotChecksum,string MappingVersion,int SourceCustomers,int SourceOpportunities,
    int Customers,int Opportunities,int MappedStaff,int Quotes,int Cares,int OpportunityHistory,int CustomerHistory,int Targets,int Configurations,int Files,
    int QuarantinedCustomers,int QuarantinedOpportunities,int QuarantinedTargets,int UnknownHistoricalCreation,int[] RequiredDecisionEntityCounts,bool Complete);
public sealed class LegacyImportPlan
{
    public SalesImportBatch Batch{get;}=new();
    public List<BusinessUnit> Units{get;}=[];
    public List<PlannedOrigin> Origins{get;}=[];
    public Dictionary<string,string> Configurations{get;}=new(StringComparer.Ordinal);
    public List<PlannedFile> Files{get;}=[];
    public required SourceSnapshot Snapshot{get;init;}
    public required string SnapshotChecksum{get;init;}
    public required LegacyMappingEvidence Evidence{get;init;}
    public LegacyPlanSummary Summary()=>new(Snapshot.Id,SnapshotChecksum,LegacyMappingEvidence.Version,
        Origins.Count(o=>o.Category=="customer"),Origins.Count(o=>o.Category=="opportunity"),Batch.Customers.Count,Batch.Opportunities.Count,Batch.Users.Count,Batch.Quotes.Count,Batch.Cares.Count,
        Batch.History.Count(h=>h.OpportunityId!=null),Batch.History.Count(h=>h.CustomerId!=null),Batch.Targets.Count,Configurations.Count,Files.Count,
        Origins.Count(o=>o.Category=="customer"&&o.State=="Quarantined"),Origins.Count(o=>o.Category=="opportunity"&&o.State=="Quarantined"),Origins.Count(o=>o.Category=="target"&&o.State=="Quarantined"),
        Origins.Count(o=>o.Category is "customer" or "opportunity"&&o.HistoricalCreatedAt==null),[],Origins.All(o=>o.State!="Quarantined"));
}
public static class LegacyPlanBuilder
{
    private static string S(JsonElement e,string key)=>LegacyProfile.S(e,key);
    private static bool B(JsonElement e,string key)=>e.TryGetProperty(key,out var v)&&v.ValueKind==JsonValueKind.True;
    private static DateOnly? D(JsonElement e,string key)
    {
        var value=S(e,key);if(value.Length==0)return null;
        return DateOnly.TryParseExact(value,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out var date)?date:throw new MigrationFault("legacy_business_date_invalid");
    }
    private static DateTimeOffset? T(JsonElement e,string key)=>DateTimeOffset.TryParse(S(e,key),CultureInfo.InvariantCulture,DateTimeStyles.None,out var value)?value.ToUniversalTime():null;
    private static decimal M(JsonElement e,string key)
    {
        if(!e.TryGetProperty(key,out var v)||v.ValueKind is JsonValueKind.Null||v.ValueKind==JsonValueKind.String&&v.GetString()=="")return 0;
        return LegacyProfile.Money(v,out var amount)?amount:throw new MigrationFault("legacy_money_precision_invalid");
    }
    public static LegacyImportPlan Build(ProtectedWorkspace vault,SourceSnapshot snapshot,bool preserveUnresolvedRelations=false)
    {
        SourceDiscovery.Verify(vault,snapshot);var evidence=new LegacyMappingEvidence(vault.ReadJson<SortedDictionary<string,string>>(snapshot.Id,"docs.protected"),snapshot.SourceIdentity+":"+snapshot.Namespace);
        var plan=new LegacyImportPlan{Snapshot=snapshot,SnapshotChecksum=SnapshotHash.Bytes(JsonSerializer.SerializeToUtf8Bytes(snapshot)),Evidence=evidence};var b=plan.Batch;
        Guid? Actor(string label)=>evidence.Identity(label) is { } m?evidence.Id("users/"+S(m,"key")):null;
        Guid? Owner(JsonElement record)=>evidence.OwnerMatches(record)?Actor(S(record,"sale")):null;
        bool Promote(List<string> reasons)=>reasons.Count==0||preserveUnresolvedRelations&&reasons.All(reason=>reason is
            "owner_unassigned_or_ambiguous" or "owner_scope_unapproved" or "customer_missing_or_quarantined" or "customer_scope_unapproved");
        foreach(var group in evidence.Units.GroupBy(u=>u.Code))
        {
            var names=group.Select(u=>u.Name).Where(n=>n.Length>0).Distinct().ToArray();var name=names.Length==1?names[0]:group.Key;
            if(group.Key.Length>32||name.Length>120)throw new MigrationFault("legacy_company_bounds");
            b.Companies.Add(new(){Id=evidence.CompanyId(group.Key),Code=group.Key,Name=name});
            foreach(var unit in group.Where(u=>u.Line.Length>0||u.Location.Length>0))plan.Units.Add(new(){Id=evidence.Id("units/"+unit.Composite),CompanyId=evidence.CompanyId(group.Key),Code=unit.Composite,Name=unit.Name,Line=unit.Line,Location=unit.Location});
        }
        foreach(var m in evidence.Staff)
        {
            var key=S(m,"key");var username=S(m,"username").Trim();if(!System.Text.RegularExpressions.Regex.IsMatch(username,"^[a-zA-Z0-9_.-]{3,80}$"))throw new MigrationFault("legacy_username_invalid");
            var user=new CoreUser{Id=evidence.Id("users/"+key),LegacyKey=key,Username=username,NormalizedUsername=username.ToUpperInvariant(),DisplayName=S(m,"name"),Role="viewer",Active=false,MustChangePassword=true};b.Users.Add(user);
            var org=evidence.Organization(S(m,"co"),S(m,"bu"));if(org!=null)b.Memberships.Add(new(){Id=evidence.Id("membership/"+key+"/"+org.CompanyId+"/"+org.BusinessUnitId),UserId=user.Id,CompanyId=org.CompanyId,BusinessUnitId=org.BusinessUnitId});
        }
        if(b.Users.Select(u=>u.NormalizedUsername).Distinct().Count()!=b.Users.Count)throw new MigrationFault("legacy_username_ambiguous");
        void Origin(string path,JsonElement e,string category,List<string> reasons)
        {
            var creation=LegacyMappingEvidence.Creation(e);var rule=S(e,"createdAt").Length>0?"source-createdAt":creation!=null?"unique-explicit-creation-event-ts-vn-date":"unknown-preserved";
            plan.Origins.Add(new(evidence.Id(path),path,category,Promote(reasons)?"Eligible":"Quarantined",reasons.Distinct().ToArray(),creation,rule,SnapshotHash.Text(evidence.Records.TryGetValue(path,out var raw)?raw:e.GetRawText())));
        }
        List<string> Validate(JsonElement e,string path,string fields)
        {
            var reasons=new List<string>();if(evidence.Organization(S(e,"unit"),S(e,"bu"))==null)reasons.Add("organization_unresolved");
            if(Actor(S(e,"sale"))==null)reasons.Add("owner_unassigned_or_ambiguous");else if(!evidence.OwnerMatches(e))reasons.Add("owner_scope_unapproved");
            if(LegacyMappingEvidence.Creation(e)==null)reasons.Add("historical_creation_unknown");
            if(T(e,"updatedAt")==null)reasons.Add("source_updatedAt_unknown");
            if(e.EnumerateObject().Any(p=>!fields.Split(' ').Contains(p.Name)))reasons.Add("unknown_field_preserved_pending_review");
            if(S(e,"name").Trim().Length is <1 or >200)reasons.Add("name_bounds");
            return reasons;
        }
        void History(JsonElement e,string path,Guid parent,bool customer)
        {
            var ordinal=0;foreach(var l in LegacyProfile.A(e,"log"))
            {
                var date=D(l,"at")??throw new MigrationFault("legacy_history_date_invalid");var timestamp=T(l,"ts")??new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue),TimeSpan.FromHours(7)).ToUniversalTime();
                var id=path+"/log/"+ordinal++;
                b.History.Add(new(){Id=evidence.Id(id),LegacyId=id,CustomerId=customer?parent:null,OpportunityId=customer?null:parent,ActorId=Actor(S(l,"by")),ActorLabel=S(l,"by"),At=timestamp,BusinessDate=date,Action=S(l,"type"),Text=S(l,"txt")});
            }
        }
        foreach(var (path,e)in evidence.Docs.Where(p=>p.Key.StartsWith("customers/",StringComparison.Ordinal)))
        {
            var reasons=Validate(e,path,LegacyProfile.CustomerFields);var tax=new string(S(e,"taxCode").Where(char.IsAsciiDigit).ToArray());if(tax.Length is not(0 or 10 or 13))reasons.Add("tax_bounds");
            var org=evidence.Organization(S(e,"unit"),S(e,"bu"));
            if(org!=null&&b.Customers.Any(c=>c.CompanyId==org.CompanyId&&(c.NormalizedName==S(e,"name").Trim().ToLowerInvariant()||tax.Length>0&&c.TaxCode==tax)))reasons.Add("duplicate_customer_constraint");
            Origin(path,e,"customer",reasons);if(!Promote(reasons))continue;
            var c=new Customer{Id=evidence.Id(path),LegacyId=path,CompanyId=org!.CompanyId,BusinessUnitId=org.BusinessUnitId,ScopeKey=org.BusinessUnitId??Guid.Empty,OwnerId=Owner(e),Name=S(e,"name"),NormalizedName=S(e,"name").Trim().ToLowerInvariant(),TaxCode=tax,Phone=S(e,"phone"),Address=S(e,"address"),Industry=S(e,"industry"),Region=S(e,"region"),ContactName=S(e,"contact"),ContactPosition=S(e,"position"),ContactPhone=S(e,"contactPhone"),Email=S(e,"email"),Source=S(e,"src"),SourceDetail=S(e,"srcDetail"),Website=S(e,"website"),Note=S(e,"note"),CreatedAt=LegacyMappingEvidence.Creation(e)!.Value,CreatedBy=Actor(S(e,"createdBy")),UpdatedAt=T(e,"updatedAt")!.Value,UpdatedBy=Actor(S(e,"updatedBy")),Archived=B(e,"archived")};
            b.Customers.Add(c);History(e,path,c.Id,true);
        }
        foreach(var (path,e)in evidence.Docs.Where(p=>p.Key.StartsWith("deals/",StringComparison.Ordinal)))
        {
            var reasons=Validate(e,path,LegacyProfile.DealFields);var org=evidence.Organization(S(e,"unit"),S(e,"bu"));var customer=b.Customers.SingleOrDefault(c=>c.LegacyId=="customers/"+S(e,"cid"));
            if(customer==null)reasons.Add("customer_missing_or_quarantined");else if(org==null||customer.CompanyId!=org.CompanyId||customer.BusinessUnitId!=org.BusinessUnitId)reasons.Add("customer_scope_unapproved");
            if(!LegacyProfile.Stages.Contains(S(e,"stage")))reasons.Add("unknown_stage");
            if(LegacyProfile.A(e,"quotes").Any(q=>{try{Intech.Sales.Application.SalesService.Link(S(q,"link"));return false;}catch(SalesFault){return true;}}))reasons.Add("quote_external_link_unsafe");
            if(LegacyProfile.A(e,"cares").Any(c=>Actor(S(c,"by"))==null))reasons.Add("care_responsible_unresolved");
            Origin(path,e,"opportunity",reasons);if(!Promote(reasons))continue;
            var sameScopeCustomer=customer!=null&&org!=null&&customer.CompanyId==org.CompanyId&&customer.BusinessUnitId==org.BusinessUnitId?customer:null;
            var d=new Opportunity{Id=evidence.Id(path),LegacyId=path,CustomerId=sameScopeCustomer?.Id,CompanyId=org!.CompanyId,BusinessUnitId=org.BusinessUnitId,ScopeKey=org.BusinessUnitId??Guid.Empty,OwnerId=Owner(e),Name=S(e,"name"),Stage=S(e,"stage"),StageDate=D(e,"stageAt"),Value=M(e,"value"),CloseDate=D(e,"close"),Team=S(e,"team"),Service=S(e,"svc"),ContactName=S(e,"contactName"),ContactPosition=S(e,"contactPos"),ContactPhone=S(e,"contactPhone"),ContactEmail=S(e,"contactEmail"),Source=S(e,"src"),SourceDetail=S(e,"srcDetail"),Request=S(e,"request"),Note=S(e,"note"),ReceivedDate=D(e,"receivedAt"),ReceivedBy=Actor(S(e,"receivedBy")),CreatedAt=LegacyMappingEvidence.Creation(e)!.Value,CreatedBy=Actor(S(e,"createdBy")),UpdatedAt=T(e,"updatedAt")!.Value,UpdatedBy=Actor(S(e,"updatedBy")),NextAction=S(e,"next"),NextDate=D(e,"nextDate"),Evaluation=S(e,"eval"),EvaluatedDate=D(e,"evalAt"),EvaluatedBy=Actor(S(e,"evalBy")),EvaluationReason=S(e,"evalReason"),SurveyDate=D(e,"surveyDate"),DecisionMaker=S(e,"decider"),QuoteNo=S(e,"quoteNo"),QuoteDate=D(e,"quoteDate"),QuoteValue=M(e,"quoteValue"),ContractNo=S(e,"contractNo"),ContractValue=M(e,"contractValue"),WonDate=D(e,"wonDate"),LostReason=S(e,"lostReason"),LostTo=S(e,"lostTo"),CrmId=S(e,"crmId"),Classification=S(e,"classification").Length==0?null:S(e,"classification"),Archived=B(e,"archived")};
            if(e.TryGetProperty("nego",out var n)){d.PriceAsked=M(n,"priceAsk");d.PriceOffered=M(n,"priceOffer");d.PriceNote=S(n,"priceNote");d.PaymentAsked=S(n,"payAsk");d.PaymentOffered=S(n,"payOffer");d.WarrantyAsked=S(n,"warAsk");d.WarrantyOffered=S(n,"warOffer");d.NegotiationOther=S(n,"other");}
            b.Opportunities.Add(d);if(e.TryGetProperty("intake",out var i))b.Intakes.Add(new(){OpportunityId=d.Id,CustomerName=S(i,"customer"),ContactName=S(i,"contactName"),ContactPosition=S(i,"contactPos"),ContactPhone=S(i,"contactPhone"),ContactEmail=S(i,"contactEmail"),Source=S(i,"source"),Service=S(i,"svc"),Value=M(i,"value"),Request=S(i,"request"),Note=S(i,"note")});
            var ordinal=0;foreach(var q in LegacyProfile.A(e,"quotes")){var index=ordinal++;b.Quotes.Add(new(){Id=evidence.Id(path+"/quotes/"+index),OpportunityId=d.Id,Ordinal=ordinal,Number=S(q,"no"),Date=D(q,"date"),Amount=M(q,"value"),ExternalLink=S(q,"link"),Notes=S(q,"notes")});}
            if(ordinal==0&&(d.QuoteNo.Length>0||d.QuoteValue>0))b.Quotes.Add(new(){Id=evidence.Id(path+"/quotes/0"),OpportunityId=d.Id,Ordinal=1,Number=d.QuoteNo,Date=d.QuoteDate,Amount=d.QuoteValue});
            ordinal=0;foreach(var c in LegacyProfile.A(e,"cares")){var index=ordinal++;b.Cares.Add(new(){Id=evidence.Id(path+"/cares/"+index),OpportunityId=d.Id,Ordinal=ordinal,Date=D(c,"date")??throw new MigrationFault("care_date_invalid"),Type=S(c,"type"),ResponsibleId=Actor(S(c,"by"))!.Value,Content=S(c,"content"),NextAction=S(c,"next"),NextDate=D(c,"nextDate"),Completed=B(c,"done")});}
            History(e,path,d.Id,false);var times=b.History.Where(h=>h.OpportunityId==d.Id&&!h.Text.StartsWith("Chuyển từ CRM",StringComparison.Ordinal)).Select(h=>h.At).ToList();if(d.StageDate!=null)times.Add(new DateTimeOffset(d.StageDate.Value.ToDateTime(TimeOnly.MinValue),TimeSpan.FromHours(7)).ToUniversalTime());if(d.CrmId.Length==0)times.Add(d.CreatedAt);d.LastActivityAt=times.Count==0?null:times.Max();
        }
        foreach(var (path,raw)in evidence.Records.Where(p=>p.Key.StartsWith("cfg/",StringComparison.Ordinal)))plan.Configurations[path]=raw;
        if(evidence.Docs.TryGetValue("cfg/targets",out var targets))foreach(var year in targets.EnumerateObject())foreach(var person in year.Value.EnumerateObject())
        {
            var identity=evidence.Identity(person.Name);var org=identity is { } user?evidence.Organization(S(user,"co"),S(user,"bu")):null;var path="targets/"+year.Name+"/"+person.Name;
            if(identity==null||org==null){plan.Origins.Add(new(evidence.Id(path),path,"target","Quarantined",["target_owner_scope_unresolved"],null,"not-applicable",SnapshotHash.Text(person.Value.GetRawText())));continue;}
            var amounts=person.Value.EnumerateArray().ToArray();if(amounts.Length!=12||!int.TryParse(year.Name,out var y)||y<2000||y>2200)throw new MigrationFault("legacy_targets_invalid");
            for(var month=1;month<=12;month++){if(!LegacyProfile.Money(amounts[month-1],out var amount))throw new MigrationFault("legacy_target_money_invalid");b.Targets.Add(new(){Id=evidence.Id(path+"/"+month),CompanyId=org.CompanyId,BusinessUnitId=org.BusinessUnitId,OwnerId=Actor(S(identity.Value,"key"))!.Value,Year=y,Month=month,Amount=amount});}
        }
        if(snapshot.Artifacts.Any(a=>a.Name=="files.protected"))
        {
            var files=vault.ReadJson<SortedDictionary<string,string>>(snapshot.Id,"files.protected");var fileReport=MigrationFiles.Analyze(files,evidence.Records,evidence.Source);
            if(fileReport.Invalid>0||fileReport.MissingReferences>0)throw new MigrationFault("legacy_files_invalid_or_missing");
            foreach(var (key,raw)in files){using var json=JsonDocument.Parse(raw);var bytes=MigrationFiles.Decode(json.RootElement);var quoteIds=new List<Guid>();foreach(var (path,e)in evidence.Docs.Where(p=>p.Key.StartsWith("deals/",StringComparison.Ordinal))){var index=0;foreach(var q in LegacyProfile.A(e,"quotes")){if(LegacyProfile.A(q,"files").Any(f=>(f.ValueKind==JsonValueKind.String?f.GetString():S(f,"id"))==key))quoteIds.Add(evidence.Id(path+"/quotes/"+index));index++;}}plan.Files.Add(new(evidence.Id("files/"+key),key,SnapshotHash.Bytes(bytes),bytes.Length,S(json.RootElement,"type"),quoteIds.ToArray(),quoteIds.Count==0));}
        }
        return plan;
    }
}
