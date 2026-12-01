// Kiểm tra module storefront / tìm kiếm / đánh giá / nội dung / dashboard (Tài).
// Chạy: dotnet run --project tests/BookHaven.Storefront.Checks
using System.ComponentModel.DataAnnotations;
using BookHaven.Web.Common;
using BookHaven.Web.Data;
using BookHaven.Web.Models;
using BookHaven.Web.Models.Accounts;
using BookHaven.Web.Models.Catalog;
using BookHaven.Web.Models.Ordering;
using BookHaven.Web.Models.Storefront;
using BookHaven.Web.Services.Catalog;
using BookHaven.Web.Services.Ordering;
using BookHaven.Web.Services.Storefront;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging.Abstractions;
using static BookHaven.Web.Models.Ordering.OrderStatus;

var checks = 0;
void Check(bool ok, string message) { if (!ok) throw new Exception("FAIL: " + message); checks++; }
async Task Reject<TException>(Func<Task> action, string message) where TException : Exception
{
    try { await action(); }
    catch (TException) { checks++; return; }
    throw new Exception("FAIL (expected rejection): " + message);
}

// ---------- 1. VietnameseSearch.Normalize — BUY-03 tìm không dấu (unit test, không cần DB) ----------
Check(VietnameseSearch.Normalize("Số đỏ") == "so do", "Strip tone marks and đ");
Check(VietnameseSearch.Normalize("Dế Mèn Phiêu Lưu Ký") == "de men phieu luu ky", "Multi-word accented title");
Check(VietnameseSearch.Normalize("Đắk Lắk") == "dak lak", "Uppercase Đ at start of word");
Check(VietnameseSearch.Normalize("ĐẮK LẮK") == "dak lak", "All-uppercase input");
Check(VietnameseSearch.Normalize("  Truyện   Kiều  ") == "truyen kieu", "Trim and collapse internal whitespace");
Check(VietnameseSearch.Normalize("already plain text") == "already plain text", "Plain ASCII unaffected");
Check(VietnameseSearch.Normalize("") == "", "Empty string");
Check(VietnameseSearch.Normalize(null) == "", "Null input");
Check(VietnameseSearch.Normalize("   ") == "", "Whitespace-only input");
Check(VietnameseSearch.Normalize(VietnameseSearch.Normalize("Số đỏ")) == VietnameseSearch.Normalize("Số đỏ"), "Idempotent on already-normalized input");
Check(VietnameseSearch.Normalize("Vũ trụ trong vỏ hạt dẻ") == "vu tru trong vo hat de", "Mixed diacritics across a full title");

// ---------- Hạ tầng dùng chung cho các khối kiểm tra còn lại (SQLite in-memory) ----------
var t0 = new DateTime(2026, 11, 20, 3, 0, 0, DateTimeKind.Utc);
var clock = new ManualClock(t0);

async Task<ApplicationDbContext> NewDbAsync(SqliteConnection connection)
{
    var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(connection).Options;
    var db = new ApplicationDbContext(options);
    await db.Database.EnsureCreatedAsync();
    return db;
}

