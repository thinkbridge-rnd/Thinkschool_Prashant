/*
    Day 8 Piece 1 - step 2: BASELINE on the heap (no indexes at all).

    SET STATISTICS IO ON      -> per query: "logical reads" = 8 KB pages read from memory.
                                 This is THE number to compare. It does not depend on
                                 whether the page was already cached (that is "physical reads").
    SET STATISTICS PROFILE ON -> returns the ACTUAL execution plan as rows after each query
                                 (Rows / Executes columns are what really happened).
                                 In SSMS use Ctrl+M ("Include Actual Execution Plan") for the graphical one.

    The same three queries are run in steps 2, 3 and 4:
      Q1  point lookup by key      : WHERE Id = 54321
      Q2  equality on a selective  : WHERE AuthorId = 42           (~100 rows)
      Q3  range + ORDER BY         : WHERE CreatedAt in one week    (~1,900 rows)

        sqlcmd -S "localhost\SQLEXPRESS" -d IndexesDay8 -E -W -i sql\02-heap-baseline.sql
*/

USE IndexesDay8;
GO

-- Guard: these numbers only mean something on the full 100,000-row table.
-- If 01-generate-data.sql was not run (or only part of it), stop here instead of measuring an empty table.
IF OBJECT_ID(N'dbo.Quotes') IS NULL OR (SELECT COUNT(*) FROM dbo.Quotes) <> 100000
BEGIN
    RAISERROR('dbo.Quotes must contain exactly 100,000 rows. Run the WHOLE of sql\01-generate-data.sql first, then the steps in order.', 16, 1);
    SET NOEXEC ON;   -- compile but do not execute the rest of this script
END
GO


SET NOCOUNT ON;
DECLARE @Id INT, @AuthorId INT, @CreatedAt DATETIME2(0), @Likes INT;  -- sinks for big result sets
SET STATISTICS IO ON;
SET STATISTICS PROFILE ON;

PRINT '===== Q1: point lookup by Id (heap) =====';
SELECT Id, AuthorId, CreatedAt, Likes
FROM dbo.Quotes
WHERE Id = 54321;

PRINT '===== Q2: one author''s quotes (heap) =====';
SELECT Id, CreatedAt, Likes
FROM dbo.Quotes
WHERE AuthorId = 42;

PRINT '===== Q3: one week, sorted by CreatedAt (heap) =====';
-- ~1,900 rows: assigned to variables so they are not printed. Plan and reads are the same as a plain SELECT.
SELECT @CreatedAt = CreatedAt, @AuthorId = AuthorId, @Likes = Likes
FROM dbo.Quotes
WHERE CreatedAt >= CAST('2026-11-24' AS DATETIME2(0)) AND CreatedAt < CAST('2026-12-01' AS DATETIME2(0))  -- typed literals: no implicit conversion in the plan
ORDER BY CreatedAt;

SET STATISTICS PROFILE OFF;
SET STATISTICS IO OFF;
GO

SET NOEXEC OFF;  -- always switch execution back on for this session
GO
