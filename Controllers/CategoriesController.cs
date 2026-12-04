using e_commerce.Models.Entities;
using e_commerce.Services;
using Microsoft.AspNetCore.Mvc;

namespace e_commerce.Controllers;

public class CategoriesController : Controller
{
	private readonly ICategoryService _categories;
	public CategoriesController(ICategoryService categories) => _categories = categories;

	public async Task<IActionResult> Index() => View(await _categories.GetAllAsync());

	public IActionResult Create() => View();

	[HttpPost, ValidateAntiForgeryToken]
	public async Task<IActionResult> Create(Category category)
	{
		if (!ModelState.IsValid) return View(category);
		try
		{
			await _categories.CreateAsync(category);
			return RedirectToAction(nameof(Index));
		}
		catch (ArgumentException ex)
		{
			ModelState.AddModelError("", ex.Message);
			return View(category);
		}
	}

	public async Task<IActionResult> Edit(Guid id)
	{
		var category = await _categories.GetByIdAsync(id);
		return category is null ? NotFound() : View(category);
	}

	[HttpPost, ValidateAntiForgeryToken]
	public async Task<IActionResult> Edit(Guid id, Category category)
	{
		if (id != category.Id) return BadRequest();
		if (!ModelState.IsValid) return View(category);
		return await _categories.UpdateAsync(category) ? RedirectToAction(nameof(Index)) : NotFound();
	}

	[HttpPost, ValidateAntiForgeryToken]
	public async Task<IActionResult> Delete(Guid id)
	{
		try
		{
			if (!await _categories.DeleteAsync(id)) return NotFound();
		}
		catch (InvalidOperationException ex) { TempData["Error"] = ex.Message; }
		return RedirectToAction(nameof(Index));
	}
}