using e_commerce.Models.Data;
using e_commerce.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace e_commerce.Repositories;

public interface IUserActionTokenRepository : IRepository<UserActionToken>
{
    Task<UserActionToken?> GetValidTokenAsync(string tokenHash, params ActionTokenPurpose[] purposes);
    Task InvalidateActiveTokensAsync(Guid userId, params ActionTokenPurpose[] purposes);
}

public class UserActionTokenRepository : Repository<UserActionToken>, IUserActionTokenRepository
{
    public UserActionTokenRepository(AppDbContext context) : base(context) { }

    public Task<UserActionToken?> GetValidTokenAsync(string tokenHash, params ActionTokenPurpose[] purposes)
    {
        var now = DateTime.UtcNow;
        return _set
            .Include(t => t.User)
            .FirstOrDefaultAsync(t =>
                t.TokenHash == tokenHash &&
                !t.IsUsed &&
                t.ExpiresAtUtc > now &&
                purposes.Contains(t.Purpose));
    }

    public async Task InvalidateActiveTokensAsync(Guid userId, params ActionTokenPurpose[] purposes)
    {
        var activeTokens = await _set
            .Where(t => t.UserId == userId && !t.IsUsed && purposes.Contains(t.Purpose))
            .ToListAsync();

        foreach (var token in activeTokens)
        {
            token.IsUsed = true;
        }
    }
}