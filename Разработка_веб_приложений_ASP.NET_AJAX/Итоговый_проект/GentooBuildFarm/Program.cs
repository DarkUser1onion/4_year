using System.Text;
using GentooBuildFarm.Data;
using GentooBuildFarm.Hubs;
using GentooBuildFarm.Models;
using GentooBuildFarm.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlite(builder.Configuration.GetConnectionString("DefaultConnection")));

builder.Services.AddIdentity<AppUser, IdentityRole>(options =>
{
    options.Password.RequiredLength = 8;
    options.Password.RequireDigit = true;
    options.User.RequireUniqueEmail = true;
})
.AddEntityFrameworkStores<ApplicationDbContext>()
.AddDefaultTokenProviders();

var jwtKey = builder.Configuration["Jwt:Key"];
if (string.IsNullOrWhiteSpace(jwtKey))
{
    if (!builder.Environment.IsDevelopment())
        throw new InvalidOperationException("Configure Jwt:Key using a secret environment variable before production startup.");
    jwtKey = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(48));
    Console.WriteLine("WARNING: using an ephemeral development JWT key; tokens will be invalid after restart.");
}
builder.Configuration["Jwt:Key"] = jwtKey;
builder.Services.AddAuthentication()
    .AddJwtBearer(JwtBearerDefaults.AuthenticationScheme, options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = builder.Configuration["Jwt:Issuer"],
            ValidAudience = builder.Configuration["Jwt:Audience"],
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
            NameClaimType = "sub",
            RoleClaimType = "role"
        };
        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var token = context.Request.Query["access_token"];
                if (!string.IsNullOrEmpty(token) &&
                    context.HttpContext.Request.Path.StartsWithSegments("/hubs/build"))
                    context.Token = token;
                return Task.CompletedTask;
            }
        };
    });

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("CanManagePackage", policy =>
        policy.Requirements.Add(new CanManagePackageRequirement()));
});
builder.Services.AddScoped<Microsoft.AspNetCore.Authorization.IAuthorizationHandler, CanManagePackageHandler>();

builder.Services.AddRazorPages();
builder.Services.AddControllers();
builder.Services.AddSignalR();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddScoped<JwtTokenService>();
builder.Services.AddScoped<PackageArchiveService>();
builder.Services.AddScoped<PackageNotificationService>();
builder.Services.AddScoped<BuildQueueService>();
builder.Services.AddScoped<WorkerAgentService>();
builder.Services.AddScoped<SubscriptionService>();
builder.Services.AddScoped<PackageRemovalService>();
builder.Services.AddHostedService<BuildRunnerService>();
builder.Services.AddAntiforgery(options => options.HeaderName = "X-CSRF-TOKEN");

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    await db.Database.EnsureCreatedAsync();
    // Совместимый bootstrap для БД, ранее созданных через EnsureCreated.
    // IF NOT EXISTS не затрагивает существующие учётные записи и таблицы.
	await db.Database.ExecuteSqlRawAsync("""
	    CREATE TABLE IF NOT EXISTS "PackageNotifications" (
	        "Id" INTEGER NOT NULL CONSTRAINT "PK_PackageNotifications" PRIMARY KEY AUTOINCREMENT,
	        "UserId" TEXT NOT NULL,
	        "PackageId" INTEGER NOT NULL,
	        "PackageVersionId" INTEGER NOT NULL,
	        "Message" TEXT NOT NULL,
	        "CreatedAt" TEXT NOT NULL,
	        "IsRead" INTEGER NOT NULL DEFAULT 0,
	        CONSTRAINT "FK_PackageNotifications_AspNetUsers_UserId"
	            FOREIGN KEY ("UserId") REFERENCES "AspNetUsers" ("Id") ON DELETE CASCADE,
	        CONSTRAINT "FK_PackageNotifications_Packages_PackageId"
	            FOREIGN KEY ("PackageId") REFERENCES "Packages" ("Id") ON DELETE CASCADE,
	        CONSTRAINT "FK_PackageNotifications_PackageVersions_PackageVersionId"
	            FOREIGN KEY ("PackageVersionId") REFERENCES "PackageVersions" ("Id") ON DELETE CASCADE
	    );

	    CREATE INDEX IF NOT EXISTS "IX_PackageNotifications_UserId_IsRead_CreatedAt"
	        ON "PackageNotifications" ("UserId", "IsRead", "CreatedAt");
	    """);

	await SeedData.InitializeAsync(scope.ServiceProvider);
}

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}
else
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.Use(async (context, next) =>
{
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["X-Frame-Options"] = "DENY";
    context.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    context.Response.Headers["Content-Security-Policy"] =
        "default-src 'self'; script-src 'self' 'unsafe-inline'; style-src 'self' 'unsafe-inline'; connect-src 'self' ws: wss:";
    await next();
});
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();

app.MapRazorPages();
app.MapControllers();
app.MapHub<BuildHub>("/hubs/build");
app.Run();
