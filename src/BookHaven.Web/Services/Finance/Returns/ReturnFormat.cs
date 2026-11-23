using BookHaven.Web.Models.Finance;

namespace BookHaven.Web.Services.Finance.Returns;

public static class ReturnFormat
{
    public static string StatusLabel(ReturnRequestStatus status) => status switch
    {
        ReturnRequestStatus.PendingSeller => "Chờ người bán phản hồi",
        ReturnRequestStatus.SellerRejected => "Người bán từ chối — chờ Admin phân xử",
        ReturnRequestStatus.ApprovedRefund => "Đã chấp nhận hoàn tiền",
        ReturnRequestStatus.AdminRejected => "Admin bác yêu cầu — Hoàn tất",
        _ => status.ToString()
    };

    public static string StatusBadge(ReturnRequestStatus status) => status switch
    {
        ReturnRequestStatus.PendingSeller => "text-bg-warning",
        ReturnRequestStatus.SellerRejected => "text-bg-danger",
        ReturnRequestStatus.ApprovedRefund => "text-bg-success",
        ReturnRequestStatus.AdminRejected => "text-bg-secondary",
        _ => "text-bg-light"
    };

    public static string ReasonLabel(ReturnReasonCategory category) => category switch
    {
        ReturnReasonCategory.WrongItem => "Giao sai sách / sai phiên bản",
        ReturnReasonCategory.Damaged => "Sách hư hỏng / rách / lỗi in ấn",
        ReturnReasonCategory.Counterfeit => "Hàng giả / kém chất lượng",
        ReturnReasonCategory.EbookCorruptFile => "Tệp ebook lỗi / không mở được",
        ReturnReasonCategory.EbookWrongContent => "Nội dung ebook sai so với mô tả",
        ReturnReasonCategory.Other => "Lỗi khác do người bán",
        _ => category.ToString()
    };

    public static string DecisionLabel(DisputeDecision? decision) => decision switch
    {
        DisputeDecision.BuyerWins => "Người mua đúng → Hoàn tiền",
        DisputeDecision.SellerWins => "Người bán đúng → Đóng yêu cầu, đơn Hoàn tất",
        null => "Chưa phân xử",
        _ => decision.ToString()!
    };

    public static IReadOnlyList<ReturnReasonCategory> AllowedCategories(bool isEbookOnly) => isEbookOnly
        ? [ReturnReasonCategory.EbookCorruptFile, ReturnReasonCategory.EbookWrongContent]
        : [ReturnReasonCategory.WrongItem, ReturnReasonCategory.Damaged, ReturnReasonCategory.Counterfeit, ReturnReasonCategory.Other];

    public static IReadOnlyList<string> ParseEvidencePaths(string? paths) =>
        string.IsNullOrWhiteSpace(paths)
            ? []
            : paths.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
