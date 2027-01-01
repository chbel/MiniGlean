using MiniGlean.Api.Domain;

namespace MiniGlean.Api.Auth;

/// <summary>
/// Who is acting, and in which workspace. Filled from the verified access token on HTTP requests,
/// or explicitly by background work. Never filled from client-chosen input.
/// </summary>
public class CurrentUser
{
    public Guid UserId { get; private set; }
    public Guid WorkspaceId { get; private set; }
    public WorkspaceRole Role { get; private set; }

    public void Set(Guid userId, Guid workspaceId, WorkspaceRole role) =>
        (UserId, WorkspaceId, Role) = (userId, workspaceId, role);

    public bool IsAdmin => Role >= WorkspaceRole.Admin;
}
