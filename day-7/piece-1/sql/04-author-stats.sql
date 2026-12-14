/*
    Day 7 Piece 1: the task.
    One statement: every author, how many live quotes they have, and their most recent one,
    using a CTE instead of a correlated subquery in the SELECT.

        sqlcmd -S "localhost\SQLEXPRESS" -d QuotesDay7 -E -i sql\04-author-stats.sql

    How it works:
      - The CTE reads each live quote once. Two window functions over the same PARTITION BY AuthorId:
          COUNT(*)     OVER (...)                             the author's quote count, on every row
          ROW_NUMBER() OVER (... ORDER BY CreatedAt DESC, Id DESC)  1 = the latest quote
        Id DESC breaks a tie on CreatedAt, so "latest" is always one well-defined row.
      - The outer query starts from Authors and LEFT JOINs the rn = 1 row, so authors with no live
        quotes still appear, with QuoteCount 0 and NULLs for the latest quote.
        "rn = 1" is in ON, not WHERE: in WHERE it would drop those authors (see 02-joins.sql, 2a).
      - IsDeleted = 0 is written as a literal, which lets SQL Server use the filtered index
        IX_Quotes_AuthorId_CreatedAt (AuthorId, CreatedAt DESC) WHERE IsDeleted = 0.
*/
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON; -- required by the filtered index IX_Quotes_AuthorId_CreatedAt (sqlcmd defaults it to OFF)

WITH AuthorQuotes AS (
    SELECT q.AuthorId,
           q.Id,
           q.Text,
           q.CreatedAt,
           COUNT(*)     OVER (PARTITION BY q.AuthorId)                                AS QuoteCount,
           ROW_NUMBER() OVER (PARTITION BY q.AuthorId ORDER BY q.CreatedAt DESC, q.Id DESC) AS rn
    FROM dbo.Quotes AS q
    WHERE q.IsDeleted = 0
)
SELECT a.Id                         AS AuthorId,
       a.Name                       AS Author,
       COALESCE(aq.QuoteCount, 0)   AS QuoteCount,
       aq.Id                        AS LatestQuoteId,
       aq.Text                      AS LatestQuote,
       aq.CreatedAt                 AS LatestQuoteAt
FROM dbo.Authors AS a
LEFT JOIN AuthorQuotes AS aq
       ON aq.AuthorId = a.Id
      AND aq.rn = 1
ORDER BY QuoteCount DESC, a.Name;

/*
    For comparison only, do NOT use: the correlated-subquery version the task rules out.
    Each subquery runs per author row (count, then latest text, then latest date: three probes
    of Quotes per author), and the three "latest" subqueries can disagree on a CreatedAt tie
    unless every one repeats the same ORDER BY.

    SELECT a.Id, a.Name,
           (SELECT COUNT(*) FROM dbo.Quotes q WHERE q.AuthorId = a.Id AND q.IsDeleted = 0) AS QuoteCount,
           (SELECT TOP (1) q.Text FROM dbo.Quotes q
             WHERE q.AuthorId = a.Id AND q.IsDeleted = 0
             ORDER BY q.CreatedAt DESC, q.Id DESC)                                          AS LatestQuote
    FROM dbo.Authors a;
*/
