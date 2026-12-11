using System.ComponentModel.DataAnnotations;
using GentooBuildFarm.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace GentooBuildFarm.Pages.Account;

public class LoginModel(SignInManager<AppUser> signIn) : PageModel
{
    public class LoginInput
    {
        [Required, EmailAddress] public string Email { get; set; } = "";
        [Required, DataType(DataType.Password)] public string Password { get; set; } = "";
        public bool RememberMe { get; set; }
    }
    [BindProperty] public LoginInput Input { get; set; } = new();
    public async Task<IActionResult> OnPostAsync()
    {
        if (!ModelState.IsValid) return Page();
        var result = await signIn.PasswordSignInAsync(Input.Email, Input.Password, Input.RememberMe, false);
        if (result.Succeeded) return RedirectToPage("/Index");
        ModelState.AddModelError("", "Неверный email или пароль.");
        return Page();
    }
}
