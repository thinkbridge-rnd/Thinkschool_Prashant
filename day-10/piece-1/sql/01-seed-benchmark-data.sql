-- Inserts 10,000 quotes for the benchmark.
-- Run AFTER the API has started once (that creates the database and the Quotes table).
-- Safe to run again: it deletes the old rows first.

-- SQL Server Express turns AUTO_CLOSE on for new databases: the database shuts down after every
-- last connection and must start again on the next one. That ruins timings, so switch it off.
ALTER DATABASE QuotesDay10 SET AUTO_CLOSE OFF;
GO

USE QuotesDay10;
GO

DELETE FROM dbo.Quotes;
DBCC CHECKIDENT ('dbo.Quotes', RESEED, 0);   -- next Id starts at 1 again
GO

-- Make the numbers 1..10000 (10 digits x 10 x 10 x 10), then insert one quote per number.
WITH Digits AS (
    SELECT d FROM (VALUES (0),(1),(2),(3),(4),(5),(6),(7),(8),(9)) AS t(d)
),
Numbers AS (
    SELECT thousands.d * 1000 + hundreds.d * 100 + tens.d * 10 + ones.d + 1 AS N
    FROM Digits thousands
    CROSS JOIN Digits hundreds
    CROSS JOIN Digits tens
    CROSS JOIN Digits ones
)
INSERT INTO dbo.Quotes (Author, Text, Category, CreatedAt)
SELECT
    CONCAT('Author ', N % 100),
    CONCAT('This is benchmark quote number ', N, '. Small steps every day lead to big results.'),
    CASE N % 4 WHEN 0 THEN 'Life' WHEN 1 THEN 'Work' WHEN 2 THEN 'Learning' ELSE 'Humor' END,
    DATEADD(MINUTE, N, '2026-01-01')
FROM Numbers
ORDER BY N;   -- so Id 1 = quote 1, Id 2 = quote 2, ...
GO

SELECT COUNT(*) AS QuotesInserted FROM dbo.Quotes;
