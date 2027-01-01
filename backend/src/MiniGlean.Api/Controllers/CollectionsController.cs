using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MiniGlean.Api.Auth;
using MiniGlean.Api.Common;
using MiniGlean.Api.Data;
using MiniGlean.Api.Domain;
using Npgsql;

namespace MiniGlean.Api.Controllers;

public record CollectionDto(Guid Id, string Name, int DocumentCount);
public record CollectionRequest([Required, StringLength(60)] string Name);

[ApiController, Route("api/collections")]
public class CollectionsController(AppDbContext db) : ControllerBase
{
    [HttpGet]
    public Task<List<CollectionDto>> List(CancellationToken ct) =>
        db.Collections.OrderBy(c => c.Name)
            .Select(c => new CollectionDto(c.Id, c.Name, db.Documents.Count(d => d.CollectionId == c.Id))).ToListAsync(ct);

    [HttpPost]
    public async Task<CollectionDto> Create(CollectionRequest r, CancellationToken ct)
    {
        var collection = new Collection { Name = r.Name.Trim() };
        db.Collections.Add(collection);
        await SaveUniqueAsync(ct);
        return new(collection.Id, collection.Name, 0);
    }

    [HttpPatch("{id:guid}"), Authorize(Policies.Admin)]
    public async Task<IActionResult> Rename(Guid id, CollectionRequest r, CancellationToken ct)
    {
        var collection = await db.Collections.FirstOrDefaultAsync(c => c.Id == id, ct) ?? throw ApiException.NotFound("Collection");
        collection.Name = r.Name.Trim();
        await SaveUniqueAsync(ct);
        return NoContent();
    }

    /// <summary>Documents inside are kept and become uncategorised.</summary>
    [HttpDelete("{id:guid}"), Authorize(Policies.Admin)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct) =>
        await db.Collections.Where(c => c.Id == id).ExecuteDeleteAsync(ct) > 0 ? NoContent() : throw ApiException.NotFound("Collection");

    private async Task SaveUniqueAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw ApiException.Conflict("A collection with this name already exists.");
        }
    }
}
