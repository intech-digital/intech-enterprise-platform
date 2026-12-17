using Intech.Sales.Domain;
using Xunit;

namespace Intech.UnitTests;

public sealed class SalesRulesTests
{
    public static IEnumerable<object[]> Allowed() => SalesRules.Transitions.SelectMany(p => p.Value.Select(to => new object[] { p.Key, to }));
    [Theory][MemberData(nameof(Allowed))]
    public void All_explicit_forward_backward_and_reopen_edges_are_supported(string from, string to)
    {
        var d = new Opportunity { Stage = from, Evaluation = "theo", EvaluationReason = "Synthetic documented reason", SurveyDate = new(2026, 12, 1), ContractNo = "SYN-001", ContractValue = 100, WonDate = new(2026, 12, 1), LostReason = "Khác" };
        if (to == "khong_cs") d.Evaluation = "bo";
        SalesRules.Transition(d, to, [new QuoteRound { Amount = 100, Ordinal = 1 }]);
    }
    [Theory][InlineData("moi", "trung")][InlineData("trung", "moi")][InlineData("mat", "cham_soc")][InlineData("unknown", "moi")]
    public void Illegal_edges_have_stable_error(string from, string to) => Assert.Equal("invalid_transition", Assert.Throws<SalesFault>(() => SalesRules.Transition(new Opportunity { Stage = from }, to, [])).Code);
    [Fact]
    public void Transition_prerequisites_and_latest_array_round_are_enforced()
    {
        Assert.Equal("evaluation_required", Assert.Throws<SalesFault>(() => SalesRules.Transition(new Opportunity(), "khao_sat", [])).Code);
        Assert.Equal("survey_required", Assert.Throws<SalesFault>(() => SalesRules.Transition(new Opportunity { Stage = "khao_sat" }, "bao_gia", [])).Code);
        Assert.Equal("latest_quote_required", Assert.Throws<SalesFault>(() => SalesRules.Transition(new Opportunity { Stage = "bao_gia" }, "cham_soc", [new() { Amount = 100, Ordinal = 1 }, new() { Amount = 0, Ordinal = 2 }])).Code);
        Assert.Equal("won_result_required", Assert.Throws<SalesFault>(() => SalesRules.Transition(new Opportunity { Stage = "ket_thuc" }, "trung", [])).Code);
        Assert.Equal("no_follow_reason", Assert.Throws<SalesFault>(() => SalesRules.Transition(new Opportunity(), "khong_cs", [])).Code);
    }
    [Fact]
    public void Quote_order_and_value_precedence_match_saveDeal()
    {
        var d = new Opportunity { Stage = "bao_gia", Value = 1, PriceOffered = 80 };
        var qs = new[] { new QuoteRound { Ordinal = 1, Date = new(2026, 12, 10), Amount = 100 }, new QuoteRound { Ordinal = 2, Date = new(2026, 1, 1), Amount = 90 }, new QuoteRound { Ordinal = 3, Amount = 0 }, new QuoteRound { Ordinal = 4, Amount = 999, Deleted = true } };
        SalesRules.Recalculate(d, qs, "khao_sat"); Assert.Equal(90m, d.Value); Assert.Equal(new DateOnly(2026, 1, 1), d.QuoteDate);
        d.Stage = "cham_soc"; SalesRules.Recalculate(d, qs, "bao_gia"); Assert.Equal(90m, d.Value);
        SalesRules.Recalculate(d, qs, "cham_soc"); Assert.Equal(80m, d.Value);
    }
    [Fact]
    public void Decimal_precision_dates_and_legacy_fallback_are_explicit()
    {
        Assert.Equal(9007199254740993.01m, SalesRules.Money(9007199254740993.01m));
        Assert.Throws<SalesFault>(() => SalesRules.Money(.001m)); Assert.Throws<SalesFault>(() => SalesRules.Money(-1));
        Assert.Equal(new DateOnly(2027, 1, 1), SalesRules.VietnamDate(DateTimeOffset.Parse("2026-12-31T17:00:00Z", System.Globalization.CultureInfo.InvariantCulture)));
        Assert.Equal(new DateOnly(2026, 12, 31), SalesRules.VietnamDate(DateTimeOffset.Parse("2026-12-31T16:59:59Z", System.Globalization.CultureInfo.InvariantCulture)));
        Assert.Equal(13m, SalesRules.WinRate(1, 7)); Assert.Null(SalesRules.WinRate(0, 0));
        Assert.Equal(10m, SalesRules.WonValue(new Opportunity { Value = 10, ContractValue = 0 }));
    }
    [Fact]
    public void Contact_tax_and_link_validation_reject_invalid_inputs()
    {
        Assert.Equal("0123456789001", SalesRules.Tax("0123456789-001")); Assert.Throws<SalesFault>(() => SalesRules.Tax("123"));
        Assert.Throws<SalesFault>(() => SalesRules.Phone("0123")); Assert.Throws<SalesFault>(() => SalesRules.Email("invalid", true));
        Assert.Throws<SalesFault>(() => Intech.Sales.Application.SalesService.Link("javascript:alert(1)"));
    }
}
