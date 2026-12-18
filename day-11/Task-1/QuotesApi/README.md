# Profile a Slow Endpoint

## 1. Created a slow endpoint

Added an endpoint in **QuoteEndpointExtensions.cs** -> calls **Slow** in **QuoteRepository** that fetches authors and then fetches quotes for each author separately inside a foreach loop.

`GET /api/quotes/slow-quotes?count=N` loads N authors (default 100, allowed 1 to 200).

```csharp
var authors = await _context.Authors
    .AsNoTracking()
    .OrderBy(a => a.Name)
    .Take(authorCount)
    .ToListAsync(cancellationToken);

var result = new List<AuthorWithQuotes>();

foreach (var author in authors)
{
    var quotes = await _context.Quotes
        .AsNoTracking()
        .Where(q => q.AuthorId == author.Id)
        .ToListAsync(cancellationToken);

    result.Add(new AuthorWithQuotes(
        author.Name,
        quotes.Select(q => new QuoteResponse(
            q.Id, author.Name, q.Text,
            q.CreatedAt, q.OwnerId)).ToList()));
}
```

This creates an N+1 query problem: 1 query for the authors + 1 query per author. With 100 authors, 101 SQL queries are executed for one request.

## 2. Added sample data

Inserted 200 authors and 100 quotes for each author to increase the dataset.

```sql
DECLARE @NewAuthors TABLE (Id INT);
DECLARE @OwnerId INT = 1;

;WITH Tally AS (
    SELECT TOP (200)
        ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS n
    FROM sys.all_objects
)
INSERT INTO Authors (Name)
OUTPUT inserted.Id INTO @NewAuthors(Id)
SELECT CONCAT('LoadTest Author ', n)
FROM Tally;

;WITH Tally AS (
    SELECT TOP (100)
        ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS n
    FROM sys.all_objects
)
INSERT INTO Quotes (AuthorId, CreatedAt, [Text], OwnerId)
SELECT a.Id,
       GETUTCDATE(),
       CONCAT('Sample quote ', t.n, ' by author ', a.Id),
       @OwnerId
FROM @NewAuthors a
CROSS JOIN Tally t;
```

Verified the total records.

```sql
SELECT COUNT(*) FROM Authors;
SELECT COUNT(*) FROM Quotes;
```

- Total authors: 200
- Total quotes: 20000
- Database: `QuotesDay11Task1` on `localhost\SQLEXPRESS`

## 3. Checked indexes

```sql
EXEC sp_helpindex 'dbo.Quotes';
```

Existing indexes:

- PK_Quotes - Clustered index on Id.
- IX_Quotes_AuthorId - Non-clustered index on AuthorId.

SQL used to remove the AuthorId index for testing without an index:

```sql
DROP INDEX IF EXISTS IX_Quotes_AuthorId
ON dbo.Quotes;
```

After this, only `PK_Quotes` is left.

## 4. Load testing using k6

Installed k6 and created a `load-test.js` file.

- 5 virtual users for 1 minute.
- Mixed traffic, like real users:
  - 95% of requests ask for 25 authors (`?count=25`, 26 queries).
  - 5% (1 in 20) ask for all 200 authors (`?count=200`, 201 queries).
- Checks that every request returns status code 200.
- P50/P95/P99 are taken from successful responses only. If more than 1% of requests fail, the script prints `INVALID RUN`.

Started the API with the EF Core SQL log turned off, because printing every SQL statement to the console slows every request down:

```powershell
cd D:\thinkSchool\day-11\Task-1\QuotesApi
${env:Serilog__MinimumLevel__Override__Microsoft.EntityFrameworkCore.Database.Command} = "Warning"
dotnet run
```

Ran the load test in a second terminal:

```powershell
k6 run load-test.js
```

## 5. Baseline results

Measured without the AuthorId index (only `PK_Quotes`), so both problems are present: N+1 and missing index.

| Metric | Result |
|---|---:|
| Virtual users | 5 |
| Test duration | 1 minute |
| Total requests | 707 |
| Average response time | 429.02 ms |
| Minimum response time | 163.10 ms |
| P50 | 319.18 ms |
| P95 | 1.24 s |
| P99 | 2.69 s |
| Maximum response time | 3.28 s |

- **P50 (319.18 ms):** a typical request, which asks for 25 authors and runs 26 queries. Each query scans the whole Quotes table.
- **P99 (2.69 s):** the slow requests, which ask for all 200 authors and run 201 queries, so 200 full scans. Because of the N+1, the time grows with the number of authors.

An earlier run with the same traffic gave P50 220.64 ms and P99 1.94 s.

For comparison, when every request asked for 100 authors (101 queries), all requests did the same work. That run gave P50 1.24 s and P99 1.68 s, which were close together.

## 6. Offending SQL

The following SQL represents the query executed repeatedly for each author.

```sql
SELECT Id, AuthorId, CreatedAt, [Text], OwnerId
FROM dbo.Quotes
WHERE AuthorId = @authorId;
```

As EF Core logs it (one request = 1 authors query + 1 of these per author):

```sql
SELECT TOP(@p) [a].[Id], [a].[Name]
FROM [Authors] AS [a]
ORDER BY [a].[Name]

SELECT [q].[Id], [q].[AuthorId], [q].[CreatedAt], [q].[OwnerId], [q].[Text]
FROM [Quotes] AS [q]
WHERE [q].[AuthorId] = @author_Id
```

Instead of fetching all the required quotes together, a separate query is executed for every author.

## 7. Execution plan

SQL used to check logical reads, execution time and the execution plan:

```sql
SET STATISTICS IO ON;
SET STATISTICS TIME ON;
SET STATISTICS XML ON;

SELECT Id, AuthorId, CreatedAt, [Text], OwnerId
FROM dbo.Quotes
WHERE AuthorId = 50;

SET STATISTICS XML OFF;
```

Result, without the AuthorId index:

| Item | Value |
|---|---|
| Operator | Clustered Index Scan on `PK_Quotes` |
| Rows read | 20,000 (the whole table) |
| Rows returned | 100 |
| Logical reads | 265 pages |

SQL Server reads the whole Quotes table to find one author's 100 quotes. Because of the N+1, this full scan runs once for every author in the request: 25 times for a typical request and 200 times for the largest.

## 8. Two biggest problems

- N+1 query problem: one query per author, so 101 database queries for 100 authors, causing unnecessary database round trips. The cost grows with the number of authors. A request for 25 authors takes about 319 ms (P50), and one for 200 authors about 2.7 s (P99).
- Missing index on AuthorId: without an index on AuthorId, each of those queries scans the whole Quotes table (20,000 rows, 265 pages) to return 100 rows.

## Conclusion

Learned how to profile a slow endpoint using k6, measure p50 and p99 response times and identify database performance problems. The baseline results will be used to compare performance after optimizing the endpoint.
