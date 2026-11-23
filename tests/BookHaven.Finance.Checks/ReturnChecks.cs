using System.ComponentModel.DataAnnotations;
using BookHaven.Web.Data;
using BookHaven.Web.Models.Catalog;
using BookHaven.Web.Models.Finance;
using BookHaven.Web.Models.Ordering;
using BookHaven.Web.Services.Finance;
using BookHaven.Web.Services.Finance.Returns;
using BookHaven.Web.Services.Integration;
using BookHaven.Web.Services.Ordering;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace BookHaven.Finance.Checks;

public static class ReturnChecks
{
    private static readonly byte[] ValidJpegBytes = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00, 0x01];
    private static readonly byte[] ValidPngBytes = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D];
    private static readonly byte[] FakeExeBytes = [0x4D, 0x5A, 0x90, 0x00, 0x03, 0x00, 0x00, 0x00, 0x04, 0x00, 0x00, 0x00];

    public static async Task<int> RunAsync()
    {
        var checks = 0;
        void Check(bool ok, string message) { if (!ok) throw new Exception("FAIL [Returns]: " + message); checks++; }
        async Task Reject<TException>(Func<Task> action, string message) where TException : Exception
        {
            try { await action(); }
            catch (TException) { checks++; return; }
            throw new Exception("FAIL [Returns] (expected rejection): " + message);
        }

        var tempDir = Path.Combine(Path.GetTempPath(), "bookhaven-return-checks-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        try
        {
            using var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var dbOptions = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(connection).Options;
            await using (var setup = new ApplicationDbContext(dbOptions))
                await setup.Database.EnsureCreatedAsync();

            var t0 = new DateTime(2026, 11, 20, 3, 0, 0, DateTimeKind.Utc);
            var clock = new MutableClock(t0);
            var notifications = new SpyNotificationService();
            var orderingOpts = Options.Create(new OrderingOptions { ReturnWindow = TimeSpan.FromDays(7) });
            var evidenceOpts = Options.Create(new ReturnEvidenceOptions { StorageRoot = tempDir, MaxFileSizeBytes = 1024 * 1024, MaxFilesPerRequest = 5 });
            var store = new ReturnEvidenceStore(new StubWebHostEnvironment(tempDir), evidenceOpts);

            int physicalOrderId, expiredOrderId, ebookOrderId, ebookValidOrderId, shippingOrderId;
            await using (var db = new ApplicationDbContext(dbOptions))
            {
                foreach (var id in new[] { "r-buyer1", "r-buyer2", "r-seller1", "r-admin1" })
                    db.Users.Add(new IdentityUser { Id = id, UserName = id, Email = id + "@test.local" });

                var cat = new BookHaven.Web.Models.Category { Name = "Văn học" };
                db.Categories.Add(cat);
                await db.SaveChangesAsync();

                var prod = new Product { SellerId = "r-seller1", CategoryId = cat.Id, Title = "Sách mẫu đổi trả" };
                db.Products.Add(prod);
                await db.SaveChangesAsync();

                var physicalSku = new Sku { ProductId = prod.Id, Name = "Bìa mềm", Format = BookFormat.Physical, Price = 100_000, Stock = 10 };
                var ebookSku = new Sku { ProductId = prod.Id, Name = "Ebook PDF", Format = BookFormat.Ebook, Price = 50_000, Stock = null };
                db.Skus.AddRange(physicalSku, ebookSku);
                await db.SaveChangesAsync();

                var group = new OrderGroup
                {
                    Code = "RET-GRP-1", BuyerId = "r-buyer1", PaymentMethod = PaymentMethod.VnPay,
                    RecipientName = "Trần B", Phone = "0909000111", Address = "TP.HCM",
                    ItemsTotal = 500_000, ShippingTotal = 90_000, GrandTotal = 590_000, CreatedAt = t0, PaidAt = t0
                };
                db.OrderGroups.Add(group);
                await db.SaveChangesAsync();

                Order MakeOrder(string code, OrderStatus status, bool ebook, DateTime? deliveredAt) => new()
                {
                    Code = code, OrderGroupId = group.Id, SellerId = "r-seller1", Status = status,
                    IsEbookOnly = ebook, ItemsTotal = ebook ? 50_000 : 100_000, ShippingFee = ebook ? 0 : 30_000,
                    Total = ebook ? 50_000 : 130_000, CommissionAmount = ebook ? 4_000 : 8_000,
                    PaymentFeeRate = 2m, PaymentFeeAmount = ebook ? 1_000 : 2_000,
                    SellerIncome = ebook ? 45_000 : 90_000, CreatedAt = t0, PaidAt = t0,
                    DeliveredAt = deliveredAt, Version = 1,
                    Items =
                    [
                        new OrderItem
                        {
                            SkuId = ebook ? ebookSku.Id : physicalSku.Id, ProductId = prod.Id, CategoryId = cat.Id,
                            Title = prod.Title, SkuName = ebook ? "Ebook PDF" : "Bìa mềm",
                            Format = ebook ? BookFormat.Ebook : BookFormat.Physical,
                            UnitPrice = ebook ? 50_000 : 100_000, Quantity = 1, LineTotal = ebook ? 50_000 : 100_000
                        }
                    ]
                };

                var o1 = MakeOrder("RET-PHY-1", OrderStatus.Delivered, false, t0);
                var o2 = MakeOrder("RET-EXP-2", OrderStatus.Delivered, false, t0.AddDays(-8));
                var o3 = MakeOrder("RET-EBK-3", OrderStatus.Delivered, true, t0);
                var o4 = MakeOrder("RET-EBK-4", OrderStatus.Delivered, true, t0);
                var o5 = MakeOrder("RET-SHP-5", OrderStatus.Shipping, false, null);
                db.Orders.AddRange(o1, o2, o3, o4, o5);
                await db.SaveChangesAsync();
                (physicalOrderId, expiredOrderId, ebookOrderId, ebookValidOrderId, shippingOrderId) = (o1.Id, o2.Id, o3.Id, o4.Id, o5.Id);
            }

            EvidenceUpload ValidJpeg(string name = "proof.jpg") =>
                new(name, "image/jpeg", ValidJpegBytes.Length, () => new MemoryStream(ValidJpegBytes));
            EvidenceUpload ValidPng(string name = "screen.png") =>
                new(name, "image/png", ValidPngBytes.Length, () => new MemoryStream(ValidPngBytes));

            // 1. Hết hạn đổi trả (BR-06) -> bị chặn
            await using (var db = new ApplicationDbContext(dbOptions))
            {
                var svc = new ReturnService(db, store, notifications, orderingOpts, clock, NullLogger<ReturnService>.Instance);
                await Reject<ValidationException>(
                    () => svc.CreateRequestAsync(expiredOrderId, "r-buyer1", ReturnReasonCategory.Damaged, "Rách bìa", [ValidJpeg()]),
                    "Expired order beyond ReturnWindow cannot submit return (BR-06)");
            }

            // 2. Đơn chưa giao -> bị chặn; người mua khác -> bị chặn
            await using (var db = new ApplicationDbContext(dbOptions))
            {
                var svc = new ReturnService(db, store, notifications, orderingOpts, clock, NullLogger<ReturnService>.Instance);
                await Reject<ValidationException>(
                    () => svc.CreateRequestAsync(shippingOrderId, "r-buyer1", ReturnReasonCategory.Damaged, "Chưa giao", [ValidJpeg()]),
                    "Order not in Delivered status cannot request return");
                await Reject<ValidationException>(
                    () => svc.CreateRequestAsync(physicalOrderId, "r-buyer2", ReturnReasonCategory.Damaged, "Không phải chủ đơn", [ValidJpeg()]),
                    "Other buyer cannot request return for someone else's order");
            }

            // 3. Ebook đổi ý / sai loại lý do (BR-17) -> bị chặn
            await using (var db = new ApplicationDbContext(dbOptions))
            {
                var svc = new ReturnService(db, store, notifications, orderingOpts, clock, NullLogger<ReturnService>.Instance);
                await Reject<ValidationException>(
                    () => svc.CreateRequestAsync(ebookOrderId, "r-buyer1", ReturnReasonCategory.Other, "Tôi đổi ý không muốn đọc nữa", [ValidPng()]),
                    "Ebook change-of-mind / Other category is blocked (BR-17)");
                await Reject<ValidationException>(
                    () => svc.CreateRequestAsync(ebookOrderId, "r-buyer1", ReturnReasonCategory.Damaged, "Sách hỏng", [ValidPng()]),
                    "Ebook physical-only reason category is blocked (BR-17)");
            }

            // 4. Ảnh bằng chứng không hợp lệ (tệp giả mạo, quá dung lượng, sai đuôi) -> bị chặn
            await using (var db = new ApplicationDbContext(dbOptions))
            {
                var svc = new ReturnService(db, store, notifications, orderingOpts, clock, NullLogger<ReturnService>.Instance);
                var fakeJpg = new EvidenceUpload("malware.jpg", "image/jpeg", FakeExeBytes.Length, () => new MemoryStream(FakeExeBytes));
                await Reject<ValidationException>(
                    () => svc.CreateRequestAsync(physicalOrderId, "r-buyer1", ReturnReasonCategory.Damaged, "Rách bìa", [fakeJpg]),
                    "Fake JPEG magic bytes rejected");
                var tooBig = new EvidenceUpload("huge.jpg", "image/jpeg", 2 * 1024 * 1024, () => new MemoryStream(ValidJpegBytes));
                await Reject<ValidationException>(
                    () => svc.CreateRequestAsync(physicalOrderId, "r-buyer1", ReturnReasonCategory.Damaged, "Rách bìa", [tooBig]),
                    "Oversized evidence image rejected");
            }

            // 5. BUY-11 thành công cho sách giấy: tạo ReturnRequest, đơn chuyển ReturnRequested, lưu ảnh ngẫu nhiên, phân quyền xem ảnh
            ReturnRequest createdPhysical;
            await using (var db = new ApplicationDbContext(dbOptions))
            {
                var svc = new ReturnService(db, store, notifications, orderingOpts, clock, NullLogger<ReturnService>.Instance);
                createdPhysical = await svc.CreateRequestAsync(physicalOrderId, "r-buyer1", ReturnReasonCategory.Damaged, "Sách bị rách gáy", [ValidJpeg("my-photo.jpg")]);
                Check(createdPhysical.Status == ReturnRequestStatus.PendingSeller && !createdPhysical.IsEbookComplaint && createdPhysical.RefundAmount == 130_000,
                    "Physical return request created with PendingSeller and RefundAmount = Order.Total");

                var order = await db.Orders.Include(x => x.Events).SingleAsync(x => x.Id == physicalOrderId);
                Check(order.Status == OrderStatus.ReturnRequested && order.Events.Any(e => e.ToStatus == OrderStatus.ReturnRequested),
                    "Order transitions Delivered -> ReturnRequested via OrderStateMachine");

                var paths = ReturnFormat.ParseEvidencePaths(createdPhysical.EvidenceImagePaths);
                Check(paths.Count == 1 && paths[0] != "my-photo.jpg" && paths[0].EndsWith(".jpg"),
                    "Evidence filename is randomized");
                var opened = store.OpenRead(paths[0]);
                Check(opened is not null && opened.Value.ContentType == "image/jpeg", "Evidence file can be read back from private store");
                opened?.Stream.Dispose();

                Check(svc.CanViewEvidence(createdPhysical, "r-buyer1", false)
                      && svc.CanViewEvidence(createdPhysical, "r-seller1", false)
                      && svc.CanViewEvidence(createdPhysical, "r-admin1", true)
                      && !svc.CanViewEvidence(createdPhysical, "r-buyer2", false),
                    "Evidence access restricted to buyer, seller of order, and Admin");
            }

            // 6. Không cho gửi trùng yêu cầu trên cùng 1 đơn
            await using (var db = new ApplicationDbContext(dbOptions))
            {
                var svc = new ReturnService(db, store, notifications, orderingOpts, clock, NullLogger<ReturnService>.Instance);
                await Reject<ValidationException>(
                    () => svc.CreateRequestAsync(physicalOrderId, "r-buyer1", ReturnReasonCategory.WrongItem, "Gửi lại", [ValidJpeg()]),
                    "Duplicate return request on same order is blocked");
            }

            // 7. Khiếu nại ebook hợp lệ (EbookCorruptFile trong 7 ngày) -> thành công
            await using (var db = new ApplicationDbContext(dbOptions))
            {
                var svc = new ReturnService(db, store, notifications, orderingOpts, clock, NullLogger<ReturnService>.Instance);
                var createdEbook = await svc.CreateRequestAsync(ebookValidOrderId, "r-buyer1", ReturnReasonCategory.EbookCorruptFile, "File PDF bị lỗi font không mở được", [ValidPng()]);
                Check(createdEbook.IsEbookComplaint && createdEbook.Status == ReturnRequestStatus.PendingSeller && createdEbook.RefundAmount == 50_000,
                    "Valid ebook complaint within 7 days succeeds (BR-17)");
            }

            Console.WriteLine($"PASS: {checks} return/dispute checks.");
            return checks;
        }
        finally
        {
            if (Directory.Exists(tempDir))
                try { Directory.Delete(tempDir, true); } catch { }
        }
    }

    private sealed class MutableClock(DateTime utcNow) : TimeProvider
    {
        public DateTime Now { get; set; } = utcNow;
        public override DateTimeOffset GetUtcNow() => new(Now, TimeSpan.Zero);
    }

    private sealed class SpyNotificationService : INotificationService
    {
        public List<int> StatusChangedOrders { get; } = [];
        public Task OrderPlacedAsync(int orderGroupId, CancellationToken ct = default) => Task.CompletedTask;
        public Task OrderStatusChangedAsync(int orderId, CancellationToken ct = default)
        {
            StatusChangedOrders.Add(orderId);
            return Task.CompletedTask;
        }
    }

    private sealed class StubWebHostEnvironment(string root) : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "BookHaven.Web";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string WebRootPath { get; set; } = "";
        public string EnvironmentName { get; set; } = "Development";
        public string ContentRootPath { get; set; } = root;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
