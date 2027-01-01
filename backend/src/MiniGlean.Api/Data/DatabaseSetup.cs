using Microsoft.EntityFrameworkCore;

namespace MiniGlean.Api.Data;

public static class DatabaseSetup
{
    public static TBuilder Configure<TBuilder>(TBuilder options, string connectionString) where TBuilder : DbContextOptionsBuilder
    {
        options.UseNpgsql(ConnectionStrings.Normalize(connectionString), npgsql => npgsql.UseVector());
        return options;
    }
}
