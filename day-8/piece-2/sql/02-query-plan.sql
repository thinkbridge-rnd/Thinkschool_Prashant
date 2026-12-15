/*
    Day 8 Piece 2 - the query under test. Run it BEFORE and AFTER the covering index.

    "Show author 42's quotes with their date and like count" (an author profile page).

    SET STATISTICS IO ON      -> logical reads (8 KB pages) in the Messages tab / output
    SET STATISTICS PROFILE ON -> the ACTUAL plan as text rows (Rows / Executes / StmtText)
    In SSMS also press Ctrl+M ("Include Actual Execution Plan") for the graphical plan.

        sqlcmd -S "localhost\SQLEXPRESS" -E -W -i sql\02-query-plan.sql
*/
USE IndexesDay8;
GO
SET NOCOUNT ON;

PRINT '===== Index definition right now =====';
SELECT i.name AS IndexName,
       STRING_AGG(CASE WHEN ic.is_included_column = 0 THEN c.name END, ', ')
           WITHIN GROUP (ORDER BY ic.key_ordinal) AS KeyColumns,
       ISNULL(STRING_AGG(CASE WHEN ic.is_included_column = 1 THEN c.name END, ', '), '(none)') AS IncludedColumns
FROM sys.indexes AS i
JOIN sys.index_columns AS ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id
JOIN sys.columns       AS c  ON c.object_id = ic.object_id AND c.column_id = ic.column_id
WHERE i.object_id = OBJECT_ID(N'dbo.Quotes') AND i.name = N'IX_Quotes_AuthorId'
GROUP BY i.name;

DECLARE @Id INT, @CreatedAt DATETIME2(0), @Likes INT;   -- the 100 rows go into variables, so they are not printed

-- Warm-up run, not measured: the first run after an index is (re)built reads extra pages
-- (read-ahead / prefetch into a cold cache), which makes the numbers jump around.
-- Measuring the second run gives the stable, repeatable logical reads.
SELECT @Id = Id, @CreatedAt = CreatedAt, @Likes = Likes FROM dbo.Quotes WHERE AuthorId = 42;

SET STATISTICS IO ON;
SET STATISTICS PROFILE ON;

PRINT '===== THE QUERY: author 42 -> Id, CreatedAt, Likes =====';
SELECT @Id = Id, @CreatedAt = CreatedAt, @Likes = Likes
FROM dbo.Quotes
WHERE AuthorId = 42;

SET STATISTICS PROFILE OFF;
SET STATISTICS IO OFF;
GO
