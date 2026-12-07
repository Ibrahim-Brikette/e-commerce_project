using e_commerce.Models.DTOs;
using e_commerce.Models.DTOs.Auth;
using e_commerce.Models.Entities;
using e_commerce.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace e_commerce.Controllers;

/// <summary>
/// Categories API. Reading is public; creating, editing and deleting needs Permissions.Categories.Manage.
/// </summary>
[ApiController]
[Route("api/categories")]
public class CategoriesController : ControllerBase
{
    private readonly ICatalogService _catalog;
    private readonly ICategoryService _categories;

    public CategoriesController(ICatalogService catalog, ICategoryService categories)
    {
        _catalog = catalog;
        _categories = categories;
    }

    /// <summary>GET /api/categories: all categories, by name, with their number of active products.</summary>
    [HttpGet]
    [AllowAnonymous]
    public Task<List<CategoryDto>> GetAll() => _catalog.GetCategoriesAsync();

    /// <summary>GET /api/categories/{id}: one category. 404 if it does not exist.</summary>
    [HttpGet("{id:guid}")]
    [AllowAnonymous]
    public async Task<ActionResult<CategoryDto>> GetById(Guid id)
    {
        var category = await _catalog.GetCategoryAsync(id);
        return category is null ? NotFound() : category;
    }

    /// <summary>POST /api/categories: create a category. Body: { "name": "Perfumes", "description": "...", "productType": "Fragrance" } (productType: Other, Clothing or Fragrance; default Other). 409 if the name exists. Permission: Categories.Manage.</summary>
    [HttpPost]
    [Authorize(Policy = Permissions.Categories.Manage)]
    public async Task<ActionResult<CategoryDto>> Create(CategoryRequest req)
    {
        var category = await _categories.CreateAsync(new Category { Name = req.Name, Description = req.Description, ProductType = req.ProductType });
        return CreatedAtAction(nameof(GetById), new { id = category.Id }, await _catalog.GetCategoryAsync(category.Id));
    }

    /// <summary>PUT /api/categories/{id}: edit a category (same body as POST). 409 when switching between Clothing and Fragrance while it has products. Permission: Categories.Manage.</summary>
    [HttpPut("{id:guid}")]
    [Authorize(Policy = Permissions.Categories.Manage)]
    public async Task<ActionResult<CategoryDto>> Update(Guid id, CategoryRequest req)
    {
        if (!await _categories.UpdateAsync(new Category { Id = id, Name = req.Name, Description = req.Description, ProductType = req.ProductType })) return NotFound();
        return (await _catalog.GetCategoryAsync(id))!;
    }

    /// <summary>DELETE /api/categories/{id}: delete a category. 409 if it still has products. Permission: Categories.Manage.</summary>
    [HttpDelete("{id:guid}")]
    [Authorize(Policy = Permissions.Categories.Manage)]
    public async Task<IActionResult> Delete(Guid id) =>
        await _categories.DeleteAsync(id) ? NoContent() : NotFound();
}
