using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace MiniGlean.Api.Auth;

public class JwtSettings
{
    public const string Issuer = "miniglean";
    public static readonly TimeSpan AccessLifetime = TimeSpan.FromMinutes(15);

    public required SymmetricSecurityKey Key { get; init; }

    public static JwtSettings Load(IConfiguration config, IHostEnvironment env)
    {
        var key = config["Jwt:Key"];
        if (string.IsNullOrEmpty(key) && env.IsDevelopment())
            key = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));
        if (string.IsNullOrEmpty(key) || Encoding.UTF8.GetByteCount(key) < 32)
            throw new InvalidOperationException("Set Jwt__Key to a random secret of at least 32 characters.");
        return new JwtSettings { Key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)) };
    }
}

public class TokenService(JwtSettings settings)
{
    public const string WorkspaceClaim = "wid";

    public string CreateAccessToken(Guid userId, Guid workspaceId) =>
        new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = JwtSettings.Issuer,
            Audience = JwtSettings.Issuer,
            Subject = new ClaimsIdentity([new("sub", userId.ToString()), new(WorkspaceClaim, workspaceId.ToString())]),
            Expires = DateTime.UtcNow.Add(JwtSettings.AccessLifetime),
            SigningCredentials = new SigningCredentials(settings.Key, SecurityAlgorithms.HmacSha256),
        });

    public static string NewSecret() => Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));

    /// <summary>Secrets are random 256-bit values, so a plain fast hash is enough to store them safely.</summary>
    public static string Hash(string secret) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));
}
