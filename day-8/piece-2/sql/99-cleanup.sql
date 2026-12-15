/*
    Day 8 Piece 2 - cleanup: restore the original key-only index (as Day 8 Piece 1 left it).

        sqlcmd -S "localhost\SQLEXPRESS" -E -W -i sql\99-cleanup.sql
*/
USE IndexesDay8;
GO

DROP INDEX IF EXISTS IX_Quotes_AuthorIds ON dbo.Quotes;
GO
CREATE NONCLUSTERED INDEX IX_Quotes_AuthorIds
ON dbo.Quotes (AuthorId);
GO
