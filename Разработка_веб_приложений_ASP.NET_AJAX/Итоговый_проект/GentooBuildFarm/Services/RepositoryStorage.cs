namespace GentooBuildFarm.Services;

public static class RepositoryStorage
{
    public static string Root(IWebHostEnvironment environment) =>
        Path.GetFullPath(Path.Combine(environment.ContentRootPath, "App_Data", "Repository"));

    public static bool TryMap(IWebHostEnvironment environment, string? storagePath, out string fullPath)
    {
        fullPath = "";
        if (string.IsNullOrWhiteSpace(storagePath)) return false;
        var root = Root(environment);
        var prefix = root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var combined = Path.Combine(environment.ContentRootPath, storagePath.Replace('/', Path.DirectorySeparatorChar));
        fullPath = Path.GetFullPath(combined);
        return fullPath.StartsWith(prefix, StringComparison.Ordinal);
    }
}
