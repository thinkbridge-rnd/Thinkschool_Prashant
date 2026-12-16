/*
    NON-REPEATABLE READ - Session B (writer). Run 01-reset.sql, then start A and B in two windows, any order.
        sqlcmd -S "localhost\SQLEXPRESS" -d IsolationDay9 -E -W -i sql\03-non-repeatable-read\session-B-writer.sql

    B changes a row that A has already read, and COMMITS. If A's level holds
    its shared lock until the end of the transaction, B has to wait.
*/
USE IsolationDay9;
GO
SET NOCOUNT ON;
EXEC dbo.WaitForPartner N'B', N'A';        -- start barrier: wait until Session A is connected too
SET TRANSACTION ISOLATION LEVEL READ COMMITTED;

DECLARE @m NVARCHAR(400), @t0 DATETIME2;

WAITFOR DELAY '00:00:02';                        -- A has done read #1

SET @m = CONCAT(N'B (spid ', @@SPID, N') UPDATE Id=1 SET Balance = 2000 (autocommit) ...'); EXEC dbo.Say @m;
SET @t0 = SYSDATETIME();
UPDATE dbo.Accounts SET Balance = 2000 WHERE Id = 1;
SET @m = CONCAT(N'B: UPDATE committed (waited ', DATEDIFF(MILLISECOND, @t0, SYSDATETIME()), N' ms)'); EXEC dbo.Say @m;
