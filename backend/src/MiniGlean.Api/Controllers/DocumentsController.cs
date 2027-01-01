using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MiniGlean.Api.Auth;
using MiniGlean.Api.Common;
using MiniGlean.Api.Data;
using MiniGlean.Api.Documents;
using MiniGlean.Api.Domain;
using Npgsql;

namespace MiniGlean.Api.Controllers;

public record DocumentDto(Guid Id, string Title, string FileName, string Extension, long Size, DocumentStatus Status, string? Error,
    Guid? CollectionId, string? CollectionName, string? UploadedBy, bool CanManage, DateTime CreatedAt,
    string? Summary, List<string> SuggestedQuestions, int PageCount, int PassageCount);
public record PassageDto(long Id, int? Page, string Text);
public record PageDto<T>(IReadOnlyList<T> Items, int Total);
public record UpdateDocumentRequest([Required, StringLength(200)] string Title, Guid? CollectionId);

[ApiController, Route("api/documents")]
public class DocumentsController(AppDbContext db, CurrentUser current, DocumentQueue queue) : ControllerBase
{
    private const int PageSize = 50;

    [HttpGet]
    public async Task<PageDto<DocumentDto>> List(string? search, Guid? collectionId, DocumentStatus? status, [Range(1, 10000)] int page = 1, CancellationToken ct = default)
    {
        var query = db.Documents.AsQueryable();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(d => d.Title.ToLower().Contains(term) || d.FileName.ToLower().Contains(term));
        }
        if (collectionId is not null) query = query.Where(d => d.CollectionId == collectionId);
        if (status is not null) query = query.Where(d => d.Status == status);

        var items = await Project(query.OrderByDescending(d => d.CreatedAt).Skip((page - 1) * PageSize).Take(PageSize)).ToListAsync(ct);
        return new(items, await query.CountAsync(ct));
    }

    [HttpGet("{id:guid}")]
    public async Task<DocumentDto> Get(Guid id, CancellationToken ct) =>
        await Project(db.Documents.Where(d => d.Id == id)).FirstOrDefaultAsync(ct) ?? throw ApiException.NotFound("Document");

    [HttpPost, RequestSizeLimit(FileTypes.MaxBytes + 64 * 1024)]
    public async Task<DocumentDto> Upload(IFormFile file, [FromForm] Guid? collectionId, CancellationToken ct)
    {
        if (file.Length > FileTypes.MaxBytes) throw ApiException.BadRequest("Files can be up to 10 MB.");
        var fileName = Path.GetFileName(file.FileName.Replace('\\', '/'));
        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        var content = new byte[file.Length];
        await using (var stream = file.OpenReadStream()) await stream.ReadExactlyAsync(content, ct);

        if (FileTypes.Validate(extension, content) is { } problem) throw ApiException.BadRequest(problem);
        if (fileName.Length > 255) throw ApiException.BadRequest("The file name is too long.");
        await EnsureCollectionExists(collectionId, ct);

        var title = Path.GetFileNameWithoutExtension(fileName);
        var document = new Document
        {
            Title = title.Length > 200 ? title[..200] : title,
            FileName = fileName,
            Extension = extension,
            Size = content.Length,
            ContentHash = Convert.ToHexString(SHA256.HashData(content)),
            CollectionId = collectionId,
            UploadedById = current.UserId,
            File = new DocumentFile { Content = content },
        };
        db.Documents.Add(document);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw ApiException.Conflict("This exact file is already in your library.");
        }
        queue.Wake();
        return await Get(document.Id, ct);
    }

    [HttpGet("{id:guid}/passages")]
    public Task<List<PassageDto>> Passages(Guid id, CancellationToken ct) =>
        db.Passages.Where(p => p.DocumentId == id).OrderBy(p => p.Index).Select(p => new PassageDto(p.Id, p.Page, p.Text)).ToListAsync(ct);

    [HttpPost("{id:guid}/retry")]
    public async Task<DocumentDto> Retry(Guid id, CancellationToken ct)
    {
        var document = await FindManageable(id, ct);
        if (document.Status != DocumentStatus.Failed) throw ApiException.BadRequest("Only failed documents can be retried.");
        document.Status = DocumentStatus.Queued;
        document.Error = null;
        await db.SaveChangesAsync(ct);
        queue.Wake();
        return await Get(id, ct);
    }

    [HttpPatch("{id:guid}")]
    public async Task<DocumentDto> Update(Guid id, UpdateDocumentRequest r, CancellationToken ct)
    {
        var document = await FindManageable(id, ct);
        await EnsureCollectionExists(r.CollectionId, ct);
        document.Title = r.Title.Trim();
        document.CollectionId = r.CollectionId;
        await db.SaveChangesAsync(ct);
        return await Get(id, ct);
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await FindManageable(id, ct);
        await db.Documents.Where(d => d.Id == id).ExecuteDeleteAsync(ct);
        return NoContent();
    }

    [HttpGet("{id:guid}/file")]
    public async Task<IActionResult> Download(Guid id, CancellationToken ct)
    {
        var document = await db.Documents.AsNoTracking().Include(d => d.File).FirstOrDefaultAsync(d => d.Id == id, ct)
            ?? throw ApiException.NotFound("Document");
        return File(document.File.Content, FileTypes.ContentType(document.Extension), document.FileName);
    }

    private IQueryable<DocumentDto> Project(IQueryable<Document> query)
    {
        var (userId, isAdmin) = (current.UserId, current.IsAdmin);
        return query.Select(d => new DocumentDto(d.Id, d.Title, d.FileName, d.Extension, d.Size, d.Status, d.Error,
            d.CollectionId, d.Collection!.Name, d.UploadedBy!.Name, isAdmin || d.UploadedById == userId, d.CreatedAt,
            d.Summary, d.SuggestedQuestions, d.PageCount, d.PassageCount));
    }

    private async Task<Document> FindManageable(Guid id, CancellationToken ct)
    {
        var document = await db.Documents.FirstOrDefaultAsync(d => d.Id == id, ct) ?? throw ApiException.NotFound("Document");
        if (!current.IsAdmin && document.UploadedById != current.UserId)
            throw ApiException.Forbidden("Only the uploader or an admin can change this document.");
        return document;
    }

    private async Task EnsureCollectionExists(Guid? id, CancellationToken ct)
    {
        if (id is not null && !await db.Collections.AnyAsync(c => c.Id == id, ct)) throw ApiException.BadRequest("That collection no longer exists.");
    }
}
