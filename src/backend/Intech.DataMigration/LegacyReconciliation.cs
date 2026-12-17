using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Core;
using Intech.Sales.Application;
using Intech.Sales.Automation;
using Intech.Sales.Domain;
using Intech.Sales.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Intech.DataMigration;

public sealed record ReconciliationDifference(string Category,string Key,string? Source,string? Target,string Classification);
public sealed record LegacyReconciliationSummary(string EvidenceId,int SourceCustomers,int SourceOpportunities,int ImportedCustomers,int ImportedOpportunities,
    int Scopes,int Periods,int VerifiedChecks,int MappingOrFinancialDifferences,int KnownPolicyDifferences,bool LegacyOfflineExecuted,bool ExactRowMoneyMatch,
    bool StructuredReportVerified,bool CompleteCoverage,string Status);
public static class LegacyReconciliation
{
    private sealed record Scope(Guid? Company,Guid? Unit,Guid? Owner)
    { public string Key=>Company+"/"+Unit+"/"+Owner; }
    private sealed class FrozenClock(DateTimeOffset value):TimeProvider{public override DateTimeOffset GetUtcNow()=>value;}
    private static string S(JsonElement e,string key)=>LegacyProfile.S(e,key);
    private static decimal Money(JsonElement e,string key)=>e.TryGetProperty(key,out var v)&&LegacyProfile.Money(v,out var m)?m:0;
    private static DateOnly WonDate(JsonElement e)
    {
        var text=S(e,"wonDate");if(text.Length==0)text=S(e,"stageAt");if(text.Length==0)text=S(e,"updatedAt");
        if(text.Length<10||!DateOnly.TryParseExact(text[..10],"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out var result))throw new MigrationFault("source_result_date_unknown");return result;
    }
    private static decimal WonValue(JsonElement e)=>Money(e,"contractValue")!=0?Money(e,"contractValue"):Money(e,"value");
    private static async Task<JsonElement> NativeLegacy(object input,string repositoryRoot,CancellationToken ct)
    {
        var script=Path.Combine(repositoryRoot,"tools","legacy-reference","offline-analysis.cjs");if(!File.Exists(script))throw new MigrationFault("legacy_oracle_missing");
        var info=new ProcessStartInfo("node"){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,WorkingDirectory=repositoryRoot};info.ArgumentList.Add(script);
        var systemRoot=Environment.GetEnvironmentVariable("SystemRoot");var runtimePath=Environment.GetEnvironmentVariable("PATH");info.Environment.Clear();if(systemRoot!=null)info.Environment["SystemRoot"]=systemRoot;if(runtimePath!=null)info.Environment["PATH"]=runtimePath;info.Environment["TZ"]="Asia/Ho_Chi_Minh";
        using var process=Process.Start(info)??throw new MigrationFault("legacy_oracle_unavailable");using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);timeout.CancelAfter(TimeSpan.FromSeconds(30));
        try
        {
            var error=process.StandardError.BaseStream.CopyToAsync(Stream.Null,timeout.Token);var writer=Task.Run(async()=>{await process.StandardInput.WriteAsync(JsonSerializer.Serialize(input).AsMemory(),timeout.Token);process.StandardInput.Close();},timeout.Token);
            using var output=new MemoryStream();var buffer=new byte[16384];int length;while((length=await process.StandardOutput.BaseStream.ReadAsync(buffer,timeout.Token))>0){if(output.Length+length>40*1024*1024)throw new MigrationFault("legacy_oracle_output_budget");output.Write(buffer,0,length);}
            await Task.WhenAll(error,writer);await process.WaitForExitAsync(timeout.Token);if(process.ExitCode!=0)throw new MigrationFault("legacy_oracle_failed");using var json=JsonDocument.Parse(output.ToArray());return json.RootElement.Clone();
        }
        catch{if(!process.HasExited)process.Kill(entireProcessTree:true);throw new MigrationFault("legacy_oracle_failed_safely");}
    }
    public static async Task<LegacyReconciliationSummary> Compare(ProtectedWorkspace vault,LegacyImportPlan plan,string connection,string repositoryRoot,DateTimeOffset referenceUtc,bool onlyReferencePeriod=false,CancellationToken ct=default)
    {
        var dbConfig=new Npgsql.NpgsqlConnectionStringBuilder(connection);if(!LocalSafety.IsLoopback(dbConfig.Host)||!System.Text.RegularExpressions.Regex.IsMatch(dbConfig.Database??"","^intech_(migration|restore)_[a-f0-9]{32}$"))throw new MigrationFault("reconciliation_target_denied");
        await using var sales=new SalesDbContext(new DbContextOptionsBuilder<SalesDbContext>().UseNpgsql(connection,n=>n.MigrationsHistoryTable("__SalesMigrationsHistory","sales")).Options);
        await using var core=new FoundationDbContext(new DbContextOptionsBuilder<FoundationDbContext>().UseNpgsql(connection).Options);
        var actual=await sales.Opportunities.AsNoTracking().ToArrayAsync(ct);var customers=await sales.Customers.AsNoTracking().ToArrayAsync(ct);var targets=await sales.Targets.AsNoTracking().ToArrayAsync(ct);
        var source=plan.Batch.Opportunities.ToDictionary(d=>d.Id,d=>plan.Evidence.Docs[d.LegacyId!]);var differences=new List<ReconciliationDifference>();var checks=0;
        var policyDifferences=new HashSet<string>();if(!plan.Summary().Complete)policyDifferences.Add("Approved quarantine excludes source records; comparisons cover promoted subset only");
        void Check(string category,string key,object? expected,object? observed,string classification="Mapping/financial discrepancy")
        {
            checks++;var a=Convert.ToString(expected,CultureInfo.InvariantCulture);var b=Convert.ToString(observed,CultureInfo.InvariantCulture);
            if(expected is decimal x&&observed is decimal y?x!=y:a!=b)differences.Add(new(category,key,a,b,classification));
        }
        Check("customer_count","promoted",plan.Batch.Customers.Count,customers.Length);Check("opportunity_count","promoted",plan.Batch.Opportunities.Count,actual.Length);
        Check("quote_count","promoted",plan.Batch.Quotes.Count,await sales.Quotes.CountAsync(ct));
        Check("care_count","promoted",plan.Batch.Cares.Count,await sales.Cares.CountAsync(ct));
        Check("history_count","promoted",plan.Batch.History.Count,await sales.History.CountAsync(ct));
        foreach(var quote in await sales.Quotes.AsNoTracking().ToArrayAsync(ct))Check("quote_amount",quote.Id.ToString(),plan.Batch.Quotes.Single(q=>q.Id==quote.Id).Amount,quote.Amount);
        foreach(var user in await core.Users.AsNoTracking().ToArrayAsync(ct))
        {
            Check("identity_inactive",user.Id.ToString(),false,user.Active);Check("identity_role",user.Id.ToString(),"viewer",user.Role);
            var disabled=new SalesActor(user,[],"offline-disabled-identity-check");var restricted=new SalesService(sales,core,new FrozenClock(referenceUtc));
            Check("inactive_authorization",user.Id.ToString(),0,await restricted.Opportunities(disabled).CountAsync(ct));
        }
        Check("credentials","disabled",0,await core.Set<Credential>().CountAsync(ct));
        // Fixed table names only. Read-only analysis must never materialize schedules, alerts or outbound work.
        await using(var safety=new Npgsql.NpgsqlConnection(connection))
        {
            await safety.OpenAsync(ct);foreach(var table in new[]{"identity.sessions","reporting.configurations","reporting.alert_issues","reporting.runs","reporting.snapshots","reporting.deliveries","reporting.delivery_attempts","notifications.policies","notifications.events","notifications.inbox","notifications.subscriptions","notifications.deliveries","notifications.delivery_attempts"})
            {await using var count=new Npgsql.NpgsqlCommand("SELECT count(*) FROM "+table,safety);Check("suppression",table,0,Convert.ToInt32(await count.ExecuteScalarAsync(ct),CultureInfo.InvariantCulture));}
        }
        foreach(var row in actual)
        {
            if(!source.TryGetValue(row.Id,out var e)){differences.Add(new("unknown_target_record",row.Id.ToString(),null,null,"Mapping/financial discrepancy"));continue;}
            foreach(var key in new[]{"value","quoteValue","contractValue"})Check("exact_money",row.Id+"/"+key,Money(e,key),key=="value"?row.Value:key=="quoteValue"?row.QuoteValue:row.ContractValue);
            if(e.TryGetProperty("nego",out var n)){Check("negotiation",row.Id+"/asked",Money(n,"priceAsk"),row.PriceAsked);Check("negotiation",row.Id+"/offered",Money(n,"priceOffer"),row.PriceOffered);}
        }
        var rowMoneyMatch=differences.Count==0;
        var clock=new FrozenClock(referenceUtc);var actor=new SalesActor(new CoreUser{Id=Guid.NewGuid(),Username="offline-migration-analysis",Role="director",Active=true},[],"offline-migration-reconciliation");
        // In-process authorized operator analysis; no HTTP host, real employee session, or persisted operator account.
        var service=new SalesService(sales,core,clock);var alerts=new AlertEngine(sales,service,clock);var reports=new SalesReports(sales,core,service,clock,alerts);var engine=new ReportEngine(sales,service,reports,alerts,clock);
        var today=SalesRules.VietnamDate(referenceUtc);var years=targets.Select(t=>t.Year).Concat([today.Year]).Distinct().Order().ToArray();
        if(years.Length>5)throw new MigrationFault("reconciliation_period_budget");
        var periods=onlyReferencePeriod?new[]{(today.Year,today.Month)}:years.SelectMany(y=>Enumerable.Range(1,12).Select(m=>(Year:y,Month:m))).ToArray();
        var scopes=new List<Scope>{new(null,null,null)};scopes.AddRange(plan.Batch.Companies.Select(c=>new Scope(c.Id,null,null)));scopes.AddRange(plan.Units.Select(u=>new Scope(u.CompanyId,u.Id,null)));
        scopes.AddRange(actual.Select(d=>new Scope(null,null,d.OwnerId)).Concat(targets.Select(t=>new Scope(null,null,t.OwnerId))).Distinct());scopes.AddRange(actual.Select(d=>new Scope(d.CompanyId,d.BusinessUnitId,d.OwnerId)).Distinct());scopes=scopes.Distinct().ToList();
        if(scopes.Count*periods.Length>500)throw new MigrationFault("reconciliation_scope_budget");
        var jobs=new List<object>();var dashboards=new List<object>();var alertResults=new Dictionary<string,AlertFinding[]>();var jobScopes=new Dictionary<string,(Scope Scope,int Year,int Month,Dashboard Dashboard)>();
        foreach(var scope in scopes)foreach(var (year,month)in periods)
        {
            var key=scope.Key+"/"+year+"-"+month;var selected=actual.Where(d=>(scope.Company==null||d.CompanyId==scope.Company)&&(scope.Unit==null||d.BusinessUnitId==scope.Unit)&&(scope.Owner==null||d.OwnerId==scope.Owner)).ToArray();var src=selected.Select(d=>source[d.Id]).ToArray();
            var dashboard=await reports.Dashboard(actor,year,month,scope.Company,scope.Unit,scope.Owner);dashboards.Add(new{key,dashboard});jobScopes[key]=(scope,year,month,dashboard);
            var start=new DateOnly(year,1,1);var monthStart=new DateOnly(year,month,1);var monthEnd=monthStart.AddMonths(1);
            Check("stage_count",key,src.Length,dashboard.Stages.Sum(s=>s.Count));foreach(var stage in LegacyProfile.Stages)Check("stage_distribution",key+"/"+stage,src.Count(e=>S(e,"stage")==stage),dashboard.Stages.SingleOrDefault(s=>s.Key==stage)?.Count??0);
            Check("open_pipeline",key,src.Where(e=>SalesRules.Open.Take(5).Contains(S(e,"stage"))).Sum(e=>Money(e,"value")),dashboard.ActivePipeline);Check("waiting",key,src.Where(e=>S(e,"stage")=="ket_thuc").Sum(e=>Money(e,"value")),dashboard.WaitingValue);
            var won=src.Where(e=>S(e,"stage")=="trung").ToArray();Check("won_month",key,won.Where(e=>WonDate(e)>=monthStart&&WonDate(e)<monthEnd).Sum(WonValue),dashboard.WonValue);
            var scopeTargets=targets.Where(t=>(scope.Company==null||t.CompanyId==scope.Company)&&(scope.Unit==null||t.BusinessUnitId==scope.Unit)&&(scope.Owner==null||t.OwnerId==scope.Owner)&&t.Year==year).ToArray();
            Check("target_month",key,scopeTargets.Where(t=>t.Month==month).Sum(t=>t.Amount),dashboard.Salespeople.Sum(p=>p.MonthTarget));Check("target_ytd",key,scopeTargets.Where(t=>t.Month<=month).Sum(t=>t.Amount),dashboard.Salespeople.Sum(p=>p.YtdTarget));
            Check("revenue_ytd",key,won.Where(e=>WonDate(e)>=start&&WonDate(e)<monthEnd).Sum(WonValue),dashboard.Salespeople.Sum(p=>p.YtdActual));Check("revenue_year",key,won.Where(e=>WonDate(e).Year==year).Sum(WonValue),dashboard.Salespeople.Sum(p=>p.YearActual));
            var date=year==today.Year&&month==today.Month?today:monthEnd.AddDays(-1);
            alertResults[key]=await alerts.Current(actor,scope.Company,scope.Unit,scope.Owner,date);
            var lost=src.Where(e=>S(e,"stage")=="mat").ToArray();DateOnly LostDate(JsonElement e){var value=S(e,"stageAt");if(value.Length==0)value=S(e,"updatedAt");return DateOnly.ParseExact(value[..10],"yyyy-MM-dd",CultureInfo.InvariantCulture);}
            var wonCount=won.Count(e=>WonDate(e)>=monthStart&&WonDate(e)<monthEnd);var lostCount=lost.Count(e=>LostDate(e)>=monthStart&&LostDate(e)<monthEnd);
            Check("won_count",key,wonCount,dashboard.Won);Check("lost_count",key,lostCount,dashboard.Lost);Check("win_rate",key,SalesRules.WinRate(wonCount,lostCount),dashboard.WinRate);
            var sourceCustomers=plan.Batch.Customers.Where(c=>(scope.Company==null||c.CompanyId==scope.Company)&&(scope.Unit==null||c.BusinessUnitId==scope.Unit)&&(scope.Owner==null||c.OwnerId==scope.Owner)).ToArray();
            Check("customer_statistics",key,sourceCustomers.Count(c=>!c.Archived),dashboard.CustomerCount);
            foreach(var group in sourceCustomers.Where(c=>!c.Archived&&c.CreatedAt.Year==year).GroupBy(c=>c.CreatedAt.Month))Check("customer_newness",key+"/"+group.Key,group.Count(),dashboard.CustomerMonths.SingleOrDefault(g=>g.Key==group.Key.ToString(CultureInfo.InvariantCulture))?.Count??0);
            foreach(var group in src.GroupBy(e=>S(e,"svc"))){var stats=dashboard.ServiceStats.SingleOrDefault(g=>g.Key==group.Key);Check("service_won_value",key+"/"+group.Key,group.Where(e=>S(e,"stage")=="trung").Sum(WonValue),stats?.WonValue??0);}
            var documents=selected.Select(d=>{var node=JsonNode.Parse(source[d.Id].GetRawText())!.AsObject();node["_migrationRef"]=d.Id.ToString();return node;}).ToArray();jobs.Add(new{key,date=date.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture),deals=documents});
        }
        var config=plan.Evidence.Docs.GetValueOrDefault("cfg/app");var targetDocument=plan.Evidence.Docs.GetValueOrDefault("cfg/targets");var names=plan.Evidence.Staff.Select(m=>S(m,"name")).Distinct().ToArray();
        var native=await NativeLegacy(new{referenceUtc=referenceUtc.ToString("O"),targets=targetDocument,names,config,jobs},repositoryRoot,ct);
        foreach(var job in native.GetProperty("result").EnumerateArray())
        {
            var key=job.GetProperty("key").GetString()!;var (scope,year,month,dashboard)=jobScopes[key];
            foreach(var row in job.GetProperty("sales").EnumerateArray())
            {
                var identity=plan.Evidence.Identity(S(row,"name"));if(identity==null)continue;var user=plan.Evidence.Id("users/"+S(identity.Value,"key"));if(scope.Owner!=null&&scope.Owner!=user)continue;
                var target=dashboard.Salespeople.SingleOrDefault(p=>p.OwnerId==user);if(target==null){if(Money(row,"mAct")!=0||Money(row,"yAct")!=0)Check("legacy_missing_owner",key+"/"+user,true,false);continue;}
                Check("legacy_month",key+"/"+user,Money(row,"mAct"),target.MonthActual);Check("legacy_ytd",key+"/"+user,Money(row,"yAct"),target.YtdActual);
                var membership=plan.Batch.Memberships.SingleOrDefault(m=>m.UserId==user);
                if(membership!=null&&(scope.Company==null||scope.Company==membership.CompanyId)&&(scope.Unit==null||scope.Unit==membership.BusinessUnitId)){Check("legacy_target_month",key+"/"+user,Money(row,"mTg"),target.MonthTarget);Check("legacy_target_ytd",key+"/"+user,Money(row,"yTg"),target.YtdTarget);}
            }
            foreach(var row in job.GetProperty("team").EnumerateArray())
            {
                var identity=plan.Evidence.Identity(S(row,"name"));if(identity==null)continue;var user=plan.Evidence.Id("users/"+S(identity.Value,"key"));var person=dashboard.Salespeople.SingleOrDefault(p=>p.OwnerId==user);if(person==null)continue;
                Check("legacy_owner_open",key+"/"+user,Money(row,"open"),(decimal)person.Open);Check("legacy_owner_pipeline",key+"/"+user,Money(row,"openVal"),person.Pipeline);Check("legacy_owner_near",key+"/"+user,Money(row,"nearVal"),person.NearValue);Check("legacy_owner_slow",key+"/"+user,Money(row,"slow"),(decimal)person.Slow);
                if(Money(row,"yTg")==person.YtdTarget)Check("legacy_achievement_risk",key+"/"+user,S(row,"risk"),person.Risk);
            }
            foreach(var row in job.GetProperty("issues").EnumerateArray())
            {
                var opportunityId=Guid.Parse(S(row,"id"));var expected=row.GetProperty("categories").EnumerateArray().Select(v=>v.GetString()!).Distinct().Order().ToArray();var findings=alertResults[key].Where(f=>f.OpportunityId==opportunityId).ToArray();var observed=findings.Where(f=>f.Category is "over" or "due" or "stale").Select(f=>f.Category).Distinct().Order().ToArray();
                Check("legacy_alert_categories",key+"/"+opportunityId,string.Join(',',expected),string.Join(',',observed));
                foreach(var finding in findings.Where(f=>f.Category=="none"))policyDifferences.Add(finding.Code=="unassigned"?"Inactive migration identities produce unassigned advisory; no automatic assignment or dispatch":"Target additional advisory: "+finding.Code);
            }
        }
        var structured=new List<object>();foreach(var company in plan.Batch.Companies)
        {
            var definition=new ReportDefinition("Offline migration verification",company.Id,null,false,[],[],"Asia/Ho_Chi_Minh",["over","due","stale","sales"],[],[],[],"","","",true,[],[]);
            var report=await engine.Generate(definition,actor,today.Year,today.Month);var expected=await reports.Dashboard(actor,today.Year,today.Month,company.Id,null,null);Check("structured_report",company.Id.ToString(),expected.WonValue,report.Metrics.WonValue);Check("structured_pipeline",company.Id.ToString(),expected.ActivePipeline,report.Metrics.ActivePipeline);structured.Add(report);
        }
        var id=vault.NewSnapshot();vault.WriteJson(id,"reconciliation-detail.protected",new{snapshot=plan.Snapshot.Id,plan.SnapshotChecksum,mappingVersion=LegacyMappingEvidence.Version,referenceUtc,differences,dashboards,structured,native,policyDifferences});
        var material=differences.Count(d=>d.Classification=="Mapping/financial discrepancy");return new(id,plan.Summary().SourceCustomers,plan.Summary().SourceOpportunities,customers.Length,actual.Length,scopes.Count,periods.Length,checks,material,policyDifferences.Count,true,rowMoneyMatch,true,plan.Summary().Complete,material==0?plan.Summary().Complete?"MATCHED":"MATCHED PROMOTED SUBSET; FULL COVERAGE PARTIAL":"BLOCKED DISCREPANCIES");
    }
}
