using System.Text.Json;

namespace MiniGlean.Api.Ai;

public static class ModelJson
{
    /// <summary>Models sometimes wrap JSON in prose or code fences. Returns null when there is no usable JSON.</summary>
    public static T? Parse<T>(string reply) where T : class
    {
        var (start, end) = (reply.IndexOf('{'), reply.LastIndexOf('}'));
        if (start < 0 || end <= start) return null;
        try
        {
            return JsonSerializer.Deserialize<T>(reply[start..(end + 1)], JsonSerializerOptions.Web);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
