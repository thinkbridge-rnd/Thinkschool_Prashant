/*
    Day 8 Piece 1 - step 0: create the practice database.
    Run against master:
        sqlcmd -S "localhost\SQLEXPRESS" -E -i sql\00-create-database.sql
*/
IF DB_ID(N'IndexesDay8') IS NULL
BEGIN
    CREATE DATABASE IndexesDay8;
    PRINT 'Created database IndexesDay8.';
END
ELSE
    PRINT 'Database IndexesDay8 already exists.';
GO
