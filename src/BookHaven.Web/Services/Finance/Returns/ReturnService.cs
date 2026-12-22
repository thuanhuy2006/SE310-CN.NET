using System.ComponentModel.DataAnnotations;
using BookHaven.Web.Data;
using BookHaven.Web.Models.Catalog;
using BookHaven.Web.Models.Finance;
using BookHaven.Web.Models.Ordering;
using BookHaven.Web.Services.Integration;
using BookHaven.Web.Services.Ordering;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BookHaven.Web.Services.Finance.Returns;

public interface IReturnService
{
    /// <summary>BUY-11: Người mua gửi yêu cầu đổi trả (sách giấy BR-06/07) hoặc khiếu nại ebook (BR-17).</summary>
    Task<ReturnRequest> CreateRequestAsync(int orderId, string buyerId, ReturnReasonCategory reasonCategory,
        string reason, IReadOnlyList<EvidenceUpload> evidenceFiles, CancellationToken ct = default);

    /// <summary>SEL-05: Seller đồng ý yêu cầu đổi trả → hoàn tiền, cộng lại tồn kho (BR-04) hoặc thu hồi quyền ebook (BR-17).</summary>
    Task<ReturnRequest> SellerApproveAsync(int returnRequestId, string sellerId, string? note = null,
        int? expectedVersion = null, CancellationToken ct = default);

    /// <summary>SEL-05: Seller từ chối yêu cầu đổi trả kèm lý do → chuyển sang chờ Admin phân xử.</summary>
    Task<ReturnRequest> SellerRejectAsync(int returnRequestId, string sellerId, string reason,
        int? expectedVersion = null, CancellationToken ct = default);

    /// <summary>
    /// ADM-05: Admin phân xử tranh chấp khi seller đã từ chối hoặc quá hạn phản hồi (OrderingOptions.ReturnResponseTimeout).
    /// BuyerWins → hoàn tiền (BR-04/BR-17). SellerWins → đơn Hoàn tất và ghi có ví (BR-08).
    /// </summary>
    Task<ReturnRequest> AdminResolveAsync(int returnRequestId, string adminId, DisputeDecision decision, string note,
        int? expectedVersion = null, CancellationToken ct = default);

    /// <summary>Kiểm tra quyền xem ảnh bằng chứng: chỉ người mua của đơn, seller của đơn, hoặc Admin.</summary>
    bool CanViewEvidence(ReturnRequest request, string userId, bool isAdmin);
}

