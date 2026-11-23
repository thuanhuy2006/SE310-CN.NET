using BookHaven.Web.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BookHaven.Web.Areas.Seller.Controllers;

[Area("Seller"), Authorize(Roles = Roles.Seller)]
public abstract class SellerBaseController : Controller { }