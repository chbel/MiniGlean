using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MiniGlean.Api.Auth;
using MiniGlean.Api.Common;
using MiniGlean.Api.Data;
using MiniGlean.Api.Domain;

namespace MiniGlean.Api.Controllers;

public record MemberDto(Guid UserId, string Name, string Email, WorkspaceRole Role, DateTime JoinedAt);
public record InvitationDto(Guid Id, string Email, WorkspaceRole Role, DateTime ExpiresAt);
public record InviteRequest([Required, EmailAddress, StringLength(254)] string Email, WorkspaceRole Role);
public record InviteCreatedDto(InvitationDto Invitation, string Token);
public record ChangeRoleRequest(WorkspaceRole Role);
public record RenameWorkspaceRequest([Required, StringLength(80)] string Name);

[ApiController, Route("api/team")]
public class TeamController(AppDbContext db, CurrentUser current) : ControllerBase
{
    [HttpGet("members")]
    public Task<List<MemberDto>> Members(CancellationToken ct) =>
        db.Memberships.Where(m => m.WorkspaceId == current.WorkspaceId).OrderBy(m => m.JoinedAt)
            .Select(m => new MemberDto(m.UserId, m.User.Name, m.User.Email, m.Role, m.JoinedAt)).ToListAsync(ct);

    [HttpPatch("members/{userId:guid}"), Authorize(Policies.Admin)]
    public async Task<IActionResult> ChangeRole(Guid userId, ChangeRoleRequest r, CancellationToken ct)
    {
        EnsureCanGrant(r.Role);
        var member = await FindManageableMember(userId, ct);
        member.Role = r.Role;
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    /// <summary>Admins remove members; anyone except the owner can leave.</summary>
    [HttpDelete("members/{userId:guid}")]
    public async Task<IActionResult> Remove(Guid userId, CancellationToken ct)
    {
        Membership member;
        if (userId == current.UserId)
        {
            if (current.Role == WorkspaceRole.Owner) throw ApiException.BadRequest("The owner cannot leave the workspace.");
            member = await db.Memberships.FirstAsync(m => m.UserId == userId && m.WorkspaceId == current.WorkspaceId, ct);
        }
        else
        {
            if (!current.IsAdmin) return Forbid();
            member = await FindManageableMember(userId, ct);
        }
        db.Memberships.Remove(member);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpGet("invitations"), Authorize(Policies.Admin)]
    public Task<List<InvitationDto>> Invitations(CancellationToken ct) =>
        db.Invitations.Where(i => i.AcceptedAt == null && i.ExpiresAt > DateTime.UtcNow).OrderByDescending(i => i.CreatedAt)
            .Select(i => new InvitationDto(i.Id, i.Email, i.Role, i.ExpiresAt)).ToListAsync(ct);

    /// <summary>Returns the secret once. Only its hash is stored, so the link cannot be shown again.</summary>
    [HttpPost("invitations"), Authorize(Policies.Admin)]
    public async Task<InviteCreatedDto> Invite(InviteRequest r, CancellationToken ct)
    {
        EnsureCanGrant(r.Role);
        var email = AuthService.NormalizeEmail(r.Email);
        if (await db.Memberships.AnyAsync(m => m.WorkspaceId == current.WorkspaceId && m.User.Email == email, ct))
            throw ApiException.Conflict("This person is already a member.");

        await db.Invitations.Where(i => i.Email == email && i.AcceptedAt == null).ExecuteDeleteAsync(ct);
        var token = TokenService.NewSecret();
        var invitation = new Invitation
        {
            Email = email,
            Role = r.Role,
            TokenHash = TokenService.Hash(token),
            InvitedById = current.UserId,
            ExpiresAt = DateTime.UtcNow.AddDays(7),
        };
        db.Invitations.Add(invitation);
        await db.SaveChangesAsync(ct);
        return new(new(invitation.Id, email, r.Role, invitation.ExpiresAt), token);
    }

    [HttpDelete("invitations/{id:guid}"), Authorize(Policies.Admin)]
    public async Task<IActionResult> RevokeInvitation(Guid id, CancellationToken ct) =>
        await db.Invitations.Where(i => i.Id == id).ExecuteDeleteAsync(ct) > 0 ? NoContent() : throw ApiException.NotFound("Invitation");

    [HttpPatch("workspace"), Authorize(Policies.Admin)]
    public async Task<IActionResult> Rename(RenameWorkspaceRequest r, CancellationToken ct)
    {
        await db.Workspaces.Where(w => w.Id == current.WorkspaceId).ExecuteUpdateAsync(s => s.SetProperty(w => w.Name, r.Name.Trim()), ct);
        return NoContent();
    }

    private void EnsureCanGrant(WorkspaceRole role)
    {
        if (!Enum.IsDefined(role) || role == WorkspaceRole.Owner) throw ApiException.BadRequest("Choose the Member or Admin role.");
        if (role == WorkspaceRole.Admin && current.Role != WorkspaceRole.Owner)
            throw ApiException.Forbidden("Only the owner can make someone an admin.");
    }

    private async Task<Membership> FindManageableMember(Guid userId, CancellationToken ct)
    {
        var member = await db.Memberships.FirstOrDefaultAsync(m => m.UserId == userId && m.WorkspaceId == current.WorkspaceId, ct)
            ?? throw ApiException.NotFound("Member");
        if (member.Role >= current.Role) throw ApiException.Forbidden("You can only manage people with a lower role than yours.");
        return member;
    }
}
