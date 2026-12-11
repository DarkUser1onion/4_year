using GentooBuildFarm.Services;
using Microsoft.AspNetCore.Mvc;

namespace GentooBuildFarm.Controllers;

/// <summary>
/// REST API для изолированных worker-агентов. Защищён статическим токеном Worker:Token.
/// Веб-сервер никогда не выполняет ebuild — сборка происходит исключительно на стороне агента.
/// </summary>
[ApiController, Route("api/v1/worker")]
public class WorkerController(WorkerAgentService agents, ILogger<WorkerController> logger) : ControllerBase
{
    private bool Authorized() => agents.TokenMatches(Request.Headers["X-Worker-Token"].FirstOrDefault());

    /// <summary>
    /// Heartbeat: agент сообщает о своём существовании, получает worker ID.
    /// POST /api/v1/worker/heartbeat
    /// </summary>
    [HttpPost("heartbeat")]
    public async Task<IActionResult> Heartbeat([FromBody] WorkerHeartbeatRequest request,
        CancellationToken cancellationToken)
    {
        if (!Authorized()) return Unauthorized(new { message = "Invalid worker token." });
        if (string.IsNullOrWhiteSpace(request.Name) || string.IsNullOrWhiteSpace(request.Architecture))
            return BadRequest(new { message = "Name and Architecture are required." });

        var worker = await agents.HeartbeatAsync(request.Name, request.Architecture, cancellationToken);
        if (worker is null) return BadRequest(new { message = "Name or Architecture contains invalid characters." });

        logger.LogInformation("Worker heartbeat: {Name} ({Architecture})", request.Name, request.Architecture);
        return Ok(new { worker.Id, worker.Name, worker.Architecture, worker.Status });
    }

    /// <summary>
    /// Агент запрашивает следующее задание из очереди.
    /// POST /api/v1/worker/claim
    /// </summary>
    [HttpPost("claim")]
    public async Task<IActionResult> Claim([FromBody] WorkerClaimRequest request,
        CancellationToken cancellationToken)
    {
        if (!Authorized()) return Unauthorized(new { message = "Invalid worker token." });
        if (string.IsNullOrWhiteSpace(request.WorkerName))
            return BadRequest(new { message = "WorkerName is required." });

        var task = await agents.ClaimAsync(request.WorkerName, cancellationToken);
        if (task is null) return NoContent();

        logger.LogInformation("Task {TaskId} claimed by worker {WorkerName}", task.TaskId, request.WorkerName);
        return Ok(task);
    }

    /// <summary>
    /// Агент добавляет строку в лог задачи во время сборки.
    /// POST /api/v1/worker/log
    /// </summary>
    [HttpPost("log")]
    public async Task<IActionResult> AppendLog([FromBody] WorkerLogRequest request,
        CancellationToken cancellationToken)
    {
        if (!Authorized()) return Unauthorized(new { message = "Invalid worker token." });
        if (request.TaskId <= 0 || string.IsNullOrWhiteSpace(request.WorkerName))
            return BadRequest(new { message = "TaskId and WorkerName are required." });

        var ok = await agents.AppendLogAsync(request.TaskId, request.WorkerName,
            request.Line ?? string.Empty, cancellationToken);
        return ok ? NoContent() : NotFound(new { message = "Task not found or not assigned to this worker." });
    }

    /// <summary>
    /// Агент сообщает о завершении сборки (успех или ошибка).
    /// POST /api/v1/worker/complete
    /// </summary>
    [HttpPost("complete")]
    public async Task<IActionResult> Complete([FromBody] WorkerCompleteRequest request,
        CancellationToken cancellationToken)
    {
        if (!Authorized()) return Unauthorized(new { message = "Invalid worker token." });
        if (request.TaskId <= 0 || string.IsNullOrWhiteSpace(request.WorkerName))
            return BadRequest(new { message = "TaskId and WorkerName are required." });

        logger.LogInformation("Task {TaskId} complete: success={Success}, exitCode={ExitCode}",
            request.TaskId, request.Success, request.ExitCode);

        var ok = await agents.CompleteAsync(request.TaskId, request.WorkerName,
            request.Success, request.ExitCode, request.Log, request.Error, cancellationToken);
        return ok ? NoContent() : NotFound(new { message = "Task not found or not assigned to this worker." });
    }

    /// <summary>
    /// Агент скачивает ZIP-архив ebuild-дерева версии для сборки.
    /// GET /api/v1/worker/tasks/{taskId}/archive?workerName=...
    /// </summary>
    [HttpGet("tasks/{taskId:int}/archive")]
    public async Task<IActionResult> TaskArchive(int taskId, [FromQuery] string workerName,
        CancellationToken cancellationToken)
    {
        if (!Authorized()) return Unauthorized(new { message = "Invalid worker token." });
        if (string.IsNullOrWhiteSpace(workerName))
            return BadRequest(new { message = "workerName is required." });

        var result = await agents.OpenTaskArchiveAsync(taskId, workerName, cancellationToken);
        if (result is null) return NotFound(new { message = "Archive not found." });

        logger.LogInformation("Archive for task {TaskId} served to worker {WorkerName}", taskId, workerName);
        return File(result.Value.Stream, "application/zip", result.Value.FileName);
    }
}

public record WorkerHeartbeatRequest(string Name, string Architecture);
public record WorkerClaimRequest(string WorkerName);
public record WorkerLogRequest(int TaskId, string WorkerName, string? Line);
public record WorkerCompleteRequest(int TaskId, string WorkerName, bool Success, int? ExitCode, string? Log, string? Error);
