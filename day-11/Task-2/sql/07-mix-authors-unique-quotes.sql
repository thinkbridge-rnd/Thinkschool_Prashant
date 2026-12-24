-- Day 11 Task 2: makes every row in the quotes list different.
--   * the author changes on every row: 100 different authors before any name comes back
--   * all 1,000 quote texts are different
-- Run after 06-keep-100-authors.sql. Still 100 authors x 10 quotes. Quote Ids stay the same.
-- The authors and quotes are fictional test data.
-- One transaction: if a check fails, nothing changes. Safe to run twice (same result).
USE QuotesDay11Task2;
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;
SET QUOTED_IDENTIFIER ON;

IF DB_NAME() <> N'QuotesDay11Task2'
    THROW 50001, 'Wrong database: connect to QuotesDay11Task2 first.', 1;

IF (SELECT COUNT(*) FROM dbo.Authors) <> 100 OR (SELECT COUNT(*) FROM dbo.Quotes) <> 1000
    THROW 50002, 'Expected 100 authors and 1000 quotes: run 06-keep-100-authors.sql first. Nothing was changed.', 1;

-- 40 subjects x 25 endings = 1,000 different sentences.
DECLARE @Subjects TABLE (n INT PRIMARY KEY, Txt NVARCHAR(60));
INSERT INTO @Subjects (n, Txt) VALUES
(0, N'Patience'),           (1, N'Courage'),          (2, N'Curiosity'),       (3, N'Kindness'),
(4, N'Discipline'),         (5, N'Honesty'),          (6, N'Hope'),            (7, N'Hard work'),
(8, N'Humility'),           (9, N'Imagination'),      (10, N'Gratitude'),      (11, N'A good habit'),
(12, N'A quiet mind'),      (13, N'A clear purpose'), (14, N'Friendship'),     (15, N'Wisdom'),
(16, N'An honest mistake'), (17, N'A simple life'),   (18, N'Perseverance'),   (19, N'A good book'),
(20, N'Trust'),             (21, N'Forgiveness'),     (22, N'Creativity'),     (23, N'A steady heart'),
(24, N'Laughter'),          (25, N'Self-respect'),    (26, N'A bold idea'),    (27, N'Compassion'),
(28, N'Careful listening'), (29, N'Integrity'),       (30, N'A generous act'), (31, N'Teamwork'),
(32, N'Optimism'),          (33, N'A brave question'),(34, N'Loyalty'),        (35, N'Practice'),
(36, N'An open mind'),      (37, N'Self-belief'),     (38, N'A kind word'),    (39, N'Determination');

DECLARE @Endings TABLE (n INT PRIMARY KEY, Txt NVARCHAR(100));
INSERT INTO @Endings (n, Txt) VALUES
(0, N'turns small steps into long journeys.'),
(1, N'opens doors that force never could.'),
(2, N'teaches what success forgets to mention.'),
(3, N'is worth more than a hundred promises.'),
(4, N'grows stronger every time it is shared.'),
(5, N'lights the road when the map runs out.'),
(6, N'asks little and gives back a great deal.'),
(7, N'changes the person before it changes the world.'),
(8, N'is the beginning of every lasting change.'),
(9, N'speaks softly but is heard for years.'),
(10, N'makes an ordinary day worth remembering.'),
(11, N'finds a way where others find an excuse.'),
(12, N'is a teacher that never raises its voice.'),
(13, N'builds what luck alone cannot keep.'),
(14, N'carries us further than talent does.'),
(15, N'is best measured on difficult days.'),
(16, N'leaves the world a little better than before.'),
(17, N'gives tomorrow a reason to arrive.'),
(18, N'costs nothing and is still rare.'),
(19, N'begins again after every failure.'),
(20, N'plants trees whose shade others will enjoy.'),
(21, N'turns strangers into neighbours.'),
(22, N'stays when applause has gone home.'),
(23, N'makes heavy work feel lighter.'),
(24, N'sees a path where fear sees a wall.');

BEGIN TRANSACTION;

DECLARE @Authors TABLE (n INT PRIMARY KEY, Id INT);
INSERT INTO @Authors (n, Id)
SELECT ROW_NUMBER() OVER (ORDER BY Id) - 1, Id
FROM dbo.Authors;

-- r = the row's place in the list (0-999), in the order the API sorts: by Id.
DECLARE @Rows TABLE (Id INT PRIMARY KEY, r INT);
INSERT INTO @Rows (Id, r)
SELECT Id, ROW_NUMBER() OVER (ORDER BY Id) - 1
FROM dbo.Quotes;

-- Subject and ending both move on every row. Their pair would repeat after 200 rows,
-- so the ending shifts by one more for each block of 200: 1,000 different pairs.
UPDATE q
SET AuthorId = a.Id,
    [Text]   = CONCAT(s.Txt, N' ', e.Txt)
FROM dbo.Quotes q
JOIN @Rows     x ON x.Id = q.Id
JOIN @Authors  a ON a.n = x.r % 100
JOIN @Subjects s ON s.n = x.r % 40
JOIN @Endings  e ON e.n = (x.r + x.r / 200) % 25;

IF (SELECT COUNT(DISTINCT CAST([Text] AS NVARCHAR(200))) FROM dbo.Quotes) <> 1000
   OR EXISTS (SELECT 1 FROM dbo.Authors a
              WHERE (SELECT COUNT(*) FROM dbo.Quotes q WHERE q.AuthorId = a.Id) <> 10)
    THROW 50003, 'The result was not 1000 different quotes, 10 per author. Nothing was changed.', 1;

COMMIT TRANSACTION;

ALTER INDEX ALL ON dbo.Quotes REBUILD;
GO

-- Check: expect 100 / 1000 / 1000, then 20 rows that are all different.
SELECT (SELECT COUNT(*) FROM dbo.Authors) AS Authors,
       (SELECT COUNT(*) FROM dbo.Quotes) AS Quotes,
       (SELECT COUNT(DISTINCT CAST([Text] AS NVARCHAR(200))) FROM dbo.Quotes) AS DifferentQuotes;

SELECT TOP (20) q.Id, a.Name AS AuthorName, q.[Text]
FROM dbo.Quotes q
JOIN dbo.Authors a ON a.Id = q.AuthorId
ORDER BY q.Id;
