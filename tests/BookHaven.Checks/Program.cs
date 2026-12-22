using System.ComponentModel.DataAnnotations;
using BookHaven.Web.Data;
using BookHaven.Web.Models;
using BookHaven.Web.Models.Accounts;
using BookHaven.Web.Models.Catalog;
using BookHaven.Web.Models.Ordering;
using BookHaven.Web.Services.Catalog;
using BookHaven.Web.Services.Integration;
using BookHaven.Web.Services.Ordering;
using BookHaven.Web.Services.Storefront;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

using var connection = new SqliteConnection("Data Source=:memory:");
await connection.OpenAsync();
var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(connection).Options;
await using var db = new ApplicationDbContext(options);
await db.Database.EnsureCreatedAsync();
var store = new CategoryStore(db);
var checks = 0;
void Check(bool ok, string message) { if (!ok) throw new Exception(message); checks++; }
async Task Reject(Func<Task> action)
{
    try { await action(); }
    catch (ValidationException) { checks++; return; }
    throw new Exception("Expected validation rejection.");
}
await store.SaveAsync(new() { Name = "  Văn học  " });
var root = await db.Categories.SingleAsync();
Check(root.Name == "Văn học", "Trim input");
await Reject(() => store.SaveAsync(new() { Name = "văn học" }));
await Reject(() => store.SaveAsync(new() { Name = " " }));
await Reject(() => store.SaveAsync(new() { Name = new string('a', 101) }));
await Reject(() => store.SaveAsync(new() { Name = "Invalid parent", ParentId = 9999 }));
await store.SaveAsync(new() { Name = "Tiểu thuyết", ParentId = root.Id });
var child = await db.Categories.SingleAsync(x => x.ParentId != null);
await Reject(() => store.SaveAsync(new() { Name = "Cấp 3", ParentId = child.Id }));
await Reject(() => store.SaveAsync(new() { Id = root.Id, Name = root.Name, ParentId = root.Id, Version = root.Version }));
await store.SaveAsync(new() { Name = "Khoa học" });
var other = await db.Categories.SingleAsync(x => x.Name == "Khoa học");
await Reject(() => store.SaveAsync(new() { Id = root.Id, Name = root.Name, ParentId = other.Id, Version = root.Version }));
await Reject(() => store.DeleteAsync(root.Id, root.Version));
await store.SaveAsync(new() { Id = child.Id, Name = "Truyện dài", ParentId = root.Id, Version = child.Version });
Check(child.Name == "Truyện dài", "Rename child");
await Reject(() => store.SaveAsync(new() { Id = child.Id, Name = "Stale", ParentId = root.Id, Version = 1 }));
await Reject(() => store.DeleteAsync(child.Id, 1));
await store.SaveAsync(new() { Id = child.Id, Name = child.Name, ParentId = other.Id, Version = child.Version });
Check(child.ParentId == other.Id, "Move child to another root");
await store.DeleteAsync(root.Id, root.Version);
Check(!await db.Categories.AnyAsync(x => x.Id == root.Id), "Delete unused root");
await store.DeleteAsync(child.Id, child.Version);
await store.DeleteAsync(other.Id, other.Version);
Check(await db.Categories.CountAsync() == 0, "Delete leaf and parent");
Console.WriteLine($"PASS: {checks} category checks (SQLite relational database).");

// ===== SEL-02: Seller Catalog & SKU Management Checks =====
var sellerChecks = 0;
void SCheck(bool ok, string message) { if (!ok) throw new Exception(message); sellerChecks++; }
async Task SReject(Func<Task> action)
{
    try { await action(); }
    catch (ValidationException) { sellerChecks++; return; }
    throw new Exception("Expected seller validation rejection.");
}

var sellerA = new ApplicationUser { Id = "seller-a", UserName = "a@test.local", NormalizedUserName = "A@TEST.LOCAL", Email = "a@test.local", NormalizedEmail = "A@TEST.LOCAL" };
var sellerB = new ApplicationUser { Id = "seller-b", UserName = "b@test.local", NormalizedUserName = "B@TEST.LOCAL", Email = "b@test.local", NormalizedEmail = "B@TEST.LOCAL" };
var buyer = new ApplicationUser { Id = "buyer-1", UserName = "buyer@test.local", NormalizedUserName = "BUYER@TEST.LOCAL", Email = "buyer@test.local", NormalizedEmail = "BUYER@TEST.LOCAL" };
db.Users.AddRange(sellerA, sellerB, buyer);
await db.SaveChangesAsync();

await store.SaveAsync(new() { Name = "Văn học" });
var catLit = await db.Categories.SingleAsync(c => c.Name == "Văn học");
await store.SaveAsync(new() { Name = "Tiểu thuyết", ParentId = catLit.Id });
var catNovel = await db.Categories.SingleAsync(c => c.Name == "Tiểu thuyết");

var catalog = new SellerCatalogService(db, TimeProvider.System);

// 1. Reject create without any SKU
await SReject(() => catalog.CreateAsync(sellerA.Id, new SellerProductCreateForm
{
    Title = "Sách không SKU",
    CategoryId = catLit.Id,
    IncludePhysical = false,
    IncludeEbook = false
}));

// 2. Create book with both Physical and Ebook SKUs
var bookId = await catalog.CreateAsync(sellerA.Id, new SellerProductCreateForm
{
    Title = "Đất rừng phương Nam",
    CategoryId = catNovel.Id,
    IsPublished = true,
    IncludePhysical = true,
    PhysicalSkuName = "Bìa mềm",
    PhysicalPrice = 85_000,
    PhysicalStock = 3,
    IncludeEbook = true,
    EbookSkuName = "Ebook PDF",
    EbookPrice = 42_000
});
var detail = await catalog.GetAsync(sellerA.Id, bookId);
SCheck(detail is not null && detail.Skus.Count == 2, "Create book with 2 SKUs");
var persisted = await db.Products.AsNoTracking().SingleAsync(p => p.Id == bookId);
SCheck(persisted.NormalizedTitle == "dat rung phuong nam", "NormalizedTitle computed for accent-insensitive search");
SCheck(detail!.Skus.Single(s => s.Format == BookFormat.Ebook).Stock is null, "Ebook stock is null (unlimited)");

