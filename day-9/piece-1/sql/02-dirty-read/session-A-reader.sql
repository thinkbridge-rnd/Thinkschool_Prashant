/*
    DIRTY READ - Session A (reader).
    Run 01-reset.sql, then start A and B in two windows, in any order (they wait for each other).
        sqlcmd -S "localhost\SQLEXPRESS" -d IsolationDay9 -E -W -i sql\02-dirty-read\session-A-reader.sql
    Plain T-SQL: also runs in VS Code / SSMS (no SQLCMD mode needed).
    Change the level on the <<ISO>> line to READ COMMITTED / REPEATABLE READ / SERIALIZABLE to see it prevented.

    Timeline
        t=0  B: BEGIN TRAN; UPDATE Id=1 1000 -> 500 (NOT committed, X lock held)
        t=2  A: SELECT Balance of Id=1      <- dirty read happens here, or A waits
        t=6  B: ROLLBACK (the 500 never existed)
*/
USE IsolationDay9;
GO
SET NOCOUNT ON;
EXEC dbo.WaitForPartner N'A', N'B';        -- start barrier: wait until Session B is connected too
SET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED;   -- <<ISO>> change the level here; run-all.ps1 rewrites this line

DECLARE @m NVARCHAR(400), @iso NVARCHAR(30), @t0 DATETIME2, @waited INT,
        @seen DECIMAL(10, 2), @final DECIMAL(10, 2);

SELECT @iso = CASE transaction_isolation_level
                WHEN 1 THEN N'READ UNCOMMITTED' WHEN 2 THEN N'READ COMMITTED'
                WHEN 3 THEN N'REPEATABLE READ'  WHEN 4 THEN N'SERIALIZABLE'
                WHEN 5 THEN N'SNAPSHOT' END
FROM sys.dm_exec_sessions WHERE session_id = @@SPID;

SET @m = CONCAT(N'A (spid ', @@SPID, N') isolation level = ', @iso); EXEC dbo.Say @m;

WAITFOR DELAY '00:00:02';

EXEC dbo.Say N'A: SELECT Balance FROM Accounts WHERE Id = 1 ...';
SET @t0 = SYSDATETIME();
SELECT @seen = Balance FROM dbo.Accounts WHERE Id = 1;
SET @waited = DATEDIFF(MILLISECOND, @t0, SYSDATETIME());
SET @m = CONCAT(N'A: read Balance = ', @seen, N' (waited ', @waited, N' ms)'); EXEC dbo.Say @m;

WAITFOR DELAY '00:00:06';                        -- B has rolled back by now

SELECT @final = Balance FROM dbo.Accounts WHERE Id = 1;
SET @m = CONCAT(N'A: committed Balance after B finished = ', @final); EXEC dbo.Say @m;

SET @m = CONCAT(N'RESULT: dirty-read | ', @iso, N' | ',
                CASE WHEN @seen <> @final
                     THEN CONCAT(N'HAPPENED - A read ', @seen, N', a value that was rolled back')
                     ELSE CONCAT(N'PREVENTED - A waited ', @waited, N' ms for B, then read committed ', @seen) END);
EXEC dbo.Say @m;
