/*
    Day 8 Piece 2 - cleanup: restore the original key-only index (as Day 8 Piece 1 left it).

        sqlcmd -S "localhost\SQLEXPRESS" -E -W -i sql\99-cleanup.sql
*/
USE IndexesDay8;
GO

CREATE NONCLUSTERED INDEX IX_Quotes_AuthorId
ON dbo.Quotes (AuthorId)
WITH (DROP_EXISTING = ON);
GO