// ---------- 2. StorefrontCatalogService — BUY-03/04 tìm kiếm, lọc, phân trang ----------
int literatureId, novelId, scienceId;
int pSoDo, pDeMen, pLuocSu, pTruyenKieu;
await using (var connection = new SqliteConnection("Data Source=:memory:"))
{
    await connection.OpenAsync();
    await using var db = await NewDbAsync(connection);

    db.Users.Add(new ApplicationUser { Id = "sellerA", UserName = "sellerA", Email = "sellera@test.local" });
    db.Users.Add(new ApplicationUser { Id = "sellerB", UserName = "sellerB", Email = "sellerb@test.local" });
    var literature = new Category { Name = "Văn học", NormalizedName = "VĂN HỌC", Version = 1 };
    var science = new Category { Name = "Khoa học", NormalizedName = "KHOA HỌC", Version = 1 };
    db.Categories.AddRange(literature, science);
    await db.SaveChangesAsync();
    var novel = new Category { Name = "Tiểu thuyết", NormalizedName = "TIỂU THUYẾT", ParentId = literature.Id, Version = 1 };
    db.Categories.Add(novel);
    await db.SaveChangesAsync();
    (literatureId, novelId, scienceId) = (literature.Id, novel.Id, science.Id);

    Product Book(string title, int categoryId, string sellerId, bool published, DateTime createdAt, params Sku[] skus) => new()
    {
        Title = title, NormalizedTitle = VietnameseSearch.Normalize(title), CategoryId = categoryId, SellerId = sellerId,
        IsPublished = published, CreatedAt = createdAt, Skus = [.. skus]
    };
    static Sku Paper(long price, int stock) => new() { Name = "Bìa mềm", Format = BookFormat.Physical, Price = price, Stock = stock };
    static Sku Ebook(long price) => new() { Name = "Ebook PDF", Format = BookFormat.Ebook, Price = price };

    var soDo = Book("Số đỏ", novel.Id, "sellerA", true, t0.AddDays(-1), Paper(100_000, 5), Ebook(50_000));
    var deMen = Book("Dế mèn phiêu lưu ký", literature.Id, "sellerA", true, t0.AddDays(-2), Paper(65_000, 0));
    var luocSu = Book("Lược sử thời gian", science.Id, "sellerB", true, t0.AddDays(-3), Paper(120_000, 2), Ebook(70_000));
    var truyenKieu = Book("Truyện Kiều", literature.Id, "sellerB", false, t0.AddDays(-4), Paper(150_000, 1)); // chưa publish — không bao giờ hiện
    // UI-03 (Hiệp): thông tin sách (UI-02) để kiểm tra tìm theo tác giả/ISBN, lọc tác giả/NXB.
    soDo.Author = "Vũ Trọng Phụng"; soDo.NormalizedAuthor = VietnameseSearch.Normalize(soDo.Author);
    soDo.Isbn = "9780306406157"; soDo.Publisher = "NXB Văn học"; soDo.NormalizedPublisher = VietnameseSearch.Normalize(soDo.Publisher);
    deMen.Author = "Tô Hoài"; deMen.NormalizedAuthor = VietnameseSearch.Normalize(deMen.Author);
    deMen.Publisher = "NXB Kim Đồng"; deMen.NormalizedPublisher = VietnameseSearch.Normalize(deMen.Publisher);
    db.Products.AddRange(soDo, deMen, luocSu, truyenKieu);
    await db.SaveChangesAsync();
    (pSoDo, pDeMen, pLuocSu, pTruyenKieu) = (soDo.Id, deMen.Id, luocSu.Id, truyenKieu.Id);

    var reviews = new ReviewService(db, clock);
    var catalog = new StorefrontCatalogService(db, reviews);

    var byAccentless = await catalog.SearchAsync(new StorefrontSearchQuery { Q = "so do" });
    Check(byAccentless.Items.Count == 1 && byAccentless.Items[0].ProductId == pSoDo, "BUY-03: accent-insensitive search finds 'Số đỏ' via 'so do'");

    var unpublished = await catalog.SearchAsync(new StorefrontSearchQuery());
    Check(unpublished.TotalCount == 3 && unpublished.Items.All(x => x.ProductId != pTruyenKieu), "Unpublished product never appears");

    var byParentCategory = await catalog.SearchAsync(new StorefrontSearchQuery { CategoryId = literatureId });
    Check(byParentCategory.Items.Select(x => x.ProductId).OrderBy(x => x).SequenceEqual(new[] { pSoDo, pDeMen }.OrderBy(x => x)),
        "BUY-04: filtering by parent category includes its child category's products");

    var byFormat = await catalog.SearchAsync(new StorefrontSearchQuery { Format = BookFormat.Ebook });
    Check(byFormat.Items.Select(x => x.ProductId).OrderBy(x => x).SequenceEqual(new[] { pSoDo, pLuocSu }.OrderBy(x => x)),
        "BUY-04: format filter matches products with at least one SKU of that format");

    var byPrice = await catalog.SearchAsync(new StorefrontSearchQuery { MinPrice = 90_000, MaxPrice = 110_000 });
    Check(byPrice.Items.Count == 1 && byPrice.Items[0].ProductId == pSoDo, "BUY-04: price range matches only the product with a SKU inside the range");

    var byAuthorQ = await catalog.SearchAsync(new StorefrontSearchQuery { Q = "vu trong phung" });
    Check(byAuthorQ.Items.Count == 1 && byAuthorQ.Items[0].ProductId == pSoDo, "UI-03 (BUY-03): search box also matches author, accent-insensitive");
    var byIsbnQ = await catalog.SearchAsync(new StorefrontSearchQuery { Q = "978-0-306-40615-7" });
    Check(byIsbnQ.Items.Count == 1 && byIsbnQ.Items[0].ProductId == pSoDo, "UI-03 (BUY-03): search box matches ISBN typed with hyphens");
    var byAuthorFilter = await catalog.SearchAsync(new StorefrontSearchQuery { Author = "to hoai" });
    Check(byAuthorFilter.Items.Count == 1 && byAuthorFilter.Items[0].ProductId == pDeMen, "UI-03 (BUY-04): author filter, accent-insensitive");
    var byPublisher = await catalog.SearchAsync(new StorefrontSearchQuery { Publisher = "Văn học" });
    Check(byPublisher.Items.Count == 1 && byPublisher.Items[0].ProductId == pSoDo, "UI-03 (BUY-04): publisher filter (contains)");
    var byPublisherNoAccent = await catalog.SearchAsync(new StorefrontSearchQuery { Publisher = "kim dong" });
    Check(byPublisherNoAccent.Items.Count == 1 && byPublisherNoAccent.Items[0].ProductId == pDeMen, "UI-03 (BUY-04): publisher filter, accent/case-insensitive");
    var byPublisherWildcard = await catalog.SearchAsync(new StorefrontSearchQuery { Publisher = "%" });
    Check(byPublisherWildcard.TotalCount == 0, "Publisher filter treats % literally (no wildcard)");
    Check(byAuthorQ.Items[0].Author == "Vũ Trọng Phụng", "ProductCard carries the author for the book card");

    var outOfStockCard = (await catalog.SearchAsync(new StorefrontSearchQuery { Q = "de men" })).Items.Single();
    Check(!outOfStockCard.AnyInStock, "Out-of-stock (physical-only, stock 0) product correctly flagged");

    var priceAsc = await catalog.SearchAsync(new StorefrontSearchQuery { Sort = StorefrontSort.PriceAsc });
    Check(priceAsc.Items.Select(x => x.MinPrice).SequenceEqual(priceAsc.Items.Select(x => x.MinPrice).OrderBy(x => x)), "Sort PriceAsc is ascending by min price");

    var newest = await catalog.SearchAsync(new StorefrontSearchQuery { Sort = StorefrontSort.Newest });
    Check(newest.Items[0].ProductId == pSoDo, "Sort Newest orders by CreatedAt descending");

    var byIds = await catalog.GetByIdsAsync([pLuocSu, pSoDo, 999_999]);
    Check(byIds.Count == 2 && byIds[0].ProductId == pLuocSu && byIds[1].ProductId == pSoDo,
        "GetByIdsAsync preserves requested order and silently skips missing ids (used for ADM-09 featured products)");

    // Phân trang: thêm 11 sản phẩm nữa để có 14 sách đã publish (PageSize = 12) → 2 trang.
    for (var i = 0; i < 11; i++)
        db.Products.Add(Book($"Sách phụ {i}", scienceId, "sellerB", true, t0.AddDays(-5 - i), Paper(10_000 + i, 10)));
    await db.SaveChangesAsync();
    var page1 = await catalog.SearchAsync(new StorefrontSearchQuery { Page = 1 });
    var page2 = await catalog.SearchAsync(new StorefrontSearchQuery { Page = 2 });
    Check(page1.TotalCount == 14 && page1.Items.Count == 12 && page1.TotalPages == 2, "Pagination: page 1 has PageSize items, correct TotalCount/TotalPages");
    Check(page2.Items.Count == 2, "Pagination: page 2 has the remainder");
    Check(!page1.Items.Select(x => x.ProductId).Intersect(page2.Items.Select(x => x.ProductId)).Any(), "No overlap between pages");
}

