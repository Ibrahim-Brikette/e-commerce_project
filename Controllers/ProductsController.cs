using e_commerce.Infrastructure;
using e_commerce.Models.DTOs;
using e_commerce.Models.DTOs.Auth;
using e_commerce.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace e_commerce.Controllers;

/// <summary>
/// Products API.
/// Reading the catalog is public (no login needed); a user with Permissions.Products.ViewInactive also sees inactive products.
/// Managing products needs a permission, not a role: anyone holding it can act
/// (Products.Create, Products.Edit, Products.Delete, Products.ManageStock).
/// Product photos: see ProductImagesController (/api/products/{id}/images).
/// </summary>
[ApiController]
[Route("api/products")]
public class ProductsController : ControllerBase
{
    private readonly ICatalogService _catalog;
    private readonly IProductService _products;

    public ProductsController(ICatalogService catalog, IProductService products)
    {
        _catalog = catalog;
        _products = products;
    }

    // ---------- Reading (public) ----------

    /// <summary>
    /// GET /api/products: search the catalog with filters, sorting and paging.
    /// Every filter is optional; lists repeat the key: ?genders=Men&amp;genders=Unisex.
    /// Example: /api/products?search=oud&amp;type=fragrance&amp;minPrice=50&amp;inStock=true&amp;sort=popular&amp;page=1&amp;pageSize=12
    /// Returns one page of products plus totalCount, totalPages, hasNextPage.
    /// </summary>
    [HttpGet]
    [AllowAnonymous]
    public async Task<ActionResult<PagedResult<ProductListItemDto>>> Search([FromQuery] ProductSearchQuery query) =>
        await _catalog.SearchAsync(query, User.HasPermission(Permissions.Products.ViewInactive));

    /// <summary>
    /// GET /api/products/filter-options: values for the shop's filter dropdowns
    /// (brands, categories, genders, sizes, colours, price range, fragrance and clothing details, sort options),
    /// each with the number of active products that match.
    /// </summary>
    [HttpGet("filter-options")]
    [AllowAnonymous]
    public Task<ProductFilterOptionsDto> FilterOptions() => _catalog.GetFilterOptionsAsync();

    /// <summary>
    /// GET /api/products/facets?&lt;same filters as GET /api/products&gt;: the filter panel for THIS search.
    /// Each option's count = products you would get by adding it, with all the other filters kept.
    /// Also tells how many results are clothes / perfumes, so a client can show only the useful sections.
    /// Active products only. Same filter-panel data the /shop page uses.
    /// </summary>
    [HttpGet("facets")]
    [AllowAnonymous]
    public Task<ShopFacetsDto> Facets([FromQuery] ProductSearchQuery query) => _catalog.GetFacetsAsync(query);

    /// <summary>
    /// GET /api/products/{id}: full product page data: description, brand, category, all images in order,
    /// variants with their stock, clothing or fragrance details, units sold.
    /// 404 when the product does not exist or is inactive (unless you have Products.ViewInactive).
    /// </summary>
    [HttpGet("{id:guid}")]
    [AllowAnonymous]
    public async Task<ActionResult<ProductDetailsDto>> GetById(Guid id)
    {
        var product = await _catalog.GetDetailsAsync(id, User.HasPermission(Permissions.Products.ViewInactive));
        return product is null ? NotFound() : product;
    }

    // ---------- Products (permission) ----------

    /// <summary>
    /// POST /api/products: create a product. Permission: Products.Create.
    /// Body: { "name", "description", "price", "brandId", "categoryId", "gender" (Men|Women|Unisex|Kids), "isActive",
    ///         "variants": [{ "size": "M", "color": "Blue", "sku": "TS-M-BL", "initialStock": 10 }],
    ///         "clothingDetails": { "material", "fit" }  OR  "fragranceDetails": { "fragranceFamily", "topNotes", "season", ... } }
    /// Without variants a "Default" variant is created. initialStock above 0 also needs Products.ManageStock.
    /// Returns 201 with the full product.
    /// </summary>
    [HttpPost]
    [Authorize(Policy = Permissions.Products.Create)]
    public async Task<ActionResult<ProductDetailsDto>> Create(ProductCreateRequest req)
    {
        var id = await _products.CreateAsync(req, User.HasPermission(Permissions.Products.ManageStock));
        return CreatedAtAction(nameof(GetById), new { id }, await _catalog.GetDetailsAsync(id, canSeeInactive: true));
    }

    /// <summary>
    /// PUT /api/products/{id}: edit name, description, price, brand, category, gender. Permission: Products.Edit.
    /// Past orders keep the price they were placed at.
    /// </summary>
    [HttpPut("{id:guid}")]
    [Authorize(Policy = Permissions.Products.Edit)]
    public async Task<ActionResult<ProductDetailsDto>> Update(Guid id, ProductUpdateRequest req)
    {
        await _products.UpdateAsync(id, req);
        return (await _catalog.GetDetailsAsync(id, canSeeInactive: true))!;
    }

    /// <summary>
    /// PUT /api/products/{id}/active: show or hide a product in the shop. Body: { "isActive": false }.
    /// Permission: Products.Edit. Hidden products cannot be added to a cart.
    /// </summary>
    [HttpPut("{id:guid}/active")]
    [Authorize(Policy = Permissions.Products.Edit)]
    public async Task<IActionResult> SetActive(Guid id, SetActiveRequest req)
    {
        await _products.SetActiveAsync(id, req.IsActive);
        return NoContent();
    }

