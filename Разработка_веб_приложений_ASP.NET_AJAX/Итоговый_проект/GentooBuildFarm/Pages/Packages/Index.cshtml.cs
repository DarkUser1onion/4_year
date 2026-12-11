using GentooBuildFarm.Data;
using GentooBuildFarm.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GentooBuildFarm.Pages.Packages;

public class IndexModel(ApplicationDbContext db) : PageModel
{
    [BindProperty(SupportsGet = true)] public string? Category { get; set; }
    public List<Package> Packages { get; set; } = new();
    public async Task OnGetAsync()
    {
        var query = db.Packages.Include(x => x.AddedBy).AsQueryable();
        if (!string.IsNullOrWhiteSpace(Category)) query = query.Where(x => x.Category.Contains(Category));
        Packages = await query.OrderBy(x => x.Category).ThenBy(x => x.Name).ToListAsync();
    }
}