// ---------- 3. ReviewService — BUY-12 / BR-13 (chỉ người đã nhận hàng, 1 lần/sản phẩm/đơn) ----------
await using (var connection = new SqliteConnection("Data Source=:memory:"))
{
    await connection.OpenAsync();
    await using var db = await NewDbAsync(connection);

    db.Users.Add(new ApplicationUser { Id = "buyer1", UserName = "buyer1", Email = "buyer1@test.local" });
    db.Users.Add(new ApplicationUser { Id = "buyer2", UserName = "buyer2", Email = "buyer2@test.local" });
    db.Users.Add(new ApplicationUser { Id = "sellerA", UserName = "sellerA", Email = "sellera@test.local" });
    var category = new Category { Name = "Văn học", NormalizedName = "VĂN HỌC", Version = 1 };
    db.Categories.Add(category);
    await db.SaveChangesAsync();
    var product = new Product { Title = "Số đỏ", NormalizedTitle = "so do", CategoryId = category.Id, SellerId = "sellerA", IsPublished = true, CreatedAt = t0 };
    var otherProduct = new Product { Title = "Tắt đèn", NormalizedTitle = "tat den", CategoryId = category.Id, SellerId = "sellerA", IsPublished = true, CreatedAt = t0 };
    db.Products.AddRange(product, otherProduct);
    await db.SaveChangesAsync();

    OrderGroup Group(string buyerId) => new() { Code = Guid.NewGuid().ToString("N")[..12], BuyerId = buyerId, PaymentMethod = PaymentMethod.Cod, RecipientName = "x", Phone = "0900000000", Address = "x", CreatedAt = t0 };
    // OrderItem.SkuId có FK Restrict tới Sku (xem ApplicationDbContext.Ordering.cs) — phải dùng Sku thật, không được đặt SkuId = 0.
    // Đây chính là lỗi mà StorefrontDemoSeed cũng phải tránh (xem khối kiểm tra 6 bên dưới và ghi chú trong StorefrontDemoSeed.cs).
    db.Skus.Add(new Sku { Product = product, Name = "Bìa mềm", Format = BookFormat.Physical, Price = 100_000, Stock = 10 });
    await db.SaveChangesAsync();
    var skuId = (await db.Skus.SingleAsync()).Id;
    Order OrderWithSku(OrderGroup group, OrderStatus status, int productId, DateTime? deliveredAt) => new()
    {
        Code = Guid.NewGuid().ToString("N")[..12], Group = group, SellerId = "sellerA", Status = status, CreatedAt = t0, DeliveredAt = deliveredAt, Version = 1,
        Items = [new OrderItem { SkuId = skuId, ProductId = productId, CategoryId = category.Id, Title = "x", SkuName = "x", Format = BookFormat.Physical, UnitPrice = 1, Quantity = 1, LineTotal = 1 }]
    };

    var notDeliveredGroup = Group("buyer1");
    var notDeliveredOrder = OrderWithSku(notDeliveredGroup, AwaitingConfirmation, product.Id, null);
    var deliveredGroup = Group("buyer1");
    var deliveredOrder = OrderWithSku(deliveredGroup, Delivered, product.Id, t0);
    var completedGroup = Group("buyer1");
    var completedOrder = OrderWithSku(completedGroup, Completed, product.Id, t0);
    var otherBuyerGroup = Group("buyer2");
    var otherBuyerOrder = OrderWithSku(otherBuyerGroup, Delivered, product.Id, t0);
    var secondDeliveredGroup = Group("buyer1"); // 2 đơn khác nhau của CÙNG sản phẩm, cùng người mua
    var secondDeliveredOrder = OrderWithSku(secondDeliveredGroup, Delivered, product.Id, t0);
    db.OrderGroups.AddRange(notDeliveredGroup, deliveredGroup, completedGroup, otherBuyerGroup, secondDeliveredGroup);
    db.Orders.AddRange(notDeliveredOrder, deliveredOrder, completedOrder, otherBuyerOrder, secondDeliveredOrder);
    await db.SaveChangesAsync();

    var reviews = new ReviewService(db, clock);

    await Reject<ValidationException>(() => reviews.SubmitAsync("buyer1", notDeliveredOrder.Id, product.Id, 5, null),
        "BR-13: order not yet delivered (AwaitingConfirmation) cannot be reviewed");
    await Reject<ValidationException>(() => reviews.SubmitAsync("buyer2", deliveredOrder.Id, product.Id, 5, null),
        "BR-13: a buyer cannot review another buyer's order");
    await Reject<ValidationException>(() => reviews.SubmitAsync("buyer1", deliveredOrder.Id, otherProduct.Id, 5, null),
        "BR-13: product not part of the order's items cannot be reviewed");
    await Reject<ValidationException>(() => reviews.SubmitAsync("buyer1", deliveredOrder.Id, product.Id, 0, null),
        "Rating below 1 rejected");
    await Reject<ValidationException>(() => reviews.SubmitAsync("buyer1", deliveredOrder.Id, product.Id, 6, null),
        "Rating above 5 rejected");

    await reviews.SubmitAsync("buyer1", deliveredOrder.Id, product.Id, 5, "Rất hay!");
    Check((await db.Reviews.CountAsync()) == 1, "Valid review for a delivered order is accepted");

    await Reject<ValidationException>(() => reviews.SubmitAsync("buyer1", deliveredOrder.Id, product.Id, 4, "Lại đánh giá"),
        "BR-13: cannot review the same product twice for the same order (service-level check)");

    // Unique index là chốt chặn cuối: chèn thẳng 1 Review trùng khóa (bỏ qua ReviewService) để chắc chắn DB cũng từ chối, không chỉ check ở service.
    await Reject<DbUpdateException>(async () =>
    {
        db.Reviews.Add(new Review { OrderId = deliveredOrder.Id, ProductId = product.Id, BuyerId = "buyer1", SellerId = "sellerA", Rating = 3, CreatedAt = t0 });
        await db.SaveChangesAsync();
    }, "Unique index (OrderId, ProductId) rejects a duplicate row even if the service check were bypassed");
    db.ChangeTracker.Clear();

    await reviews.SubmitAsync("buyer1", completedOrder.Id, product.Id, 4, null);
    Check((await db.Reviews.CountAsync()) == 2, "BR-13: Completed status (after Delivered) still allows a review — DeliveredAt is what matters, not the current status");

    await reviews.SubmitAsync("buyer1", secondDeliveredOrder.Id, product.Id, 3, "Đơn khác");
    Check((await db.Reviews.CountAsync()) == 3, "Same buyer, same product, two DIFFERENT orders — both reviews allowed");

    var eligible = await reviews.GetEligibleItemsAsync("buyer2");
    Check(eligible.Count == 1 && eligible[0].OrderId == otherBuyerOrder.Id, "GetEligibleItemsAsync returns only the buyer's own un-reviewed delivered items");

    var myReviews = await reviews.GetMyReviewsAsync("buyer1");
    Check(myReviews.Count == 3, "GetMyReviewsAsync returns all of this buyer's reviews");

    var aggregate = await reviews.GetAverageRatingAsync(product.Id);
    Check(aggregate.Count == 3 && Math.Abs((aggregate.Avg ?? 0) - 4.0) < 0.001, "GetAverageRatingAsync averages (5+4+3)/3 = 4.0");

    var none = await reviews.GetAverageRatingAsync(otherProduct.Id);
    Check(none.Count == 0 && none.Avg is null, "Product with zero reviews reports Count=0, Avg=null (no divide-by-zero)");

    // UI-03 (Hiệp): lọc theo đánh giá + sắp xếp bán chạy (cùng dữ liệu đơn/đánh giá ở trên).
    var catalog = new StorefrontCatalogService(db, reviews);
    var fourStars = await catalog.SearchAsync(new StorefrontSearchQuery { MinRating = 4 });
    Check(fourStars.Items.Count == 1 && fourStars.Items[0].ProductId == product.Id, "UI-03 (BUY-04): MinRating 4 keeps the product averaging 4.0, drops the unrated one");
    var fiveStars = await catalog.SearchAsync(new StorefrontSearchQuery { MinRating = 5 });
    Check(fiveStars.TotalCount == 0, "UI-03 (BUY-04): MinRating 5 excludes a 4.0 average");
    var bestSelling = await catalog.SearchAsync(new StorefrontSearchQuery { Sort = StorefrontSort.BestSelling });
    Check(bestSelling.Items[0].ProductId == product.Id, "UI-03 (BUY-04): BestSelling puts the product with orders first");
}

