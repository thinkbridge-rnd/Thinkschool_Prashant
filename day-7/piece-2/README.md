# Day 7 Piece 2: Window functions

Covers ROW_NUMBER, RANK, LAG/LEAD, and a running total with `SUM() OVER (ORDER BY ...)`.
The task: per author, return each quote with a running count and the gap in days since their previous quote, using LAG.

This piece uses the same `QuotesApi` and local `QuotesDay7` database as Piece 1. It has no schema or API changes; only the SQL is new.

## Run it

From `day-7\piece-2`, once the database exists (see Piece 1's README, `dotnet ef database update`):

```powershell
sqlcmd -S "localhost\SQLEXPRESS" -d QuotesDay7 -E -i sql\01-seed.sql                       # seed data (safe to rerun)
sqlcmd -S "localhost\SQLEXPRESS" -d QuotesDay7 -E -W -i sql\02-window-functions.sql        # ROW_NUMBER, RANK, LAG/LEAD, running total
sqlcmd -S "localhost\SQLEXPRESS" -d QuotesDay7 -E -W -i sql\03-running-count-and-gap.sql   # the task
```

| Script | What it shows |
|---|---|
| `sql/02-window-functions.sql` | 1. ROW_NUMBER and RANK side by side on each author's quotes · 2. RANK of authors by quote count · 3. LAG/LEAD for the previous and next quote time · 4. a running total of quotes by day with `SUM(COUNT(*)) OVER (ORDER BY day)` |
| `sql/03-running-count-and-gap.sql` | **The task** |

## The task: running count and gap since the previous quote

```sql
SELECT a.Name AS Author,
       q.Id   AS QuoteId,
       q.CreatedAt,
       COUNT(*) OVER (PARTITION BY q.AuthorId
                      ORDER BY q.CreatedAt, q.Id
                      ROWS BETWEEN UNBOUNDED PRECEDING AND CURRENT ROW) AS RunningCount,
       DATEDIFF(DAY,
                LAG(q.CreatedAt) OVER (PARTITION BY q.AuthorId ORDER BY q.CreatedAt, q.Id),
                q.CreatedAt)                                          AS DaysSincePrevious,
       q.Text
FROM dbo.Quotes AS q
INNER JOIN dbo.Authors AS a ON a.Id = q.AuthorId
WHERE q.IsDeleted = 0
ORDER BY a.Name, q.CreatedAt, q.Id;
```

- **`PARTITION BY AuthorId`** restarts the count and the LAG for each author.
- **`ORDER BY CreatedAt, Id`**: Id breaks ties on `CreatedAt`, so the order, and with it the "previous" quote, is always the same.
- **`ROWS BETWEEN UNBOUNDED PRECEDING AND CURRENT ROW`** is needed. Without a frame, SQL Server uses `RANGE`, which treats tied rows as one step. Marcus Aurelius's two quotes at `2026-11-30 10:00` would then both show 3 instead of 2 and 3.
- **`LAG(CreatedAt)`** is the previous quote's time in the same window. It is NULL for an author's first quote, so the gap is NULL too.
- **`DATEDIFF(DAY, ...)`** counts calendar days crossed. Two quotes on the same day show 0.
- **Soft-deleted quotes are filtered out**, so they neither count nor act as the "previous" quote.

### Sample rows

From the local `QuotesDay7` database. Excerpt; text shortened:

| Author | QuoteId | CreatedAt | RunningCount | DaysSincePrevious | Text |
|---|---|---|---|---|---|
| Albert Einstein | 33 | 2026-12-14 12:06:23.26 | 1 | NULL | Imagination is more important than knowledge. |
| Albert Einstein | 36 | 2026-12-14 12:06:36.72 | 2 | 0 | Imagination is more important than knowledge. |
| Albert Einstein | 39 | 2026-12-14 12:07:36.88 | 3 | 0 | Imagination is more important than knowledge. |
| … | | | | | |
| Albert Einstein | 99 | 2026-12-14 12:13:15.99 | 11 | 0 | Imagination is more important than knowledge. |
| Epictetus | 94 | 2026-07-12 14:20:00 | 1 | NULL | Wealth consists not in having great possessions… |
| Marcus Aurelius | 91 | 2026-08-05 07:00:00 | 1 | NULL | The happiness of your life depends upon… |
| Marcus Aurelius | 92 | 2026-11-30 10:00:00 | 2 | 117 | Waste no more time arguing what a good man should be… |
| Marcus Aurelius | 93 | 2026-11-30 10:00:00 | 3 | 0 | You have power over your mind, not outside events. |
| Seneca | 87 | 2026-09-01 08:00:00 | 1 | NULL | Luck is what happens when preparation meets opportunity. |
| Seneca | 88 | 2026-10-15 09:30:00 | 2 | 44 | We suffer more often in imagination than in reality. |
| Seneca | 89 | 2026-11-20 18:45:00 | 3 | 36 | While we wait for life, life passes. |

What the rows show:
- Every author's first quote has `DaysSincePrevious` NULL: LAG has no previous row.
- Marcus Aurelius 92 and 93 share a `CreatedAt`. The running count still goes 2, then 3 (ROWS frame plus Id as tie-breaker), and the gap between them is 0.
- Seneca has a fourth quote, created 2026-12-01, which is soft-deleted. It doesn't appear, isn't counted, and isn't the "previous" quote for anything.

## ROW_NUMBER vs RANK, from `02-window-functions.sql`

The same tie, seen through the two numbering functions (newest first):

| Author | QuoteId | CreatedAt | ROW_NUMBER | RANK |
|---|---|---|---|---|
| Marcus Aurelius | 93 | 2026-11-30 10:00:00 | 1 | 1 |
| Marcus Aurelius | 92 | 2026-11-30 10:00:00 | 2 | 1 |
| Marcus Aurelius | 91 | 2026-08-05 07:00:00 | 3 | 3 |

ROW_NUMBER always gives unique numbers. RANK gives tied rows the same rank and then skips a number (1, 1, 3).
