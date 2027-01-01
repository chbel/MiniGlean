using System.IO.Compression;
using System.Text;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using MiniGlean.Api.Common;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace MiniGlean.Api.Documents;

public record PageText(int? Number, string Text);

public static class TextExtractor
{
    private const long MaxUnpackedBytes = 100 * 1024 * 1024;

    /// <summary>Throws ApiException with a message meant for the person who uploaded the file.</summary>
    public static List<PageText> Extract(string extension, byte[] content)
    {
        List<PageText> pages;
        try
        {
            pages = extension switch
            {
                ".pdf" => ReadPdf(content),
                ".docx" => [new(null, ReadDocx(content))],
                _ => [new(null, Encoding.UTF8.GetString(content).TrimStart('\uFEFF'))],
            };
        }
        catch (Exception e) when (e is not ApiException)
        {
            throw ApiException.BadRequest("This file could not be read. It may be damaged or password-protected.");
        }

        pages = pages.Select(p => p with { Text = Clean(p.Text) }).Where(p => p.Text.Length > 0).ToList();
        if (pages.Count == 0)
            throw ApiException.BadRequest("No readable text found. Scanned documents need text recognition (OCR) before uploading.");
        return pages;
    }

    private static List<PageText> ReadPdf(byte[] content)
    {
        using var pdf = PdfDocument.Open(content);
        return pdf.GetPages().Select(p => new PageText(p.Number,
            GluedWords.Separate(ContentOrderTextExtractor.GetText(p, true), p.GetWords().Select(w => w.Text).ToList()))).ToList();
    }

    private static string ReadDocx(byte[] content)
    {
        using (var zip = new ZipArchive(new MemoryStream(content)))
            if (zip.Entries.Sum(e => e.Length) > MaxUnpackedBytes)
                throw ApiException.BadRequest("This document is too large once unpacked.");

        using var docx = WordprocessingDocument.Open(new MemoryStream(content), false);
        var paragraphs = docx.MainDocumentPart?.Document?.Body?.Descendants<Paragraph>() ?? [];
        return string.Join("\n\n", paragraphs.Select(p => p.InnerText));
    }

    /// <summary>PostgreSQL text cannot hold NUL, and runs of blanks only waste model context.</summary>
    private static string Clean(string text)
    {
        var lines = text.Replace("\0", "").ReplaceLineEndings("\n").Split('\n')
            .Select(l => string.Join(' ', l.Split((char[])[' ', '\t', '\u00A0'], StringSplitOptions.RemoveEmptyEntries)));
        var result = new StringBuilder();
        var blank = true;
        foreach (var line in lines)
        {
            if (line.Length > 0) result.Append(line).Append('\n');
            else if (!blank) result.Append('\n');
            blank = line.Length == 0;
        }
        return result.ToString().Trim();
    }
}
