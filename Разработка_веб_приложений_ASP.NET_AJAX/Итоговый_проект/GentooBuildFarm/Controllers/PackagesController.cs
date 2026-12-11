using System.Security.Claims;
using GentooBuildFarm.Data;
using GentooBuildFarm.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GentooBuildFarm.Controllers;

[ApiController, Route("api/v1/packages")]
public class PackagesController(ApplicationDbContext db, IAuthorizationService authorization)
    : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetAll() =>
        Ok(await db.Packages.AsNoTracking().Select(p =>
            new PackageDto(p.Id, p.Name, p.Category, p.Version, p.Description, p.Homepage)).ToListAsync());

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Get(int id)
    {
        var p = await db.Packages.FindAsync(id);
        return p is null ? NotFound() :
            Ok(new PackageDto(p.Id, p.Name, p.Category, p.Version, p.Description, p.Homepage));
    }

    [Authorize(AuthenticationSchemes = "Bearer", Roles = "Maintainer,Admin")]
    [HttpPost]
    public async Task<IActionResult> Create(CreatePackageRequest request)
    {
        var userId = User.FindFirstValue("sub");
        if (string.IsNullOrEmpty(userId)) return Unauthorized();
        var package = new Package { Name = request.Name, Category = request.Category,
            Version = request.Version, Description = request.Description, Homepage = request.Homepage,
            AddedById = userId };
        db.Packages.Add(package);
        await db.SaveChangesAsync();
        return CreatedAtAction(nameof(Get), new { id = package.Id }, package);
    }

    [Authorize(AuthenticationSchemes = "Bearer", Roles = "Maintainer,Admin")]
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, CreatePackageRequest request)
    {
        var package = await db.Packages.FindAsync(id);
        if (package is null) return NotFound();
        if (!(await authorization.AuthorizeAsync(User, package, "CanManagePackage")).Succeeded)
            return Forbid();
        package.Name = request.Name; package.Category = request.Category;
        package.Version = request.Version; package.Description = request.Description;
        package.Homepage = request.Homepage;
        await db.SaveChangesAsync();
        return NoContent();
    }

    [Authorize(AuthenticationSchemes = "Bearer")]
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var package = await db.Packages.FindAsync(id);
        if (package is null) return NotFound();
        if (!(await authorization.AuthorizeAsync(User, package, "CanManagePackage")).Succeeded)
            return Forbid();
        db.Packages.Remove(package);
        await db.SaveChangesAsync();
        return NoContent();
    }
}
