using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using MiniGlean.Api.Common;
using MiniGlean.Api.Data;
using MiniGlean.Api.Domain;
using Npgsql;

namespace MiniGlean.Api.Auth;

public record Session(Guid UserId, Guid WorkspaceId, string RefreshToken, DateTime RefreshExpiresAt);

public class AuthService(AppDbContext db, IPasswordHasher<User> hasher)
{
    public static readonly TimeSpan RefreshLifetime = TimeSpan.FromDays(14);

    /// <summary>Two tabs may refresh at the same moment; a reuse this soon is a race, not a theft.</summary>
    private static readonly TimeSpan ReuseGrace = TimeSpan.FromSeconds(20);

    private static readonly User Nobody = new() { Name = "", Email = "" };
    private static readonly string NobodyHash = new PasswordHasher<User>().HashPassword(Nobody, "no such user");

    public static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();

    public async Task<Session> RegisterAsync(string name, string email, string password, string? workspaceName, string? inviteToken, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var user = new User { Name = name.Trim(), Email = NormalizeEmail(email) };
        user.PasswordHash = hasher.HashPassword(user, password);
        db.Users.Add(user);

        Guid workspaceId;
        if (!string.IsNullOrEmpty(inviteToken))
        {
            workspaceId = (await ClaimInvitationAsync(user, inviteToken, ct)).WorkspaceId;
        }
        else
        {
            if (string.IsNullOrWhiteSpace(workspaceName)) throw ApiException.BadRequest("Workspace name is required.");
            var workspace = new Workspace { Name = workspaceName.Trim() };
            workspaceId = workspace.Id;
            db.Workspaces.Add(workspace);
            db.Memberships.Add(new Membership { User = user, Workspace = workspace, Role = WorkspaceRole.Owner });
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw ApiException.Conflict("An account with this email already exists. Sign in instead.");
        }
        var session = await StartSessionAsync(user.Id, workspaceId, Guid.CreateVersion7(), ct);
        await transaction.CommitAsync(ct);
        return session;
    }

    public async Task<Session> LoginAsync(string email, string password, CancellationToken ct)
    {
        var normalized = NormalizeEmail(email);
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == normalized, ct);

        // Hash even when the user is unknown, so response time does not reveal which emails exist.
        var result = hasher.VerifyHashedPassword(user ?? Nobody, user?.PasswordHash ?? NobodyHash, password);
        if (user is null || result == PasswordVerificationResult.Failed)
            throw ApiException.Unauthorized("Email or password is incorrect.");

        if (result == PasswordVerificationResult.SuccessRehashNeeded)
            user.PasswordHash = hasher.HashPassword(user, password);

