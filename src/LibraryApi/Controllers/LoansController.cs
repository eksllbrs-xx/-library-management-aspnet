using LibraryApi.Data;
using LibraryApi.Dtos;
using LibraryApi.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LibraryApi.Controllers;

[ApiController]
[Route("api")]
public class LoansController(LoanService loans, LibraryDbContext db) : ControllerBase
{
    /// <summary>Borrow a book. Enforces availability, the active-loan limit and the overdue block.</summary>
    [HttpPost("loans")]
    public async Task<ActionResult<LoanDto>> Checkout(CheckoutRequest req) =>
        ToResult(await loans.CheckoutAsync(req.MemberId, req.BookId), created: true);

    /// <summary>Return a book. Calculates the late fee.</summary>
    [HttpPost("loans/{id:int}/return")]
    public async Task<ActionResult<LoanDto>> Return(int id) => ToResult(await loans.ReturnAsync(id));

    [HttpGet("loans/overdue")]
    public Task<List<LoanDto>> Overdue() => loans.GetOverdueAsync();

    /// <summary>Report: most borrowed books (GROUP BY in SQL).</summary>
    [HttpGet("reports/popular-books")]
    public async Task<List<PopularBookDto>> PopularBooks([FromQuery] int top = 5) =>
        await db.Loans.AsNoTracking()
            .GroupBy(l => new { l.BookId, l.Book.Title })
            .OrderByDescending(g => g.Count()).ThenBy(g => g.Key.Title)   // sort before projecting so EF can translate it to SQL
            .Take(Math.Clamp(top, 1, 50))
            .Select(g => new PopularBookDto(g.Key.BookId, g.Key.Title, g.Count()))
            .ToListAsync();

    private ActionResult<LoanDto> ToResult(Outcome<LoanDto> outcome, bool created = false) => outcome.Status switch
    {
        OutcomeStatus.Ok when created => StatusCode(201, outcome.Value),
        OutcomeStatus.Ok => outcome.Value!,
        OutcomeStatus.NotFound => Problem(outcome.Error, statusCode: 404),
        _ => Problem(outcome.Error, statusCode: 409),
    };
}
