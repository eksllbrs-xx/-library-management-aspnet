using LibraryApi.Data;
using LibraryApi.Dtos;
using LibraryApi.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace LibraryApi.Services;

public class LibraryOptions
{
    public int LoanDays { get; set; } = 14;
    public int MaxActiveLoansPerMember { get; set; } = 3;
    public decimal LateFeePerDay { get; set; } = 10.00m;
}

public enum OutcomeStatus { Ok, NotFound, Conflict }

public record Outcome<T>(OutcomeStatus Status, T? Value = default, string? Error = null)
{
    public static Outcome<T> Ok(T value) => new(OutcomeStatus.Ok, value);
    public static Outcome<T> NotFound(string error) => new(OutcomeStatus.NotFound, default, error);
    public static Outcome<T> Conflict(string error) => new(OutcomeStatus.Conflict, default, error);
}

/// <summary>Business rules for borrowing and returning books.</summary>
public class LoanService(LibraryDbContext db, TimeProvider clock, IOptions<LibraryOptions> options)
{
    private readonly LibraryOptions _opt = options.Value;

    public async Task<Outcome<LoanDto>> CheckoutAsync(int memberId, int bookId, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow().UtcDateTime;

        var member = await db.Members.FindAsync([memberId], ct);
        if (member is null) return Outcome<LoanDto>.NotFound($"Member {memberId} not found.");
        if (!member.IsActive) return Outcome<LoanDto>.Conflict("Member account is inactive.");

        var book = await db.Books.FindAsync([bookId], ct);
        if (book is null) return Outcome<LoanDto>.NotFound($"Book {bookId} not found.");

        var memberLoans = db.Loans.Where(l => l.MemberId == memberId && l.ReturnedAtUtc == null);
        if (await memberLoans.AnyAsync(l => l.DueAtUtc < now, ct))
            return Outcome<LoanDto>.Conflict("Member has overdue books. Return them before borrowing more.");
        if (await memberLoans.CountAsync(ct) >= _opt.MaxActiveLoansPerMember)
            return Outcome<LoanDto>.Conflict($"Member already has the maximum of {_opt.MaxActiveLoansPerMember} active loans.");

        var onLoan = await db.Loans.CountAsync(l => l.BookId == bookId && l.ReturnedAtUtc == null, ct);
        if (onLoan >= book.TotalCopies)
            return Outcome<LoanDto>.Conflict($"No copies of '{book.Title}' are available.");

        var loan = new Loan
        {
            BookId = bookId,
            MemberId = memberId,
            LoanedAtUtc = now,
            DueAtUtc = now.AddDays(_opt.LoanDays),
        };
        db.Loans.Add(loan);
        await db.SaveChangesAsync(ct);

        loan.Book = book;
        loan.Member = member;
        return Outcome<LoanDto>.Ok(ToDto(loan, now));
    }

    public async Task<Outcome<LoanDto>> ReturnAsync(int loanId, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var loan = await db.Loans.Include(l => l.Book).Include(l => l.Member)
            .FirstOrDefaultAsync(l => l.Id == loanId, ct);
        if (loan is null) return Outcome<LoanDto>.NotFound($"Loan {loanId} not found.");
        if (loan.ReturnedAtUtc is not null) return Outcome<LoanDto>.Conflict("This loan was already returned.");

        loan.ReturnedAtUtc = now;
        loan.LateFee = DaysOverdue(loan.DueAtUtc, now) * _opt.LateFeePerDay;
        await db.SaveChangesAsync(ct);
        return Outcome<LoanDto>.Ok(ToDto(loan, now));
    }

    public async Task<List<LoanDto>> GetOverdueAsync(CancellationToken ct = default)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var loans = await db.Loans.AsNoTracking().Include(l => l.Book).Include(l => l.Member)
            .Where(l => l.ReturnedAtUtc == null && l.DueAtUtc < now)
            .OrderBy(l => l.DueAtUtc)
            .ToListAsync(ct);
        return loans.Select(l => ToDto(l, now)).ToList();
    }

    public async Task<List<LoanDto>> GetForMemberAsync(int memberId, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var loans = await db.Loans.AsNoTracking().Include(l => l.Book).Include(l => l.Member)
            .Where(l => l.MemberId == memberId)
            .OrderByDescending(l => l.LoanedAtUtc)
            .ToListAsync(ct);
        return loans.Select(l => ToDto(l, now)).ToList();
    }

    /// <summary>Whole days late; a book returned on the due day or earlier is 0.</summary>
    public static int DaysOverdue(DateTime dueUtc, DateTime atUtc) =>
        atUtc <= dueUtc ? 0 : (int)Math.Ceiling((atUtc - dueUtc).TotalDays);

    private static LoanDto ToDto(Loan l, DateTime now) => new(
        l.Id, l.BookId, l.Book.Title, l.MemberId, l.Member.FullName,
        l.LoanedAtUtc, l.DueAtUtc, l.ReturnedAtUtc, l.LateFee,
        DaysOverdue(l.DueAtUtc, l.ReturnedAtUtc ?? now));
}
