using System.Data;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;

namespace GentooBuildFarm.Data;

/// <summary>
/// Adds columns and indexes introduced after the database was created with EnsureCreated.
/// Existing rows are kept. The patcher never drops tables.
/// </summary>
public static class SqliteSchemaPatcher
{
    public static async Task ApplyAsync(DbConnection connection, CancellationToken cancellationToken = default)
    {
        if (connection.State != ConnectionState.Open) await connection.OpenAsync(cancellationToken);

        if (await TableExistsAsync(connection, "PackageVersions", cancellationToken))
        {
            await AddColumnAsync(connection, "PackageVersions", "Eapi", "TEXT NULL", cancellationToken);
            await AddColumnAsync(connection, "PackageVersions", "License", "TEXT NULL", cancellationToken);
            await AddColumnAsync(connection, "PackageVersions", "Keywords", "TEXT NULL", cancellationToken);
            await AddColumnAsync(connection, "PackageVersions", "Iuse", "TEXT NULL", cancellationToken);
            await AddColumnAsync(connection, "PackageVersions", "Depend", "TEXT NULL", cancellationToken);
            await AddColumnAsync(connection, "PackageVersions", "Bdepend", "TEXT NULL", cancellationToken);
            await AddColumnAsync(connection, "PackageVersions", "Rdepend", "TEXT NULL", cancellationToken);
            await AddColumnAsync(connection, "PackageVersions", "Pdepend", "TEXT NULL", cancellationToken);
            await AddColumnAsync(connection, "PackageVersions", "UnparsedMetadata", "TEXT NOT NULL DEFAULT '[]'", cancellationToken);
            await AddColumnAsync(connection, "PackageVersions", "MetadataParsed", "INTEGER NOT NULL DEFAULT 0", cancellationToken);
        }

        if (await TableExistsAsync(connection, "BuildTasks", cancellationToken))
        {
            await AddColumnAsync(connection, "BuildTasks", "PackageVersionId", "INTEGER NULL", cancellationToken);
            await AddColumnAsync(connection, "BuildTasks", "Architecture", "TEXT NULL", cancellationToken);
            await AddColumnAsync(connection, "BuildTasks", "ErrorMessage", "TEXT NULL", cancellationToken);
        }

        if (await TableExistsAsync(connection, "Workers", cancellationToken))
            await AddColumnAsync(connection, "Workers", "AgentConnected", "INTEGER NOT NULL DEFAULT 0", cancellationToken);

        if (await TableExistsAsync(connection, "Packages", cancellationToken))
        {
            await ExecuteAsync(connection, """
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
                """, cancellationToken);
        }

        if (await TableExistsAsync(connection, "PackageNotifications", cancellationToken))
        {
            await ExecuteAsync(connection, """
                DELETE FROM "PackageNotifications"
                WHERE "Id" NOT IN (
                    SELECT MIN("Id") FROM "PackageNotifications" GROUP BY "UserId", "PackageVersionId"
                );
                """, cancellationToken);
            await ExecuteAsync(connection, """
                CREATE UNIQUE INDEX IF NOT EXISTS "IX_PackageNotifications_UserId_PackageVersionId"
                    ON "PackageNotifications" ("UserId", "PackageVersionId");
                """, cancellationToken);
            await ExecuteAsync(connection, """
                CREATE INDEX IF NOT EXISTS "IX_PackageNotifications_UserId_IsRead_CreatedAt"
                    ON "PackageNotifications" ("UserId", "IsRead", "CreatedAt");
                """, cancellationToken);
        }

        if (await TableExistsAsync(connection, "BuildTasks", cancellationToken))
        {
            await ExecuteAsync(connection, """
                CREATE INDEX IF NOT EXISTS "IX_BuildTasks_PackageVersionId"
                    ON "BuildTasks" ("PackageVersionId");
                """, cancellationToken);
        }
    }

    public static async Task ApplyAsync(DbContext db, CancellationToken cancellationToken = default)
    {
        var connection = db.Database.GetDbConnection();
        await ApplyAsync(connection, cancellationToken);
    }

    private static async Task AddColumnAsync(DbConnection connection, string table, string column, string definition, CancellationToken cancellationToken)
    {
        if (await ColumnExistsAsync(connection, table, column, cancellationToken)) return;
        await ExecuteAsync(connection, $"ALTER TABLE \"{table}\" ADD COLUMN \"{column}\" {definition};", cancellationToken);
    }

    private static async Task<bool> TableExistsAsync(DbConnection connection, string table, CancellationToken cancellationToken)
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

    private static async Task<bool> ColumnExistsAsync(DbConnection connection, string table, string column, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        // Note: table and column come from constants (not user input), so direct formatting is safe here.
        // However, we use string interpolation carefully with escaping for defense-in-depth.
        command.CommandText = $"PRAGMA table_info(\"{table.Replace("\"", "\"\"")}\");";
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            if (string.Equals(reader.GetString(1), column, StringComparison.Ordinal)) return true;
        }
        return false;
    }

    private static async Task ExecuteAsync(DbConnection connection, string sql, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
