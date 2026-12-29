namespace Intech.BuildingBlocks.Core;

public sealed class BackupPolicy : Versioned
{
    public static readonly Guid SingleId = Guid.Parse("b0000000-0000-0000-0000-000000000001");
    public bool Enabled { get; set; }
    public string Frequency { get; set; } = "daily";
    // Company business time (UTC+07:00).
    public int MinuteOfDay { get; set; } = 120;
    public int DayOfWeek { get; set; } = 1;
    public int DailyDays { get; set; } = 14;
    public int WeeklyWeeks { get; set; } = 8;
    public int MonthlyMonths { get; set; } = 12;
    public int PreMigrationDays { get; set; } = 30;
    public int? ManualDays { get; set; } = 90;
    public bool TestAfterBackup { get; set; } = true;
    // Slots before this instant were never promised, so enabling a schedule does not trigger a catch-up run.
    public DateTimeOffset EffectiveFrom { get; set; }
}
public sealed class BackupPackage
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string FileName { get; init; } = "";
    public string Trigger { get; init; } = "manual";
    public string Environment { get; init; } = "";
    public string Instance { get; init; } = "";
    public string KeyId { get; init; } = "";
    public string? Note { get; init; }
    public Guid? CreatedBy { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public string State { get; set; } = "available";
    public long Bytes { get; init; }
    public string Sha256 { get; init; } = "";
    public int Tables { get; set; }
    public long Rows { get; set; }
    public int Objects { get; set; }
    public long ObjectBytes { get; set; }
    public string SchemaVersion { get; set; } = "";
    public bool Offsite { get; set; }
    public DateTimeOffset? RetainUntil { get; set; }
    public DateTimeOffset? VerifiedAt { get; set; }
    public DateTimeOffset? RestoreTestedAt { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
}
public sealed class BackupJob
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Kind { get; init; } = "backup";
    public string Trigger { get; init; } = "manual";
    public string Status { get; set; } = "queued";
    public string Stage { get; set; } = "queued";
    // One value per promised schedule slot; the unique index stops two Workers from both creating it.
    public string? SlotKey { get; init; }
    public Guid? PackageId { get; set; }
    public Guid? RequestedBy { get; init; }
    public string? Note { get; init; }
    public int? KeepDays { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset NotBefore { get; set; }
    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? FinishedAt { get; set; }
    public int Attempts { get; set; }
    public string? ErrorCode { get; set; }
    public string Report { get; set; } = "{}";
}
// Written by the Worker so the UI can say whether anything is able to execute a job.
public sealed class BackupRunnerState
{
    public static readonly Guid SingleId = Guid.Parse("b0000000-0000-0000-0000-000000000002");
    public Guid Id { get; init; } = SingleId;
    public DateTimeOffset SeenAt { get; set; }
    public string? Problem { get; set; }
    public long FreeBytes { get; set; }
    public long TotalBytes { get; set; }
    public string? KeyId { get; set; }
    public bool Offsite { get; set; }
}
