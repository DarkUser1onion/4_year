using GentooBuildFarm.Data;
using GentooBuildFarm.Models;
using Microsoft.EntityFrameworkCore;

namespace GentooBuildFarm.Services;

public sealed class SubscriptionService(ApplicationDbContext db)
{
    public async Task<bool> IsSubscribedAsync(string userId, int packageId, CancellationToken cancellationToken) =>
        await db.Subscriptions.AnyAsync(s => s.UserId == userId && s.PackageId == packageId, cancellationToken);

    /// <returns>True when the user is subscribed after the call.</returns>
    public async Task<bool> ToggleAsync(string userId, int packageId, CancellationToken cancellationToken)
    {
        var subscription = await db.Subscriptions
            .FirstOrDefaultAsync(s => s.UserId == userId && s.PackageId == packageId, cancellationToken);
        if (subscription is null)
        {
            db.Subscriptions.Add(new Subscription
            {
                UserId = userId,
                PackageId = packageId,
                CreatedAt = DateTime.UtcNow
            });
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }

        db.Subscriptions.Remove(subscription);
        await db.SaveChangesAsync(cancellationToken);
        return false;
    }
}
