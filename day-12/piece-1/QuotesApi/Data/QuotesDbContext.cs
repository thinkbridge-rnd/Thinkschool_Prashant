// DbContext is the bridge between C# application and database.
using Microsoft.EntityFrameworkCore;
using QuotesApi.Models;

namespace QuotesApi.Data;

public class QuotesDbContext : DbContext
{
    public QuotesDbContext(DbContextOptions<QuotesDbContext> options) //DI base=DbContextOptions
        : base(options)
    {
    }

    public DbSet<Quote> Quotes => Set<Quote>();

    public DbSet<Author> Authors => Set<Author>();

    public DbSet<Category> Categories => Set<Category>();

    public DbSet<Tag> Tags => Set<Tag>();

    public DbSet<QuoteTag> QuoteTags => Set<QuoteTag>();

    public DbSet<User> Users => Set<User>();

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Category>(entity =>
        {
            entity.Property(category => category.Name).HasMaxLength(50).IsRequired();
            entity.HasIndex(category => category.Name).IsUnique();
        });

        modelBuilder.Entity<Tag>(entity =>
        {
            entity.Property(tag => tag.Name).HasMaxLength(50).IsRequired();

            // The same tag name may exist in two categories (that is what UNION de-duplicates),
            // but never twice inside one category.
            entity.HasIndex(tag => new { tag.CategoryId, tag.Name }).IsUnique();

            entity.HasOne(tag => tag.Category)
                .WithMany(category => category.Tags)
                .HasForeignKey(tag => tag.CategoryId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<QuoteTag>(entity =>
        {
            entity.HasKey(quoteTag => new { quoteTag.QuoteId, quoteTag.TagId });

            entity.HasOne<Quote>().WithMany().HasForeignKey(quoteTag => quoteTag.QuoteId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Tag>().WithMany().HasForeignKey(quoteTag => quoteTag.TagId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // Day 11 Task 2: covering index for "all quotes of these authors".
        // Key = AuthorId, so SQL Server SEEKS to one author's rows instead of scanning the table.
        // INCLUDE = the other columns the query reads, stored in the index leaf, so there is no
        // Key Lookup back to the clustered index for every row. It replaces the plain FK index
        // IX_Quotes_AuthorId (same key column), so the foreign key is still indexed.
        modelBuilder.Entity<Quote>(entity =>
        {
            entity.HasIndex(quote => quote.AuthorId)
                .IncludeProperties(quote => new { quote.CreatedAt, quote.OwnerId, quote.Text })
                .HasDatabaseName("IX_Quotes_AuthorId_Covering");
        });

        modelBuilder.Entity<Author>(entity =>
        {
            entity.Property(author => author.Name)
                .UseCollation("SQL_Latin1_General_CP1_CI_AS") // "Twain" and "twain" are one author
                .HasMaxLength(Quote.AuthorMaxLength)
                .IsRequired();

            entity.HasIndex(author => author.Name).IsUnique();

            entity.HasMany(author => author.Quotes)
                .WithOne(quote => quote.Author)
                .HasForeignKey(quote => quote.AuthorId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<User>(entity =>
        {
            entity.Property(user => user.Email)
                // Case-insensitive, accent-sensitive. Explicit (not left to the server default) so
                // "Alice@x.com" and "alice@x.com" can never be two accounts, on any server.
                .UseCollation("SQL_Latin1_General_CP1_CI_AS")
                // SQL Server cannot put a unique index on nvarchar(max); 254 is the max email length.
                .HasMaxLength(254)
                .IsRequired();

            entity.Property(user => user.PasswordHash)
                .IsRequired();

            entity.HasIndex(user => user.Email)
                .IsUnique();
        });

        modelBuilder.Entity<RefreshToken>(entity =>
        {
            entity.HasKey(token => token.TokenHash);

            entity.Property(token => token.TokenHash)
                .HasColumnName("Token")
                .HasMaxLength(64)
                .IsRequired();

            entity.Property(token => token.ReplacedByTokenHash)
                .HasColumnName("ReplacedByToken")
                .HasMaxLength(64);

            entity.Property(token => token.ExpiresAt)
                .HasConversion(
                    expiresAt => expiresAt.ToUnixTimeMilliseconds(),
                    unixTime => DateTimeOffset.FromUnixTimeMilliseconds(unixTime))
                .IsRequired();

            entity.HasOne<User>()
                .WithMany()
                .HasForeignKey(token => token.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(token => token.UserId);
            entity.HasIndex(token => token.FamilyId);
        });
    }
}
