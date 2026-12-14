/*
    Day 7 Piece 1: INNER, LEFT and CROSS joins on the Quotes schema, and the mistakes that make reports wrong.

        sqlcmd -S "localhost\SQLEXPRESS" -d QuotesDay7 -E -i sql\02-joins.sql

    Schema:  Authors (Id, Name)  1 ---- *  Quotes (Id, AuthorId, Text, CreatedAt, IsDeleted, OwnerId)
*/
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON; -- required by the filtered index IX_Quotes_AuthorId_CreatedAt (sqlcmd defaults it to OFF)

-------------------------------------------------------------------------------
-- 1. INNER JOIN: only rows that match on both sides.
--    Every quote with its author's name. Authors without quotes do not appear.
-------------------------------------------------------------------------------
PRINT '1. INNER JOIN: live quotes with their author';
SELECT q.Id, a.Name AS Author, q.Text, q.CreatedAt
FROM dbo.Quotes AS q
INNER JOIN dbo.Authors AS a ON a.Id = q.AuthorId
WHERE q.IsDeleted = 0
ORDER BY a.Name, q.CreatedAt DESC;

-------------------------------------------------------------------------------
-- 2. LEFT JOIN: every author, with NULLs where there is no matching quote.
-------------------------------------------------------------------------------
PRINT '2. LEFT JOIN: every author and their live quote count';
SELECT a.Name AS Author,
       COUNT(q.Id) AS QuoteCount          -- COUNT(column) skips the NULL row: 0 for no quotes
FROM dbo.Authors AS a
LEFT JOIN dbo.Quotes AS q
       ON q.AuthorId = a.Id
      AND q.IsDeleted = 0                 -- filter on the right-hand table goes in ON
GROUP BY a.Id, a.Name
ORDER BY QuoteCount DESC, a.Name;

-------------------------------------------------------------------------------
-- 2a. Mistake: filtering the right-hand table in WHERE.
--     For an author with no quotes, q.IsDeleted is NULL, and NULL = 0 is not true,
--     so WHERE throws the row away: the LEFT JOIN quietly became an INNER JOIN.
--     Ada Lovelace and Grace Hopper are missing here.
-------------------------------------------------------------------------------
PRINT '2a. WRONG: right-side filter in WHERE drops authors with no live quotes';
SELECT a.Name AS Author, COUNT(q.Id) AS QuoteCount
FROM dbo.Authors AS a
LEFT JOIN dbo.Quotes AS q ON q.AuthorId = a.Id
WHERE q.IsDeleted = 0
GROUP BY a.Id, a.Name
ORDER BY a.Name;

-------------------------------------------------------------------------------
-- 2b. Mistake: COUNT(*) after a LEFT JOIN.
--     The unmatched author still produces one row (full of NULLs), and COUNT(*) counts it:
--     authors with no quotes show 1 instead of 0.
-------------------------------------------------------------------------------
PRINT '2b. WRONG: COUNT(*) counts the NULL row of an unmatched author';
SELECT a.Name AS Author, COUNT(*) AS QuoteCount
FROM dbo.Authors AS a
LEFT JOIN dbo.Quotes AS q ON q.AuthorId = a.Id AND q.IsDeleted = 0
GROUP BY a.Id, a.Name
ORDER BY a.Name;

-------------------------------------------------------------------------------
-- 3. LEFT JOIN ... IS NULL: an anti-join, "authors with no live quotes".
--    NOT EXISTS gives the same rows and says what it means; both plan as an anti semi join.
-------------------------------------------------------------------------------
PRINT '3. Anti-join: authors with no live quotes';
SELECT a.Name AS Author
FROM dbo.Authors AS a
LEFT JOIN dbo.Quotes AS q ON q.AuthorId = a.Id AND q.IsDeleted = 0
WHERE q.Id IS NULL;

SELECT a.Name AS Author
FROM dbo.Authors AS a
WHERE NOT EXISTS (SELECT 1 FROM dbo.Quotes AS q WHERE q.AuthorId = a.Id AND q.IsDeleted = 0);

-------------------------------------------------------------------------------
-- 4. CROSS JOIN: every row on the left with every row on the right (no ON).
--    Useful to build a complete grid, then LEFT JOIN the facts onto it so the gaps show as 0.
--    Here: every author x every status (live / deleted), with the count in each cell.
-------------------------------------------------------------------------------
PRINT '4. CROSS JOIN: author x status grid, gaps filled with 0';
SELECT a.Name AS Author, s.Status, COUNT(q.Id) AS Quotes
FROM dbo.Authors AS a
CROSS JOIN (VALUES (CAST(0 AS bit), 'live'), (CAST(1 AS bit), 'deleted')) AS s(IsDeleted, Status)
LEFT JOIN dbo.Quotes AS q
       ON q.AuthorId = a.Id
      AND q.IsDeleted = s.IsDeleted
GROUP BY a.Name, s.Status
ORDER BY a.Name, s.Status DESC;

-------------------------------------------------------------------------------
-- 4a. Mistake: a join condition that does not match one-to-one multiplies rows.
--     Joining Quotes to Quotes on AuthorId alone pairs every quote with every quote of the
--     same author: n quotes become n*n rows, and any SUM/COUNT on top is inflated.
--     Compare the two totals.
-------------------------------------------------------------------------------
PRINT '4a. WRONG: fan-out from a many-to-many join condition';
SELECT
    (SELECT COUNT(*) FROM dbo.Quotes WHERE IsDeleted = 0) AS RealQuotes,
    (SELECT COUNT(*)
     FROM dbo.Quotes AS q1
     INNER JOIN dbo.Quotes AS q2 ON q2.AuthorId = q1.AuthorId
     WHERE q1.IsDeleted = 0 AND q2.IsDeleted = 0) AS RowsAfterFanOut;
