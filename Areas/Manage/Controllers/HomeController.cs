using e_commerce.Infrastructure;
using e_commerce.Models.DTOs.Auth;
using Microsoft.AspNetCore.Mvc;

namespace e_commerce.Areas.Manage.Controllers;

/// <summary>
/// GET /Manage: opens the first management page the user is allowed to use
/// (products, then categories, then brands).
/// </summary>
public class HomeController : ManageControllerBase
{
    public IActionResult Index()
    {
        if (ManagePolicies.HasAny(User, ManagePolicies.ProductPermissions))
            return RedirectToAction("Index", "Products");
        if (Can(Permissions.Categories.Manage))
            return RedirectToAction("Index", "Categories");
        return RedirectToAction("Index", "Brands");
    }
}
