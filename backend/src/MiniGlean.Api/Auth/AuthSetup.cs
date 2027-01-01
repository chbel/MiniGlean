using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using MiniGlean.Api.Data;
using MiniGlean.Api.Domain;

namespace MiniGlean.Api.Auth;

public static class Policies
{
    public const string Admin = "admin";
    public const string AuthRateLimit = "auth";
    public const string AiRateLimit = "ai";
}

public static class AuthSetup
{
    public static void AddAppAuth(this WebApplicationBuilder builder)
    {
        var jwt = JwtSettings.Load(builder.Configuration, builder.Environment);
        builder.Services.AddSingleton(jwt);
        builder.Services.AddSingleton<TokenService>();
        builder.Services.AddSingleton<IPasswordHasher<User>, PasswordHasher<User>>();
        builder.Services.AddScoped<CurrentUser>();
        builder.Services.AddScoped<AuthService>();

        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
        {
            options.MapInboundClaims = false;
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidIssuer = JwtSettings.Issuer,
                ValidAudience = JwtSettings.Issuer,
                IssuerSigningKey = jwt.Key,
                ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                ClockSkew = TimeSpan.FromSeconds(30),
            };
            options.Events = new JwtBearerEvents { OnTokenValidated = LoadMembership };
        });

        // Every endpoint needs a signed-in member unless it opts out with [AllowAnonymous].
        builder.Services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())
            .AddPolicy(Policies.Admin, p => p.RequireAuthenticatedUser().RequireAssertion(c =>
                c.Resource is HttpContext http && http.RequestServices.GetRequiredService<CurrentUser>().IsAdmin));

        var permits = builder.Configuration.GetValue("RateLimits:AuthPerMinute", 20);
        builder.Services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy(Policies.AuthRateLimit, http => RateLimitPartition.GetFixedWindowLimiter(
                http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = permits, Window = TimeSpan.FromMinutes(1) }));
            options.AddPolicy(Policies.AiRateLimit, http => RateLimitPartition.GetFixedWindowLimiter(
                http.User.FindFirst("sub")?.Value ?? "anonymous",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1) }));
        });
    }

    /// <summary>
    /// The token only names the user and workspace. Membership and role come from the database on each request,
    /// so removing someone or changing their role takes effect immediately.
    /// </summary>
    private static async Task LoadMembership(TokenValidatedContext context)
    {
        var services = context.HttpContext.RequestServices;
        if (!Guid.TryParse(context.Principal?.FindFirst("sub")?.Value, out var userId) ||
            !Guid.TryParse(context.Principal.FindFirst(TokenService.WorkspaceClaim)?.Value, out var workspaceId))
        {
            context.Fail("Malformed token.");
            return;
        }
        var role = await services.GetRequiredService<AppDbContext>().Memberships
            .Where(m => m.UserId == userId && m.WorkspaceId == workspaceId)
            .Select(m => (WorkspaceRole?)m.Role)
            .FirstOrDefaultAsync(context.HttpContext.RequestAborted);

        if (role is null) context.Fail("Not a member of this workspace.");
        else services.GetRequiredService<CurrentUser>().Set(userId, workspaceId, role.Value);
    }
}
