using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using MiniGlean.Api.Ai;
using MiniGlean.Api.Controllers;
using MiniGlean.Api.Domain;

namespace MiniGlean.Tests;

[CollectionDefinition("app")]
public class AppCollection : ICollectionFixture<TestApp>;

/// <summary>Runs the real application against a real PostgreSQL. Tests use unique emails, so they can share it.</summary>
public class TestApp : WebApplicationFactory<Program>
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    public const string Password = "correct horse battery";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        var database = Environment.GetEnvironmentVariable("TEST_DATABASE")
            ?? throw new InvalidOperationException("Set TEST_DATABASE. For a local database run: npm start --prefix tools/dev-db");
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Database", database);
        builder.UseSetting("Jwt:Key", "tests-only-key-tests-only-key-tests-only-key");
        builder.UseSetting("RateLimits:AuthPerMinute", "100000");
        builder.ConfigureTestServices(services => services.AddSingleton<IAiClient, FakeAi>());
    }

    public static string NewEmail() => $"{Guid.NewGuid():N}@example.com";

    public async Task<TestUser> NewOwnerAsync(string workspace = "Acme")
    {
        var user = new TestUser(CreateClient(), NewEmail());
        await user.SignInAsync("/api/auth/register", new { name = "Olivia Owner", email = user.Email, password = Password, workspaceName = workspace });
        return user;
    }

    public async Task<TestUser> NewMemberAsync(TestUser inviter, WorkspaceRole role = WorkspaceRole.Member)
    {
        var user = new TestUser(CreateClient(), NewEmail());
        var invite = await inviter.PostAsync<InviteCreatedDto>("/api/team/invitations", new { email = user.Email, role });
        await user.SignInAsync("/api/auth/register", new { name = "Max Member", email = user.Email, password = Password, inviteToken = invite.Token });
        return user;
    }
}

public class TestUser(HttpClient http, string email)
{
    public HttpClient Http => http;
    public string Email => email;
    public MeDto Me { get; private set; } = null!;

    public async Task SignInAsync(string url, object? body = null)
    {
        var session = await PostAsync<SessionDto>(url, body);
        Me = session.Me;
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
    }

    public async Task<T> GetAsync<T>(string url) => await Read<T>(await http.GetAsync(url));
    public async Task<T> PostAsync<T>(string url, object? body = null) => await Read<T>(await http.PostAsJsonAsync(url, body, TestApp.Json));

    public Task<HttpResponseMessage> UploadRawAsync(string fileName, byte[] content)
    {
        var file = new ByteArrayContent(content);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        return http.PostAsync("/api/documents", new MultipartFormDataContent { { file, "file", fileName } });
    }

    public async Task<DocumentDto> UploadAsync(string fileName, string text) =>
        await Read<DocumentDto>(await UploadRawAsync(fileName, Encoding.UTF8.GetBytes(text)));

    public async Task<DocumentDto> WaitForAsync(Guid documentId)
    {
        for (var i = 0; i < 200; i++)
        {
            var document = await GetAsync<DocumentDto>($"/api/documents/{documentId}");
            if (document.Status is DocumentStatus.Ready or DocumentStatus.Failed) return document;
            await Task.Delay(50);
        }
        throw new TimeoutException("The document was not processed in time.");
    }

    public async Task<DocumentDto> UploadAndWaitAsync(string fileName, string text) => await WaitForAsync((await UploadAsync(fileName, text)).Id);

    /// <summary>Returns the streamed events in order as (name, data).</summary>
    public async Task<List<(string Name, JsonElement Data)>> AskAsync(string question, Guid? conversationId = null, Guid? collectionId = null, Guid? documentId = null, bool deep = false)
    {
        var response = await http.PostAsJsonAsync("/api/chat", new { question, conversationId, collectionId, documentId, deep });
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, body);
        return body.Split("\n\n", StringSplitOptions.RemoveEmptyEntries).Select(e => e.Split('\n'))
            .Select(l => (l[0]["event: ".Length..], JsonDocument.Parse(l[1]["data: ".Length..]).RootElement)).ToList();
    }

    public static async Task<T> Read<T>(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {body}");
        return JsonSerializer.Deserialize<T>(body, TestApp.Json)!;
    }
}
