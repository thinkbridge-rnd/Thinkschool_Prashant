/*
    Day 7 Piece 2: window functions: ROW_NUMBER, RANK, LAG/LEAD, and a running total with SUM() OVER (ORDER BY ...).

        sqlcmd -S "localhost\SQLEXPRESS" -d QuotesDay7 -E -W -i sql\02-window-functions.sql

    A window function computes a value for each row from a set of related rows (the window),
    without collapsing the rows the way GROUP BY does:
        PARTITION BY  which rows belong to the same window (here: the same author)
        ORDER BY      the order inside the window
        ROWS ...      the frame: which rows of the window count for this row
*/
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON; -- required by the filtered index IX_Quotes_AuthorId_CreatedAt (sqlcmd defaults it to OFF)

-------------------------------------------------------------------------------
-- 1. ROW_NUMBER vs RANK, on each author's quotes, newest first.
--    ROW_NUMBER: 1, 2, 3 ... always unique; ties are broken arbitrarily unless ORDER BY breaks them.
--    RANK:       tied rows share a rank, and the next rank skips (1, 1, 3).
--    Marcus Aurelius has two quotes at the same CreatedAt: RANK gives both 1,
--    ROW_NUMBER gives 1 and 2 (Id DESC decides which).
-------------------------------------------------------------------------------
PRINT '1. ROW_NUMBER vs RANK per author, newest first';
SELECT a.Name AS Author,
       q.Id   AS QuoteId,
       q.CreatedAt,
       ROW_NUMBER() OVER (PARTITION BY q.AuthorId ORDER BY q.CreatedAt DESC, q.Id DESC) AS RowNo,
       RANK()       OVER (PARTITION BY q.AuthorId ORDER BY q.CreatedAt DESC)             AS RankNo
FROM dbo.Quotes AS q
INNER JOIN dbo.Authors AS a ON a.Id = q.AuthorId
WHERE q.IsDeleted = 0
ORDER BY a.Name, RowNo;

-------------------------------------------------------------------------------
-- 2. RANK over an aggregate: authors ranked by how many live quotes they have.
--    The window runs after GROUP BY, so it can order by COUNT(*).
--    Authors with the same count share a rank, and the next rank skips.
-------------------------------------------------------------------------------
PRINT '2. RANK of authors by live quote count';
SELECT a.Name AS Author,
       COUNT(*) AS QuoteCount,
       RANK() OVER (ORDER BY COUNT(*) DESC) AS CountRank
FROM dbo.Quotes AS q
INNER JOIN dbo.Authors AS a ON a.Id = q.AuthorId
WHERE q.IsDeleted = 0
GROUP BY a.Name
ORDER BY CountRank, a.Name;

-------------------------------------------------------------------------------
-- 3. LAG / LEAD: a value from the previous / next row of the same window, no self-join.
--    The first row has no previous one (LAG = NULL), the last has no next one (LEAD = NULL).
-------------------------------------------------------------------------------
PRINT '3. LAG / LEAD: previous and next quote time per author';
SELECT a.Name AS Author,
       q.Id   AS QuoteId,
       LAG(q.CreatedAt)  OVER (PARTITION BY q.AuthorId ORDER BY q.CreatedAt, q.Id) AS PreviousAt,
       q.CreatedAt,
       LEAD(q.CreatedAt) OVER (PARTITION BY q.AuthorId ORDER BY q.CreatedAt, q.Id) AS NextAt
FROM dbo.Quotes AS q
INNER JOIN dbo.Authors AS a ON a.Id = q.AuthorId
WHERE q.IsDeleted = 0
ORDER BY a.Name, q.CreatedAt, q.Id;

-------------------------------------------------------------------------------
-- 4. Running total with SUM() OVER (ORDER BY ...): live quotes added per day, and the total so far.
--    SUM(COUNT(*)) : the inner COUNT(*) is the GROUP BY aggregate (quotes that day),
--                    the outer SUM ... OVER adds those up across the days in order.
--    ROWS BETWEEN UNBOUNDED PRECEDING AND CURRENT ROW is written out on purpose: with ORDER BY and
--    no frame, SQL Server uses RANGE, which treats rows with equal ORDER BY values as one step
--    (so tied rows all show the same, final total) and is slower (an on-disk worktable).
-------------------------------------------------------------------------------
PRINT '4. Running total of live quotes by day';
SELECT CAST(q.CreatedAt AS date) AS [Day],
       COUNT(*)                  AS QuotesThatDay,
       SUM(COUNT(*)) OVER (ORDER BY CAST(q.CreatedAt AS date)
                           ROWS BETWEEN UNBOUNDED PRECEDING AND CURRENT ROW) AS RunningTotal
FROM dbo.Quotes AS q
WHERE q.IsDeleted = 0
GROUP BY CAST(q.CreatedAt AS date)
ORDER BY [Day];
