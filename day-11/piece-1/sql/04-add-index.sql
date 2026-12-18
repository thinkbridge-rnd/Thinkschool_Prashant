/*
    Day 11 cleanup (optional, after profiling): recreates IX_Quotes_AuthorId_CreatedAt exactly as the
    EF Core migration AddAuthorsAndCreatedAt defines it, so the database matches the EF model again.

        sqlcmd -S "localhost\SQLEXPRESS" -d QuotesDay11 -E -l 60 -i sql\04-add-index.sql

    Key (AuthorId, CreatedAt DESC): SQL Server can jump straight to one author (Index Seek) and read
    the rows already in "newest first" order, so TOP(3) stops after 3 rows, with no Sort.
    WHERE IsDeleted = 0: a filtered index, it only contains live quotes, matching the app's query filter.
*/

USE QuotesDay11;
GO
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;   -- required to create a filtered index

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Quotes_AuthorId_CreatedAt' AND object_id = OBJECT_ID(N'dbo.Quotes'))
    CREATE INDEX IX_Quotes_AuthorId_CreatedAt
        ON dbo.Quotes (AuthorId ASC, CreatedAt DESC)
        WHERE IsDeleted = 0;

SELECT i.name AS IndexName, i.type_desc AS Type, i.filter_definition AS Filter
FROM sys.indexes AS i
WHERE i.object_id = OBJECT_ID(N'dbo.Quotes') AND i.type > 0;
