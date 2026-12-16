/*
    NON-REPEATABLE READ - Session A (reader). Run 01-reset.sql, then start A and B in two windows, any order.
        sqlcmd -S "localhost\SQLEXPRESS" -d IsolationDay9 -E -W -i sql\03-non-repeatable-read\session-A-reader.sql
    Plain T-SQL: also runs in VS Code / SSMS (no SQLCMD mode needed).
    Change the level on the <<ISO>> line to REPEATABLE READ / SERIALIZABLE to see it prevented.

    Timeline
        t=0  A: BEGIN TRAN; read #1 of Id=1          -> 1000
        t=2  B: UPDATE Id=1 SET Balance = 2000 (autocommit)   <- succeeds, or waits for A
        t=5  A: read #2 of Id=1, same transaction    -> 2000 = non-repeatable read
        t=5  A: COMMIT
*/
USE IsolationDay9;
GO
SET NOCOUNT ON;
EXEC dbo.WaitForPartner N'A', N'B';        -- start barrier: wait until Session B is connected too
SET TRANSACTION ISOLATION LEVEL READ COMMITTED;   -- <<ISO>> change the level here; run-all.ps1 rewrites this line

DECLARE @m NVARCHAR(400), @iso NVARCHAR(30), @r1 DECIMAL(10, 2), @r2 DECIMAL(10, 2);

SELECT @iso = CASE transaction_isolation_level
                WHEN 1 THEN N'READ UNCOMMITTED' WHEN 2 THEN N'READ COMMITTED'
                WHEN 3 THEN N'REPEATABLE READ'  WHEN 4 THEN N'SERIALIZABLE'
                WHEN 5 THEN N'SNAPSHOT' END
FROM sys.dm_exec_sessions WHERE session_id = @@SPID;

SET @m = CONCAT(N'A (spid ', @@SPID, N') isolation level = ', @iso, N'; BEGIN TRAN'); EXEC dbo.Say @m;

BEGIN TRAN;
    SELECT @r1 = Balance FROM dbo.Accounts WHERE Id = 1;
    SET @m = CONCAT(N'A: read #1 Balance of Id=1 = ', @r1); EXEC dbo.Say @m;

    WAITFOR DELAY '00:00:05';                    -- B tries its UPDATE at t=2

    SELECT @r2 = Balance FROM dbo.Accounts WHERE Id = 1;
    SET @m = CONCAT(N'A: read #2 Balance of Id=1 = ', @r2, N' (same transaction)'); EXEC dbo.Say @m;
COMMIT;
EXEC dbo.Say N'A: COMMIT';

SET @m = CONCAT(N'RESULT: non-repeatable-read | ', @iso, N' | ',
                CASE WHEN @r1 <> @r2
                     THEN CONCAT(N'HAPPENED - same row read twice: ', @r1, N' then ', @r2)
                     ELSE CONCAT(N'PREVENTED - same row read twice: ', @r1, N' and ', @r2, N'; B had to wait') END);
EXEC dbo.Say @m;
