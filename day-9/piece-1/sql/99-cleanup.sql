/*
    Day 9 Piece 1 - optional cleanup: drop the practice database.
        sqlcmd -S "localhost\SQLEXPRESS" -E -i sql\99-cleanup.sql
*/

USE IsolationDay9;
GO

IF @@TRANCOUNT > 0
    ROLLBACK;
GO

DROP TABLE IF EXISTS dbo.Accounts;
GO

PRINT 'Day 9 cleanup completed successfully.';
GO

