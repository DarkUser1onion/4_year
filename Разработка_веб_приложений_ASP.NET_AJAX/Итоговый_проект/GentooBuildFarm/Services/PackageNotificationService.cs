using GentooBuildFarm.Data;
using GentooBuildFarm.Models;
using Microsoft.EntityFrameworkCore;

namespace GentooBuildFarm.Services;

public sealed class PackageNotificationService(ApplicationDbContext db)
{
    public async Task<int> NotifyPublishedAsync(Package package, PackageVersion version, CancellationToken cancellationToken)
    {
        var subscriberIds = await db.Subscriptions
            .Where(s => s.PackageId == package.Id)
            .Select(s => s.UserId)
            .Distinct()
            .ToListAsync(cancellationToken);
        if (subscriberIds.Count == 0) return 0;

        var existing = await db.PackageNotifications
            .Where(n => n.PackageVersionId == version.Id && subscriberIds.Contains(n.UserId))
            .Select(n => n.UserId)
            .ToListAsync(cancellationToken);
        var pending = subscriberIds.Except(existing, StringComparer.Ordinal).ToList();
        if (pending.Count == 0) return 0;

        var message = $"Опубликована версия {version.Version} пакета {package.Category}/{package.Name}.";
        db.PackageNotifications.AddRange(pending.Select(userId => new PackageNotification
        {
            UserId = userId,
            PackageId = package.Id,
            PackageVersionId = version.Id,
            Message = message,
            CreatedAt = DateTime.UtcNow,
            IsRead = false
        }));
        await db.SaveChangesAsync(cancellationToken);
        return pending.Count;
    }
}
