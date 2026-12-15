/*
    Day 8 Piece 1 - step 5: the WRITE TAX.

    Every index is a copy of some columns that must be kept in sync:
      - INSERT  -> a new row goes into EVERY index on the table
      - UPDATE  -> every index that contains a changed column is updated
      - DELETE  -> the row is removed from EVERY index
    Plus storage, plus page splits (fragmentation), plus maintenance.

    sys.dm_db_index_operational_stats counts leaf-level inserts / updates per index.
    We snapshot it and the page counts, do the writes inside a transaction, read the
    difference, then ROLLBACK. A rollback undoes the rows but NOT the page splits, so the
    script ends with ALTER INDEX ... REBUILD to put the table back exactly as step 4 left it.

        sqlcmd -S "localhost\SQLEXPRESS" -d IndexesDay8 -E -W -i sql\05-write-cost.sql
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

DROP TABLE IF EXISTS #Before;
SELECT s.index_id, s.leaf_insert_count, s.leaf_update_count, s.leaf_allocation_count, ps.used_page_count
INTO #Before
FROM sys.dm_db_index_operational_stats(DB_ID(), OBJECT_ID(N'dbo.Quotes'), NULL, NULL) AS s
JOIN sys.dm_db_partition_stats AS ps ON ps.object_id = s.object_id AND ps.index_id = s.index_id;

BEGIN TRANSACTION;

SET STATISTICS IO ON;
SET STATISTICS PROFILE ON;

/*
    New rows: Id keeps growing (appended at the END of PK_Quotes), CreatedAt is after every
    existing row (appended at the END of IX_Quotes_CreatedAt), but AuthorId is spread over
    1..1000, so every new row has to squeeze into the MIDDLE of IX_Quotes_AuthorId.
*/
PRINT '===== INSERT 10,000 rows: each one lands in all three indexes =====';
WITH Numbers AS
(
    SELECT TOP (10000) ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS n
    FROM sys.all_objects AS a CROSS JOIN sys.all_objects AS b
)
INSERT INTO dbo.Quotes (Id, AuthorId, CreatedAt, Likes, IsDeleted, Text)
SELECT 100000 + n,
       (n * 7919) % 1000 + 1,
       DATEADD(MINUTE, n, CAST('2026-12-01' AS DATETIME2(0))),
       0, 0,
       CONCAT(N'New quote #', n)
FROM Numbers;

PRINT '===== UPDATE Likes for author 42: touches PK_Quotes and IX_Quotes_CreatedAt (it INCLUDEs Likes), not IX_Quotes_AuthorId =====';
UPDATE dbo.Quotes
SET Likes = Likes + 1
WHERE AuthorId = 42;

SET STATISTICS PROFILE OFF;
SET STATISTICS IO OFF;

PRINT '===== Index writes and page growth caused by the two statements above =====';
SELECT i.name                                              AS IndexName,
       i.type_desc,
       s.leaf_insert_count     - b.leaf_insert_count       AS RowsInserted,
       s.leaf_update_count     - b.leaf_update_count       AS RowsUpdated,
       s.leaf_allocation_count - b.leaf_allocation_count   AS LeafPageSplits, -- for an index, a leaf page allocation = a page split
       b.used_page_count                                   AS PagesBefore,
       ps.used_page_count                                  AS PagesAfter
FROM sys.dm_db_index_operational_stats(DB_ID(), OBJECT_ID(N'dbo.Quotes'), NULL, NULL) AS s
JOIN #Before                   AS b  ON b.index_id = s.index_id
JOIN sys.dm_db_partition_stats AS ps ON ps.object_id = s.object_id AND ps.index_id = s.index_id
JOIN sys.indexes               AS i  ON i.object_id = s.object_id AND i.index_id = s.index_id
ORDER BY s.index_id;

ROLLBACK TRANSACTION;

PRINT '===== After ROLLBACK: rows are gone, but the split pages remain (fragmentation) =====';
SELECT i.name, ps.row_count AS [Rows], ps.used_page_count AS Pages,
       CAST(f.avg_fragmentation_in_percent AS DECIMAL(5,1))   AS FragmentationPct,
       CAST(f.avg_page_space_used_in_percent AS DECIMAL(5,1)) AS PageFullPct
FROM sys.indexes AS i
JOIN sys.dm_db_partition_stats AS ps ON ps.object_id = i.object_id AND ps.index_id = i.index_id
CROSS APPLY sys.dm_db_index_physical_stats(DB_ID(), i.object_id, i.index_id, NULL, 'SAMPLED') AS f
WHERE i.object_id = OBJECT_ID(N'dbo.Quotes') AND f.index_level = 0
ORDER BY i.index_id;

-- Put the table back the way step 4 left it, so every script can be re-run with the same numbers.
ALTER INDEX ALL ON dbo.Quotes REBUILD;

PRINT '===== After REBUILD: compact again. Storage: every index costs pages =====';
SELECT i.name, i.type_desc, ps.row_count AS [Rows],
       ps.used_page_count                               AS Pages,
       CAST(ps.used_page_count * 8 / 1024.0 AS DECIMAL(6,2)) AS SizeMB
FROM sys.indexes AS i
JOIN sys.dm_db_partition_stats AS ps ON ps.object_id = i.object_id AND ps.index_id = i.index_id
WHERE i.object_id = OBJECT_ID(N'dbo.Quotes')
ORDER BY i.index_id;
GO

SET NOEXEC OFF;  -- always switch execution back on for this session
GO