// 3. Ownership isolation: Seller B cannot view/edit/toggle/delete Seller A's book
SCheck(await catalog.GetAsync(sellerB.Id, bookId) is null, "Seller B cannot read Seller A book");
await SReject(() => catalog.TogglePublishAsync(sellerB.Id, bookId));
await SReject(() => catalog.DeleteProductAsync(sellerB.Id, bookId));

// 4. Accent-insensitive search + parent category filter + low stock filter
var listRes = await catalog.ListAsync(sellerA.Id, new SellerProductFilter { Q = "dat rung", CategoryId = catLit.Id, LowStockOnly = true });
SCheck(listRes.TotalCount == 1 && listRes.LowStockSkuCount == 1, "Search & filter by parent category and low stock");

// 5. Update book metadata & NormalizedTitle
await catalog.UpdateAsync(sellerA.Id, new SellerProductEditForm { Id = bookId, Title = "Đất rừng phương Nam (Bản mới)", CategoryId = catLit.Id, IsPublished = true });
var updated = await db.Products.AsNoTracking().SingleAsync(p => p.Id == bookId);
SCheck(updated.NormalizedTitle == "dat rung phuong nam (ban moi)", "NormalizedTitle updated on edit");

// 6. Add SKU, duplicate rejection, quick stock update, delete unused SKU
var hcSkuId = await catalog.AddSkuAsync(sellerA.Id, bookId, new SellerSkuForm { Name = "Bìa cứng", Format = BookFormat.Physical, Price = 150_000, Stock = 12 });
await SReject(() => catalog.AddSkuAsync(sellerA.Id, bookId, new SellerSkuForm { Name = "bìa cứng", Format = BookFormat.Physical, Price = 160_000, Stock = 5 }));
await catalog.QuickUpdateStockAsync(sellerA.Id, hcSkuId, 25);
var hcSku = await db.Skus.AsNoTracking().SingleAsync(s => s.Id == hcSkuId);
SCheck(hcSku.Stock == 25, "QuickUpdateStock updates physical stock");
var ebookSkuId = detail.Skus.Single(s => s.Format == BookFormat.Ebook).Id;
await SReject(() => catalog.QuickUpdateStockAsync(sellerA.Id, ebookSkuId, 5));

// Người mua đặt 3 cuốn trong lúc người bán đang mở trang sửa (tồn 25): form cũ không được ghi đè tồn kho.
await db.Skus.Where(s => s.Id == hcSkuId).ExecuteUpdateAsync(u => u.SetProperty(s => s.Stock, 22));
db.ChangeTracker.Clear();
hcSku = await db.Skus.Include(s => s.Product).SingleAsync(s => s.Id == hcSkuId);
var (staleBookId, staleName) = (hcSku.ProductId, hcSku.Name);
SellerSkuForm StaleForm(long price, int stock) => new() { Name = staleName, Format = BookFormat.Physical, Price = price, Stock = stock, OriginalStock = 25 };
await catalog.UpdateSkuAsync(sellerA.Id, staleBookId, hcSkuId, StaleForm(hcSku.Price + 1_000, 25));
SCheck(hcSku.Stock == 22, "Price-only edit from a stale page keeps the current stock");
await SReject(() => catalog.UpdateSkuAsync(sellerA.Id, staleBookId, hcSkuId, StaleForm(hcSku.Price, 30)));
await SReject(() => catalog.QuickUpdateStockAsync(sellerA.Id, hcSkuId, 30, default, expectedStock: 25));
SCheck((await db.Skus.AsNoTracking().SingleAsync(s => s.Id == hcSkuId)).Stock == 22, "Stale stock edits are rejected");
await catalog.QuickUpdateStockAsync(sellerA.Id, hcSkuId, 25, default, expectedStock: 22);
await catalog.DeleteSkuAsync(sellerA.Id, bookId, hcSkuId);
SCheck((await catalog.GetAsync(sellerA.Id, bookId))!.Skus.Count == 2, "Delete unused SKU");

// 7. Toggle publish
var isPubAfterToggle = await catalog.TogglePublishAsync(sellerA.Id, bookId);
SCheck(!isPubAfterToggle, "Toggle publish to hidden");
SCheck(await catalog.TogglePublishAsync(sellerA.Id, bookId), "Toggle publish back to live");

// 8. Protect product & SKU referenced by OrderItems from hard delete
var physSkuId = detail.Skus.Single(s => s.Format == BookFormat.Physical).Id;
var grp = new OrderGroup { Code = "GRP-CHK1", BuyerId = buyer.Id, PaymentMethod = PaymentMethod.Cod, RecipientName = "Test", Phone = "0900000000", Address = "HCM", CreatedAt = DateTime.UtcNow };
var ord = new Order
{
    Code = "ORD-CHK1",
    Group = grp,
    SellerId = sellerA.Id,
    Status = OrderStatus.AwaitingConfirmation,
    CreatedAt = DateTime.UtcNow,
    Items = [new OrderItem { SkuId = physSkuId, ProductId = bookId, CategoryId = catLit.Id, Title = "Đất rừng phương Nam", SkuName = "Bìa mềm", Format = BookFormat.Physical, UnitPrice = 85_000, Quantity = 1, LineTotal = 85_000 }]
};
db.OrderGroups.Add(grp);
db.Orders.Add(ord);
await db.SaveChangesAsync();

await SReject(() => catalog.DeleteSkuAsync(sellerA.Id, bookId, physSkuId));
await SReject(() => catalog.DeleteProductAsync(sellerA.Id, bookId));

// 9. Unused book can be hard deleted
var draftId = await catalog.CreateAsync(sellerA.Id, new SellerProductCreateForm { Title = "Bản nháp xóa được", CategoryId = catLit.Id, IsPublished = false, IncludePhysical = true, PhysicalSkuName = "Bìa mềm", PhysicalPrice = 50_000, PhysicalStock = 5 });
await catalog.DeleteProductAsync(sellerA.Id, draftId);
SCheck(await catalog.GetAsync(sellerA.Id, draftId) is null, "Hard delete unused product");

