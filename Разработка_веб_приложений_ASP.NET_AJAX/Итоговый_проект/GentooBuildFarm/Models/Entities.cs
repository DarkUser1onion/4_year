using Microsoft.AspNetCore.Identity;
using System.ComponentModel.DataAnnotations;

namespace GentooBuildFarm.Models;

public class AppUser : IdentityUser
{
    [MaxLength(80)] public string? Nickname { get; set; }
    [MaxLength(100)] public string? PgpFingerprint { get; set; }
    public DateTime RegisteredAt { get; set; } = DateTime.UtcNow;
    public ICollection<Package> Packages { get; set; } = new List<Package>();
    public ICollection<BuildTask> TriggeredBuilds { get; set; } = new List<BuildTask>();
    public ICollection<Subscription> Subscriptions { get; set; } = new List<Subscription>();
}

public class Package
{
    public int Id { get; set; }
    [Required, MaxLength(120)] public string Name { get; set; } = "";
    [Required, MaxLength(120)] public string Category { get; set; } = "";
    [Required, MaxLength(80)] public string Version { get; set; } = "";
    [MaxLength(2000)] public string? Description { get; set; }
    [MaxLength(500)] public string? Homepage { get; set; }
    [Required] public string AddedById { get; set; } = "";
    public AppUser? AddedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public ICollection<PackageUseFlag> PackageUseFlags { get; set; } = new List<PackageUseFlag>();
    public ICollection<PackageVersion> Versions { get; set; } = new List<PackageVersion>();
    public ICollection<BuildTask> BuildTasks { get; set; } = new List<BuildTask>();
    public ICollection<Subscription> Subscriptions { get; set; } = new List<Subscription>();
}

public class UseFlag
{
    public int Id { get; set; }
    [Required, MaxLength(80)] public string Name { get; set; } = "";
    [MaxLength(500)] public string? Description { get; set; }
    public ICollection<PackageUseFlag> PackageUseFlags { get; set; } = new List<PackageUseFlag>();
}

public class PackageUseFlag
{
    public int PackageId { get; set; }
    public Package? Package { get; set; }
    public int UseFlagId { get; set; }
    public UseFlag? UseFlag { get; set; }
}

public enum WorkerStatus { Idle, Busy, Offline }
public class Worker
{
    public int Id { get; set; }
    [Required, MaxLength(100)] public string Name { get; set; } = "";
    [Required, MaxLength(80)] public string Architecture { get; set; } = "amd64";
    public WorkerStatus Status { get; set; } = WorkerStatus.Offline;
    /// <summary>True only after a real worker agent calls the heartbeat API. Seeded rows stay disconnected.</summary>
    public bool AgentConnected { get; set; }
    public DateTime LastHeartbeat { get; set; } = DateTime.UtcNow;
    public ICollection<BuildTask> BuildTasks { get; set; } = new List<BuildTask>();
}

public enum BuildStatus { Queued, Building, Success, Failed }
public enum BuildPriority { Low, Normal, High }
public class BuildTask
{
    public int Id { get; set; }
    public int PackageId { get; set; }
    public Package? Package { get; set; }
    public BuildStatus Status { get; set; } = BuildStatus.Queued;
    public BuildPriority Priority { get; set; } = BuildPriority.Normal;
    public DateTime? StartedAt { get; set; }
    public DateTime? FinishedAt { get; set; }
    public string TriggeredById { get; set; } = "";
    public AppUser? TriggeredBy { get; set; }
    public int? WorkerId { get; set; }
    public Worker? Worker { get; set; }
    public int? PackageVersionId { get; set; }
    public PackageVersion? PackageVersion { get; set; }
    public string? Architecture { get; set; }
    public string LogContent { get; set; } = "";
    public string? ErrorMessage { get; set; }
    public int? ExitCode { get; set; }
}

public class Subscription
{
    public string UserId { get; set; } = "";
    public AppUser? User { get; set; }
    public int PackageId { get; set; }
    public Package? Package { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
