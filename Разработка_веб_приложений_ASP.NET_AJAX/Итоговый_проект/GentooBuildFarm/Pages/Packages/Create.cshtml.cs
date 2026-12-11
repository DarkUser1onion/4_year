using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace GentooBuildFarm.Pages.Packages;

[Authorize(Roles = "Maintainer,Admin")]
public class CreateModel : PageModel
{
    public IActionResult OnGet() => RedirectToPage("/Repository/Upload");
    public IActionResult OnPost() => RedirectToPage("/Repository/Upload");
}
