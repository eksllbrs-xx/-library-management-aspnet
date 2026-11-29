using System.Net;
using System.Net.Http.Json;
using LibraryApi.Dtos;
using LibraryApi.Services;

namespace LibraryApi.Tests;

public class ApiTests : IDisposable
{
    private readonly TestApp _app = new();
    private readonly HttpClient _http;

    public ApiTests() => _http = _app.CreateClient();
    public void Dispose() => _app.Dispose();

    private async Task<BookDto> AddBook(string isbn = "9780132350884", int copies = 1, string? rfid = null, string title = "Clean Code")
    {
        var resp = await _http.PostAsJsonAsync("/api/books", new SaveBookRequest(isbn, title, "Robert C. Martin", 2008, copies, rfid));
        Assert.Equal(HttpStatusCode.Created, resp.StatusCode);
        return (await resp.Content.ReadFromJsonAsync<BookDto>())!;
    }

    private async Task<MemberDto> AddMember(string email = "maria@example.com")
    {
        var resp = await _http.PostAsJsonAsync("/api/members", new CreateMemberRequest("Maria Santos", email));
        Assert.Equal(HttpStatusCode.Created, resp.StatusCode);
        return (await resp.Content.ReadFromJsonAsync<MemberDto>())!;
    }

    private Task<HttpResponseMessage> Checkout(int memberId, int bookId) =>
        _http.PostAsJsonAsync("/api/loans", new CheckoutRequest(memberId, bookId));

    // ---------- Books ----------

    [Fact]
    public async Task Create_and_get_book()
    {
        var created = await AddBook(copies: 3);
        var fetched = await _http.GetFromJsonAsync<BookDto>($"/api/books/{created.Id}");
        Assert.Equal("Clean Code", fetched!.Title);
        Assert.Equal(3, fetched.AvailableCopies);
    }

    [Fact]
    public async Task Duplicate_isbn_returns_409()
    {
        await AddBook();
        var resp = await _http.PostAsJsonAsync("/api/books", new SaveBookRequest("9780132350884", "Copy", "X", null, 1, null));
        Assert.Equal(HttpStatusCode.Conflict, resp.StatusCode);
    }

    [Fact]
    public async Task Invalid_book_returns_400_with_validation_errors()
    {
        var resp = await _http.PostAsJsonAsync("/api/books", new SaveBookRequest("12AB", "", "Author", 1200, -1, null));
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        var body = await resp.Content.ReadAsStringAsync();
        Assert.Contains("Isbn", body);
        Assert.Contains("TotalCopies", body);
    }

    [Fact]
    public async Task Search_filters_by_title_and_pages()
    {
        await AddBook("9780000000001", title: "Python Basics");
        await AddBook("9780000000002", title: "Advanced Python");
        await AddBook("9780000000003", title: "Learning C#");

        var result = await _http.GetFromJsonAsync<PagedResult<BookDto>>("/api/books?q=Python&pageSize=1");
        Assert.Equal(2, result!.TotalCount);
        Assert.Single(result.Items);
        Assert.Equal("Advanced Python", result.Items[0].Title);   // ordered by title
    }

    [Fact]
    public async Task Find_book_by_rfid_tag()
    {
        var book = await AddBook(rfid: "E2000017221101441890");
        var found = await _http.GetFromJsonAsync<BookDto>("/api/books/by-rfid/E2000017221101441890");
        Assert.Equal(book.Id, found!.Id);
        Assert.Equal(HttpStatusCode.NotFound, (await _http.GetAsync("/api/books/by-rfid/UNKNOWN")).StatusCode);
    }

    [Fact]
    public async Task Cannot_delete_book_with_loan_history()
    {
        var book = await AddBook();
        var member = await AddMember();
        await Checkout(member.Id, book.Id);
        Assert.Equal(HttpStatusCode.Conflict, (await _http.DeleteAsync($"/api/books/{book.Id}")).StatusCode);
    }

    [Fact]
    public async Task Cannot_reduce_copies_below_number_on_loan()
    {
        var book = await AddBook(copies: 2);
        var member = await AddMember();
        await Checkout(member.Id, book.Id);
        var resp = await _http.PutAsJsonAsync($"/api/books/{book.Id}", new SaveBookRequest(book.Isbn, book.Title, book.Author, 2008, 0, null));
        Assert.Equal(HttpStatusCode.Conflict, resp.StatusCode);
    }

    // ---------- Loans ----------

    [Fact]
    public async Task Checkout_reduces_available_copies_and_sets_due_date()
    {
        var book = await AddBook(copies: 2);
        var member = await AddMember();

        var resp = await Checkout(member.Id, book.Id);
        Assert.Equal(HttpStatusCode.Created, resp.StatusCode);
        var loan = (await resp.Content.ReadFromJsonAsync<LoanDto>())!;
        Assert.Equal(_app.Clock.Now.UtcDateTime.AddDays(14), loan.DueAtUtc);

        var after = await _http.GetFromJsonAsync<BookDto>($"/api/books/{book.Id}");
        Assert.Equal(1, after!.AvailableCopies);
    }