// 10. UI-02 (Hiệp): thông tin sách SEL-02 (tác giả, NXB, năm, số trang, ISBN, mô tả), ảnh bìa
var detailedId = await catalog.CreateAsync(sellerA.Id, new SellerProductCreateForm
{
    Title = "Số đỏ",
    CategoryId = catNovel.Id,
    IsPublished = true,
    Details = new SellerBookDetails
    {
        Author = "  Vũ Trọng Phụng ",
        Publisher = "NXB Văn học",
        PublishYear = 2020,
        PageCount = 284,
        Isbn = "978-0-306-40615-7",
        Description = "Tiểu thuyết trào phúng."
    },
    IncludePhysical = true, PhysicalSkuName = "Bìa mềm", PhysicalPrice = 89_000, PhysicalStock = 5
});
var detailed = await db.Products.AsNoTracking().SingleAsync(p => p.Id == detailedId);
SCheck(detailed.Author == "Vũ Trọng Phụng" && detailed.NormalizedAuthor == "vu trong phung", "Author trimmed + NormalizedAuthor for accent-insensitive search");
SCheck(detailed.Isbn == "9780306406157", "ISBN stored without hyphens");
SCheck(detailed.PublishYear == 2020 && detailed.PageCount == 284 && detailed.Publisher == "NXB Văn học", "Publisher, year, page count saved");
SCheck(detailed.NormalizedPublisher == "nxb van hoc", "UI-03: NormalizedPublisher for accent-insensitive publisher filter");
SCheck(SellerCatalogService.NormalizeIsbn("0-306-40615-2") == "0306406152", "Valid ISBN-10 accepted");
await SReject(() => catalog.CreateAsync(sellerA.Id, new SellerProductCreateForm
{
    Title = "ISBN sai", CategoryId = catLit.Id, Details = new SellerBookDetails { Isbn = "978-0-306-40615-8" },
    IncludePhysical = true, PhysicalSkuName = "Bìa mềm", PhysicalPrice = 50_000, PhysicalStock = 1
}));
await SReject(() => catalog.CreateAsync(sellerA.Id, new SellerProductCreateForm
{
    Title = "Năm sai", CategoryId = catLit.Id, Details = new SellerBookDetails { PublishYear = DateTime.UtcNow.Year + 5 },
    IncludePhysical = true, PhysicalSkuName = "Bìa mềm", PhysicalPrice = 50_000, PhysicalStock = 1
}));
await catalog.UpdateAsync(sellerA.Id, new SellerProductEditForm { Id = detailedId, Title = "Số đỏ", CategoryId = catNovel.Id, IsPublished = true });
SCheck((await db.Products.AsNoTracking().SingleAsync(p => p.Id == detailedId)).Author is null, "Clearing details on edit");
SCheck(await catalog.SetCoverAsync(sellerA.Id, detailedId, "/uploads/covers/a.jpg") is null, "Set first cover returns no old path");
SCheck(await catalog.SetCoverAsync(sellerA.Id, detailedId, "/uploads/covers/b.jpg") == "/uploads/covers/a.jpg", "Replace cover returns old path");
await SReject(() => catalog.SetCoverAsync(sellerB.Id, detailedId, "/uploads/covers/hack.jpg"));
SCheck((await catalog.GetAsync(sellerA.Id, detailedId))!.CoverImagePath == "/uploads/covers/b.jpg", "Other seller cannot change cover");

Console.WriteLine($"PASS: {sellerChecks} seller catalog & SKU checks (SEL-02).");

// ===== ADM-02 / BR-15: kiểm duyệt sách =====
var modChecks = 0;
void MCheck(bool ok, string message) { if (!ok) throw new Exception("ADM-02: " + message); modChecks++; }
async Task MReject(Func<Task> action, string message)
{
    try { await action(); }
    catch (ValidationException) { modChecks++; return; }
    throw new Exception("ADM-02 expected rejection: " + message);
}
var admin = new ApplicationUser { Id = "admin-1", UserName = "admin@test.local", NormalizedUserName = "ADMIN@TEST.LOCAL", Email = "admin@test.local", NormalizedEmail = "ADMIN@TEST.LOCAL" };
db.Users.Add(admin);
await db.SaveChangesAsync();

var moderation = new ProductModerationService(db, TimeProvider.System);
var storefront = new StorefrontCatalogService(db, new ReviewService(db, TimeProvider.System));
var bookDetails = new BookDetailService(db, new ReviewService(db, TimeProvider.System));
var cartService = new CartService(db, TimeProvider.System);
var checkout = new CheckoutService(db, cartService, new FeeService(db, TimeProvider.System), new FakeShippingService(),
    new FakeNotificationService(NullLogger<FakeNotificationService>.Instance), TimeProvider.System, NullLogger<CheckoutService>.Instance);
async Task<bool> InSearch(int productId) => (await storefront.SearchAsync(new StorefrontSearchQuery { Q = "kiem duyet" })).Items.Any(c => c.ProductId == productId);

// Dữ liệu cũ (tạo thẳng, không qua seller) mặc định Approved — seed và các bộ kiểm tra cũ không đổi.
MCheck(new Product().ModerationStatus == ModerationStatus.Approved, "Default status in code is Approved");

// 1. Sách seller mới tạo: Pending, không hiện ở tìm kiếm / chi tiết, không thêm giỏ được.
var modBookId = await catalog.CreateAsync(sellerA.Id, new SellerProductCreateForm
{
    Title = "Sách kiểm duyệt", CategoryId = catLit.Id, IsPublished = true,
    IncludePhysical = true, PhysicalSkuName = "Bìa mềm", PhysicalPrice = 70_000, PhysicalStock = 10
});
var modSkuId = (await db.Skus.AsNoTracking().SingleAsync(s => s.ProductId == modBookId)).Id;
MCheck((await db.Products.AsNoTracking().SingleAsync(p => p.Id == modBookId)).ModerationStatus == ModerationStatus.Pending, "New seller book is Pending");
MCheck(!await db.Products.WhereVisible().AnyAsync(p => p.Id == modBookId), "Pending book is not visible");
MCheck(!await InSearch(modBookId), "Pending book not in search");
MCheck(await bookDetails.GetAsync(modBookId) is null, "Pending book detail page is 404");
await MReject(() => cartService.AddAsync(buyer.Id, modSkuId, 1), "Pending book cannot be added to cart");

