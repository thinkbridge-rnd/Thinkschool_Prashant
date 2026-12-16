/*
    PHANTOM READ - Session B (writer). Run 01-reset.sql, then start A and B in two windows, any order.
        sqlcmd -S "localhost\SQLEXPRESS" -d IsolationDay9 -E -W -i sql\04-phantom-read\session-B-writer.sql

    B INSERTs a brand-new row that matches A's WHERE Branch = 'Pune'.
    Row locks cannot stop this (the row did not exist when A read). Only a
    key-RANGE lock (SERIALIZABLE) on 'Pune' makes B wait.
*/
USE IsolationDay9;
GO
SET NOCOUNT ON;
EXEC dbo.WaitForPartner N'B', N'A';        -- start barrier: wait until Session A is connected too
SET TRANSACTION ISOLATION LEVEL READ COMMITTED;

DECLARE @m NVARCHAR(400), @t0 DATETIME2;

WAITFOR DELAY '00:00:02';                        -- A has done read #1

SET @m = CONCAT(N'B (spid ', @@SPID, N') INSERT new Pune account Id=7 (autocommit) ...'); EXEC dbo.Say @m;
SET @t0 = SYSDATETIME();
INSERT INTO dbo.Accounts (Id, Owner, Branch, Balance) VALUES (7, N'Neha', N'Pune', 3000.00);
SET @m = CONCAT(N'B: INSERT committed (waited ', DATEDIFF(MILLISECOND, @t0, SYSDATETIME()), N' ms)'); EXEC dbo.Say @m;
