/*
    PHANTOM READ - Session A (reader). Run 01-reset.sql, then start A and B in two windows, any order.
        sqlcmd -S "localhost\SQLEXPRESS" -d IsolationDay9 -E -W -i sql\04-phantom-read\session-A-reader.sql
    Plain T-SQL: also runs in VS Code / SSMS (no SQLCMD mode needed).
    Change the level on the <<ISO>> line to SERIALIZABLE to see it prevented.

    Timeline
        t=0  A: BEGIN TRAN; "accounts in Pune"  -> 3 rows (1,2,6)
        t=2  B: INSERT a NEW Pune account Id=7 (autocommit)   <- succeeds, or waits for A
        t=5  A: same query, same transaction    -> 4 rows = phantom row 7 appeared
        t=5  A: COMMIT

    Note the difference from a non-repeatable read: no row A already read changed.
    A NEW row appeared that matches A's WHERE clause.
*/
USE IsolationDay9;
GO
SET NOCOUNT ON;
EXEC dbo.WaitForPartner N'A', N'B';        -- start barrier: wait until Session B is connected too
SET TRANSACTION ISOLATION LEVEL REPEATABLE READ;   -- <<ISO>> change the level here; run-all.ps1 rewrites this line

DECLARE @m NVARCHAR(400), @iso NVARCHAR(30),
        @c1 INT, @ids1 NVARCHAR(100), @c2 INT, @ids2 NVARCHAR(100);

SELECT @iso = CASE transaction_isolation_level
                WHEN 1 THEN N'READ UNCOMMITTED' WHEN 2 THEN N'READ COMMITTED'
                WHEN 3 THEN N'REPEATABLE READ'  WHEN 4 THEN N'SERIALIZABLE'
                WHEN 5 THEN N'SNAPSHOT' END
FROM sys.dm_exec_sessions WHERE session_id = @@SPID;

SET @m = CONCAT(N'A (spid ', @@SPID, N') isolation level = ', @iso, N'; BEGIN TRAN'); EXEC dbo.Say @m;

BEGIN TRAN;
    SELECT @c1 = COUNT(*), @ids1 = STRING_AGG(CAST(Id AS NVARCHAR(10)), N',') WITHIN GROUP (ORDER BY Id)
    FROM dbo.Accounts WHERE Branch = N'Pune';
    SET @m = CONCAT(N'A: read #1 accounts WHERE Branch=Pune -> ', @c1, N' rows (Ids ', @ids1, N')'); EXEC dbo.Say @m;

    WAITFOR DELAY '00:00:05';                    -- B tries its INSERT at t=2

    SELECT @c2 = COUNT(*), @ids2 = STRING_AGG(CAST(Id AS NVARCHAR(10)), N',') WITHIN GROUP (ORDER BY Id)
    FROM dbo.Accounts WHERE Branch = N'Pune';
    SET @m = CONCAT(N'A: read #2 accounts WHERE Branch=Pune -> ', @c2, N' rows (Ids ', @ids2, N') (same transaction)'); EXEC dbo.Say @m;
COMMIT;
EXEC dbo.Say N'A: COMMIT';

SET @m = CONCAT(N'RESULT: phantom-read | ', @iso, N' | ',
                CASE WHEN @c1 <> @c2
                     THEN CONCAT(N'HAPPENED - same query returned ', @c1, N' rows then ', @c2, N' rows')
                     ELSE CONCAT(N'PREVENTED - same query returned ', @c1, N' rows both times; B''s INSERT had to wait') END);
EXEC dbo.Say @m;
