using GentooBuildFarm.Models;
using GentooBuildFarm.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace GentooBuildFarm.Controllers;

[ApiController, Route("api/v1/auth")]
public class AuthController(UserManager<AppUser> users, SignInManager<AppUser> signIn,
    JwtTokenService tokens) : ControllerBase
{
    [HttpPost("login")]
    public async Task<IActionResult> Login(LoginRequest request)
    {
        var user = await users.FindByEmailAsync(request.Email);
        if (user is null || !(await signIn.CheckPasswordSignInAsync(user, request.Password, false)).Succeeded)
            return Unauthorized(new { message = "Invalid email or password" });
        return Ok(new { token = await tokens.CreateTokenAsync(user) });
    }
}
