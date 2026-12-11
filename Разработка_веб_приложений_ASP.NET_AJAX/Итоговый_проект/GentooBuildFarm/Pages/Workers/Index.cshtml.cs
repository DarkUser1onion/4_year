using GentooBuildFarm.Data;
using GentooBuildFarm.Models;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GentooBuildFarm.Pages.Workers;

public class IndexModel(ApplicationDbContext db) : PageModel
{
    public List<Worker> Workers { get; set; } = new();
    public async Task OnGetAsync() => Workers = await db.Workers.OrderBy(x => x.Name).ToListAsync();
}
