/*
    FIX - Session B. Same transfer as before: 100 from account 2 to account 1.
    CHANGED: it now touches row 1 first, then row 2 - the SAME order as Session A.
    B simply waits for A at its first UPDATE, then finishes. Nobody waits in a circle.
*/
UUSE DeadlockDay9;
GO

BEGIN TRAN;

UPDATE dbo.Accounts
SET Balance = Balance + 100
WHERE Id = 1;   -- lower Id first (waits for Session A if it holds the lock)

WAITFOR DELAY '00:00:05';

UPDATE dbo.Accounts
SET Balance = Balance - 100
WHERE Id = 2;   -- then higher Id

COMMIT;

PRINT 'Session B committed';
GO
