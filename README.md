# Library Management API: ASP.NET Core 8 + EF Core + SQL Server

A database-driven **ASP.NET Core Web API** for running a library. It manages books (including RFID-tagged copies for self-checkout), members and loans, with real business rules, and stores everything in **SQL Server** through Entity Framework Core migrations.

Based on an RFID-enabled library management system I originally built in C# and MySQL, rebuilt here with ASP.NET Core and SQL Server.

## Features
- **Books:** create, read, update and delete; search by title, author or ISBN with paging; lookup by **RFID tag**. Available copies are calculated in SQL.
- **Members:** register (case-insensitive unique email), list, and view loan history.
- **Loans (business rules):**
  - a book can't be borrowed when all its copies are out
  - each member has a maximum number of active loans (configurable)
  - members with **overdue** books can't borrow more
  - **late fees** are calculated on return (per day, configurable)
  - a book with loan history can't be deleted, and total copies can't drop below the number on loan
- **Report:** most-borrowed books (`GROUP BY` translated to SQL).
- **Validation:** DataAnnotations, with errors returned as standard **ProblemDetails** (400, 404, 409).
- **SQL Server schema** via EF Core migration: unique indexes, a **filtered unique index** for RFID tags, a check constraint, `decimal(10,2)` money, restrictive foreign keys, and covering indexes for the loan queries. Idempotent T-SQL script in `sql/LibraryDb.sql`.
- **19 automated tests** (xUnit + `WebApplicationFactory`). They start the real API and use a **fake clock** to test due dates and late fees.
- Swagger UI at `/swagger`.

## Tech
C# 12 · .NET 8 · ASP.NET Core Web API · Entity Framework Core 8 · SQL Server 2022 · xUnit · Swagger · Docker

## Run it

### Option A: quick start with SQLite (no SQL Server needed)
```bash
cd src/LibraryApi
dotnet run --launch-profile http        # Development settings: SQLite plus sample data
```
Open http://localhost:5223/swagger

### Option B: SQL Server
```bash
docker compose up -d                    # starts SQL Server 2022 on port 1433
cd src/LibraryApi
export ConnectionStrings__Library="Server=localhost,1433;Database=LibraryDb;User Id=sa;Password=Dev_Passw0rd!2026;TrustServerCertificate=True"
export Database__SeedSampleData=true
ASPNETCORE_ENVIRONMENT=Production dotnet run --no-launch-profile --urls http://localhost:5223
```
The app applies the EF Core migration automatically when it starts. To create the database by hand instead, run `sql/LibraryDb.sql` in SSMS or Azure Data Studio.

### Tests
```bash
dotnet test
```

## API overview
| Method | Route | Description |
|---|---|---|
| GET | `/api/books?q=&page=&pageSize=` | Search books (paged) |
| GET | `/api/books/{id}` | Get a book, with available copies |
| GET | `/api/books/by-rfid/{tag}` | Find a book by RFID tag |
| POST / PUT / DELETE | `/api/books[/{id}]` | Create, update or delete a book |
| GET / POST | `/api/members` | List or register members |
| GET | `/api/members/{id}/loans` | A member's loan history |
| POST | `/api/loans` | Borrow a book `{ "memberId": 1, "bookId": 3 }` |
| POST | `/api/loans/{id}/return` | Return a book (calculates the late fee) |
| GET | `/api/loans/overdue` | Overdue loans report |
| GET | `/api/reports/popular-books?top=5` | Most-borrowed books |

## Project structure
```
src/LibraryApi/
  Controllers/      Books, Members, Loans (HTTP layer)
  Services/         LoanService: borrowing rules, late fees
  Data/             DbContext (schema config), migrations, seed data
  Models/ Dtos/     Entities and request/response records
tests/LibraryApi.Tests/   Integration and unit tests
sql/LibraryDb.sql         Generated idempotent T-SQL schema script
docker-compose.yml        Local SQL Server
```

## Configuration
`appsettings.json` sets `Library:LoanDays` (14), `Library:MaxActiveLoansPerMember` (3), `Library:LateFeePerDay` (10.00), `Database:Provider` (`SqlServer` or `Sqlite`) and `ConnectionStrings:Library`. Override any of them with environment variables, e.g. `Library__LateFeePerDay=5`.

## Possible next steps
- Guard against two people borrowing the last copy at the same moment (serializable transaction or a `rowversion` concurrency token).
- Authentication and roles (librarian vs member).
- A Razor Pages or Blazor front end for librarians.
