using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.DependencyInjection;

namespace BookHaven.Web.Services.Catalog;

/// <summary>Tách khỏi IFormFile để kiểm thử không cần HTTP request giả.</summary>
public record EbookUpload(string FileName, string? ContentType, long Length, Func<Stream> OpenReadStream)
{
    public static EbookUpload From(IFormFile file) =>
        new(file.FileName, file.ContentType, file.Length, file.OpenReadStream);
}

public record SavedPdfFile(string StoredName, string OriginalName, long SizeBytes);

/// <summary>
/// SEL-11: lưu và mở tệp PDF ebook + ảnh giấy tờ quyền phân phối trong App_Data/ebooks (ngoài wwwroot).
/// Kiểm tra phần mở rộng, dung lượng, magic bytes và chặn path traversal.
/// </summary>
public interface IEbookFileStore
{
    Task<SavedPdfFile> SavePdfAsync(EbookUpload pdf, CancellationToken ct = default);
    Task<string> SaveLicenseImageAsync(EbookUpload image, CancellationToken ct = default);
    (string Path, string ContentType)? OpenPdf(string? storedName);
    (string Path, string ContentType)? OpenLicenseImage(string? fileName);
    void Delete(string? fileName);
}

public class EbookFileStore : IEbookFileStore
{
    public const long MaxPdfBytes = 20 * 1024 * 1024;
    public const long MaxLicenseImageBytes = 5 * 1024 * 1024;

