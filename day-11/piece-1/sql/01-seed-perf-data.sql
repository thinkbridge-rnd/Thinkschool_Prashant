/*
    Day 11: performance data. 100 authors x 500 quotes = 50,000 quotes.
    Run AFTER the API has started once (it creates QuotesDay11 and applies the migrations):

        sqlcmd -S "localhost\SQLEXPRESS" -d QuotesDay11 -E -l 60 -i sql\01-seed-perf-data.sql

    Safe to run again: it deletes its own quotes (OwnerId = 'seed:day11') first.
    Why this much data: with a few rows every query is fast, index or not. The missing index only
    hurts when SQL Server has to scan a big table, and the N+1 only hurts when there are many authors.
*/
USE QuotesDay11;
GO

SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;   -- needed for tables with a filtered index (sqlcmd defaults it to OFF)
SET XACT_ABORT ON;          -- any error rolls the whole seed back

-- SQL Server Express turns AUTO_CLOSE on for new databases: the database shuts down after the
-- last connection closes and has to start again. That ruins timings, so switch it off.
ALTER DATABASE CURRENT SET AUTO_CLOSE OFF;

BEGIN TRANSACTION;

DELETE FROM dbo.Quotes WHERE OwnerId = N'seed:day11';

-- 100 authors: "Author 001" .. "Author 100" (only the missing ones are added)
WITH Digits AS (SELECT d FROM (VALUES (0),(1),(2),(3),(4),(5),(6),(7),(8),(9)) AS t(d)),
AuthorNumbers AS (
    SELECT tens.d * 10 + ones.d + 1 AS N
    FROM Digits tens CROSS JOIN Digits ones
)
INSERT INTO dbo.Authors (Name)
SELECT CONCAT(N'Author ', RIGHT(CONCAT('00', N), 3))
FROM AuthorNumbers
WHERE NOT EXISTS (SELECT 1 FROM dbo.Authors a WHERE a.Name = CONCAT(N'Author ', RIGHT(CONCAT('00', N), 3)));

-- 500 quotes per author. Each author's quotes get different CreatedAt values, so "newest 3" is well defined.
WITH Digits AS (SELECT d FROM (VALUES (0),(1),(2),(3),(4),(5),(6),(7),(8),(9)) AS t(d)),
QuoteNumbers AS (                      -- 1..500
    SELECT hundreds.d * 100 + tens.d * 10 + ones.d + 1 AS N
    FROM Digits hundreds CROSS JOIN Digits tens CROSS JOIN Digits ones
    WHERE hundreds.d < 5
)
INSERT INTO dbo.Quotes (AuthorId, Text, IsDeleted, OwnerId, CreatedAt)
SELECT a.Id,
       CONCAT(a.Name, N' - quote ', q.N, N': performance is a feature, measure it before you change it.'),
       0,
       N'seed:day11',
       DATEADD(MINUTE, q.N * 7 + a.Id, '2026-01-01')
FROM dbo.Authors AS a
CROSS JOIN QuoteNumbers AS q
WHERE a.Name LIKE N'Author [0-9][0-9][0-9]';
-- No ORDER BY on purpose: sorting 50,000 rows needs a memory grant, and on a machine low on RAM
-- the insert can wait for that memory (wait type RESOURCE_SEMAPHORE) until it times out.

COMMIT TRANSACTION;

SELECT COUNT(DISTINCT AuthorId) AS Authors, COUNT(*) AS Quotes
FROM dbo.Quotes
WHERE OwnerId = N'seed:day11';
