using BookHaven.Web.Services.Storefront;
using Microsoft.AspNetCore.Mvc;

namespace BookHaven.Web.Areas.Admin.Controllers;

/// <summary>ADM-11 (Should) dashboard.</summary>
public class HomeController(IDashboardService dashboard) : AdminBaseController
{
    public async Task<IActionResult> Index(CancellationToken ct) => View(await dashboard.GetAsync(ct));
}
