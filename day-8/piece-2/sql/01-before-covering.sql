/*
    Day 8 Piece 2 - step 1: BEFORE (the query does a Key Lookup)

    Reuses IndexesDay8 / dbo.Quotes (100,000 rows) from Day 8 Piece 1.
    Puts IX_Quotes_AuthorId in its key-only state, then runs the query.

    In SSMS press Ctrl+M (Include Actual Execution Plan) before F5.
    Expected plan: Index Seek (IX_Quotes_AuthorId) -> Nested Loops <- Key Lookup (PK_Quotes), Executions = 100
    Expected Messages: Table 'Quotes'. Scan count 1, logical reads 317

        sqlcmd -S "localhost\SQLEXPRESS" -E -W -i sql\01-before-covering.sql
*/
USE IndexesDay8;
GO
SET NOCOUNT ON;

IF OBJECT_ID(N'dbo.Quotes') IS NULL
   OR (SELECT COUNT(*) FROM dbo.Quotes) <> 100000
   OR NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.Quotes') AND name = N'PK_Quotes')
BEGIN
    RAISERROR('dbo.Quotes (100,000 rows, PK_Quotes) is missing. Run day-8\piece-1\sql\00 -> 04 first.', 16, 1);
    SET NOEXEC ON;
END
GO

-- Make sure we start from the key-only index (no INCLUDE), so the before numbers are the same every run.
IF EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.Quotes') AND name = N'IX_Quotes_AuthorId')
    CREATE NONCLUSTERED INDEX IX_Quotes_AuthorId ON dbo.Quotes (AuthorId)
        WITH (DROP_EXISTING = ON);
ELSE
    CREATE NONCLUSTERED INDEX IX_Quotes_AuthorId ON dbo.Quotes (AuthorId);
GO

-- Warm-up, not measured: the first run after an index rebuild reads extra pages (cold-cache prefetch).
DECLARE @Id INT, @CreatedAt DATETIME2(0), @Likes INT;
SELECT @Id = Id, @CreatedAt = CreatedAt, @Likes = Likes FROM dbo.Quotes WHERE AuthorId = 42;
GO

SET STATISTICS IO ON;
SET STATISTICS TIME ON;
SET STATISTICS PROFILE ON;   -- actual plan as text (for sqlcmd); in SSMS use Ctrl+M for the graphical plan

SELECT Id, CreatedAt, Likes
FROM dbo.Quotes
WHERE AuthorId = 42;
GO

SET STATISTICS PROFILE OFF;
SET STATISTICS IO OFF;
SET STATISTICS TIME OFF;
GO
SET NOEXEC OFF;
GO