// 2. Từ chối: bắt buộc lý do; seller thấy lý do; seller sửa xong thì gửi duyệt lại (Pending, xóa lý do).
await MReject(() => moderation.RejectAsync(modBookId, admin.Id, "   "), "Reject needs a reason");
var rejected = await moderation.RejectAsync(modBookId, admin.Id, "Ảnh bìa không rõ.");
MCheck(rejected.Status == ModerationStatus.Rejected && rejected.SellerId == sellerA.Id, "Reject outcome carries seller for notification");
var sellerView = await catalog.GetAsync(sellerA.Id, modBookId);
MCheck(sellerView!.ModerationStatus == ModerationStatus.Rejected && sellerView.ModerationNote == "Ảnh bìa không rõ.", "Seller sees rejection reason");
await MReject(() => moderation.RemoveAsync(modBookId, admin.Id, "x"), "Cannot remove a book that is not approved");
var resubmitted = await catalog.UpdateAsync(sellerA.Id, new SellerProductEditForm { Id = modBookId, Title = "Sách kiểm duyệt", CategoryId = catLit.Id, IsPublished = true });
var afterResubmit = await db.Products.AsNoTracking().SingleAsync(p => p.Id == modBookId);
MCheck(resubmitted && afterResubmit.ModerationStatus == ModerationStatus.Pending && afterResubmit.ModerationNote is null, "Editing a rejected book resubmits it");

// 3. Duyệt: hiện ngay, mua được; duyệt lần 2 bị chặn; ghi người duyệt + thời điểm.
await moderation.ApproveAsync(modBookId, admin.Id);
var approvedRow = await db.Products.AsNoTracking().SingleAsync(p => p.Id == modBookId);
MCheck(approvedRow.ModerationStatus == ModerationStatus.Approved && approvedRow.ReviewedById == admin.Id && approvedRow.ReviewedAt is not null, "Approve records reviewer and time");
MCheck(await InSearch(modBookId) && await bookDetails.GetAsync(modBookId) is not null, "Approved book shows in search and detail");
await MReject(() => moderation.ApproveAsync(modBookId, admin.Id), "Approving twice is rejected");
await MReject(() => moderation.RejectAsync(modBookId, admin.Id, "muộn"), "Cannot reject an approved book");

// 4. Sửa sách đã duyệt (thông tin, giá) không phải duyệt lại.
var editedApproved = await catalog.UpdateAsync(sellerA.Id, new SellerProductEditForm { Id = modBookId, Title = "Sách kiểm duyệt (sửa)", CategoryId = catLit.Id, IsPublished = true });
await catalog.UpdateSkuAsync(sellerA.Id, modBookId, modSkuId, new SellerSkuForm { Name = "Bìa mềm", Format = BookFormat.Physical, Price = 75_000, Stock = 8 });
MCheck(!editedApproved && (await db.Products.AsNoTracking().SingleAsync(p => p.Id == modBookId)).ModerationStatus == ModerationStatus.Approved, "Editing an approved book keeps it approved");

// 5. Gỡ: bắt buộc lý do; sách đã nằm trong giỏ thì không đặt được; seller không tự bật lại được.
await cartService.AddAsync(buyer.Id, modSkuId, 1);
await MReject(() => moderation.RemoveAsync(modBookId, admin.Id, ""), "Remove needs a reason");
await moderation.RemoveAsync(modBookId, admin.Id, "Vi phạm bản quyền.");
MCheck(!await InSearch(modBookId) && await bookDetails.GetAsync(modBookId) is null, "Removed book disappears from search and detail");
var cartAfterRemoval = await cartService.GetAsync(buyer.Id);
MCheck(cartAfterRemoval.Shops.SelectMany(s => s.Lines).Single(l => l.SkuId == modSkuId).CanBuy == false, "Removed book in cart is not buyable");
await MReject(() => checkout.PlaceOrderAsync(buyer.Id, new CheckoutForm { RecipientName = "Người mua", Phone = "0900000000", Address = "1 Đường A, TP.HCM", PaymentMethod = PaymentMethod.Cod }),
    "Checkout blocks a removed book already in cart");
MCheck(!await catalog.TogglePublishAsync(sellerA.Id, modBookId), "Seller can still hide a removed book");
await MReject(() => catalog.TogglePublishAsync(sellerA.Id, modBookId), "Seller cannot re-publish a removed book");
await MReject(() => catalog.UpdateAsync(sellerA.Id, new SellerProductEditForm { Id = modBookId, Title = "Sách kiểm duyệt (sửa)", CategoryId = catLit.Id, IsPublished = true }),
    "Seller cannot re-publish a removed book via edit form");
var removedEdit = await catalog.UpdateAsync(sellerA.Id, new SellerProductEditForm { Id = modBookId, Title = "Sách kiểm duyệt (sửa)", CategoryId = catLit.Id, IsPublished = false });
MCheck(!removedEdit && (await db.Products.AsNoTracking().SingleAsync(p => p.Id == modBookId)).ModerationStatus == ModerationStatus.Removed, "Editing a removed book keeps it removed");
var sendBack = new Product { ModerationStatus = ModerationStatus.Removed };
sendBack.SendToReview();
MCheck(sendBack.ModerationStatus == ModerationStatus.Removed, "SendToReview keeps a removed book removed");

// 6. Admin khôi phục sách bị gỡ; sách không có phiên bản thì không duyệt được.
await moderation.ApproveAsync(modBookId, admin.Id);
MCheck((await db.Products.AsNoTracking().SingleAsync(p => p.Id == modBookId)).ModerationStatus == ModerationStatus.Approved, "Admin can restore a removed book");
var noSku = new Product { Title = "Không có SKU", NormalizedTitle = "khong co sku", CategoryId = catLit.Id, SellerId = sellerA.Id, IsPublished = false, ModerationStatus = ModerationStatus.Pending, CreatedAt = DateTime.UtcNow };
db.Products.Add(noSku);
await db.SaveChangesAsync();
await MReject(() => moderation.ApproveAsync(noSku.Id, admin.Id), "Book without SKU cannot be approved");

// 7. Danh sách Admin: lọc theo trạng thái, có số đếm.
var pendingList = await moderation.ListAsync(ModerationStatus.Pending, 1);
MCheck(pendingList.Rows.Any(r => r.Id == noSku.Id) && pendingList.Rows.All(r => r.Status == ModerationStatus.Pending), "Admin list filters by status");
MCheck(pendingList.Counts[ModerationStatus.Pending] == pendingList.TotalCount, "Status counts match the filtered total");

Console.WriteLine($"PASS: {modChecks} product moderation checks (ADM-02, BR-15).");

// ===== SEL-11 / BUY-18 / BR-16 / BR-17: Ebook PDF (upload, chặn bán thiếu tệp, cấp/thu hồi quyền, xem & tải tối đa 5 lượt) =====
var ebookChecks = 0;
void ECheck(bool ok, string message) { if (!ok) throw new Exception("SEL-11/BUY-18: " + message); ebookChecks++; }
async Task EReject(Func<Task> action, string message)
{
    try { await action(); }
    catch (ValidationException) { ebookChecks++; return; }
    throw new Exception("SEL-11/BUY-18 expected rejection: " + message);
}