public class ReturnService(
    ApplicationDbContext db,
    IReturnEvidenceStore evidenceStore,
    IWalletService wallets,
    IEbookLicenseService ebooks,
    INotificationService notifications,
    IOptions<OrderingOptions> orderingOptions,
    TimeProvider clock,
    ILogger<ReturnService> logger) : IReturnService
{
    public async Task<ReturnRequest> CreateRequestAsync(int orderId, string buyerId, ReturnReasonCategory reasonCategory,
        string reason, IReadOnlyList<EvidenceUpload> evidenceFiles, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(buyerId))
            throw new ValidationException("Thiếu thông tin người mua.");

        reason = reason?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(reason))
            throw new ValidationException("Vui lòng mô tả chi tiết lý do đổi trả / khiếu nại.");
        if (reason.Length > 1000)
            throw new ValidationException("Lý do tối đa 1000 ký tự.");

        var order = await db.Orders
            .Include(x => x.Group)
            .Include(x => x.Items)
            .SingleOrDefaultAsync(x => x.Id == orderId, ct);

        if (order is null || order.Group.BuyerId != buyerId)
            throw new ValidationException("Không tìm thấy đơn hàng thuộc tài khoản của bạn.");

        if (order.Status != OrderStatus.Delivered || order.DeliveredAt is not DateTime deliveredAt)
            throw new ValidationException("Chỉ có thể gửi yêu cầu đổi trả cho đơn hàng đang ở trạng thái \"Đã giao\".");

        var now = clock.GetUtcNow().UtcDateTime;
        var deadline = deliveredAt + orderingOptions.Value.ReturnWindow;
        if (now > deadline)
            throw new ValidationException("Đơn hàng đã quá thời hạn yêu cầu đổi trả theo quy định.");

        var exists = await db.ReturnRequests.AnyAsync(x => x.OrderId == orderId, ct);
        if (exists)
            throw new ValidationException("Đơn hàng này đã có yêu cầu đổi trả trước đó.");

        ValidateReason(order.IsEbookOnly, reasonCategory);

        var savedKeys = await evidenceStore.SaveManyAsync(evidenceFiles, ct);
        var joinedPaths = string.Join(';', savedKeys);
        if (joinedPaths.Length > 2000)
        {
            evidenceStore.DeleteMany(savedKeys);
            throw new ValidationException("Danh sách đường dẫn ảnh vượt quá giới hạn cho phép.");
        }

        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct);

            var eventNote = $"{ReturnFormat.ReasonLabel(reasonCategory)}: {reason}";
            if (eventNote.Length > 500) eventNote = eventNote[..500];

            OrderStateMachine.Apply(order, OrderStatus.ReturnRequested, OrderActor.Buyer, buyerId, eventNote, now);

            var request = new ReturnRequest
            {
                OrderId = order.Id,
                BuyerId = buyerId,
                SellerId = order.SellerId,
                IsEbookComplaint = order.IsEbookOnly,
                ReasonCategory = reasonCategory,
                Reason = reason,
                EvidenceImagePaths = joinedPaths,
                Status = ReturnRequestStatus.PendingSeller,
                RefundAmount = order.Total,
                CreatedAt = now,
                UpdatedAt = now,
                Version = 1
            };

            db.ReturnRequests.Add(request);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);

            logger.LogInformation("ReturnRequest #{RequestId} created for Order {OrderCode} by Buyer {BuyerId} (Ebook={IsEbook})",
                request.Id, order.Code, buyerId, order.IsEbookOnly);

            await SafeNotifyAsync(order.Id, ct);
            return request;
        }
        catch (DbUpdateConcurrencyException)
        {
            evidenceStore.DeleteMany(savedKeys);
            throw new ValidationException("Đơn hàng vừa thay đổi trạng thái. Vui lòng tải lại trang và thử lại.");
        }
        catch (DbUpdateException)
        {
            evidenceStore.DeleteMany(savedKeys);
            throw new ValidationException("Không thể tạo yêu cầu đổi trả (đơn hàng có thể đã có yêu cầu trước đó).");
        }
        catch
        {
            evidenceStore.DeleteMany(savedKeys);
            throw;
        }
    }

    public async Task<ReturnRequest> SellerApproveAsync(int returnRequestId, string sellerId, string? note = null,
        int? expectedVersion = null, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(sellerId))
            throw new ValidationException("Thiếu thông tin người bán.");

        note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (note?.Length > 1000)
            throw new ValidationException("Ghi chú tối đa 1000 ký tự.");

        bool shouldRevokeEbook;
        int orderId;
        ReturnRequest request;

        await using (var transaction = await db.Database.BeginTransactionAsync(ct))
        {
            request = await db.ReturnRequests
                .Include(x => x.Order).ThenInclude(o => o.Items)
                .SingleOrDefaultAsync(x => x.Id == returnRequestId, ct)
                ?? throw new ValidationException("Không tìm thấy yêu cầu đổi trả.");

            if (request.SellerId != sellerId)
                throw new ValidationException("Bạn không có quyền xử lý yêu cầu đổi trả của shop khác.");
            if (expectedVersion is int v && request.Version != v)
                throw new ValidationException("Yêu cầu đổi trả vừa thay đổi. Vui lòng tải lại trang và thử lại.");
            if (request.Status != ReturnRequestStatus.PendingSeller)
                throw new ValidationException("Yêu cầu đổi trả này đã được xử lý trước đó.");

            var now = clock.GetUtcNow().UtcDateTime;
            var responseNote = note ?? "Người bán đồng ý đổi trả và hoàn tiền.";
            request.Status = ReturnRequestStatus.ApprovedRefund;
            request.SellerResponseNote = responseNote;
            request.SellerRespondedAt = now;
            request.UpdatedAt = now;
            request.Version++;

            shouldRevokeEbook = await ApplyRefundInTransactionAsync(request, OrderActor.Seller, sellerId, responseNote, now, ct);
            orderId = request.OrderId;

            await SaveWithConcurrencyGuardAsync(ct);
            await wallets.RecordRefundAsync(orderId, request.RefundAmount, responseNote, ct);
            await transaction.CommitAsync(ct);
        }

        logger.LogInformation("ReturnRequest #{RequestId} approved by Seller {SellerId}, Order #{OrderId} refunded",
            request.Id, sellerId, orderId);

        if (shouldRevokeEbook)
            await SafeRevokeEbookAsync(orderId, ct);
        await SafeNotifyAsync(orderId, ct);

        return request;
    }

    public async Task<ReturnRequest> SellerRejectAsync(int returnRequestId, string sellerId, string reason,
        int? expectedVersion = null, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(sellerId))
            throw new ValidationException("Thiếu thông tin người bán.");

        reason = reason?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(reason))
            throw new ValidationException("Vui lòng nhập lý do từ chối yêu cầu đổi trả.");
        if (reason.Length > 1000)
            throw new ValidationException("Lý do từ chối tối đa 1000 ký tự.");

        var request = await db.ReturnRequests
            .Include(x => x.Order)
            .SingleOrDefaultAsync(x => x.Id == returnRequestId, ct)
            ?? throw new ValidationException("Không tìm thấy yêu cầu đổi trả.");

        if (request.SellerId != sellerId)
            throw new ValidationException("Bạn không có quyền xử lý yêu cầu đổi trả của shop khác.");
        if (expectedVersion is int v && request.Version != v)
            throw new ValidationException("Yêu cầu đổi trả vừa thay đổi. Vui lòng tải lại trang và thử lại.");
        if (request.Status != ReturnRequestStatus.PendingSeller)
            throw new ValidationException("Yêu cầu đổi trả này đã được xử lý trước đó.");

        var now = clock.GetUtcNow().UtcDateTime;
        request.Status = ReturnRequestStatus.SellerRejected;
        request.SellerResponseNote = reason;
        request.SellerRespondedAt = now;
        request.UpdatedAt = now;
        request.Version++;

        await SaveWithConcurrencyGuardAsync(ct);

        logger.LogInformation("ReturnRequest #{RequestId} rejected by Seller {SellerId}, escalated to Admin",
            request.Id, sellerId);

        return request;
    }

    public async Task<ReturnRequest> AdminResolveAsync(int returnRequestId, string adminId, DisputeDecision decision, string note,
        int? expectedVersion = null, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(adminId))
            throw new ValidationException("Thiếu thông tin quản trị viên.");

        note = note?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(note))
            throw new ValidationException("Vui lòng nhập ghi chú phân xử.");
        if (note.Length > 1000)
            throw new ValidationException("Ghi chú phân xử tối đa 1000 ký tự.");
        if (decision is not (DisputeDecision.BuyerWins or DisputeDecision.SellerWins))
            throw new ValidationException("Quyết định phân xử không hợp lệ.");

        bool shouldRevokeEbook = false;
        int orderId;
        ReturnRequest request;

        await using (var transaction = await db.Database.BeginTransactionAsync(ct))
        {
            request = await db.ReturnRequests
                .Include(x => x.Order).ThenInclude(o => o.Items)
                .SingleOrDefaultAsync(x => x.Id == returnRequestId, ct)
                ?? throw new ValidationException("Không tìm thấy yêu cầu đổi trả.");

            if (expectedVersion is int v && request.Version != v)
                throw new ValidationException("Yêu cầu tranh chấp vừa thay đổi. Vui lòng tải lại trang và thử lại.");
            var now = clock.GetUtcNow().UtcDateTime;
            if (!AwaitsAdmin(request, now - orderingOptions.Value.ReturnResponseTimeout))
                throw new ValidationException("Chỉ phân xử được yêu cầu mà người bán đã từ chối hoặc đã quá hạn phản hồi.");

            request.AdminId = adminId;
            request.AdminDecision = decision;
            request.AdminDecisionNote = note;
            request.AdminDecidedAt = now;
            request.UpdatedAt = now;
            request.Version++;

            if (decision == DisputeDecision.BuyerWins)
            {
                request.Status = ReturnRequestStatus.ApprovedRefund;
                shouldRevokeEbook = await ApplyRefundInTransactionAsync(request, OrderActor.Admin, adminId, note, now, ct);
                orderId = request.OrderId;
                await SaveWithConcurrencyGuardAsync(ct);
                await wallets.RecordRefundAsync(orderId, request.RefundAmount, note, ct);
            }
            else
            {
                request.Status = ReturnRequestStatus.AdminRejected;
                var order = request.Order;
                var eventNote = note.Length > 500 ? note[..500] : note;
                OrderStateMachine.Apply(order, OrderStatus.Completed, OrderActor.Admin, adminId, eventNote, now);
                orderId = request.OrderId;
                await SaveWithConcurrencyGuardAsync(ct);
                await wallets.CreditCompletedOrderAsync(orderId, ct);
            }

            await transaction.CommitAsync(ct);
        }

        logger.LogInformation("ReturnRequest #{RequestId} resolved by Admin {AdminId} as {Decision}, Order #{OrderId}",
            request.Id, adminId, decision, orderId);

        if (shouldRevokeEbook)
            await SafeRevokeEbookAsync(orderId, ct);
        await SafeNotifyAsync(orderId, ct);

        return request;
    }

    /// <summary>Yêu cầu đang chờ Admin: người bán đã từ chối, hoặc không phản hồi từ trước mốc <paramref name="overdueBefore"/>.</summary>
    public static bool AwaitsAdmin(ReturnRequest request, DateTime overdueBefore) =>
        request.Status == ReturnRequestStatus.SellerRejected
        || (request.Status == ReturnRequestStatus.PendingSeller && request.CreatedAt <= overdueBefore);

    public bool CanViewEvidence(ReturnRequest request, string userId, bool isAdmin) =>
        isAdmin
        || (!string.IsNullOrWhiteSpace(userId) && (request.BuyerId == userId || request.SellerId == userId));

    private async Task<bool> ApplyRefundInTransactionAsync(ReturnRequest request, OrderActor actor, string actorId,
        string note, DateTime now, CancellationToken ct)
    {
        var order = request.Order;
        if (order.Status == OrderStatus.Refunded || order.RefundStatus == RefundStatus.Done)
            throw new ValidationException("Đơn hàng này đã được hoàn tiền trước đó.");

        var eventNote = note.Length > 500 ? note[..500] : note;
        OrderStateMachine.Apply(order, OrderStatus.Refunded, actor, actorId, eventNote, now);

        // BR-04: cộng lại tồn kho cho sách giấy; ebook không quản lý tồn kho.
        foreach (var item in order.Items.Where(x => x.Format == BookFormat.Physical))
        {
            var skuId = item.SkuId;
            var qty = item.Quantity;
            await db.Skus.Where(x => x.Id == skuId && x.Stock != null)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.Stock, x => x.Stock + qty), ct);
        }

        order.RefundStatus = RefundStatus.Done;
        order.RefundAmount = order.Total;
        request.RefundAmount = order.Total;

        return order.IsEbookOnly || order.Items.Any(x => x.Format == BookFormat.Ebook);
    }

    private async Task SaveWithConcurrencyGuardAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ValidationException("Yêu cầu hoặc đơn hàng vừa được cập nhật đồng thời. Vui lòng tải lại trang và thử lại.");
        }
    }

    private async Task SafeRevokeEbookAsync(int orderId, CancellationToken ct)
    {
        try { await ebooks.RevokeForOrderAsync(orderId, ct); }
        catch (Exception ex) { logger.LogError(ex, "Không thể thu hồi quyền ebook cho đơn {OrderId}", orderId); }
    }

    private async Task SafeNotifyAsync(int orderId, CancellationToken ct)
    {
        try { await notifications.OrderStatusChangedAsync(orderId, ct); }
        catch (Exception ex) { logger.LogError(ex, "Không thể gửi thông báo đổi trạng thái đơn {OrderId}", orderId); }
    }

    private static void ValidateReason(bool isEbookOnly, ReturnReasonCategory category)
    {
        if (isEbookOnly)
        {
            if (category is not (ReturnReasonCategory.EbookCorruptFile or ReturnReasonCategory.EbookWrongContent))
                throw new ValidationException("Ebook không hỗ trợ trả hàng vì đổi ý; chỉ được khiếu nại khi tệp lỗi/không mở được hoặc sai nội dung so với mô tả.");
        }
        else
        {
            if (category is ReturnReasonCategory.EbookCorruptFile or ReturnReasonCategory.EbookWrongContent)
                throw new ValidationException("Lý do khiếu nại ebook không áp dụng cho đơn sách giấy.");
        }
    }
}
