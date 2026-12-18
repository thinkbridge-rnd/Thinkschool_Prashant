# Profile a Slow Endpoint

## 1. Created a slow endpoint

Added an endpoint in **QuoteEndpointExtensions.cs** -> calls **Slow** in **QuoteRepository** that fetches authors and then fetches quotes for each author separately inside a foreach loop.

`GET /api/quotes/slow-quotes?count=N` loads N authors (default 100, allowed 1 to 200), so one request runs 1 + N SQL queries.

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

This creates an N+1 query problem: 101 SQL queries are executed for a request with the default 100 authors.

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

Database: `QuotesDay11Task1` (SQL Server Express, `localhost\SQLEXPRESS`).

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

## 4. Load testing using k6

Installed k6 and created a `load-test.js` file.

Configured 5 virtual users for 1 minute and checked whether each request returned status code 200.

The traffic is mixed, like real users:
- 95% of requests ask for 25 authors (`?count=25`, 26 queries).
- 5% (1 in 20) ask for all 200 authors (`?count=200`, 201 queries).

Every request is an N+1. The large ones are what make the slow tail (P99).

- P50/P95/P99 are calculated from **successful (200) responses only**. A failed request can return in a few milliseconds, and mixing those in makes P50 look fast when nothing worked.
- If more than 1% of requests fail, the script prints `INVALID RUN`, and those numbers are not used.
- At the end it prints a P50/P95/P99 table.

```powershell
k6 run load-test.js
```

Before the load test, the API was started with EF Core's per-statement SQL log turned off. Printing 101 statements per request to the console makes every request wait for the console, so the test would measure the logging instead of the endpoint:

```powershell
${env:Serilog__MinimumLevel__Override__Microsoft.EntityFrameworkCore.Database.Command} = "Warning"
dotnet run
```

## 5. Baseline results

Mixed traffic (95% `count=25`, 5% `count=200`), 5 virtual users, 1 minute:

| Metric | Result |
|---|---:|
| Virtual users | 5 |
| Test duration | 1 minute |
| Total requests | 997 |
| Successful requests | 997 |
| Failed requests | 0 |
| Average response time | 302.71 ms |
| Minimum response time | 158.39 ms |
| P50 | 220.64 ms |
| P95 | 397.35 ms |
| P99 | 1.94 s |
| Maximum response time | 2.35 s |

**Reading it:**
- **P50 (220.64 ms):** the typical request, which asks for 25 authors and runs 26 queries.
- **P99 (1.94 s):** the slow tail. These are the requests for all 200 authors, which run 201 queries each. Because of the N+1, the time grows with the number of authors.

Measured after restarting SQL Server and freeing memory, with the `IX_Quotes_AuthorId` index still in place, so these numbers show the cost of the N+1 alone.

**Uniform run, for comparison:** with every request at the default 100 authors (101 queries, 10,000 rows, about 1.4 MB of JSON), all requests did the same work. The result was P50 1.24 s, P95 1.53 s and P99 1.68 s, so P50 and P99 were close.

**Notes on earlier runs:**
- **About 40 s per request:** a `Console.WriteLine(query.ToQueryString())` inside the loop, plus the Debug SQL log, made every request wait for the console. I removed the `Console.WriteLine`.
- **Failed run with P50 ≈ 24 ms:** all requests failed. SQL Server had run out of memory (error 701, "insufficient system memory"), and the fast errors were counted as response times.
- **Run with P50 8.62 s / P99 15.09 s:** SQL Server was starved of memory (paged out to disk), so every query waited. After restarting SQL Server and freeing memory, the same test gave P50 1.24 s.
- **Before measuring:** close memory-heavy apps first, and treat a run with failed requests as invalid.

## 6. Offending SQL

The following SQL represents the query executed repeatedly for each author.

```sql
SELECT Id, AuthorId, CreatedAt, [Text], OwnerId
FROM dbo.Quotes
WHERE AuthorId = @authorId;
```

As EF Core logs it (one request = 1 authors query + 100 of these):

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
![plan](https://raw.githubusercontent.com/thinkbridge-rnd/ThinkSchool_OmKadu/main/day-11/Piece-1/QuotesApi/Plan.png)

Without the AuthorId index, SQL Server may perform a Clustered Index Scan instead of an Index Seek.

## 8. Two biggest problems

- N+1 query problem: one query per author, so 101 database queries for 100 authors, causing unnecessary database round trips. The cost grows with the number of authors. A request for 25 authors takes about 220 ms (P50), and one for 200 authors about 2 s (P99).
- Missing index on AuthorId: Without a suitable index, SQL Server may repeatedly scan the Quotes table to find matching records. That scan would then run 100 times per request, because of the N+1.

## Conclusion

Learned how to profile a slow endpoint using k6, measure p50 and p99 response times and identify database performance problems. The baseline results will be used to compare performance after optimizing the endpoint.
