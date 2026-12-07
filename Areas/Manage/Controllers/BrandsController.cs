using e_commerce.Models.DTOs.Auth;
using e_commerce.Models.Entities;
using e_commerce.Models.ViewModels.Manage;
using e_commerce.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace e_commerce.Areas.Manage.Controllers;

/// <summary>
/// /Manage/Brands: list, add, rename and delete brands.
/// Permission: Brands.Manage. Uses the same services as /api/brands.
/// </summary>
[Authorize(Policy = Permissions.Brands.Manage)]
public class BrandsController : ManageControllerBase
{
    private readonly ICatalogService _catalog;
    private readonly IBrandService _brands;

    public BrandsController(ICatalogService catalog, IBrandService brands)
    {
        _catalog = catalog;
        _brands = brands;
    }

    /// <summary>GET /Manage/Brands: every brand with its number of visible products, and an "add" form.</summary>
    public async Task<IActionResult> Index()
    {
        ViewBag.NewBrand = new BrandFormViewModel();
        return View(await _catalog.GetBrandsAsync());
    }

    /// <summary>POST /Manage/Brands/Create: adds a brand (name must be unique).</summary>
    [HttpPost]
    public async Task<IActionResult> Create([Bind(Prefix = "NewBrand")] BrandFormViewModel model)
    {
        if (!ModelState.IsValid)
        {
            Error(ModelState.Values.SelectMany(v => v.Errors).First().ErrorMessage);
            return RedirectToAction(nameof(Index));
        }
        if (await TryAsync(() => _brands.CreateAsync(new Brand { Name = model.Name })))
            Success($"Brand \"{model.Name.Trim()}\" added.");
        return RedirectToAction(nameof(Index));
    }

    /// <summary>GET /Manage/Brands/Edit/{id}: rename form.</summary>
    [HttpGet]
    public async Task<IActionResult> Edit(Guid id)
    {
        var brand = await _catalog.GetBrandAsync(id);
        if (brand is null) return NotFound();
        return View(new BrandFormViewModel { Id = brand.Id, Name = brand.Name });
    }

    /// <summary>POST /Manage/Brands/Edit/{id}: saves the new name.</summary>
    [HttpPost]
    public async Task<IActionResult> Edit(Guid id, BrandFormViewModel model)
    {
        model.Id = id;
        if (!ModelState.IsValid) return View(model);

        var found = true;
        var ok = await TryAsync(async () => found = await _brands.UpdateAsync(new Brand { Id = id, Name = model.Name }),
            toModelState: true);
        if (!found) return NotFound();
        if (!ok) return View(model);

        Success($"Brand renamed to \"{model.Name.Trim()}\".");
        return RedirectToAction(nameof(Index));
    }

    /// <summary>POST /Manage/Brands/Delete/{id}: refused while the brand still has products.</summary>
    [HttpPost]
    public async Task<IActionResult> Delete(Guid id)
    {
        if (await TryAsync(() => _brands.DeleteAsync(id)))
            Success("Brand deleted.");
        return RedirectToAction(nameof(Index));
    }
}
