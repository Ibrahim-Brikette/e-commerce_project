using e_commerce.Models.DTOs.Auth;
using e_commerce.Models.Entities;
using e_commerce.Models.ViewModels.Manage;
using e_commerce.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace e_commerce.Areas.Manage.Controllers;

/// <summary>
/// /Manage/Categories: list, add, edit (name, description, product type) and delete categories.
/// Permission: Categories.Manage. Uses the same services as /api/categories.
/// </summary>
[Authorize(Policy = Permissions.Categories.Manage)]
public class CategoriesController : ManageControllerBase
{
    private readonly ICatalogService _catalog;
    private readonly ICategoryService _categories;

    public CategoriesController(ICatalogService catalog, ICategoryService categories)
    {
        _catalog = catalog;
        _categories = categories;
    }

    /// <summary>GET /Manage/Categories: every category with its type and number of visible products.</summary>
    public async Task<IActionResult> Index() => View(await _catalog.GetCategoriesAsync());

    /// <summary>GET /Manage/Categories/Create: empty form.</summary>
    [HttpGet]
    public IActionResult Create() => View("Form", new CategoryFormViewModel());

    /// <summary>POST /Manage/Categories/Create: adds the category (name must be unique).</summary>
    [HttpPost]
    public async Task<IActionResult> Create(CategoryFormViewModel model)
    {
        if (!ModelState.IsValid) return View("Form", model);

        var ok = await TryAsync(() => _categories.CreateAsync(new Category
        {
            Name = model.Name, Description = Clean(model.Description), ProductType = model.ProductType
        }), toModelState: true);
        if (!ok) return View("Form", model);

        Success($"Category \"{model.Name.Trim()}\" added.");
        return RedirectToAction(nameof(Index));
    }

    /// <summary>GET /Manage/Categories/Edit/{id}: the form filled with the category.</summary>
    [HttpGet]
    public async Task<IActionResult> Edit(Guid id)
    {
        var category = await _catalog.GetCategoryAsync(id);
        if (category is null) return NotFound();
        return View("Form", new CategoryFormViewModel
        {
            Id = category.Id, Name = category.Name, Description = category.Description, ProductType = category.ProductType
        });
    }

    /// <summary>
    /// POST /Manage/Categories/Edit/{id}: saves name, description and type.
    /// Switching between Clothing and Fragrance is refused while the category has products.
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> Edit(Guid id, CategoryFormViewModel model)
    {
        model.Id = id;
        if (!ModelState.IsValid) return View("Form", model);

        var found = true;
        var ok = await TryAsync(async () => found = await _categories.UpdateAsync(new Category
        {
            Id = id, Name = model.Name, Description = Clean(model.Description), ProductType = model.ProductType
        }), toModelState: true);
        if (!found) return NotFound();
        if (!ok) return View("Form", model);

        Success($"Category \"{model.Name.Trim()}\" saved.");
        return RedirectToAction(nameof(Index));
    }

    /// <summary>POST /Manage/Categories/Delete/{id}: refused while the category still has products.</summary>
    [HttpPost]
    public async Task<IActionResult> Delete(Guid id)
    {
        if (await TryAsync(() => _categories.DeleteAsync(id)))
            Success("Category deleted.");
        return RedirectToAction(nameof(Index));
    }

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
