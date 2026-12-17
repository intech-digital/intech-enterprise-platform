using System.Text.Json;
using Intech.DataMigration;
using Xunit;

namespace Intech.UnitTests;

public sealed class LegacyMappingEvidenceTests
{
    private static JsonElement J(string value)=>JsonDocument.Parse(value).RootElement.Clone();
    private static LegacyMappingEvidence Evidence()=>new(new(){["cfg/units"]="{\"list\":[{\"code\":\"THIRD\",\"name\":\"Synthetic Third\",\"line\":\"BUILD\",\"loc\":\"NORTH\"}]}",["cfg/staff"]="{\"members\":[{\"key\":\"stable-key\",\"name\":\"Synthetic Actor\",\"username\":\"synthetic\",\"role\":\"sale\",\"co\":\"THIRD\",\"bu\":\"THIRD|BUILD|NORTH\"}]}"},"synthetic-source");
    [Fact]
    public void Composite_organization_uses_exact_catalog_and_stable_UUID_without_two_company_assumption()
    {
        var e=Evidence();var first=e.Organization("THIRD","THIRD|BUILD|NORTH");Assert.NotNull(first);Assert.NotNull(first.BusinessUnitId);Assert.Equal(first,e.Organization("THIRD","THIRD|BUILD|NORTH"));
        Assert.Equal(first.CompanyId,e.Organization("THIRD|BUILD|NORTH","")!.CompanyId);Assert.Null(e.Organization("UNKNOWN","THIRD|BUILD|NORTH"));Assert.Null(e.Organization("THIRD","THIRD|BUILD|WRONG"));Assert.Null(e.Organization("BGD",""));
    }
    [Fact]
    public void Ownership_resolves_unique_verified_staff_key_and_never_first_duplicate_name()
    {
        var e=Evidence();Assert.Equal("stable-key",LegacyMappingEvidence.S(e.Identity("Synthetic Actor")!.Value,"key"));Assert.True(e.OwnerMatches(J("{\"sale\":\"stable-key\",\"unit\":\"THIRD\",\"bu\":\"THIRD|BUILD|NORTH\"}")));Assert.Null(e.Identity(""));Assert.Null(e.Identity("Unknown Actor"));
        var duplicate=new LegacyMappingEvidence(new(){["cfg/units"]="{\"list\":[]}",["cfg/staff"]="{\"members\":[{\"key\":\"a\",\"name\":\"Same\"},{\"key\":\"b\",\"name\":\"Same\"}]}"},"synthetic-source");Assert.Null(duplicate.Identity("Same"));
    }
    [Theory]
    [InlineData("Tạo khách hàng","Khởi tạo khách hàng")]
    [InlineData("Chuyển giai đoạn","Tạo mới · Tiếp nhận")]
    public void Unique_explicit_creation_event_preserves_real_event_timestamp_with_business_date_provenance(string type,string text)
    {
        var record=JsonSerializer.SerializeToElement(new{log=new[]{new{at="2026-12-01",ts="2026-11-30T18:00:00Z",type,txt=text}}});Assert.Equal(new DateTimeOffset(2026,11,30,18,0,0,TimeSpan.Zero),LegacyMappingEvidence.Creation(record));
    }
    [Fact]
    public void Update_stage_or_earliest_arbitrary_event_never_substitutes_for_unknown_creation()
    {
        Assert.Null(LegacyMappingEvidence.Creation(J("{\"updatedAt\":\"2026-12-01T00:00:00Z\",\"stageAt\":\"2026-12-01\",\"log\":[{\"at\":\"2026-12-01\",\"ts\":\"2026-12-01T00:00:00Z\",\"type\":\"Cập nhật thông tin\"}]}")));
        Assert.Null(LegacyMappingEvidence.Creation(J("{\"log\":[{\"at\":\"2026-12-02\",\"ts\":\"2026-12-01T00:00:00Z\",\"type\":\"Tạo khách hàng\",\"txt\":\"Khởi tạo khách hàng\"}]}")));
    }
    [Fact]
    public void Target_fingerprint_detects_business_changes_while_decimal_scale_is_canonical()
    {
        Assert.Equal(LegacyApplicationImport.TargetHash(new{Value=1m}),LegacyApplicationImport.TargetHash(new{Value=1.00m}));Assert.NotEqual(LegacyApplicationImport.TargetHash(new{Value=1m}),LegacyApplicationImport.TargetHash(new{Value=2m}));
    }
    [Fact]
    public void Repeated_company_entries_keep_distinct_BUs_and_reserved_global_scope_is_not_a_company()
    {
        var e=new LegacyMappingEvidence(new(){["cfg/units"]="{\"list\":[{\"code\":\"SYN\",\"line\":\"A\",\"loc\":\"N\"},{\"code\":\"SYN\",\"line\":\"B\",\"loc\":\"S\"}]}"},"synthetic");
        var a=e.Organization("SYN","SYN|A|N")!;var b=e.Organization("SYN","SYN|B|S")!;Assert.Equal(a.CompanyId,b.CompanyId);Assert.NotEqual(a.BusinessUnitId,b.BusinessUnitId);
        var fault=Assert.Throws<MigrationFault>(()=>new LegacyMappingEvidence(new(){["cfg/units"]="{\"list\":[{\"code\":\"BGD\"}]}"},"synthetic"));Assert.Equal("reserved_bgd_catalog_requires_owner_decision",fault.Code);
    }
    [Fact]
    public void Duplicate_explicit_creation_events_do_not_pick_earliest_and_actor_absence_remains_nullable()
    {
        Assert.Null(LegacyMappingEvidence.Creation(J("{\"log\":[{\"type\":\"Tạo khách hàng\",\"txt\":\"Khởi tạo khách hàng\",\"at\":\"2026-12-01\",\"ts\":\"2026-12-01T00:00:00Z\"},{\"type\":\"Tạo khách hàng\",\"txt\":\"Khởi tạo khách hàng\",\"at\":\"2026-12-02\",\"ts\":\"2026-12-02T00:00:00Z\"}]}")));
        Assert.Null(Evidence().Identity("Historical actor outside roster"));
    }
    [Fact]
    public void Legacy_zero_threshold_defaults_are_respected_without_accepting_invalid_bounds()
    {
        Assert.Equal(new Intech.Sales.Application.ReportingSettings(),LegacyConfigurationMapping.EffectiveSettings(J("{\"dueDays\":0,\"slowHours\":0,\"staleDays\":0}")));
        Assert.Throws<MigrationFault>(()=>LegacyConfigurationMapping.EffectiveSettings(J("{\"dueDays\":1.5}")));
        Assert.Throws<Intech.Sales.Domain.SalesFault>(()=>LegacyConfigurationMapping.EffectiveSettings(J("{\"slowHours\":-1}")));
    }
    [Fact]
    public void Private_packet_includes_resolved_creation_provenance_and_handles_absent_intake()
    {
        var records=new SortedDictionary<string,string>(Evidence().Records){["customers/synthetic"]="{\"name\":\"Synthetic Customer\",\"unit\":\"THIRD\",\"bu\":\"THIRD|BUILD|NORTH\",\"sale\":\"Synthetic Actor\",\"log\":[{\"at\":\"2026-12-01\",\"ts\":\"2026-12-01T00:00:00Z\",\"type\":\"Tạo khách hàng\",\"txt\":\"Khởi tạo khách hàng\"}]}",["deals/synthetic"]="{\"name\":\"Synthetic Opportunity\",\"cid\":\"synthetic\",\"unit\":\"THIRD\",\"bu\":\"THIRD|BUILD|NORTH\",\"sale\":\"Synthetic Actor\",\"stage\":\"moi\",\"createdAt\":\"2026-12-01T00:00:00Z\"}"};
        var at=new DateTimeOffset(2026,12,16,0,0,0,TimeSpan.Zero);var snapshot=new SourceSnapshot(new string('a',32),"Synthetic",1,"test","qlkd:",at,at,new("Synthetic","qlkd:",true,true,0,[],[]),"Synthetic","Synthetic","synthetic-only",[],[],false,new string('b',64));
        var result=new LegacyMappingEvidence(records,"synthetic").Analyze(snapshot,new string('c',32));Assert.Single(result.Packet.Timestamps);Assert.Single(result.Packet.Relationships);
        Assert.Contains("unique-explicit-creation-event-ts-vn-date",JsonSerializer.Serialize(result.Packet.Timestamps),StringComparison.Ordinal);
    }
}
