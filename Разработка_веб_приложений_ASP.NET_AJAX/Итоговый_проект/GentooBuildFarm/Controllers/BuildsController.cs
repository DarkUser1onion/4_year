using System.Security.Claims;
using GentooBuildFarm.Data;
using GentooBuildFarm.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GentooBuildFarm.Controllers;

[ApiController, Route("api/v1/builds"), Authorize(AuthenticationSchemes = "Bearer")]
public class BuildsController(ApplicationDbContext db) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Create(CreateBuildRequest request)
    {
        if (!await db.Packages.AnyAsync(p => p.Id == request.PackageId))
            return BadRequest(new { message = "Package does not exist" });
        var userId = User.FindFirstValue("sub");
        if (string.IsNullOrEmpty(userId)) return Unauthorized();
        if (!Enum.TryParse<BuildPriority>(request.Priority, true, out var priority))
            return BadRequest(new { message = "Unknown priority" });

        var task = new BuildTask { PackageId = request.PackageId,
            TriggeredById = userId, Priority = priority };
        db.BuildTasks.Add(task);
        await db.SaveChangesAsync();
        return CreatedAtAction(nameof(Get), new { id = task.Id }, new { task.Id, task.Status });
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Get(int id)
    {
        var task = await db.BuildTasks.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        return task is null ? NotFound() : Ok(new
        {
            task.Id, task.PackageId, task.Status, task.Priority, task.StartedAt,
            task.FinishedAt, task.LogContent, task.ExitCode
        });
    }
}
