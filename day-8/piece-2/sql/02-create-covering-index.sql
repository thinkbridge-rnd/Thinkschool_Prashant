/*
    Day 8 Piece 2 - step 2: CREATE the covering index (add INCLUDE columns)

    The query needs AuthorId (WHERE), Id, CreatedAt, Likes (SELECT).
    Id is already in every non-clustered index (it is the clustered key).
    CreatedAt and Likes were what the Key Lookup fetched, so we INCLUDE them.

    DROP_EXISTING = ON rebuilds the existing index in place instead of adding a second, overlapping one.

        sqlcmd -S "localhost\SQLEXPRESS" -E -W -i sql\02-create-covering-index.sql
*/
USE IndexesDay8;
GO

-- Drop the key-only version (if it is there), then create the covering version.
-- (DROP_EXISTING = ON would fail with Msg 7999 if the index did not exist yet.)
DROP INDEX IF EXISTS IX_Quotes_AuthorIds ON dbo.Quotes;
GO
CREATE NONCLUSTERED INDEX IX_Quotes_AuthorIds
ON dbo.Quotes (AuthorId)
INCLUDE (CreatedAt, Likes);
GO

-- Check: key = AuthorId, included = CreatedAt, Likes
SELECT i.name AS IndexName,
       STRING_AGG(CASE WHEN ic.is_included_column = 0 THEN c.name END, ', ') AS KeyColumns,
       ISNULL(STRING_AGG(CASE WHEN ic.is_included_column = 1 THEN c.name END, ', '), '(none)') AS IncludedColumns
FROM sys.indexes AS i
JOIN sys.index_columns AS ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id
JOIN sys.columns       AS c  ON c.object_id = ic.object_id AND c.column_id = ic.column_id
WHERE i.object_id = OBJECT_ID(N'dbo.Quotes') AND i.name = N'IX_Quotes_AuthorIds'
GROUP BY i.name;
GO