    /// <summary>
    /// DELETE /api/products/{id}: delete a product with its variants, details and photos. Permission: Products.Delete.
    /// 409 if it was ever ordered: deactivate it instead.
    /// </summary>
    [HttpDelete("{id:guid}")]
    [Authorize(Policy = Permissions.Products.Delete)]
    public async Task<IActionResult> Delete(Guid id)
    {
        await _products.DeleteAsync(id);
        return NoContent();
    }

    // ---------- Variants and stock (permission) ----------

    /// <summary>
    /// POST /api/products/{id}/variants: add a size / colour. Permission: Products.Edit.
    /// Body: { "size": "L", "color": "Red", "description": null, "sku": "TS-L-RD", "initialStock": 5, "isActive": true }
    /// initialStock above 0 also needs Products.ManageStock. The automatic "Default" variant is replaced
    /// by the first real size/colour when it has no stock and was never ordered.
    /// </summary>
    [HttpPost("{id:guid}/variants")]
    [Authorize(Policy = Permissions.Products.Edit)]
    public async Task<ActionResult<VariantDto>> AddVariant(Guid id, VariantCreateRequest req) =>
        await _products.AddVariantAsync(id, req, User.HasPermission(Permissions.Products.ManageStock));

    /// <summary>
    /// PUT /api/products/{id}/variants/{variantId}: edit size, colour, description, SKU, active. Permission: Products.Edit.
    /// Stock is changed with the /stock endpoint.
    /// </summary>
    [HttpPut("{id:guid}/variants/{variantId:guid}")]
    [Authorize(Policy = Permissions.Products.Edit)]
    public Task<VariantDto> UpdateVariant(Guid id, Guid variantId, VariantUpdateRequest req) =>
        _products.UpdateVariantAsync(id, variantId, req);

    /// <summary>
    /// DELETE /api/products/{id}/variants/{variantId}: delete a variant. Permission: Products.Edit.
    /// 409 if it was ordered (deactivate it instead) or if it is the product's last variant.
    /// </summary>
    [HttpDelete("{id:guid}/variants/{variantId:guid}")]
    [Authorize(Policy = Permissions.Products.Edit)]
    public async Task<IActionResult> DeleteVariant(Guid id, Guid variantId)
    {
        await _products.DeleteVariantAsync(id, variantId);
        return NoContent();
    }

    /// <summary>
    /// PUT /api/products/{id}/variants/{variantId}/stock: change stock. Permission: Products.ManageStock.
    /// Body: { "set": 25 } to replace the stock, or { "adjust": -3 } / { "adjust": 10 } to remove or add units.
    /// Stock never goes below zero (409).
    /// </summary>
    [HttpPut("{id:guid}/variants/{variantId:guid}/stock")]
    [Authorize(Policy = Permissions.Products.ManageStock)]
    public Task<VariantDto> UpdateStock(Guid id, Guid variantId, StockUpdateRequest req) =>
        _products.UpdateStockAsync(id, variantId, req);

    // ---------- Clothing / fragrance details (permission) ----------

    /// <summary>PUT /api/products/{id}/clothing-details: set clothing details. Body: { "material": "Cotton", "fit": "Slim" }. Permission: Products.Edit.</summary>
    [HttpPut("{id:guid}/clothing-details")]
    [Authorize(Policy = Permissions.Products.Edit)]
    public async Task<IActionResult> SetClothingDetails(Guid id, ClothingDetailsDto req)
    {
        await _products.SetClothingDetailsAsync(id, req);
        return NoContent();
    }

    /// <summary>DELETE /api/products/{id}/clothing-details: remove clothing details. Permission: Products.Edit.</summary>
    [HttpDelete("{id:guid}/clothing-details")]
    [Authorize(Policy = Permissions.Products.Edit)]
    public async Task<IActionResult> RemoveClothingDetails(Guid id)
    {
        await _products.RemoveClothingDetailsAsync(id);
        return NoContent();
    }

    /// <summary>
    /// PUT /api/products/{id}/fragrance-details: set fragrance details. Permission: Products.Edit.
    /// Body: { "fragranceFamily": "Woody", "topNotes": "Oud", "middleNotes": null, "baseNotes": null, "concentration": "EDP", "season": "Winter" }
    /// </summary>
    [HttpPut("{id:guid}/fragrance-details")]
    [Authorize(Policy = Permissions.Products.Edit)]
    public async Task<IActionResult> SetFragranceDetails(Guid id, FragranceDetailsDto req)
    {
        await _products.SetFragranceDetailsAsync(id, req);
        return NoContent();
    }

    /// <summary>DELETE /api/products/{id}/fragrance-details: remove fragrance details. Permission: Products.Edit.</summary>
    [HttpDelete("{id:guid}/fragrance-details")]
    [Authorize(Policy = Permissions.Products.Edit)]
    public async Task<IActionResult> RemoveFragranceDetails(Guid id)
    {
        await _products.RemoveFragranceDetailsAsync(id);
        return NoContent();
    }
}
