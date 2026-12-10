using e_commerce.Infrastructure;
using e_commerce.Models.DTOs;
using e_commerce.Models.DTOs.Auth;
using e_commerce.Models.Entities;
using e_commerce.Models.Entities.Enums;
using e_commerce.Models.ViewModels.Manage;
using e_commerce.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace e_commerce.Areas.Manage.Controllers;

/// <summary>
/// /Manage/Products: the product table, the "New product" form (details, variants and photos in one go)
/// and the edit page (basics, variants and stock, photos). Each action asks for its own permission:
///   list ................ any product permission
///   create .............. Products.Create (stock above 0 also needs Products.ManageStock)
///   edit, variants, photos, show/hide ... Products.Edit
///   stock ............... Products.ManageStock
///   delete .............. Products.Delete
/// The work is done by the same services as /api/products (ProductService, ProductImageService, CatalogService).
/// </summary>
public class ProductsController : ManageControllerBase
{
    private readonly ICatalogService _catalog;
    private readonly IProductService _products;
    private readonly IProductImageService _images;

    public ProductsController(ICatalogService catalog, IProductService products, IProductImageService images)
    {
        _catalog = catalog;
        _products = products;
        _images = images;
    }

    // ================================================================ list

    /// <summary>GET /Manage/Products?search=&amp;categoryId=&amp;brandId=&amp;status=&amp;lowStock=&amp;sort=&amp;page=: hidden products included.</summary>
    [Authorize(Policy = ManagePolicies.Products)]
    public async Task<IActionResult> Index([FromQuery] ManageProductQuery query)
    {
        query.PageSize = 10;
        return View(new ProductListViewModel
        {
            Query = query,
            Result = await _catalog.SearchForManagementAsync(query),
            Categories = await _catalog.GetCategoriesAsync(),
            Brands = await _catalog.GetBrandsAsync(),
            CanCreate = Can(Permissions.Products.Create),
            CanEdit = Can(Permissions.Products.Edit),
            CanManageStock = Can(Permissions.Products.ManageStock),
            CanDelete = Can(Permissions.Products.Delete)
        });
    }

    // ================================================================ create

    /// <summary>GET /Manage/Products/Create: the empty "New product" form.</summary>
    [HttpGet]
    [Authorize(Policy = Permissions.Products.Create)]
    public async Task<IActionResult> Create() =>
        View("Form", await BuildPageAsync(new ProductFormViewModel { Variants = { new VariantRowViewModel() } }, null));

    /// <summary>
    /// POST /Manage/Products/Create (multipart): checks everything first (fields, details for the category's type,
    /// variants, photos), then creates the product with its variants and details, then saves the photos.
    /// </summary>
    [HttpPost]
    [Authorize(Policy = Permissions.Products.Create)]
    [RequestSizeLimit(60 * 1024 * 1024)] // 10 photos of 5 MB + the form
    public async Task<IActionResult> Create(ProductFormViewModel form)
    {
        var categories = await _catalog.GetCategoriesAsync();
        var type = categories.FirstOrDefault(c => c.Id == form.CategoryId)?.ProductType ?? ProductType.Other;
        var canStock = Can(Permissions.Products.ManageStock);

        form.Variants = form.Variants.Where(v => !v.IsEmpty).ToList();
        ValidateDetails(form, type);
        ValidateNewVariants(form, type);
        if (ModelState.IsValid && form.Photos.Count > 0)
            await TryAsync(() => _images.ValidateAsync(form.Photos), toModelState: true);   // nothing saved yet

        if (!ModelState.IsValid)
            return View("Form", await BuildPageAsync(form, null, categories));

        var request = new ProductCreateRequest(
            form.Name.Trim(), Clean(form.Description), form.Price!.Value, BrandId: form.BrandId!.Value,
            CategoryId: form.CategoryId!.Value, Gender: form.Gender, IsActive: form.IsActive,
            Variants: form.Variants.Select(v => new VariantCreateRequest(
                Clean(v.Size), Clean(v.Color),
                // "Other" products without a size or colour get the usual "Default" variant
                Clean(v.Size) is null && Clean(v.Color) is null ? ProductVariant.DefaultDescription : null,
                Clean(v.Sku), canStock ? v.Stock : 0, true, v.Price)).ToList(),
            ClothingDetails: type == ProductType.Clothing ? ClothingOf(form) : null,
            FragranceDetails: type == ProductType.Fragrance ? FragranceOf(form) : null);

        Guid productId = Guid.Empty;
        if (!await TryAsync(async () => productId = await _products.CreateAsync(request, canStock), toModelState: true))
            return View("Form", await BuildPageAsync(form, null, categories));

        // The photos were checked above, so this should not fail; if it does, the product exists without them
        if (form.Photos.Count > 0 && !await TryAsync(() => _images.UploadAsync(productId, form.Photos, form.Name)))
            return RedirectToAction(nameof(Edit), new { id = productId });

        Success($"\"{form.Name.Trim()}\" was created." + (canStock ? "" : " Stock is 0: someone with the stock permission can fill it in."));
        return RedirectToAction(nameof(Edit), new { id = productId });
    }

