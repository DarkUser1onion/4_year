using GentooBuildFarm.Models;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace GentooBuildFarm.Data;

public class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
    : IdentityDbContext<AppUser>(options)
{
    public DbSet<Package> Packages => Set<Package>();
    public DbSet<UseFlag> UseFlags => Set<UseFlag>();
    public DbSet<PackageUseFlag> PackageUseFlags => Set<PackageUseFlag>();
    public DbSet<Worker> Workers => Set<Worker>();
    public DbSet<BuildTask> BuildTasks => Set<BuildTask>();
    public DbSet<Subscription> Subscriptions => Set<Subscription>();
    public DbSet<PackageVersion> PackageVersions => Set<PackageVersion>();
    public DbSet<PackageVersionFile> PackageVersionFiles => Set<PackageVersionFile>();
    public DbSet<PackageNotification> PackageNotifications => Set<PackageNotification>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<PackageUseFlag>().HasKey(x => new { x.PackageId, x.UseFlagId });
        builder.Entity<PackageUseFlag>().HasOne(x => x.Package).WithMany(x => x.PackageUseFlags)
            .HasForeignKey(x => x.PackageId).OnDelete(DeleteBehavior.Cascade);
        builder.Entity<PackageUseFlag>().HasOne(x => x.UseFlag).WithMany(x => x.PackageUseFlags)
            .HasForeignKey(x => x.UseFlagId).OnDelete(DeleteBehavior.Cascade);

        builder.Entity<Subscription>().HasKey(x => new { x.UserId, x.PackageId });
        builder.Entity<Subscription>().HasOne(x => x.User).WithMany(x => x.Subscriptions)
            .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.Entity<Subscription>().HasOne(x => x.Package).WithMany(x => x.Subscriptions)
            .HasForeignKey(x => x.PackageId).OnDelete(DeleteBehavior.Cascade);

        builder.Entity<Package>().HasOne(x => x.AddedBy).WithMany(x => x.Packages)
            .HasForeignKey(x => x.AddedById).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<BuildTask>().HasOne(x => x.TriggeredBy).WithMany(x => x.TriggeredBuilds)
            .HasForeignKey(x => x.TriggeredById).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<BuildTask>().HasOne(x => x.Worker).WithMany(x => x.BuildTasks)
            .HasForeignKey(x => x.WorkerId).OnDelete(DeleteBehavior.SetNull);
        builder.Entity<BuildTask>().HasOne(x => x.PackageVersion).WithMany()
            .HasForeignKey(x => x.PackageVersionId).OnDelete(DeleteBehavior.SetNull);

        builder.Entity<Package>().HasIndex(x => new { x.Category, x.Name });
        builder.Entity<PackageVersion>().HasIndex(x => new { x.PackageId, x.Version }).IsUnique();
        builder.Entity<PackageVersion>().HasOne(x => x.Package).WithMany(x => x.Versions)
            .HasForeignKey(x => x.PackageId).OnDelete(DeleteBehavior.Cascade);
        builder.Entity<PackageVersionFile>().HasOne(x => x.PackageVersion).WithMany(x => x.Files)
            .HasForeignKey(x => x.PackageVersionId).OnDelete(DeleteBehavior.Cascade);
        builder.Entity<PackageNotification>()
            .HasOne(x => x.User)
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);
        
        builder.Entity<PackageNotification>()
            .HasOne(x => x.Package)
            .WithMany()
            .HasForeignKey(x => x.PackageId)
            .OnDelete(DeleteBehavior.Cascade);
        
        builder.Entity<PackageNotification>()
            .HasOne(x => x.PackageVersion)
            .WithMany()
            .HasForeignKey(x => x.PackageVersionId)
            .OnDelete(DeleteBehavior.Cascade);
        
        builder.Entity<PackageNotification>()
            .HasIndex(x => new { x.UserId, x.IsRead, x.CreatedAt });
        builder.Entity<PackageNotification>()
            .HasIndex(x => new { x.UserId, x.PackageVersionId })
            .IsUnique();
        builder.Entity<Worker>().Property(x => x.AgentConnected).HasDefaultValue(false);
        builder.Entity<PackageVersion>().Property(x => x.MetadataParsed).HasDefaultValue(false);
        builder.Entity<PackageVersion>().Property(x => x.UnparsedMetadata).HasDefaultValue("[]");
        builder.Entity<BuildTask>().HasIndex(x => new { x.Status, x.Priority });
        builder.Entity<BuildTask>().HasIndex(x => x.PackageId);
        builder.Entity<Worker>().HasIndex(x => x.Status);
        builder.Entity<UseFlag>().HasIndex(x => x.Name).IsUnique();
    }
}
