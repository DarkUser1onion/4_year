using GentooBuildFarm.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GentooBuildFarm.Controllers;

[ApiController, Route("api/v2/packages")]
public class PackagesV2Controller(ApplicationDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetAll()
    {
        var packages = await db.Packages.AsNoTracking()
            .Select(p => new
            {
                p.Id, p.Name, p.Category, p.Version, p.Description,
                Total = p.BuildTasks.Count(),
                Successful = p.BuildTasks.Count(b => b.Status == Models.BuildStatus.Success)
            }).ToListAsync();

        return Ok(packages.Select(p => new PackageV2Dto(p.Id, p.Name, p.Category, p.Version,
            p.Description, p.Total == 0 ? 0 : (double)p.Successful / p.Total * 100)));
    }
}
