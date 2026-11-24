using System.ComponentModel.DataAnnotations;

namespace BookHaven.Web.Services.Storefront;

/// <summary>Trừu tượng hóa khỏi IFormFile để test không cần HTTP request giả (cùng cách làm với Finance.Returns.EvidenceUpload).</summary>
public record BannerImageUpload(string FileName, string? ContentType, long Length, Func<Stream> OpenReadStream);

/// <summary>
/// ADM-09: lưu ảnh banner TRONG wwwroot (khác ReturnEvidenceStore của Thuận — ảnh bằng chứng đổi trả phải
/// lưu ngoài wwwroot và kiểm tra quyền mỗi lần mở; banner là ảnh quảng cáo công khai nên phục vụ trực tiếp
/// qua UseStaticFiles). Kiểm tra phần mở rộng, MIME, dung lượng và magic bytes — cùng mức an toàn với Finance.Returns.
/// </summary>
public interface IBannerImageStore
{
    /// <summary>Lưu ảnh, trả về đường dẫn công khai (vd. "/uploads/banners/&lt;guid&gt;.jpg") để gán vào Banner.ImagePath.</summary>
    Task<string> SaveAsync(BannerImageUpload image, CancellationToken ct = default);
    /// <summary>Xóa tệp cũ khi thay ảnh hoặc xóa banner; không ném lỗi nếu tệp không còn (dọn dẹp tốt nhất có thể).</summary>
    void Delete(string? publicPath);
}

public class BannerImageStore(IWebHostEnvironment env) : IBannerImageStore
{
    private const long MaxFileSizeBytes = 2 * 1024 * 1024;
    private static readonly Dictionary<string, string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".png"] = "image/png",
        [".webp"] = "image/webp"
    };

    private string RootPath => Path.Combine(env.WebRootPath, "uploads", "banners");

    public async Task<string> SaveAsync(BannerImageUpload image, CancellationToken ct = default)
    {
        if (image.Length <= 0) throw new ValidationException("Ảnh banner không được rỗng.");
        if (image.Length > MaxFileSizeBytes) throw new ValidationException("Ảnh banner không được vượt quá 2 MB.");

        var ext = Path.GetExtension(image.FileName ?? "").ToLowerInvariant();
        if (!AllowedExtensions.TryGetValue(ext, out var expectedMime))
            throw new ValidationException("Chỉ chấp nhận ảnh định dạng JPG, PNG hoặc WEBP.");
        if (!string.IsNullOrWhiteSpace(image.ContentType) &&
            !string.Equals(image.ContentType, expectedMime, StringComparison.OrdinalIgnoreCase) &&
            !(expectedMime == "image/jpeg" && string.Equals(image.ContentType, "image/pjpeg", StringComparison.OrdinalIgnoreCase)))
            throw new ValidationException("Loại tệp ảnh không hợp lệ (chỉ chấp nhận JPG, PNG, WEBP).");

        await using var input = image.OpenReadStream();
        var header = new byte[12];
        var read = await ReadHeaderAsync(input, header, ct);
        if (!MatchesSignature(ext, header, read))
            throw new ValidationException("Nội dung tệp không phải ảnh JPG, PNG hoặc WEBP hợp lệ.");

        var root = Path.GetFullPath(RootPath);
        Directory.CreateDirectory(root);
        var fileName = $"{Guid.NewGuid():N}{ext}";
        var fullPath = Path.Combine(root, fileName);
        await using (var output = new FileStream(fullPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            await output.WriteAsync(header.AsMemory(0, read), ct);
            await input.CopyToAsync(output, ct);
        }
        return $"/uploads/banners/{fileName}";
    }

    public void Delete(string? publicPath)
    {
        if (string.IsNullOrWhiteSpace(publicPath)) return;
        // Chỉ lấy tên tệp (bỏ mọi phần thư mục) rồi ghép lại trong RootPath — không bao giờ tin phần đường dẫn
        // người gọi truyền vào, kể cả khi ImagePath chỉ do chính SaveAsync sinh ra (phòng thủ nhiều lớp).
        var fileName = Path.GetFileName(publicPath);
        if (string.IsNullOrEmpty(fileName)) return;
        var root = Path.GetFullPath(RootPath);
        var fullPath = Path.GetFullPath(Path.Combine(root, fileName));
        if (!fullPath.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) return;
        try { if (File.Exists(fullPath)) File.Delete(fullPath); } catch { /* dọn tệp tốt nhất có thể, không chặn thao tác chính */ }
    }

    private static async Task<int> ReadHeaderAsync(Stream stream, byte[] buffer, CancellationToken ct)
    {
        var total = 0;
        while (total < buffer.Length)
        {
            var n = await stream.ReadAsync(buffer.AsMemory(total, buffer.Length - total), ct);
            if (n == 0) break;
            total += n;
        }
        return total;
    }

    private static bool MatchesSignature(string ext, byte[] header, int length) => ext switch
    {
        ".jpg" or ".jpeg" => length >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF,
        ".png" => length >= 8 && header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47
                  && header[4] == 0x0D && header[5] == 0x0A && header[6] == 0x1A && header[7] == 0x0A,
        ".webp" => length >= 12 && header[0] == 'R' && header[1] == 'I' && header[2] == 'F' && header[3] == 'F'
                   && header[8] == 'W' && header[9] == 'E' && header[10] == 'B' && header[11] == 'P',
        _ => false
    };
}
