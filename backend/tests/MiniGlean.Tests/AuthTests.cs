using System.Net;
using System.Net.Http.Json;
using MiniGlean.Api.Controllers;
using MiniGlean.Api.Domain;

namespace MiniGlean.Tests;

[Collection("app")]
public class AuthTests(TestApp app)
{
    [Fact]
    public async Task Register_creates_a_workspace_owned_by_the_user_and_never_exposes_secrets()
    {
        var email = TestApp.NewEmail();
        var response = await app.CreateClient().PostAsJsonAsync("/api/auth/register",
            new { name = "Ana", email = email.ToUpper(), password = TestApp.Password, workspaceName = "Acme" });
        var body = await response.Content.ReadAsStringAsync();
        var session = await TestUser.Read<SessionDto>(response);

        Assert.Equal(email, session.Me.Email);
        Assert.Equal(WorkspaceRole.Owner, session.Me.Workspace.Role);
        Assert.DoesNotContain("hash", body, StringComparison.OrdinalIgnoreCase);
        var cookie = Assert.Single(response.Headers.GetValues("Set-Cookie"));
        Assert.Contains("httponly", cookie);
        Assert.Contains("samesite=strict", cookie);
    }

    [Fact]
    public async Task Duplicate_email_is_rejected()
    {
        var owner = await app.NewOwnerAsync();
        var response = await app.CreateClient().PostAsJsonAsync("/api/auth/register",
            new { name = "Copy", email = owner.Email, password = TestApp.Password, workspaceName = "Other" });
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Theory]
    [InlineData("short")]
    [InlineData("")]
    public async Task Weak_passwords_are_rejected(string password)
    {
        var response = await app.CreateClient().PostAsJsonAsync("/api/auth/register",
            new { name = "Ana", email = TestApp.NewEmail(), password, workspaceName = "Acme" });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Login_works_with_the_right_password_only()
    {
        var owner = await app.NewOwnerAsync();
        var client = app.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/auth/login", new { email = owner.Email, password = "wrong password" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/auth/login", new { email = TestApp.NewEmail(), password = "wrong password" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/auth/login", new { email = owner.Email, password = TestApp.Password })).StatusCode);
    }

    [Theory]
    [InlineData("/api/documents")]
    [InlineData("/api/collections")]
    [InlineData("/api/team/members")]
    [InlineData("/api/auth/me")]
    public async Task Endpoints_need_a_signed_in_user(string url) =>
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.CreateClient().GetAsync(url)).StatusCode);

    [Fact]
    public async Task Refresh_rotates_the_cookie_and_logout_ends_the_session()
    {
        var owner = await app.NewOwnerAsync();
        await owner.SignInAsync("/api/auth/refresh");
        await owner.SignInAsync("/api/auth/refresh");
        await owner.Http.PostAsync("/api/auth/logout", null);
        Assert.Equal(HttpStatusCode.Unauthorized, (await owner.Http.PostAsync("/api/auth/refresh", null)).StatusCode);
    }

    [Fact]
    public async Task Changing_the_password_signs_out_other_devices()
    {
        var owner = await app.NewOwnerAsync();
        var phone = new TestUser(app.CreateClient(), owner.Email);
        await phone.SignInAsync("/api/auth/login", new { email = owner.Email, password = TestApp.Password });

        await owner.SignInAsync("/api/auth/password", new { currentPassword = TestApp.Password, newPassword = "another long password" });

        Assert.Equal(HttpStatusCode.Unauthorized, (await phone.Http.PostAsync("/api/auth/refresh", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await owner.Http.PostAsync("/api/auth/refresh", null)).StatusCode);
    }
}