    // ================================================================ edit basics + details

    /// <summary>GET /Manage/Products/Edit/{id}: the edit page (basics and details, variants and stock, photos).</summary>
    [HttpGet]
    [Authorize(Policy = ManagePolicies.ProductEditOrStock)]
    public async Task<IActionResult> Edit(Guid id)
    {
        var product = await _catalog.GetDetailsAsync(id, canSeeInactive: true);
        if (product is null) return NotFound();
        return View("Form", await BuildPageAsync(FormOf(product), product));
    }

    /// <summary>POST /Manage/Products/Edit/{id}: saves name, brand, category, gender, price, description, visibility and details.</summary>
    [HttpPost]
    [Authorize(Policy = Permissions.Products.Edit)]
    public async Task<IActionResult> Edit(Guid id, ProductFormViewModel form)
    {
        var product = await _catalog.GetDetailsAsync(id, canSeeInactive: true);
        if (product is null) return NotFound();

        var categories = await _catalog.GetCategoriesAsync();
        var type = categories.FirstOrDefault(c => c.Id == form.CategoryId)?.ProductType ?? ProductType.Other;
        form.Id = id;
        ValidateDetails(form, type);
        if (!ModelState.IsValid)
            return View("Form", await BuildPageAsync(form, product, categories));

        var ok = await TryAsync(async () =>
        {
            await _products.UpdateAsync(id, new ProductUpdateRequest(
                form.Name.Trim(), Clean(form.Description), form.Price!.Value, form.BrandId!.Value, form.CategoryId!.Value, form.Gender));
            if (product.IsActive != form.IsActive)
                await _products.SetActiveAsync(id, form.IsActive);

            // Details follow the category's type: set the right kind, remove the other kind
            if (type != ProductType.Fragrance && product.FragranceDetails is not null)
                await _products.RemoveFragranceDetailsAsync(id);
            if (type != ProductType.Clothing && product.ClothingDetails is not null)
                await _products.RemoveClothingDetailsAsync(id);
            if (type == ProductType.Clothing)
                await _products.SetClothingDetailsAsync(id, ClothingOf(form)!);
            if (type == ProductType.Fragrance)
                await _products.SetFragranceDetailsAsync(id, FragranceOf(form)!);
        }, toModelState: true);

        if (!ok)
            return View("Form", await BuildPageAsync(form, await _catalog.GetDetailsAsync(id, true), categories));

        Success("Product saved.");
        return RedirectToAction(nameof(Edit), new { id });
    }

    /// <summary>POST /Manage/Products/SetVisible/{id}?visible=true|false: shows or hides the product in the shop.</summary>
    [HttpPost]
    [Authorize(Policy = Permissions.Products.Edit)]
    public async Task<IActionResult> SetVisible(Guid id, bool visible, string? returnUrl = null)
    {
        if (await TryAsync(() => _products.SetActiveAsync(id, visible)))
            Success(visible ? "The product is visible in the shop." : "The product is hidden from the shop.");
        return BackTo(returnUrl, id);
    }

