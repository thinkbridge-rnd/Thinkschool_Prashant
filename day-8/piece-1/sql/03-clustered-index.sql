/*
    Day 8 Piece 1 - step 3: add the CLUSTERED index.

    A clustered index IS the table: the leaf level of the B-tree holds the full rows,
    physically ordered by the clustered key. So:
      - there can be only ONE per table (rows can only be stored in one order);
      - the heap disappears: the table is rewritten in Id order;
      - every non-clustered index created later points back to a row by this key.

    Good clustered key = Narrow, Unique, Static, Ever-increasing (NUSE).
    Id (INT, 4 bytes, unique, never updated, grows) ticks all four.

        sqlcmd -S "localhost\SQLEXPRESS" -d IndexesDay8 -E -W -i sql\03-clustered-index.sql
*/

USE IndexesDay8;
GO

-- Guard: these numbers only mean something on the full 100,000-row table.
-- If 01-generate-data.sql was not run (or only part of it), stop here instead of measuring an empty table.
IF OBJECT_ID(N'dbo.Quotes') IS NULL OR (SELECT COUNT(*) FROM dbo.Quotes) <> 100000
BEGIN
    RAISERROR('dbo.Quotes must contain exactly 100,000 rows. Run the WHOLE of sql\01-generate-data.sql first, then the steps in order.', 16, 1);
    SET NOEXEC ON;   -- compile but do not execute the rest of this script
END
GO


SET NOCOUNT ON;

-- PRIMARY KEY CLUSTERED = a unique constraint enforced by a clustered index.
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.Quotes') AND name = N'PK_Quotes')
    ALTER TABLE dbo.Quotes ADD CONSTRAINT PK_Quotes PRIMARY KEY CLUSTERED (Id);

-- The heap (index_id 0) is gone; index_id 1 is the clustered index. Same rows, plus a few root/intermediate pages.
SELECT i.index_id, i.name, i.type_desc, ps.used_page_count AS Pages, ps.row_count AS [Rows]
FROM sys.indexes AS i
JOIN sys.dm_db_partition_stats AS ps ON ps.object_id = i.object_id AND ps.index_id = i.index_id
WHERE i.object_id = OBJECT_ID(N'dbo.Quotes');

-- B-tree depth: a seek reads one page per level.
SELECT index_depth, page_count
FROM sys.dm_db_index_physical_stats(DB_ID(), OBJECT_ID(N'dbo.Quotes'), 1, NULL, 'DETAILED')
WHERE index_level = 0;

DECLARE @Id INT, @AuthorId INT, @CreatedAt DATETIME2(0), @Likes INT;  -- sinks for big result sets
SET STATISTICS IO ON;
SET STATISTICS PROFILE ON;

PRINT '===== Q1: point lookup by Id (clustered) =====';
SELECT Id, AuthorId, CreatedAt, Likes
FROM dbo.Quotes
WHERE Id = 54321;

PRINT '===== Q2: one author''s quotes (clustered only) =====';
SELECT Id, CreatedAt, Likes
FROM dbo.Quotes
WHERE AuthorId = 42;

PRINT '===== Q3: one week, sorted by CreatedAt (clustered only) =====';
-- ~1,900 rows: assigned to variables so they are not printed. Plan and reads are the same as a plain SELECT.
SELECT @CreatedAt = CreatedAt, @AuthorId = AuthorId, @Likes = Likes
FROM dbo.Quotes
WHERE CreatedAt >= CAST('2026-11-24' AS DATETIME2(0)) AND CreatedAt < CAST('2026-12-01' AS DATETIME2(0))  -- typed literals: no implicit conversion in the plan
ORDER BY CreatedAt;

PRINT '===== Bonus: range on the clustered key (Id 50001..51000) =====';
SELECT Id, AuthorId, CreatedAt, Likes
FROM dbo.Quotes
WHERE Id BETWEEN 50001 AND 51000;

SET STATISTICS PROFILE OFF;
SET STATISTICS IO OFF;
GO

SET NOEXEC OFF;  -- always switch execution back on for this session
GO
