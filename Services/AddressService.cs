using e_commerce.Models.Entities;
using e_commerce.Repositories;
namespace e_commerce.Services;

public class AddressService : IAddressService
{
    private readonly IRepository<Adress> _addresses;
    private readonly IRepository<Order> _orders;

    public AddressService(IRepository<Adress> addresses, IRepository<Order> orders)
    {
        _addresses = addresses;
        _orders = orders;
    }

    // The default address first, then the others in creation order
    public async Task<List<Adress>> GetUserAddressesAsync(Guid userId) =>
        (await _addresses.FindAsync(a => a.UserId == userId))
            .OrderByDescending(a => a.IsDefault).ThenBy(a => a.Id).ToList();

    public Task<Adress?> GetAsync(Guid userId, int id) => Find(userId, id);

    public async Task<Adress> AddAsync(Guid userId, Adress address)
    {
        Validate(address);
        address.UserId = userId;

        var mine = await GetUserAddressesAsync(userId);
        if (mine.Count == 0) address.IsDefault = true;      // first address is the default
        else if (address.IsDefault) ClearDefault(mine);

        await _addresses.AddAsync(address);
        await _addresses.SaveAsync();
        return address;
    }

    public async Task<bool> UpdateAsync(Guid userId, int id, Adress address)
    {
        var existing = await Find(userId, id);
        if (existing is null) return false;
        Validate(address);

        existing.Street = address.Street;
        existing.City = address.City;
        existing.PostalCode = address.PostalCode;
        existing.Country = address.Country;
        await _addresses.SaveAsync();
        return true;
    }

    public async Task<bool> DeleteAsync(Guid userId, int id)
    {
        var existing = await Find(userId, id);
        if (existing is null) return false;

        // Orders keep their own copy of the shipping address, so deleting it is safe
        _addresses.Delete(existing);

        // Deleting the default address: the oldest remaining one becomes the default
        if (existing.IsDefault)
        {
            var next = (await GetUserAddressesAsync(userId)).Where(a => a.Id != id).OrderBy(a => a.Id).FirstOrDefault();
            if (next is not null) next.IsDefault = true;
        }

        await _addresses.SaveAsync();
        return true;
    }

    public async Task<bool> SetDefaultAsync(Guid userId, int id)
    {
        var mine = await GetUserAddressesAsync(userId);
        var target = mine.FirstOrDefault(a => a.Id == id);
        if (target is null) return false;

        ClearDefault(mine);
        target.IsDefault = true;
        await _addresses.SaveAsync();
        return true;
    }

    private async Task<Adress?> Find(Guid userId, int id) =>
        (await _addresses.FindAsync(a => a.Id == id && a.UserId == userId)).FirstOrDefault();

    private static void ClearDefault(IEnumerable<Adress> list)
    {
        foreach (var a in list) a.IsDefault = false;
    }

    private static void Validate(Adress a)
    {
        if (string.IsNullOrWhiteSpace(a.City)) throw new ArgumentException("City is required.");
        if (string.IsNullOrWhiteSpace(a.PostalCode)) throw new ArgumentException("Postal code is required.");
        if (string.IsNullOrWhiteSpace(a.Country)) throw new ArgumentException("Country is required.");
    }
}