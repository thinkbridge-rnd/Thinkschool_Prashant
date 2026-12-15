/*
    Day 8 Piece 2 - step 1: put the table in the "BEFORE" state.

    This piece reuses the IndexesDay8 database and the 100,000-row dbo.Quotes table from
    Day 8 Piece 1 (run day-8\piece-1\sql 00 -> 04 first if it does not exist).

    BEFORE state:
      PK_Quotes           CLUSTERED     (Id)
      IX_Quotes_AuthorId  NONCLUSTERED  (AuthorId)            <- key only, NO included columns

    The script is safe to re-run: it always puts IX_Quotes_AuthorId back to key-only,
    so the "before" numbers are the same every time.

        sqlcmd -S "localhost\SQLEXPRESS" -E -W -i sql\01-setup-before.sql
*/
USE IndexesDay8;
GO
SET NOCOUNT ON;

IF OBJECT_ID(N'dbo.Quotes') IS NULL
   OR (SELECT COUNT(*) FROM dbo.Quotes) <> 100000
   OR NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.Quotes') AND name = N'PK_Quotes')
BEGIN
    RAISERROR('dbo.Quotes (100,000 rows, PK_Quotes) is missing. Run day-8\piece-1\sql\00 -> 04 first.', 16, 1);
    SET NOEXEC ON;
END
GO

-- Key-only version of the index: it can FIND an author's rows, but holds only AuthorId (+ Id, the clustered key).
IF EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.Quotes') AND name = N'IX_Quotes_AuthorId')
    CREATE NONCLUSTERED INDEX IX_Quotes_AuthorId ON dbo.Quotes (AuthorId)
        WITH (DROP_EXISTING = ON);     -- rebuild in place with the new definition
ELSE
    CREATE NONCLUSTERED INDEX IX_Quotes_AuthorId ON dbo.Quotes (AuthorId);
GO

PRINT '===== BEFORE: definition of IX_Quotes_AuthorId =====';
SELECT i.name AS IndexName,
       STRING_AGG(CASE WHEN ic.is_included_column = 0 THEN c.name END, ', ')
           WITHIN GROUP (ORDER BY ic.key_ordinal) AS KeyColumns,
       ISNULL(STRING_AGG(CASE WHEN ic.is_included_column = 1 THEN c.name END, ', '), '(none)') AS IncludedColumns,
       MAX(ps.used_page_count) AS Pages
FROM sys.indexes AS i
JOIN sys.index_columns AS ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id
JOIN sys.columns       AS c  ON c.object_id = ic.object_id AND c.column_id = ic.column_id
JOIN sys.dm_db_partition_stats AS ps ON ps.object_id = i.object_id AND ps.index_id = i.index_id
WHERE i.object_id = OBJECT_ID(N'dbo.Quotes') AND i.name = N'IX_Quotes_AuthorId'
GROUP BY i.name;
GO
SET NOEXEC OFF;
GO
