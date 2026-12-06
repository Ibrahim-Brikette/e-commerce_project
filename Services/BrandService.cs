using e_commerce.Exceptions;
using e_commerce.Models.Entities;
using e_commerce.Repositories;
namespace e_commerce.Services;

public class BrandService : IBrandService
{
    private readonly IRepository<Brand> _brands;
    private readonly IRepository<Product> _products;

    public BrandService(IRepository<Brand> brands, IRepository<Product> products)
    {
        _brands = brands;
        _products = products;
    }

    public Task<List<Brand>> GetAllAsync() => _brands.GetAllAsync();
    public Task<Brand?> GetByIdAsync(Guid id) => _brands.GetByIdAsync(id);

    public async Task<Brand> CreateAsync(Brand brand)
    {
        if (string.IsNullOrWhiteSpace(brand.Name)) throw new ArgumentException("Name is required.");
        brand.Name = brand.Name.Trim();
        await EnsureNameFreeAsync(brand.Name, null);
        await _brands.AddAsync(brand);
        await _brands.SaveAsync();
        return brand;
    }

    public async Task<bool> UpdateAsync(Brand brand)
    {
        var existing = await _brands.GetByIdAsync(brand.Id);
        if (existing is null) return false;
        if (string.IsNullOrWhiteSpace(brand.Name)) throw new ArgumentException("Name is required.");
        await EnsureNameFreeAsync(brand.Name.Trim(), brand.Id);
        existing.Name = brand.Name.Trim();
        await _brands.SaveAsync();
        return true;
    }

    public async Task<bool> DeleteAsync(Guid id)
    {
        var brand = await _brands.GetByIdAsync(id);
        if (brand is null) return false;

        if ((await _products.FindAsync(p => p.BrandId == id)).Any())
            throw new BusinessRuleException("This brand still has products. Move or delete them first.");

        _brands.Delete(brand);
        await _brands.SaveAsync();
        return true;
    }

    // Two brands cannot have the same name (case-insensitive)
    private async Task EnsureNameFreeAsync(string name, Guid? exceptId)
    {
        var lower = name.ToLower();
        if ((await _brands.FindAsync(b => b.Name.ToLower() == lower && b.Id != exceptId)).Any())
            throw new BusinessRuleException($"A brand named '{name}' already exists.");
    }
}