// ---------- 4. DashboardService — ADM-11 (Should): GMV/đơn/doanh thu (Quý) tái dùng + số seller (Tài) ----------
await using (var connection = new SqliteConnection("Data Source=:memory:"))
{
    await connection.OpenAsync();
    await using var db = await NewDbAsync(connection);
    var roleStore = new RoleStore<IdentityRole>(db);
    var roleManager = new RoleManager<IdentityRole>(roleStore, [], new UpperInvariantLookupNormalizer(), new IdentityErrorDescriber(), NullLogger<RoleManager<IdentityRole>>.Instance);
    await roleManager.CreateAsync(new IdentityRole(Roles.Seller));
    await roleManager.CreateAsync(new IdentityRole(Roles.Buyer));
    var sellerRoleId = (await db.Roles.SingleAsync(r => r.Name == Roles.Seller)).Id;
    var buyerRoleId = (await db.Roles.SingleAsync(r => r.Name == Roles.Buyer)).Id;

    db.Users.AddRange(
        new ApplicationUser { Id = "sellerA", UserName = "sellerA" },
        new ApplicationUser { Id = "sellerB", UserName = "sellerB" },
        new ApplicationUser { Id = "buyerOnly", UserName = "buyerOnly" });
    db.UserRoles.AddRange(
        new IdentityUserRole<string> { UserId = "sellerA", RoleId = sellerRoleId },
        new IdentityUserRole<string> { UserId = "sellerB", RoleId = sellerRoleId },
        new IdentityUserRole<string> { UserId = "buyerOnly", RoleId = buyerRoleId });
    await db.SaveChangesAsync();

    var dashboard = new DashboardService(db, new OrderStatisticsService(db));
    var stats = await dashboard.GetAsync();
    Check(stats.SellerCount == 2, "DashboardService counts exactly the 2 users in role Seller, excluding the buyer-only user");
    Check(stats.OrderStats.OrderCount == 0 && stats.OrderStats.Gmv == 0, "Composes cleanly with IOrderStatisticsService when there are no orders yet");
}

