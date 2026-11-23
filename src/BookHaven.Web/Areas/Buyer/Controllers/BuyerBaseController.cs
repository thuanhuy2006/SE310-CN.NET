using BookHaven.Web.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BookHaven.Web.Areas.Buyer.Controllers;

[Area("Buyer"), Authorize(Roles = Roles.Buyer)]
public abstract class BuyerBaseController : Controller { }