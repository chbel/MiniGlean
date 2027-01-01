using NpgsqlTypes;
using Pgvector;

namespace MiniGlean.Api.Domain;

/// <summary>Marks data that belongs to exactly one workspace. AppDbContext filters and stamps it automatically.</summary>
public interface IWorkspaceOwned
{
    Guid WorkspaceId { get; set; }
}

public class Workspace
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public required string Name { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class User
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public required string Name { get; set; }
    /// <summary>Always stored trimmed and lower-case.</summary>
    public required string Email { get; set; }
    public string PasswordHash { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class Membership
{
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;
    public Guid WorkspaceId { get; set; }
    public Workspace Workspace { get; set; } = null!;
    public WorkspaceRole Role { get; set; }
    public DateTime JoinedAt { get; set; } = DateTime.UtcNow;
}

public class RefreshToken
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;
    public Guid WorkspaceId { get; set; }
    /// <summary>Shared by every token descended from one sign-in, so a stolen token can end the whole session.</summary>
    public Guid FamilyId { get; set; }
    public required string TokenHash { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? UsedAt { get; set; }
    public DateTime? RevokedAt { get; set; }
}

public class Invitation : IWorkspaceOwned
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid WorkspaceId { get; set; }
    public Workspace Workspace { get; set; } = null!;
    public required string Email { get; set; }
    public WorkspaceRole Role { get; set; }
    public required string TokenHash { get; set; }
    public Guid InvitedById { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime ExpiresAt { get; set; }
    public DateTime? AcceptedAt { get; set; }
}

public class Collection : IWorkspaceOwned
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid WorkspaceId { get; set; }
    public required string Name { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class Document : IWorkspaceOwned
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid WorkspaceId { get; set; }
    public Guid? CollectionId { get; set; }
    public Collection? Collection { get; set; }
    public Guid? UploadedById { get; set; }
    public User? UploadedBy { get; set; }
    public required string Title { get; set; }
    public required string FileName { get; set; }
    public required string Extension { get; set; }
    public long Size { get; set; }
    public required string ContentHash { get; set; }
    public DocumentStatus Status { get; set; }
    public string? Error { get; set; }
    public string? Summary { get; set; }
    public List<string> SuggestedQuestions { get; set; } = [];
    public int PageCount { get; set; }
    public int PassageCount { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DocumentFile File { get; set; } = null!;
}

/// <summary>Kept apart from Document so listing documents never loads file bytes.</summary>
public class DocumentFile : IWorkspaceOwned
{
    public Guid DocumentId { get; set; }
    public Guid WorkspaceId { get; set; }
    public required byte[] Content { get; set; }
}

/// <summary>A searchable piece of a document, with its meaning (Embedding) and its words (SearchVector).</summary>
public class Passage : IWorkspaceOwned
{
    public const int EmbeddingSize = 1024;

    public long Id { get; set; }
    public Guid WorkspaceId { get; set; }
    public Guid DocumentId { get; set; }
    public Document Document { get; set; } = null!;
    public int Index { get; set; }
    /// <summary>Null for formats without pages.</summary>
    public int? Page { get; set; }
    public required string Text { get; set; }
    public required Vector Embedding { get; set; }
    public NpgsqlTsVector SearchVector { get; private set; } = null!;
}

/// <summary>Private to the person who started it, even inside the workspace.</summary>
public class Conversation : IWorkspaceOwned
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid WorkspaceId { get; set; }
    public Guid UserId { get; set; }
    public required string Title { get; set; }
    public bool Pinned { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public List<Message> Messages { get; set; } = [];
}

public class Message : IWorkspaceOwned
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid WorkspaceId { get; set; }
    public Guid ConversationId { get; set; }
    public Conversation Conversation { get; set; } = null!;
    public MessageRole Role { get; set; }
    public required string Content { get; set; }
    public List<Source> Sources { get; set; } = [];
    public List<Guid> CitedDocumentIds { get; set; } = [];
    public bool? Helpful { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>A passage shown to the model. Number is what the answer cites, as in [2].</summary>
public record Source(int Number, Guid DocumentId, string Title, int? Page, long PassageId, string Text);
