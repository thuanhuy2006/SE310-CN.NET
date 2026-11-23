using System.ComponentModel.DataAnnotations;
using BookHaven.Web.Data;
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

    /// <summary>Kiểm tra quyền xem ảnh bằng chứng: chỉ người mua của đơn, seller của đơn, hoặc Admin.</summary>
    bool CanViewEvidence(ReturnRequest request, string userId, bool isAdmin);
}

public class ReturnService(
    ApplicationDbContext db,
    IReturnEvidenceStore evidenceStore,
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
            throw new ValidationException("Đơn hàng đã quá thời hạn yêu cầu đổi trả theo quy định (BR-06).");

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

            try { await notifications.OrderStatusChangedAsync(order.Id, ct); }
            catch (Exception ex) { logger.LogError(ex, "Không thể gửi thông báo đổi trạng thái đơn {OrderId}", order.Id); }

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

    public bool CanViewEvidence(ReturnRequest request, string userId, bool isAdmin) =>
        isAdmin
        || (!string.IsNullOrWhiteSpace(userId) && (request.BuyerId == userId || request.SellerId == userId));

    private static void ValidateReason(bool isEbookOnly, ReturnReasonCategory category)
    {
        if (isEbookOnly)
        {
            if (category is not (ReturnReasonCategory.EbookCorruptFile or ReturnReasonCategory.EbookWrongContent))
                throw new ValidationException("Ebook không hỗ trợ trả hàng vì đổi ý; chỉ được khiếu nại khi tệp lỗi/không mở được hoặc sai nội dung so với mô tả (BR-17).");
        }
        else
        {
            if (category is ReturnReasonCategory.EbookCorruptFile or ReturnReasonCategory.EbookWrongContent)
                throw new ValidationException("Lý do khiếu nại ebook không áp dụng cho đơn sách giấy.");
        }
    }
}
