using BookHaven.Web.Models.Ordering;
using BookHaven.Web.Services.Ordering;
using static BookHaven.Web.Models.Ordering.OrderStatus;

namespace BookHaven.UnitTests;

/// <summary>Vòng đời đơn con: bảng chuyển trạng thái mục 7 requirement v1.1 và BR-01 → BR-04, BR-08.</summary>
public class OrderStateMachineTests
{
    private static readonly DateTime Now = new(2026, 12, 20, 3, 0, 0, DateTimeKind.Utc);

    /// <summary>Chép từ bảng mục 7 của requirement, không lấy từ code.</summary>
    private static readonly HashSet<(OrderStatus, OrderStatus, OrderActor)> Requirement =
    [
        (AwaitingPayment, AwaitingConfirmation, OrderActor.System),
        (AwaitingPayment, Delivered, OrderActor.System),
        (AwaitingPayment, Cancelled, OrderActor.System),
        (AwaitingConfirmation, Shipping, OrderActor.Seller),
        (AwaitingConfirmation, Cancelled, OrderActor.Buyer),
        (AwaitingConfirmation, Cancelled, OrderActor.Seller),
        (AwaitingConfirmation, Cancelled, OrderActor.System),
        (Shipping, Delivered, OrderActor.Seller),
        (Shipping, Delivered, OrderActor.Admin),
        (Delivered, ReturnRequested, OrderActor.Buyer),
        (Delivered, Completed, OrderActor.System),
        (ReturnRequested, Completed, OrderActor.Admin),
        (ReturnRequested, Refunded, OrderActor.Seller),
        (ReturnRequested, Refunded, OrderActor.Admin),
    ];

    public static TheoryData<OrderStatus, OrderStatus, OrderActor> MoiToHop()
    {
        var data = new TheoryData<OrderStatus, OrderStatus, OrderActor>();
        foreach (var from in Enum.GetValues<OrderStatus>())
            foreach (var to in Enum.GetValues<OrderStatus>())
                foreach (var actor in Enum.GetValues<OrderActor>())
                    data.Add(from, to, actor);
        return data;
    }

    [Theory]
    [MemberData(nameof(MoiToHop))]
    public void Chi_cho_phep_dung_cac_buoc_trong_requirement(OrderStatus from, OrderStatus to, OrderActor actor)
    {
        var allowed = Requirement.Contains((from, to, actor));
        var order = new Order { Status = from, Version = 3 };

        Assert.Equal(allowed, OrderStateMachine.CanTransition(from, to, actor));
        if (allowed)
        {
            OrderStateMachine.Apply(order, to, actor, "u1", "ghi chú", Now);
            Assert.Equal(to, order.Status);
            Assert.Equal(4, order.Version);
            var e = Assert.Single(order.Events);
            Assert.Equal((from, to, actor, "u1", "ghi chú", Now), (e.FromStatus!.Value, e.ToStatus, e.Actor, e.ActorId!, e.Note!, e.At));
        }
        else
        {
            var error = Assert.Throws<InvalidOrderTransitionException>(() => OrderStateMachine.Apply(order, to, actor, "u1", null, Now));
            Assert.Equal((from, to, actor), (error.From, error.To, error.Actor));
            Assert.Equal((from, 3), (order.Status, order.Version));
            Assert.Empty(order.Events);
        }
    }

    [Fact]
    public void Co_dung_8_trang_thai() => Assert.Equal(8, Enum.GetValues<OrderStatus>().Length);

    [Theory]
    [InlineData(Completed)]
    [InlineData(Cancelled)]
    [InlineData(Refunded)]
    public void Trang_thai_cuoi_khong_chuyen_di_dau_nua(OrderStatus status)
    {
        Assert.True(OrderStateMachine.IsFinal(status));
        Assert.All(Enum.GetValues<OrderActor>(), actor => Assert.Empty(OrderStateMachine.NextStates(status, actor)));
    }

    [Fact]
    public void BR01_nguoi_mua_chi_tu_huy_khi_cho_xac_nhan() =>
        Assert.Equal([AwaitingConfirmation], Enum.GetValues<OrderStatus>().Where(OrderStateMachine.BuyerCanCancel));

    [Theory]
    [InlineData(AwaitingConfirmation, Cancelled, true)]
    [InlineData(ReturnRequested, Refunded, true)]
    [InlineData(ReturnRequested, Completed, false)]
    [InlineData(Shipping, Delivered, false)]
    public void BR04_tra_ton_kho_khi_huy_hoac_hoan_hang(OrderStatus from, OrderStatus to, bool restocks) =>
        Assert.Equal(restocks, OrderStateMachine.RestocksOn(from, to));

    [Fact]
    public void Don_COD_ghi_nhan_da_thu_tien_khi_da_giao()
    {
        var order = new Order { Status = Shipping };
        OrderStateMachine.Apply(order, Delivered, OrderActor.Seller, "s1", null, Now);
        Assert.Equal((Now, Now), (order.PaidAt!.Value, order.DeliveredAt!.Value));
    }

    [Fact]
    public void Don_da_thanh_toan_online_giu_nguyen_thoi_diem_thanh_toan()
    {
        var order = new Order { Status = Shipping, PaidAt = Now.AddDays(-2) };
        OrderStateMachine.Apply(order, Delivered, OrderActor.Seller, "s1", null, Now);
        Assert.Equal(Now.AddDays(-2), order.PaidAt);
    }

    [Fact]
    public void Huy_don_luu_nguoi_huy_ly_do_va_thoi_diem()
    {
        var order = new Order { Status = AwaitingConfirmation };
        OrderStateMachine.Apply(order, Cancelled, OrderActor.Seller, "s1", "Hết hàng", Now);
        Assert.Equal((OrderActor.Seller, "Hết hàng", Now), (order.CancelledBy!.Value, order.CancelReason!, order.CancelledAt!.Value));
        Assert.Null(order.PaidAt);
    }

    [Fact]
    public void Giao_xong_roi_doi_tra_van_giu_moc_da_giao()
    {
        var order = new Order { Status = AwaitingConfirmation };
        OrderStateMachine.Apply(order, Shipping, OrderActor.Seller, "s1", null, Now);
        OrderStateMachine.Apply(order, Delivered, OrderActor.Admin, "a1", null, Now.AddDays(1));
        OrderStateMachine.Apply(order, ReturnRequested, OrderActor.Buyer, "b1", "Sách rách", Now.AddDays(2));
        OrderStateMachine.Apply(order, Refunded, OrderActor.Seller, "s1", null, Now.AddDays(3));
        Assert.Equal((Now, Now, Now.AddDays(1)), (order.ConfirmedAt!.Value, order.ShippedAt!.Value, order.DeliveredAt!.Value));
        Assert.Null(order.CompletedAt);
        Assert.Equal((4, 4), (order.Version, order.Events.Count));
    }
}