var tempEbookDir = Path.Combine(Path.GetTempPath(), "bookhaven-ebook-checks-" + Guid.NewGuid().ToString("N"));
try
{
    var fileStore = new EbookFileStore(tempEbookDir);
    byte[] validPdfBytes = "%PDF-1.4\n1 0 obj\n<<>>\nendobj\ntrailer\n<<>>\n%%EOF"u8.ToArray();
    byte[] validPngBytes = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D];
    EbookUpload MemUpload(string name, string mime, byte[] data, long? overrideLength = null) =>
        new(name, mime, overrideLength ?? data.Length, () => new MemoryStream(data));

    // 1. EbookFileStore validation & storage
    await EReject(() => fileStore.SavePdfAsync(MemUpload("empty.pdf", "application/pdf", [])), "Empty PDF rejected");
    await EReject(() => fileStore.SavePdfAsync(MemUpload("book.txt", "text/plain", validPdfBytes)), "Non-PDF extension rejected");
    await EReject(() => fileStore.SavePdfAsync(MemUpload("fake.pdf", "application/pdf", "NOTPDF123"u8.ToArray())), "Fake PDF magic bytes rejected");
    await EReject(() => fileStore.SavePdfAsync(MemUpload("huge.pdf", "application/pdf", validPdfBytes, EbookFileStore.MaxPdfBytes + 1)), "Oversized PDF rejected");
    await EReject(() => fileStore.SaveLicenseImageAsync(MemUpload("bad.png", "image/png", "not-an-image"u8.ToArray())), "Invalid license image magic bytes rejected");
    await EReject(() => fileStore.SaveLicenseImageAsync(MemUpload("huge.png", "image/png", validPngBytes, EbookFileStore.MaxLicenseImageBytes + 1)), "Oversized license image rejected");

    var savedPdf = await fileStore.SavePdfAsync(MemUpload("..\\secret\\sach-hay.pdf", "application/pdf", validPdfBytes));
    var savedLic = await fileStore.SaveLicenseImageAsync(MemUpload("giay-phep.png", "image/png", validPngBytes));
    ECheck(savedPdf.OriginalName == "sach-hay.pdf" && savedPdf.SizeBytes == validPdfBytes.Length, "Saved PDF sanitizes original name and records size");
    ECheck(fileStore.OpenPdf(savedPdf.StoredName) is not null && fileStore.OpenLicenseImage(savedLic) is not null, "Saved PDF and license image can be opened");
    ECheck(fileStore.OpenPdf("../" + savedPdf.StoredName) is null && fileStore.OpenLicenseImage("..\\evil.png") is null, "Path traversal blocked");

    // 2. Seller upload gắn vào SKU, đưa sách về Chờ duyệt (trừ sách Removed)
    var ebBookId = await catalog.CreateAsync(sellerA.Id, new SellerProductCreateForm
    {
        Title = "Sách điện tử mẫu", CategoryId = catLit.Id, IsPublished = true,
        IncludePhysical = true, PhysicalSkuName = "Bìa mềm", PhysicalPrice = 100_000, PhysicalStock = 5,
        IncludeEbook = true, EbookSkuName = "Ebook PDF", EbookPrice = 50_000
    });
    // P1-06: sách có SKU ebook chưa có tệp thì không duyệt được (kiểm tra ở mục "P1-06" bên dưới).
    // Ở đây đặt thẳng Approved, giống sách cũ đã duyệt trước khi có quy tắc này, để thử luồng "upload lần đầu → về Chờ duyệt".
    var ebProduct = await db.Products.SingleAsync(p => p.Id == ebBookId);
    ebProduct.ModerationStatus = ModerationStatus.Approved;
    await db.SaveChangesAsync();
    var ebDetail = (await catalog.GetAsync(sellerA.Id, ebBookId))!;
    var ebSkuId = ebDetail.Skus.Single(s => s.Format == BookFormat.Ebook).Id;
    var paperForEbSkuId = ebDetail.Skus.Single(s => s.Format == BookFormat.Physical).Id;

    await db.CartItems.Where(c => c.BuyerId == buyer.Id).ExecuteDeleteAsync();

    // P2-04: chưa có EbookFile → không thêm giỏ được
    await EReject(() => cartService.AddAsync(buyer.Id, ebSkuId, 1), "Ebook without file cannot be added to cart");
    ECheck(await catalog.HasEbookFileAsync(sellerA.Id, ebBookId, ebSkuId) == false, "HasEbookFileAsync returns false before upload");
    await EReject(() => catalog.HasEbookFileAsync(sellerB.Id, ebBookId, ebSkuId), "Other seller cannot inspect/upload ebook");
    await EReject(() => catalog.HasEbookFileAsync(sellerA.Id, ebBookId, paperForEbSkuId), "Physical SKU cannot accept ebook file");
    await EReject(() => catalog.SetEbookFileAsync(sellerA.Id, ebBookId, ebSkuId, savedPdf.StoredName, savedPdf.OriginalName, savedPdf.SizeBytes, null), "First upload requires license image");

    var firstUpload = await catalog.SetEbookFileAsync(sellerA.Id, ebBookId, ebSkuId, savedPdf.StoredName, savedPdf.OriginalName, savedPdf.SizeBytes, savedLic);
    ECheck(firstUpload.SentToReview && firstUpload.OldPdfName is null, "First upload puts approved book back to Pending review");
    ECheck((await db.Products.AsNoTracking().SingleAsync(p => p.Id == ebBookId)).ModerationStatus == ModerationStatus.Pending, "Product status is Pending after ebook upload");

    var ebDetailAfter = (await catalog.GetAsync(sellerA.Id, ebBookId))!;
    ECheck(ebDetailAfter.Skus.Single(s => s.Id == ebSkuId).EbookFile?.OriginalName == "sach-hay.pdf", "Seller detail includes uploaded EbookFile info");

    // Thay tệp PDF mà không gửi ảnh giấy tờ mới → giữ ảnh giấy tờ cũ, trả về OldPdfName để dọn đĩa
    var savedPdf2 = await fileStore.SavePdfAsync(MemUpload("sach-hay-v2.pdf", "application/pdf", validPdfBytes));
    var replaceUpload = await catalog.SetEbookFileAsync(sellerA.Id, ebBookId, ebSkuId, savedPdf2.StoredName, savedPdf2.OriginalName, savedPdf2.SizeBytes, null);
    ECheck(replaceUpload.OldPdfName == savedPdf.StoredName && replaceUpload.OldLicenseImageName is null, "Replacing PDF keeps existing license image and returns old PDF name");
    fileStore.Delete(replaceUpload.OldPdfName);
    ECheck(fileStore.OpenPdf(savedPdf.StoredName) is null, "Old PDF deleted cleanly");

    // Duyệt lại sách → mua được
    await moderation.ApproveAsync(ebBookId, admin.Id);

    // P2-04: chặn đặt hàng nếu SKU đổi sang ebook thiếu file hoặc file bị xóa
    await cartService.AddAsync(buyer.Id, paperForEbSkuId, 1);
    await catalog.UpdateSkuAsync(sellerA.Id, ebBookId, paperForEbSkuId, new SellerSkuForm { Name = "Bìa mềm thành Ebook", Format = BookFormat.Ebook, Price = 55_000 });
    var cartAfterFormatSwitch = await cartService.GetAsync(buyer.Id);
    ECheck(cartAfterFormatSwitch.Shops.SelectMany(s => s.Lines).Single(l => l.SkuId == paperForEbSkuId).CanBuy == false, "Cart marks ebook SKU without file as unbuyable");
    await EReject(() => checkout.PlaceOrderAsync(buyer.Id, new CheckoutForm { RecipientName = "Người mua", Phone = "0900000000", Address = "1 Đường A, TP.HCM", PaymentMethod = PaymentMethod.VnPay }),
        "Checkout blocks converted ebook SKU without EbookFile");
    await cartService.RemoveAsync(buyer.Id, cartAfterFormatSwitch.Shops.SelectMany(s => s.Lines).Single(l => l.SkuId == paperForEbSkuId).CartItemId);

    // P1-06: Admin không duyệt được sách có SKU ebook chưa có tệp; trang duyệt thấy tên, dung lượng tệp và mở được PDF, ảnh giấy tờ.
    var noFileBookId = await catalog.CreateAsync(sellerA.Id, new SellerProductCreateForm
    {
        Title = "Sách ebook chờ tệp", CategoryId = catLit.Id, IsPublished = true,
        IncludePhysical = false, IncludeEbook = true, EbookSkuName = "Ebook PDF", EbookPrice = 40_000
    });
    var noFileDetail = (await moderation.GetAsync(noFileBookId))!;
    var noFileSku = noFileDetail.Skus.Single();
    ECheck(noFileSku.Format == BookFormat.Ebook && !noFileSku.HasEbookFile && noFileDetail.MissingEbookFileCount == 1,
        "P1-06: Admin detail flags ebook SKU without file");
    await EReject(() => moderation.ApproveAsync(noFileBookId, admin.Id), "P1-06: Admin cannot approve a book whose ebook SKU has no file");
    ECheck((await db.Products.AsNoTracking().SingleAsync(p => p.Id == noFileBookId)).ModerationStatus == ModerationStatus.Pending,
        "P1-06: Blocked approval keeps the book Pending");
    var noFilePdf = await fileStore.SavePdfAsync(MemUpload("cho-duyet.pdf", "application/pdf", validPdfBytes));
    var noFileLic = await fileStore.SaveLicenseImageAsync(MemUpload("giay-to.png", "image/png", validPngBytes));
    await catalog.SetEbookFileAsync(sellerA.Id, noFileBookId, noFileSku.Id, noFilePdf.StoredName, noFilePdf.OriginalName, noFilePdf.SizeBytes, noFileLic);
    var withFileDetail = (await moderation.GetAsync(noFileBookId))!;
    var withFileSku = withFileDetail.Skus.Single();
    ECheck(withFileSku.HasEbookFile && withFileSku.HasLicenseImage && withFileSku.EbookFileName == "cho-duyet.pdf"
        && withFileSku.EbookSizeBytes == validPdfBytes.Length && withFileDetail.MissingEbookFileCount == 0,
        "P1-06: Admin detail shows PDF name, size and license image after upload");
    var adminFile = await moderation.GetEbookFileAsync(noFileSku.Id);
    ECheck(fileStore.OpenPdf(adminFile?.StoredName) is not null && fileStore.OpenLicenseImage(adminFile?.LicenseImageName) is not null,
        "P1-06: Admin can open the PDF and the license image");
    ECheck(await moderation.GetEbookFileAsync(paperForEbSkuId) is null, "P1-06: SKU without file returns no ebook file");
    await moderation.ApproveAsync(noFileBookId, admin.Id);
    ECheck((await db.Products.AsNoTracking().SingleAsync(p => p.Id == noFileBookId)).ModerationStatus == ModerationStatus.Approved,
        "P1-06: Book is approved once the ebook file is uploaded");

    // 3. Đặt mua ebook qua Checkout + thanh toán VNPay giả lập → tự cấp quyền thật (P2-05)
    var realLicenses = new EbookLicenseService(db, TimeProvider.System);
    var fakeNotify = new FakeNotificationService(NullLogger<FakeNotificationService>.Instance);
    var vnPayClient = new VnPayClient(
        Microsoft.Extensions.Options.Options.Create(new VnPayOptions { TmnCode = "TESTTMN", HashSecret = "SECRET123" }),
        Microsoft.Extensions.Options.Options.Create(new OrderingOptions()));
    var orderService = new OrderService(db, fakeNotify, realLicenses, TimeProvider.System, NullLogger<OrderService>.Instance);
    var paymentService = new PaymentService(db, vnPayClient, orderService, realLicenses, fakeNotify, TimeProvider.System, NullLogger<PaymentService>.Instance);

    await cartService.AddAsync(buyer.Id, ebSkuId, 1);
    var placedEb = await checkout.PlaceOrderAsync(buyer.Id, new CheckoutForm { RecipientName = "Người mua", Phone = "0900000000", Address = "1 Đường A, TP.HCM", PaymentMethod = PaymentMethod.VnPay });
    var ebOrderId = placedEb.Group.Orders.Single().Id;
    var ebPay = placedEb.Payment!;
    var vnPayCallback = new Dictionary<string, string>
    {
        ["vnp_TmnCode"] = "TESTTMN",
        ["vnp_Amount"] = (ebPay.Amount * 100).ToString(),
        ["vnp_BankCode"] = "NCB",
        ["vnp_OrderInfo"] = "Thanh toan ebook",
        ["vnp_ResponseCode"] = "00",
        ["vnp_TransactionStatus"] = "00",
        ["vnp_TransactionNo"] = "14000999",
        ["vnp_TxnRef"] = ebPay.TxnRef,
        ["vnp_PayDate"] = "20261211100000"
    };
    vnPayCallback["vnp_SecureHash"] = vnPayClient.SignParameters(vnPayCallback);
    var cbRes = await paymentService.ProcessVnPayCallbackAsync(vnPayCallback);
    ECheck(cbRes.PaymentSucceeded, "VNPay callback marks ebook order Delivered and grants real EbookLicense");
    await realLicenses.GrantForOrderAsync(ebOrderId);
    ECheck(await db.EbookLicenses.CountAsync(l => l.OrderId == ebOrderId && l.SkuId == ebSkuId) == 1, "GrantForOrderAsync is idempotent");

    // 4. Đọc trực tuyến (không tốn lượt) & Tải tối đa 5 lượt (P2-06, P2-07)
    var libService = new EbookLibraryService(db, realLicenses);
    var shelf = await libService.GetLibraryAsync(buyer.Id);
    var shelfBook = shelf.Single(b => b.SkuId == ebSkuId);
    ECheck(shelfBook.HasPdf && shelfBook.DownloadCount == 0 && shelfBook.MaxDownloads == 5 && !shelfBook.HasChapterReader, "Library item shows PDF size, 0/5 downloads, no fake chapter reader");

    var viewer = await libService.OpenPdfViewerAsync(ebSkuId, buyer.Id, buyer.Email);
    var fileAccess = await libService.OpenPdfFileAsync(ebSkuId, buyer.Id);
    ECheck(viewer is not null && fileAccess is not null && fileAccess.DownloadCount == 0, "Online PDF viewer & stream do not consume download count");

    for (var i = 1; i <= 5; i++)
    {
        var dl = await libService.DownloadPdfAsync(ebSkuId, buyer.Id);
        ECheck(dl.Failure == EbookDownloadFailure.None && dl.File!.DownloadCount == i, $"Download #{i}/5 succeeds");
    }
    var sixth = await libService.DownloadPdfAsync(ebSkuId, buyer.Id);
    ECheck(sixth.Failure == EbookDownloadFailure.LimitReached, "6th download rejected with LimitReached");
    ECheck(await libService.OpenPdfFileAsync(ebSkuId, buyer.Id) is not null, "Online PDF viewing still works after 5 downloads");
    ECheck((await libService.DownloadPdfAsync(ebSkuId, sellerB.Id)).Failure == EbookDownloadFailure.Forbidden, "Non-buyer download rejected");
    ECheck(await libService.OpenPdfViewerAsync(ebSkuId, sellerB.Id, sellerB.Email) is null, "Non-buyer viewer returns null");

    // P2-08: sách không thuộc DemoEditions không có trình đọc thử theo chương
    ECheck((await bookDetails.GetAsync(ebBookId))!.PreviewSkuId is null, "Non-DemoEditions ebook hides chapter preview button (P2-08)");
    ECheck(await libService.OpenAsync(ebSkuId, 1, buyer.Id, buyer.Email) is null, "Non-DemoEditions ebook has no auto-generated sample chapters");

    // P2-09: Admin gỡ sách → khách/chưa mua 404, người đã mua vẫn xem & tải được (nếu còn lượt)
    await moderation.RemoveAsync(ebBookId, admin.Id, "Ngừng phát hành mới.");
    ECheck(await bookDetails.GetAsync(ebBookId) is null, "Removed ebook hidden from storefront");
    ECheck(await libService.OpenPdfViewerAsync(ebSkuId, buyer.Id, buyer.Email) is not null, "Owner can still open PDF viewer when book is removed (P2-09)");
    // Gỡ rồi nếu upload lại thì giữ nguyên Removed
    var savedPdf3 = await fileStore.SavePdfAsync(MemUpload("v3.pdf", "application/pdf", validPdfBytes));
    var removedUpload = await catalog.SetEbookFileAsync(sellerA.Id, ebBookId, ebSkuId, savedPdf3.StoredName, savedPdf3.OriginalName, savedPdf3.SizeBytes, null);
    ECheck(!removedUpload.SentToReview && (await db.Products.AsNoTracking().SingleAsync(p => p.Id == ebBookId)).ModerationStatus == ModerationStatus.Removed,
        "Uploading ebook on Removed product keeps it Removed");

    // SEL-11: thay tệp ebook đã duyệt → người đã mua giữ tệp cũ tới khi Admin duyệt tệp mới.
    ECheck(removedUpload.OldPdfName is null, "Replacing an approved PDF keeps the old file for existing buyers");
    var whilePending = (await libService.OpenPdfFileAsync(ebSkuId, buyer.Id))!;
    ECheck(whilePending.StoredName == savedPdf2.StoredName && whilePending.OriginalName == "sach-hay-v2.pdf", "Buyer still reads the approved PDF while the new one is not approved");
    ECheck((await moderation.GetEbookFileAsync(ebSkuId))!.OriginalName == "v3.pdf", "Admin reviews the new PDF");
    var pendingPdf = await fileStore.SavePdfAsync(MemUpload("sach-hay-v4.pdf", "application/pdf", validPdfBytes));
    var midUpload = await catalog.SetEbookFileAsync(sellerA.Id, ebBookId, ebSkuId, pendingPdf.StoredName, pendingPdf.OriginalName, pendingPdf.SizeBytes, null);
    ECheck(midUpload.OldPdfName == savedPdf3.StoredName, "Replacing an unapproved PDF drops that unapproved file");
    ECheck((await libService.OpenPdfViewerAsync(ebSkuId, buyer.Id, buyer.Email))!.OriginalName == "sach-hay-v2.pdf", "Second replacement still keeps the approved PDF for buyers");
    ECheck((await catalog.GetEbookStoredFilesAsync(sellerA.Id, ebBookId, ebSkuId)).Contains(savedPdf2.StoredName), "Kept PDF is included when cleaning up files of a deleted book");
    db.ChangeTracker.Clear();
    await catalog.DeleteSkuAsync(sellerA.Id, ebBookId, paperForEbSkuId);   // phiên bản đổi sang ebook ở trên chưa có tệp nên chặn duyệt
    var approvedNew = await moderation.ApproveAsync(ebBookId, admin.Id);
    ECheck(approvedNew.ObsoleteFiles.SequenceEqual([savedPdf2.StoredName]), "Approval returns the old PDF to delete");
    ECheck((await libService.OpenPdfFileAsync(ebSkuId, buyer.Id))!.StoredName == pendingPdf.StoredName, "Buyer reads the new PDF after approval");

    // Thay tệp phiên bản khác khi sách ĐÃ chờ duyệt: tệp đã duyệt của phiên bản đó vẫn phải được giữ cho người đã mua.
    var secondSkuId = await catalog.AddSkuAsync(sellerA.Id, ebBookId, new SellerSkuForm { Name = "Ebook bản đặc biệt", Format = BookFormat.Ebook, Price = 60_000 });
    var secondPdf = await fileStore.SavePdfAsync(MemUpload("dac-biet.pdf", "application/pdf", validPdfBytes));
    await catalog.SetEbookFileAsync(sellerA.Id, ebBookId, secondSkuId, secondPdf.StoredName, secondPdf.OriginalName, secondPdf.SizeBytes,
        await fileStore.SaveLicenseImageAsync(MemUpload("gt2.png", "image/png", validPngBytes)));
    ECheck((await db.Products.AsNoTracking().SingleAsync(p => p.Id == ebBookId)).ModerationStatus == ModerationStatus.Pending, "New ebook edition sends the book to review");
    var swapPdf = await fileStore.SavePdfAsync(MemUpload("chua-duyet.pdf", "application/pdf", validPdfBytes));
    var swap = await catalog.SetEbookFileAsync(sellerA.Id, ebBookId, ebSkuId, swapPdf.StoredName, swapPdf.OriginalName, swapPdf.SizeBytes, null);
    ECheck(swap.OldPdfName is null && (await libService.OpenPdfFileAsync(ebSkuId, buyer.Id))!.StoredName == pendingPdf.StoredName,
        "Replacing another edition while Pending still keeps its approved PDF for buyers");

    // Admin chỉ duyệt đúng nội dung đã xem: người bán sửa sau khi Admin mở trang thì phải xem lại.
    var seen = (await moderation.GetAsync(ebBookId))!.ContentStamp;
    await db.Skus.Where(s => s.Id == ebSkuId).ExecuteUpdateAsync(u => u.SetProperty(s => s.Price, 51_000));
    db.ChangeTracker.Clear();
    await EReject(() => moderation.ApproveAsync(ebBookId, admin.Id, default, seen), "Approval is refused when the book changed after Admin opened it");
    var approvedSwap = await moderation.ApproveAsync(ebBookId, admin.Id, default, (await moderation.GetAsync(ebBookId))!.ContentStamp);
    ECheck(approvedSwap.ObsoleteFiles.SequenceEqual([pendingPdf.StoredName]), "Only the replaced PDF is deleted, files still in use are kept");
    ECheck(fileStore.OpenPdf(secondPdf.StoredName) is not null, "Unchanged edition keeps its PDF after approval");

    // Đổi Ebook sang Sách giấy khi form chưa có ô tồn kho: bắt đầu từ 0, không tự đặt 10.
    await catalog.UpdateSkuAsync(sellerA.Id, ebBookId, secondSkuId, new SellerSkuForm { Name = "Bìa mềm mới", Format = BookFormat.Physical, Price = 60_000 });
    ECheck((await db.Skus.AsNoTracking().SingleAsync(s => s.Id == secondSkuId)).Stock == 0, "Ebook switched to paper starts with zero stock");

    // 5. Thu hồi quyền (BR-17) → không đọc & không tải được nữa
    await realLicenses.RevokeForOrderAsync(ebOrderId);
    ECheck(await libService.OpenPdfViewerAsync(ebSkuId, buyer.Id, buyer.Email) is null, "Revoked license blocks online PDF viewer");
    ECheck(await libService.OpenPdfFileAsync(ebSkuId, buyer.Id) is null, "Revoked license blocks inline PDF file");
    ECheck((await libService.DownloadPdfAsync(ebSkuId, buyer.Id)).Failure == EbookDownloadFailure.Forbidden, "Revoked license blocks download");
    ECheck(!(await libService.GetLibraryAsync(buyer.Id)).Any(b => b.SkuId == ebSkuId), "Revoked ebook removed from buyer library");

    // 6. Đơn cũ chưa có license (kiểu DEMO-EBOOK-1) tự động bù license khi mở Tủ ebook
    var legacyGrp = new OrderGroup { Code = "LEGACY-EB", BuyerId = buyer.Id, PaymentMethod = PaymentMethod.VnPay, RecipientName = "Buyer", Phone = "0900000000", Address = "HCM", CreatedAt = DateTime.UtcNow };
    var legacyOrd = new Order
    {
        Code = "LEGACY-EB-1", Group = legacyGrp, SellerId = sellerA.Id, Status = OrderStatus.Completed, IsEbookOnly = true,
        CreatedAt = DateTime.UtcNow, PaidAt = DateTime.UtcNow, DeliveredAt = DateTime.UtcNow, CompletedAt = DateTime.UtcNow, Version = 1,
        Items = [new OrderItem { SkuId = ebSkuId, ProductId = ebBookId, CategoryId = catLit.Id, Title = "Sách điện tử mẫu", SkuName = "Ebook PDF", Format = BookFormat.Ebook, UnitPrice = 50_000, Quantity = 1, LineTotal = 50_000 }]
    };
    db.OrderGroups.Add(legacyGrp);
    db.Orders.Add(legacyOrd);
    await db.SaveChangesAsync();
    var backfilledShelf = await libService.GetLibraryAsync(buyer.Id);
    ECheck(backfilledShelf.Any(b => b.SkuId == ebSkuId && b.OrderCode == "LEGACY-EB-1"), "GetLibraryAsync backfills missing license for legacy Completed order");
    ECheck((await libService.DownloadPdfAsync(ebSkuId, buyer.Id)).Failure == EbookDownloadFailure.None, "Backfilled license allows download");
}
finally
{
    if (Directory.Exists(tempEbookDir)) Directory.Delete(tempEbookDir, recursive: true);
}

Console.WriteLine($"PASS: {ebookChecks} ebook PDF checks (SEL-11, BUY-18, BR-16, BR-17).");
