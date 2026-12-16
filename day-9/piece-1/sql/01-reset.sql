

USE IsolationDay9;
GO

-- Roll back any open transaction in this session
IF @@TRANCOUNT > 0
    ROLLBACK;
GO

-- Reset the account balances
UPDATE dbo.Accounts
SET Balance = 1000
WHERE Id = 1;

UPDATE dbo.Accounts
SET Balance = 2000
WHERE Id = 2;

-- Remove additional test accounts
DELETE FROM dbo.Accounts
WHERE Id > 2;
GO

SELECT * FROM dbo.Accounts
ORDER BY Id;
GO