    /// <summary>POST /Manage/Products/Delete/{id}: refused when the product was ordered (hide it instead).</summary>
    [HttpPost]
    [Authorize(Policy = Permissions.Products.Delete)]
    public async Task<IActionResult> Delete(Guid id)
    {
        if (await TryAsync(() => _products.DeleteAsync(id)))
        {
            Success("Product deleted, with its photos.");
            return RedirectToAction(nameof(Index));
        }
        return RedirectToAction(nameof(Edit), new { id });
    }

    // ================================================================ variants and stock

    /// <summary>POST /Manage/Products/AddVariant/{id}: adds one size / colour / bottle size.</summary>
    [HttpPost]
    [Authorize(Policy = Permissions.Products.Edit)]
    public async Task<IActionResult> AddVariant(Guid id, AddVariantViewModel v)
    {
        if (!ModelState.IsValid) { Error(FirstError()); return ToVariants(id); }
        var canStock = Can(Permissions.Products.ManageStock);
        var size = Clean(v.Size);
        var color = Clean(v.Color);
        if (await TryAsync(() => _products.AddVariantAsync(id, new VariantCreateRequest(
                size, color, size is null && color is null ? ProductVariant.DefaultDescription : null,
                Clean(v.Sku), canStock ? v.Stock : 0, true, v.Price), canStock)))
            Success("Variant added.");
        return ToVariants(id);
    }

    /// <summary>POST /Manage/Products/UpdateVariant/{id}?variantId=: saves size, colour, own price, SKU and on/off.</summary>
    [HttpPost]
    [Authorize(Policy = Permissions.Products.Edit)]
    public async Task<IActionResult> UpdateVariant(Guid id, Guid variantId, EditVariantViewModel v)
    {
        if (!ModelState.IsValid) { Error(FirstError()); return ToVariants(id); }
        var size = Clean(v.Size);
        var color = Clean(v.Color);
        if (await TryAsync(() => _products.UpdateVariantAsync(id, variantId, new VariantUpdateRequest(
                size, color, size is null && color is null ? ProductVariant.DefaultDescription : null,
                Clean(v.Sku), v.IsActive, v.Price))))
            Success("Variant saved.");
        return ToVariants(id);
    }

    /// <summary>POST /Manage/Products/SetStock/{id}?variantId=: replaces the stock of one variant (0 or more).</summary>
    [HttpPost]
    [Authorize(Policy = Permissions.Products.ManageStock)]
    public async Task<IActionResult> SetStock(Guid id, Guid variantId, int stock)
    {
        if (stock < 0) { Error("Stock must be 0 or more."); return ToVariants(id); }
        if (await TryAsync(() => _products.UpdateStockAsync(id, variantId, new StockUpdateRequest(stock, null))))
            Success("Stock updated.");
        return ToVariants(id);
    }

    /// <summary>POST /Manage/Products/DeleteVariant/{id}?variantId=: refused if it was ordered or is the last one.</summary>
    [HttpPost]
    [Authorize(Policy = Permissions.Products.Edit)]
    public async Task<IActionResult> DeleteVariant(Guid id, Guid variantId)
    {
        if (await TryAsync(() => _products.DeleteVariantAsync(id, variantId)))
            Success("Variant deleted.");
        return ToVariants(id);
    }

    // ================================================================ photos

    /// <summary>POST /Manage/Products/UploadPhotos/{id} (multipart, field "photos"): adds photos (max 10 in total).</summary>
    [HttpPost]
    [Authorize(Policy = Permissions.Products.Edit)]
    [RequestSizeLimit(60 * 1024 * 1024)]
    public async Task<IActionResult> UploadPhotos(Guid id, List<IFormFile> photos, string? altText)
    {
        if (photos.Count == 0) { Error("Choose at least one photo."); return ToPhotos(id); }
        if (await TryAsync(() => _images.UploadAsync(id, photos, altText)))
            Success(photos.Count == 1 ? "Photo added." : $"{photos.Count} photos added.");
        return ToPhotos(id);
    }

