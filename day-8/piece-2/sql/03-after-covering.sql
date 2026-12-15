/*
    Day 8 Piece 2 - step 3: AFTER (same query, Key Lookup gone)

    Run after 02-create-covering-index.sql. In SSMS press Ctrl+M before F5.
    Expected plan: Index Seek (IX_Quotes_AuthorId) only. No Nested Loops, no Key Lookup.
    Expected Messages: Table 'Quotes'. Scan count 1, logical reads 2

        sqlcmd -S "localhost\SQLEXPRESS" -E -W -i sql\03-after-covering.sql
*/
USE IndexesDay8;
GO
SET NOCOUNT ON;

-- Warm-up, not measured (first run after the rebuild reads extra pages).
DECLARE @Id INT, @CreatedAt DATETIME2(0), @Likes INT, @IsDeleted BIT;
SELECT @Id = Id, @CreatedAt = CreatedAt, @Likes = Likes FROM dbo.Quotes WHERE AuthorId = 42;
SELECT @Id = Id, @IsDeleted = IsDeleted FROM dbo.Quotes WHERE AuthorId = 42;
GO

SET STATISTICS IO ON;
SET STATISTICS TIME ON;
SET STATISTICS PROFILE ON;

SELECT Id, CreatedAt, Likes
FROM dbo.Quotes
WHERE AuthorId = 42;
GO

/*  Optional - the limit of covering: ask for one column the index does NOT carry
    (IsDeleted) and the Key Lookup comes back for every row (logical reads 317 again). */
SELECT Id, CreatedAt, Likes, IsDeleted
FROM dbo.Quotes
WHERE AuthorId = 42;
GO

SET STATISTICS PROFILE OFF;
SET STATISTICS IO OFF;
SET STATISTICS TIME OFF;
GO