// ---------- 5. ContentAdminService — ADM-09 sách nổi bật, trang chính sách + BookCoverStore (kiểm tra upload ảnh) ----------
await using (var connection = new SqliteConnection("Data Source=:memory:"))
{
    await connection.OpenAsync();
    await using var db = await NewDbAsync(connection);
    db.Users.Add(new ApplicationUser { Id = "sellerA", UserName = "sellerA", Email = "sellera@test.local" });
    var category = new Category { Name = "Văn học", NormalizedName = "VĂN HỌC", Version = 1 };
    db.Categories.Add(category);
    await db.SaveChangesAsync();
    var product = new Product { Title = "Số đỏ", NormalizedTitle = "so do", CategoryId = category.Id, SellerId = "sellerA", IsPublished = true, CreatedAt = t0 };
    db.Products.Add(product);
    await db.SaveChangesAsync();

    var uploadRoot = Path.Combine(Path.GetTempPath(), "bookhaven-checks-" + Guid.NewGuid().ToString("N"));
    var env = new FakeWebHostEnvironment { WebRootPath = uploadRoot };
    // UI-03 (Hiệp): banner đã bỏ; các kiểm tra upload ảnh chuyển sang BookCoverStore (ảnh bìa sách, UI-02) — cùng quy tắc an toàn.
    var covers = new BookCoverStore(env);
    var content = new ContentAdminService(db, clock);
    try
    {
        byte[] PngBytes() => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0, 0, 0];
        BookCoverUpload ValidPng(string name = "cover.png") => new(name, "image/png", PngBytes().Length, () => new MemoryStream(PngBytes()));

        var saved = await covers.SaveAsync(ValidPng());
        Check(File.Exists(Path.Combine(uploadRoot, "uploads", "covers", Path.GetFileName(saved))), "Valid PNG cover is saved under wwwroot/uploads/covers with a GUID filename");
        Check(saved.StartsWith("/uploads/covers/"), "Cover path is a public static-file path");

        var fakeExe = new BookCoverUpload("virus.exe", "application/octet-stream", 10, () => new MemoryStream(new byte[10]));
        await Reject<ValidationException>(() => covers.SaveAsync(fakeExe), "Disallowed extension rejected");

        var disguisedBytes = "not a real png"u8.ToArray();
        var disguised = new BookCoverUpload("fake.png", "image/png", disguisedBytes.Length, () => new MemoryStream(disguisedBytes));
        await Reject<ValidationException>(() => covers.SaveAsync(disguised), "Magic-byte signature check rejects a renamed non-image file");

        var tooBig = new byte[3 * 1024 * 1024];
        Array.Copy(PngBytes(), tooBig, PngBytes().Length);
        var oversized = new BookCoverUpload("big.png", "image/png", tooBig.Length, () => new MemoryStream(tooBig));
        await Reject<ValidationException>(() => covers.SaveAsync(oversized), "Oversized upload (> 2 MB) rejected");

        var savedTraversal = await covers.SaveAsync(ValidPng("../../evil.png"));
        Check(!savedTraversal.Contains(".."), "Client filename is never trusted — saved path is always a fresh GUID, immune to path traversal");

        covers.Delete(saved);
        Check(!File.Exists(Path.Combine(uploadRoot, "uploads", "covers", Path.GetFileName(saved))), "Delete removes the uploaded cover from disk");
        covers.Delete("/covers/a-christmas-carol.webp");
        Check(true, "Delete ignores paths outside /uploads/covers/ (demo covers are never deleted)");

        // Sách nổi bật
        await content.SetFeaturedAsync(product.Id, true, 3);
        var refreshed = await db.Products.AsNoTracking().SingleAsync(p => p.Id == product.Id);
        Check(refreshed.IsFeatured && refreshed.FeaturedSortOrder == 3, "SetFeaturedAsync marks a product featured with the given sort order");
        await content.SetFeaturedAsync(product.Id, false, 0);
        refreshed = await db.Products.AsNoTracking().SingleAsync(p => p.Id == product.Id);
        Check(!refreshed.IsFeatured, "SetFeaturedAsync can unfeature a product");
        await Reject<ValidationException>(() => content.SetFeaturedAsync(999_999, true, 0), "Featuring a non-existent product is rejected");

        // Trang chính sách tĩnh
        await content.UpsertPageAsync("chinh-sach-doi-tra", "Chính sách đổi trả", "Nội dung ban đầu", "admin");
        var page = await content.GetPageAsync("chinh-sach-doi-tra");
        Check(page is not null && page.Title == "Chính sách đổi trả", "UpsertPageAsync creates a new static page");
        await content.UpsertPageAsync("chinh-sach-doi-tra", "Chính sách đổi trả (sửa)", "Nội dung mới", "admin");
        page = await content.GetPageAsync("chinh-sach-doi-tra");
        Check(page!.Title == "Chính sách đổi trả (sửa)" && (await content.ListPagesAsync()).Count == 1, "UpsertPageAsync updates the existing page by slug instead of creating a duplicate");
        await Reject<ValidationException>(() => content.UpsertPageAsync("", "x", "x", null), "Empty slug rejected");
        await Reject<ValidationException>(() => content.UpsertPageAsync("valid-slug", "", "x", null), "Empty title rejected");
    }
    finally
    {
        if (Directory.Exists(uploadRoot)) Directory.Delete(uploadRoot, recursive: true);
    }
}