    /// <summary>POST /Manage/Products/MainPhoto/{id}?imageId=: makes this photo the main one (shown on product cards).</summary>
    [HttpPost]
    [Authorize(Policy = Permissions.Products.Edit)]
    public async Task<IActionResult> MainPhoto(Guid id, Guid imageId)
    {
        if (await TryAsync(() => _images.SetMainAsync(id, imageId)))
            Success("Main photo changed.");
        return ToPhotos(id);
    }

    /// <summary>POST /Manage/Products/MovePhoto/{id}?imageId=&amp;direction=-1|1: moves a photo one place earlier or later.</summary>
    [HttpPost]
    [Authorize(Policy = Permissions.Products.Edit)]
    public async Task<IActionResult> MovePhoto(Guid id, Guid imageId, int direction)
    {
        var ordered = (await _images.GetAsync(id)).OrderBy(i => i.SortOrder).Select(i => i.Id).ToList();
        var index = ordered.IndexOf(imageId);
        var target = index + Math.Sign(direction);
        if (index >= 0 && target >= 0 && target < ordered.Count)
        {
            (ordered[index], ordered[target]) = (ordered[target], ordered[index]);
            await TryAsync(() => _images.ReorderAsync(id, ordered));
        }
        return ToPhotos(id);
    }

    /// <summary>POST /Manage/Products/DeletePhoto/{id}?imageId=: deletes the photo and its file; the next one becomes main if needed.</summary>
    [HttpPost]
    [Authorize(Policy = Permissions.Products.Edit)]
    public async Task<IActionResult> DeletePhoto(Guid id, Guid imageId)
    {
        if (await TryAsync(() => _images.DeleteAsync(id, imageId)))
            Success("Photo deleted.");
        return ToPhotos(id);
    }

    // ================================================================ helpers

    private async Task<ProductPageViewModel> BuildPageAsync(ProductFormViewModel form, ProductDetailsDto? product,
        List<CategoryDto>? categories = null) => new()
    {
        Form = form,
        Product = product,
        Categories = categories ?? await _catalog.GetCategoriesAsync(),
        Brands = await _catalog.GetBrandsAsync(),
        CanEdit = Can(Permissions.Products.Edit) || (product is null && Can(Permissions.Products.Create)),
        CanManageStock = Can(Permissions.Products.ManageStock),
        CanDelete = Can(Permissions.Products.Delete)
    };

    // Required details for each product type (the form shows only the section of the chosen category)
    private void ValidateDetails(ProductFormViewModel f, ProductType type)
    {
        if (type == ProductType.Clothing)
        {
            if (string.IsNullOrWhiteSpace(f.Material))
                ModelState.AddModelError(Key(nameof(f.Material)), "Material is required for clothing.");
            if (!string.IsNullOrWhiteSpace(f.Fit) && !CatalogLists.Fits.Contains(f.Fit))
                ModelState.AddModelError(Key(nameof(f.Fit)), "Choose a fit from the list.");
        }
        else if (type == ProductType.Fragrance)
        {
            f.FragranceFamilies = f.FragranceFamilies.Where(CatalogLists.FragranceFamilies.Contains).Distinct().ToList();
            if (f.FragranceFamilies.Count == 0)
                ModelState.AddModelError(Key(nameof(f.FragranceFamilies)), "Tick at least one fragrance family.");
            else if (f.FragranceFamilies.Count > CatalogLists.MaxFragranceFamilies)
                ModelState.AddModelError(Key(nameof(f.FragranceFamilies)), $"Tick at most {CatalogLists.MaxFragranceFamilies} fragrance families.");
            if (string.IsNullOrWhiteSpace(f.TopNotes))
                ModelState.AddModelError(Key(nameof(f.TopNotes)), "Top notes are required for a fragrance.");
            if (!string.IsNullOrWhiteSpace(f.Concentration) && !CatalogLists.Concentrations.Contains(f.Concentration))
                ModelState.AddModelError(Key(nameof(f.Concentration)), "Choose a concentration from the list.");
            f.Seasons = f.Seasons.Where(CatalogLists.Seasons.Contains).Distinct().ToList();
            if (f.Seasons.Count == 0)
                ModelState.AddModelError(Key(nameof(f.Seasons)), "Tick at least one season.");
        }
    }

