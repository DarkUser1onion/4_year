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
    IAuthorizationService authorization,
    IWebHostEnvironment environment) : PageModel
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

    public async Task<IActionResult> OnPostToggleSubscriptionAsync(int id)
    {
        if (User.Identity?.IsAuthenticated != true)
            return Challenge();

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (string.IsNullOrEmpty(userId))
            return Forbid();

        if (!await db.Packages.AnyAsync(x => x.Id == id))
            return NotFound();

        var subscription = await db.Subscriptions
            .FirstOrDefaultAsync(s => s.UserId == userId && s.PackageId == id);

        if (subscription is null)
        {
            db.Subscriptions.Add(new Subscription
            {
                UserId = userId,
                PackageId = id,
                CreatedAt = DateTime.UtcNow
            });
        }
        else
        {
            db.Subscriptions.Remove(subscription);
        }

        await db.SaveChangesAsync();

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

    public async Task<IActionResult> OnPostDeleteAsync(int id)
    {
        if (User.Identity?.IsAuthenticated != true)
            return Challenge();

        var package = await db.Packages
            .Include(x => x.Versions)
            .FirstOrDefaultAsync(x => x.Id == id);

        if (package is null)
            return NotFound();

        var authorizationResult =
            await authorization.AuthorizeAsync(User, package, "CanManagePackage");

        if (!authorizationResult.Succeeded)
            return Forbid();

        var hasActiveBuilds = await db.BuildTasks.AnyAsync(x =>
            x.PackageId == id &&
            (x.Status == BuildStatus.Queued || x.Status == BuildStatus.Building));

        if (hasActiveBuilds)
        {
            TempData["DeleteError"] =
                "Нельзя удалить пакет: у него есть ожидающие или выполняющиеся сборки.";

            return RedirectToPage(new { id });
        }

        // Сохраняем пути к каталогам версий до удаления записей из БД.
        var repositoryRoot = Path.GetFullPath(
            Path.Combine(environment.ContentRootPath, "App_Data", "Repository"));

        var repositoryPrefix = repositoryRoot + Path.DirectorySeparatorChar;
        var directoriesToDelete = new List<string>();

        foreach (var version in package.Versions)
        {
            var fullPath = Path.GetFullPath(
                Path.Combine(environment.ContentRootPath, version.StoragePath));

            // Не разрешаем удалять сам корень репозитория
            // или каталоги за его пределами.
            if (!fullPath.StartsWith(repositoryPrefix, StringComparison.Ordinal))
            {
                TempData["DeleteError"] =
                    "Удаление отменено: обнаружен некорректный путь к архиву.";

                return RedirectToPage(new { id });
            }

            directoriesToDelete.Add(fullPath);
        }

        // Удаляем задания отдельно: для TriggeredBy настроен Restrict.
        var buildTasks = await db.BuildTasks
            .Where(x => x.PackageId == id)
            .ToListAsync();

        db.BuildTasks.RemoveRange(buildTasks);

        await db.SaveChangesAsync();

        // Удаление пакета каскадно удалит версии, файлы,
        // подписки и уведомления согласно настройкам EF Core.
        db.Packages.Remove(package);

        await db.SaveChangesAsync();

        // Файлы удаляем только после успешного удаления записей БД.
        foreach (var directory in directoriesToDelete.Distinct())
        {
            if (!Directory.Exists(directory))
                continue;

            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (IOException)
            {
                // Записи БД уже удалены; сообщим об оставшихся файлах.
                TempData["DeleteWarning"] =
                    "Пакет удалён из базы, но некоторые файлы не удалось удалить.";
            }
            catch (UnauthorizedAccessException)
            {
                TempData["DeleteWarning"] =
                    "Пакет удалён из базы, но недостаточно прав для удаления некоторых файлов.";
            }
        }

        return RedirectToPage("/Packages/Index");
    }
}
