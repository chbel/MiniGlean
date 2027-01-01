using System.Text;

namespace MiniGlean.Api.Documents;

public static class FileTypes
{
    public const int MaxBytes = 10 * 1024 * 1024;

    private static readonly Dictionary<string, string> ContentTypes = new()
    {
        [".pdf"] = "application/pdf",
        [".docx"] = "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        [".txt"] = "text/plain; charset=utf-8",
        [".md"] = "text/plain; charset=utf-8",
    };

    public static string ContentType(string extension) => ContentTypes[extension];

    /// <summary>Checks the name and the actual bytes, because an extension alone proves nothing. Returns an error or null.</summary>
    public static string? Validate(string extension, byte[] content)
    {
        if (!ContentTypes.ContainsKey(extension)) return "Only PDF, DOCX, TXT and Markdown files are supported.";
        if (content.Length == 0) return "This file is empty.";
        var valid = extension switch
        {
            ".pdf" => content.AsSpan(0, Math.Min(content.Length, 1024)).IndexOf("%PDF-"u8) >= 0,
            ".docx" => content.AsSpan().StartsWith("PK\u0003\u0004"u8),
            _ => IsText(content),
        };
        return valid ? null : $"This does not look like a real {extension[1..].ToUpperInvariant()} file.";
    }

    private static bool IsText(byte[] content)
    {
        try
        {
            return !new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(content).Contains('\0');
        }
        catch (DecoderFallbackException)
        {
            return false;
        }
    }
}
