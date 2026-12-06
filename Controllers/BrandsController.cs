using e_commerce.Models.DTOs;
using e_commerce.Models.DTOs.Auth;
using e_commerce.Models.Entities;
using e_commerce.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace e_commerce.Controllers;

/// <summary>
/// Brands API. Reading is public; creating, editing and deleting needs Permissions.Brands.Manage.
/// </summary>
[ApiController]
[Route("api/brands")]
public class BrandsController : ControllerBase
{
    private readonly ICatalogService _catalog;
    private readonly IBrandService _brands;

    public BrandsController(ICatalogService catalog, IBrandService brands)
    {
        _catalog = catalog;
        _brands = brands;
    }

    /// <summary>GET /api/brands: all brands, by name, with their number of active products.</summary>
    [HttpGet]
    [AllowAnonymous]
    public Task<List<BrandDto>> GetAll() => _catalog.GetBrandsAsync();

    /// <summary>GET /api/brands/{id}: one brand. 404 if it does not exist.</summary>
    [HttpGet("{id:guid}")]
    [AllowAnonymous]
    public async Task<ActionResult<BrandDto>> GetById(Guid id)
    {
        var brand = await _catalog.GetBrandAsync(id);
        return brand is null ? NotFound() : brand;
    }

    /// <summary>POST /api/brands: create a brand. Body: { "name": "Nike" }. 409 if the name exists. Permission: Brands.Manage.</summary>
    [HttpPost]
    [Authorize(Policy = Permissions.Brands.Manage)]
    public async Task<ActionResult<BrandDto>> Create(BrandRequest req)
    {
        var brand = await _brands.CreateAsync(new Brand { Name = req.Name });
        return CreatedAtAction(nameof(GetById), new { id = brand.Id }, await _catalog.GetBrandAsync(brand.Id));
    }

    /// <summary>PUT /api/brands/{id}: rename a brand. Body: { "name": "..." }. Permission: Brands.Manage.</summary>
    [HttpPut("{id:guid}")]
    [Authorize(Policy = Permissions.Brands.Manage)]
    public async Task<ActionResult<BrandDto>> Update(Guid id, BrandRequest req)
    {
        if (!await _brands.UpdateAsync(new Brand { Id = id, Name = req.Name })) return NotFound();
        return (await _catalog.GetBrandAsync(id))!;
    }

    /// <summary>DELETE /api/brands/{id}: delete a brand. 409 if it still has products. Permission: Brands.Manage.</summary>
    [HttpDelete("{id:guid}")]
    [Authorize(Policy = Permissions.Brands.Manage)]
    public async Task<IActionResult> Delete(Guid id) =>
        await _brands.DeleteAsync(id) ? NoContent() : NotFound();
}
