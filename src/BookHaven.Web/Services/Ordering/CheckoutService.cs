using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using BookHaven.Web.Data;
using BookHaven.Web.Models.Catalog;
using BookHaven.Web.Models.Ordering;
using BookHaven.Web.Services.Integration;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Services.Ordering;

public class CheckoutForm
{
    [Required(ErrorMessage = "Nhập tên người nhận."), StringLength(100)]
    [Display(Name = "Người nhận")]
    public string RecipientName { get; set; } = "";

    [Required(ErrorMessage = "Nhập số điện thoại."), RegularExpression(@"^(0|\+84)\d{9,10}$", ErrorMessage = "Số điện thoại không hợp lệ.")]
    [Display(Name = "Số điện thoại")]
    public string Phone { get; set; } = "";

    [Required(ErrorMessage = "Nhập địa chỉ nhận hàng."), StringLength(300)]
    [Display(Name = "Địa chỉ nhận hàng")]
    public string Address { get; set; } = "";

    [StringLength(500), Display(Name = "Ghi chú")]
    public string? Note { get; set; }

    [Display(Name = "Phương thức thanh toán")]
    public PaymentMethod PaymentMethod { get; set; } = PaymentMethod.Cod;
}

/// <summary>Một đơn con dự kiến: mỗi shop một đơn, sách giấy và ebook của cùng shop tách riêng (mục 5.5).</summary>
public record PlannedOrder(string SellerId, string SellerName, bool IsEbook, IReadOnlyList<CartLine> Lines, long ShippingFee)
{
    public long ItemsTotal => Lines.Sum(x => x.LineTotal);
    public long Total => ItemsTotal + ShippingFee;
}

public record CheckoutQuote(CartView Cart, IReadOnlyList<PlannedOrder> Orders)
{
    public long ItemsTotal => Orders.Sum(x => x.ItemsTotal);
    public long ShippingTotal => Orders.Sum(x => x.ShippingFee);
    public long GrandTotal => ItemsTotal + ShippingTotal;
}

public record CheckoutResult(OrderGroup Group, Payment? Payment);

