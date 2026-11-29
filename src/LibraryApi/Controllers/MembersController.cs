using LibraryApi.Data;
using LibraryApi.Dtos;
using LibraryApi.Models;
using LibraryApi.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LibraryApi.Controllers;

[ApiController]
[Route("api/members")]
public class MembersController(LibraryDbContext db, LoanService loans, TimeProvider clock) : ControllerBase
{
    [HttpGet]
    public async Task<List<MemberDto>> List() =>
        await db.Members.AsNoTracking().OrderBy(m => m.FullName)
            .Select(m => new MemberDto(m.Id, m.FullName, m.Email, m.IsActive, m.Loans.Count(l => l.ReturnedAtUtc == null)))
            .ToListAsync();

    [HttpGet("{id:int}")]
    public async Task<ActionResult<MemberDto>> Get(int id)
    {
        var member = await db.Members.AsNoTracking().Where(m => m.Id == id)
            .Select(m => new MemberDto(m.Id, m.FullName, m.Email, m.IsActive, m.Loans.Count(l => l.ReturnedAtUtc == null)))
            .FirstOrDefaultAsync();
        return member is null ? NotFound() : member;
    }

    [HttpPost]
    public async Task<ActionResult<MemberDto>> Create(CreateMemberRequest req)
    {
        var email = req.Email.Trim().ToLowerInvariant();
        if (await db.Members.AnyAsync(m => m.Email == email))
            return Problem($"A member with email {email} already exists.", statusCode: 409);

        var member = new Member { FullName = req.FullName.Trim(), Email = email, CreatedAtUtc = clock.GetUtcNow().UtcDateTime };
        db.Members.Add(member);
        await db.SaveChangesAsync();
        return CreatedAtAction(nameof(Get), new { id = member.Id },
            new MemberDto(member.Id, member.FullName, member.Email, member.IsActive, 0));
    }

    [HttpGet("{id:int}/loans")]
    public async Task<ActionResult<List<LoanDto>>> Loans(int id)
    {
        if (!await db.Members.AnyAsync(m => m.Id == id)) return NotFound();
        return await loans.GetForMemberAsync(id);
    }
}
