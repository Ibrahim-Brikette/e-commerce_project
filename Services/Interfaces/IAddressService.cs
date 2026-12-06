// Services/Interfaces/IAddressService.cs
using e_commerce.Models.Entities;
namespace e_commerce.Services;

public interface IAddressService
{
    Task<List<Adress>> GetUserAddressesAsync(Guid userId);
    Task<Adress?> GetAsync(Guid userId, int id);
    Task<Adress> AddAsync(Guid userId, Adress address);
    Task<bool> UpdateAsync(Guid userId, int id, Adress address);
    Task<bool> DeleteAsync(Guid userId, int id);
    Task<bool> SetDefaultAsync(Guid userId, int id);
}