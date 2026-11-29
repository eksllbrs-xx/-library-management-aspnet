using LibraryApi.Data;
using LibraryApi.Dtos;
using LibraryApi.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LibraryApi.Controllers;

[ApiController]
[Route("api/books")]
public class BooksController(LibraryDbContext db) : ControllerBase
{
    /// <summary>Search books by title, author or ISBN, with paging.</summary>
    [HttpGet]
    public async Task<PagedResult<BookDto>> Search([FromQuery] string? q, [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = db.Books.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            query = query.Where(b => b.Title.Contains(term) || b.Author.Contains(term) || b.Isbn == term);
        }

        var total = await query.CountAsync();
        var items = await query.OrderBy(b => b.Title)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(ToDtoExpr)
            .ToListAsync();
        return new PagedResult<BookDto>(items, page, pageSize, total);
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<BookDto>> Get(int id)
    {
        var book = await db.Books.AsNoTracking().Where(b => b.Id == id).Select(ToDtoExpr).FirstOrDefaultAsync();
        return book is null ? NotFound() : book;
    }

    /// <summary>Look up a book by the RFID tag scanned at a self-checkout reader.</summary>
    [HttpGet("by-rfid/{tag}")]
    public async Task<ActionResult<BookDto>> GetByRfid(string tag)
    {
        var book = await db.Books.AsNoTracking().Where(b => b.RfidTag == tag).Select(ToDtoExpr).FirstOrDefaultAsync();
        return book is null ? NotFound() : book;
    }

    [HttpPost]
    public async Task<ActionResult<BookDto>> Create(SaveBookRequest req)
    {
        if (await db.Books.AnyAsync(b => b.Isbn == req.Isbn))
            return Problem($"A book with ISBN {req.Isbn} already exists.", statusCode: 409);
        if (req.RfidTag is not null && await db.Books.AnyAsync(b => b.RfidTag == req.RfidTag))
            return Problem($"RFID tag {req.RfidTag} is already assigned to another book.", statusCode: 409);

        var book = new Book();
        Apply(book, req);
        db.Books.Add(book);
        await db.SaveChangesAsync();
        var dto = new BookDto(book.Id, book.Isbn, book.Title, book.Author, book.PublishedYear,
            book.TotalCopies, book.TotalCopies, book.RfidTag);   // a new book has no loans yet
        return CreatedAtAction(nameof(Get), new { id = book.Id }, dto);
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<BookDto>> Update(int id, SaveBookRequest req)
    {
        var book = await db.Books.FindAsync(id);
        if (book is null) return NotFound();
        if (await db.Books.AnyAsync(b => b.Isbn == req.Isbn && b.Id != id))
            return Problem($"A book with ISBN {req.Isbn} already exists.", statusCode: 409);
        if (req.RfidTag is not null && await db.Books.AnyAsync(b => b.RfidTag == req.RfidTag && b.Id != id))
            return Problem($"RFID tag {req.RfidTag} is already assigned to another book.", statusCode: 409);

        var onLoan = await db.Loans.CountAsync(l => l.BookId == id && l.ReturnedAtUtc == null);
        if (req.TotalCopies < onLoan)
            return Problem($"{onLoan} copies are currently on loan; total copies cannot be lower than that.", statusCode: 409);

        Apply(book, req);
        await db.SaveChangesAsync();
        return await Get(id);
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var book = await db.Books.FindAsync(id);
        if (book is null) return NotFound();
        if (await db.Loans.AnyAsync(l => l.BookId == id))
            return Problem("This book has loan history and cannot be deleted. Set its total copies to 0 instead.", statusCode: 409);

        db.Books.Remove(book);
        await db.SaveChangesAsync();
        return NoContent();
    }

    private static void Apply(Book book, SaveBookRequest req)
    {
        book.Isbn = req.Isbn;
        book.Title = req.Title.Trim();
        book.Author = req.Author.Trim();
        book.PublishedYear = req.PublishedYear;
        book.TotalCopies = req.TotalCopies;
        book.RfidTag = string.IsNullOrWhiteSpace(req.RfidTag) ? null : req.RfidTag.Trim();
    }

    // Translated to SQL: available copies are computed in the database, not in C#.
    private static readonly System.Linq.Expressions.Expression<Func<Book, BookDto>> ToDtoExpr = b => new BookDto(
        b.Id, b.Isbn, b.Title, b.Author, b.PublishedYear, b.TotalCopies,
        b.TotalCopies - b.Loans.Count(l => l.ReturnedAtUtc == null), b.RfidTag);
}
