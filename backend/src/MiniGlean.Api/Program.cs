using System.Text.Json.Serialization;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using MiniGlean.Api.Ai;
using MiniGlean.Api.Auth;
using MiniGlean.Api.Chat;
using MiniGlean.Api.Common;
using MiniGlean.Api.Data;
using MiniGlean.Api.Documents;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers()
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.AddAppAuth();

builder.Services.AddDbContext<AppDbContext>((services, options) => DatabaseSetup.Configure(options,
    services.GetRequiredService<IConfiguration>().GetConnectionString("Database") is { Length: > 0 } connection
        ? connection
        : throw new InvalidOperationException("Set ConnectionStrings__Database to your PostgreSQL connection string.")));

builder.Services.Configure<AiOptions>(builder.Configuration.GetSection("Ai"));
builder.Services.AddHttpClient<IAiClient, OpenAiCompatibleClient>(http => http.Timeout = TimeSpan.FromMinutes(3));
builder.Services.AddScoped<Retriever>();
builder.Services.AddScoped<RagAgent>();
builder.Services.AddScoped<DocumentProcessor>();
builder.Services.AddSingleton<DocumentQueue>();
builder.Services.AddHostedService<DocumentWorker>();

// Cloud hosts end HTTPS at their proxy; these headers restore the real scheme and client address.
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

var app = builder.Build();

using (var scope = app.Services.CreateScope())
    await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();

app.UseForwardedHeaders();
app.UseExceptionHandler();
app.UseStatusCodePages();
if (!app.Environment.IsDevelopment()) app.UseHsts();

app.Use((http, next) =>
{
    var headers = http.Response.Headers;
    headers.XContentTypeOptions = "nosniff";
    headers["Referrer-Policy"] = "no-referrer";
    headers.ContentSecurityPolicy =
        "default-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; font-src 'self' data:; " +
        "frame-src blob:; object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'";
    return next(http);
});

app.UseDefaultFiles();
app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();

app.MapGet("/health", () => Results.Ok(new { status = "ok" })).AllowAnonymous();
app.MapControllers();
app.Map("/api/{**rest}", () => Results.NotFound()).AllowAnonymous();
app.MapFallbackToFile("index.html").AllowAnonymous();

app.Run();

public partial class Program;
