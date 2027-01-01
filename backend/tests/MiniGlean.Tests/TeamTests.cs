using System.Net;
using System.Net.Http.Json;
using MiniGlean.Api.Controllers;
using MiniGlean.Api.Domain;

namespace MiniGlean.Tests;

[Collection("app")]
public class TeamTests(TestApp app)
{
    private static object Registration(string email, string token) =>
        new { name = "Guest", email, password = TestApp.Password, inviteToken = token };

    [Fact]
    public async Task Invited_person_joins_with_the_invited_role()
    {
        var owner = await app.NewOwnerAsync("Globex");
        var admin = await app.NewMemberAsync(owner, WorkspaceRole.Admin);
        Assert.Equal("Globex", admin.Me.Workspace.Name);
        Assert.Equal(WorkspaceRole.Admin, admin.Me.Workspace.Role);
        Assert.Equal(2, (await owner.GetAsync<List<MemberDto>>("/api/team/members")).Count);
    }

    [Fact]
    public async Task Invitation_is_single_use_and_bound_to_its_email()
    {
        var owner = await app.NewOwnerAsync();
        var email = TestApp.NewEmail();
        var invite = await owner.PostAsync<InviteCreatedDto>("/api/team/invitations", new { email, role = "Member" });
        var client = app.CreateClient();

        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/auth/register", Registration(TestApp.NewEmail(), invite.Token))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/auth/register", Registration(email, invite.Token))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/auth/invitations/{invite.Token}")).StatusCode);
    }

    [Fact]
    public async Task Failed_registration_does_not_use_up_the_invitation()
    {
        var owner = await app.NewOwnerAsync();
        var existing = await app.NewOwnerAsync("Elsewhere");
        var invite = await owner.PostAsync<InviteCreatedDto>("/api/team/invitations", new { email = existing.Email, role = "Member" });

        Assert.Equal(HttpStatusCode.Conflict, (await app.CreateClient().PostAsJsonAsync("/api/auth/register", Registration(existing.Email, invite.Token))).StatusCode);
        await existing.SignInAsync($"/api/auth/invitations/{invite.Token}/accept");
        Assert.Equal(2, existing.Me.Workspaces.Count);
    }

    [Fact]
    public async Task Roles_limit_what_people_can_do()
    {
        var owner = await app.NewOwnerAsync();
        var admin = await app.NewMemberAsync(owner, WorkspaceRole.Admin);
        var member = await app.NewMemberAsync(owner);

        async Task Expect(HttpStatusCode code, Task<HttpResponseMessage> call) => Assert.Equal(code, (await call).StatusCode);
        await Expect(HttpStatusCode.Forbidden, member.Http.PostAsJsonAsync("/api/team/invitations", new { email = TestApp.NewEmail(), role = "Member" }));
        await Expect(HttpStatusCode.Forbidden, member.Http.DeleteAsync($"/api/team/members/{admin.Me.Id}"));
        await Expect(HttpStatusCode.Forbidden, admin.Http.PostAsJsonAsync("/api/team/invitations", new { email = TestApp.NewEmail(), role = "Admin" }));
        await Expect(HttpStatusCode.BadRequest, owner.Http.PostAsJsonAsync("/api/team/invitations", new { email = TestApp.NewEmail(), role = "Owner" }));
        await Expect(HttpStatusCode.Forbidden, admin.Http.DeleteAsync($"/api/team/members/{owner.Me.Id}"));
        await Expect(HttpStatusCode.BadRequest, owner.Http.DeleteAsync($"/api/team/members/{owner.Me.Id}"));
        await Expect(HttpStatusCode.NoContent, admin.Http.DeleteAsync($"/api/team/members/{member.Me.Id}"));
    }

    [Fact]
    public async Task Removed_member_loses_access_immediately()
    {
        var owner = await app.NewOwnerAsync();
        var member = await app.NewMemberAsync(owner);
        await member.GetAsync<PageDto<DocumentDto>>("/api/documents");
        await owner.Http.DeleteAsync($"/api/team/members/{member.Me.Id}");

        Assert.Equal(HttpStatusCode.Unauthorized, (await member.Http.GetAsync("/api/documents")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await member.Http.PostAsync("/api/auth/refresh", null)).StatusCode);
    }
}
