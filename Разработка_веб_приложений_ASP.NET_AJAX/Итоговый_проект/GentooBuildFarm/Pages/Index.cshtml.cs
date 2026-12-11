using GentooBuildFarm.Data;
using GentooBuildFarm.Models;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GentooBuildFarm.Pages;

public class IndexModel(ApplicationDbContext db) : PageModel
{
    public int Queued { get; set; }
    public int Building { get; set; }
    public int OnlineWorkers { get; set; }
    public List<BuildTask> Recent { get; set; } = new();

    public async Task OnGetAsync()
    {
        Queued = await db.BuildTasks.CountAsync(x => x.Status == BuildStatus.Queued);
        Building = await db.BuildTasks.CountAsync(x => x.Status == BuildStatus.Building);
        OnlineWorkers = await db.Workers.CountAsync(x => x.Status != WorkerStatus.Offline);
        Recent = await db.BuildTasks.Include(x => x.Package).OrderByDescending(x => x.Id)
            .Take(8).ToListAsync();
    }
}
