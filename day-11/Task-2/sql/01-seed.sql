

USE QuotesDay11Task2;
GO

SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;

IF EXISTS (SELECT 1 FROM dbo.Authors) OR EXISTS (SELECT 1 FROM dbo.Quotes)
BEGIN
    PRINT 'Authors/Quotes already have rows: nothing seeded.';
    SELECT (SELECT COUNT(*) FROM dbo.Authors) AS Authors, (SELECT COUNT(*) FROM dbo.Quotes) AS Quotes;
    RETURN;
END;

DECLARE @NewAuthors TABLE (Id INT);
DECLARE @OwnerId INT = 1;

;WITH Tally AS (
    SELECT TOP (200) ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS n
    FROM sys.all_objects
)
INSERT INTO Authors (Name)
OUTPUT inserted.Id INTO @NewAuthors(Id)
SELECT CONCAT('LoadTest Author ', n)
FROM Tally;

;WITH Tally AS (
    SELECT TOP (100) ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS n
    FROM sys.all_objects
)
INSERT INTO Quotes (AuthorId, CreatedAt, [Text], OwnerId)
SELECT a.Id,
       GETUTCDATE(),
       CONCAT('Sample quote ', t.n, ' by author ', a.Id),
       @OwnerId
FROM @NewAuthors a
CROSS JOIN Tally t;

SELECT (SELECT COUNT(*) FROM dbo.Authors) AS Authors, (SELECT COUNT(*) FROM dbo.Quotes) AS Quotes;
GO

-- Check: select from USE to the end to run only this part.
USE QuotesDay11Task2;
SELECT TOP 10
    q.Id,
    a.Name AS AuthorName,
    q.[Text]
FROM dbo.Quotes q
INNER JOIN dbo.Authors a
    ON q.AuthorId = a.Id;


--------------------------------------------------------------------------
