-- USE QuotesDay11Task2;
-- GO

-- SET STATISTICS TIME ON;
-- SET STATISTICS IO ON;

-- SELECT
--     q.Id,
--     q.Text,
--     q.AuthorId,
--     a.Name AS AuthorName,
--     q.CreatedAt
-- FROM Quotes AS q
-- INNER JOIN Authors AS a
--     ON q.AuthorId = a.Id
-- ORDER BY q.CreatedAt DESC;

-- SET STATISTICS TIME OFF;
-- SET STATISTICS IO OFF;

-- SET STATISTICS XML ON;

-- SELECT
--     q.Id,
--     q.Text,
--     q.AuthorId,
--     a.Name AS AuthorName,
--     q.CreatedAt
-- FROM Quotes AS q
-- INNER JOIN Authors AS a
--     ON q.AuthorId = a.Id
-- ORDER BY q.CreatedAt DESC;

-- SET STATISTICS XML OFF;




-- SET NOCOUNT ON;
-- SET STATISTICS TIME ON;
-- SET STATISTICS IO ON;

-- -- EF Core equivalent SQL
-- SELECT
--     q.Id,
--     q.Text,
--     q.AuthorId,
--     a.Name AS AuthorName,
--     q.CreatedAt
-- FROM Quotes q
-- INNER JOIN Authors a ON q.AuthorId = a.Id
-- ORDER BY q.CreatedAt DESC;

-- -- Dapper equivalent SQL
-- SELECT
--     q.Id,
--     q.Text,
--     q.AuthorId,
--     a.Name AS AuthorName,
--     q.CreatedAt
-- FROM Quotes q
-- INNER JOIN Authors a ON q.AuthorId = a.Id
-- ORDER BY q.CreatedAt DESC;

-- SET STATISTICS TIME OFF;
-- SET STATISTICS IO OFF;



-- USE QuotesDay11Task2;

-- SELECT TOP 100
--     q.Id,
--     q.Text,
--     q.AuthorId,
--     a.Name AS AuthorName,
--     q.CreatedAt
-- FROM Quotes AS q
-- INNER JOIN Authors AS a
--     ON q.AuthorId = a.Id
-- ORDER BY q.CreatedAt DESC;



USE QuotesDay11Task2;
GO

SET NOCOUNT ON;
SET STATISTICS TIME ON;
SET STATISTICS IO ON;
SET STATISTICS XML ON;

-- Retrieve the latest 100 quotes with author details
SELECT TOP 100
    q.Id,
    q.Text,
    q.AuthorId,
    a.Name AS AuthorName,
    q.CreatedAt
FROM Quotes AS q
INNER JOIN Authors AS a
    ON q.AuthorId = a.Id
ORDER BY q.CreatedAt DESC;

SET STATISTICS XML OFF;
SET STATISTICS TIME OFF;
SET STATISTICS IO OFF;
