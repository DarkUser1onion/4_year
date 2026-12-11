using GentooBuildFarm.Data;
using GentooBuildFarm.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GentooBuildFarm.Pages.Builds;

public class IndexModel(ApplicationDbContext db) : PageModel
{
    [BindProperty(SupportsGet = true)] public string? Status { get; set; }
    [BindProperty(SupportsGet = true)] public string? Priority { get; set; }
    public List<BuildTask> Builds { get; set; } = new();

    public async Task OnGetAsync()
    {
        var query = db.BuildTasks
            .Include(b => b.Package)
            .Include(b => b.PackageVersion)
            .Include(b => b.Worker)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(Status) && Enum.TryParse<BuildStatus>(Status, true, out var status))
            query = query.Where(b => b.Status == status);

        if (!string.IsNullOrWhiteSpace(Priority) && Enum.TryParse<BuildPriority>(Priority, true, out var priority))
            query = query.Where(b => b.Priority == priority);

        Builds = await query
            .OrderByDescending(b => b.Id)
            .Take(100)
            .ToListAsync();
    }
}