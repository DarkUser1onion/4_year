using System.ComponentModel.DataAnnotations;
using GentooBuildFarm.Data;
using GentooBuildFarm.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GentooBuildFarm.Pages.Packages;

[Authorize(Roles = "Maintainer,Admin")]
public class EditModel(ApplicationDbContext db, IAuthorizationService authorization) : PageModel
{
    public class PackageInput
    {
        public int Id { get; set; }
        [Required, StringLength(120)] public string Name { get; set; } = "";
        [Required, StringLength(120)] public string Category { get; set; } = "";
        [Required, StringLength(40)] public string Version { get; set; } = "";
        [StringLength(2000)] public string? Description { get; set; }
        [Url, StringLength(500)] public string? Homepage { get; set; }
    }

    [BindProperty] public PackageInput Input { get; set; } = new();

    public async Task<IActionResult> OnGetAsync(int id)
    {
        var package = await db.Packages.FindAsync(id);
        if (package is null) return NotFound();
        if (!(await authorization.AuthorizeAsync(User, package, "CanManagePackage")).Succeeded)
            return Forbid();
        Input = new PackageInput { Id = package.Id, Name = package.Name, Category = package.Category,
            Version = package.Version, Description = package.Description, Homepage = package.Homepage };
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int id)
    {
        if (id != Input.Id) return BadRequest();
        if (!ModelState.IsValid) return Page();
        var package = await db.Packages.FindAsync(id);
        if (package is null) return NotFound();
        if (!(await authorization.AuthorizeAsync(User, package, "CanManagePackage")).Succeeded)
            return Forbid();
        package.Name = Input.Name; package.Category = Input.Category; package.Version = Input.Version;
        package.Description = Input.Description; package.Homepage = Input.Homepage;
        await db.SaveChangesAsync();
        return RedirectToPage("Details", new { id });
    }
}
