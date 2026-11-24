using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Options;

namespace BookHaven.Web.Services.Finance.Returns;

/// <summary>
/// Lưu ảnh bằng chứng đổi trả ngoài wwwroot với tên tệp ngẫu nhiên,
/// kiểm tra phần mở rộng, MIME type, dung lượng và magic bytes (NFR-06).
/// </summary>
public class ReturnEvidenceStore(IWebHostEnvironment env, IOptions<ReturnEvidenceOptions> options) : IReturnEvidenceStore
{
    private static readonly Dictionary<string, string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".png"] = "image/png",
        [".webp"] = "image/webp"
    };

    private string RootPath => string.IsNullOrWhiteSpace(options.Value.StorageRoot)
        ? Path.Combine(env.ContentRootPath, "App_Data", "return-evidence")
        : options.Value.StorageRoot;

    public async Task<IReadOnlyList<string>> SaveManyAsync(IReadOnlyList<EvidenceUpload> files, CancellationToken ct = default)
    {
        var opts = options.Value;
        if (files is null || files.Count == 0)
            throw new ValidationException("Vui lòng tải lên ít nhất 1 ảnh bằng chứng.");
        if (files.Count > opts.MaxFilesPerRequest)
            throw new ValidationException($"Chỉ được tải lên tối đa {opts.MaxFilesPerRequest} ảnh bằng chứng.");

        var root = Path.GetFullPath(RootPath);
        Directory.CreateDirectory(root);

        var saved = new List<string>(files.Count);
        try
        {
            foreach (var file in files)
            {
                if (file.Length <= 0)
                    throw new ValidationException("Tệp ảnh bằng chứng không được rỗng.");
                if (file.Length > opts.MaxFileSizeBytes)
                    throw new ValidationException($"Mỗi ảnh không được vượt quá {opts.MaxFileSizeBytes / (1024 * 1024)} MB.");

                var ext = Path.GetExtension(file.FileName ?? "").ToLowerInvariant();
                if (!AllowedExtensions.TryGetValue(ext, out var expectedMime))
                    throw new ValidationException("Chỉ chấp nhận ảnh định dạng JPG, PNG hoặc WEBP.");

                if (!string.IsNullOrWhiteSpace(file.ContentType) &&
                    !string.Equals(file.ContentType, expectedMime, StringComparison.OrdinalIgnoreCase) &&
                    !(expectedMime == "image/jpeg" && string.Equals(file.ContentType, "image/pjpeg", StringComparison.OrdinalIgnoreCase)))
                {
                    throw new ValidationException("Loại tệp ảnh không hợp lệ (chỉ chấp nhận JPG, PNG, WEBP).");
                }

                await using var input = file.OpenReadStream();
                var header = new byte[12];
                var read = await ReadHeaderAsync(input, header, ct);
                if (!MatchesSignature(ext, header, read))
                    throw new ValidationException("Nội dung tệp không phải ảnh JPG, PNG hoặc WEBP hợp lệ.");

                var key = $"{Guid.NewGuid():N}{ext}";
                var fullPath = Path.Combine(root, key);
                await using (var output = new FileStream(fullPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    await output.WriteAsync(header.AsMemory(0, read), ct);
                    await input.CopyToAsync(output, ct);
                }

                saved.Add(key);
            }

            return saved;
        }
        catch
        {
            DeleteMany(saved);
            throw;
        }
    }

    public (Stream Stream, string ContentType)? OpenRead(string storageKey)
    {
        if (string.IsNullOrWhiteSpace(storageKey)) return null;
        if (Path.GetFileName(storageKey) != storageKey) return null;

        var ext = Path.GetExtension(storageKey);
        if (!AllowedExtensions.TryGetValue(ext, out var contentType)) return null;

        var root = Path.GetFullPath(RootPath);
        var fullPath = Path.GetFullPath(Path.Combine(root, storageKey));
        if (!fullPath.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            return null;
        if (!File.Exists(fullPath)) return null;

        return (new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read), contentType);
    }

    public void DeleteMany(IEnumerable<string> storageKeys)
    {
        var root = Path.GetFullPath(RootPath);
        foreach (var key in storageKeys)
        {
            if (string.IsNullOrWhiteSpace(key) || Path.GetFileName(key) != key) continue;
            var fullPath = Path.GetFullPath(Path.Combine(root, key));
            if (fullPath.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) && File.Exists(fullPath))
            {
                try { File.Delete(fullPath); } catch { /* bỏ qua lỗi dọn tệp tạm */ }
            }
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
