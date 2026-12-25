namespace Intech.BuildingBlocks.Core;

public sealed class StoredFile : Versioned
{
    public const string AccountSignatureResource = "procurement-account-signature";
    public string ResourceType { get; set; } = "core-admin";
    public Guid OwnerId { get; set; }
    public Guid? CompanyId { get; set; }
    public Guid? BusinessUnitId { get; set; }
    public string ObjectKey { get; set; } = "";
    public string Name { get; set; } = "";
    public string ContentType { get; set; } = "";
    public long Bytes { get; set; }
    public string Sha256 { get; set; } = "";
    public string State { get; set; } = "Pending";
}
public sealed class FilePolicySetting : Versioned
{
    public Guid? CompanyId { get; set; }
    public int MaxUploadBytes { get; set; } = 3 * 1024 * 1024;
    public string[] AllowedTypes { get; set; } = ["application/pdf", "image/png", "image/jpeg"];
}
