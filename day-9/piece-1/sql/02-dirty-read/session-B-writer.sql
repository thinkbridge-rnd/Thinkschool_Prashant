/*
    DIRTY READ - Session B (writer). Run 01-reset.sql, then start A and B in two windows, any order.
        sqlcmd -S "localhost\SQLEXPRESS" -d IsolationDay9 -E -W -i sql\02-dirty-read\session-B-writer.sql

    B changes a row, holds the change for 6 s without committing, then ROLLS BACK.
    Anyone who read 500 read data that never officially existed.
*/
USE IsolationDay9;
GO
SET NOCOUNT ON;
EXEC dbo.WaitForPartner N'B', N'A';        -- start barrier: wait until Session A is connected too
SET TRANSACTION ISOLATION LEVEL READ COMMITTED;   -- the writer's level does not matter here

DECLARE @m NVARCHAR(400);
SET @m = CONCAT(N'B (spid ', @@SPID, N') BEGIN TRAN'); EXEC dbo.Say @m;

BEGIN TRAN;
    UPDATE dbo.Accounts SET Balance = Balance - 500 WHERE Id = 1;   -- 1000 -> 500
    EXEC dbo.Say N'B: UPDATE Id=1 Balance 1000 -> 500, NOT committed (X lock held for 6 s)';

    WAITFOR DELAY '00:00:06';
ROLLBACK;

EXEC dbo.Say N'B: ROLLBACK - Balance is 1000 again; 500 never existed';
