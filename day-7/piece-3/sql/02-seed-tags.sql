/*
    Day 7 Piece 3: tags for the quotes already in QuotesDay7.
    Run after 01-seed.sql (and after the AddCategoriesAndTags migration has created Categories, Tags and QuoteTags):

        sqlcmd -S "localhost\SQLEXPRESS" -d QuotesDay7 -E -i sql\02-seed-tags.sql

    Safe to run again: missing categories and tags are added, and every quote-tag link is rebuilt from the list below.
    Quotes are matched by author name + text, not by Id, because Ids differ between databases.

    Categories:
      era         classic, modern                    the two sets for question 2
      philosophy  wisdom, mind, time, virtue          the two categories for question 3;
      science     imagination, knowledge, mind, future  "mind" is in both on purpose

    Left untagged on purpose (question 1):
      Legacy Author, Other Legacy     every live quote untagged  -> "quotes but no tags"
      Epictetus "New quote" + the "Quote n - ..." rows untagged, but Epictetus also has a tagged quote
                                      -> not in the answer: it asks for authors with no tags at all
      Grace Hopper                    only a deleted quote, tagged classic + modern
                                      -> must not show up in question 1 or question 2
*/
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON; -- required by the filtered index IX_Quotes_AuthorId_CreatedAt (sqlcmd defaults it to OFF)
SET XACT_ABORT ON;

BEGIN TRANSACTION;

INSERT INTO dbo.Categories (Name)
SELECT v.Name
FROM (VALUES (N'era'), (N'philosophy'), (N'science')) AS v(Name)
WHERE NOT EXISTS (SELECT 1 FROM dbo.Categories c WHERE c.Name = v.Name);

-- Each tag row names its category; the join turns that name into CategoryId.
INSERT INTO dbo.Tags (CategoryId, Name)
SELECT c.Id, v.Name
FROM (VALUES
        (N'era',        N'classic'),
        (N'era',        N'modern'),
        (N'philosophy', N'wisdom'),
        (N'philosophy', N'mind'),
        (N'philosophy', N'time'),
        (N'philosophy', N'virtue'),
        (N'science',    N'imagination'),
        (N'science',    N'knowledge'),
        (N'science',    N'mind'),
        (N'science',    N'future')
     ) AS v(Category, Name)
INNER JOIN dbo.Categories AS c ON c.Name = v.Category
WHERE NOT EXISTS (SELECT 1 FROM dbo.Tags t WHERE t.CategoryId = c.Id AND t.Name = v.Name);

DELETE FROM dbo.QuoteTags;

-- (author, start of the quote text, tag category, tag name). LIKE 'text%' matches the repeated
-- Einstein / Newton / Tesla rows too, so each copy gets the same tags.
INSERT INTO dbo.QuoteTags (QuoteId, TagId)
SELECT DISTINCT q.Id, t.Id
FROM (VALUES
        (N'Seneca',          N'Luck is what happens',              N'era',        N'classic'),
        (N'Seneca',          N'Luck is what happens',              N'philosophy', N'wisdom'),
        (N'Seneca',          N'We suffer more often',              N'era',        N'classic'),
        (N'Seneca',          N'We suffer more often',              N'philosophy', N'mind'),
        (N'Seneca',          N'While we wait for life',            N'era',        N'classic'),
        (N'Seneca',          N'While we wait for life',            N'philosophy', N'time'),
        (N'Seneca',          N'New quote - Seneca',                N'era',        N'modern'),
        (N'Marcus Aurelius', N'The happiness of your life',        N'era',        N'classic'),
        (N'Marcus Aurelius', N'The happiness of your life',        N'philosophy', N'mind'),
        (N'Marcus Aurelius', N'Waste no more time',                N'era',        N'classic'),
        (N'Marcus Aurelius', N'Waste no more time',                N'philosophy', N'virtue'),
        (N'Marcus Aurelius', N'You have power over your mind',     N'era',        N'classic'),
        (N'Marcus Aurelius', N'You have power over your mind',     N'philosophy', N'mind'),
        (N'Marcus Aurelius', N'New quote - Marcus',                N'era',        N'modern'),
        (N'Epictetus',       N'Wealth consists not',               N'era',        N'classic'),
        (N'Epictetus',       N'Wealth consists not',               N'philosophy', N'wisdom'),
        (N'Isaac Newton',    N'If I have seen further',            N'era',        N'classic'),
        (N'Isaac Newton',    N'If I have seen further',            N'science',    N'knowledge'),
        (N'Albert Einstein', N'Imagination is more important',     N'era',        N'modern'),
        (N'Albert Einstein', N'Imagination is more important',     N'science',    N'imagination'),
        (N'Albert Einstein', N'Imagination is more important',     N'science',    N'knowledge'),
        (N'Nikola Tesla',    N'The present is theirs',             N'era',        N'modern'),
        (N'Nikola Tesla',    N'The present is theirs',             N'science',    N'future'),
        (N'Grace Hopper',    N'(deleted) The most dangerous',      N'era',        N'classic'),
        (N'Grace Hopper',    N'(deleted) The most dangerous',      N'era',        N'modern')
     ) AS v(Author, TextStart, Category, TagName)
INNER JOIN dbo.Authors AS a ON a.Name = v.Author
INNER JOIN dbo.Quotes  AS q ON q.AuthorId = a.Id AND q.Text LIKE v.TextStart + N'%'
INNER JOIN dbo.Categories AS c ON c.Name = v.Category
INNER JOIN dbo.Tags    AS t ON t.CategoryId = c.Id AND t.Name = v.TagName;

COMMIT TRANSACTION;

SELECT c.Name AS Category, t.Name AS Tag, COUNT(qt.QuoteId) AS Quotes
FROM dbo.Categories AS c
INNER JOIN dbo.Tags AS t ON t.CategoryId = c.Id
LEFT JOIN dbo.QuoteTags AS qt ON qt.TagId = t.Id
GROUP BY c.Name, t.Name
ORDER BY c.Name, t.Name;
