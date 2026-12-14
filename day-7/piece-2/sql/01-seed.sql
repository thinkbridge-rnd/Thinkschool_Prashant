/*
    Day 7 Piece 2: seed data for the join and CTE scripts.
    Run after the API has applied its migrations (it does so at startup), against the Day 7 database:

        sqlcmd -S "localhost\SQLEXPRESS" -d QuotesDay7 -E -i sql\01-seed.sql

    Safe to run again: it removes its own quotes (OwnerId = 'seed:day7') and only adds missing authors.

    The data is chosen to catch the usual mistakes:
      - Ada Lovelace        has no quotes at all       -> must still appear, with QuoteCount 0 (LEFT JOIN)
      - Grace Hopper        has only a deleted quote   -> must also show 0, not 1
      - Marcus Aurelius     his two newest share a CreatedAt -> the tie is broken by Id, so "latest" is stable
      - Seneca              one deleted quote is the newest -> the latest *live* quote must win
*/
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON; -- required by the filtered index IX_Quotes_AuthorId_CreatedAt (sqlcmd defaults it to OFF)
SET XACT_ABORT ON; -- any error rolls the whole seed back

BEGIN TRANSACTION;

DELETE FROM dbo.Quotes WHERE OwnerId = N'seed:day7';

INSERT INTO dbo.Authors (Name)
SELECT v.Name
FROM (VALUES
        (N'Seneca'),
        (N'Marcus Aurelius'),
        (N'Epictetus'),
        (N'Grace Hopper'),
        (N'Ada Lovelace')
     ) AS v(Name)
WHERE NOT EXISTS (SELECT 1 FROM dbo.Authors a WHERE a.Name = v.Name);

-- An INNER JOIN on the name turns each row's author name into its AuthorId.
INSERT INTO dbo.Quotes (AuthorId, Text, IsDeleted, OwnerId, CreatedAt)
SELECT a.Id, v.Text, v.IsDeleted, N'seed:day7', v.CreatedAt
FROM (VALUES
        (N'Seneca',          N'Luck is what happens when preparation meets opportunity.',      0, CAST('2026-09-01T08:00:00' AS datetime2)),
        (N'Seneca',          N'We suffer more often in imagination than in reality.',          0, CAST('2026-10-15T09:30:00' AS datetime2)),
        (N'Seneca',          N'While we wait for life, life passes.',                          0, CAST('2026-11-20T18:45:00' AS datetime2)),
        (N'Seneca',          N'(deleted) Newest, but soft-deleted: must not be the latest.',   1, CAST('2026-12-01T12:00:00' AS datetime2)),
        (N'Marcus Aurelius', N'The happiness of your life depends upon the quality of your thoughts.', 0, CAST('2026-08-05T07:00:00' AS datetime2)),
        (N'Marcus Aurelius', N'Waste no more time arguing what a good man should be. Be one.', 0, CAST('2026-11-30T10:00:00' AS datetime2)),
        (N'Marcus Aurelius', N'You have power over your mind, not outside events.',           0, CAST('2026-11-30T10:00:00' AS datetime2)),
        (N'Epictetus',       N'Wealth consists not in having great possessions, but in having few wants.', 0, CAST('2026-07-12T14:20:00' AS datetime2)),
        (N'Grace Hopper',    N'(deleted) The most dangerous phrase is: we have always done it this way.', 1, CAST('2026-10-01T11:00:00' AS datetime2)),
        (N'Seneca', N'New quote - Seneca practice.', 0, CAST('2026-11-25T09:00:00' AS datetime2)),
        (N'Marcus Aurelius', N'New quote - Marcus practice.', 0, CAST('2026-12-01T09:00:00' AS datetime2)),
        (N'Epictetus', N'New quote - Epictetus practice.', 0, CAST('2026-08-15T09:00:00' AS datetime2))
     ) AS v(Author, Text, IsDeleted, CreatedAt)
INNER JOIN dbo.Authors AS a ON a.Name = v.Author;

COMMIT TRANSACTION;

SELECT a.Name, COUNT(q.Id) AS SeededQuotes
FROM dbo.Authors AS a
LEFT JOIN dbo.Quotes AS q ON q.AuthorId = a.Id AND q.OwnerId = N'seed:day7'
GROUP BY a.Name
ORDER BY a.Name;


