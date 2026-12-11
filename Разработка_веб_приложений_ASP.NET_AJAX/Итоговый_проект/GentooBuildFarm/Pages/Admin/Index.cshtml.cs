using GentooBuildFarm.Data;
using GentooBuildFarm.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GentooBuildFarm.Pages.Admin;

[Authorize(Roles = "Admin")]
public class IndexModel(
    UserManager<AppUser> users,
    ApplicationDbContext db) : PageModel
{
    private static readonly string[] AllowedRoles = ["User", "Builder", "Maintainer", "Admin"];

    public List<AppUser> Users { get; private set; } = new();
    public Dictionary<string, IList<string>> Roles { get; private set; } = new();
    public Dictionary<string, bool> Locked { get; private set; } = new();
    public string CurrentUserId => users.GetUserId(User) ?? "";
    [TempData] public string? StatusMessage { get; set; }

    public async Task OnGetAsync() => await LoadUsersAsync();

    public async Task<IActionResult> OnPostChangeRoleAsync(string userId, string role)
    {
        if (!AllowedRoles.Contains(role, StringComparer.Ordinal)) return BadRequest("Неизвестная роль.");
        var user = await users.FindByIdAsync(userId);
        if (user is null) return NotFound();
        var currentRoles = await users.GetRolesAsync(user);
        if (currentRoles.Contains("Admin") && role != "Admin" && await CountAdminsAsync() <= 1)
            return RedirectWithMessage("Нельзя снять роль у последнего администратора.");
        if (currentRoles.Contains(role)) return RedirectWithMessage("У пользователя уже есть эта роль.");
        var remove = await users.RemoveFromRolesAsync(user, currentRoles);
        if (!remove.Succeeded) return RedirectWithMessage(Errors(remove));
        var add = await users.AddToRoleAsync(user, role);
        if (!add.Succeeded)
        {
            if (currentRoles.Count > 0) await users.AddToRolesAsync(user, currentRoles);
            return RedirectWithMessage(Errors(add));
        }
        await users.UpdateSecurityStampAsync(user);
        return RedirectWithMessage($"Роль пользователя {user.Email} изменена на {role}.");
    }

    public async Task<IActionResult> OnPostLockAsync(string userId)
    {
        if (userId == CurrentUserId) return RedirectWithMessage("Нельзя заблокировать собственную учётную запись.");
        var user = await users.FindByIdAsync(userId);
        if (user is null) return NotFound();
        if ((await users.GetRolesAsync(user)).Contains("Admin") && await CountAdminsAsync() <= 1)
            return RedirectWithMessage("Нельзя заблокировать последнего администратора.");
        var result = await users.SetLockoutEndDateAsync(user, DateTimeOffset.UtcNow.AddYears(100));
        if (result.Succeeded) await users.UpdateSecurityStampAsync(user);
        return RedirectWithMessage(result.Succeeded ? $"Пользователь {user.Email} заблокирован." : Errors(result));
    }

    public async Task<IActionResult> OnPostUnlockAsync(string userId)
    {
        var user = await users.FindByIdAsync(userId);
        if (user is null) return NotFound();
        var result = await users.SetLockoutEndDateAsync(user, null);
        if (result.Succeeded) await users.ResetAccessFailedCountAsync(user);
        return RedirectWithMessage(result.Succeeded ? $"Блокировка пользователя {user.Email} снята." : Errors(result));
    }

    public async Task<IActionResult> OnPostResetPasswordAsync(string userId, string newPassword)
    {
        var user = await users.FindByIdAsync(userId);
        if (user is null) return NotFound();
        if (string.IsNullOrWhiteSpace(newPassword) || newPassword.Length < 8)
            return RedirectWithMessage("Новый пароль должен содержать не менее 8 символов и соответствовать политике Identity.");
        var token = await users.GeneratePasswordResetTokenAsync(user);
        var result = await users.ResetPasswordAsync(user, token, newPassword);
        if (result.Succeeded)
        {
            await users.UpdateSecurityStampAsync(user);
            return RedirectWithMessage($"Пароль пользователя {user.Email} изменён. Передай ему новый пароль безопасным способом.");
        }
        return RedirectWithMessage(Errors(result));
    }

    public async Task<IActionResult> OnPostDeleteAsync(string userId)
    {
        if (userId == CurrentUserId) return RedirectWithMessage("Нельзя удалить собственную учётную запись.");
        var user = await users.FindByIdAsync(userId);
        if (user is null) return NotFound();
        var roles = await users.GetRolesAsync(user);
        if (roles.Contains("Admin") && await CountAdminsAsync() <= 1)
            return RedirectWithMessage("Нельзя удалить последнего администратора.");

        // Keep package/build history intact by transferring required ownership references
        // to the administrator performing the deletion before removing the identity.
        var actorId = CurrentUserId;
        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.Packages.Where(x => x.AddedById == userId).ExecuteUpdateAsync(s => s.SetProperty(x => x.AddedById, actorId));
        await db.BuildTasks.Where(x => x.TriggeredById == userId).ExecuteUpdateAsync(s => s.SetProperty(x => x.TriggeredById, actorId));
        await db.PackageVersions.Where(x => x.UploadedById == userId).ExecuteUpdateAsync(s => s.SetProperty(x => x.UploadedById, actorId));
        var result = await users.DeleteAsync(user);
        if (result.Succeeded)
            await transaction.CommitAsync();
        else
            await transaction.RollbackAsync();
        return RedirectWithMessage(result.Succeeded
            ? $"Учётная запись {user.Email} удалена. История пакетов и сборок сохранена; ссылки на пользователя заменены на администратора, выполнившего удаление."
            : Errors(result));
    }

    private async Task LoadUsersAsync()
    {
        Users = await users.Users.OrderBy(x => x.Email).ToListAsync();
        foreach (var user in Users)
        {
            Roles[user.Id] = await users.GetRolesAsync(user);
            Locked[user.Id] = await users.IsLockedOutAsync(user);
        }
    }

    private async Task<int> CountAdminsAsync() => (await users.GetUsersInRoleAsync("Admin")).Count;
    private IActionResult RedirectWithMessage(string message) { StatusMessage = message; return RedirectToPage(); }
    private static string Errors(IdentityResult result) => string.Join(" ", result.Errors.Select(x => x.Description));
}
