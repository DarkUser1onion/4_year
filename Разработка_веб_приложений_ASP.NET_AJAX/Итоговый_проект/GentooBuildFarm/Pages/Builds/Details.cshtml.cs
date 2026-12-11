using GentooBuildFarm.Data;
using GentooBuildFarm.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GentooBuildFarm.Pages.Builds;

public class DetailsModel(ApplicationDbContext db) : PageModel
{
    public BuildTask? Build { get; set; }

    public async Task<IActionResult> OnGetAsync(int id)
    {
        Build = await db.BuildTasks
            .Include(b => b.Package)
            .Include(b => b.PackageVersion)
            .Include(b => b.Worker)
            .Include(b => b.TriggeredBy)
            .FirstOrDefaultAsync(b => b.Id == id);

        if (Build is null) return NotFound();

        return Page();
    }
}