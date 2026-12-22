using System.ComponentModel.DataAnnotations;
using BookHaven.Web.Data;
using BookHaven.Web.Models.Accounts;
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
            var ebooks = new SpyEbookLicenseService();
            var orderingOpts = Options.Create(new OrderingOptions { ReturnWindow = TimeSpan.FromDays(7) });
            var evidenceOpts = Options.Create(new ReturnEvidenceOptions { StorageRoot = tempDir, MaxFileSizeBytes = 1024 * 1024, MaxFilesPerRequest = 5 });
            var store = new ReturnEvidenceStore(new StubWebHostEnvironment(tempDir), evidenceOpts);

            ReturnService MakeService(ApplicationDbContext db) =>
                new(db, store, new WalletService(db, clock), ebooks, notifications, orderingOpts, clock, NullLogger<ReturnService>.Instance);

            int physicalSkuId;
            int physicalOrderId, expiredOrderId, ebookOrderId, ebookValidOrderId, shippingOrderId, rejectOrderId, buyerWinOrderId;
            await using (var db = new ApplicationDbContext(dbOptions))
            {
                foreach (var id in new[] { "r-buyer1", "r-buyer2", "r-seller1", "r-seller2", "r-admin1" })
                    db.Users.Add(new ApplicationUser { Id = id, UserName = id, Email = id + "@test.local" });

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
                physicalSkuId = physicalSku.Id;

                var group = new OrderGroup
                {
                    Code = "RET-GRP-1", BuyerId = "r-buyer1", PaymentMethod = PaymentMethod.VnPay,
                    RecipientName = "Trần B", Phone = "0909000111", Address = "TP.HCM",
                    ItemsTotal = 600_000, ShippingTotal = 120_000, GrandTotal = 720_000, CreatedAt = t0, PaidAt = t0
                };
                db.OrderGroups.Add(group);
                await db.SaveChangesAsync();

                Order MakeOrder(string code, OrderStatus status, bool ebook, DateTime? deliveredAt, int qty = 1) => new()
                {
                    Code = code, OrderGroupId = group.Id, SellerId = "r-seller1", Status = status,
                    IsEbookOnly = ebook, ItemsTotal = (ebook ? 50_000 : 100_000) * qty, ShippingFee = ebook ? 0 : 30_000,
                    Total = (ebook ? 50_000 : 100_000) * qty + (ebook ? 0 : 30_000),
                    CommissionAmount = (ebook ? 4_000 : 8_000) * qty,
                    PaymentFeeRate = 2m, PaymentFeeAmount = (ebook ? 1_000 : 2_000) * qty,
                    SellerIncome = (ebook ? 45_000 : 90_000) * qty, CreatedAt = t0, PaidAt = t0,
                    DeliveredAt = deliveredAt, Version = 1,
                    Items =
                    [
                        new OrderItem
                        {
                            SkuId = ebook ? ebookSku.Id : physicalSku.Id, ProductId = prod.Id, CategoryId = cat.Id,
                            Title = prod.Title, SkuName = ebook ? "Ebook PDF" : "Bìa mềm",
                            Format = ebook ? BookFormat.Ebook : BookFormat.Physical,
                            UnitPrice = ebook ? 50_000 : 100_000, Quantity = qty, LineTotal = (ebook ? 50_000 : 100_000) * qty
                        }
                    ]
                };

                var o1 = MakeOrder("RET-PHY-1", OrderStatus.Delivered, false, t0, qty: 2);
                var o2 = MakeOrder("RET-EXP-2", OrderStatus.Delivered, false, t0.AddDays(-8));
                var o3 = MakeOrder("RET-EBK-3", OrderStatus.Delivered, true, t0);
                var o4 = MakeOrder("RET-EBK-4", OrderStatus.Delivered, true, t0);
                var o5 = MakeOrder("RET-SHP-5", OrderStatus.Shipping, false, null);
                var o6 = MakeOrder("RET-REJ-6", OrderStatus.Delivered, false, t0);
                var o7 = MakeOrder("RET-ADM-7", OrderStatus.Delivered, false, t0);
                db.Orders.AddRange(o1, o2, o3, o4, o5, o6, o7);
                await db.SaveChangesAsync();
                (physicalOrderId, expiredOrderId, ebookOrderId, ebookValidOrderId, shippingOrderId, rejectOrderId, buyerWinOrderId) =
                    (o1.Id, o2.Id, o3.Id, o4.Id, o5.Id, o6.Id, o7.Id);
            }

            EvidenceUpload ValidJpeg(string name = "proof.jpg") =>
                new(name, "image/jpeg", ValidJpegBytes.Length, () => new MemoryStream(ValidJpegBytes));
            EvidenceUpload ValidPng(string name = "screen.png") =>
                new(name, "image/png", ValidPngBytes.Length, () => new MemoryStream(ValidPngBytes));

            // ---------- BUY-11 Checks ----------
            // 1. Hết hạn đổi trả (BR-06) -> bị chặn
            await using (var db = new ApplicationDbContext(dbOptions))
            {
                var svc = MakeService(db);
                await Reject<ValidationException>(
                    () => svc.CreateRequestAsync(expiredOrderId, "r-buyer1", ReturnReasonCategory.Damaged, "Rách bìa", [ValidJpeg()]),
                    "Expired order beyond ReturnWindow cannot submit return (BR-06)");
            }

            // 2. Đơn chưa giao & sai chủ đơn -> bị chặn
            await using (var db = new ApplicationDbContext(dbOptions))
            {
                var svc = MakeService(db);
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
                var svc = MakeService(db);
                await Reject<ValidationException>(
                    () => svc.CreateRequestAsync(ebookOrderId, "r-buyer1", ReturnReasonCategory.Other, "Tôi đổi ý không muốn đọc nữa", [ValidPng()]),
                    "Ebook change-of-mind / Other category is blocked (BR-17)");
                await Reject<ValidationException>(
                    () => svc.CreateRequestAsync(ebookOrderId, "r-buyer1", ReturnReasonCategory.Damaged, "Sách hỏng", [ValidPng()]),
                    "Ebook physical-only reason category is blocked (BR-17)");
            }

            // 4. Ảnh bằng chứng giả mạo / quá dung lượng -> bị chặn
            await using (var db = new ApplicationDbContext(dbOptions))
            {
                var svc = MakeService(db);
                var fakeJpg = new EvidenceUpload("malware.jpg", "image/jpeg", FakeExeBytes.Length, () => new MemoryStream(FakeExeBytes));
                await Reject<ValidationException>(
                    () => svc.CreateRequestAsync(physicalOrderId, "r-buyer1", ReturnReasonCategory.Damaged, "Rách bìa", [fakeJpg]),
                    "Fake JPEG magic bytes rejected");
                var tooBig = new EvidenceUpload("huge.jpg", "image/jpeg", 2 * 1024 * 1024, () => new MemoryStream(ValidJpegBytes));
                await Reject<ValidationException>(
                    () => svc.CreateRequestAsync(physicalOrderId, "r-buyer1", ReturnReasonCategory.Damaged, "Rách bìa", [tooBig]),
                    "Oversized evidence image rejected");
            }

            // 5. BUY-11 thành công cho sách giấy
            ReturnRequest physicalReq;
            await using (var db = new ApplicationDbContext(dbOptions))
            {
                var svc = MakeService(db);
                physicalReq = await svc.CreateRequestAsync(physicalOrderId, "r-buyer1", ReturnReasonCategory.Damaged, "Sách bị rách gáy", [ValidJpeg("my-photo.jpg")]);
                Check(physicalReq.Status == ReturnRequestStatus.PendingSeller && !physicalReq.IsEbookComplaint && physicalReq.RefundAmount == 230_000,
                    "Physical return request created with PendingSeller and RefundAmount = Order.Total");

                var order = await db.Orders.Include(x => x.Events).SingleAsync(x => x.Id == physicalOrderId);
                Check(order.Status == OrderStatus.ReturnRequested && order.Events.Any(e => e.ToStatus == OrderStatus.ReturnRequested),
                    "Order transitions Delivered -> ReturnRequested via OrderStateMachine");

                var paths = ReturnFormat.ParseEvidencePaths(physicalReq.EvidenceImagePaths);
                Check(paths.Count == 1 && paths[0] != "my-photo.jpg" && paths[0].EndsWith(".jpg"),
                    "Evidence filename is randomized");
                var opened = store.OpenRead(paths[0]);
                Check(opened is not null && opened.Value.ContentType == "image/jpeg", "Evidence file readable from private store");
                opened?.Stream.Dispose();

                Check(svc.CanViewEvidence(physicalReq, "r-buyer1", false)
                      && svc.CanViewEvidence(physicalReq, "r-seller1", false)
                      && svc.CanViewEvidence(physicalReq, "r-admin1", true)
                      && !svc.CanViewEvidence(physicalReq, "r-buyer2", false),
                    "Evidence access restricted to buyer, seller of order, and Admin");
            }

            // 6. Không cho gửi trùng yêu cầu trên cùng 1 đơn
            await using (var db = new ApplicationDbContext(dbOptions))
            {
                var svc = MakeService(db);
                await Reject<ValidationException>(
                    () => svc.CreateRequestAsync(physicalOrderId, "r-buyer1", ReturnReasonCategory.WrongItem, "Gửi lại", [ValidJpeg()]),
                    "Duplicate return request on same order is blocked");
            }

            // 7. Khiếu nại ebook hợp lệ (BR-17)
            ReturnRequest ebookReq;
            await using (var db = new ApplicationDbContext(dbOptions))
            {
                var svc = MakeService(db);
                ebookReq = await svc.CreateRequestAsync(ebookValidOrderId, "r-buyer1", ReturnReasonCategory.EbookCorruptFile, "File PDF bị lỗi font", [ValidPng()]);
                Check(ebookReq.IsEbookComplaint && ebookReq.Status == ReturnRequestStatus.PendingSeller && ebookReq.RefundAmount == 50_000,
                    "Valid ebook complaint within 7 days succeeds (BR-17)");
            }

            // ---------- SEL-05 Checks ----------
            // 8. Seller khác không được xử lý đơn của shop khác
            await using (var db = new ApplicationDbContext(dbOptions))
            {
                var svc = MakeService(db);
                await Reject<ValidationException>(
                    () => svc.SellerApproveAsync(physicalReq.Id, "r-seller2"),
                    "Other seller cannot approve another shop's return request");
                await Reject<ValidationException>(
                    () => svc.SellerRejectAsync(physicalReq.Id, "r-seller2", "Không đồng ý"),
                    "Other seller cannot reject another shop's return request");
            }

            // 9. Seller đồng ý sách giấy -> Refunded + trả tồn kho (+2) + ghi ledger Refund 1 lần + không hoàn 2 lần
            await using (var db = new ApplicationDbContext(dbOptions))
            {
                var svc = MakeService(db);
                var approved = await svc.SellerApproveAsync(physicalReq.Id, "r-seller1", "Đồng ý hoàn tiền", physicalReq.Version);
                Check(approved.Status == ReturnRequestStatus.ApprovedRefund && approved.SellerRespondedAt is not null,
                    "SellerApproveAsync updates ReturnRequest to ApprovedRefund");

                var order = await db.Orders.SingleAsync(x => x.Id == physicalOrderId);
                Check(order.Status == OrderStatus.Refunded && order.RefundStatus == RefundStatus.Done && order.RefundAmount == 230_000,
                    "Order transitions to Refunded with RefundStatus.Done");

                var sku = await db.Skus.AsNoTracking().SingleAsync(x => x.Id == physicalSkuId);
                Check(sku.Stock == 12, "Physical SKU stock restocked by +2 (BR-04: 10 -> 12)");

                var refundEntries = await db.LedgerEntries.Where(x => x.OrderId == physicalOrderId && x.Type == LedgerEntryType.Refund).ToListAsync();
                Check(refundEntries.Count == 1, "Refund ledger entry written once via IWalletService");

                // Không hoàn tiền 2 lần
                await Reject<ValidationException>(
                    () => svc.SellerApproveAsync(physicalReq.Id, "r-seller1"),
                    "Cannot approve/refund the same return request twice");
                var skuAfter = await db.Skus.AsNoTracking().SingleAsync(x => x.Id == physicalSkuId);
                Check(skuAfter.Stock == 12, "Stock is not restocked twice on repeated approve attempt");
            }

            // 10. Seller đồng ý khiếu nại ebook -> Refunded + gọi IEbookLicenseService.RevokeForOrderAsync (BR-17)
            await using (var db = new ApplicationDbContext(dbOptions))
            {
                var svc = MakeService(db);
                var approvedEbook = await svc.SellerApproveAsync(ebookReq.Id, "r-seller1", "Xác nhận tệp lỗi");
                Check(approvedEbook.Status == ReturnRequestStatus.ApprovedRefund, "Ebook complaint approved by seller");
                Check(ebooks.RevokedOrders.Contains(ebookValidOrderId), "IEbookLicenseService.RevokeForOrderAsync called for ebook refund (BR-17)");
            }

            // 11. Seller từ chối: bắt buộc lý do; thành công -> SellerRejected, đơn giữ ReturnRequested
            await using (var db = new ApplicationDbContext(dbOptions))
            {
                var svc = MakeService(db);
                var rejReq = await svc.CreateRequestAsync(rejectOrderId, "r-buyer1", ReturnReasonCategory.WrongItem, "Nghi sai bản in", [ValidJpeg()]);
                await Reject<ValidationException>(
                    () => svc.SellerRejectAsync(rejReq.Id, "r-seller1", "   "),
                    "Seller reject requires non-empty reason");

                var rejected = await svc.SellerRejectAsync(rejReq.Id, "r-seller1", "Đã giao đúng ISBN theo đơn", rejReq.Version);
                Check(rejected.Status == ReturnRequestStatus.SellerRejected && rejected.SellerResponseNote == "Đã giao đúng ISBN theo đơn",
                    "SellerRejectAsync moves request to SellerRejected for Admin review");
                var order = await db.Orders.SingleAsync(x => x.Id == rejectOrderId);
                Check(order.Status == OrderStatus.ReturnRequested, "Order stays ReturnRequested while awaiting Admin dispute resolution");
            }

            // ---------- ADM-05 Checks ----------
            // 12. Chưa từ chối / thiếu ghi chú / sai version thì không phân xử
            int buyerWinRequestId;
            int buyerWinVersion;
            await using (var db = new ApplicationDbContext(dbOptions))
            {
                var svc = MakeService(db);
                var pending = await svc.CreateRequestAsync(buyerWinOrderId, "r-buyer1", ReturnReasonCategory.Counterfeit, "Nghi hàng in lậu", [ValidJpeg()]);
                buyerWinRequestId = pending.Id;
                await Reject<ValidationException>(
                    () => svc.AdminResolveAsync(pending.Id, "r-admin1", DisputeDecision.BuyerWins, "Chưa đủ căn cứ"),
                    "Admin cannot resolve a request still pending seller");

                var rejected = await svc.SellerRejectAsync(pending.Id, "r-seller1", "Sách có tem nhà xuất bản");
                buyerWinVersion = rejected.Version;
                await Reject<ValidationException>(
                    () => svc.AdminResolveAsync(pending.Id, "r-admin1", DisputeDecision.BuyerWins, "   ", buyerWinVersion),
                    "Admin decision note is required");
                await Reject<ValidationException>(
                    () => svc.AdminResolveAsync(pending.Id, " ", DisputeDecision.BuyerWins, "Người mua đúng", buyerWinVersion),
                    "Admin id is required");
                await Reject<ValidationException>(
                    () => svc.AdminResolveAsync(pending.Id, "r-admin1", DisputeDecision.BuyerWins, "Người mua đúng", buyerWinVersion + 9),
                    "Stale dispute version is rejected");
            }

            // 13. BuyerWins: hoàn tiền, trả tồn kho, ghi ledger Refund, không ghi có ví
            await using (var db = new ApplicationDbContext(dbOptions))
            {
                var svc = MakeService(db);
                var stockBefore = (await db.Skus.AsNoTracking().SingleAsync(x => x.Id == physicalSkuId)).Stock;
                var resolved = await svc.AdminResolveAsync(buyerWinRequestId, "r-admin1", DisputeDecision.BuyerWins,
                    "Ảnh cho thấy khác bản in trên listing", buyerWinVersion);
                Check(resolved.Status == ReturnRequestStatus.ApprovedRefund
                      && resolved.AdminDecision == DisputeDecision.BuyerWins
                      && resolved.AdminId == "r-admin1"
                      && resolved.AdminDecidedAt is not null,
                    "Admin BuyerWins marks request ApprovedRefund");

                var order = await db.Orders.SingleAsync(x => x.Id == buyerWinOrderId);
                Check(order.Status == OrderStatus.Refunded && order.RefundStatus == RefundStatus.Done && order.CompletedAt is null,
                    "BuyerWins moves order ReturnRequested -> Refunded");

                var sku = await db.Skus.AsNoTracking().SingleAsync(x => x.Id == physicalSkuId);
                Check(sku.Stock == stockBefore + 1, "BuyerWins restocks physical quantity once (BR-04)");

                var refunds = await db.LedgerEntries.CountAsync(x => x.OrderId == buyerWinOrderId && x.Type == LedgerEntryType.Refund);
                var credits = await db.LedgerEntries.CountAsync(x => x.OrderId == buyerWinOrderId && x.Type == LedgerEntryType.Revenue);
                Check(refunds == 1 && credits == 0, "BuyerWins records a refund ledger entry and does not credit the wallet");

                await Reject<ValidationException>(
                    () => svc.AdminResolveAsync(buyerWinRequestId, "r-admin1", DisputeDecision.SellerWins, "Đổi ý"),
                    "Resolved dispute cannot be decided again");
                var skuAfter = await db.Skus.AsNoTracking().SingleAsync(x => x.Id == physicalSkuId);
                Check(skuAfter.Stock == stockBefore + 1, "Repeated resolve does not restock again");
            }

            // 14. BuyerWins trên khiếu nại ebook thu hồi quyền đọc
            await using (var db = new ApplicationDbContext(dbOptions))
            {
                var svc = MakeService(db);
                var complaint = await svc.CreateRequestAsync(ebookOrderId, "r-buyer1", ReturnReasonCategory.EbookWrongContent, "Nội dung khác mô tả", [ValidPng()]);
                await svc.SellerRejectAsync(complaint.Id, "r-seller1", "File đúng với bản thảo");
                var resolved = await svc.AdminResolveAsync(complaint.Id, "r-admin1", DisputeDecision.BuyerWins, "Đối chiếu mục lục không khớp mô tả");
                Check(resolved.AdminDecision == DisputeDecision.BuyerWins && resolved.Status == ReturnRequestStatus.ApprovedRefund,
                    "Admin BuyerWins accepts ebook complaint");
                Check(ebooks.RevokedOrders.Contains(ebookOrderId), "BuyerWins revokes ebook license (BR-17)");
            }

            // 15. SellerWins: đóng yêu cầu, đơn Hoàn tất, ghi có ví đúng 1 lần, không trả tồn kho
            await using (var db = new ApplicationDbContext(dbOptions))
            {
                var svc = MakeService(db);
                var stockBefore = (await db.Skus.AsNoTracking().SingleAsync(x => x.Id == physicalSkuId)).Stock;
                var rejected = await db.ReturnRequests.SingleAsync(x => x.OrderId == rejectOrderId);
                var resolved = await svc.AdminResolveAsync(rejected.Id, "r-admin1", DisputeDecision.SellerWins,
                    "Bằng chứng giao đúng ISBN", rejected.Version);
                Check(resolved.Status == ReturnRequestStatus.AdminRejected && resolved.AdminDecision == DisputeDecision.SellerWins,
                    "Admin SellerWins closes the return request");

                var order = await db.Orders.Include(x => x.Events).SingleAsync(x => x.Id == rejectOrderId);
                Check(order.Status == OrderStatus.Completed && order.CompletedAt is not null
                      && order.Events.Any(e => e.Actor == OrderActor.Admin && e.ToStatus == OrderStatus.Completed),
                    "SellerWins moves order ReturnRequested -> Completed");

                var wallet = await db.SellerWallets.SingleAsync(x => x.SellerId == "r-seller1");
                var revenue = await db.LedgerEntries.Where(x => x.OrderId == rejectOrderId && x.Type == LedgerEntryType.Revenue).ToListAsync();
                Check(wallet.AvailableBalance == 90_000 && wallet.TotalEarned == 90_000 && revenue.Count == 1,
                    "SellerWins credits seller wallet once (BR-08)");

                var sku = await db.Skus.AsNoTracking().SingleAsync(x => x.Id == physicalSkuId);
                Check(sku.Stock == stockBefore, "SellerWins does not restock");

                await Reject<ValidationException>(
                    () => svc.AdminResolveAsync(rejected.Id, "r-admin1", DisputeDecision.BuyerWins, "Phân xử lại"),
                    "SellerWins dispute cannot be reopened into a refund");
                var walletAfter = await db.SellerWallets.AsNoTracking().SingleAsync(x => x.SellerId == "r-seller1");
                Check(walletAfter.AvailableBalance == 90_000, "Repeated SellerWins does not credit the wallet twice");
            }

            // 16. Người bán không phản hồi quá hạn (48 giờ): Admin được phân xử, đơn không bị treo
            await using (var db = new ApplicationDbContext(dbOptions))
            {
                var svc = MakeService(db);
                var silent = await db.Orders.Include(x => x.Items).SingleAsync(x => x.Id == shippingOrderId);
                silent.Status = OrderStatus.Delivered;
                silent.DeliveredAt = clock.Now;
                await db.SaveChangesAsync();
                var request = await svc.CreateRequestAsync(shippingOrderId, "r-buyer1", ReturnReasonCategory.Damaged, "Người bán im lặng", [ValidJpeg()]);
                clock.Now = clock.Now.AddHours(47);
                await Reject<ValidationException>(() => svc.AdminResolveAsync(request.Id, "r-admin1", DisputeDecision.BuyerWins, "Chưa quá hạn"),
                    "Admin cannot resolve before the seller response deadline");
                clock.Now = clock.Now.AddHours(1);
                var resolved = await svc.AdminResolveAsync(request.Id, "r-admin1", DisputeDecision.BuyerWins, "Người bán không phản hồi");
                Check(resolved.Status == ReturnRequestStatus.ApprovedRefund && resolved.SellerRespondedAt is null,
                    "Admin resolves an overdue request the seller never answered");
                Check((await db.Orders.AsNoTracking().SingleAsync(x => x.Id == shippingOrderId)).Status == OrderStatus.Refunded,
                    "Overdue dispute refunds the order");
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

    private sealed class SpyEbookLicenseService : IEbookLicenseService
    {
        public List<int> RevokedOrders { get; } = [];
        public Task GrantForOrderAsync(int orderId, CancellationToken ct = default) => Task.CompletedTask;
        public Task RevokeForOrderAsync(int orderId, CancellationToken ct = default)
        {
            RevokedOrders.Add(orderId);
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
