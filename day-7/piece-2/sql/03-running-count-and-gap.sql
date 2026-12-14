/*
    Day 7 Piece 2: the task.
    Per author, each quote with a running count and the gap in days since their previous quote (LAG).

        sqlcmd -S "localhost\SQLEXPRESS" -d QuotesDay7 -E -W -i sql\03-running-count-and-gap.sql

    - Both windows use the same PARTITION BY AuthorId ORDER BY CreatedAt, Id: Id breaks a tie on
      CreatedAt, so the order (and so the running count and the "previous" quote) is always the same.
    - RunningCount: COUNT(*) over the frame from the author's first quote up to this one.
      ROWS, not the default RANGE: with RANGE, two quotes at the same CreatedAt would both get the
      count of the later one instead of counting 1, 2.
    - DaysSincePrevious: LAG(CreatedAt) is the previous quote's time; NULL for an author's first quote.
      DATEDIFF(DAY, ...) counts midnights crossed, so 23:00 -> 01:00 the next day is 1 day, and two
      quotes on the same day are 0.
    - Soft-deleted quotes are left out, so they neither count nor act as "previous".
*/
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON; -- required by the filtered index IX_Quotes_AuthorId_CreatedAt (sqlcmd defaults it to OFF)

SELECT a.Name AS Author,
       q.Id   AS QuoteId,
       q.CreatedAt,
       COUNT(*) OVER (PARTITION BY q.AuthorId
                      ORDER BY q.CreatedAt, q.Id
                      ROWS BETWEEN UNBOUNDED PRECEDING AND CURRENT ROW) AS RunningCount,
       DATEDIFF(DAY,
                LAG(q.CreatedAt) OVER (PARTITION BY q.AuthorId ORDER BY q.CreatedAt, q.Id),
                q.CreatedAt)                                          AS DaysSincePrevious,
       q.Text
FROM dbo.Quotes AS q
INNER JOIN dbo.Authors AS a ON a.Id = q.AuthorId
-- WHERE q.IsDeleted = 0
WHERE Q.IsDeleted = 0
  AND Q.OwnerId = N'seed:day7'
ORDER BY a.Name, q.CreatedAt, q.Id;
