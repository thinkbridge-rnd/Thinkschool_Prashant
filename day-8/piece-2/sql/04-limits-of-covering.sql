/*
    Day 8 Piece 2 - step 4 (after the covering index): where covering STOPS.

    The index covers exactly the columns it holds: AuthorId (key), CreatedAt + Likes (INCLUDE), Id (clustered key).
    Ask for one more column (IsDeleted) and the Key Lookup comes straight back.

        sqlcmd -S "localhost\SQLEXPRESS" -E -W -i sql\04-limits-of-covering.sql
*/
USE IndexesDay8;
GO
SET NOCOUNT ON;

DECLARE @Id INT, @CreatedAt DATETIME2(0), @Likes INT, @IsDeleted BIT;

-- Warm-up runs, not measured (see 02-query-plan.sql)
SELECT @Id = Id, @CreatedAt = CreatedAt, @Likes = Likes FROM dbo.Quotes WHERE AuthorId = 42;
SELECT @Id = Id, @CreatedAt = CreatedAt, @Likes = Likes, @IsDeleted = IsDeleted FROM dbo.Quotes WHERE AuthorId = 42;

SET STATISTICS IO ON;
SET STATISTICS PROFILE ON;

PRINT '===== Covered: Id, CreatedAt, Likes -> Index Seek only =====';
SELECT @Id = Id, @CreatedAt = CreatedAt, @Likes = Likes
FROM dbo.Quotes
WHERE AuthorId = 42;

PRINT '===== Not covered: + IsDeleted -> Key Lookup is back =====';
SELECT @Id = Id, @CreatedAt = CreatedAt, @Likes = Likes, @IsDeleted = IsDeleted
FROM dbo.Quotes
WHERE AuthorId = 42;

SET STATISTICS PROFILE OFF;
SET STATISTICS IO OFF;
GO
