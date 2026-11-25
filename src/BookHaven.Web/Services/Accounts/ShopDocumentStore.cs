using System.ComponentModel.DataAnnotations;

namespace BookHaven.Web.Services.Accounts;

/// <summary>
/// Lưu ảnh giấy tờ seller trong App_Data/shop-documents (ngoài wwwroot, không truy cập trực tiếp được).
/// Kiểm tra đuôi tệp, dung lượng và magic bytes (NFR-06, NFR-08).
/// </summary>
public class ShopDocumentStore(IWebHostEnvironment env)
{
    public const long MaxBytes = 5 * 1024 * 1024;

    private static readonly Dictionary<string, string> Mimes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".jpg"] = "image/jpeg", [".jpeg"] = "image/jpeg", [".png"] = "image/png", [".webp"] = "image/webp"
    };

    private string Root => Path.Combine(env.ContentRootPath, "App_Data", "shop-documents");

    public async Task<string> SaveAsync(IFormFile file, CancellationToken ct = default)
    {
        if (file.Length <= 0) throw new ValidationException("Tệp ảnh giấy tờ đang rỗng.");
        if (file.Length > MaxBytes) throw new ValidationException("Ảnh giấy tờ không được vượt quá 5 MB.");
        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (!Mimes.ContainsKey(ext)) throw new ValidationException("Chỉ chấp nhận ảnh JPG, PNG hoặc WEBP.");

        var header = new byte[12];
        int read;
        await using (var probe = file.OpenReadStream())
            read = await probe.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, ct);
        if (!LooksValid(ext, header, read)) throw new ValidationException("Nội dung tệp không phải ảnh hợp lệ.");

        Directory.CreateDirectory(Root);
        var name = $"{Guid.NewGuid():N}{ext}";
        await using var output = File.Create(Path.Combine(Root, name));
        await file.CopyToAsync(output, ct);
        return name;
    }

    /// <summary>Trả về đường dẫn vật lý + MIME, hoặc null nếu không có tệp.</summary>
    public (string Path, string ContentType)? Open(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName)) return null;
        var safe = Path.GetFileName(fileName);            // chặn ../ (path traversal)
        var path = Path.Combine(Root, safe);
        return File.Exists(path) && Mimes.TryGetValue(Path.GetExtension(safe), out var mime) ? (path, mime) : null;
    }

    public void Delete(string? fileName)
    {
        if (Open(fileName) is { } file) File.Delete(file.Path);
    }

    private static bool LooksValid(string ext, byte[] h, int n) => ext switch
    {
        ".jpg" or ".jpeg" => n >= 3 && h[0] == 0xFF && h[1] == 0xD8 && h[2] == 0xFF,
        ".png" => n >= 4 && h[0] == 0x89 && h[1] == 0x50 && h[2] == 0x4E && h[3] == 0x47,
        ".webp" => n >= 12 && h[0] == 'R' && h[1] == 'I' && h[2] == 'F' && h[3] == 'F'
                           && h[8] == 'W' && h[9] == 'E' && h[10] == 'B' && h[11] == 'P',
        _ => false
    };
}