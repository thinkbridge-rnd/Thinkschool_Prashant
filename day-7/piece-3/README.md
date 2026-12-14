# Day 7 Piece 3: Set operations from a spec

Three business questions, turned into SQL with UNION, INTERSECT and EXCEPT:

1. Which authors have quotes but no tags?
2. Which authors are in both the 'classic' and the 'modern' sets?
3. What is the combined, distinct tag list across two categories?

This piece uses the same local `QuotesDay7` database and the quotes already in it. It adds tags, which the schema did not have.

## Schema change

```
Authors (Id, Name)
Quotes  (Id, AuthorId → Authors, Text, CreatedAt, IsDeleted, OwnerId)
Tags      (Id, Category, Name)        NEW: unique (Category, Name)
QuoteTags (QuoteId → Quotes, TagId → Tags)   NEW: primary key (QuoteId, TagId), many-to-many
```

| Category | Tags | Used for |
|---|---|---|
| `era` | classic, modern | Q2: these two tags define the 'classic' and 'modern' sets |
| `philosophy` | wisdom, mind, time, virtue | Q3 |
| `science` | imagination, knowledge, mind, future | Q3: `mind` is in both categories on purpose |

## Run it (PowerShell)

```powershell
# 1. Create the Tags and QuoteTags tables (migration AddTags)
cd d:\thinkSchool\day-7\piece-3\QuotesApi
$env:ASPNETCORE_ENVIRONMENT = "Development"
$env:KeyVault__Uri = ""
dotnet ef database update
cd ..

# 2. Tag the quotes (safe to run again)
sqlcmd -S "localhost\SQLEXPRESS" -d QuotesDay7 -E -W -i sql\02-seed-tags.sql

# 3. The three questions
sqlcmd -S "localhost\SQLEXPRESS" -d QuotesDay7 -E -W -i sql\03-set-operations.sql
```

`sql\01-seed.sql` (from Piece 1) recreates the base quotes if needed. Run it before step 2.

## The answers

### Q1. Authors with quotes but no tags: `EXCEPT`

```sql
WITH Untagged AS (
    SELECT q.AuthorId FROM dbo.Quotes AS q WHERE q.IsDeleted = 0
    EXCEPT
    SELECT q.AuthorId
    FROM dbo.Quotes AS q
    INNER JOIN dbo.QuoteTags AS qt ON qt.QuoteId = q.Id
    WHERE q.IsDeleted = 0
)
SELECT a.Id AS AuthorId, a.Name AS Author
FROM Untagged AS u
INNER JOIN dbo.Authors AS a ON a.Id = u.AuthorId
ORDER BY a.Name;
```

| AuthorId | Author |
|---|---|
| 1 | Legacy Author |
| 2 | Other Legacy |

The question asks for authors with quotes, minus authors with tagged quotes, which is EXCEPT.
- Epictetus has untagged quotes but also a tagged one, so he isn't in the answer.
- Ada Lovelace has no quotes, and Grace Hopper has only a deleted quote, so neither is "with quotes".
- The set is built on `AuthorId`, the key. Names are joined on afterwards.

### Q2. Authors in both the classic and the modern set: `INTERSECT`

```sql
WITH Both AS (
    SELECT q.AuthorId
    FROM dbo.Quotes AS q
    INNER JOIN dbo.QuoteTags AS qt ON qt.QuoteId = q.Id
    INNER JOIN dbo.Tags      AS t  ON t.Id = qt.TagId
    WHERE q.IsDeleted = 0 AND t.Category = N'era' AND t.Name = N'classic'
    INTERSECT
    SELECT q.AuthorId
    FROM dbo.Quotes AS q
    INNER JOIN dbo.QuoteTags AS qt ON qt.QuoteId = q.Id
    INNER JOIN dbo.Tags      AS t  ON t.Id = qt.TagId
    WHERE q.IsDeleted = 0 AND t.Category = N'era' AND t.Name = N'modern'
)
SELECT a.Id AS AuthorId, a.Name AS Author
FROM Both AS b
INNER JOIN dbo.Authors AS a ON a.Id = b.AuthorId
ORDER BY a.Name;
```

| AuthorId | Author |
|---|---|
| 4 | Marcus Aurelius |
| 3 | Seneca |

"In both sets" is INTERSECT.
- Seneca and Marcus Aurelius have classic quotes plus one "New quote … practice" tagged modern.
- Newton and Epictetus are only classic; Einstein and Tesla are only modern.
- Grace Hopper's quote is tagged both, but it is soft-deleted, so she correctly doesn't appear.

### Q3. Distinct tags across the philosophy and science categories: `UNION`

```sql
SELECT t.Name AS Tag FROM dbo.Tags AS t WHERE t.Category = N'philosophy'
UNION
SELECT t.Name       FROM dbo.Tags AS t WHERE t.Category = N'science'
ORDER BY Tag;
```

| Tag |
|---|
| future |
| imagination |
| knowledge |
| mind |
| time |
| virtue |
| wisdom |

"Combined, distinct" is UNION, not UNION ALL.
- `mind` is in both categories and is listed once: UNION returns 7 rows, UNION ALL returns 8.
- The SELECT has only `Name`. With `Category` added, the two `mind` rows would differ and both would stay.

## Files changed

| File | Change | Why |
|---|---|---|
| `QuotesApi/Domain/Tag.cs` | **New**: `Id`, `Category`, `Name` | The questions need tags, and tags grouped in categories |
| `QuotesApi/Domain/QuoteTag.cs` | **New**: `QuoteId`, `TagId` | A quote has many tags and a tag is on many quotes, so they need a link table |
| `QuotesApi/Infrastructure/QuotesDbContext.cs` | Maps `Tags` (unique `(Category, Name)`) and `QuoteTags` (key `(QuoteId, TagId)`, foreign keys with cascade delete) | The same name may exist in two categories, but not twice in one, and a quote can't carry the same tag twice |
| `QuotesApi/Migrations/*_AddTags.cs` (+ Designer, snapshot) | **New**, generated | Creates the two tables. It only adds tables, so no existing data is touched and no hand edit was needed. |
| `sql/02-seed-tags.sql` | **New** | Tags the quotes already in the database, matched by author and text because Ids differ between databases |
| `sql/03-set-operations.sql` | **New** | The three questions |
| `sql/02-window-functions.sql`, `sql/03-running-count-and-gap.sql` | Removed from this copy | They belong to Piece 2 |