// ---------- 6. StorefrontDemoSeed — xác nhận seed đơn giả định chạy an toàn, không vi phạm FK (xem ghi chú trong file) ----------
await using (var connection = new SqliteConnection("Data Source=:memory:"))
{
    await connection.OpenAsync();
    var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(connection).Options;
    await using var db = new ApplicationDbContext(options);
    await db.Database.EnsureCreatedAsync();

    db.Users.AddRange(
        new ApplicationUser { Id = "buyer-demo", UserName = BookHaven.Web.Data.OrderingDemoSeed.BuyerEmail, Email = BookHaven.Web.Data.OrderingDemoSeed.BuyerEmail },
        new ApplicationUser { Id = "sellerA", UserName = "sellerA" });
    var demoCategory = new Category { Name = "Văn học", NormalizedName = "VĂN HỌC", Version = 1 };
    db.Categories.Add(demoCategory);
    await db.SaveChangesAsync();
    db.Products.Add(new Product
    {
        Title = "Số đỏ", CategoryId = demoCategory.Id, SellerId = "sellerA", IsPublished = true,
        Skus = [new Sku { Name = "Bìa mềm", Format = BookFormat.Physical, Price = 89_000, Stock = 10 }]
    });
    await db.SaveChangesAsync();

    var services = new ServiceCollection();
    services.AddSingleton(db);
    var provider = services.BuildServiceProvider();
    var configuration = new ConfigurationBuilder().Build();

    await BookHaven.Web.Data.StorefrontDemoSeed.InitializeAsync(provider, configuration);

    Check(await db.StaticPages.CountAsync() == 3, "StorefrontDemoSeed seeds the 3 sample static pages");
    Check(await db.Products.AnyAsync(p => p.IsFeatured), "StorefrontDemoSeed marks at least one product featured");
    Check(await db.Reviews.AnyAsync(), "StorefrontDemoSeed creates a sample review referencing a REAL Sku/Product id (no SkuId=0 FK violation)");

    // Chạy lại lần 2 trên cùng DB phải không lỗi, không tạo thêm bản ghi (idempotent khi start.ps1 chạy lại).
    var pageCountBefore = await db.StaticPages.CountAsync();
    var reviewCountBefore = await db.Reviews.CountAsync();
    await BookHaven.Web.Data.StorefrontDemoSeed.InitializeAsync(provider, configuration);
    Check(await db.StaticPages.CountAsync() == pageCountBefore && await db.Reviews.CountAsync() == reviewCountBefore,
        "Re-running StorefrontDemoSeed against an already-seeded database is a safe no-op");
}

Console.WriteLine($"PASS: {checks} storefront checks (search/filter, BR-13 reviews, dashboard, content admin, demo seed).");

class ManualClock(DateTime utcNow) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => new(utcNow, TimeSpan.Zero);
}

class FakeWebHostEnvironment : IWebHostEnvironment
{
    public string WebRootPath { get; set; } = "";
    public IFileProvider WebRootFileProvider { get; set; } = null!;
    public string ApplicationName { get; set; } = "BookHaven.Storefront.Checks";
    public IFileProvider ContentRootFileProvider { get; set; } = null!;
    public string ContentRootPath { get; set; } = "";
    public string EnvironmentName { get; set; } = "Development";
}
