USE QuotesDay11Task2;
GO

SELECT Id, Name
FROM Authors
ORDER BY Id;


INSERT INTO Quotes
(
    Text,
    AuthorId,
    CreatedAt
)
VALUES
(
    'Learning CQRS with MediatR using Claude and Chatgpt Also using the Gemini',
    2, -- Replace with an existing AuthorId
    GETUTCDATE()
);
GO

SELECT
    q.Id,
    q.Text,
    a.Name AS AuthorName,
    q.CreatedAt
FROM Quotes q
INNER JOIN Authors a
    ON q.AuthorId = a.Id
ORDER BY q.Id DESC;