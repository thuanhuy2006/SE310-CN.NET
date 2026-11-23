using BookHaven.Web.Models.Ordering;
using static BookHaven.Web.Models.Ordering.OrderActor;
using static BookHaven.Web.Models.Ordering.OrderStatus;

namespace BookHaven.Web.Services.Ordering;

public class InvalidOrderTransitionException(OrderStatus from, OrderStatus to, OrderActor actor)
    : InvalidOperationException($"Không thể chuyển đơn từ \"{OrderStateMachine.Label(from)}\" sang \"{OrderStateMachine.Label(to)}\" với vai trò {OrderStateMachine.ActorLabel(actor)}.")
{
    public OrderStatus From { get; } = from;
    public OrderStatus To { get; } = to;
    public OrderActor Actor { get; } = actor;
}

/// <summary>
/// Vòng đời 8 trạng thái của đơn con theo bảng "Các trạng thái đơn con và chuyển tiếp" (mục 7 requirement v1.1).
/// Đây là nơi duy nhất quyết định bước chuyển hợp lệ; Thuận (SEL-04, đổi trả, job) và Tài (BUY-12)
/// dùng lại lớp này thay vì gán Status trực tiếp. Các mốc thời gian nằm ở OrderingOptions.
/// </summary>
public static class OrderStateMachine
{
    private static readonly Dictionary<(OrderStatus From, OrderStatus To), OrderActor[]> Rules = new()
    {
        // Chờ thanh toán
        [(AwaitingPayment, AwaitingConfirmation)] = [OrderActor.System], // thanh toán online thành công
        [(AwaitingPayment, Delivered)] = [OrderActor.System],            // thành công với đơn ebook (BR-16)
        [(AwaitingPayment, Cancelled)] = [OrderActor.System],            // quá 15 phút (BR-03) / thanh toán thất bại (AC BUY-08)
        // Chờ xác nhận
        [(AwaitingConfirmation, Shipping)] = [Seller],                   // seller xác nhận, hệ thống sinh mã vận đơn (SEL-04)
        [(AwaitingConfirmation, Cancelled)] = [Buyer, Seller, OrderActor.System], // BR-01; SEL-04 hết hàng; BR-02 quá 48 giờ
        // Đang giao
        [(Shipping, Delivered)] = [Seller, Admin],                       // giao thành công (SEL-04, ADM-04)
        // Đã giao
        [(Delivered, ReturnRequested)] = [Buyer],                        // người mua yêu cầu đổi trả (BUY-11, BR-17)
        [(Delivered, Completed)] = [OrderActor.System],                  // hết hạn đổi trả (BR-08); Admin chạy job ngay khi demo
        // Trả hàng
        [(ReturnRequested, Completed)] = [Admin],                        // Admin phân xử seller đúng (ADM-05)
        [(ReturnRequested, Refunded)] = [Seller, Admin],                 // seller đồng ý (SEL-05) hoặc Admin phân xử người mua đúng
    };

    public static IReadOnlyCollection<(OrderStatus From, OrderStatus To)> AllTransitions => Rules.Keys;

    public static bool CanTransition(OrderStatus from, OrderStatus to, OrderActor actor) =>
        Rules.TryGetValue((from, to), out var actors) && actors.Contains(actor);

    public static IReadOnlyList<OrderStatus> NextStates(OrderStatus from, OrderActor actor) =>
        Rules.Where(r => r.Key.From == from && r.Value.Contains(actor)).Select(r => r.Key.To).ToList();

    public static bool IsFinal(OrderStatus status) => status is Completed or Cancelled or Refunded;

    /// <summary>BR-01: người mua chỉ tự hủy được khi đơn còn "Chờ xác nhận".</summary>
    public static bool BuyerCanCancel(OrderStatus status) => CanTransition(status, Cancelled, Buyer);

    /// <summary>BR-04: cộng lại tồn kho sách giấy khi đơn hủy hoặc hoàn hàng thành công.</summary>
    public static bool RestocksOn(OrderStatus from, OrderStatus to) => to is Cancelled or Refunded;

    /// <summary>Đổi trạng thái, ghi mốc thời gian và lịch sử. Không lưu DB; gọi SaveChanges ở service.</summary>
    public static void Apply(Order order, OrderStatus to, OrderActor actor, string? actorId, string? note, DateTime now)
    {
        var from = order.Status;
        if (!CanTransition(from, to, actor)) throw new InvalidOrderTransitionException(from, to, actor);
        order.Status = to;
        switch (to)
        {
            case AwaitingConfirmation: order.PaidAt ??= now; break;
            case Shipping:
                order.ConfirmedAt = now;
                order.ShippedAt = now;
                break;
            case Delivered:
                order.PaidAt ??= now; // COD: coi như đã thu tiền khi "Đã giao" (mục 4)
                order.DeliveredAt = now;
                break;
            case Completed: order.CompletedAt = now; break;
            case Cancelled:
                order.CancelledAt = now;
                order.CancelledBy = actor;
                order.CancelReason = note;
                break;
        }
        order.Version++;
        order.Events.Add(new OrderEvent { FromStatus = from, ToStatus = to, Actor = actor, ActorId = actorId, Note = note, At = now });
    }

    public static string Label(OrderStatus status) => status switch
    {
        AwaitingPayment => "Chờ thanh toán",
        AwaitingConfirmation => "Chờ xác nhận",
        Shipping => "Đang giao",
        Delivered => "Đã giao",
        ReturnRequested => "Trả hàng",
        Completed => "Hoàn tất",
        Cancelled => "Đã hủy",
        Refunded => "Đã hoàn tiền",
        _ => status.ToString()
    };

    public static string ActorLabel(OrderActor actor) => actor switch
    {
        Buyer => "người mua",
        Seller => "người bán",
        Admin => "quản trị viên",
        _ => "hệ thống"
    };

    public static string BadgeClass(OrderStatus status) => status switch
    {
        AwaitingPayment or AwaitingConfirmation => "text-bg-warning",
        Shipping => "text-bg-info",
        Delivered or Completed => "text-bg-success",
        ReturnRequested => "text-bg-danger",
        _ => "text-bg-secondary"
    };

    public static string ActionLabel(OrderStatus from, OrderStatus to) => (from, to) switch
    {
        (_, Shipping) => "Xác nhận đơn (sinh mã vận đơn)",
        (_, Delivered) => "Cập nhật đã giao",
        (_, Cancelled) => "Hủy đơn",
        (ReturnRequested, Completed) => "Phân xử: seller đúng → Hoàn tất",
        (_, Completed) => "Hoàn tất đơn",
        (_, Refunded) => "Phân xử: người mua đúng → Hoàn tiền",
        _ => Label(to)
    };
}
