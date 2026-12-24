-- Day 11 Task 2: cuts the data down to exactly 100 authors x 10 quotes = 1,000 quotes.
-- Run after 05-realistic-names.sql. Kept rows are not changed (same Id, name and text).
-- DELETES everything else, including quotes added by hand from the app.
-- All deletes are in one transaction: if the result is not 100 / 1000, nothing changes.
-- NOTE: the README load tests need 200 authors x 100 quotes, so run them before this script.
USE QuotesDay11Task2;
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;
SET QUOTED_IDENTIFIER ON;

IF DB_NAME() <> N'QuotesDay11Task2'
    THROW 50001, 'Wrong database: connect to QuotesDay11Task2 first.', 1;

IF (SELECT COUNT(*) FROM dbo.Authors) = 100 AND (SELECT COUNT(*) FROM dbo.Quotes) = 1000
BEGIN
    PRINT 'Already 100 authors and 1000 quotes: nothing to change.';
    RETURN;
END;

BEGIN TRANSACTION;

-- The first 100 authors that have the full 100 seeded quotes, numbered 0-99.
DECLARE @KeepAuthors TABLE (Id INT PRIMARY KEY, n INT);
INSERT INTO @KeepAuthors (Id, n)
SELECT TOP (100) AuthorId, ROW_NUMBER() OVER (ORDER BY AuthorId) - 1
FROM dbo.Quotes
GROUP BY AuthorId
HAVING COUNT(*) >= 100
ORDER BY AuthorId;

-- 10 quotes in a row per author, starting at a different place for each author,
-- so the authors do not all begin with the same 'Patience ...' quotes.
DECLARE @KeepQuotes TABLE (Id INT PRIMARY KEY);
INSERT INTO @KeepQuotes (Id)
SELECT x.Id
FROM
(
    SELECT q.Id, a.n AS AuthorNo,
           ROW_NUMBER() OVER (PARTITION BY q.AuthorId ORDER BY q.Id) - 1 AS n
    FROM dbo.Quotes q
    JOIN @KeepAuthors a ON a.Id = q.AuthorId
) x
WHERE x.n >= (x.AuthorNo * 13) % 91
  AND x.n <  (x.AuthorNo * 13) % 91 + 10;

DELETE q
FROM dbo.Quotes q
WHERE NOT EXISTS (SELECT 1 FROM @KeepQuotes k WHERE k.Id = q.Id);

DELETE a
FROM dbo.Authors a
WHERE NOT EXISTS (SELECT 1 FROM @KeepAuthors k WHERE k.Id = a.Id);

IF (SELECT COUNT(*) FROM dbo.Authors) <> 100 OR (SELECT COUNT(*) FROM dbo.Quotes) <> 1000
    THROW 50002, 'The result was not 100 authors and 1000 quotes. Nothing was changed.', 1;

COMMIT TRANSACTION;

ALTER INDEX ALL ON dbo.Quotes REBUILD;
ALTER INDEX ALL ON dbo.Authors REBUILD;
GO

-- Check: expect 100 / 1000.
SELECT (SELECT COUNT(*) FROM dbo.Authors) AS Authors, (SELECT COUNT(*) FROM dbo.Quotes) AS Quotes;