    private void ValidateNewVariants(ProductFormViewModel f, ProductType type)
    {
        for (var i = 0; i < f.Variants.Count; i++)
        {
            var v = f.Variants[i];
            if (type == ProductType.Clothing && Clean(v.Size) is null && Clean(v.Color) is null)
                ModelState.AddModelError(Key($"Variants[{i}].Size"), "Each variant needs a size or a colour.");
            if (type == ProductType.Fragrance && Clean(v.Size) is null)
                ModelState.AddModelError(Key($"Variants[{i}].Size"), "Each bottle needs a size (e.g. 50 ml).");
        }
        if (type != ProductType.Other && f.Variants.Count == 0)
            ModelState.AddModelError(Key(nameof(f.Variants)), type == ProductType.Clothing
                ? "Add at least one size or colour."
                : "Add at least one bottle size.");

        var duplicates = f.Variants.GroupBy(v => ((Clean(v.Size) ?? "").ToLower(), (Clean(v.Color) ?? "").ToLower()))
            .Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        if (duplicates.Count > 0)
            ModelState.AddModelError(Key(nameof(f.Variants)), "Two variants have the same size and colour.");
    }

    private static ClothingDetailsDto? ClothingOf(ProductFormViewModel f) =>
        new(f.Material!.Trim(), Clean(f.Fit));

    private static FragranceDetailsDto? FragranceOf(ProductFormViewModel f) =>
        new(string.Join(", ", f.FragranceFamilies), Notes(f.TopNotes)!, Notes(f.MiddleNotes), Notes(f.BaseNotes),
            Clean(f.Concentration), string.Join(", ", f.Seasons));

    // "rose ,  jasmine,," -> "rose, jasmine"
    private static string? Notes(string? text)
    {
        var parts = (text ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return parts.Length == 0 ? null : string.Join(", ", parts);
    }

    private static ProductFormViewModel FormOf(ProductDetailsDto p) => new()
    {
        Id = p.Id,
        Name = p.Name,
        BrandId = p.Brand.Id,
        CategoryId = p.Category.Id,
        Gender = p.Gender,
        Price = p.Price,
        Description = p.Description,
        IsActive = p.IsActive,
        Material = p.ClothingDetails?.Material,
        Fit = p.ClothingDetails?.Fit,
        FragranceFamilies = CatalogLists.SplitList(p.FragranceDetails?.FragranceFamily).ToList(),
        TopNotes = p.FragranceDetails?.TopNotes,
        MiddleNotes = p.FragranceDetails?.MiddleNotes,
        BaseNotes = p.FragranceDetails?.BaseNotes,
        Concentration = p.FragranceDetails?.Concentration,
        Seasons = (p.FragranceDetails?.Season ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList()
    };

    private string FirstError() =>
        ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).FirstOrDefault() ?? "Check the values.";

    private IActionResult ToVariants(Guid id) => Redirect(Url.Action(nameof(Edit), new { area = "Manage", id }) + "#variants");
    private IActionResult ToPhotos(Guid id) => Redirect(Url.Action(nameof(Edit), new { area = "Manage", id }) + "#photos");

    private IActionResult BackTo(string? returnUrl, Guid id) =>
        !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl)
            ? LocalRedirect(returnUrl)
            : RedirectToAction(nameof(Edit), new { id });

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    // The form fields are named "Form.Name", "Form.Variants[0].Size"... (the page model holds the form)
    private static string Key(string field) => "Form." + field;
}
