using Npgsql;

namespace MiniGlean.Api.Data;

public static class ConnectionStrings
{
    /// <summary>Accepts both Npgsql strings and the postgres:// URLs that cloud providers hand out.</summary>
    public static string Normalize(string value)
    {
        if (!value.StartsWith("postgres://") && !value.StartsWith("postgresql://")) return value;

        var uri = new Uri(value);
        var userInfo = uri.UserInfo.Split(':', 2);
        // Names without a dot are machines on the same private network, which rarely have certificates.
        var local = uri.Host == "127.0.0.1" || !uri.Host.Contains('.');
        return new NpgsqlConnectionStringBuilder
        {
            Host = uri.Host,
            Port = uri.Port > 0 ? uri.Port : 5432,
            Database = uri.AbsolutePath.Trim('/'),
            Username = Uri.UnescapeDataString(userInfo[0]),
            Password = userInfo.Length > 1 ? Uri.UnescapeDataString(userInfo[1]) : null,
            SslMode = local ? SslMode.Prefer : SslMode.VerifyFull,
        }.ConnectionString;
    }
}
