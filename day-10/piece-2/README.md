# Day 10 Piece 2: Projections and client-side evaluation in EF Core

> Read only what you need, and filter in the database, not in C#. Compare a full-entity query with a projection, show a client-side evaluation mistake (load everything, then filter in memory), and fix it so the filter runs in SQL Server. Prove each one with the SQL that EF Core logs.

This builds on [Day 10 Piece 1](../piece-1/README.md) (change tracker + `AsNoTracking`). It uses the same `QuotesDay10` database with 10,000 quotes.

Stack: .NET 10, EF Core 10, SQL Server 2022 Express (`localhost\SQLEXPRESS`).

---

## The concepts

### 1. Projection: select only the columns you need
A normal entity query reads **every column** of the table:
```csharp
_db.Quotes.ToListAsync();          // SELECT Id, Author, Category, CreatedAt, Text ...
```
A **projection** uses `Select(...)` to build a smaller object (a DTO). EF Core then puts **only those columns** in the SQL:
```csharp
_db.Quotes.Select(q => new QuoteDto { Id = q.Id, Author = q.Author, Text = q.Text });
                                   // SELECT Id, Author, Text ...
```
Why it helps:
- less data read from disk and sent over the network
- smaller objects in memory, and a smaller JSON response
- the API never exposes columns the client shouldn't see
- DTOs are **never tracked** by the change tracker (Piece 1), so there's no tracking cost even without `AsNoTracking()`

### 2. Client-side evaluation: the hidden performance bug
EF Core turns your LINQ into SQL **only up to the point where the query is executed**. After `ToList()` / `ToListAsync()` the data is already in memory, so every `Where`, `Select` or `OrderBy` after that runs in **C#**, not in the database.

```csharp
// BAD: ToListAsync() runs first -> loads ALL 10,000 rows -> then filters in C#
var all = await _db.Quotes.ToListAsync();
var result = all.Where(q => q.Author.StartsWith("Author 1"));

// GOOD: Where is part of the query -> SQL Server filters -> only matching rows come back
var result = await _db.Quotes.Where(q => q.Author.StartsWith("Author 1")).ToListAsync();
```

Both return the same rows, so the bug is easy to miss. It only shows up as slowness and memory use once the table grows. The **SQL log** is how you catch it: if the `WHERE` you wrote in C# is missing from the SQL, the filter ran on the client.

> Since EF Core 3.0, EF **throws** if it can't translate a filter to SQL (for example, a call to your own C# method inside `Where`), instead of quietly evaluating it on the client. Only the final `Select` may run client-side. So the usual way this bug happens today is the one shown here: **an early `ToList()` / `AsEnumerable()`**.

### 3. Logging the SQL EF Core generates
[Program.cs](QuotesApi/Program.cs) turns on SQL logging:
```csharp
options.LogTo(Console.WriteLine, LogLevel.Information);   // print every SQL command
if (builder.Environment.IsDevelopment())
{
    options.EnableSensitiveDataLogging();   // show parameter values (dev only)
    options.EnableDetailedErrors();
}
```
Every request then prints the exact SQL it ran, which is the evidence used below.

---

## Folder structure

```
day-10/piece-2/
└── QuotesApi/
    ├── Controllers/QuotesController.cs   the 4 test endpoints (+ get by id, update)
    ├── Data/QuotesDbContext.cs
    ├── DTOs/QuoteDto.cs                  Id, Author, Text: the projection target
    ├── Models/Quote.cs                   Id, Author, Text, Category, CreatedAt
    ├── Migrations/                       creates the Quotes table
    ├── appsettings.json                  connection string
    ├── Program.cs                        SQL logging + migrations on start
    └── QuotesApi.csproj
```

## Endpoints

| # | URL | What it does |
|---|---|---|
| 1 | `GET /api/quotes?take=10` | **Original query.** Full `Quote` entity, all 5 columns |
| 2 | `GET /api/quotes/projection?take=10` | **Projection.** Only `Id`, `Author`, `Text` into `QuoteDto` |
| 3 | `GET /api/quotes/client-evaluation/bad` | **Client-side evaluation.** Loads all quotes, then filters `Author` starting with "Author 1" in C# |
| 4 | `GET /api/quotes/client-evaluation/fixed` | **Fixed.** The same filter inside the query, so SQL Server does it |
| – | `GET /api/quotes/{id}` | One quote, `AsNoTracking` |
| – | `PUT /api/quotes/{id}` | Update text. Tracking stays **on** because we save |

---

## Steps to run

Prerequisites: .NET 10 SDK, SQL Server Express (`localhost\SQLEXPRESS`), and the `QuotesDay10` database with 10,000 quotes.

**1. Make sure the data exists.** The seed scripts are in Piece 1 (skip this if you already ran it there):
```powershell
cd D:\thinkSchool\day-10\piece-1
sqlcmd -S "localhost\SQLEXPRESS" -E -l 60 -i sql\01-seed-benchmark-data.sql
sqlcmd -S "localhost\SQLEXPRESS" -E -l 60 -i sql\02-check-record-count.sql     # expect 10000
```

**2. Start the API**
```powershell
cd D:\thinkSchool\day-10\piece-2\QuotesApi
dotnet run --urls http://localhost:5000
```
Wait for `Now listening on: http://localhost:5000`. The migration check runs first and prints `No migrations were applied. The database is already up to date.`

