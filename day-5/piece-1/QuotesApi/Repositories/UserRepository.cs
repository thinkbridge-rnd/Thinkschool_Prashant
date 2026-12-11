using Microsoft.EntityFrameworkCore;
using QuotesApi.Models;
using QuotesApi.Data;

namespace QuotesApi.Repositories;

public sealed class UserRepository : IUserRepository
{
    private readonly QuotesDbContext _db;

    public UserRepository(QuotesDbContext db)
    {
        _db = db;
    }

    public Task<User?> GetByEmailAsync(string email, CancellationToken cancellationToken)
    {
        var normalized = User.NormalizeEmail(email);
        return _db.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Email == normalized, cancellationToken);
    }

    public async Task AddAsync(User user, CancellationToken cancellationToken)
    {
        _db.Users.Add(user);
        await _db.SaveChangesAsync(cancellationToken);
    }
}
