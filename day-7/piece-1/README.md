# Day 7 Piece 1: Joins and CTEs at depth

The task: in one statement, return every author with their quote count and their most recent quote,
using a CTE rather than a correlated subquery in the SELECT.

This piece starts from the Day 5 Piece 6 QuotesApi with the Azure files removed (`infra/`, `azure.yaml`,
`.azure/`, KQL queries, smoke-test script, tests). It runs against a local SQL Server Express database
named `QuotesDay7`, so the Day 5 `QuotesApi` database is left alone.

## Schema change

Before this piece, `Quotes.Author` was a text column and nothing recorded when a quote was written.
That left no second table to join to and nothing to define "most recent".

```
Authors (Id PK, Name UNIQUE)  1 ──── *  Quotes (Id PK, AuthorId FK, Text, CreatedAt, IsDeleted, OwnerId)
```

| File | Change |
|---|---|
| `QuotesApi/Domain/Author.cs` | New entity |
| `QuotesApi/Domain/Quote.cs` | `Author` text becomes `AuthorId` plus an `Author` navigation property; adds `CreatedAt` |
| `QuotesApi/Infrastructure/QuotesDbContext.cs` | `Authors` table, unique `Name`, foreign key, filtered index `IX_Quotes_AuthorId_CreatedAt` |
| `QuotesApi/Infrastructure/QuoteRepository.cs` | Reads `Include` the author; `AddAsync` reuses an existing author with the same name |
| `QuotesApi/Extensions/QuoteEndpointExtensions.cs` | Passes `IClock.UtcNow` as `CreatedAt`; responses use `Author.Name` |
| `QuotesApi/Migrations/*_AddAuthorsAndCreatedAt.cs` | Edited by hand: moves the existing author names into `Authors` before dropping the old column |
| `QuotesApi/appsettings.Development.json` | Connection string for the local `QuotesDay7` database |

The API contract is unchanged: requests and responses still carry `author` as a string.

## Run it

```powershell
cd day-7\piece-1\QuotesApi

# Create QuotesDay7 and apply both migrations
$env:ASPNETCORE_ENVIRONMENT = "Development"
dotnet ef database update

cd ..
sqlcmd -S "localhost\SQLEXPRESS" -d QuotesDay7 -E -i sql\01-seed.sql
sqlcmd -S "localhost\SQLEXPRESS" -d QuotesDay7 -E -i sql\04-author-stats.sql   # the task
sqlcmd -S "localhost\SQLEXPRESS" -d QuotesDay7 -E -i sql\02-joins.sql
sqlcmd -S "localhost\SQLEXPRESS" -d QuotesDay7 -E -i sql\03-recursive-cte.sql
```

Every script sets `QUOTED_IDENTIFIER ON`. A filtered index needs it for writes (the seed's DELETE
fails with Msg 1934 without it), and `sqlcmd` defaults it to OFF. SSMS and the API (SqlClient) set it ON.

To run the API fully locally: user secrets (shared with Day 5) set `KeyVault:Uri`, which makes
startup contact Azure Key Vault. Clear it for this process:

```powershell
$env:KeyVault__Uri = ""
dotnet run --project QuotesApi
```

## The scripts

| Script | What it covers |
|---|---|
| `sql/01-seed.sql` | Authors and quotes chosen to catch the usual mistakes (see below). Safe to run again. |
| `sql/02-joins.sql` | INNER, LEFT, anti-join, CROSS JOIN, and three mistakes: a right-side filter in WHERE, `COUNT(*)` after a LEFT JOIN, and fan-out |
| `sql/03-recursive-cte.sql` | Numbers, a month calendar (cross-joined with authors, then left-joined to quotes), and a chain walk that combines a non-recursive and a recursive CTE |
| `sql/04-author-stats.sql` | **The task** |

### The task query

```sql
WITH AuthorQuotes AS (
    SELECT q.AuthorId, q.Id, q.Text, q.CreatedAt,
           COUNT(*)     OVER (PARTITION BY q.AuthorId)                                     AS QuoteCount,
           ROW_NUMBER() OVER (PARTITION BY q.AuthorId ORDER BY q.CreatedAt DESC, q.Id DESC) AS rn
    FROM dbo.Quotes AS q
    WHERE q.IsDeleted = 0
)
SELECT a.Id AS AuthorId, a.Name AS Author,
       COALESCE(aq.QuoteCount, 0) AS QuoteCount,
       aq.Id AS LatestQuoteId, aq.Text AS LatestQuote, aq.CreatedAt AS LatestQuoteAt
FROM dbo.Authors AS a
LEFT JOIN AuthorQuotes AS aq ON aq.AuthorId = a.Id AND aq.rn = 1
ORDER BY QuoteCount DESC, a.Name;
```

- **One pass over Quotes.** Both window functions share `PARTITION BY AuthorId`. A correlated subquery
  would instead probe Quotes once per author for each column it returns.
- **`Id DESC` breaks ties.** Two quotes with the same `CreatedAt` still give exactly one "latest".
- **`LEFT JOIN` with `rn = 1` in `ON`.** Authors with no live quotes stay in the result with
  `QuoteCount` 0. Putting `rn = 1` in `WHERE` would drop them.
- **`IsDeleted = 0` as a literal.** This matches the filtered index
  `(AuthorId, CreatedAt DESC) WHERE IsDeleted = 0`.

### Result on the seed data

| Author | QuoteCount | LatestQuote | Why it matters |
|---|---|---|---|
| Marcus Aurelius | 3 | "You have power over your mind…" (Id 10) | Two quotes share a `CreatedAt`; the higher Id wins |
| Seneca | 3 | "While we wait for life, life passes." | His newest quote is soft-deleted, so the newest live one wins |
| Epictetus | 1 | "Wealth consists not in…" | |
| Ada Lovelace | 0 | NULL | Has no quotes: kept by the LEFT JOIN |
| Grace Hopper | 0 | NULL | Has only a deleted quote: 0, not 1 |
