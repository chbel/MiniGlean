using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using MiniGlean.Api.Auth;
using MiniGlean.Api.Common;
using MiniGlean.Api.Data;
using MiniGlean.Api.Domain;

namespace MiniGlean.Api.Controllers;

public record RegisterRequest(
    [Required, StringLength(80)] string Name,
    [Required, EmailAddress, StringLength(254)] string Email,
    [Required, StringLength(128, MinimumLength = 10)] string Password,
    [StringLength(80)] string? WorkspaceName,
    string? InviteToken);

public record LoginRequest([Required] string Email, [Required, StringLength(128)] string Password);
public record ChangePasswordRequest([Required] string CurrentPassword, [Required, StringLength(128, MinimumLength = 10)] string NewPassword);
public record UpdateProfileRequest([Required, StringLength(80)] string Name);
public record WorkspaceDto(Guid Id, string Name, WorkspaceRole Role);
public record MeDto(Guid Id, string Name, string Email, WorkspaceDto Workspace, IReadOnlyList<WorkspaceDto> Workspaces);
public record SessionDto(string AccessToken, MeDto Me);
public record InvitationPreviewDto(string WorkspaceName, string Email, WorkspaceRole Role);

[ApiController, Route("api/auth")]
public class AuthController(AuthService auth, TokenService tokens, AppDbContext db, CurrentUser current) : ControllerBase
{
    private const string RefreshCookie = "mg_refresh";

    [HttpPost("register"), AllowAnonymous, EnableRateLimiting(Policies.AuthRateLimit)]
    public async Task<SessionDto> Register(RegisterRequest r, CancellationToken ct) =>
        await Respond(await auth.RegisterAsync(r.Name, r.Email, r.Password, r.WorkspaceName, r.InviteToken, ct), ct);

    [HttpPost("login"), AllowAnonymous, EnableRateLimiting(Policies.AuthRateLimit)]
    public async Task<SessionDto> Login(LoginRequest r, CancellationToken ct) =>
        await Respond(await auth.LoginAsync(r.Email, r.Password, ct), ct);

    [HttpPost("refresh"), AllowAnonymous]
    public async Task<SessionDto> Refresh(CancellationToken ct)
    {
        if (Request.Cookies[RefreshCookie] is not { Length: > 0 } secret) throw ApiException.Unauthorized("Not signed in.");
        return await Respond(await auth.RefreshAsync(secret, ct), ct);
    }

    [HttpPost("logout"), AllowAnonymous]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        if (Request.Cookies[RefreshCookie] is { Length: > 0 } secret) await auth.LogoutAsync(secret, ct);
        Response.Cookies.Delete(RefreshCookie, CookieOptions(null));
        return NoContent();
    }

    [HttpGet("me")]
    public Task<MeDto> Me(CancellationToken ct) => LoadMe(current.UserId, current.WorkspaceId, ct);

    [HttpPatch("me")]
    public async Task<MeDto> UpdateMe(UpdateProfileRequest r, CancellationToken ct)
    {
        await db.Users.Where(u => u.Id == current.UserId).ExecuteUpdateAsync(s => s.SetProperty(u => u.Name, r.Name.Trim()), ct);
        return await Me(ct);
    }

    /// <summary>Signs out every other device, then continues this one with a new session.</summary>
    [HttpPost("password"), EnableRateLimiting(Policies.AuthRateLimit)]
    public async Task<SessionDto> ChangePassword(ChangePasswordRequest r, CancellationToken ct)
    {
        await auth.ChangePasswordAsync(current.UserId, r.CurrentPassword, r.NewPassword, ct);
        return await Respond(await auth.SwitchWorkspaceAsync(current.UserId, current.WorkspaceId, ct), ct);
    }

    [HttpPost("switch/{workspaceId:guid}")]
    public async Task<SessionDto> Switch(Guid workspaceId, CancellationToken ct) =>
        await Respond(await auth.SwitchWorkspaceAsync(current.UserId, workspaceId, ct), ct);

    [HttpGet("invitations/{token}"), AllowAnonymous, EnableRateLimiting(Policies.AuthRateLimit)]
    public async Task<InvitationPreviewDto> PreviewInvitation(string token, CancellationToken ct)
    {
        var i = await auth.FindInvitationAsync(token, ct);
        return new(i.Workspace.Name, i.Email, i.Role);
    }

    [HttpPost("invitations/{token}/accept")]
    public async Task<SessionDto> AcceptInvitation(string token, CancellationToken ct) =>
        await Respond(await auth.AcceptInvitationAsync(current.UserId, token, ct), ct);

    private async Task<SessionDto> Respond(Session session, CancellationToken ct)
    {
        Response.Cookies.Append(RefreshCookie, session.RefreshToken, CookieOptions(session.RefreshExpiresAt));
        Response.Headers.CacheControl = "no-store";
        return new(tokens.CreateAccessToken(session.UserId, session.WorkspaceId), await LoadMe(session.UserId, session.WorkspaceId, ct));
    }

    private async Task<MeDto> LoadMe(Guid userId, Guid workspaceId, CancellationToken ct)
    {
        var user = await db.Users.AsNoTracking().FirstAsync(u => u.Id == userId, ct);
        var workspaces = await db.Memberships.Where(m => m.UserId == userId).OrderBy(m => m.JoinedAt)
            .Select(m => new WorkspaceDto(m.WorkspaceId, m.Workspace.Name, m.Role)).ToListAsync(ct);
        return new(user.Id, user.Name, user.Email, workspaces.First(w => w.Id == workspaceId), workspaces);
    }

    private CookieOptions CookieOptions(DateTime? expires) => new()
    {
        HttpOnly = true,
        Secure = Request.IsHttps,
        SameSite = SameSiteMode.Strict,
        Path = "/api/auth",
        Expires = expires,
    };
}
