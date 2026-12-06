using e_commerce.Models.Data;
using e_commerce.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace e_commerce.Repositories
{
    public interface IRefreshTokenRepository
    {
        Task AddAsync(RefreshToken token);
        Task<RefreshToken?> GetByHashAsync(string tokenHash);
        Task RevokeAllUserTokensAsync(Guid userId);
        Task SaveChangesAsync();
    }

    public class RefreshTokenRepository : IRefreshTokenRepository
    {
        private readonly AppDbContext _context;

        public RefreshTokenRepository(AppDbContext context)
        {
            _context = context;
        }

        public async Task AddAsync(RefreshToken token)
            => await _context.RefreshTokens.AddAsync(token);

//        With.Include(rt => rt.User): EF Core generates a SQL JOIN(typically INNER JOIN or
//        LEFT JOIN depending on whether the foreign key is required or nullable) to pull both tables' data at once:

//SQL
//SELECT r.*, u.*
//FROM RefreshTokens AS r
//INNER JOIN Users AS u ON r.UserId = u.Id
//WHERE r.TokenHash = @tokenHash
//LIMIT 1;
        public async Task<RefreshToken?> GetByHashAsync(string tokenHash)
            => await _context.RefreshTokens
                .Include(rt => rt.User)
                .FirstOrDefaultAsync(rt => rt.TokenHash == tokenHash);

        public async Task RevokeAllUserTokensAsync(Guid userId)
        {
            var tokens = await _context.RefreshTokens
                .Where(rt => rt.UserId == userId && !rt.IsRevoked)
                .ToListAsync();

            var now = DateTime.UtcNow;
            foreach (var t in tokens)
            {
                t.IsRevoked = true;
                t.RevokedAtUtc = now;
            }
        }

        public async Task SaveChangesAsync()
            => await _context.SaveChangesAsync();
    }
}
