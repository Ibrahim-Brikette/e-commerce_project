using System.Linq.Expressions;
using e_commerce.Models.Data;
using Microsoft.EntityFrameworkCore;
namespace e_commerce.Repositories;

public class Repository<T> : IRepository<T> where T : class
{
    protected readonly AppDbContext _context;
    protected readonly DbSet<T> _set;

    public Repository(AppDbContext context)
    {
        _context = context;
        _set = context.Set<T>();
    }

    public async Task<List<T>> GetAllAsync() => await _set.ToListAsync();
    public async Task<T?> GetByIdAsync(params object[] keyValues) => await _set.FindAsync(keyValues);
    public async Task<List<T>> FindAsync(Expression<Func<T, bool>> p) => await _set.Where(p).ToListAsync();
    public async Task AddAsync(T entity) => await _set.AddAsync(entity);
    public void Update(T entity) => _set.Update(entity);
    public void Delete(T entity) => _set.Remove(entity);
    public async Task<int> SaveAsync() => await _context.SaveChangesAsync();
}