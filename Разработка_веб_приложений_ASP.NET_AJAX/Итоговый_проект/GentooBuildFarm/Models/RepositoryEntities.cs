using System.ComponentModel.DataAnnotations;

namespace GentooBuildFarm.Models;

public enum PackageVersionStatus { Draft, Published }

public class PackageVersion
{
    public int Id { get; set; }
    public int PackageId { get; set; }
    public Package? Package { get; set; }
    [Required, MaxLength(80)] public string Version { get; set; } = "";
    [Required, MaxLength(180)] public string EbuildFileName { get; set; } = "";
    [Required, MaxLength(500)] public string StoragePath { get; set; } = "";
    [Required] public string UploadedById { get; set; } = "";
    public DateTime UploadedAt { get; set; } = DateTime.UtcNow;
    public PackageVersionStatus Status { get; set; } = PackageVersionStatus.Draft;
    public string ValidationReportJson { get; set; } = "[]";
    public string? Description { get; set; }
    public string? Homepage { get; set; }
    public string? Slot { get; set; }
    public string? Eapi { get; set; }
    public string? License { get; set; }
    public string? Keywords { get; set; }
    public string? Iuse { get; set; }
    public string? Depend { get; set; }
    public string? Bdepend { get; set; }
    public string? Rdepend { get; set; }
    public string? Pdepend { get; set; }
    /// <summary>JSON-массив имён переменных, которые нельзя разобрать без исполнения shell.</summary>
    public string UnparsedMetadata { get; set; } = "[]";
    public bool MetadataParsed { get; set; }
    public string? MetadataXml { get; set; }
    public string? ManifestContent { get; set; }
    public ICollection<PackageVersionFile> Files { get; set; } = new List<PackageVersionFile>();
}

public class PackageVersionFile
{
    public int Id { get; set; }
    public int PackageVersionId { get; set; }
    public PackageVersion? PackageVersion { get; set; }
    [Required, MaxLength(500)] public string RelativePath { get; set; } = "";
    [Required, MaxLength(12)] public string FileType { get; set; } = "";
    public long Size { get; set; }
    [MaxLength(128)] public string? Sha512 { get; set; }
}

public class PackageNotification
{
    public int Id { get; set; }

    public string UserId { get; set; } = "";
    public AppUser? User { get; set; }

    public int PackageId { get; set; }
    public Package? Package { get; set; }

    public int PackageVersionId { get; set; }
    public PackageVersion? PackageVersion { get; set; }

    [Required, MaxLength(200)]
    public string Message { get; set; } = "";

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public bool IsRead { get; set; }
}
