using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MiniGlean.Api.Chat;
using MiniGlean.Api.Controllers;
using MiniGlean.Api.Domain;

namespace MiniGlean.Tests;

[Collection("app")]
public class ChatTests(TestApp app)
{
    private static List<Source> Sources(List<(string Name, JsonElement Data)> events) =>
        events.Single(e => e.Name == "sources").Data.Deserialize<List<Source>>(TestApp.Json)!;

    private static Guid ConversationId(List<(string Name, JsonElement Data)> events) => events[0].Data.GetProperty("id").GetGuid();

    [Fact]
    public async Task Uploaded_document_becomes_searchable_with_a_summary()
    {
        var owner = await app.NewOwnerAsync();
        var doc = await owner.UploadAndWaitAsync("leave.txt", "Employees receive twenty five vacation days per year.");
        Assert.Equal(DocumentStatus.Ready, doc.Status);
        Assert.Equal("A test document.", doc.Summary);
        Assert.Equal(1, doc.PassageCount);
        Assert.Single(await owner.GetAsync<List<PassageDto>>($"/api/documents/{doc.Id}/passages"));
        Assert.Equal(doc.Id, (await owner.GetAsync<List<Hit>>("/api/search?q=vacation days"))[0].DocumentId);
    }

    [Fact]
    public async Task Answer_is_streamed_cited_and_saved()
    {
        var owner = await app.NewOwnerAsync();
        var doc = await owner.UploadAndWaitAsync("leave.txt", "Employees receive twenty five vacation days per year.");
        var events = await owner.AskAsync("How many vacation days?");

        Assert.Equal(["conversation", "step", "sources", "step", "token", "token", "done"], events.Select(e => e.Name));
        Assert.Equal(doc.Id, Sources(events)[0].DocumentId);

        var saved = await owner.GetAsync<ConversationDetailDto>($"/api/conversations/{ConversationId(events)}");
        Assert.Equal([MessageRole.User, MessageRole.Assistant], saved.Messages.Select(m => m.Role));
        Assert.Equal("Here is the answer [1].", saved.Messages[1].Content);
        Assert.Equal(doc.Id, saved.Messages[1].Sources[0].DocumentId);

        await owner.AskAsync("And vacation for managers?", ConversationId(events));
        Assert.Equal(4, (await owner.GetAsync<ConversationDetailDto>($"/api/conversations/{ConversationId(events)}")).Messages.Count);
    }

    [Fact]
    public async Task Answers_never_use_another_workspaces_documents()
    {
        var alpha = await app.NewOwnerAsync();
        var beta = await app.NewOwnerAsync();
        await alpha.UploadAndWaitAsync("salaries.txt", "The director salary is ninety thousand.");
        Assert.Empty(Sources(await beta.AskAsync("What is the director salary?")));
        Assert.Empty(await beta.GetAsync<List<Hit>>("/api/search?q=director salary"));
    }

    [Fact]
    public async Task Conversations_are_private_even_from_the_workspace_owner()
    {
        var owner = await app.NewOwnerAsync();
        var member = await app.NewMemberAsync(owner);
        var id = ConversationId(await member.AskAsync("Private question"));

        Assert.Empty(await owner.GetAsync<List<ConversationDto>>("/api/conversations"));
        Assert.Equal(HttpStatusCode.NotFound, (await owner.Http.GetAsync($"/api/conversations/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.Http.DeleteAsync($"/api/conversations/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.Http.PostAsJsonAsync("/api/chat", new { question = "x", conversationId = id })).StatusCode);
    }

    [Fact]
    public async Task Search_can_be_limited_to_a_collection_or_document()
    {
        var owner = await app.NewOwnerAsync();
        var hr = await owner.PostAsync<CollectionDto>("/api/collections", new { name = "HR" });
        var a = await owner.UploadAndWaitAsync("a.txt", "Remote work policy for engineers");
        var b = await owner.UploadAndWaitAsync("b.txt", "Remote work policy for sales");
        await owner.Http.PatchAsJsonAsync($"/api/documents/{a.Id}", new { title = "a", collectionId = hr.Id });

        Assert.Equal(a.Id, Assert.Single(Sources(await owner.AskAsync("Remote work policy", collectionId: hr.Id))).DocumentId);
        Assert.Equal(b.Id, Assert.Single(Sources(await owner.AskAsync("Remote work policy", documentId: b.Id))).DocumentId);
    }

    [Fact]
    public async Task Deep_mode_searches_again_for_what_is_missing()
    {
        var owner = await app.NewOwnerAsync();
        await owner.UploadAndWaitAsync("a.txt", "Opening hours are nine to five.");
        var b = await owner.UploadAndWaitAsync("b.txt", "Zanzibar office");
        Assert.Contains(Sources(await owner.AskAsync("Opening hours", deep: true)), s => s.DocumentId == b.Id);
    }

    [Fact]
    public async Task Small_talk_skips_the_search()
    {
        var owner = await app.NewOwnerAsync();
        Assert.DoesNotContain(await owner.AskAsync("Hello"), e => e.Name == "sources");
    }

    [Fact]
    public async Task Failure_is_reported_and_leaves_no_half_conversation()
    {
        var owner = await app.NewOwnerAsync();
        var events = await owner.AskAsync("EXPLODE");
        Assert.Contains("allowance", events[^1].Data.GetProperty("message").GetString());
        Assert.Empty(await owner.GetAsync<List<ConversationDto>>("/api/conversations"));
    }

    [Fact]
    public async Task Unreadable_file_fails_with_a_reason_and_can_be_retried()
    {
        var owner = await app.NewOwnerAsync();
        var doc = await TestUser.Read<DocumentDto>(await owner.UploadRawAsync("broken.pdf", "%PDF-1.7 broken"u8.ToArray()));
        doc = await owner.WaitForAsync(doc.Id);
        Assert.Equal(DocumentStatus.Failed, doc.Status);
        Assert.Contains("could not be read", doc.Error);
        await owner.PostAsync<DocumentDto>($"/api/documents/{doc.Id}/retry");
    }

    [Fact]
    public async Task Insights_count_answers_for_admins_only()
    {
        var owner = await app.NewOwnerAsync();
        var member = await app.NewMemberAsync(owner);
        var doc = await owner.UploadAndWaitAsync("leave.txt", "Vacation days policy");
        var events = await member.AskAsync("Vacation days");
        await member.Http.PutAsJsonAsync($"/api/conversations/messages/{events[^1].Data.GetProperty("messageId").GetGuid()}/feedback", new { helpful = true });

        var insights = await owner.GetAsync<InsightsDto>("/api/insights");
        Assert.Equal((1, 1, 2, 30), (insights.Questions, insights.Helpful, insights.Members, insights.Days.Count));
        Assert.Equal(1, insights.Days[^1].Questions);
        Assert.Equal(doc.Id, insights.TopDocuments[0].Id);
        Assert.Equal(HttpStatusCode.Forbidden, (await member.Http.GetAsync("/api/insights")).StatusCode);
    }

    [Fact]
    public async Task Deleting_a_document_removes_it_from_search()
    {
        var owner = await app.NewOwnerAsync();
        var doc = await owner.UploadAndWaitAsync("old.txt", "Obsolete travel rules");
        await owner.Http.DeleteAsync($"/api/documents/{doc.Id}");
        Assert.Empty(await owner.GetAsync<List<Hit>>("/api/search?q=travel rules"));
    }
}
