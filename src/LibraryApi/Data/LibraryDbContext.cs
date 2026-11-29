using LibraryApi.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace LibraryApi.Data;

public class LibraryDbContext(DbContextOptions<LibraryDbContext> options) : DbContext(options)
{
    public DbSet<Book> Books => Set<Book>();
    public DbSet<Member> Members => Set<Member>();
    public DbSet<Loan> Loans => Set<Loan>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Book>(e =>
        {
            e.Property(x => x.Isbn).HasMaxLength(20).IsRequired();
            e.Property(x => x.Title).HasMaxLength(300).IsRequired();
            e.Property(x => x.Author).HasMaxLength(200).IsRequired();
            e.Property(x => x.RfidTag).HasMaxLength(64);
            e.HasIndex(x => x.Isbn).IsUnique();
            // Unique only when a tag is set (filtered index), so many books can have no tag.
            e.HasIndex(x => x.RfidTag).IsUnique().HasFilter("[RfidTag] IS NOT NULL");
            e.ToTable(t => t.HasCheckConstraint("CK_Books_TotalCopies", "[TotalCopies] >= 0"));
        });

        b.Entity<Member>(e =>
        {
            e.Property(x => x.FullName).HasMaxLength(200).IsRequired();
            e.Property(x => x.Email).HasMaxLength(254).IsRequired();
            e.HasIndex(x => x.Email).IsUnique();
        });

        b.Entity<Loan>(e =>
        {
            e.Property(x => x.LateFee).HasPrecision(10, 2);
            // Restrict: a book or member with loan history cannot be silently deleted.
            e.HasOne(x => x.Book).WithMany(x => x.Loans).HasForeignKey(x => x.BookId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Member).WithMany(x => x.Loans).HasForeignKey(x => x.MemberId).OnDelete(DeleteBehavior.Restrict);
            // Speeds up "active loans" and "overdue" queries.
            e.HasIndex(x => new { x.MemberId, x.ReturnedAtUtc });
            e.HasIndex(x => new { x.BookId, x.ReturnedAtUtc });
            e.HasIndex(x => x.DueAtUtc);
        });

        // SQL Server's datetime2 doesn't store a time zone. All our dates are UTC,
        // so mark them as UTC when reading them back (JSON then ends with "Z").
        var utc = new ValueConverter<DateTime, DateTime>(v => v, v => DateTime.SpecifyKind(v, DateTimeKind.Utc));
        var utcNullable = new ValueConverter<DateTime?, DateTime?>(v => v, v => v.HasValue ? DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) : v);
        foreach (var property in b.Model.GetEntityTypes().SelectMany(t => t.GetProperties()))
        {
            if (property.ClrType == typeof(DateTime)) property.SetValueConverter(utc);
            else if (property.ClrType == typeof(DateTime?)) property.SetValueConverter(utcNullable);
        }
    }
}

/// <summary>Used only by `dotnet ef` to create SQL Server migrations.</summary>
public class DesignTimeFactory : IDesignTimeDbContextFactory<LibraryDbContext>
{
    public LibraryDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<LibraryDbContext>()
            .UseSqlServer("Server=localhost;Database=LibraryDb;Trusted_Connection=True;TrustServerCertificate=True")
            .Options);
}
