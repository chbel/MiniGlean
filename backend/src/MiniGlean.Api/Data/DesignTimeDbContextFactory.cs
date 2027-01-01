using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using MiniGlean.Api.Auth;

namespace MiniGlean.Api.Data;

/// <summary>Lets "dotnet ef migrations add" run without a database or app settings.</summary>
public class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args) =>
        new(DatabaseSetup.Configure(new DbContextOptionsBuilder<AppDbContext>(), "Host=localhost;Database=design").Options, new CurrentUser());
}
