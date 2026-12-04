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
        await _brands.AddAsync(brand);
        await _brands.SaveAsync();
        return brand;
    }

    public async Task<bool> UpdateAsync(Brand brand)
    {
        var existing = await _brands.GetByIdAsync(brand.Id);
        if (existing is null) return false;
        existing.Name = brand.Name;
        await _brands.SaveAsync();
        return true;
    }

    public async Task<bool> DeleteAsync(Guid id)
    {
        var brand = await _brands.GetByIdAsync(id);
        if (brand is null) return false;

        if ((await _products.FindAsync(p => p.BrandId == id)).Any())
            throw new InvalidOperationException("Brand still has products.");

        _brands.Delete(brand);
        await _brands.SaveAsync();
        return true;
    }
}