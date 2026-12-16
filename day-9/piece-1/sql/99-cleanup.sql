/*
    Day 9 Piece 1 - optional cleanup: drop the practice database.
        sqlcmd -S "localhost\SQLEXPRESS" -E -i sql\99-cleanup.sql
*/
IF DB_ID(N'IsolationDay9') IS NOT NULL
BEGIN
    ALTER DATABASE IsolationDay9 SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
    DROP DATABASE IsolationDay9;
    PRINT 'Dropped database IsolationDay9.';
END
GO
