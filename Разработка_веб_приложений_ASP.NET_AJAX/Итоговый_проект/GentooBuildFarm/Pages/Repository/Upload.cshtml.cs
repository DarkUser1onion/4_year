using GentooBuildFarm.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using System.Security.Claims;

namespace GentooBuildFarm.Pages.Repository;

[Authorize(Roles = "Maintainer,Admin")]
[RequestSizeLimit(220L * 1024 * 1024)]
[RequestFormLimits(MultipartBodyLengthLimit = 220L * 1024 * 1024)]
public class UploadModel(PackageArchiveService archives) : PageModel
{
    [BindProperty] public IFormFile? Archive { get; set; }
    [BindProperty] public List<IFormFile> Files { get; set; } = new();
    [BindProperty] public List<string> FilePaths { get; set; } = new();
    [BindProperty] public bool Publish { get; set; }
    [BindProperty] public string? Category { get; set; }
    public ArchiveUploadResult? Result { get; set; }

    public void OnGet() { }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        var hasArchive = Archive is { Length: > 0 };
        var selectedFiles = Files.Where(x => !string.IsNullOrWhiteSpace(x.FileName)).ToList();
        var hasFolder = selectedFiles.Count > 0;

        if (hasArchive == hasFolder)
        {
            ModelState.AddModelError(string.Empty, "Выберите либо ZIP-архив, либо папку пакета — не оба варианта одновременно.");
            return Page();
        }

        try
        {
            if (hasArchive)
            {
                if (!string.Equals(Path.GetExtension(Archive!.FileName), ".zip", StringComparison.OrdinalIgnoreCase))
                {
                    ModelState.AddModelError(nameof(Archive), "Поддерживаются только ZIP-архивы.");
                    return Page();
                }
                if (Archive!.Length > 50L * 1024 * 1024)
                {
                    ModelState.AddModelError(nameof(Archive), "Размер ZIP не должен превышать 50 MiB.");
                    return Page();
                }
                await using var stream = Archive!.OpenReadStream();
                Result = await archives.UploadAsync(stream,
                    User.FindFirstValue(ClaimTypes.NameIdentifier)!, Publish, cancellationToken);
            }
            else
            {
                Result = await archives.UploadFilesAsync(selectedFiles, FilePaths,
                    User.FindFirstValue(ClaimTypes.NameIdentifier)!, Publish, cancellationToken, Category);
            }

            if (Result.Saved && Result.PackageId.HasValue)
                ViewData["PackageUrl"] = Url.Page("/Packages/Details", new { id = Result.PackageId.Value });
        }
        catch (InvalidDataException)
        {
            ModelState.AddModelError(string.Empty, "Архив или набор файлов имеет некорректную структуру.");
        }
        catch (IOException)
        {
            ModelState.AddModelError(string.Empty, "Не удалось прочитать или сохранить загруженные файлы.");
        }
        return Page();
    }
}
