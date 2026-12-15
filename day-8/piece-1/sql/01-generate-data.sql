/*
    Day 8 Piece 1 - step 1: build dbo.Quotes as a HEAP and fill it with 100,000 rows.

    A heap is a table with no clustered index: rows sit on pages in no particular order,
    and the only way to find a row is to read every page (a Table Scan).
    We start here on purpose so that every later step has a "before" to compare against.

    Re-running this script drops the table and starts again from a clean heap.

        sqlcmd -S "localhost\SQLEXPRESS" -d IndexesDay8 -E -i sql\01-generate-data.sql
*/

USE IndexesDay8;
GO

SET NOCOUNT ON;

DROP TABLE IF EXISTS dbo.Quotes;

-- No PRIMARY KEY on purpose: a PK would silently create a clustered index.
CREATE TABLE dbo.Quotes
(
    Id        INT            NOT NULL,
    AuthorId  INT            NOT NULL,
    CreatedAt DATETIME2(0)   NOT NULL,
    Likes     INT            NOT NULL,
    IsDeleted BIT            NOT NULL,
    Text      NVARCHAR(400)  NOT NULL   -- wide-ish rows (~ 300 bytes) so the table spans thousands of pages
);

/*
    Data generation, set based (one INSERT, no loop):
      - a numbers CTE: 1..100,000 from a cross join of system views
      - every column is derived from n with modulo arithmetic, so the data is the
        same on every machine and every run (unlike NEWID()/RAND()).

      AuthorId  : 1..1000, about 100 quotes each              -> a selective column
      CreatedAt : spread over the year before 2026-12-01      -> a range column
      Likes     : 0..4999
      IsDeleted : every 20th row
*/
WITH Numbers AS
(
    SELECT TOP (100000)
           ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS n
    FROM sys.all_objects AS a
    CROSS JOIN sys.all_objects AS b
)
INSERT INTO dbo.Quotes (Id, AuthorId, CreatedAt, Likes, IsDeleted, Text)
SELECT n,
       (n * 7919) % 1000 + 1,
       DATEADD(MINUTE, -((n * 37) % 525600), CAST('2026-12-01' AS DATETIME2(0))),
       (n * 131) % 5000,
       CASE WHEN n % 20 = 0 THEN 1 ELSE 0 END,
       CONCAT(N'Quote #', n, N': ', REPLICATE(N'The obstacle is the way. ', 5))
FROM Numbers;

IF @@ROWCOUNT <> 100000
    RAISERROR('Expected 100,000 rows to be inserted into dbo.Quotes.', 16, 1);

SELECT COUNT(*)                 AS TotalRows,
       COUNT(DISTINCT AuthorId) AS Authors,
       MIN(CreatedAt)           AS Oldest,
       MAX(CreatedAt)           AS Newest
FROM dbo.Quotes;

-- How big is it? index_id 0 = heap.
SELECT i.index_id, i.type_desc, ps.used_page_count AS Pages, ps.row_count AS [Rows]
FROM sys.indexes AS i
JOIN sys.dm_db_partition_stats AS ps ON ps.object_id = i.object_id AND ps.index_id = i.index_id
WHERE i.object_id = OBJECT_ID(N'dbo.Quotes');
GO