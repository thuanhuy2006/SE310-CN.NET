using BookHaven.Web.Models.Catalog;
using BookHaven.Web.Services.Catalog;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Data;

/// <summary>
/// P3-05: gắn tệp PDF mẫu và ảnh giấy tờ quyền phân phối mẫu cho mọi SKU ebook chưa có tệp,
/// để demo được luồng mua, đọc và tải ebook. Dùng cho cả demo SQLite và lệnh --seed-sql-demo (SQL Server).
/// Tệp nguồn ở Data/SeedFiles, do nhóm tự soạn, ghi rõ là dữ liệu giả (không phải nội dung sách thật).
/// Mỗi SKU một bản sao riêng (tên GUID do IEbookFileStore đặt): khi seller thay tệp, tệp cũ bị xóa,
/// nên không được dùng chung 1 tệp cho nhiều SKU. Chỉ xử lý SKU chưa có EbookFile nên chạy lại không tạo trùng.
/// </summary>
public static class EbookDemoSeed
{
    private const string PdfName = "ebook-mau.pdf";
    private const string LicenseName = "giay-phep-mau.png";

    public static async Task InitializeAsync(IServiceProvider services)
    {
        var db = services.GetRequiredService<ApplicationDbContext>();
        var store = services.GetRequiredService<IEbookFileStore>();
        var env = services.GetRequiredService<IWebHostEnvironment>();
        var folder = Path.Combine(env.ContentRootPath, "Data", "SeedFiles");
        var pdfPath = Path.Combine(folder, PdfName);
        var licensePath = Path.Combine(folder, LicenseName);
        if (!File.Exists(pdfPath) || !File.Exists(licensePath))
        {
            Console.WriteLine($"Bỏ qua ebook mẫu: không thấy {PdfName} hoặc {LicenseName} trong {folder}.");
            return;
        }

        var skuIds = await db.Skus
            .Where(s => s.Format == BookFormat.Ebook && !db.EbookFiles.Any(f => f.SkuId == s.Id))
            .OrderBy(s => s.Id).Select(s => s.Id).ToListAsync();
        if (skuIds.Count == 0) return;

        var saved = new List<string>();
        try
        {
            foreach (var skuId in skuIds)
            {
                var pdf = await store.SavePdfAsync(Upload(pdfPath, PdfName, "application/pdf"));
                saved.Add(pdf.StoredName);
                var license = await store.SaveLicenseImageAsync(Upload(licensePath, LicenseName, "image/png"));
                saved.Add(license);
                db.EbookFiles.Add(new EbookFile
                {
                    SkuId = skuId, StoredName = pdf.StoredName, OriginalName = pdf.OriginalName,
                    SizeBytes = pdf.SizeBytes, LicenseImageName = license, UploadedAt = DateTime.UtcNow
                });
            }
            await db.SaveChangesAsync();
        }
        catch
        {
            foreach (var name in saved) store.Delete(name);   // lỗi giữa chừng: không để lại tệp mồ côi
            throw;
        }
    }

    private static EbookUpload Upload(string path, string fileName, string contentType) =>
        new(fileName, contentType, new FileInfo(path).Length, () => File.OpenRead(path));
}
