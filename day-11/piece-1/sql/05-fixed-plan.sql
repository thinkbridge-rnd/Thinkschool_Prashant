/*
    Day 11: the execution plan of the FIXED endpoint (/api/authors/latest-quotes/fixed).
    Run it after sql/04-add-index.sql, so the index is back.

        sqlcmd -S "localhost\SQLEXPRESS" -d QuotesDay11 -E -I -l 60 -i sql\05-fixed-plan.sql

    -I matters: sqlcmd turns QUOTED_IDENTIFIER OFF by default, and SQL Server can't use a FILTERED
    index (WHERE IsDeleted = 0) in that state. You would see a full scan that the API never does.
    The API is not affected: SqlClient always turns QUOTED_IDENTIFIER ON.

    The statement is the one the endpoint sends (AuthorEndpointExtensions.cs).

    What to look at:
        Messages tab -> Quotes: "Scan count 100, logical reads ~1,200" (the slow version: 1,473 per author x 100)
        Plan         -> Nested Loops: for each author, Index Seek on IX_Quotes_AuthorId_CreatedAt + Top 3.
                        No Clustered Index Scan, no Sort, no memory grant.
*/
USE QuotesDay11;
GO
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;

DECLARE @db int = DB_ID();
DBCC FLUSHPROCINDB(@db) WITH NO_INFOMSGS;

SET STATISTICS IO ON;
SET STATISTICS TIME ON;
SET STATISTICS XML ON;   -- returns the ACTUAL plan as an XML result

SELECT a.Id AS AuthorId, a.Name AS Author, q.Text, q.CreatedAt
FROM Authors AS a
OUTER APPLY (
    SELECT TOP (3) q.Text, q.CreatedAt
    FROM Quotes AS q
    WHERE q.AuthorId = a.Id AND q.IsDeleted = 0
    ORDER BY q.CreatedAt DESC
) AS q;

SET STATISTICS XML OFF;
SET STATISTICS TIME OFF;
SET STATISTICS IO OFF;
