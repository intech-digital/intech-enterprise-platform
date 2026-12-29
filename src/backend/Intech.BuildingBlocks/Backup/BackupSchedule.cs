using Intech.BuildingBlocks.Core;

namespace Intech.BuildingBlocks.Backup;

public static class BackupSchedule
{
    public static readonly TimeSpan Zone = TimeSpan.FromHours(7);

    // Latest promised instant at or before now. Older missed slots collapse into this one catch-up run.
    public static DateTimeOffset Previous(BackupPolicy policy, DateTimeOffset now)
    {
        var local = now.ToOffset(Zone);
        var midnight = new DateTimeOffset(local.Date, Zone);
        if (policy.Frequency == "hourly")
        {
            var slot = midnight.AddHours(local.Hour).AddMinutes(policy.MinuteOfDay % 60);
            return slot > now ? slot.AddHours(-1) : slot;
        }
        var today = midnight.AddMinutes(policy.MinuteOfDay);
        if (today > now) today = today.AddDays(-1);
        return policy.Frequency == "weekly" ? today.AddDays(-(((int)today.DayOfWeek - policy.DayOfWeek + 7) % 7)) : today;
    }
    public static DateTimeOffset Next(BackupPolicy policy, DateTimeOffset now) =>
        Previous(policy, now) + (policy.Frequency switch { "hourly" => TimeSpan.FromHours(1), "weekly" => TimeSpan.FromDays(7), _ => TimeSpan.FromDays(1) });
    public static string SlotKey(DateTimeOffset slot) => "schedule:" + slot.ToOffset(Zone).ToString("yyyy-MM-ddTHH:mm", System.Globalization.CultureInfo.InvariantCulture);

    public static BackupPackage[] Expired(IReadOnlyCollection<BackupPackage> packages, BackupPolicy policy, DateTimeOffset now)
    {
        var live = packages.Where(row => row.State == "available").OrderByDescending(row => row.CreatedAt).ToArray();
        var keep = new HashSet<Guid>();
        // Never remove the newest package, the newest verified one or the newest one proven by a restore test.
        foreach (var newest in new[] { live.FirstOrDefault(), live.FirstOrDefault(row => row.VerifiedAt != null), live.FirstOrDefault(row => row.RestoreTestedAt != null) })
            if (newest is not null) keep.Add(newest.Id);
        var scheduled = live.Where(row => row.Trigger == "schedule").ToArray();
        keep.UnionWith(scheduled.Where(row => row.CreatedAt > now.AddDays(-1)).Select(row => row.Id));
        void Generation(DateTimeOffset from, Func<DateTimeOffset, string> period) =>
            keep.UnionWith(scheduled.Where(row => row.CreatedAt >= from).GroupBy(row => period(row.CreatedAt.ToOffset(Zone))).Select(group => group.First().Id));
        Generation(now.AddDays(-policy.DailyDays), day => day.ToString("yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture));
        Generation(now.AddDays(-7 * policy.WeeklyWeeks), day => System.Globalization.ISOWeek.GetYear(day.DateTime) + "W" + System.Globalization.ISOWeek.GetWeekOfYear(day.DateTime));
        Generation(now.AddMonths(-policy.MonthlyMonths), day => day.ToString("yyyyMM", System.Globalization.CultureInfo.InvariantCulture));
        return live.Where(row => !keep.Contains(row.Id) && (row.Trigger == "schedule" || row.RetainUntil < now)).ToArray();
    }
}
