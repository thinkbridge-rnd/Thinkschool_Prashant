/*
    Day 7 Piece 3: set operations from a spec. Three business questions, each turned into SQL.

        sqlcmd -S "localhost\SQLEXPRESS" -d QuotesDay7 -E -W -i sql\03-set-operations.sql

    Schema:
        Authors (Id, Name)
        Quotes  (Id, AuthorId -> Authors, Text, CreatedAt, IsDeleted, OwnerId)
        Categories (Id, Name)                   unique Name
        Tags    (Id, CategoryId -> Categories, Name)   unique (CategoryId, Name)
        QuoteTags (QuoteId -> Quotes, TagId -> Tags)

    UNION / INTERSECT / EXCEPT combine the results of two SELECTs with the same columns:
        A UNION B      rows in A or B         (UNION ALL keeps duplicates, UNION removes them)
        A INTERSECT B  rows in both A and B
        A EXCEPT B     rows in A that are not in B
    INTERSECT and EXCEPT always return distinct rows, and they compare NULLs as equal
    (unlike NOT IN, which returns nothing at all if the subquery has a NULL).

    Soft-deleted quotes (IsDeleted = 1) are not part of the business data, so every branch leaves them out.
*/
SET NOCOUNT ON;

SET QUOTED_IDENTIFIER ON; -- required by the filtered index IX_Quotes_AuthorId_CreatedAt (sqlcmd defaults it to OFF)

-------------------------------------------------------------------------------
-- Q1. "Which authors have quotes but no tags?"
--     Authors with at least one live quote  EXCEPT  authors with at least one tagged live quote.
--     An author with some tagged and some untagged quotes has tags, so is not in the answer.
--     The set operation works on AuthorId (the key); the names are joined on afterwards, so two
--     different authors could never be merged by having the same name.
-------------------------------------------------------------------------------
PRINT 'Q1. Authors with quotes but no tags (EXCEPT)';

WITH     Untagged
AS       (SELECT q.AuthorId
          FROM   dbo.Quotes AS q
          WHERE  q.IsDeleted = 0
          EXCEPT
          SELECT q.AuthorId
          FROM   dbo.Quotes AS q
                 INNER JOIN
                 dbo.QuoteTags AS qt
                 ON qt.QuoteId = q.Id
          WHERE  q.IsDeleted = 0)
SELECT   a.Id AS AuthorId,
         a.Name AS Author
FROM     Untagged AS u
         INNER JOIN
         dbo.Authors AS a
         ON a.Id = u.AuthorId
ORDER BY a.Name;

-------------------------------------------------------------------------------
-- Q2. "Which authors are in both the 'classic' and the 'modern' sets?"
--     The sets are the era tags: an author is in the 'classic' set when one of their live quotes is
--     tagged classic, and likewise for 'modern'.
--     Authors in the classic set  INTERSECT  authors in the modern set.
-------------------------------------------------------------------------------
PRINT 'Q2. Authors in both the classic and the modern set (INTERSECT)';

WITH     Both
AS       (SELECT q.AuthorId
          FROM   dbo.Quotes AS q
                 INNER JOIN
                 dbo.QuoteTags AS qt
                 ON qt.QuoteId = q.Id
                 INNER JOIN
                 dbo.Tags AS t
                 ON t.Id = qt.TagId
                 INNER JOIN
                 dbo.Categories AS c
                 ON c.Id = t.CategoryId
          WHERE  q.IsDeleted = 0
                 AND c.Name = N'era'
                 AND t.Name = N'classic'
          INTERSECT
          SELECT q.AuthorId
          FROM   dbo.Quotes AS q
                 INNER JOIN
                 dbo.QuoteTags AS qt
                 ON qt.QuoteId = q.Id
                 INNER JOIN
                 dbo.Tags AS t
                 ON t.Id = qt.TagId
                 INNER JOIN
                 dbo.Categories AS c
                 ON c.Id = t.CategoryId
          WHERE  q.IsDeleted = 0
                 AND c.Name = N'era'
                 AND t.Name = N'modern')
SELECT   a.Id AS AuthorId,
         a.Name AS Author
FROM     Both AS b
         INNER JOIN
         dbo.Authors AS a
         ON a.Id = b.AuthorId
ORDER BY a.Name;

-------------------------------------------------------------------------------
-- Q3. "What is the combined, distinct list of tags across the 'philosophy' and 'science' categories?"
--     Tag names in philosophy  UNION  tag names in science.
--     UNION, not UNION ALL: "mind" is in both categories and must be listed once.
--     The set is over Name only; with Category in the SELECT, "mind" would be two different rows.
-------------------------------------------------------------------------------
PRINT 'Q3. Distinct tags across the philosophy and science categories (UNION)';

SELECT   t.Name AS Tag
FROM     dbo.Tags AS t
         INNER JOIN
         dbo.Categories AS c
         ON c.Id = t.CategoryId
WHERE    c.Name = N'philosophy'
UNION
SELECT   t.Name
FROM     dbo.Tags AS t
         INNER JOIN
         dbo.Categories AS c
         ON c.Id = t.CategoryId
WHERE    c.Name = N'science'
ORDER BY Tag; -- ORDER BY applies to the combined result and goes after the last SELECT

-- For comparison: UNION ALL keeps the duplicate, so the count is one higher.
SELECT (SELECT COUNT(*)
        FROM   (SELECT t.Name
                FROM   dbo.Tags AS t
                       INNER JOIN
                       dbo.Categories AS c
                       ON c.Id = t.CategoryId
                WHERE  c.Name = N'philosophy'
                UNION
                SELECT t.Name
                FROM   dbo.Tags AS t
                       INNER JOIN
                       dbo.Categories AS c
                       ON c.Id = t.CategoryId
                WHERE  c.Name = N'science') AS u) AS UnionCount,
       (SELECT COUNT(*)
        FROM   (SELECT t.Name
                FROM   dbo.Tags AS t
                       INNER JOIN
                       dbo.Categories AS c
                       ON c.Id = t.CategoryId
                WHERE  c.Name = N'philosophy'
                UNION ALL
                SELECT t.Name
                FROM   dbo.Tags AS t
                       INNER JOIN
                       dbo.Categories AS c
                       ON c.Id = t.CategoryId
                WHERE  c.Name = N'science') AS ua) AS UnionAllCount;


                