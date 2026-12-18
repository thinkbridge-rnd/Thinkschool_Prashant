/*
    Day 11: create the "missing index" problem.

        sqlcmd -S "localhost\SQLEXPRESS" -d QuotesDay11 -E -l 60 -i sql\02-drop-index.sql

    IX_Quotes_AuthorId_CreatedAt is the index that answers "this author's newest quotes":
    it is sorted by AuthorId, then CreatedAt DESC. Without it, SQL Server has no way to find one
    author's quotes except reading the WHOLE Quotes table (a Clustered Index Scan) and sorting.
    Put it back with sql/04-add-index.sql.
*/
USE QuotesDay11;
GO
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;

IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Quotes_AuthorId_CreatedAt' AND object_id = OBJECT_ID(N'dbo.Quotes'))
    DROP INDEX IX_Quotes_AuthorId_CreatedAt ON dbo.Quotes;

-- What is left on Quotes: only the primary key (clustered on Id).
SELECT i.name AS IndexName, i.type_desc AS Type
FROM sys.indexes AS i
WHERE i.object_id = OBJECT_ID(N'dbo.Quotes') AND i.type > 0;
