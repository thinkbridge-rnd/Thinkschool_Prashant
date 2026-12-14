/*
    Day 7 Piece 1: recursive CTEs.

        sqlcmd -S "localhost\SQLEXPRESS" -d QuotesDay7 -E -i sql\03-recursive-cte.sql

    A recursive CTE has two parts joined by UNION ALL:
      - the anchor member runs once and gives the first rows;
      - the recursive member refers to the CTE itself and runs again on the rows the last step made,
        until it returns no rows.
    SQL Server stops at 100 levels unless OPTION (MAXRECURSION n) says otherwise (0 = no limit).
*/
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON; -- required by the filtered index IX_Quotes_AuthorId_CreatedAt (sqlcmd defaults it to OFF)

-------------------------------------------------------------------------------
-- 1. The smallest one: the numbers 1 to 10.
-------------------------------------------------------------------------------
PRINT '1. Numbers 1..10';
WITH Numbers AS (
    SELECT 1 AS n                 -- anchor
    UNION ALL
    SELECT n + 1 FROM Numbers     -- recursive member
    WHERE n < 10                  -- the stop condition: without it, recursion runs into MAXRECURSION
)
SELECT n FROM Numbers;

-------------------------------------------------------------------------------
-- 2. A calendar: one row per month, the six months up to this one.
--    Then CROSS JOIN authors x months and LEFT JOIN the quotes, so months with nothing still show 0.
--    GROUP BY alone could never return a month that has no rows.
-------------------------------------------------------------------------------
PRINT '2. Live quotes per author per month, empty months included';
DECLARE @thisMonth date = DATEFROMPARTS(YEAR(SYSUTCDATETIME()), MONTH(SYSUTCDATETIME()), 1);

WITH Months AS (
    SELECT DATEADD(MONTH, -5, @thisMonth) AS MonthStart
    UNION ALL
    SELECT DATEADD(MONTH, 1, MonthStart) FROM Months
    WHERE MonthStart < @thisMonth
)
SELECT a.Name AS Author,
       FORMAT(m.MonthStart, 'yyyy-MM') AS [Month],
       COUNT(q.Id) AS Quotes
FROM Months AS m
CROSS JOIN dbo.Authors AS a
LEFT JOIN dbo.Quotes AS q
       ON q.AuthorId = a.Id
      AND q.IsDeleted = 0
      AND q.CreatedAt >= m.MonthStart                   -- a range, not MONTH(q.CreatedAt) = ...:
      AND q.CreatedAt <  DATEADD(MONTH, 1, m.MonthStart) -- a function on the column would stop index use
GROUP BY a.Name, m.MonthStart
ORDER BY a.Name, m.MonthStart
OPTION (MAXRECURSION 24);

-------------------------------------------------------------------------------
-- 3. Walking a chain: each live quote of an author linked to the one written before it.
--    The anchor is each author's first quote; each step finds the next one (rank + 1).
--    The non-recursive CTE Ranked numbers the quotes first; the recursive CTE walks those numbers,
--    carrying the days since the previous quote.
-------------------------------------------------------------------------------
PRINT '3. Each author''s quotes in order, with the gap since the previous one';
WITH Ranked AS (                                   -- non-recursive CTE
    SELECT q.AuthorId, q.Id, q.Text, q.CreatedAt,
           ROW_NUMBER() OVER (PARTITION BY q.AuthorId ORDER BY q.CreatedAt, q.Id) AS Seq
    FROM dbo.Quotes AS q
    WHERE q.IsDeleted = 0
),
Chain AS (                                         -- recursive CTE, reading the one above
    SELECT r.AuthorId, r.Id, r.Text, r.CreatedAt, r.Seq,
           CAST(NULL AS int) AS DaysSincePrevious
    FROM Ranked AS r
    WHERE r.Seq = 1
    UNION ALL
    SELECT nxt.AuthorId, nxt.Id, nxt.Text, nxt.CreatedAt, nxt.Seq,
           DATEDIFF(DAY, prev.CreatedAt, nxt.CreatedAt)
    FROM Chain AS prev
    INNER JOIN Ranked AS nxt
            ON nxt.AuthorId = prev.AuthorId
           AND nxt.Seq = prev.Seq + 1
)
SELECT a.Name AS Author, c.Seq AS QuoteNo, c.CreatedAt, c.DaysSincePrevious, c.Text
FROM Chain AS c
INNER JOIN dbo.Authors AS a ON a.Id = c.AuthorId
ORDER BY a.Name, c.Seq;
-- The same output without recursion: LAG(CreatedAt) OVER (PARTITION BY AuthorId ORDER BY CreatedAt, Id).
-- Prefer the window function for "previous row"; recursion earns its place for real hierarchies
-- (org charts, category trees, bill of materials) where the depth is not known in advance.
