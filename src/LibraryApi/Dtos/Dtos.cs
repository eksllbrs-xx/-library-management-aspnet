using System.ComponentModel.DataAnnotations;

namespace LibraryApi.Dtos;

public record BookDto(int Id, string Isbn, string Title, string Author, int? PublishedYear,
    int TotalCopies, int AvailableCopies, string? RfidTag);

public record SaveBookRequest(
    [Required, RegularExpression(@"^\d{10}(\d{3})?$", ErrorMessage = "ISBN must be 10 or 13 digits.")] string Isbn,
    [Required, StringLength(300, MinimumLength = 1)] string Title,
    [Required, StringLength(200, MinimumLength = 1)] string Author,
    [Range(1450, 2100)] int? PublishedYear,
    [Range(0, 1000)] int TotalCopies,
    [StringLength(64)] string? RfidTag);

public record MemberDto(int Id, string FullName, string Email, bool IsActive, int ActiveLoans);

public record CreateMemberRequest(
    [Required, StringLength(200, MinimumLength = 2)] string FullName,
    [Required, EmailAddress, StringLength(254)] string Email);

public record CheckoutRequest([Range(1, int.MaxValue)] int MemberId, [Range(1, int.MaxValue)] int BookId);

public record LoanDto(int Id, int BookId, string BookTitle, int MemberId, string MemberName,
    DateTime LoanedAtUtc, DateTime DueAtUtc, DateTime? ReturnedAtUtc, decimal LateFee, int DaysOverdue);

public record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount);

public record PopularBookDto(int BookId, string Title, int TimesBorrowed);
