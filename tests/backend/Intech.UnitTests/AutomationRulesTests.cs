using Intech.BuildingBlocks.Core;
using Intech.Sales.Application;
using Intech.Sales.Automation;
using Intech.Sales.Domain;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace Intech.UnitTests;

public sealed class AutomationRulesTests
{
    private static ReportDefinition Definition()=>new("Synthetic",Guid.NewGuid(),null,true,[8,13,17],[1,2,3,4,5],"Asia/Ho_Chi_Minh",["sales","over"],["sale"],[],[],"Báo cáo {ngay}","Chào {ten}","Kết thúc",true,[],[]);
    [Theory][InlineData("2026-12-16T00:59:59Z",false)][InlineData("2026-12-16T01:00:00Z",true)][InlineData("2026-12-16T06:00:00Z",true)][InlineData("2026-12-16T10:59:59Z",true)][InlineData("2026-12-16T11:00:00Z",false)][InlineData("2026-12-19T01:00:00Z",false)]
    public void Schedule_observes_multiple_hours_weekdays_and_Vietnam_boundary(string utc,bool due)=>Assert.Equal(due,ReportCoordinator.Due(Definition(),DateTimeOffset.Parse("2026-12-01T00:00:00Z",System.Globalization.CultureInfo.InvariantCulture),DateTimeOffset.Parse(utc,System.Globalization.CultureInfo.InvariantCulture)));
    [Fact]
    public void Disabled_and_just_enabled_schedules_do_not_replay_previous_slots()
    {var time=DateTimeOffset.Parse("2026-12-16T01:30:00Z",System.Globalization.CultureInfo.InvariantCulture);Assert.False(ReportCoordinator.Due(Definition() with{Enabled=false},time.AddDays(-1),time));Assert.False(ReportCoordinator.Due(Definition(),time,time));Assert.True(ReportCoordinator.Due(Definition(),time,time.AddHours(5)));}
    [Fact]
    public void Alert_boundaries_are_strict_and_drafts_are_not_Opportunity_entities()
    {
        var now=DateTimeOffset.Parse("2026-12-16T01:00:00Z",System.Globalization.CultureInfo.InvariantCulture);var today=new DateOnly(2026,12,16);var d=new Opportunity{Stage="moi",Evaluation="theo",LastActivityAt=now.AddHours(-24),StageDate=today.AddDays(-30),NextAction="Synthetic plan",NextDate=today.AddDays(3),CloseDate=today};var settings=new ReportingSettings();
        Assert.Equal(["due"],AlertRules.Detect(d,now,today,settings));d.NextDate=null;Assert.Empty(AlertRules.Detect(d,now,today,settings));d.LastActivityAt=now.AddHours(-24).AddTicks(-1);Assert.Contains("inactive",AlertRules.Detect(d,now,today,settings));d.StageDate=today.AddDays(-31);Assert.Contains("stale",AlertRules.Detect(d,now,today,settings));d.NextDate=today.AddDays(-1);Assert.Contains("overdue_followup",AlertRules.Detect(d,now,today,settings));d.CloseDate=today.AddDays(-1);Assert.Contains("overdue_close",AlertRules.Detect(d,now,today,settings));d.Archived=true;Assert.Empty(AlertRules.Detect(d,now,today,settings));d.Archived=false;d.Stage="trung";Assert.Empty(AlertRules.Detect(d,now,today,settings));Assert.False(typeof(Opportunity).IsAssignableFrom(typeof(OpportunityDraft)));
    }
    [Fact]
    public void Stable_issue_and_delivery_identifiers_do_not_depend_on_display_names()
    {var id=Guid.NewGuid();Assert.Equal(AlertRules.Identity(id,"stale"),AlertRules.Identity(id,"stale"));Assert.NotEqual(AlertRules.Identity(id,"stale"),AlertRules.Identity(id,"due"));Assert.InRange(ReportCoordinator.RetryDelay(id,1).TotalSeconds,30,45);Assert.InRange(ReportCoordinator.RetryDelay(id,5).TotalSeconds,480,495);}
    [Fact]
    public void Custom_blocks_keep_same_name_UUIDs_distinct_and_totals_exact()
    {var a=Guid.NewGuid();var b=Guid.NewGuid();OwnerResult Row(Guid id)=>new(id,1,0,9007199254740993.01m,9007199254740993.01m,9007199254740993.01m,100m,200m,300m,1,10m,5m,100m);var rows=ReportEngine.Blocks([Row(a),Row(b)],[new("KhốiA",[a]),new("KhốiB",[b])]);Assert.Equal(18014398509481986.02m,rows.Single(r=>r.Total).MonthActual);Assert.Equal(a,rows[0].Members.Single());Assert.Equal(b,rows[1].Members.Single());}
    [Theory][InlineData(-1,24,30)][InlineData(31,24,30)][InlineData(3,0,30)][InlineData(3,721,30)][InlineData(3,24,0)][InlineData(3,24,366)]
    public void Invalid_thresholds_are_rejected(int due,int slow,int stale)=>Assert.Throws<SalesFault>(()=>AlertRules.Validate(new(due,slow,stale)));
    [Theory][InlineData("Development","SyntheticFake","127.0.0.1","intech_foundation")][InlineData("Production","Disabled","127.0.0.1","intech_test_0123456789abcdef0123456789abcdef")][InlineData("Test","SyntheticFake","example.invalid","intech_test_0123456789abcdef0123456789abcdef")][InlineData("Test","RealSmtp","127.0.0.1","intech_test_0123456789abcdef0123456789abcdef")][InlineData("Demo","LocalSmtpSink","127.0.0.1","intech_demo_0123456789abcdef0123456789abcdef")]
    public void Execution_guards_refuse_non_isolated_targets_and_unowned_sinks(string environment,string transport,string host,string database)
    {
        var cfg=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{{"ConnectionStrings:Postgres","Host="+host+";Database="+database},{"Reporting:Transport",transport},{"Reporting:WorkerEnabled","true"}}).Build();Assert.Throws<InvalidOperationException>(()=>ReportingRuntime.Validate(cfg,environment));
    }
}
