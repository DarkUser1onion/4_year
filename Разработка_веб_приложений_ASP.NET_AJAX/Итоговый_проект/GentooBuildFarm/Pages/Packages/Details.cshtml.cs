using System.Security.Claims;
using GentooBuildFarm.Data;
using GentooBuildFarm.Models;
using GentooBuildFarm.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GentooBuildFarm.Pages.Packages;

public class DetailsModel(
    ApplicationDbContext db,
    IAuthorizationService authorization) : PageModel
{
    public Package? Package { get; set; }
    public bool IsSubscribed { get; set; }
    public bool CanDelete { get; set; }

    public async Task<IActionResult> OnGetAsync(int id)
    {
        Package = await db.Packages
            .Include(x => x.PackageUseFlags).ThenInclude(x => x.UseFlag)
            .Include(x => x.BuildTasks)
            .Include(x => x.Versions).ThenInclude(v => v.Files)
            .FirstOrDefaultAsync(x => x.Id == id);

        if (Package is null)
            return Page();

        CanDelete = (await authorization.AuthorizeAsync(
            User, Package, "CanManagePackage")).Succeeded;

        if (User.Identity?.IsAuthenticated == true)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

            if (!string.IsNullOrEmpty(userId))
            {
                IsSubscribed = await db.Subscriptions
                    .AnyAsync(s => s.UserId == userId && s.PackageId == id);
            }
        }

        return Page();
    }

    public async Task<IActionResult> OnPostToggleSubscriptionAsync(int id, CancellationToken cancellationToken)
    {
        if (User.Identity?.IsAuthenticated != true)
            return Challenge();

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(userId))
            return Forbid();

        if (!await db.Packages.AnyAsync(x => x.Id == id, cancellationToken))
            return NotFound();

        var subscriptionService = HttpContext.RequestServices.GetRequiredService<SubscriptionService>();
        await subscriptionService.ToggleAsync(userId, id, cancellationToken);

        return RedirectToPage(new { id });
    }

    public async Task<IActionResult> OnPostEnqueueBuildAsync(int packageId, int packageVersionId, CancellationToken cancellationToken)
    {
        if (User.Identity?.IsAuthenticated != true)
            return Challenge();

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(userId))
            return Forbid();

        var package = await db.Packages.FirstOrDefaultAsync(p => p.Id == packageId);
        if (package is null)
            return NotFound();

        var buildQueueService = HttpContext.RequestServices.GetRequiredService<BuildQueueService>();
        var result = await buildQueueService.EnqueueAsync(packageId, packageVersionId, userId, BuildPriority.Normal, null, cancellationToken);

        if (!result.Accepted)
        {
            TempData["BuildError"] = result.Message;
        }
        else
        {
            TempData["BuildSuccess"] = $"Задача {result.TaskId} поставлена в очередь. {result.Message}";
        }

        return RedirectToPage(new { id = packageId });
    }

    public async Task<IActionResult> OnPostDeleteAsync(int id, CancellationToken cancellationToken)
    {
        if (User.Identity?.IsAuthenticated != true)
            return Challenge();

        var package = await db.Packages.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (package is null) return NotFound();

        var authorizationResult = await authorization.AuthorizeAsync(User, package, "CanManagePackage");
        if (!authorizationResult.Succeeded) return Forbid();

        var removalService = HttpContext.RequestServices.GetRequiredService<PackageRemovalService>();
        var result = await removalService.RemoveAsync(id, cancellationToken);

        switch (result.Status)
        {
            case PackageRemovalStatus.Blocked:
                TempData["DeleteError"] = result.Message;
                return RedirectToPage(new { id });
            case PackageRemovalStatus.UnsafePath:
                TempData["DeleteError"] = result.Message;
                return RedirectToPage(new { id });
            case PackageRemovalStatus.Deleted:
                if (result.Message.Contains("не удалось"))
                    TempData["DeleteWarning"] = result.Message;
                return RedirectToPage("/Packages/Index");
            default:
                return RedirectToPage("/Packages/Index");
        }
    }

    public async Task<IActionResult> OnPostPublishVersionAsync(int versionId, CancellationToken cancellationToken)
    {
        if (User.Identity?.IsAuthenticated != true)
            return Challenge();

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(userId)) return Forbid();

        var version = await db.PackageVersions
            .Include(x => x.Package)
            .FirstOrDefaultAsync(v => v.Id == versionId, cancellationToken);

        if (version is null) return NotFound();

        if (version.Status == PackageVersionStatus.Published)
        {
            TempData["Message"] = "Версия уже опубликована.";
            return RedirectToPage(new { id = version.PackageId });
        }

        // Publish the version
        version.Status = PackageVersionStatus.Published;
        await db.SaveChangesAsync(cancellationToken);

        // Notify subscribers
        var notificationService = HttpContext.RequestServices.GetRequiredService<PackageNotificationService>();
        await notificationService.NotifyPublishedAsync(version.Package!, version, cancellationToken);

        TempData["Message"] = $"Версия {version.Version} опубликована.";
        return RedirectToPage(new { id = version.PackageId });
    }
}
