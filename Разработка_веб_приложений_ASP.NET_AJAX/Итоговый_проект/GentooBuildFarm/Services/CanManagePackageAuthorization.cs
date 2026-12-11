using System.Security.Claims;
using GentooBuildFarm.Models;
using Microsoft.AspNetCore.Authorization;

namespace GentooBuildFarm.Services;

public sealed class CanManagePackageRequirement : IAuthorizationRequirement { }

public sealed class CanManagePackageHandler
    : AuthorizationHandler<CanManagePackageRequirement, Package>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context,
        CanManagePackageRequirement requirement, Package package)
    {
        if (context.User.IsInRole("Admin"))
        {
            context.Succeed(requirement);
            return;
        }

        var userId = context.User.FindFirstValue(ClaimTypes.NameIdentifier)
                     ?? context.User.FindFirstValue("sub");
        if (!string.IsNullOrEmpty(userId) && package.AddedById == userId)
            context.Succeed(requirement);
        await Task.CompletedTask;
    }
}
