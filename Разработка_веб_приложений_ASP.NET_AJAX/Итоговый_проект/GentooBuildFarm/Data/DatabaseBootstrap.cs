using GentooBuildFarm.Models;
using GentooBuildFarm.Services;
using Microsoft.EntityFrameworkCore;

namespace GentooBuildFarm.Data;

public static class DatabaseBootstrap
{
    public static async Task InitializeAsync(ApplicationDbContext db, IWebHostEnvironment environment, CancellationToken cancellationToken = default)
    {
        var connection = db.Database.GetDbConnection();
        await connection.OpenAsync(cancellationToken);
        var hasUsers = await TableExistsAsync(connection, "AspNetUsers", cancellationToken);
        var migrations = db.Database.GetMigrations().ToList();

        if (!hasUsers)
        {
            if (migrations.Count > 0) await db.Database.MigrateAsync(cancellationToken);
            else await db.Database.EnsureCreatedAsync(cancellationToken);
        }

        await SqliteSchemaPatcher.ApplyAsync(connection, cancellationToken);

        if (hasUsers && migrations.Count > 0)
        {
            var hasHistory = await TableExistsAsync(connection, "__EFMigrationsHistory", cancellationToken);
            if (!hasHistory)
            {
                await db.Database.ExecuteSqlRawAsync("""
                    CREATE TABLE IF NOT EXISTS "__EFMigrationsHistory" (
                        "MigrationId" TEXT NOT NULL CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY,
                        "ProductVersion" TEXT NOT NULL
                    );
                    """, cancellationToken);
                var productVersion = typeof(ApplicationDbContext).Assembly.GetName().Version?.ToString() ?? "10.0.0";
                foreach (var id in migrations)
                {
                    await db.Database.ExecuteSqlInterpolatedAsync(
                        $"""INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ({id}, {productVersion})""",
                        cancellationToken);
                }
            }
            else await db.Database.MigrateAsync(cancellationToken);
        }

        await BackfillMetadataAsync(db, environment, cancellationToken);
    }

    private static async Task BackfillMetadataAsync(ApplicationDbContext db, IWebHostEnvironment environment, CancellationToken cancellationToken)
    {
        var pending = await db.PackageVersions.Where(v => !v.MetadataParsed).ToListAsync(cancellationToken);
        if (pending.Count == 0) return;
        var packageIds = pending.Select(v => v.PackageId).Distinct().ToList();
        var packages = await db.Packages.Where(p => packageIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, cancellationToken);

        foreach (var version in pending)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!packages.TryGetValue(version.PackageId, out var package) ||
                !RepositoryStorage.TryMap(environment, version.StoragePath, out var directory) ||
                !Directory.Exists(directory))
            {
                version.MetadataParsed = true;
                continue;
            }

            var ebuildPath = Path.Combine(directory, version.EbuildFileName);
            if (!File.Exists(ebuildPath))
            {
                version.MetadataParsed = true;
                continue;
            }

            var text = await File.ReadAllTextAsync(ebuildPath, cancellationToken);
            var metadata = EbuildMetadataParser.Parse(text, package.Name, package.Category, version.Version);
            EbuildMetadataMapper.Apply(version, metadata);
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private static async Task<bool> TableExistsAsync(System.Data.Common.DbConnection connection, string table, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT 1 FROM sqlite_master WHERE type = 'table' AND name = $name LIMIT 1;";
        var parameter = command.CreateParameter();
        parameter.ParameterName = "$name";
        parameter.Value = table;
        command.Parameters.Add(parameter);
        var result = await command.ExecuteScalarAsync(cancellationToken);
        return result is not null && result is not DBNull;
    }
}
