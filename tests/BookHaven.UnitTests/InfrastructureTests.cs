using BookHaven.Web.Infrastructure;
using BookHaven.Web.Services;
using BookHaven.Web.Services.Storefront;

namespace BookHaven.UnitTests;

public class InfrastructureTests
{
    [Theory]
    [InlineData(int.MinValue, 1)]
    [InlineData(0, 1)]
    [InlineData(7, 7)]
    [InlineData(int.MaxValue, 100_000)]
    public void Paging_chan_so_trang_ngoai_khoang(int page, int expected) => Assert.Equal(expected, Paging.Clamp(page));

    [Theory]
    [InlineData("/Identity/Account/Login", false)]
    [InlineData("/identity/account/manage/", false)]
    [InlineData("/Identity/Account/Manage/ChangePassword", false)]
    [InlineData("/Identity/Account/Manage/DeletePersonalData", true)]
    [InlineData("/Identity/Account/Manage/Email", true)]
    [InlineData("/Identity/Account/ForgotPassword", true)]
    [InlineData("/Buyer/Catalog", false)]
    public void Chi_mo_cac_trang_tai_khoan_da_lam_lai(string path, bool blocked) =>
        Assert.Equal(blocked, IdentityPageAllowList.Blocks(path));

    [Theory]
    [InlineData("Nguyễn Văn An", "Nguyễn V. A.")]
    [InlineData("buyer", "b***r")]
    [InlineData("", "Người mua")]
    public void Ten_nguoi_mua_duoc_che_bot(string name, string expected) => Assert.Equal(expected, ReviewService.MaskName(name));
}
