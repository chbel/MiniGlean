using System.Net;
using System.Net.Http.Json;
using System.Text;
using MiniGlean.Api.Controllers;
using MiniGlean.Api.Domain;

namespace MiniGlean.Tests;

[Collection("app")]
public class DocumentTests(TestApp app)
{
    [Fact]
    public async Task Another_workspace_cannot_see_or_change_anything()
    {
        var alpha = await app.NewOwnerAsync("Alpha");
        var beta = await app.NewOwnerAsync("Beta");
        var doc = await alpha.UploadAsync("secret.txt", "Alpha's secret plan");
        var collection = await alpha.PostAsync<CollectionDto>("/api/collections", new { name = "Private" });

        // The header that used to select the tenant must have no effect.
        beta.Http.DefaultRequestHeaders.Add("tenant", alpha.Me.Workspace.Id.ToString());

        Assert.Empty((await beta.GetAsync<PageDto<DocumentDto>>("/api/documents")).Items);
        Assert.Empty(await beta.GetAsync<List<CollectionDto>>("/api/collections"));
        Assert.Equal(HttpStatusCode.NotFound, (await beta.Http.GetAsync($"/api/documents/{doc.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await beta.Http.GetAsync($"/api/documents/{doc.Id}/file")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await beta.Http.DeleteAsync($"/api/documents/{doc.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await beta.Http.DeleteAsync($"/api/collections/{collection.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await beta.Http.PostAsync($"/api/auth/switch/{alpha.Me.Workspace.Id}", null)).StatusCode);

        var own = await beta.UploadAsync("mine.txt", "Beta file");
        Assert.Equal(HttpStatusCode.BadRequest, (await beta.Http.PatchAsJsonAsync($"/api/documents/{own.Id}", new { title = "x", collectionId = collection.Id })).StatusCode);
        Assert.Single((await alpha.GetAsync<PageDto<DocumentDto>>("/api/documents")).Items);
    }

    [Fact]
    public async Task Upload_records_the_uploader_and_returns_the_same_bytes()
    {
        var owner = await app.NewOwnerAsync();
        var doc = await owner.UploadAsync("handbook.md", "# Handbook é");
        Assert.Equal("Olivia Owner", doc.UploadedBy);
        Assert.Equal("handbook", doc.Title);
        Assert.Equal("# Handbook é", await owner.Http.GetStringAsync($"/api/documents/{doc.Id}/file"));
    }

    [Theory]
    [InlineData("virus.exe", "MZ")]
    [InlineData("fake.pdf", "not a pdf")]
    [InlineData("fake.docx", "not a docx")]
    [InlineData("empty.txt", "")]
    [InlineData("binary.txt", "a\0b")]
    public async Task Invalid_files_are_rejected(string name, string content)
    {
        var owner = await app.NewOwnerAsync();
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.UploadRawAsync(name, Encoding.UTF8.GetBytes(content))).StatusCode);
    }

    [Fact]
    public async Task Files_over_the_limit_are_rejected()
    {
        var owner = await app.NewOwnerAsync();
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.UploadRawAsync("big.txt", new byte[10 * 1024 * 1024 + 1])).StatusCode);
    }

    [Fact]
    public async Task Path_parts_in_file_names_are_dropped()
    {
        var owner = await app.NewOwnerAsync();
        Assert.Equal("evil.txt", (await owner.UploadAsync("..\\..\\evil.txt", "hello")).FileName);
    }

    [Fact]
    public async Task Same_file_twice_is_a_conflict_but_only_inside_one_workspace()
    {
        var alpha = await app.NewOwnerAsync();
        var beta = await app.NewOwnerAsync();
        await alpha.UploadAsync("a.txt", "same");
        Assert.Equal(HttpStatusCode.Conflict, (await alpha.UploadRawAsync("b.txt", "same"u8.ToArray())).StatusCode);
        await beta.UploadAsync("a.txt", "same");
    }

    [Fact]
    public async Task Members_manage_their_own_documents_and_admins_manage_all()
    {
        var owner = await app.NewOwnerAsync();
        var member = await app.NewMemberAsync(owner);
        var ownerDoc = await owner.UploadAsync("owner.txt", "owner");
        var memberDoc = await member.UploadAsync("member.txt", "member");

        Assert.False((await member.GetAsync<DocumentDto>($"/api/documents/{ownerDoc.Id}")).CanManage);
        Assert.Equal(HttpStatusCode.Forbidden, (await member.Http.DeleteAsync($"/api/documents/{ownerDoc.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.Http.DeleteAsync($"/api/documents/{memberDoc.Id}")).StatusCode);
    }

    [Fact]
    public async Task Deleting_a_collection_keeps_its_documents()
    {
        var owner = await app.NewOwnerAsync();
        var collection = await owner.PostAsync<CollectionDto>("/api/collections", new { name = "HR" });
        var doc = await owner.UploadAsync("policy.txt", "policy");
        await owner.Http.PatchAsJsonAsync($"/api/documents/{doc.Id}", new { title = "Policy", collectionId = collection.Id });
        Assert.Equal("HR", (await owner.GetAsync<DocumentDto>($"/api/documents/{doc.Id}")).CollectionName);

        await owner.Http.DeleteAsync($"/api/collections/{collection.Id}");
        Assert.Null((await owner.GetAsync<DocumentDto>($"/api/documents/{doc.Id}")).CollectionId);
    }
}
