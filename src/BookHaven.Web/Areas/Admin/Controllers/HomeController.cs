using Microsoft.AspNetCore.Mvc;

namespace BookHaven.Web.Areas.Admin.Controllers;

public class HomeController : AdminBaseController
{
    public IActionResult Index() => View();
}