public class CheckoutService(ApplicationDbContext db, CartService cart, IFeeService fees, IShippingService shipping,
    INotificationService notifications, TimeProvider clock, ILogger<CheckoutService> logger)
{
    public async Task<CheckoutQuote> QuoteAsync(string buyerId, CancellationToken ct = default)
    {
        var view = await cart.GetAsync(buyerId, ct);
        var planned = view.Shops
            .SelectMany(shop => shop.Selected.GroupBy(l => l.Format == BookFormat.Ebook).OrderBy(g => g.Key)
                .Select(g => new PlannedOrder(shop.SellerId, shop.SellerName, g.Key, g.ToList(), shipping.QuoteFee(shop.SellerId, !g.Key))))
            .ToList();
        return new CheckoutQuote(view, planned);
    }

    /// <summary>
    /// Đặt hàng các món đang chọn trong giỏ: một đơn tổng (một lần thanh toán), nhiều đơn con.
    /// Trừ tồn kho ngay khi tạo đơn (BR-04) bằng UPDATE có điều kiện "Stock >= n" trong cùng transaction,
    /// nên hai người mua cuốn cuối cùng cùng lúc thì chỉ một người thành công (BR-05).
    /// </summary>
    public async Task<CheckoutResult> PlaceOrderAsync(string buyerId, CheckoutForm form, CancellationToken ct = default)
    {
        Validator.ValidateObject(form, new ValidationContext(form), validateAllProperties: true);
        var lines = await db.CartItems.Include(x => x.Sku).ThenInclude(x => x.Product)
            .Where(x => x.BuyerId == buyerId && x.IsSelected).OrderBy(x => x.Id).ToListAsync(ct);
        if (lines.Count == 0) throw new ValidationException("Chưa chọn sản phẩm nào để thanh toán.");
        foreach (var line in lines)
        {
            // ADM-02: sách chưa duyệt hoặc bị gỡ sau khi đã vào giỏ cũng không đặt được.
            if (!line.Sku.Product.IsVisible()) throw new ValidationException($"\"{line.Sku.Product.Title}\" đã ngừng bán. Bỏ chọn hoặc xóa khỏi giỏ để tiếp tục.");
            if (line.Sku.Product.SellerId == buyerId) throw new ValidationException("Không thể mua sản phẩm của chính shop mình.");
            if (line.Quantity <= 0 || (line.Sku.Format == BookFormat.Ebook && line.Quantity != 1))
                throw new ValidationException($"Số lượng của \"{line.Sku.Product.Title}\" không hợp lệ.");
        }
        if (await cart.FindOwnedEbookAsync(buyerId, lines.Select(x => x.SkuId).ToList(), ct) is string owned)
            throw new ValidationException($"Bạn đã có ebook \"{owned}\" trong Tủ sách. Bỏ chọn hoặc xóa khỏi giỏ để tiếp tục.");
        // BR-16: ebook chỉ bán qua thanh toán online.
        if (form.PaymentMethod == PaymentMethod.Cod && lines.Any(x => x.Sku.Format == BookFormat.Ebook))
            throw new ValidationException("Đơn có ebook: chỉ thanh toán online qua VNPay.");
        // SEL-11: ebook phải có tệp PDF hợp lệ mới đặt hàng được.
        var ebookSkuIds = lines.Where(x => x.Sku.Format == BookFormat.Ebook).Select(x => x.SkuId).Distinct().ToList();
        if (ebookSkuIds.Count > 0)
        {
            var availableEbooks = await db.EbookFiles.AsNoTracking()
                .Where(f => ebookSkuIds.Contains(f.SkuId))
                .Select(f => f.SkuId)
                .ToHashSetAsync(ct);
            var missing = lines.FirstOrDefault(x => x.Sku.Format == BookFormat.Ebook && !availableEbooks.Contains(x.SkuId));
            if (missing is not null)
                throw new ValidationException($"Ebook \"{missing.Sku.Product.Title}\" ({missing.Sku.Name}) chưa có tệp phát hành nên không thể đặt hàng.");
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var schedule = await fees.GetScheduleAsync(now, ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        foreach (var line in lines.Where(x => x.Sku.Format == BookFormat.Physical && x.Sku.Stock is not null))
        {
            var skuId = line.SkuId;
            var quantity = line.Quantity;
            var updated = await db.Skus
                .Where(x => x.Id == skuId && x.Stock != null && x.Stock >= quantity)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.Stock, x => x.Stock - quantity), ct);
            if (updated == 0)
                throw new ValidationException($"\"{line.Sku.Product.Title}\" ({line.Sku.Name}) không đủ hàng. Cập nhật giỏ hàng rồi thử lại.");
        }

        var group = new OrderGroup
        {
            Code = NewCode(now),
            BuyerId = buyerId,
            PaymentMethod = form.PaymentMethod,
            RecipientName = form.RecipientName.Trim(),
            Phone = form.Phone.Trim(),
            Address = form.Address.Trim(),
            Note = string.IsNullOrWhiteSpace(form.Note) ? null : form.Note.Trim(),
            CreatedAt = now
        };
        var initialStatus = form.PaymentMethod == PaymentMethod.VnPay ? OrderStatus.AwaitingPayment : OrderStatus.AwaitingConfirmation;
        var index = 0;
        var subOrders = lines.GroupBy(x => (x.Sku.Product.SellerId, IsEbook: x.Sku.Format == BookFormat.Ebook))
            .OrderBy(g => lines.IndexOf(g.First())).ThenBy(g => g.Key.IsEbook);
        foreach (var sub in subOrders)
        {
            var order = new Order
            {
                Code = $"{group.Code}-{++index}",
                SellerId = sub.Key.SellerId,
                Status = initialStatus,
                IsEbookOnly = sub.Key.IsEbook,
                CreatedAt = now,
                PaymentFeeRate = schedule.PaymentFeePercent,
                FeeVersionId = schedule.VersionId,
                Version = 1
            };
            foreach (var line in sub)
            {
                // BR-09: hoa hồng tính trên giá trị hàng, không tính trên phí ship.
                var rate = schedule.CommissionPercentFor(line.Sku.Product.CategoryId);
                var lineTotal = line.Sku.Price * line.Quantity;
                order.Items.Add(new OrderItem
                {
                    SkuId = line.SkuId,
                    ProductId = line.Sku.ProductId,
                    CategoryId = line.Sku.Product.CategoryId,
                    Title = line.Sku.Product.Title,
                    SkuName = line.Sku.Name,
                    Format = line.Sku.Format,
                    UnitPrice = line.Sku.Price,
                    Quantity = line.Quantity,
                    LineTotal = lineTotal,
                    CommissionRate = rate,
                    CommissionAmount = FeeCalculator.Percent(lineTotal, rate)
                });
            }
            order.ItemsTotal = order.Items.Sum(x => x.LineTotal);
            order.ShippingFee = shipping.QuoteFee(sub.Key.SellerId, !sub.Key.IsEbook);
            order.Total = order.ItemsTotal + order.ShippingFee;
            order.CommissionAmount = order.Items.Sum(x => x.CommissionAmount);
            // Phí thanh toán: % trên giá trị đơn (hàng + ship), áp cho cả COD (mục 4).
            // Đơn giá trị rất nhỏ: phí không vượt phần còn lại sau hoa hồng, để thu nhập người bán không âm.
            order.PaymentFeeAmount = Math.Min(FeeCalculator.Percent(order.Total, schedule.PaymentFeePercent), order.ItemsTotal - order.CommissionAmount);
            order.SellerIncome = FeeCalculator.SellerIncome(order.ItemsTotal, order.CommissionAmount, order.PaymentFeeAmount);
            order.Events.Add(new OrderEvent { ToStatus = initialStatus, Actor = OrderActor.Buyer, ActorId = buyerId, Note = "Đặt hàng", At = now });
            group.Orders.Add(order);
        }
        group.ItemsTotal = group.Orders.Sum(x => x.ItemsTotal);
        group.ShippingTotal = group.Orders.Sum(x => x.ShippingFee);
        group.GrandTotal = group.ItemsTotal + group.ShippingTotal;

        Payment? payment = null;
        if (form.PaymentMethod == PaymentMethod.VnPay)
        {
            payment = new Payment { Method = PaymentMethod.VnPay, TxnRef = $"{group.Code}P1", Amount = group.GrandTotal, Status = PaymentStatus.Pending, CreatedAt = now };
            group.Payments.Add(payment);
        }
        db.OrderGroups.Add(group);
        db.CartItems.RemoveRange(lines);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        logger.LogInformation("Order group {Code} placed by {BuyerId}: {Count} orders, {Total} VND, {Method}",
            group.Code, buyerId, group.Orders.Count, group.GrandTotal, group.PaymentMethod);

        if (form.PaymentMethod == PaymentMethod.Cod)
            await SafeNotifyAsync(() => notifications.OrderPlacedAsync(group.Id, ct));
        return new CheckoutResult(group, payment);
    }

    private async Task SafeNotifyAsync(Func<Task> action)
    {
        try { await action(); }
        catch (Exception ex) { logger.LogError(ex, "Gửi thông báo đặt hàng thất bại"); }
    }

    private static string NewCode(DateTime now) => $"BH{now:yyMMdd}{RandomNumberGenerator.GetInt32(0, 1_000_000):D6}";
}
