using GentooBuildFarm.Data;
using GentooBuildFarm.Models;
using Microsoft.EntityFrameworkCore;

namespace GentooBuildFarm.Services;

public sealed record EnqueueBuildResult(bool Accepted, string Message, int? TaskId, bool WorkerAvailable);

public sealed class BuildQueueService(ApplicationDbContext db)
{
    public async Task<EnqueueBuildResult> EnqueueAsync(
        int packageId, int? packageVersionId, string userId, BuildPriority priority, string? architecture,
        CancellationToken cancellationToken)
    {
        var packageExists = await db.Packages.AnyAsync(p => p.Id == packageId, cancellationToken);
        if (!packageExists) return new(false, "Пакет не найден.", null, false);

        PackageVersion? version;
        if (packageVersionId is int requested)
        {
            version = await db.PackageVersions.FirstOrDefaultAsync(
                v => v.Id == requested && v.PackageId == packageId, cancellationToken);
        }
        else
        {
            version = await db.PackageVersions
                .Where(v => v.PackageId == packageId && v.Status == PackageVersionStatus.Published)
                .OrderByDescending(v => v.UploadedAt)
                .FirstOrDefaultAsync(cancellationToken);
        }

        if (version is null)
            return new(false, "Нет версии, которую можно поставить в очередь.", null, false);
        if (version.Status != PackageVersionStatus.Published)
            return new(false, "В очередь попадает только опубликованная версия. Черновик сначала нужно опубликовать.", null, false);

        var normalizedArchitecture = string.IsNullOrWhiteSpace(architecture) ? null : architecture.Trim();
        var workerAvailable = await HasIdleWorkerAsync(normalizedArchitecture, cancellationToken);
        var task = new BuildTask
        {
            PackageId = packageId,
            PackageVersionId = version.Id,
            TriggeredById = userId,
            Priority = priority,
            Architecture = normalizedArchitecture,
            Status = BuildStatus.Queued,
            LogContent = workerAvailable
                ? $"Версия {version.Version} поставлена в очередь. Сборку заберёт свободный изолированный worker."
                : $"Версия {version.Version} поставлена в очередь. Свободный worker сейчас не подключён: веб-сервер ebuild не запускает, задача останется в очереди.",
            ErrorMessage = workerAvailable ? null : "Ожидание подключения изолированного worker."
        };
        db.BuildTasks.Add(task);
        await db.SaveChangesAsync(cancellationToken);
        return new(true, task.LogContent, task.Id, workerAvailable);
    }

    public async Task<bool> HasIdleWorkerAsync(string? architecture, CancellationToken cancellationToken)
    {
        var cutoff = DateTime.UtcNow.AddSeconds(-WorkerAgentService.HeartbeatSeconds);
        return await db.Workers.AnyAsync(w =>
            w.AgentConnected &&
            w.Status == WorkerStatus.Idle &&
            w.LastHeartbeat >= cutoff &&
            (architecture == null || w.Architecture == architecture), cancellationToken);
    }
}
