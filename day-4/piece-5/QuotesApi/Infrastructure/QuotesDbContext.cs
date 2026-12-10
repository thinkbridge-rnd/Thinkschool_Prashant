using Microsoft.EntityFrameworkCore;
using QuotesApi.Domain;

namespace QuotesApi.Infrastructure;

public sealed class QuotesDbContext(DbContextOptions<QuotesDbContext> options)
    : DbContext(options)
{
    public DbSet<Quote> Quotes => Set<Quote>();
    public DbSet<User> Users => Set<User>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var quote = modelBuilder.Entity<Quote>();
        quote.ToTable("Quotes");
        quote.HasKey(x => x.Id);
        quote.Property(x => x.Author).IsRequired().HasMaxLength(Quote.AuthorMaxLength);
        quote.Property(x => x.Text).IsRequired().HasMaxLength(Quote.TextMaxLength);
        quote.Property(x => x.IsDeleted).IsRequired();
        quote.Property(x => x.OwnerId).HasMaxLength(Quote.OwnerIdMaxLength); // null = created before ownership

        // Soft-deleted quotes are invisible to every normal query.
        quote.HasQueryFilter(x => !x.IsDeleted);

        var user = modelBuilder.Entity<User>();
        user.ToTable("Users");
        user.HasKey(x => x.Id);
        user.Property(x => x.Email).IsRequired().HasMaxLength(User.EmailMaxLength);
        user.HasIndex(x => x.Email).IsUnique();
        user.Property(x => x.PasswordHash).IsRequired().HasMaxLength(100); // BCrypt hashes are 60 chars

        var refreshToken = modelBuilder.Entity<RefreshToken>();
        refreshToken.ToTable("RefreshTokens");
        refreshToken.HasKey(x => x.Id);
        refreshToken.Property(x => x.TokenHash).IsRequired().HasMaxLength(RefreshToken.HashLength);
        refreshToken.HasIndex(x => x.TokenHash).IsUnique();
        refreshToken.Property(x => x.ReplacedByTokenHash).HasMaxLength(RefreshToken.HashLength);
        refreshToken.Property(x => x.FamilyId).IsRequired();
        refreshToken.HasIndex(x => x.FamilyId);
        refreshToken.Property(x => x.CreatedAt).IsRequired();
        refreshToken.Property(x => x.ExpiresAt).IsRequired();
        refreshToken.HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
