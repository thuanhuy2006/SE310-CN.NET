using Microsoft.AspNetCore.Mvc;

namespace BookHaven.Web.Areas.Seller.Controllers;

public class HomeController : SellerBaseController
{
    public IActionResult Index() => View();
}