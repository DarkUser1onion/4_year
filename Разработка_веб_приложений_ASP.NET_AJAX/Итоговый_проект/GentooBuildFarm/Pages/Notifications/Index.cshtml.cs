using System.Security.Claims;
using GentooBuildFarm.Data;
using GentooBuildFarm.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GentooBuildFarm.Pages.Notifications;

[Authorize]
public class IndexModel(ApplicationDbContext db) : PageModel
{
    public List<PackageNotification> Notifications { get; set; } = new();

    public async Task<IActionResult> OnGetAsync()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(userId)) return Forbid();

        Notifications = await db.PackageNotifications
            .Where(n => n.UserId == userId)
            .Include(n => n.Package)
            .Include(n => n.PackageVersion)
            .OrderByDescending(n => n.CreatedAt)
            .ToListAsync();

        return Page();
    }

    public async Task<IActionResult> OnPostMarkReadAsync(int notificationId)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(userId)) return Forbid();

        var notification = await db.PackageNotifications
            .FirstOrDefaultAsync(n => n.Id == notificationId && n.UserId == userId);

        if (notification is null) return NotFound();

        notification.IsRead = true;
        await db.SaveChangesAsync();

        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostMarkAllReadAsync()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(userId)) return Forbid();

        await db.PackageNotifications
            .Where(n => n.UserId == userId && !n.IsRead)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.IsRead, true));

        return RedirectToPage();
    }
}
