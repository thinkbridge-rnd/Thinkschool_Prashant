-- Day 11 Task 2: turns the placeholder rows into realistic ones, in place.
--   * 'LoadTest Author n'  -> 200 different made-up author names
--   * 'Sample quote ...'   -> generated quotes, 100 different ones per author
--   * removes the 20 famous authors added by 01-seed.sql and their '(Reflection n)' quotes
-- Result: 200 authors x 100 quotes = 20,000. Kept rows keep their Id, CreatedAt and OwnerId.
-- The authors and quotes are fictional test data.
-- All changes are in one transaction: if anything fails, nothing changes. Safe to run twice.
USE QuotesDay11Task2;
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;
SET QUOTED_IDENTIFIER ON;

IF DB_NAME() <> N'QuotesDay11Task2'
    THROW 50001, 'Wrong database: connect to QuotesDay11Task2 first.', 1;

DECLARE @Placeholders INT =
    (SELECT COUNT(*) FROM dbo.Authors WHERE Name LIKE N'LoadTest Author %');

IF @Placeholders = 0
BEGIN
    PRINT 'No LoadTest authors left: nothing to change.';
    RETURN;
END;

IF @Placeholders <> 200
    THROW 50002, 'Expected exactly 200 LoadTest authors. Nothing was changed.', 1;

-- 40 first names and 25 last names. Stepping through both lists together gives
-- 200 different pairs before any pair repeats (least common multiple of 40 and 25).
DECLARE @FirstNames TABLE (n INT PRIMARY KEY, Name NVARCHAR(40));
INSERT INTO @FirstNames (n, Name) VALUES
(0, N'Aarav'),   (1, N'Emily'),    (2, N'Rohan'),    (3, N'Sofia'),   (4, N'Daniel'),
(5, N'Priya'),   (6, N'Lucas'),    (7, N'Meera'),    (8, N'Oliver'),  (9, N'Ananya'),
(10, N'Hannah'), (11, N'Vikram'),  (12, N'Clara'),   (13, N'Nikhil'), (14, N'Isabel'),
(15, N'Samuel'), (16, N'Kavya'),   (17, N'Henry'),   (18, N'Leila'),  (19, N'Arjun'),
(20, N'Grace'),  (21, N'Mateo'),   (22, N'Ishita'),  (23, N'Thomas'), (24, N'Nadia'),
(25, N'Karan'),  (26, N'Julia'),   (27, N'Omar'),    (28, N'Sneha'),  (29, N'Edward'),
(30, N'Maya'),   (31, N'Felix'),   (32, N'Divya'),   (33, N'Simon'),  (34, N'Elena'),
(35, N'Aditya'), (36, N'Naomi'),   (37, N'Victor'),  (38, N'Pooja'),  (39, N'Adrian');

DECLARE @LastNames TABLE (n INT PRIMARY KEY, Name NVARCHAR(40));
INSERT INTO @LastNames (n, Name) VALUES
(0, N'Deshmukh'),  (1, N'Whitfield'), (2, N'Kulkarni'),  (3, N'Moreau'),    (4, N'Ashworth'),
(5, N'Banerjee'),  (6, N'Lindqvist'), (7, N'Joshi'),     (8, N'Hartwell'),  (9, N'Fernandes'),
(10, N'Pemberton'),(11, N'Chauhan'),  (12, N'Okafor'),   (13, N'Bhatt'),    (14, N'Castellano'),
(15, N'Thornbury'),(16, N'Saxena'),   (17, N'Novak'),    (18, N'Pillai'),   (19, N'Ellsworth'),
(20, N'Marchetti'),(21, N'Gokhale'),  (22, N'Radcliffe'),(23, N'Haddad'),   (24, N'Winslow');

