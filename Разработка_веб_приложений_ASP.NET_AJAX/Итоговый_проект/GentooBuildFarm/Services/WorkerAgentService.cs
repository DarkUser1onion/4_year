using System.Security.Cryptography;
using System.Text;
using GentooBuildFarm.Data;
using GentooBuildFarm.Models;
using Microsoft.EntityFrameworkCore;

namespace GentooBuildFarm.Services;

public sealed record WorkerTaskAssignment(
    int TaskId, int PackageId, int? PackageVersionId, string Category, string PackageName,
    string Version, string EbuildFileName, string? Architecture);

public sealed class WorkerAgentService(ApplicationDbContext db, IConfiguration configuration, IWebHostEnvironment environment)
{
    public const int HeartbeatSeconds = 45;
    private const int MaxLogChars = 200_000;
    private const int MaxLineChars = 4_000;

    public bool IsTokenConfigured => !string.IsNullOrWhiteSpace(configuration["Worker:Token"]);

    public bool TokenMatches(string? provided)
    {
        var expected = configuration["Worker:Token"];
        if (string.IsNullOrWhiteSpace(expected) || string.IsNullOrEmpty(provided)) return false;
        var actualHash = SHA256.HashData(Encoding.UTF8.GetBytes(provided));
        var expectedHash = SHA256.HashData(Encoding.UTF8.GetBytes(expected));
        return CryptographicOperations.FixedTimeEquals(actualHash, expectedHash);
    }

    public async Task<Worker?> HeartbeatAsync(string name, string architecture, CancellationToken cancellationToken)
    {
        if (!IsSafeName(name) || !IsSafeName(architecture)) return null;
        var worker = await db.Workers.FirstOrDefaultAsync(w => w.Name == name, cancellationToken);
        if (worker is null)
        {
            worker = new Worker { Name = name, Architecture = architecture };
            db.Workers.Add(worker);
        }
        else worker.Architecture = architecture;

        var hasActiveTask = await db.BuildTasks.AnyAsync(
            t => t.WorkerId == worker.Id && t.Status == BuildStatus.Building, cancellationToken);
        worker.Status = hasActiveTask ? WorkerStatus.Busy : WorkerStatus.Idle;
        worker.AgentConnected = true;
        worker.LastHeartbeat = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return worker;
    }

    public async Task<WorkerTaskAssignment?> ClaimAsync(string workerName, CancellationToken cancellationToken)
    {
        if (!IsSafeName(workerName)) return null;
        var cutoff = DateTime.UtcNow.AddSeconds(-HeartbeatSeconds);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var worker = await db.Workers.FirstOrDefaultAsync(w => w.Name == workerName, cancellationToken);
        if (worker is null || !worker.AgentConnected || worker.Status != WorkerStatus.Idle || worker.LastHeartbeat < cutoff)
            return null;

        var task = await db.BuildTasks
            .Include(t => t.Package)
            .Include(t => t.PackageVersion)
            .Where(t => t.Status == BuildStatus.Queued)
            .Where(t => t.Architecture == null || t.Architecture == worker.Architecture)
            .OrderByDescending(t => t.Priority)
            .ThenBy(t => t.Id)
            .FirstOrDefaultAsync(cancellationToken);
        if (task?.Package is null || task.PackageVersion is null) return null;

        task.Status = BuildStatus.Building;
        task.StartedAt = DateTime.UtcNow;
        task.WorkerId = worker.Id;
        task.ErrorMessage = null;
        task.LogContent = Append(task.LogContent, $"Задачу принял worker {worker.Name}. Сборка выполняется только в его изолированной среде.");
        worker.Status = WorkerStatus.Busy;
        worker.LastHeartbeat = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new WorkerTaskAssignment(
            task.Id, task.PackageId, task.PackageVersionId, task.Package.Category, task.Package.Name,
            task.PackageVersion?.Version ?? task.Package.Version,
            task.PackageVersion?.EbuildFileName ?? "",
            task.Architecture ?? worker.Architecture);
    }

