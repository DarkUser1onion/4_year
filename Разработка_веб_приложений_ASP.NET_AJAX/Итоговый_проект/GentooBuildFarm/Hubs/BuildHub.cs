using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace GentooBuildFarm.Hubs;

[Authorize]
public class BuildHub : Hub
{
    public Task JoinTaskGroup(int id) =>
        Groups.AddToGroupAsync(Context.ConnectionId, $"task-{id}");

    public Task LeaveTaskGroup(int id) =>
        Groups.RemoveFromGroupAsync(Context.ConnectionId, $"task-{id}");

    public Task JoinPackageGroup(int id) =>
        Groups.AddToGroupAsync(Context.ConnectionId, $"package-{id}");

    public override async Task OnConnectedAsync()
    {
        if (Context.User?.IsInRole("Admin") == true ||
            Context.User?.IsInRole("Maintainer") == true)
            await Groups.AddToGroupAsync(Context.ConnectionId, "maintainers");
        await base.OnConnectedAsync();
    }
}
