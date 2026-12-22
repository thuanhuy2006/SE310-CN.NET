namespace BookHaven.Web.Services;

public static class Paging
{
    /// <summary>
    /// Số trang lấy từ URL: chặn dưới 1 và chặn trên, vì (page - 1) * PageSize tràn số sẽ thành OFFSET âm và SQL Server báo lỗi.
    /// </summary>
    public static int Clamp(int page) => Math.Clamp(page, 1, 100_000);
}
