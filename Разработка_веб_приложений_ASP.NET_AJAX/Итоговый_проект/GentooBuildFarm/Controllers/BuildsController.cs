using System.Security.Claims;
using GentooBuildFarm.Data;
using GentooBuildFarm.Models;
using GentooBuildFarm.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GentooBuildFarm.Controllers;

[ApiController, Route("api/v1/builds"), Authorize(AuthenticationSchemes = "Bearer")]
public class BuildsController(ApplicationDbContext db) : ControllerBase
{
    [HttpGet("{id:int}")]
    public async Task<IActionResult> Get(int id)
    {
        var task = await db.BuildTasks.AsNoTracking()
            .Include(x => x.Package)
            .Include(x => x.PackageVersion)
            .Include(x => x.Worker)
            .FirstOrDefaultAsync(x => x.Id == id);
        
        return task is null ? NotFound() : Ok(new
        {
            task.Id,
            task.PackageId,
            task.Status,
            task.Priority,
            task.StartedAt,
            task.FinishedAt,
            task.LogContent,
            task.ExitCode,
            task.ErrorMessage,
            Package = task.Package != null ? $"{task.Package.Category}/{task.Package.Name}" : null,
            Version = task.PackageVersion?.Version,
            Worker = task.Worker?.Name
        });
    }
}
