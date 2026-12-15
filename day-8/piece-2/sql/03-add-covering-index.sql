/*
    Day 8 Piece 2 - step 3: make IX_Quotes_AuthorId COVER the query.

    The query needs AuthorId (WHERE) + Id, CreatedAt, Likes (SELECT).
      AuthorId  -> already the key column
      Id        -> already in every non-clustered index (it is the clustered key)
      CreatedAt, Likes -> MISSING: these are what the Key Lookup fetches

    Add them as INCLUDEd columns:
      - INCLUDE columns are stored only in the leaf level, not in the tree above it,
        so the index stays small and sorting/seeking is still by AuthorId only.
      - They are not part of the key, so they cannot be sought on; they are only "carried".

    WITH (DROP_EXISTING = ON) rebuilds the existing index with the new definition in one step,
    instead of adding a second, overlapping index on AuthorId (which would double the write cost).

        sqlcmd -S "localhost\SQLEXPRESS" -E -W -i sql\03-add-covering-index.sql
*/
USE IndexesDay8;
GO
SET NOCOUNT ON;

CREATE NONCLUSTERED INDEX IX_Quotes_AuthorId
    ON dbo.Quotes (AuthorId)
    INCLUDE (CreatedAt, Likes)
    WITH (DROP_EXISTING = ON);
GO

PRINT '===== AFTER: definition of IX_Quotes_AuthorId =====';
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
