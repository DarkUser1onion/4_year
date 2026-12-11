using System.Security.Claims;
using GentooBuildFarm.Data;
using GentooBuildFarm.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GentooBuildFarm.Pages.Profile;

[Authorize]
public class IndexModel(ApplicationDbContext db) : PageModel
{
    public string? Email { get; set; }
    public List<Package> Packages { get; set; } = new();
    public List<Package> Subscriptions { get; set; } = new();
    public List<BuildTask> TriggeredBuilds { get; set; } = new();
    public List<PackageNotification> RecentNotifications { get; set; } = new();

    public async Task OnGetAsync()
    {
        var id = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(id))
            return;
        
        Email = User.Identity?.Name;

        Packages = await db.Packages
            .Where(x => x.AddedById == id)
            .OrderBy(x => x.Category)
            .ThenBy(x => x.Name)
            .ToListAsync();

        Subscriptions = await db.Subscriptions
            .Where(x => x.UserId == id)
            .Select(x => x.Package!)
            .OrderBy(x => x.Category)
            .ThenBy(x => x.Name)
            .ToListAsync();

        TriggeredBuilds = await db.BuildTasks
            .Where(x => x.TriggeredById == id)
            .Include(x => x.Package)
            .Include(x => x.PackageVersion)
            .OrderByDescending(x => x.Id)
            .Take(20)
            .ToListAsync();

        RecentNotifications = await db.PackageNotifications
            .Where(x => x.UserId == id)
            .Include(x => x.Package)
            .Include(x => x.PackageVersion)
            .OrderByDescending(x => x.CreatedAt)
            .Take(10)
            .ToListAsync();
    }
}
