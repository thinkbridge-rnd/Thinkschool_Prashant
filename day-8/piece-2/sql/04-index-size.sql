/*
    Day 8 Piece 2 - step 4 (optional): INDEX size - the price of covering

    Run once before step 2 and once after it to compare.
    IX_Quotes_AuthorId: about 176 pages key-only -> about 299 pages with INCLUDE (CreatedAt, Likes).

        sqlcmd -S "localhost\SQLEXPRESS" -E -W -i sql\04-index-size.sql
*/
USE IndexesDay8;
GO

SELECT
    i.name                                 AS IndexName,
    i.type_desc                            AS IndexType,
    SUM(ps.used_page_count)                AS PagesUsed,
    SUM(ps.used_page_count) * 8 / 1024.0   AS SizeMB
FROM sys.indexes i
JOIN sys.dm_db_partition_stats ps
    ON  i.object_id = ps.object_id
    AND i.index_id  = ps.index_id
WHERE i.object_id = OBJECT_ID('dbo.Quotes')
GROUP BY i.name, i.type_desc
ORDER BY i.name;
GO
