using e_commerce.Models.Entities;
using e_commerce.Services;
using Microsoft.AspNetCore.Mvc;

namespace e_commerce.Controllers;

public class BrandsController : Controller
{
    private readonly IBrandService _brands;
    public BrandsController(IBrandService brands) => _brands = brands;

    public async Task<IActionResult> Index() => View(await _brands.GetAllAsync());

    public IActionResult Create() => View();

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(Brand brand)
    {
        if (!ModelState.IsValid) return View(brand);
        try
        {
            await _brands.CreateAsync(brand);
            return RedirectToAction(nameof(Index));
        }
        catch (ArgumentException ex)
        {
            ModelState.AddModelError("", ex.Message);
            return View(brand);
        }
    }

    public async Task<IActionResult> Edit(Guid id)
    {
        var brand = await _brands.GetByIdAsync(id);
        return brand is null ? NotFound() : View(brand);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, Brand brand)
    {
        if (id != brand.Id) return BadRequest();
        if (!ModelState.IsValid) return View(brand);
        return await _brands.UpdateAsync(brand) ? RedirectToAction(nameof(Index)) : NotFound();
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(Guid id)
    {
        try
        {
            if (!await _brands.DeleteAsync(id)) return NotFound();
        }
        catch (InvalidOperationException ex) { TempData["Error"] = ex.Message; }
        return RedirectToAction(nameof(Index));
    }
}