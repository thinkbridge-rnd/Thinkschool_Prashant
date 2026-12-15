/*
    Day 8 Piece 1 - step 4: add two NON-CLUSTERED indexes.

    A non-clustered index is a separate, smaller B-tree: its leaf holds only
      key column(s) + INCLUDE columns + the clustered key (Id) as the row locator.
    If the query needs a column that is not in the index, SQL Server must go back to the
    clustered index for each row: a KEY LOOKUP (one small seek per row).

      IX_Quotes_AuthorId  : key (AuthorId)                         -> NOT covering for Q2 (needs CreatedAt, Likes)
      IX_Quotes_CreatedAt : key (CreatedAt) INCLUDE (AuthorId, Likes) -> COVERING for Q3

        sqlcmd -S "localhost\SQLEXPRESS" -d IndexesDay8 -E -W -i sql\04-nonclustered-indexes.sql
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

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.Quotes') AND name = N'IX_Quotes_AuthorId')
    CREATE NONCLUSTERED INDEX IX_Quotes_AuthorId ON dbo.Quotes (AuthorId);

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.Quotes') AND name = N'IX_Quotes_CreatedAt')
    CREATE NONCLUSTERED INDEX IX_Quotes_CreatedAt ON dbo.Quotes (CreatedAt) INCLUDE (AuthorId, Likes);
GO  -- new batch: the WITH (INDEX(...)) hint below is compiled per batch, so the index must exist first

-- Non-clustered indexes are much smaller than the table: they carry a few columns, not the whole row.
SELECT i.index_id, i.name, i.type_desc, ps.used_page_count AS Pages, ps.row_count AS [Rows]
FROM sys.indexes AS i
JOIN sys.dm_db_partition_stats AS ps ON ps.object_id = i.object_id AND ps.index_id = i.index_id
WHERE i.object_id = OBJECT_ID(N'dbo.Quotes')
ORDER BY i.index_id;

DECLARE @Id INT, @AuthorId INT, @CreatedAt DATETIME2(0), @Likes INT, @IsDeleted BIT;  -- sinks for big result sets
SET STATISTICS IO ON;
SET STATISTICS PROFILE ON;

PRINT '===== Q1: point lookup by Id (unchanged: still the clustered seek) =====';
SELECT Id, AuthorId, CreatedAt, Likes
FROM dbo.Quotes
WHERE Id = 54321;

PRINT '===== Q2: one author''s quotes (IX_Quotes_AuthorId seek + Key Lookup) =====';
SELECT Id, CreatedAt, Likes
FROM dbo.Quotes
WHERE AuthorId = 42;

PRINT '===== Q2b: same author, only indexed columns (no lookup needed) =====';
SELECT @Id = Id, @AuthorId = AuthorId
FROM dbo.Quotes
WHERE AuthorId = 42;

PRINT '===== Q3: one week, sorted by CreatedAt (covering IX_Quotes_CreatedAt: seek, no lookup, no sort) =====';
-- ~1,900 rows: assigned to variables so they are not printed. Plan and reads are the same as a plain SELECT.
SELECT @CreatedAt = CreatedAt, @AuthorId = AuthorId, @Likes = Likes
FROM dbo.Quotes
WHERE CreatedAt >= CAST('2026-11-24' AS DATETIME2(0)) AND CreatedAt < CAST('2026-12-01' AS DATETIME2(0))  -- typed literals: no implicit conversion in the plan
ORDER BY CreatedAt;

/*
    The TIPPING POINT. A key lookup costs ~3 reads per row. For many rows that is more than
    scanning the whole clustered index, so the optimizer ignores the index.
    AuthorId 1..200 is ~20,000 rows -> ~60,000 reads of lookups vs ~3,850 pages to scan.
    IsDeleted is selected because no non-clustered index carries it, so only the
    clustered index can answer the query without lookups.
*/
PRINT '===== Tipping point: 20% of authors -> optimizer chooses a clustered index scan =====';
SELECT @Id = Id, @CreatedAt = CreatedAt, @Likes = Likes, @IsDeleted = IsDeleted
FROM dbo.Quotes
WHERE AuthorId BETWEEN 1 AND 200;

PRINT '===== Same query forced onto IX_Quotes_AuthorId (to show why it was avoided) =====';
SELECT @Id = Id, @CreatedAt = CreatedAt, @Likes = Likes, @IsDeleted = IsDeleted
FROM dbo.Quotes WITH (INDEX (IX_Quotes_AuthorId))
WHERE AuthorId BETWEEN 1 AND 200;

/*
    Bonus: drop IsDeleted from the SELECT list. Now IX_Quotes_CreatedAt holds every column
    the query needs (AuthorId and Likes as INCLUDEs, Id as the clustered key every
    non-clustered index carries). The optimizer SCANS that narrow index (~300 pages)
    instead of the table (~3,850 pages), even though its key (CreatedAt) has nothing to do with
    the WHERE clause. A narrow non-clustered index can serve as a smaller copy of the table.
*/
PRINT '===== Bonus: same 20% without IsDeleted -> scan of the narrow IX_Quotes_CreatedAt =====';
SELECT @Id = Id, @CreatedAt = CreatedAt, @Likes = Likes
FROM dbo.Quotes
WHERE AuthorId BETWEEN 1 AND 200;

SET STATISTICS PROFILE OFF;
SET STATISTICS IO OFF;
GO

SET NOEXEC OFF;  -- always switch execution back on for this session
GO
