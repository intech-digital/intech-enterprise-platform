using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Intech.BuildingBlocks.Core;
using Intech.Notifications;
using Intech.Sales.Application;
using Intech.Sales.Automation;
using Intech.Sales.Domain;
using Intech.Sales.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace Intech.IntegrationTests;

[Trait("Category","Docker")]
public sealed class QualityPerformanceTests:IAsyncLifetime
{
    private readonly CoreFixture f=new();private readonly List<object> measurements=[];
    private SalesDbContext Db()=>new(new DbContextOptionsBuilder<SalesDbContext>().UseNpgsql(f.Pg.GetConnectionString(),n=>n.MigrationsHistoryTable("__SalesMigrationsHistory","sales")).Options);
    public async Task InitializeAsync(){await f.InitializeAsync();await using var db=Db();await db.Database.MigrateAsync();await using var n=new NotificationDbContext(new DbContextOptionsBuilder<NotificationDbContext>().UseNpgsql(f.Pg.GetConnectionString(),b=>b.MigrationsHistoryTable("__NotificationMigrationsHistory","notifications")).Options);await n.Database.MigrateAsync();}
    public Task DisposeAsync()=>f.DisposeAsync();
    public static string Artifact(string name){var d=new DirectoryInfo(AppContext.BaseDirectory);while(d!=null&&!File.Exists(Path.Combine(d.FullName,"Intech.slnx")))d=d.Parent;var root=d?.FullName??throw new InvalidOperationException("Repository unavailable");Directory.CreateDirectory(Path.Combine(root,"artifacts"));return Path.Combine(root,"artifacts",name);}
    private async Task Measure(string dataset,string operation,int count,int concurrency,Func<int,Task<bool>> action)
    {
        await action(-1);var values=new double[count];var errors=0;var watch=Stopwatch.StartNew();using var process=Process.GetCurrentProcess();var cpu=process.TotalProcessorTime;
        await Parallel.ForEachAsync(Enumerable.Range(0,count),new ParallelOptions{MaxDegreeOfParallelism=concurrency},async(i,_)=>{var t=Stopwatch.StartNew();try{if(!await action(i))Interlocked.Increment(ref errors);}catch{Interlocked.Increment(ref errors);}values[i]=t.Elapsed.TotalMilliseconds;});
        Array.Sort(values);double P(double p)=>values[Math.Min(count-1,(int)Math.Ceiling(count*p)-1)];measurements.Add(new{dataset,operation,count,concurrency,durationMs=watch.Elapsed.TotalMilliseconds,p50Ms=P(.5),p95Ms=count>=20?(double?)P(.95):null,p99Ms=count>=100?(double?)P(.99):null,errorCount=errors,requestsPerSecond=count/watch.Elapsed.TotalSeconds,processCpuMs=(process.TotalProcessorTime-cpu).TotalMilliseconds,processWorkingSetBytes=process.WorkingSet64});Assert.Equal(0,errors);
    }
    [Fact]
    public async Task Bounded_synthetic_workloads_characterize_API_queries_reports_alerts_and_Worker_backlog()
    {
        var user=await f.User();var co=CoreBootstrap.CompanyId("ISV");using var c=await f.Client("fixture-director",f.Changed);Guid firstCustomer=Guid.Empty,firstOpportunity=Guid.Empty;var previousCustomers=0;var previousOpportunities=0;
        foreach(var size in new[]{(Customers:24,Opportunities:45),(Customers:240,Opportunities:1200)})
        {
            await using(var db=Db()){
                var customers=new List<Customer>();for(var i=previousCustomers;i<size.Customers;i++)customers.Add(new(){CompanyId=co,OwnerId=user.Id,Name="QA synthetic "+i,NormalizedName="qa synthetic "+i,TaxCode=i.ToString("D10",System.Globalization.CultureInfo.InvariantCulture),Source="website",CreatedAt=new DateTimeOffset(2026,12,1,0,0,0,TimeSpan.Zero)});db.AddRange(customers);await db.SaveChangesAsync();var all=await db.Customers.OrderBy(x=>x.Id).Select(x=>x.Id).ToArrayAsync();firstCustomer=all[0];
                var rows=new List<Opportunity>();for(var i=previousOpportunities;i<size.Opportunities;i++)rows.Add(new(){CustomerId=all[i%all.Length],CompanyId=co,OwnerId=user.Id,Name="QA workload "+i,Stage=SalesRules.Stages[i%9],Value=1000000.01m,ContractValue=i%9==6?900000.99m:0,ContractNo=i%9==6?"QA-SYNTHETIC":"",WonDate=i%9==6?new DateOnly(2026,12,1):null,StageDate=new(2026,12,1),CreatedAt=new DateTimeOffset(2026,12,1,0,0,0,TimeSpan.Zero),CloseDate=new(2026,12,30),Service=SalesRules.Services[0],Team="IFS",Source="website",NextAction="Synthetic action",NextDate=new(2026,12,30)});db.AddRange(rows);await db.SaveChangesAsync();firstOpportunity=await db.Opportunities.Select(o=>o.Id).FirstAsync();
            }
            var dataset=size.Customers+"customers/"+size.Opportunities+"opportunities";
            foreach(var (name,url,count,concurrency)in new[]{("customer_list","/api/sales/customers?size=25",100,4),("customer_detail","/api/sales/customers/"+firstCustomer,40,4),("opportunity_list","/api/sales/opportunities?size=25",100,4),("opportunity_detail","/api/sales/opportunities/"+firstOpportunity,40,4),("pipeline","/api/sales/opportunities?stage=bao_gia&size=100",40,4),("dashboard","/api/sales/dashboard?year=2026&month=12",20,2),("alerts","/api/sales/actions?size=20",20,2),("inbox","/api/notifications?size=20",40,4)})
                await Measure(dataset,name,count,concurrency,async _=>{using var r=await c.GetAsync(url);await r.Content.ReadAsByteArrayAsync();return r.IsSuccessStatusCode;});
            await Measure(dataset,"draft_autosave",20,1,async i=>{using var r=await c.PostAsJsonAsync("/api/sales/drafts",new DraftInput(null,null,new(){{"name","QA synthetic draft "+i}}));return r.IsSuccessStatusCode;});
            await using(var core=f.Db())await using(var db=Db()){
                var access=new ReportAccess(core,db);var actor=await access.Actor(f.Director,"qa-performance");var service=new SalesService(db,core,TimeProvider.System);var alerts=new AlertEngine(db,service,TimeProvider.System);var reports=new SalesReports(db,core,service,TimeProvider.System,alerts);var engine=new ReportEngine(db,service,reports,alerts,TimeProvider.System);
                var def=new ReportDefinition("QA synthetic",co,null,false,[8],[1,2,3,4,5,6,7],"Asia/Ho_Chi_Minh",["sales","over"],[],[user.Id],[],"Synthetic","","",true,[],[]);
                await Measure(dataset,"report_generate_service",10,1,async _=>{await engine.Generate(def,actor,2026,12);return true;});
                var worker=new ReportCoordinator(db,access,engine,alerts,new SyntheticEmailTransport(new ConfigurationBuilder().Build()),TimeProvider.System,new ConfigurationBuilder().Build());
                var configuration=await worker.Configure(null,def,0,actor);for(var i=0;i<5;i++)await worker.Manual(configuration.Id,Guid.NewGuid(),actor);var before=await db.Set<ReportRun>().CountAsync(r=>r.State=="Pending");var recovery=Stopwatch.StartNew();while(await worker.GenerateOne()){}while(await worker.DispatchOne()){}var after=await db.Set<ReportRun>().CountAsync(r=>r.State=="Pending"||r.State=="Generated"||r.State=="Processing");measurements.Add(new{dataset,operation="worker_backlog",before,after,recoveryMs=recovery.Elapsed.TotalMilliseconds,transport="SyntheticFake"});Assert.Equal(0,after);
            }
            var planSql="EXPLAIN (ANALYZE,BUFFERS,FORMAT JSON) SELECT \"Id\" FROM sales.opportunities WHERE \"CompanyId\"=@co ORDER BY \"CreatedAt\" DESC,\"Id\" LIMIT 25";
            await using(var connection=new Npgsql.NpgsqlConnection(f.Pg.GetConnectionString())){await connection.OpenAsync();await using var cmd=new Npgsql.NpgsqlCommand(planSql,connection);cmd.Parameters.AddWithValue("co",co);using var plan=JsonDocument.Parse((string)(await cmd.ExecuteScalarAsync())!);measurements.Add(new{dataset,operation="postgres_query_plan",plan=plan.RootElement.Clone()});}
            previousCustomers=size.Customers;previousOpportunities=size.Opportunities;
        }
        await Measure("240customers/1200opportunities","login",10,1,async _=>{using var client=await f.Client();using var r=await client.PostAsJsonAsync("/api/auth/login",new{username="fixture-director",password=f.Changed});return r.StatusCode==HttpStatusCode.OK;});
        await using(var db=Db()){
            var version=(await db.Opportunities.SingleAsync(o=>o.Id==firstOpportunity)).Version;var r=await Task.WhenAll(Enumerable.Range(0,8).Select(_=>SalesPlatformTests.Command(c,HttpMethod.Post,"/api/sales/opportunities/"+firstOpportunity+"/reassign",new ReassignInput(user.Id,"QA synthetic concurrent reassignment"),version)));measurements.Add(new{operation="concurrent_updates",concurrency=8,success=r.Count(x=>x.StatusCode==HttpStatusCode.OK),conflicts=r.Count(x=>x.StatusCode==HttpStatusCode.PreconditionFailed)});Assert.Single(r,x=>x.StatusCode==HttpStatusCode.OK);Assert.Equal(7,r.Count(x=>x.StatusCode==HttpStatusCode.PreconditionFailed));
        }
        await File.WriteAllTextAsync(Artifact("phase09-performance.json"),JsonSerializer.Serialize(new{synthetic=true,transport="ASP.NET TestServer in-process HTTP + real loopback PostgreSQL; no Production SLA",cpuCount=Environment.ProcessorCount,os=System.Runtime.InteropServices.RuntimeInformation.OSDescription,runtime=System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription,measurements},new JsonSerializerOptions{WriteIndented=true}));
    }
}
