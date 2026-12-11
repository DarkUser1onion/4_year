using System.ComponentModel.DataAnnotations;
using GentooBuildFarm.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace GentooBuildFarm.Pages.Account;

public class RegisterModel(UserManager<AppUser> users, SignInManager<AppUser> signIn) : PageModel
{
    public class RegisterInput
    {
        [Required, EmailAddress] public string Email { get; set; } = "";
        [Required, StringLength(80)] public string Nickname { get; set; } = "";
        [Required, MinLength(8), DataType(DataType.Password)] public string Password { get; set; } = "";
        [Required, Compare(nameof(Password)), DataType(DataType.Password)] public string ConfirmPassword { get; set; } = "";
    }
    [BindProperty] public RegisterInput Input { get; set; } = new();
    public async Task<IActionResult> OnPostAsync()
    {
        if (!ModelState.IsValid) return Page();
        var user = new AppUser { UserName = Input.Email, Email = Input.Email, Nickname = Input.Nickname };
        var result = await users.CreateAsync(user, Input.Password);
        if (!result.Succeeded)
        {
            foreach (var error in result.Errors) ModelState.AddModelError("", error.Description);
            return Page();
        }
        await users.AddToRoleAsync(user, "User");
        await signIn.SignInAsync(user, false);
        return RedirectToPage("/Index");
    }
}
