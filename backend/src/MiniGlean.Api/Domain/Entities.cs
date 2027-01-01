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
