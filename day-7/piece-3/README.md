# Day 7 Piece 3: Set operations from a spec

Three business questions, turned into SQL with UNION, INTERSECT and EXCEPT:

1. Which authors have quotes but no tags?
2. Which authors are in both the 'classic' and the 'modern' sets?
3. What is the combined, distinct tag list across two categories?

This piece uses the same local `QuotesDay7` database and the quotes already in it. It adds categories and tags, which the schema did not have.

## Schema change

```
Authors (Id, Name)
Quotes  (Id, AuthorId → Authors, Text, CreatedAt, IsDeleted, OwnerId)
Categories (Id, Name)                          NEW: unique Name
Tags       (Id, CategoryId → Categories, Name) NEW: unique (CategoryId, Name)
QuoteTags  (QuoteId → Quotes, TagId → Tags)    NEW: primary key (QuoteId, TagId), many-to-many
```

A **category** is a group of tags. A **tag** is the label put on a quote, and it belongs to one category. Quotes link only to tags, never directly to a category.

| Category | Tags | Used for |
|---|---|---|
| `era` | classic, modern | Q2: these two tags define the 'classic' and 'modern' sets |
| `philosophy` | wisdom, mind, time, virtue | Q3 |
| `science` | imagination, knowledge, mind, future | Q3: `mind` is in both categories on purpose |

## Run it (PowerShell)

```powershell
# 1. Create the Categories, Tags and QuoteTags tables (migration AddCategoriesAndTags)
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
    INNER JOIN dbo.Categories AS c ON c.Id = t.CategoryId
    WHERE q.IsDeleted = 0 AND c.Name = N'era' AND t.Name = N'classic'
    INTERSECT
    SELECT q.AuthorId
    FROM dbo.Quotes AS q
    INNER JOIN dbo.QuoteTags AS qt ON qt.QuoteId = q.Id
    INNER JOIN dbo.Tags      AS t  ON t.Id = qt.TagId
    INNER JOIN dbo.Categories AS c ON c.Id = t.CategoryId
    WHERE q.IsDeleted = 0 AND c.Name = N'era' AND t.Name = N'modern'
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
SELECT t.Name AS Tag
FROM dbo.Tags AS t INNER JOIN dbo.Categories AS c ON c.Id = t.CategoryId
WHERE c.Name = N'philosophy'
UNION
SELECT t.Name
FROM dbo.Tags AS t INNER JOIN dbo.Categories AS c ON c.Id = t.CategoryId
WHERE c.Name = N'science'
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
- The SELECT has only the tag name. With the category name added, the two `mind` rows would differ and both would stay.

## Files changed

| File | Change | Why |
|---|---|---|
| `QuotesApi/Domain/Category.cs` | **New**: `Id`, `Name` | A category is its own thing (a group of tags), so it gets its own table instead of a text column repeated on every tag |
| `QuotesApi/Domain/Tag.cs` | **New**: `Id`, `CategoryId`, `Name` | The questions need tags; each tag points to its category by foreign key |
| `QuotesApi/Domain/QuoteTag.cs` | **New**: `QuoteId`, `TagId` | A quote has many tags and a tag is on many quotes, so they need a link table |
| `QuotesApi/Infrastructure/QuotesDbContext.cs` | Maps `Categories` (unique `Name`), `Tags` (foreign key to `Categories`, unique `(CategoryId, Name)`, a category with tags can't be deleted) and `QuoteTags` (key `(QuoteId, TagId)`, cascade delete) | The same tag name may exist in two categories, but not twice in one, and a quote can't carry the same tag twice |
| `QuotesApi/Migrations/*_AddCategoriesAndTags.cs` (+ Designer, snapshot) | **New**, generated | Creates the three tables. It only adds tables, so no existing data is touched and no hand edit was needed. |
| `sql/02-seed-tags.sql` | **New** | Adds the categories and tags, then tags the quotes already in the database, matched by author and text because Ids differ between databases |
| `sql/03-set-operations.sql` | **New** | The three questions |
| `sql/02-window-functions.sql`, `sql/03-running-count-and-gap.sql` | Removed from this copy | They belong to Piece 2 |
