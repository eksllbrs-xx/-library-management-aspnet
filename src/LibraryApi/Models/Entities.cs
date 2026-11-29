namespace LibraryApi.Models;

public class Book
{
    public int Id { get; set; }
    public string Isbn { get; set; } = "";
    public string Title { get; set; } = "";
    public string Author { get; set; } = "";
    public int? PublishedYear { get; set; }
    public int TotalCopies { get; set; }

    /// <summary>Optional RFID tag stuck on the book, used by self-checkout readers.</summary>
    public string? RfidTag { get; set; }

    public List<Loan> Loans { get; set; } = new();
}

public class Member
{
    public int Id { get; set; }
    public string FullName { get; set; } = "";
    public string Email { get; set; } = "";
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAtUtc { get; set; }

    public List<Loan> Loans { get; set; } = new();
}

public class Loan
{
    public int Id { get; set; }
    public int BookId { get; set; }
    public Book Book { get; set; } = null!;
    public int MemberId { get; set; }
    public Member Member { get; set; } = null!;
    public DateTime LoanedAtUtc { get; set; }
    public DateTime DueAtUtc { get; set; }
    public DateTime? ReturnedAtUtc { get; set; }
    public decimal LateFee { get; set; }
}
