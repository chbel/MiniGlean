using System.Net;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MiniGlean.Api.Ai;
using MiniGlean.Api.Chat;
using MiniGlean.Api.Data;
using MiniGlean.Api.Documents;
using MiniGlean.Api.Domain;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace MiniGlean.Tests;

public class ChunkerTests
{
    [Fact]
    public void Nothing_is_lost_and_no_passage_is_too_long()
    {
        var words = Enumerable.Range(0, 3000).Select(i => $"w{i}" + (i % 12 == 0 ? "." : "")).ToList();
        var chunks = Chunker.Split([new PageText(1, string.Join(' ', words))]);
        Assert.All(chunks, c => Assert.InRange(c.Text.Length, 1, Chunker.MaxLength));
        var seen = chunks.SelectMany(c => c.Text.Split(' ')).ToHashSet();
        Assert.All(words, w => Assert.Contains(w, seen));
    }

    [Fact]
    public void Text_without_any_spaces_still_ends()
    {
        var chunks = Chunker.Split([new PageText(null, new string('x', 5000))]);
        Assert.Equal(5000, chunks.Sum(c => c.Text.Length));
    }

    [Fact]
    public void Pages_are_kept_apart()
    {
        Assert.Equal([1, 2], Chunker.Split([new(1, "one"), new(2, "two")]).Select(c => c.Page!.Value));
    }
}

public class TextExtractorTests
{
    [Fact]
    public void Reads_pdf_pages()
    {
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        builder.AddPage(UglyToad.PdfPig.Content.PageSize.A4).AddText("First page text", 12, new PdfPoint(50, 700), font);
        builder.AddPage(UglyToad.PdfPig.Content.PageSize.A4).AddText("Second page text", 12, new PdfPoint(50, 700), font);
        var pages = TextExtractor.Extract(".pdf", builder.Build());
        Assert.Equal([(1, "First page text"), (2, "Second page text")], pages.Select(p => (p.Number!.Value, p.Text)));
    }

    [Fact]
    public void Reads_docx_paragraphs()
    {
        using var stream = new MemoryStream();
        using (var docx = WordprocessingDocument.Create(stream, WordprocessingDocumentType.Document))
            docx.AddMainDocumentPart().Document = new(new Body(new Paragraph(new Run(new Text("Congés payés"))), new Paragraph(new Run(new Text("25 jours")))));
        Assert.Equal("Congés payés\n\n25 jours", TextExtractor.Extract(".docx", stream.ToArray())[0].Text);
    }

    [Fact]
    public void Blank_files_explain_the_problem() =>
        Assert.Contains("No readable text", Assert.ThrowsAny<Exception>(() => TextExtractor.Extract(".txt", "  \n "u8.ToArray())).Message);
}

public class SearchLogicTests
{
    [Fact]
    public void Fusion_prefers_passages_found_by_several_searches() =>
        Assert.Equal(2, Retriever.Fuse([[1, 2, 3], [4, 2, 5]]).First());

    [Theory]
    [InlineData("What's the VPN's IP?", "what | the | vpn")]
    [InlineData("a) & | !:* '", null)]
    [InlineData("كم عدد الإجازات", "عدد | الإجازات")]
    public void Words_are_safe_for_tsquery(string text, string? expected)
    {
        if (expected is null) Assert.Null(Retriever.ToTsQuery(text));
        else Assert.StartsWith(expected, Retriever.ToTsQuery(text)!.Replace("كم | ", ""));
    }

    [Fact]
    public void Only_sources_really_cited_count()
    {
        var (a, b) = (Guid.NewGuid(), Guid.NewGuid());
        List<Source> sources = [new(1, a, "A", null, 1, ""), new(2, b, "B", null, 2, "")];
        Assert.Equal([b], RagAgent.CitedDocuments("Yes [2][9].", sources));
    }

    [Theory]
    [InlineData("postgresql://me:p%40ss@db.example.com/main?sslmode=require", "Host=db.example.com;Port=5432;Database=main;Username=me;Password=p@ss;SSL Mode=VerifyFull")]
    [InlineData("Host=x;Database=y", "Host=x;Database=y")]
    public void Cloud_database_urls_are_understood(string input, string expected) =>
        Assert.Equal(expected, ConnectionStrings.Normalize(input));
}

public class AiClientTests
{
    private class Handler(Queue<(HttpStatusCode, string)> replies) : HttpMessageHandler
    {
        public List<string> Bodies { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Bodies.Add(await request.Content!.ReadAsStringAsync(ct));
            var (code, body) = replies.Dequeue();
            return new(code) { Content = new StringContent(body) };
        }
    }

    private static (OpenAiCompatibleClient, Handler) Create(params (HttpStatusCode, string)[] replies)
    {
        var handler = new Handler(new(replies));
        var options = Options.Create(new AiOptions { CloudflareAccountId = "acc", ApiKey = "key", ChatModel = "main", FallbackChatModel = "backup", EmbeddingModel = "e" });
        return (new(new HttpClient(handler), options, NullLogger<OpenAiCompatibleClient>.Instance), handler);
    }

    [Fact]
    public async Task Streams_only_the_answer_text()
    {
        const string stream = """
            data: {"choices":[{"delta":{"role":"assistant","content":null}}]}

            data: {"choices":[{"delta":{"reasoning_content":"thinking"}}]}

            data: {"choices":[{"delta":{"content":"Hel"}}]}

            data: {"choices":[{"delta":{"content":"lo"}}]}

            data: {"choices":[],"usage":{}}

            data: [DONE]
            """;
        var (client, _) = Create((HttpStatusCode.OK, stream));
        Assert.Equal(["Hel", "lo"], await client.StreamAsync([new("user", "hi")], 10, default).ToListAsync());
    }

    [Fact]
    public async Task Falls_back_to_the_second_model_when_the_first_is_limited()
    {
        var (client, handler) = Create((HttpStatusCode.TooManyRequests, ""), (HttpStatusCode.OK, """{"choices":[{"message":{"content":"ok"}}]}"""));
        Assert.Equal("ok", await client.CompleteAsync([new("user", "hi")], 10, default));
        Assert.Contains("backup", handler.Bodies[1]);
    }

    [Fact]
    public async Task Explains_when_the_allowance_is_used_up()
    {
        var limited = (HttpStatusCode.TooManyRequests, "");
        var (client, _) = Create(limited, limited, limited, limited);
        Assert.Contains("allowance", (await Assert.ThrowsAsync<AiUnavailableException>(() => client.CompleteAsync([], 10, default))).Message);
    }
}
