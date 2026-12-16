using BookHaven.Web.Services.Storefront;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Data;

/// <summary>
/// UI-02 (Hiệp): bổ sung tác giả + mô tả ngắn cho sách demo (Development, SQLite hoặc lệnh seed SQL), chạy sau OrderingDemoSeed.
/// Chỉ điền vào sách chưa có tác giả, nên chạy lại nhiều lần không ghi đè dữ liệu seller đã sửa.
/// NXB, năm xuất bản, số trang, ISBN để trống: đây là thông tin của từng ấn bản, seller tự nhập (không bịa số liệu).
/// Riêng 6 ấn bản Standard Ebooks (DemoEditions) có sẵn ảnh bìa trong wwwroot/covers và NXB là Standard Ebooks.
/// </summary>
public static class CatalogDemoSeed
{
    private sealed record BookInfo(string Author, string Description);

    private static readonly Dictionary<string, BookInfo> Books = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Số đỏ"] = new("Vũ Trọng Phụng", "Tiểu thuyết trào phúng về Xuân Tóc Đỏ, từ một kẻ lang thang bỗng thành người nổi tiếng trong giới thượng lưu Hà Nội thời \"Âu hóa\"."),
        ["Dế mèn phiêu lưu ký"] = new("Tô Hoài", "Chú Dế Mèn rời nhà đi phiêu lưu, gặp nhiều bạn bè và thử thách, qua đó học cách sống tử tế và trưởng thành."),
        ["Lược sử thời gian"] = new("Stephen Hawking", "Giải thích cho người đọc phổ thông về vũ trụ: Vụ Nổ Lớn, lỗ đen, không gian và bản chất của thời gian."),
        ["Truyện Kiều (bản 1925)"] = new("Nguyễn Du", "Truyện thơ lục bát kể cuộc đời nhiều truân chuyên của Thúy Kiều, kiệt tác của văn học Việt Nam."),
        ["Vũ trụ trong vỏ hạt dẻ"] = new("Stephen Hawking", "Hawking giới thiệu những ý tưởng mới của vật lý hiện đại như lý thuyết dây, không thời gian và khả năng du hành thời gian."),
        ["Tắt đèn"] = new("Ngô Tất Tố", "Chị Dậu và gia đình nông dân nghèo khốn đốn vì sưu thuế ở nông thôn Bắc Bộ trước Cách mạng tháng Tám."),
        ["Nhà giả kim"] = new("Paulo Coelho", "Cậu bé chăn cừu Santiago lên đường tìm kho báu và học cách lắng nghe trái tim mình."),
        ["Trăm năm cô đơn"] = new("Gabriel García Márquez", "Câu chuyện bảy thế hệ dòng họ Buendía ở thị trấn Macondo, tiêu biểu cho văn học hiện thực huyền ảo."),
        ["Rừng Na Uy"] = new("Haruki Murakami", "Toru Watanabe nhớ lại tuổi trẻ ở Tokyo cuối thập niên 1960, giữa tình yêu, mất mát và sự trưởng thành."),
        ["Cây cam ngọt của tôi"] = new("José Mauro de Vasconcelos", "Cậu bé Zezé tinh nghịch ở Brazil và người bạn thân là cây cam ngọt sau nhà."),
        ["Đất rừng phương Nam"] = new("Đoàn Giỏi", "Hành trình lưu lạc của cậu bé An qua sông nước, rừng tràm miền Tây Nam Bộ."),
        ["Mắt biếc"] = new("Nguyễn Nhật Ánh", "Mối tình đơn phương của Ngạn dành cho Hà Lan, bắt đầu từ thuở nhỏ ở làng Đo Đo."),
        ["Án mạng trên chuyến tàu tốc hành Phương Đông"] = new("Agatha Christie", "Thám tử Hercule Poirot điều tra vụ án mạng trên chuyến tàu bị kẹt giữa tuyết."),
        ["Phía sau nghi can X"] = new("Higashino Keigo", "Một giáo viên toán thiên tài giúp người hàng xóm che giấu tội ác và đối đầu với nhà vật lý Yukawa."),
        ["Bạch dạ hành"] = new("Higashino Keigo", "Một vụ án mạng năm 1973 ở Osaka và số phận hai đứa trẻ gắn với nó suốt gần hai mươi năm."),
        ["Xứ cát (Dune)"] = new("Frank Herbert", "Paul Atreides và gia tộc của mình trên hành tinh sa mạc Arrakis, nơi duy nhất có hương dược."),
        ["Chúa tể những chiếc nhẫn: Đoàn hộ nhẫn"] = new("J.R.R. Tolkien", "Frodo cùng Đoàn hộ nhẫn lên đường mang chiếc nhẫn quyền lực đi tiêu hủy."),
        ["Sapiens: Lược sử loài người"] = new("Yuval Noah Harari", "Lịch sử loài người qua các cuộc cách mạng nhận thức, nông nghiệp và khoa học."),
        ["Homo Deus: Lược sử tương lai"] = new("Yuval Noah Harari", "Những câu hỏi về tương lai khi con người theo đuổi sự bất tử, hạnh phúc và quyền năng."),
        ["Súng, vi trùng và thép"] = new("Jared Diamond", "Lý giải vì sao các xã hội loài người phát triển khác nhau, từ góc nhìn địa lý và môi trường."),
        ["Thế giới của Sophie"] = new("Jostein Gaarder", "Cô bé Sophie tìm hiểu lịch sử triết học phương Tây qua những lá thư bí ẩn."),
        ["Vũ trụ (Cosmos)"] = new("Carl Sagan", "Hành trình khám phá vũ trụ và lịch sử khoa học, viết cho người đọc phổ thông."),
        ["Gen vị kỷ"] = new("Richard Dawkins", "Nhìn tiến hóa từ góc độ của gen, giải thích cả những hành vi vị tha ở sinh vật."),
        ["Tư duy nhanh và chậm"] = new("Daniel Kahneman", "Hai hệ thống tư duy nhanh và chậm, cùng những thiên kiến ảnh hưởng đến quyết định của con người."),
        ["Thói quen nguyên tử (Atomic Habits)"] = new("James Clear", "Cách xây dựng thói quen tốt và bỏ thói quen xấu bằng những thay đổi nhỏ mỗi ngày."),
        ["Đắc nhân tâm"] = new("Dale Carnegie", "Những nguyên tắc giao tiếp và ứng xử để tạo thiện cảm và gây ảnh hưởng tới người khác."),
        ["Đi tìm lẽ sống"] = new("Viktor E. Frankl", "Trải nghiệm trong trại tập trung và ý tưởng rằng con người có thể tìm thấy ý nghĩa ngay cả trong đau khổ."),
        ["Từ tốt đến vĩ đại"] = new("Jim Collins", "Nghiên cứu những công ty chuyển mình từ tốt thành vĩ đại và các yếu tố tạo nên bước nhảy đó."),
        ["Tâm lý học về tiền"] = new("Morgan Housel", "Hành vi và cảm xúc ảnh hưởng đến cách con người kiếm tiền, tiêu tiền và đầu tư."),
        ["Khởi nghiệp tinh gọn"] = new("Eric Ries", "Phương pháp xây dựng, đo lường, học hỏi để thử nghiệm ý tưởng kinh doanh nhanh và ít lãng phí."),
        ["Clean Code — Mã nguồn sạch"] = new("Robert C. Martin", "Nguyên tắc và ví dụ thực tế để viết mã dễ đọc, dễ kiểm thử và dễ bảo trì."),
        ["Thiết kế ứng dụng chuyên sâu dữ liệu (DDIA)"] = new("Martin Kleppmann", "Nền tảng của hệ thống dữ liệu: lưu trữ, sao chép, phân vùng, giao dịch và tính nhất quán."),
        ["Lập trình viên thực dụng (The Pragmatic Programmer)"] = new("Andrew Hunt, David Thomas", "Lời khuyên thực tế giúp lập trình viên làm việc hiệu quả và phát triển nghề nghiệp lâu dài."),
    };

    public static async Task InitializeAsync(IServiceProvider services)
    {
        var db = services.GetRequiredService<ApplicationDbContext>();
        var products = await db.Products.Where(p => p.Author == null || p.Author == "").ToListAsync();
        if (products.Count == 0) return;

        var editionSellerId = await db.Users.AsNoTracking()
            .Where(u => u.NormalizedEmail == DemoEditions.SellerEmail.ToUpperInvariant())
            .Select(u => u.Id).SingleOrDefaultAsync();
        var editions = DemoEditions.All.ToDictionary(e => e.Title, StringComparer.OrdinalIgnoreCase);

        foreach (var product in products)
        {
            if (product.SellerId == editionSellerId && editions.TryGetValue(product.Title, out var edition))
            {
                product.Author = edition.Author;
                product.Publisher = DemoEditions.Publisher;
                product.NormalizedPublisher = VietnameseSearch.Normalize(DemoEditions.Publisher);
                product.Description = edition.Description;
                product.CoverImagePath ??= edition.CoverUrl;
            }
            else if (Books.TryGetValue(product.Title, out var info))
            {
                product.Author = info.Author;
                product.Description ??= info.Description;
            }
            else continue;

            product.NormalizedAuthor = VietnameseSearch.Normalize(product.Author);
        }
        await db.SaveChangesAsync();
    }
}
