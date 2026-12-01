using System.ComponentModel.DataAnnotations;
using BookHaven.Web.Data;
using BookHaven.Web.Models;
using BookHaven.Web.Models.Accounts;
using BookHaven.Web.Models.Catalog;
using BookHaven.Web.Models.Ordering;
using BookHaven.Web.Services.Catalog;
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
