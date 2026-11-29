# Study Notes: understand it before you show it

DB Gurus asks for C#, ASP.NET, SQL Server and following specifications. Be ready to explain every part of this project in your own words, and never claim more than you understand.

## How a request flows
`HTTP request → Controller → (LoanService for business rules) → LibraryDbContext (EF Core) → SQL Server`

1. **Program.cs** sets everything up: it chooses the database provider (SQL Server, or SQLite for quick runs), registers services for dependency injection, applies migrations at startup, and turns on Swagger and ProblemDetails.
2. **Controllers** handle HTTP. `[ApiController]` validates the DataAnnotations on the request records automatically and returns 400 with the errors.
3. **LoanService** holds the rules: copies available, active-loan limit, overdue block, late fee. It returns an `Outcome` (Ok, NotFound or Conflict), and the controller turns that into 200/201, 404 or 409.
4. **LibraryDbContext** describes the schema: lengths, unique indexes, the filtered RFID index, the check constraint, decimal precision, foreign keys.

## Things to be able to explain
- **Why `AsNoTracking()`** on read queries? EF doesn't need to watch for changes, which makes it faster and lighter.
- **Why is `ToDtoExpr` an Expression?** EF translates it to SQL, so "available copies" is calculated in the database with a subquery, not by loading every loan into C#.
- **The popular-books report:** `GroupBy` + `Count` becomes `GROUP BY ... COUNT(*)` in SQL. We sort *before* `Select`, because EF can't translate `ORDER BY` on the fields of a record created inside the query. (I hit this bug while building it, and that's how it was fixed. It's a good story for the interview.)
- **Filtered unique index** (`WHERE [RfidTag] IS NOT NULL`): many books have no tag, but a tag can't be used twice.
- **`OnDelete(Restrict)`:** you can't delete a book or member that has loan history, because that would destroy records.
- **UTC value converter:** SQL Server's `datetime2` has no time zone, so dates are marked as UTC when they're read back.
- **TimeProvider:** the service asks an injected clock for "now". The tests swap in a `FakeClock` and move it forward 17 days to test late fees, without waiting.
- **Migrations:** `dotnet ef migrations add InitialCreate` generated `Data/Migrations`, and `dotnet ef migrations script --idempotent` generated `sql/LibraryDb.sql`, which is safe to run more than once.

## Read the generated SQL
Open `sql/LibraryDb.sql` and find `CREATE TABLE`, `PRIMARY KEY`, `FOREIGN KEY`, `CHECK`, and the filtered index. Then look at how EF turns the C# configuration in `LibraryDbContext` into T-SQL.

## Likely interview questions
- *"What if two people borrow the last copy at the same moment?"* Right now both could pass the check. To fix it, use a serializable transaction, a `rowversion` concurrency token, or an `UPDATE ... WHERE available > 0` and check the rows affected. This is listed in the README as a next step.
- *"Why return 409?"* The request is valid, but it conflicts with the current state: no copies left, or a duplicate ISBN.
- *"How would you add authentication?"* ASP.NET Core Identity or JWT bearer tokens, with `[Authorize(Roles = "Librarian")]` on admin endpoints.
- *"How do you test it?"* `WebApplicationFactory` starts the real app in memory with a temporary database, and the tests call it through HTTP like a real client.

## Before mentioning it to DB Gurus
1. Run `dotnet test` (19 passing) and open `/swagger` and try the endpoints yourself.
2. Make one small change yourself, such as adding a `Phone` field to `Member` with a new migration (`dotnet ef migrations add AddMemberPhone`). Then you have hands-on experience with migrations.
