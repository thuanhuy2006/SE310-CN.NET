using Microsoft.AspNetCore.Mvc;

namespace BookHaven.Web.Areas.Buyer.Controllers;

public class HomeController : BuyerBaseController
{
    public IActionResult Index() => View();
}