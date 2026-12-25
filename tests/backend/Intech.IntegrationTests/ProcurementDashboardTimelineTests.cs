using Intech.Api.Procurement;
using Xunit;

namespace Intech.IntegrationTests;

public sealed class ProcurementDashboardTimelineTests
{
    [Theory]
    [InlineData(null, false, "OnTime")]
    [InlineData(719, false, "OnTime")]
    [InlineData(720, false, "Risk")]
    [InlineData(1440, false, "Risk")]
    [InlineData(1441, false, "Late")]
    [InlineData(10, true, "Risk")]
    public void Current_workflow_step_uses_legacy_thresholds(int? minutes, bool deliveryRisk, string expected)
    {
        var now = new DateTimeOffset(2026, 12, 24, 10, 0, 0, TimeSpan.Zero);
        var start = minutes.HasValue ? now.AddMinutes(-minutes.Value) : (DateTimeOffset?)null;
        Assert.Equal(expected, ProcurementOperationalReports.StepAge(now, start, deliveryRisk).ToString());
    }
}
