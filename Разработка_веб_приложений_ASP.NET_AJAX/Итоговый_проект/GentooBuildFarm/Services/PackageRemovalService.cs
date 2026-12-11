using GentooBuildFarm.Data;
using GentooBuildFarm.Models;
using Microsoft.EntityFrameworkCore;

namespace GentooBuildFarm.Services;

public enum PackageRemovalStatus { Deleted, Blocked, UnsafePath }

public sealed record PackageRemovalResult(PackageRemovalStatus Status, string Message);

public sealed class PackageRemovalService(ApplicationDbContext db, IWebHostEnvironment environment)
{
    public async Task<PackageRemovalResult> RemoveAsync(int packageId, CancellationToken cancellationToken)
    {
        var package = await db.Packages.Include(x => x.Versions)
            .FirstOrDefaultAsync(x => x.Id == packageId, cancellationToken);
        if (package is null) return new(PackageRemovalStatus.Blocked, "Пакет не найден.");

        var hasActiveBuilds = await db.BuildTasks.AnyAsync(x =>
            x.PackageId == packageId &&
            (x.Status == BuildStatus.Queued || x.Status == BuildStatus.Building), cancellationToken);
        if (hasActiveBuilds)
            return new(PackageRemovalStatus.Blocked, "Нельзя удалить пакет: у него есть ожидающие или выполняющиеся сборки.");

        var directories = new List<string>();
        foreach (var version in package.Versions)
        {
            if (!RepositoryStorage.TryMap(environment, version.StoragePath, out var fullPath))
                return new(PackageRemovalStatus.UnsafePath, "Удаление отменено: обнаружен некорректный путь к файлам версии.");
            directories.Add(fullPath);
        }

        var buildTasks = await db.BuildTasks.Where(x => x.PackageId == packageId).ToListAsync(cancellationToken);
        db.BuildTasks.RemoveRange(buildTasks);
        await db.SaveChangesAsync(cancellationToken);
        db.Packages.Remove(package);
        await db.SaveChangesAsync(cancellationToken);

        var failed = false;
        foreach (var directory in directories.Distinct(StringComparer.Ordinal))
        {
            if (!Directory.Exists(directory)) continue;
            try { Directory.Delete(directory, recursive: true); }
            catch (IOException) { failed = true; }
            catch (UnauthorizedAccessException) { failed = true; }
        }

        return failed
            ? new(PackageRemovalStatus.Deleted, "Пакет удалён из базы, но некоторые файлы не удалось удалить.")
            : new(PackageRemovalStatus.Deleted, "Пакет удалён.");
    }
}
