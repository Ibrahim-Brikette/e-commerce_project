// Services/CategoryService.cs
using e_commerce.Exceptions;
using e_commerce.Models.Entities;
using e_commerce.Repositories;
namespace e_commerce.Services;

public class CategoryService : ICategoryService
{
    private readonly IRepository<Category> _categories;
    private readonly IRepository<Product> _products;

    public CategoryService(IRepository<Category> categories, IRepository<Product> products)
    {
        _categories = categories;
        _products = products;
    }

    public Task<List<Category>> GetAllAsync() => _categories.GetAllAsync();
    public Task<Category?> GetByIdAsync(Guid id) => _categories.GetByIdAsync(id);

    public async Task<Category> CreateAsync(Category category)
    {
        if (string.IsNullOrWhiteSpace(category.Name)) throw new ArgumentException("Name is required.");
        category.Name = category.Name.Trim();
        await EnsureNameFreeAsync(category.Name, null);
        await _categories.AddAsync(category);
        await _categories.SaveAsync();
        return category;
    }

    public async Task<bool> UpdateAsync(Category category)
    {
        var existing = await _categories.GetByIdAsync(category.Id);
        if (existing is null) return false;
        if (string.IsNullOrWhiteSpace(category.Name)) throw new ArgumentException("Name is required.");
        await EnsureNameFreeAsync(category.Name.Trim(), category.Id);
        existing.Name = category.Name.Trim();
        existing.Description = category.Description;
        await _categories.SaveAsync();
        return true;
    }

    public async Task<bool> DeleteAsync(Guid id)
    {
        var category = await _categories.GetByIdAsync(id);
        if (category is null) return false;

        if ((await _products.FindAsync(p => p.CategoryId == id)).Any())
            throw new BusinessRuleException("This category still has products. Move or delete them first.");

        _categories.Delete(category);
        await _categories.SaveAsync();
        return true;
    }

    // Two categories cannot have the same name (case-insensitive)
    private async Task EnsureNameFreeAsync(string name, Guid? exceptId)
    {
        var lower = name.ToLower();
        if ((await _categories.FindAsync(c => c.Name.ToLower() == lower && c.Id != exceptId)).Any())
            throw new BusinessRuleException($"A category named '{name}' already exists.");
    }
}