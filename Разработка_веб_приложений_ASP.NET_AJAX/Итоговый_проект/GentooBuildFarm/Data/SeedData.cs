using GentooBuildFarm.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace GentooBuildFarm.Data;

public static class SeedData
{
    public static async Task InitializeAsync(IServiceProvider services)
    {
        var roles = new[] { "Admin", "Maintainer", "Builder", "User" };
        var roleManager = services.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var role in roles)
            if (!await roleManager.RoleExistsAsync(role))
                await roleManager.CreateAsync(new IdentityRole(role));

        var db = services.GetRequiredService<ApplicationDbContext>();
        if (!await db.UseFlags.AnyAsync())
        {
            db.UseFlags.AddRange(
                new UseFlag { Name = "X", Description = "X Window System support" },
                new UseFlag { Name = "wayland", Description = "Wayland support" },
                new UseFlag { Name = "ssl", Description = "SSL/TLS support" },
                new UseFlag { Name = "doc", Description = "Build documentation" });
        }
        if (!await db.Workers.AnyAsync())
        {
            db.Workers.AddRange(
                new Worker { Name = "gentoo-amd64-01", Architecture = "amd64" },
                new Worker { Name = "gentoo-arm64-01", Architecture = "arm64" });
        }
        await db.SaveChangesAsync();

        var email = Environment.GetEnvironmentVariable("SEED_ADMIN_EMAIL");
        var password = Environment.GetEnvironmentVariable("SEED_ADMIN_PASSWORD");
        if (!string.IsNullOrWhiteSpace(email) && !string.IsNullOrWhiteSpace(password))
        {
            var users = services.GetRequiredService<UserManager<AppUser>>();
            var admin = await users.FindByEmailAsync(email);
            if (admin is null)
            {
                admin = new AppUser { UserName = email, Email = email, EmailConfirmed = true,
                    Nickname = "Administrator" };
                var result = await users.CreateAsync(admin, password);
                if (result.Succeeded) await users.AddToRoleAsync(admin, "Admin");
            }
        }
    }
}
