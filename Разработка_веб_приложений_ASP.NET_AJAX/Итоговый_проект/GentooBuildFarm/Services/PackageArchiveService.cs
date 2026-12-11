using Org.BouncyCastle.Crypto.Digests;
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using GentooBuildFarm.Data;
using GentooBuildFarm.Models;
using Microsoft.EntityFrameworkCore;

namespace GentooBuildFarm.Services;

public sealed record ArchiveIssue(string Level, string Code, string Message);
public sealed record ArchiveUploadResult(bool Saved, bool Published, string Summary, IReadOnlyList<ArchiveIssue> Issues, int? PackageId, int? VersionId);

public sealed class PackageArchiveService(
    ApplicationDbContext db, IWebHostEnvironment environment, PackageNotificationService notifications)
{
    private const int MaxEntries = 2000;
    private const long MaxExpandedBytes = 200L * 1024 * 1024;
    private const long MaxSingleFileBytes = 64L * 1024 * 1024;
    private static readonly Regex SafeSegment = new("^[a-zA-Z0-9+_.-]+$", RegexOptions.Compiled);

    public async Task<ArchiveUploadResult> UploadFilesAsync(
        IReadOnlyList<IFormFile> uploadedFiles, IReadOnlyList<string> relativePaths,
        string userId, bool publish, CancellationToken cancellationToken, string? categoryOverride = null)
    {
        const int maxFiles = 2000;
        const long maxTotalBytes = 200L * 1024 * 1024;
        const long maxFileBytes = 64L * 1024 * 1024;

        if (uploadedFiles.Count == 0 || uploadedFiles.Count > maxFiles || relativePaths.Count != uploadedFiles.Count)
            return new(false, false, "Папка пуста, содержит слишком много файлов или не переданы относительные пути.",
                new[] { new ArchiveIssue("error", "folder.entries", "Нужно передать от 1 до 2000 файлов и путь для каждого файла.") }, null, null);

        long totalBytes = 0;
        foreach (var file in uploadedFiles)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (file.Length > maxFileBytes)
                return new(false, false, $"Файл {Path.GetFileName(file.FileName)} превышает 64 MiB.",
                    new[] { new ArchiveIssue("error", "folder.file_size", "Размер одного файла не должен превышать 64 MiB.") }, null, null);
            totalBytes += file.Length;
            if (totalBytes > maxTotalBytes)
                return new(false, false, "Общий размер выбранной папки превышает 200 MiB.",
                    new[] { new ArchiveIssue("error", "folder.total_size", "Общий размер файлов не должен превышать 200 MiB.") }, null, null);
        }

        var tempPath = Path.Combine(Path.GetTempPath(), $"gentoo-upload-{Guid.NewGuid():N}.zip");
        var seenPaths = new HashSet<string>(StringComparer.Ordinal);
        try
        {
            await using (var temp = new FileStream(tempPath, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None,
                81920, FileOptions.Asynchronous | FileOptions.DeleteOnClose))
            {
                using (var archive = new ZipArchive(temp, ZipArchiveMode.Create, leaveOpen: true))
                {
                    for (var index = 0; index < uploadedFiles.Count; index++)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var file = uploadedFiles[index];
                        // Relative paths come from File.webkitRelativePath via separate form fields.
                        // They are untrusted and are validated by the same ZIP validator below.
                        var suppliedPath = relativePaths[index];
                        if (string.IsNullOrWhiteSpace(suppliedPath))
                            return new(false, false, "У одного из файлов отсутствует относительный путь.",
                                new[] { new ArchiveIssue("error", "folder.path_missing", "Браузер не передал относительный путь файла.") }, null, null);
                        var relativePath = suppliedPath.Replace('\\', '/');
                        if (!string.IsNullOrWhiteSpace(categoryOverride))
                        {
                            if (!SafeSegment.IsMatch(categoryOverride))
                                return new(false, false, "Некорректное имя категории.", new[] { new ArchiveIssue("error", "category.invalid", "Категория должна содержать только буквы, цифры, +, _, точку или дефис.") }, null, null);
                            if (!relativePath.StartsWith(categoryOverride + "/", StringComparison.Ordinal))
                                relativePath = categoryOverride + "/" + relativePath;
                        }
                        if (relativePath.StartsWith('/') || Regex.IsMatch(relativePath, "^[A-Za-z]:") ||
                            relativePath.Contains('\0') || relativePath.Split('/').Any(x => string.IsNullOrEmpty(x) || x is "." or ".."))
                            return new(false, false, "Обнаружен недопустимый путь файла.",
                                new[] { new ArchiveIssue("error", "folder.path_invalid", "Путь должен быть относительным и не содержать . или ..") }, null, null);
                        if (!seenPaths.Add(relativePath))
                            return new(false, false, "В выбранной папке обнаружены повторяющиеся пути.",
                                new[] { new ArchiveIssue("error", "folder.path_duplicate", "Относительные пути файлов должны быть уникальными.") }, null, null);
                        var entry = archive.CreateEntry(relativePath, CompressionLevel.NoCompression);
                        await using var input = file.OpenReadStream();
                        await using var output = entry.Open();
                        await input.CopyToAsync(output, cancellationToken);
                    }
                }
                temp.Position = 0;
                return await UploadAsync(temp, userId, publish, cancellationToken);
            }
        }
        finally
        {
            try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch (IOException) { }
        }
    }

    public async Task<ArchiveUploadResult> UploadAsync(Stream source, string userId, bool publish, CancellationToken cancellationToken)
    {
        var issues = new List<ArchiveIssue>();
        using var archive = new ZipArchive(source, ZipArchiveMode.Read, leaveOpen: true);
        if (archive.Entries.Count == 0 || archive.Entries.Count > MaxEntries)
            return Failed("Архив пуст или содержит слишком много элементов.", "archive.entries");

        long expanded = 0;
        var files = new List<(ZipArchiveEntry Entry, string Path)>();
        var seenPaths = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in archive.Entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var normalized = entry.FullName.Replace('\\', '/');
            if (normalized.EndsWith('/')) continue;
            if (normalized.StartsWith('/') || Regex.IsMatch(normalized, "^[A-Za-z]:") || normalized.Split('/').Any(x => string.IsNullOrEmpty(x) || x == ".." || x == ".") || normalized.Contains('\0'))
                return Failed($"Недопустимый путь в ZIP: {entry.FullName}", "archive.path");
            if (!seenPaths.Add(normalized)) return Failed($"Повторяющийся путь в ZIP: {entry.FullName}", "archive.duplicate_path");
            if (entry.Length > MaxSingleFileBytes) return Failed($"Файл слишком большой: {entry.FullName}", "archive.file_size");
            expanded += entry.Length;
            if (expanded > MaxExpandedBytes) return Failed("Распакованный архив превышает лимит 200 MiB.", "archive.expanded_size");
            files.Add((entry, normalized));
        }

        var ebuilds = files.Where(x => x.Path.EndsWith(".ebuild", StringComparison.Ordinal)).ToList();
        var candidates = new List<(string Category, string Package, string Root, string Ebuild, string Version)>();
        foreach (var item in ebuilds)
        {
            var parts = item.Path.Split('/');
            if (parts.Length < 3) continue;
            var fileName = parts[^1];
            var packageName = parts[^2];
            var category = parts[^3];
            if (!SafeSegment.IsMatch(category) || !SafeSegment.IsMatch(packageName) || !fileName.StartsWith(packageName + "-", StringComparison.Ordinal)) continue;
            var versionStart = packageName.Length + 1;
            var versionLength = fileName.Length - versionStart - ".ebuild".Length;
            var version = versionLength > 0 ? fileName.Substring(versionStart, versionLength) : "";
            if (string.IsNullOrWhiteSpace(version) || version is "." or ".." || version.Length > 80 || !Regex.IsMatch(version, "^[A-Za-z0-9][A-Za-z0-9+_.-]*$"))
                return Failed($"Не удалось определить корректную версию из имени ebuild: {fileName}.", "ebuild.version");
            candidates.Add((category, packageName, string.Join('/', parts[..^1]), item.Path, version));
        }
        var roots = candidates.Select(x => x.Root).Distinct(StringComparer.Ordinal).ToList();
        if (candidates.Count == 0 || roots.Count != 1)
            return Failed("В архиве должен находиться один пакет в структуре category/package, содержащий один или несколько ebuild-файлов.", "ebuild.structure");

        var candidateRoot = roots[0];
        var firstCandidate = candidates[0];
        if (candidates.Any(x => x.Category != firstCandidate.Category || x.Package != firstCandidate.Package))
            return Failed("Все ebuild-файлы архива должны относиться к одному пакету.", "ebuild.structure");

        var rootPrefix = candidateRoot + "/";
        var packageFiles = files.Where(x => x.Path.StartsWith(rootPrefix, StringComparison.Ordinal)).ToList();
        var manifestEntry = packageFiles.FirstOrDefault(x => x.Path == rootPrefix + "Manifest").Entry;
        var metadataEntry = packageFiles.FirstOrDefault(x => x.Path == rootPrefix + "metadata.xml").Entry;
        if (manifestEntry is null) issues.Add(new("error", "manifest.missing", "В каталоге пакета отсутствует Manifest."));
        if (metadataEntry is null) issues.Add(new("error", "metadata.missing", "В каталоге пакета отсутствует metadata.xml."));

        string? manifest = manifestEntry is null ? null : await ReadTextAsync(manifestEntry, cancellationToken);
        string? metadataXml = metadataEntry is null ? null : await ReadTextAsync(metadataEntry, cancellationToken);
        if (metadataXml is not null)
        {
            try { XDocument.Parse(metadataXml); }
            catch (Exception ex) when (ex is System.Xml.XmlException or InvalidOperationException)
            { issues.Add(new("error", "metadata.xml.invalid", "metadata.xml содержит некорректный XML.")); }
        }
		manifest = await ValidateManifestAsync(
		    manifest ?? string.Empty,
		    packageFiles,
		    rootPrefix,
		    issues,
		    cancellationToken);

        var package = await db.Packages.FirstOrDefaultAsync(x => x.Category == firstCandidate.Category && x.Name == firstCandidate.Package, cancellationToken);
        if (package is null)
        {
            package = new Package { Category = firstCandidate.Category, Name = firstCandidate.Package,
                Version = candidates[0].Version, AddedById = userId };
            db.Packages.Add(package);
            await db.SaveChangesAsync(cancellationToken);
        }

        var duplicateVersions = new List<string>();
        var savedVersions = new List<string>();
        var publishedVersions = new List<string>();
        int? lastVersionId = null;
        var allIssues = new List<ArchiveIssue>();

        foreach (var candidate in candidates.OrderBy(x => x.Version, StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var ebuildName = candidate.Ebuild[(candidate.Ebuild.LastIndexOf('/') + 1)..];
            var versionIssues = new List<ArchiveIssue>(issues);
            
            var ebuildEntry = packageFiles.First(x => x.Path == candidate.Ebuild).Entry;
            var ebuildText = await ReadTextAsync(ebuildEntry, cancellationToken);
            
            // Parse ebuild metadata safely without bash execution
            var metadata = EbuildMetadataParser.Parse(ebuildText, firstCandidate.Package, firstCandidate.Category, candidate.Version);
            var description = metadata.Description;
            var slot = metadata.Slot;
            var homepage = metadata.Homepage;
            
            if (string.IsNullOrWhiteSpace(description)) versionIssues.Add(new("error", "ebuild.description", $"В {ebuildName} не найдено непустое DESCRIPTION."));
            if (string.IsNullOrWhiteSpace(slot)) versionIssues.Add(new("error", "ebuild.slot", $"В {ebuildName} не найдено непустое SLOT."));


			var existingVersion = await db.PackageVersions
			    .Include(x => x.Files)
			    .FirstOrDefaultAsync(
			        x => x.PackageId == package.Id &&
			             x.Version == candidate.Version,
			        cancellationToken);

			if (existingVersion?.Status == PackageVersionStatus.Published)
			{
			    duplicateVersions.Add(candidate.Version);
			    allIssues.Add(new("warning", "version.duplicate",
			        $"Опубликованная версия {candidate.Version} защищена от перезаписи."));
			    continue;
			}

			var errors = versionIssues.Any(x => x.Level == "error");
			var shouldPublish = publish && !errors;

			var storageRoot = Path.Combine(
			    environment.ContentRootPath,
			    "App_Data", "Repository",
			    candidate.Category,
			    candidate.Package,
			    candidate.Version);

			var stagingRoot = storageRoot + ".upload-" + Guid.NewGuid().ToString("N");
			var backupRoot = storageRoot + ".backup-" + Guid.NewGuid().ToString("N");

			Directory.CreateDirectory(stagingRoot);

			var newFiles = new List<PackageVersionFile>();

			PackageVersion? record = null;

			try
			{
			    foreach (var (entry, path) in packageFiles)
			    {
			        var relative = path[rootPrefix.Length..];

			        var target = Path.GetFullPath(
			            Path.Combine(stagingRoot,
			                relative.Replace('/', Path.DirectorySeparatorChar)));

			        if (!target.StartsWith(
			            Path.GetFullPath(stagingRoot) + Path.DirectorySeparatorChar,
			            StringComparison.Ordinal))
			        {
			            throw new InvalidDataException(
			                "Archive path escaped storage root.");
			        }

			        Directory.CreateDirectory(Path.GetDirectoryName(target)!);

			        await using var input = entry.Open();
			        await using var output = new FileStream(
			            target, FileMode.CreateNew, FileAccess.Write,
			            FileShare.None, 81920, useAsync: true);

			        await input.CopyToAsync(output, cancellationToken);

			        var extension = Path.GetExtension(relative);

			        await using var fileStream = entry.Open();

			        var sha512 = Convert.ToHexString(
			            await SHA512.HashDataAsync(fileStream, cancellationToken))
			            .ToLowerInvariant();

			        newFiles.Add(new PackageVersionFile
			        {
			            RelativePath = relative,
			            FileType = string.IsNullOrEmpty(extension)
			                ? "FILE"
			                : extension.Length > 13
			                    ? "OTHER"
			                    : extension[1..].ToUpperInvariant(),
			            Size = entry.Length,
			            Sha512 = sha512
			        });
			    }

			    await File.WriteAllTextAsync(
			        Path.Combine(stagingRoot, "Manifest"),
			        manifest,
			        cancellationToken);

			    // Сохраняем старые файлы до успешной замены.
			    if (Directory.Exists(storageRoot))
			        Directory.Move(storageRoot, backupRoot);

			    Directory.Move(stagingRoot, storageRoot);

			    if (existingVersion is not null)
			    {
			        record = existingVersion;

			        db.PackageVersionFiles.RemoveRange(record.Files);
			        record.Files.Clear();

			        record.EbuildFileName = ebuildName;
			        record.StoragePath = Path.GetRelativePath(
			            environment.ContentRootPath, storageRoot);
			        record.UploadedById = userId;
			        record.UploadedAt = DateTime.UtcNow;
			        record.Status = shouldPublish
			            ? PackageVersionStatus.Published
			            : PackageVersionStatus.Draft;
			        record.ValidationReportJson =
			            JsonSerializer.Serialize(versionIssues);
			        record.Description = description;
			        record.Homepage = homepage;
			        record.Slot = slot;
			        record.MetadataXml = metadataXml;
			        record.ManifestContent = manifest;
			        record.Eapi = metadata.Eapi;
			        record.License = metadata.License;
			        record.Keywords = metadata.Keywords;
			        record.Iuse = metadata.Iuse;
			        record.Depend = metadata.Depend;
			        record.Bdepend = metadata.Bdepend;
			        record.Rdepend = metadata.Rdepend;
			        record.Pdepend = metadata.Pdepend;
			        record.UnparsedMetadata = JsonSerializer.Serialize(metadata.Unparsed);
			        record.MetadataParsed = true;
			    }
			    else
			    {
			        record = new PackageVersion
			        {
			            PackageId = package.Id,
			            Version = candidate.Version,
			            EbuildFileName = ebuildName,
			            StoragePath = Path.GetRelativePath(
			                environment.ContentRootPath, storageRoot),
			            UploadedById = userId,
			            Status = shouldPublish
			                ? PackageVersionStatus.Published
			                : PackageVersionStatus.Draft,
			            ValidationReportJson =
			                JsonSerializer.Serialize(versionIssues),
			            Description = description,
			            Homepage = homepage,
			            Slot = slot,
			            MetadataXml = metadataXml,
			            ManifestContent = manifest,
			            Eapi = metadata.Eapi,
			            License = metadata.License,
			            Keywords = metadata.Keywords,
			            Iuse = metadata.Iuse,
			            Depend = metadata.Depend,
			            Bdepend = metadata.Bdepend,
			            Rdepend = metadata.Rdepend,
			            Pdepend = metadata.Pdepend,
			            UnparsedMetadata = JsonSerializer.Serialize(metadata.Unparsed),
			            MetadataParsed = true
			        };

			        db.PackageVersions.Add(record);
			    }

			    foreach (var file in newFiles)
			        record.Files.Add(file);

			    await db.SaveChangesAsync(cancellationToken);
			}
			catch
			{
			    if (Directory.Exists(storageRoot))
			        Directory.Delete(storageRoot, recursive: true);

			    if (Directory.Exists(backupRoot))
			        Directory.Move(backupRoot, storageRoot);

			    if (Directory.Exists(stagingRoot))
			        Directory.Delete(stagingRoot, recursive: true);

			    throw;
			}

			if (Directory.Exists(backupRoot))
			    Directory.Delete(backupRoot, recursive: true);

			lastVersionId = existingVersion?.Id;
			if (existingVersion is null)
			    lastVersionId = await db.PackageVersions
			        .Where(x => x.PackageId == package.Id &&
			                    x.Version == candidate.Version)
			        .Select(x => (int?)x.Id)
			        .FirstAsync(cancellationToken);

			savedVersions.Add(candidate.Version);

			if (shouldPublish)
			{
			    publishedVersions.Add(candidate.Version);

			    // Use PackageNotificationService to handle notifications consistently
			    // It will skip duplicate notifications for the same user+version
			    if (record is not null)
			        await notifications.NotifyPublishedAsync(package, record, cancellationToken);
			}

			package.Version = candidate.Version;
			package.Description = description ?? package.Description;
			package.Homepage = homepage ?? package.Homepage;

			allIssues.AddRange(versionIssues);
        }

        allIssues = allIssues.DistinctBy(x => (x.Level, x.Code, x.Message)).ToList();
        if (savedVersions.Count == 0)
        {
            var duplicateText = duplicateVersions.Count > 0 ? $"Уже присутствуют версии: {string.Join(", ", duplicateVersions)}." : "Новых версий для сохранения нет.";
            return new(false, false, duplicateText, allIssues, package.Id, null);
        }
        var allPublished = publishedVersions.Count == savedVersions.Count;
        var summary = $"Сохранены версии: {string.Join(", ", savedVersions)}.";
        if (duplicateVersions.Count > 0) summary += $" Пропущены дубликаты: {string.Join(", ", duplicateVersions)}.";
        if (publishedVersions.Count > 0) summary += $" Опубликованы: {string.Join(", ", publishedVersions)}.";
        if (publish && publishedVersions.Count < savedVersions.Count) summary += " Версии с ошибками проверки сохранены как Draft.";
        return new(true, allPublished, summary, allIssues, package.Id, lastVersionId);

        ArchiveUploadResult Failed(string message, string code) => new(false, false, message, new[] { new ArchiveIssue("error", code, message) }, null, null);
    }


	
	
	private static async Task<string> ValidateManifestAsync(
	    string manifest,
	    List<(ZipArchiveEntry Entry, string Path)> files,
	    string rootPrefix,
	    List<ArchiveIssue> issues,
	    CancellationToken token)
	{
	    var lines = manifest.Split(
	        '\n',
	        StringSplitOptions.RemoveEmptyEntries |
	        StringSplitOptions.TrimEntries);
	
	    var outputLines = new List<string>(lines);
	
	    var records = new HashSet<string>(StringComparer.Ordinal);
	
	    foreach (var line in lines)
	    {
	        token.ThrowIfCancellationRequested();
	
	        var parts = line.Split(
	            (char[]?)null,
	            StringSplitOptions.RemoveEmptyEntries);
	
	        if (parts.Length < 3)
	        {
	            issues.Add(new("error", "manifest.syntax",
	                "Некорректная строка Manifest."));
	            continue;
	        }
	
	        var type = parts[0];
	
	        // DIST-файлы находятся вне каталога пакета.
	        if (type == "DIST")
	            continue;
	
	        if (type is not ("EBUILD" or "AUX" or "MISC"))
	        {
	            issues.Add(new("warning", "manifest.type",
	                $"Неизвестный тип Manifest: {type}."));
	            continue;
	        }
	
	        if (parts.Length != 7)
	        {
	            issues.Add(new("error", "manifest.syntax",
	                $"Некорректная запись Manifest: {parts[1]}."));
	            continue;
	        }
	
	        if (!long.TryParse(
	            parts[2],
	            NumberStyles.None,
	            CultureInfo.InvariantCulture,
	            out var expectedSize))
	        {
	            issues.Add(new("error", "manifest.size",
	                $"Некорректный размер: {parts[1]}."));
	            continue;
	        }
	
	        if (parts[3] != "BLAKE2B" || parts[5] != "SHA512")
	        {
	            issues.Add(new("error", "manifest.hash_algorithm",
	                $"Для {parts[1]} требуются BLAKE2B и SHA512."));
	            continue;
	        }
	
	        if (!IsValidHash(parts[4]) || !IsValidHash(parts[6]))
	        {
	            issues.Add(new("error", "manifest.hash_format",
	                $"Некорректный формат хеша: {parts[1]}."));
	            continue;
	        }
	
	        var key = type + "\0" + parts[1];
	
	        if (!records.Add(key))
	        {
	            issues.Add(new("error", "manifest.duplicate",
	                $"Повторная запись Manifest: {parts[1]}."));
	            continue;
	        }
	
	        var relative = type == "AUX"
	            ? "files/" + parts[1]
	            : parts[1];
	
	        var path = rootPrefix + relative;
	
	        var match = files.FirstOrDefault(x => x.Path == path);
	
	        if (match.Entry is null)
	        {
	            issues.Add(new("error", "manifest.file_missing",
	                $"Manifest ссылается на отсутствующий файл: {relative}."));
	            continue;
	        }
	
	        if (match.Entry.Length != expectedSize)
	        {
	            issues.Add(new("error", "manifest.size_mismatch",
	                $"Размер {relative} не совпадает с Manifest."));
	            continue;
	        }
	
	        var hashes = await CalculateHashesAsync(match.Entry, token);
	
	        if (!FixedHashEquals(hashes.Blake2b, parts[4]))
	        {
	            issues.Add(new("error", "manifest.blake2b_mismatch",
	                $"BLAKE2B для {relative} не совпадает с Manifest."));
	        }
	
	        if (!FixedHashEquals(hashes.Sha512, parts[6]))
	        {
	            issues.Add(new("error", "manifest.sha512_mismatch",
	                $"SHA512 для {relative} не совпадает с Manifest."));
	        }
	    }
	
	    // Формируем записи для локальных файлов,
	    // которых ещё нет в Manifest.
	    foreach (var file in files)
	    {
	        token.ThrowIfCancellationRequested();
	
	        if (!file.Path.StartsWith(rootPrefix, StringComparison.Ordinal))
	            continue;
	
	        var relative = file.Path[rootPrefix.Length..];
	
	        if (relative == "Manifest")
	            continue;
	
	        string type;
	        string manifestName;
	
	        if (relative.StartsWith("files/", StringComparison.Ordinal))
	        {
	            type = "AUX";
	            manifestName = relative["files/".Length..];
	        }
	        else if (relative.EndsWith(".ebuild", StringComparison.Ordinal))
	        {
	            type = "EBUILD";
	            manifestName = relative;
	        }
	        else
	        {
	            type = "MISC";
	            manifestName = relative;
	        }
	
	        var key = type + "\0" + manifestName;
	
	        if (!records.Add(key))
	            continue;
	
	        var hashes = await CalculateHashesAsync(file.Entry, token);
	
	        var generatedRecord =
	            $"{type} {manifestName} {file.Entry.Length.ToString(CultureInfo.InvariantCulture)} " +
	            $"BLAKE2B {hashes.Blake2b} SHA512 {hashes.Sha512}";
	
	        outputLines.Add(generatedRecord);
	
	        issues.Add(new("warning", "manifest.entry_generated",
	            $"Для файла {manifestName} рассчитаны контрольные суммы автоматически."));
	    }
	
	    return string.Join(Environment.NewLine, outputLines) + Environment.NewLine;
	}
	

	private static bool IsValidHash(string value)
	{
	    if (value.Length != 128)
	        return false;

	    return value.All(Uri.IsHexDigit);
	}

	private static bool FixedHashEquals(string actual, string expected)
	{
	    try
	    {
	        var actualBytes = Convert.FromHexString(actual);
	        var expectedBytes = Convert.FromHexString(expected);

	        return CryptographicOperations.FixedTimeEquals(
	            actualBytes, expectedBytes);
	    }
	    catch (FormatException)
	    {
	        return false;
	    }
	}

	private static async Task<(string Blake2b, string Sha512)>
	    CalculateHashesAsync(
	        ZipArchiveEntry entry,
	        CancellationToken token)
	{
	    var blake2b = new Blake2bDigest(512);

	    using var sha512 =
	        IncrementalHash.CreateHash(HashAlgorithmName.SHA512);

	    await using var stream = entry.Open();

	    var buffer = new byte[81920];

	    while (true)
	    {
	        var read = await stream.ReadAsync(
	            buffer.AsMemory(0, buffer.Length), token);

	        if (read == 0)
	            break;

	        blake2b.BlockUpdate(buffer, 0, read);
	        sha512.AppendData(buffer, 0, read);
	    }

	    var blakeResult = new byte[64];
	    blake2b.DoFinal(blakeResult, 0);

	    var shaResult = sha512.GetHashAndReset();

	    return (
	        Convert.ToHexString(blakeResult).ToLowerInvariant(),
	        Convert.ToHexString(shaResult).ToLowerInvariant()
	    );
	}


    private static async Task<string> ReadTextAsync(ZipArchiveEntry entry, CancellationToken token)
    {
        await using var stream = entry.Open();
        using var reader = new StreamReader(stream);
        return await reader.ReadToEndAsync(token);
    }
}
