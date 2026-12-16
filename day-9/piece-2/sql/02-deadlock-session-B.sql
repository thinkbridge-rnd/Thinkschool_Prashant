/*
    DEADLOCK - Session B. Transfer 100 from account 2 to account 1.
    Locks row 2 FIRST, then row 1  <- the OPPOSITE order to Session A.
    Start within 5 seconds of 01-deadlock-session-A.sql, in another tab/window.
*/
USE DeadlockDay9;
GO
BEGIN TRAN;
    UPDATE dbo.Accounts SET Balance = Balance - 100 WHERE Id = 2;   -- B holds X lock on row 2
    WAITFOR DELAY '00:00:05';                                       -- give A time to lock row 1
    UPDATE dbo.Accounts SET Balance = Balance + 100 WHERE Id = 1;   -- B waits for row 1 (A has it)
COMMIT;                                                             -- A waits for B, B waits for A
PRINT 'Session B committed';
