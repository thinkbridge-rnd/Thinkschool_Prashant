

USE IsolationDay9;
GO

IF DB_ID('IsolationDay9') IS NULL
    CREATE DATABASE IsolationDay9;
GO

USE IsolationDay9;
GO

IF OBJECT_ID('dbo.Accounts', 'U') IS NOT NULL
    DROP TABLE dbo.Accounts;
GO

CREATE TABLE dbo.Accounts
(
    Id INT PRIMARY KEY,
    Name VARCHAR(50),
    Balance DECIMAL(10,2)
);
GO

INSERT INTO dbo.Accounts (Id, Name, Balance)
VALUES
(1, 'Account A', 1000),
(2, 'Account B', 2000);
GO

SELECT * FROM dbo.Accounts;
GO
