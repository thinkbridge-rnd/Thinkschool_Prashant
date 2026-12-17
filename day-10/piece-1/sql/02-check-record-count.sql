-- Checks the benchmark data is there (expect 10000).

USE QuotesDay10;
GO

SELECT COUNT(*) AS TotalQuotes FROM dbo.Quotes;

SELECT TOP (5) Id, Author, Category, CreatedAt
FROM dbo.Quotes
ORDER BY Id;
