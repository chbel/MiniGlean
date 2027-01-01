using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace MiniGlean.Api.Data;

public static class DatabaseSetup
{
    public static TBuilder Configure<TBuilder>(TBuilder options, string connectionString) where TBuilder : DbContextOptionsBuilder
    {
        var connection = new NpgsqlConnectionStringBuilder(ConnectionStrings.Normalize(connectionString))
        {
            // Free cloud databases sleep after a few idle minutes; drop idle connections before that kills them.
            ConnectionIdleLifetime = 60,
        };
        options.UseNpgsql(connection.ConnectionString, npgsql => npgsql.UseVector());
        return options;
    }
}
