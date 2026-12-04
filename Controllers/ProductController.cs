// Controllers/ProductsController.cs
using e_commerce.Models.Entities;
using e_commerce.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace e_commerce.Controllers;

public class ProductsController : Controller
{
    private readonly IProductService _products;
    private readonly IBrandService _brands;
    private readonly ICategoryService _categories;

    public ProductsController(IProductService products, IBrandService brands, ICategoryService categories)
    {
        _products = products;
        _brands = brands;
        _categories = categories;
    }

    // ---------- Products ----------

    public async Task<IActionResult> Index() => View(await _products.GetAllAsync());

    public async Task<IActionResult> Details(Guid id)
    {
        var product = await _products.GetDetailsAsync(id);
        return product is null ? NotFound() : View(product);
    }

    public async Task<IActionResult> Create()
    {
        await LoadLists();
        return View();
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(Product product)
    {
        ModelState.Remove(nameof(Product.Brand)); // navigation, not posted by the form
        if (ModelState.IsValid)
        {
            try
            {
                await _products.CreateAsync(product);
                return RedirectToAction(nameof(Index));
            }
            catch (ArgumentException ex) { ModelState.AddModelError("", ex.Message); }
        }
        await LoadLists(product.BrandId, product.CategoryId);
        return View(product);
    }

    public async Task<IActionResult> Edit(Guid id)
    {
        var product = await _products.GetDetailsAsync(id);
        if (product is null) return NotFound();
        await LoadLists(product.BrandId, product.CategoryId);
        return View(product);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, Product product)
    {
        if (id != product.Id) return BadRequest();
        ModelState.Remove(nameof(Product.Brand));
        if (ModelState.IsValid)
        {
            try
            {
                return await _products.UpdateAsync(product)
                    ? RedirectToAction(nameof(Index))
                    : NotFound();
            }
            catch (ArgumentException ex) { ModelState.AddModelError("", ex.Message); }
        }
        await LoadLists(product.BrandId, product.CategoryId);
        return View(product);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(Guid id)
    {
        try
        {
            if (!await _products.DeleteAsync(id)) return NotFound();
        }
        catch (InvalidOperationException ex) { TempData["Error"] = ex.Message; }
        return RedirectToAction(nameof(Index));
    }

    // ---------- Variants ----------

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AddVariant(Guid productId, ProductVariant variant)
    {
        ModelState.Remove(nameof(ProductVariant.Product)); // non-nullable navigation, not posted
        if (ModelState.IsValid)
        {
            try { await _products.AddVariantAsync(productId, variant); }
            catch (ArgumentException ex) { TempData["Error"] = ex.Message; }
        }
        return RedirectToAction(nameof(Details), new { id = productId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RemoveVariant(Guid variantId, Guid productId)
    {
        if (!await _products.RemoveVariantAsync(variantId)) return NotFound();
        return RedirectToAction(nameof(Details), new { id = productId });
    }

    // ---------- Clothing / Fragrance details ----------

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SetClothingDetails(Guid productId, ClothingDetails details)
    {
        try
        {
            if (!await _products.SetClothingDetailsAsync(productId, details)) return NotFound();
        }
        catch (ArgumentException ex) { TempData["Error"] = ex.Message; }
        return RedirectToAction(nameof(Details), new { id = productId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SetFragranceDetails(Guid productId, FragranceDetails details)
    {
        try
        {
            if (!await _products.SetFragranceDetailsAsync(productId, details)) return NotFound();
        }
        catch (ArgumentException ex) { TempData["Error"] = ex.Message; }
        return RedirectToAction(nameof(Details), new { id = productId });
    }

    private async Task LoadLists(Guid? brandId = null, Guid? categoryId = null)
    {
        ViewBag.Brands = new SelectList(await _brands.GetAllAsync(), "Id", "Name", brandId);
        ViewBag.Categories = new SelectList(await _categories.GetAllAsync(), "Id", "Name", categoryId);
    }
}