    [Fact]
    public async Task Checkout_fails_when_no_copies_left()
    {
        var book = await AddBook(copies: 1);
        var m1 = await AddMember("a@example.com");
        var m2 = await AddMember("b@example.com");
        await Checkout(m1.Id, book.Id);

        var resp = await Checkout(m2.Id, book.Id);
        Assert.Equal(HttpStatusCode.Conflict, resp.StatusCode);
        Assert.Contains("No copies", await resp.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Checkout_fails_at_max_active_loans()
    {
        var member = await AddMember();
        for (var i = 1; i <= 3; i++)
        {
            var book = await AddBook($"978000000000{i}", title: $"Book {i}");
            var resp = await Checkout(member.Id, book.Id);
            Assert.Equal(i <= 2 ? HttpStatusCode.Created : HttpStatusCode.Conflict, resp.StatusCode);   // limit is 2 in tests
        }
    }

    [Fact]
    public async Task Checkout_unknown_member_or_book_returns_404()
    {
        var book = await AddBook();
        var member = await AddMember();
        Assert.Equal(HttpStatusCode.NotFound, (await Checkout(999, book.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Checkout(member.Id, 999)).StatusCode);
    }

    [Fact]
    public async Task Late_return_charges_fee_and_overdue_blocks_new_loans()
    {
        var book1 = await AddBook("9780000000001", copies: 1, title: "Book 1");
        var book2 = await AddBook("9780000000002", copies: 1, title: "Book 2");
        var member = await AddMember();
        var loan = (await (await Checkout(member.Id, book1.Id)).Content.ReadFromJsonAsync<LoanDto>())!;

        _app.Clock.Advance(TimeSpan.FromDays(17));   // 3 days late

        var overdue = await _http.GetFromJsonAsync<List<LoanDto>>("/api/loans/overdue");
        Assert.Equal(3, Assert.Single(overdue!).DaysOverdue);
        Assert.Equal(HttpStatusCode.Conflict, (await Checkout(member.Id, book2.Id)).StatusCode);

        var returned = await (await _http.PostAsync($"/api/loans/{loan.Id}/return", null)).Content.ReadFromJsonAsync<LoanDto>();
        Assert.Equal(30.00m, returned!.LateFee);   // 3 days x 10
        Assert.Empty((await _http.GetFromJsonAsync<List<LoanDto>>("/api/loans/overdue"))!);
        Assert.Equal(HttpStatusCode.Created, (await Checkout(member.Id, book2.Id)).StatusCode);
    }

    [Fact]
    public async Task On_time_return_has_no_fee_and_cannot_be_returned_twice()
    {
        var book = await AddBook();
        var member = await AddMember();
        var loan = (await (await Checkout(member.Id, book.Id)).Content.ReadFromJsonAsync<LoanDto>())!;
        _app.Clock.Advance(TimeSpan.FromDays(14));   // exactly on the due date

        var first = await _http.PostAsync($"/api/loans/{loan.Id}/return", null);
        Assert.Equal(0m, (await first.Content.ReadFromJsonAsync<LoanDto>())!.LateFee);
        Assert.Equal(HttpStatusCode.Conflict, (await _http.PostAsync($"/api/loans/{loan.Id}/return", null)).StatusCode);
    }

    [Fact]
    public async Task Popular_books_report_counts_loans()
    {
        var a = await AddBook("9780000000001", copies: 5, title: "Popular");
        var b = await AddBook("9780000000002", copies: 5, title: "Less popular");
        var m1 = await AddMember("a@example.com");
        var m2 = await AddMember("b@example.com");
        await Checkout(m1.Id, a.Id);
        await Checkout(m2.Id, a.Id);
        await Checkout(m1.Id, b.Id);

        var report = await _http.GetFromJsonAsync<List<PopularBookDto>>("/api/reports/popular-books");
        Assert.Equal(("Popular", 2), (report![0].Title, report[0].TimesBorrowed));
    }

    // ---------- Members ----------

    [Fact]
    public async Task Duplicate_member_email_is_case_insensitive()
    {
        await AddMember("maria@example.com");
        var resp = await _http.PostAsJsonAsync("/api/members", new CreateMemberRequest("Maria S", "MARIA@example.com"));
        Assert.Equal(HttpStatusCode.Conflict, resp.StatusCode);
    }

    // ---------- Unit test (no database) ----------

    [Theory]
    [InlineData(0, 0)]       // returned at due time
    [InlineData(-5, 0)]      // returned early
    [InlineData(1, 1)]       // 1 hour late counts as 1 day
    [InlineData(48, 2)]
    public void DaysOverdue_rounds_partial_days_up(int hoursAfterDue, int expected)
    {
        var due = new DateTime(2026, 11, 15, 9, 0, 0, DateTimeKind.Utc);
        Assert.Equal(expected, LoanService.DaysOverdue(due, due.AddHours(hoursAfterDue)));
    }
}