        var workspaceId = await db.Memberships.Where(m => m.UserId == user.Id).OrderBy(m => m.JoinedAt)
            .Select(m => (Guid?)m.WorkspaceId).FirstOrDefaultAsync(ct)
            ?? throw ApiException.Forbidden("You are no longer a member of any workspace. Ask for a new invitation.");
        return await StartSessionAsync(user.Id, workspaceId, Guid.CreateVersion7(), ct);
    }

    public async Task<Session> RefreshAsync(string secret, CancellationToken ct)
    {
        var hash = TokenService.Hash(secret);
        var now = DateTime.UtcNow;
        var token = await db.RefreshTokens.AsNoTracking().FirstOrDefaultAsync(t => t.TokenHash == hash, ct);
        if (token is null || token.RevokedAt is not null || token.ExpiresAt <= now) throw SessionEnded();

        // Atomic claim: only one request can be the first to use this token.
        var claimed = await db.RefreshTokens.Where(t => t.Id == token.Id && t.UsedAt == null && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.UsedAt, now), ct);
        if (claimed == 0)
        {
            var usedAt = await db.RefreshTokens.Where(t => t.Id == token.Id && t.RevokedAt == null).Select(t => t.UsedAt).FirstOrDefaultAsync(ct);
            if (usedAt is null || now - usedAt > ReuseGrace)
            {
                await RevokeFamilyAsync(token.FamilyId, ct);
                throw SessionEnded();
            }
        }

        if (!await db.Memberships.AnyAsync(m => m.UserId == token.UserId && m.WorkspaceId == token.WorkspaceId, ct))
        {
            await RevokeFamilyAsync(token.FamilyId, ct);
            throw SessionEnded();
        }
        return await StartSessionAsync(token.UserId, token.WorkspaceId, token.FamilyId, ct);
    }

    public async Task<Session> SwitchWorkspaceAsync(Guid userId, Guid workspaceId, CancellationToken ct)
    {
        if (!await db.Memberships.AnyAsync(m => m.UserId == userId && m.WorkspaceId == workspaceId, ct))
            throw ApiException.NotFound("Workspace");
        return await StartSessionAsync(userId, workspaceId, Guid.CreateVersion7(), ct);
    }

    public async Task<Session> AcceptInvitationAsync(Guid userId, string inviteToken, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var user = await db.Users.FirstAsync(u => u.Id == userId, ct);
        var invitation = await ClaimInvitationAsync(user, inviteToken, ct);
        await db.SaveChangesAsync(ct);
        var session = await StartSessionAsync(userId, invitation.WorkspaceId, Guid.CreateVersion7(), ct);
        await transaction.CommitAsync(ct);
        return session;
    }

    public async Task LogoutAsync(string secret, CancellationToken ct)
    {
        var hash = TokenService.Hash(secret);
        var family = await db.RefreshTokens.Where(t => t.TokenHash == hash).Select(t => (Guid?)t.FamilyId).FirstOrDefaultAsync(ct);
        if (family is { } id) await RevokeFamilyAsync(id, ct);
    }

    public async Task ChangePasswordAsync(Guid userId, string currentPassword, string newPassword, CancellationToken ct)
    {
        var user = await db.Users.FirstAsync(u => u.Id == userId, ct);
        if (hasher.VerifyHashedPassword(user, user.PasswordHash, currentPassword) == PasswordVerificationResult.Failed)
            throw ApiException.BadRequest("Your current password is incorrect.");
        user.PasswordHash = hasher.HashPassword(user, newPassword);
        await db.SaveChangesAsync(ct);
        await db.RefreshTokens.Where(t => t.UserId == userId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, DateTime.UtcNow), ct);
    }

    /// <summary>Invitations are looked up before the caller belongs to the workspace, hence the ignored filter.</summary>
    public async Task<Invitation> FindInvitationAsync(string token, CancellationToken ct)
    {
        var hash = TokenService.Hash(token);
        return await db.Invitations.IgnoreQueryFilters().AsNoTracking().Include(i => i.Workspace)
            .FirstOrDefaultAsync(i => i.TokenHash == hash && i.AcceptedAt == null && i.ExpiresAt > DateTime.UtcNow, ct)
            ?? throw new ApiException(404, "This invitation has expired or was already used.");
    }

    private async Task<Invitation> ClaimInvitationAsync(User user, string token, CancellationToken ct)
    {
        var invitation = await FindInvitationAsync(token, ct);
        if (invitation.Email != user.Email)
            throw ApiException.Forbidden($"This invitation is for {invitation.Email}.");
        if (await db.Memberships.AnyAsync(m => m.UserId == user.Id && m.WorkspaceId == invitation.WorkspaceId, ct))
            throw ApiException.Conflict("You are already a member of this workspace.");

        db.Memberships.Add(new Membership { UserId = user.Id, WorkspaceId = invitation.WorkspaceId, Role = invitation.Role });
        var claimed = await db.Invitations.IgnoreQueryFilters().Where(i => i.Id == invitation.Id && i.AcceptedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(i => i.AcceptedAt, DateTime.UtcNow), ct);
        return claimed == 1 ? invitation : throw ApiException.Conflict("This invitation was already used.");
    }

    private async Task<Session> StartSessionAsync(Guid userId, Guid workspaceId, Guid familyId, CancellationToken ct)
    {
        await db.RefreshTokens.Where(t => t.UserId == userId && t.ExpiresAt < DateTime.UtcNow).ExecuteDeleteAsync(ct);
        var secret = TokenService.NewSecret();
        var token = new RefreshToken
        {
            UserId = userId,
            WorkspaceId = workspaceId,
            FamilyId = familyId,
            TokenHash = TokenService.Hash(secret),
            ExpiresAt = DateTime.UtcNow.Add(RefreshLifetime),
        };
        db.RefreshTokens.Add(token);
        await db.SaveChangesAsync(ct);
        return new Session(userId, workspaceId, secret, token.ExpiresAt);
    }

    private Task RevokeFamilyAsync(Guid familyId, CancellationToken ct) =>
        db.RefreshTokens.Where(t => t.FamilyId == familyId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, DateTime.UtcNow), ct);

    private static ApiException SessionEnded() => ApiException.Unauthorized("Your session has ended. Sign in again.");
}
