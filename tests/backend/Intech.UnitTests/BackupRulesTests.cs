using System.Security.Cryptography;
using System.Text;
using Intech.BuildingBlocks.Backup;
using Intech.BuildingBlocks.Core;
using Xunit;

namespace Intech.UnitTests;

public sealed class BackupRulesTests
{
    private static DateTimeOffset Vn(int month, int day, int hour, int minute = 0) => new(2027, month, day, hour, minute, 0, TimeSpan.FromHours(7));

    [Fact]
    public void Schedule_uses_company_time_and_collapses_missed_slots_into_the_latest_one()
    {
        var daily = new BackupPolicy();
        Assert.Equal(Vn(3, 10, 2), BackupSchedule.Previous(daily, Vn(3, 10, 2)));
        Assert.Equal(Vn(3, 9, 2), BackupSchedule.Previous(daily, Vn(3, 10, 1, 59)));
        Assert.Equal(Vn(3, 11, 2), BackupSchedule.Next(daily, Vn(3, 10, 23).ToUniversalTime()));
        var weekly = new BackupPolicy { Frequency = "weekly", DayOfWeek = 1, MinuteOfDay = 60 };
        Assert.Equal(Vn(3, 8, 1), BackupSchedule.Previous(weekly, Vn(3, 14, 23)));
        Assert.Equal(Vn(3, 1, 1), BackupSchedule.Previous(weekly, Vn(3, 8, 0, 59)));
        var hourly = new BackupPolicy { Frequency = "hourly", MinuteOfDay = 15 };
        Assert.Equal(Vn(3, 9, 23, 15), BackupSchedule.Previous(hourly, Vn(3, 10, 0, 14)));
        Assert.Equal("schedule:2027-03-10T02:00", BackupSchedule.SlotKey(Vn(3, 10, 2).ToUniversalTime()));
    }

    [Fact]
    public void Retention_keeps_generations_and_never_the_last_recoverable_package()
    {
        var now = Vn(6, 30, 12);
        var packages = Enumerable.Range(0, 400).Select(day => new BackupPackage { Trigger = "schedule", CreatedAt = now.AddDays(-day).AddHours(-10), VerifiedAt = now }).ToList();
        var expired = BackupSchedule.Expired(packages, new BackupPolicy(), now);
        var kept = packages.Except(expired).ToArray();
        Assert.All(packages.Take(14), row => Assert.Contains(row, kept));
        Assert.InRange(kept.Length, 14 + 6 + 10, 14 + 8 + 13);
        Assert.DoesNotContain(kept, row => row.CreatedAt < now.AddMonths(-12));

        var proven = new BackupPackage { Trigger = "manual", CreatedAt = now.AddYears(-2), RetainUntil = now.AddYears(-1), VerifiedAt = now, RestoreTestedAt = now };
        var outdated = new BackupPackage { Trigger = "manual", CreatedAt = now.AddYears(-1), RetainUntil = now.AddDays(-1), VerifiedAt = now };
        var forever = new BackupPackage { Trigger = "manual", CreatedAt = now.AddYears(-3), VerifiedAt = now };
        Assert.Equal([outdated], BackupSchedule.Expired([.. packages.Take(1), proven, outdated, forever], new BackupPolicy(), now));
        Assert.Empty(BackupSchedule.Expired([outdated], new BackupPolicy(), now));
    }

    [Fact]
    public async Task Package_round_trips_and_rejects_every_change_truncation_and_foreign_key()
    {
        var key = new BackupKey("synthetic-key-01", RandomNumberGenerator.GetBytes(32));
        var large = RandomNumberGenerator.GetBytes(3 * 1024 * 1024 + 17);
        using var output = new MemoryStream();
        var header = new BackupHeader(Guid.NewGuid(), DateTimeOffset.UtcNow, "Test", "intech_test", key.Id, RandomNumberGenerator.GetBytes(32));
        using (var writer = await BackupFile.Create(output, header, key, default))
        {
            var entry = await writer.Entry("large", stream => stream.WriteAsync(large).AsTask(), default);
            Assert.Equal((large.Length, Convert.ToHexStringLower(SHA256.HashData(large))), (entry.Bytes, entry.Sha256));
            await writer.Entry("empty", _ => Task.CompletedTask, default);
            await writer.Complete(default);
        }
        var package = output.ToArray();
        Assert.Equal(-1, package.AsSpan().IndexOf(large.AsSpan(0, 32)));

        async Task<List<string>> Read(byte[] bytes, BackupKey with)
        {
            using var reader = await BackupFile.Open(new MemoryStream(bytes), _ => with, default);
            var names = new List<string>();
            for (string? name; (name = await reader.Next(default)) is not null;)
            {
                using var content = new MemoryStream();
                await reader.CopyTo(content, default);
                if (name == "large") Assert.Equal(large, content.ToArray());
                names.Add(name);
            }
            return names;
        }
        Assert.Equal(["large", "empty"], await Read(package, key));
        async Task Refused(byte[] bytes, BackupKey with) =>
            Assert.Contains((await Assert.ThrowsAsync<BackupFault>(() => Read(bytes, with))).Code, new[] { "package_corrupt", "package_format" });
        await Refused(package, new BackupKey(key.Id, RandomNumberGenerator.GetBytes(32)));
        foreach (var position in new[] { 0, 40, package.Length / 2, package.Length - 1 })
        {
            var changed = package.ToArray(); changed[position] ^= 1;
            await Refused(changed, key);
        }
        foreach (var length in new[] { 5, 200, package.Length - 1, package.Length - 40 }) await Refused(package[..length], key);
        await Refused([.. package, 0], key);
        await Refused(Encoding.UTF8.GetBytes("not a backup package at all"), key);
    }
}
