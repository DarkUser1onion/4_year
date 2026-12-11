using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using GentooBuildFarm.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.IdentityModel.Tokens;

namespace GentooBuildFarm.Services;

public class JwtTokenService(IConfiguration configuration, UserManager<AppUser> users)
{
    public async Task<string> CreateTokenAsync(AppUser user)
    {
        var roles = await users.GetRolesAsync(user);
        var claims = new List<Claim>
        {
            new("sub", user.Id),
            new("email", user.Email ?? ""),
            new("unique_name", user.UserName ?? "")
        };
        claims.AddRange(roles.Select(role => new Claim("role", role)));
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(configuration["Jwt:Key"]!));
        var token = new JwtSecurityToken(configuration["Jwt:Issuer"], configuration["Jwt:Audience"],
            claims, expires: DateTime.UtcNow.AddHours(4),
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