**3. Open these URLs in the browser** (or use `curl.exe`) and watch the SQL in the terminal after each one:
```
http://localhost:5000/api/quotes?take=10
http://localhost:5000/api/quotes/projection?take=10
http://localhost:5000/api/quotes/client-evaluation/bad
http://localhost:5000/api/quotes/client-evaluation/fixed
```

**4. Stop the API** with `Ctrl+C`.

---

## Results (my run)

### Test 1: original query (full entity)
`http://localhost:5000/api/quotes?take=10`
```sql
Executed DbCommand (26ms) [Parameters=[@p='?' (DbType = Int32)], CommandType='Text', CommandTimeout='30']
SELECT TOP(@p) [q].[Id], [q].[Author], [q].[Category], [q].[CreatedAt], [q].[Text]
FROM [Quotes] AS [q]
ORDER BY [q].[Id]
```
All **5 columns** are read. `TOP(@p)`, `ORDER BY` and `take=10` all run in SQL.

### Test 2: projection (only 3 columns)
`http://localhost:5000/api/quotes/projection?take=10`
```sql
Executed DbCommand (3ms) [Parameters=[@p='?' (DbType = Int32)], CommandType='Text', CommandTimeout='30']
SELECT TOP(@p) [q].[Id], [q].[Author], [q].[Text]
FROM [Quotes] AS [q]
ORDER BY [q].[Id]
```
Only **`Id`, `Author`, `Text`**. `Category` and `CreatedAt` are never read from the database.

### Test 3: client-side evaluation (bad)
`http://localhost:5000/api/quotes/client-evaluation/bad`
```sql
Executed DbCommand (12ms) [Parameters=[], CommandType='Text', CommandTimeout='30']
SELECT [q].[Id], [q].[Author], [q].[Category], [q].[CreatedAt], [q].[Text]
FROM [Quotes] AS [q]
```
**There is no `WHERE`, no `TOP` and no `ORDER BY`.** SQL Server sends **all 10,000 rows with all 5 columns** to the API. The `StartsWith("Author 1")` filter and the projection to `QuoteDto` then run in C#, and 8,900 of the loaded rows are thrown away.

### Test 4: fixed query (database-side filtering)
`http://localhost:5000/api/quotes/client-evaluation/fixed`
```sql
Executed DbCommand (3ms) [Parameters=[], CommandType='Text', CommandTimeout='30']
SELECT [q].[Id], [q].[Author], [q].[Text]
FROM [Quotes] AS [q]
WHERE [q].[Author] LIKE N'Author 1%'
ORDER BY [q].[Id]
```
EF Core translated `StartsWith("Author 1")` into **`LIKE N'Author 1%'`**. Only the matching rows, and only 3 columns, leave SQL Server.

### Side by side

| Test | Columns read | Rows read from DB | Rows returned | Filter runs in | Response size | DB time (log) |
|---|---:|---:|---:|---|---:|---:|
| 1. Original (`take=10`) | 5 | 10 | 10 | SQL | 1,688 B | 26 ms |
| 2. Projection (`take=10`) | **3** | 10 | 10 | SQL | **1,154 B (−32%)** | 3 ms |
| 3. Client evaluation (bad) | 5 | **10,000** | 1,100 | **C# memory** | 133,857 B | 12 ms |
| 4. Fixed | **3** | **1,100** | 1,100 | **SQL** (`LIKE`) | 133,857 B | 3 ms |

Rows and response sizes were measured with `curl` against my local run. The DB times are from single requests, so read them as rough.

What the table shows:
- **Tests 3 and 4 return exactly the same 1,100 quotes and the same JSON**, so the difference is invisible to the caller. Only the SQL log reveals that Test 3 loaded **9× more rows** (10,000 vs 1,100), plus 2 extra columns, and discarded them in memory. On a table with millions of rows this is the difference between milliseconds and an out-of-memory error.
- Test 2 sends about a third less data than Test 1 for the same 10 rows. The saving grows with the number and size of the columns you skip.
- Why 1,100 rows? `StartsWith("Author 1")` matches `Author 1` **and** `Author 10` to `Author 19`: 11 authors × 100 quotes each.

---

## Notes from the run

- **Each SQL command appears twice in the console.** `options.LogTo(Console.WriteLine, ...)` prints it once, and ASP.NET Core's default logger (category `Microsoft.EntityFrameworkCore.Database.Command`) prints it again. That's harmless. To keep one copy, remove `LogTo(...)`, or set `"Microsoft.EntityFrameworkCore": "Warning"` under `Logging:LogLevel` in `appsettings.json`.
- **Parameter values show as `'?'`** (`@p='?'`). `EnableSensitiveDataLogging()` is only switched on in **Development**, and `dotnet run --urls ...` started the app as `Hosting environment: Production`. To see real values locally, run with `$env:ASPNETCORE_ENVIRONMENT = "Development"`. Never turn this on in production, because it logs data.
- At startup EF Core 10 takes a lock (`sp_getapplock '__EFMigrationsLock'`) before checking migrations. That's EF Core 9+ behaviour, so two app instances starting together don't apply the same migration twice.

## Rules I'm taking away

1. **Filter, sort and page before `ToList()`** (`Where`, `OrderBy`, `Skip`, `Take`). Anything after `ToList()` runs in C#.
2. **Project to a DTO** with `Select` when you don't need the whole entity. It reads fewer columns, and DTOs are never tracked.
3. **Use `AsNoTracking()` on reads that return entities** (Piece 1). Keep tracking when you update and call `SaveChanges()`.
4. **Check the SQL log.** If a filter you wrote in C# has no matching `WHERE` in the SQL, it ran on the client.