    private static readonly Dictionary<string, string> ImageMimes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".png"] = "image/png",
        [".webp"] = "image/webp"
    };

    private readonly string _rootPath;

    [ActivatorUtilitiesConstructor]
    public EbookFileStore(IWebHostEnvironment env) : this(Path.Combine(env.ContentRootPath, "App_Data", "ebooks")) { }

    public EbookFileStore(string rootPath)
    {
        _rootPath = Path.GetFullPath(rootPath);
    }

    public async Task<SavedPdfFile> SavePdfAsync(EbookUpload pdf, CancellationToken ct = default)
    {
        if (pdf.Length <= 0) throw new ValidationException("Tệp PDF ebook đang rỗng.");
        if (pdf.Length > MaxPdfBytes) throw new ValidationException("Tệp PDF ebook không được vượt quá 20 MB.");

        var ext = Path.GetExtension(pdf.FileName ?? "").ToLowerInvariant();
        if (ext != ".pdf") throw new ValidationException("Ebook chỉ chấp nhận định dạng tệp .pdf.");

        await using var input = pdf.OpenReadStream();
        var header = new byte[5];
        var read = await ReadHeaderAsync(input, header, ct);
        if (read < 5 || header[0] != 0x25 || header[1] != 0x50 || header[2] != 0x44 || header[3] != 0x46 || header[4] != 0x2D)
            throw new ValidationException("Nội dung tệp không phải PDF hợp lệ (thiếu chữ ký %PDF-).");

        var storedName = $"{Guid.NewGuid():N}.pdf";
        var fullPath = Path.Combine(_rootPath, storedName);
        var actualSize = await WriteBoundedAsync(fullPath, header, read, input, MaxPdfBytes, "Tệp PDF ebook không được vượt quá 20 MB.", ct);

        var original = Path.GetFileName(pdf.FileName ?? "").Trim();
        if (string.IsNullOrEmpty(original)) original = "ebook.pdf";
        if (original.Length > 255) original = original[..250] + ".pdf";

        return new SavedPdfFile(storedName, original, actualSize);
    }

    public async Task<string> SaveLicenseImageAsync(EbookUpload image, CancellationToken ct = default)
    {
        if (image.Length <= 0) throw new ValidationException("Ảnh giấy tờ quyền phân phối đang rỗng.");
        if (image.Length > MaxLicenseImageBytes) throw new ValidationException("Ảnh giấy tờ quyền phân phối không được vượt quá 5 MB.");

        var ext = Path.GetExtension(image.FileName ?? "").ToLowerInvariant();
        if (!ImageMimes.ContainsKey(ext)) throw new ValidationException("Ảnh giấy tờ chỉ chấp nhận JPG, PNG hoặc WEBP.");

        await using var input = image.OpenReadStream();
        var header = new byte[12];
        var read = await ReadHeaderAsync(input, header, ct);
        if (!MatchesImageSignature(ext, header, read))
            throw new ValidationException("Nội dung tệp không phải ảnh giấy tờ hợp lệ.");

        var storedName = $"{Guid.NewGuid():N}{ext}";
        var fullPath = Path.Combine(_rootPath, storedName);
        await WriteBoundedAsync(fullPath, header, read, input, MaxLicenseImageBytes, "Ảnh giấy tờ quyền phân phối không được vượt quá 5 MB.", ct);
        return storedName;
    }

    public (string Path, string ContentType)? OpenPdf(string? storedName)
    {
        var fullPath = ResolveSafePath(storedName);
        if (fullPath is null || !string.Equals(Path.GetExtension(fullPath), ".pdf", StringComparison.OrdinalIgnoreCase))
            return null;
        return File.Exists(fullPath) ? (fullPath, "application/pdf") : null;
    }

    public (string Path, string ContentType)? OpenLicenseImage(string? fileName)
    {
        var fullPath = ResolveSafePath(fileName);
        if (fullPath is null || !ImageMimes.TryGetValue(Path.GetExtension(fullPath), out var mime))
            return null;
        return File.Exists(fullPath) ? (fullPath, mime) : null;
    }

    public void Delete(string? fileName)
    {
        var fullPath = ResolveSafePath(fileName);
        if (fullPath is null) return;
        try { if (File.Exists(fullPath)) File.Delete(fullPath); } catch { /* dọn tệp tốt nhất có thể */ }
    }

    private string? ResolveSafePath(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName)) return null;
        var safe = Path.GetFileName(fileName.Trim());
        if (string.IsNullOrEmpty(safe) || !string.Equals(safe, fileName.Trim(), StringComparison.Ordinal))
            return null;
        var fullPath = Path.GetFullPath(Path.Combine(_rootPath, safe));
        var rootWithSep = _rootPath.EndsWith(Path.DirectorySeparatorChar) ? _rootPath : _rootPath + Path.DirectorySeparatorChar;
        return fullPath.StartsWith(rootWithSep, StringComparison.OrdinalIgnoreCase) ? fullPath : null;
    }

    private async Task<long> WriteBoundedAsync(string fullPath, byte[] header, int headerRead, Stream remainder, long maxBytes, string tooLargeMessage, CancellationToken ct)
    {
        Directory.CreateDirectory(_rootPath);
        long total = 0;
        var buffer = new byte[81920];
        try
        {
            await using var output = new FileStream(fullPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            await output.WriteAsync(header.AsMemory(0, headerRead), ct);
            total += headerRead;

            int n;
            while ((n = await remainder.ReadAsync(buffer, ct)) > 0)
            {
                total += n;
                if (total > maxBytes)
                    throw new ValidationException(tooLargeMessage);
                await output.WriteAsync(buffer.AsMemory(0, n), ct);
            }
            return total;
        }
        catch
        {
            try { if (File.Exists(fullPath)) File.Delete(fullPath); } catch { }
            throw;
        }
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

    private static bool MatchesImageSignature(string ext, byte[] h, int n) => ext switch
    {
        ".jpg" or ".jpeg" => n >= 3 && h[0] == 0xFF && h[1] == 0xD8 && h[2] == 0xFF,
        ".png" => n >= 8 && h[0] == 0x89 && h[1] == 0x50 && h[2] == 0x4E && h[3] == 0x47
                  && h[4] == 0x0D && h[5] == 0x0A && h[6] == 0x1A && h[7] == 0x0A,
        ".webp" => n >= 12 && h[0] == 'R' && h[1] == 'I' && h[2] == 'F' && h[3] == 'F'
                   && h[8] == 'W' && h[9] == 'E' && h[10] == 'B' && h[11] == 'P',
        _ => false
    };
}
