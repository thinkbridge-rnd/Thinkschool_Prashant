using Microsoft.EntityFrameworkCore;
using QuotesApi.Domain;

namespace QuotesApi.Infrastructure;

public sealed class QuotesDbContext(DbContextOptions<QuotesDbContext> options)
    : DbContext(options)
{
    public DbSet<Quote> Quotes => Set<Quote>();
    public DbSet<Author> Authors => Set<Author>();
    public DbSet<Tag> Tags => Set<Tag>();
    public DbSet<QuoteTag> QuoteTags => Set<QuoteTag>();
    public DbSet<User> Users => Set<User>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var author = modelBuilder.Entity<Author>();
        author.ToTable("Authors");
        author.HasKey(x => x.Id);
        author.Property(x => x.Name).IsRequired().HasMaxLength(Author.NameMaxLength);
        author.HasIndex(x => x.Name).IsUnique();

        var quote = modelBuilder.Entity<Quote>();
        quote.ToTable("Quotes");
        quote.HasKey(x => x.Id);
        quote.Property(x => x.Text).IsRequired().HasMaxLength(Quote.TextMaxLength);
        quote.Property(x => x.IsDeleted).IsRequired();
        quote.Property(x => x.OwnerId).HasMaxLength(Quote.OwnerIdMaxLength); // null = created before ownership

        // The app always sets CreatedAt; the default only fills rows that existed before the column did.
        quote.Property(x => x.CreatedAt).IsRequired().HasDefaultValueSql("SYSUTCDATETIME()");

        // Authors are never deleted while they have quotes.
        quote.HasOne(x => x.Author)
            .WithMany()
            .HasForeignKey(x => x.AuthorId)
            .OnDelete(DeleteBehavior.Restrict);

        // "Each author's latest live quote": seek by AuthorId, rows already in CreatedAt DESC order,
        // soft-deleted rows left out. sql/04-author-stats.sql reads this index. Its leading column is
        // AuthorId, so it also serves the foreign key and EF creates no separate IX_Quotes_AuthorId.
        quote.HasIndex(x => new { x.AuthorId, x.CreatedAt })
            .IsDescending(false, true)
            .HasFilter("[IsDeleted] = 0")
            .HasDatabaseName("IX_Quotes_AuthorId_CreatedAt");

        // Soft-deleted quotes are invisible to every normal query.
        quote.HasQueryFilter(x => !x.IsDeleted);

        // Tags (Day 7 Piece 3): one row per (Category, Name).
        var tag = modelBuilder.Entity<Tag>();
        tag.ToTable("Tags");
        tag.HasKey(x => x.Id);
        tag.Property(x => x.Name).IsRequired().HasMaxLength(Tag.NameMaxLength);
        tag.Property(x => x.Category).IsRequired().HasMaxLength(Tag.CategoryMaxLength);
        tag.HasIndex(x => new { x.Category, x.Name }).IsUnique();

        // Quote <-> Tag, many-to-many. Deleting a quote or a tag removes its links.
        // The key (QuoteId, TagId) serves lookups by quote; IX_QuoteTags_TagId serves lookups by tag.
        var quoteTag = modelBuilder.Entity<QuoteTag>();
        quoteTag.ToTable("QuoteTags");
        quoteTag.HasKey(x => new { x.QuoteId, x.TagId });
        quoteTag.HasOne<Quote>().WithMany().HasForeignKey(x => x.QuoteId).OnDelete(DeleteBehavior.Cascade);
        quoteTag.HasOne<Tag>().WithMany().HasForeignKey(x => x.TagId).OnDelete(DeleteBehavior.Cascade);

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