-- quote = subject + ending: 20 x 20 = 400 different sentences.
DECLARE @Subjects TABLE (n INT PRIMARY KEY, Txt NVARCHAR(60));
INSERT INTO @Subjects (n, Txt) VALUES
(0, N'Patience'),          (1, N'Courage'),            (2, N'Curiosity'),     (3, N'Kindness'),
(4, N'Discipline'),        (5, N'Honesty'),            (6, N'Hope'),          (7, N'Hard work'),
(8, N'Humility'),          (9, N'Imagination'),        (10, N'Gratitude'),    (11, N'A good habit'),
(12, N'A quiet mind'),     (13, N'A clear purpose'),   (14, N'Friendship'),   (15, N'Wisdom'),
(16, N'An honest mistake'),(17, N'A simple life'),     (18, N'Perseverance'), (19, N'A good book');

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
(19, N'begins again after every failure.');

BEGIN TRANSACTION;

-- 1. Remove the 20 famous authors. Only their '(Reflection n)' quotes are deleted; if one of
--    them has any other quote, the foreign key stops the script and everything is rolled back.
DECLARE @Famous TABLE (Id INT PRIMARY KEY);
INSERT INTO @Famous (Id)
SELECT Id
FROM dbo.Authors
WHERE Name IN
(
    N'William Shakespeare', N'Albert Einstein', N'A. P. J. Abdul Kalam', N'Mahatma Gandhi',
    N'Steve Jobs', N'Nelson Mandela', N'Isaac Newton', N'Rabindranath Tagore',
    N'Swami Vivekananda', N'Socrates', N'Aristotle', N'Plato', N'Leonardo da Vinci',
    N'Marie Curie', N'Nikola Tesla', N'Charles Darwin', N'Martin Luther King Jr.',
    N'Abraham Lincoln', N'Winston Churchill', N'Oscar Wilde'
);

DELETE q
FROM dbo.Quotes q
JOIN @Famous f ON f.Id = q.AuthorId
WHERE q.[Text] LIKE N'%(Reflection %)';

DELETE a
FROM dbo.Authors a
JOIN @Famous f ON f.Id = a.Id;

-- 2. Number the placeholder authors 0-199, then rewrite their quotes and names.
DECLARE @Authors TABLE (Id INT PRIMARY KEY, n INT);
INSERT INTO @Authors (Id, n)
SELECT Id, ROW_NUMBER() OVER (ORDER BY Id) - 1
FROM dbo.Authors
WHERE Name LIKE N'LoadTest Author %';

;WITH Numbered AS
(
    SELECT q.[Text], a.n AS AuthorNo,
           ROW_NUMBER() OVER (PARTITION BY q.AuthorId ORDER BY q.Id) - 1 AS n
    FROM dbo.Quotes q
    JOIN @Authors a ON a.Id = q.AuthorId
    WHERE q.[Text] LIKE N'Sample quote %'
)
UPDATE x
SET [Text] = CONCAT(s.Txt, N' ', e.Txt)
FROM Numbered x
JOIN @Subjects s ON s.n = x.n % 20
JOIN @Endings  e ON e.n = (x.n / 20 + x.n % 20 + x.AuthorNo) % 20;

UPDATE a
SET Name = CONCAT(f.Name, N' ', l.Name)
FROM dbo.Authors a
JOIN @Authors    x ON x.Id = a.Id
JOIN @FirstNames f ON f.n = x.n % 40
JOIN @LastNames  l ON l.n = x.n % 25;

COMMIT TRANSACTION;

-- The new texts are longer, so rebuild the indexes to keep the pages full for the load tests.
ALTER INDEX ALL ON dbo.Quotes REBUILD;
ALTER INDEX ALL ON dbo.Authors REBUILD;
GO

-- Check: expect 200 / 20000, then 20 authors with one quote each.
SELECT (SELECT COUNT(*) FROM dbo.Authors) AS Authors, (SELECT COUNT(*) FROM dbo.Quotes) AS Quotes;

SELECT TOP (20) a.Id, a.Name AS AuthorName, q.[Text]
FROM dbo.Authors a
CROSS APPLY (SELECT TOP (1) [Text] FROM dbo.Quotes WHERE AuthorId = a.Id ORDER BY Id) q
ORDER BY a.Id;