    public async Task<bool> AppendLogAsync(int taskId, string workerName, string line, CancellationToken cancellationToken)
    {
        var task = await AssignedTaskAsync(taskId, workerName, cancellationToken);
        if (task is null) return false;
        var safeLine = line.Length > MaxLineChars ? line[..MaxLineChars] : line;
        task.LogContent = Append(task.LogContent, safeLine);
        if (task.Worker is not null) task.Worker.LastHeartbeat = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<bool> CompleteAsync(
        int taskId, string workerName, bool success, int? exitCode, string? log, string? error, CancellationToken cancellationToken)
    {
        var task = await AssignedTaskAsync(taskId, workerName, cancellationToken);
        if (task is null) return false;
        task.Status = success ? BuildStatus.Success : BuildStatus.Failed;
        task.ExitCode = exitCode ?? (success ? 0 : 1);
        task.FinishedAt = DateTime.UtcNow;
        task.ErrorMessage = string.IsNullOrWhiteSpace(error) ? null : Trim(error, 2_000);
        if (!string.IsNullOrWhiteSpace(log)) task.LogContent = Trim(log, MaxLogChars);
        else task.LogContent = Append(task.LogContent, success
            ? "Worker сообщил об успешном завершении."
            : "Worker сообщил об ошибке сборки.");
        if (task.Worker is not null)
        {
            task.Worker.Status = WorkerStatus.Idle;
            task.Worker.LastHeartbeat = DateTime.UtcNow;
            task.Worker.AgentConnected = true;
        }
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<IReadOnlyList<BuildTask>> SweepStaleAsync(CancellationToken cancellationToken)
    {
        var cutoff = DateTime.UtcNow.AddSeconds(-HeartbeatSeconds);
        var stale = await db.Workers.Where(w => w.AgentConnected && w.LastHeartbeat < cutoff).ToListAsync(cancellationToken);
        var failed = new List<BuildTask>();
        foreach (var worker in stale)
        {
            worker.AgentConnected = false;
            worker.Status = WorkerStatus.Offline;
            var tasks = await db.BuildTasks
                .Where(t => t.WorkerId == worker.Id && t.Status == BuildStatus.Building)
                .ToListAsync(cancellationToken);
            foreach (var task in tasks)
            {
                task.Status = BuildStatus.Failed;
                task.FinishedAt = DateTime.UtcNow;
                task.ExitCode = null;
                task.ErrorMessage = "Worker перестал отвечать. Веб-сервер не выполняет ebuild; задача закрыта как потерянная.";
                task.LogContent = Append(task.LogContent, task.ErrorMessage);
                failed.Add(task);
            }
        }
        if (stale.Count > 0) await db.SaveChangesAsync(cancellationToken);
        return failed;
    }

    public async Task<(Stream Stream, string FileName)?> OpenTaskArchiveAsync(int taskId, string workerName, CancellationToken cancellationToken)
    {
        var task = await AssignedTaskAsync(taskId, workerName, cancellationToken);
        if (task?.Package is null || task.PackageVersion is null) return null;
        if (!RepositoryStorage.TryMap(environment, task.PackageVersion.StoragePath, out var directory) || !Directory.Exists(directory))
            return null;

        var temp = Path.Combine(Path.GetTempPath(), $"gbf-task-{taskId}-{Guid.NewGuid():N}.zip");
        await using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
        {
            using var archive = new System.IO.Compression.ZipArchive(file, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true);
            foreach (var path in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
            {
                var relative = Path.GetRelativePath(directory, path).Replace('\\', '/');
                if (relative.Split('/').Any(segment => segment is "" or "." or "..")) continue;
                var entry = archive.CreateEntry(relative, System.IO.Compression.CompressionLevel.Fastest);
                await using var input = File.OpenRead(path);
                await using var output = entry.Open();
                await input.CopyToAsync(output, cancellationToken);
            }
        }

        var stream = new FileStream(temp, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.DeleteOnClose);
        var fileName = $"{task.Package.Category}-{task.Package.Name}-{task.PackageVersion.Version}.zip";
        return (stream, fileName);
    }

    private async Task<BuildTask?> AssignedTaskAsync(int taskId, string workerName, CancellationToken cancellationToken)
    {
        if (!IsSafeName(workerName)) return null;
        return await db.BuildTasks
            .Include(t => t.Worker)
            .Include(t => t.Package)
            .Include(t => t.PackageVersion)
            .FirstOrDefaultAsync(t =>
                t.Id == taskId &&
                t.Status == BuildStatus.Building &&
                t.Worker != null &&
                t.Worker.Name == workerName, cancellationToken);
    }

    private static bool IsSafeName(string? value) =>
        !string.IsNullOrWhiteSpace(value) &&
        value.Length <= 100 &&
        value.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '_' or '-' or '.' or '+');

    private static string Append(string current, string line)
    {
        var next = string.IsNullOrEmpty(current) ? line : current + Environment.NewLine + line;
        return Trim(next, MaxLogChars);
    }

    private static string Trim(string value, int max) => value.Length <= max ? value : value[^max..];
}
