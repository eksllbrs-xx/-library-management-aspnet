using LibraryApi.Models;

namespace LibraryApi.Data;

public static class SeedData
{
    public static void Seed(LibraryDbContext db, DateTime nowUtc)
    {
        if (db.Books.Any()) return;

        db.Books.AddRange(
            new Book { Isbn = "9780132350884", Title = "Clean Code", Author = "Robert C. Martin", PublishedYear = 2008, TotalCopies = 3, RfidTag = "E2000017221101441890" },
            new Book { Isbn = "9781492056355", Title = "Fluent Python", Author = "Luciano Ramalho", PublishedYear = 2022, TotalCopies = 2 },
            new Book { Isbn = "9781617294532", Title = "C# in Depth", Author = "Jon Skeet", PublishedYear = 2019, TotalCopies = 1 },
            new Book { Isbn = "9781449373320", Title = "Designing Data-Intensive Applications", Author = "Martin Kleppmann", PublishedYear = 2017, TotalCopies = 2 });
        db.Members.AddRange(
            new Member { FullName = "Maria Santos", Email = "maria.santos@example.com", CreatedAtUtc = nowUtc },
            new Member { FullName = "Juan Dela Cruz", Email = "juan.delacruz@example.com", CreatedAtUtc = nowUtc });
        db.SaveChanges();
    }
}
