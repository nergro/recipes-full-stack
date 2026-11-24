namespace Recipes.Api;

public class PhotoStorage(string directory)
{
    public const long MaxBytes = 20 * 1024 * 1024;   // 20 MB

    private static readonly Dictionary<string, string> Extensions = new()
    {
        ["image/jpeg"] = ".jpg",
        ["image/png"] = ".png",
        ["image/webp"] = ".webp",
    };

    public static bool IsSupported(string contentType) => Extensions.ContainsKey(contentType);

    public async Task<string> SaveAsync(IFormFile file, CancellationToken ct)
    {
        var fileName = Guid.NewGuid().ToString() + Extensions[file.ContentType];
        var fullPath = Path.Combine(directory, fileName);

        await using var stream = File.Create(fullPath);
        await file.CopyToAsync(stream, ct);
        return fileName;
    }

    // For photos downloaded from another site (recipe import). contentType must be IsSupported.
    public async Task<string> SaveAsync(byte[] bytes, string contentType, CancellationToken ct)
    {
        var fileName = Guid.NewGuid().ToString() + Extensions[contentType];
        await File.WriteAllBytesAsync(Path.Combine(directory, fileName), bytes, ct);
        return fileName;
    }

    public void Delete(string? fileName)
    {
        if (string.IsNullOrEmpty(fileName))
        {
            return;
        }

        var safeFileName = Path.GetFileName(fileName);   // prevent path traversal
        var fullPath = Path.Combine(directory, safeFileName);
        if (File.Exists(fullPath))
        {
            File.Delete(fullPath);
        }
    }
}
