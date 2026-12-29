using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GitHubReviewBot.Data;
using GitHubReviewBot.Data.Entities;
using GitHubReviewBot.Options;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace GitHubReviewBot.Endpoints;

public static class AuthEndpoints
{
    private static readonly PasswordHasher<BotSettings> Hasher = new();

    public static readonly string[] AdminPermissions =
    [
        "Dashboard",
        "Repositories",
        "Users",
        "PullRequests",
        "Settings",
    ];

    public static void MapAuthEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/auth");

        group
            .MapPost(
                "/login",
                async (
                    LoginRequest request,
                    HttpContext httpContext,
                    IOptions<BotEnvOptions> options,
                    AppDbContext db,
                    CancellationToken ct
                ) =>
                {
                    var expectedUser = options.Value.AdminUsername;
                    var settings = await db.Settings.AsNoTracking().FirstOrDefaultAsync(s => s.Id == 1, ct);

                    var userOk = ConstantTimeEquals(request.Username.Trim(), expectedUser);
                    var passOk = VerifyPassword(settings, request.Password, options.Value);

                    if (!userOk || !passOk)
                    {
                        return Results.Unauthorized();
                    }

                    var claims = new List<Claim>
                    {
                        new(ClaimTypes.NameIdentifier, "admin"),
                        new(ClaimTypes.Name, expectedUser),
                        new(ClaimTypes.Role, "Admin"),
                    };

                    var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
                    var principal = new ClaimsPrincipal(identity);

                    await httpContext.SignInAsync(
                        CookieAuthenticationDefaults.AuthenticationScheme,
                        principal,
                        new AuthenticationProperties
                        {
                            IsPersistent = true,
                            ExpiresUtc = DateTimeOffset.UtcNow.AddDays(14),
                        }
                    );

                    return Results.Ok(BuildProfile(expectedUser));
                }
            )
            .AllowAnonymous();

        group
            .MapPost(
                "/change-password",
                async (
                    ChangePasswordRequest request,
                    IOptions<BotEnvOptions> options,
                    AppDbContext db,
                    CancellationToken ct
                ) =>
                {
                    var settings = await db.Settings.FirstAsync(s => s.Id == 1, ct);

                    if (!VerifyPassword(settings, request.CurrentPassword ?? "", options.Value))
                    {
                        return Results.BadRequest(new { message = "Aktualne hasło jest nieprawidłowe." });
                    }

                    if (request.NewPassword is not { Length: >= 6 })
                    {
                        return Results.BadRequest(new { message = "Nowe hasło musi mieć co najmniej 6 znaków." });
                    }

                    settings.AdminPasswordHash = Hasher.HashPassword(settings, request.NewPassword);
                    settings.UpdatedAt = DateTimeOffset.UtcNow;
                    await db.SaveChangesAsync(ct);

                    return Results.NoContent();
                }
            )
            .RequireAuthorization();

        group
            .MapPost("/logout", async (HttpContext httpContext) =>
            {
                await httpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                return Results.NoContent();
            })
            .AllowAnonymous();

        group
            .MapGet("/me", (ClaimsPrincipal user) =>
            {
                if (user.Identity?.IsAuthenticated != true)
                {
                    return Results.Unauthorized();
                }

                var username = user.Identity.Name ?? "admin";
                return Results.Ok(BuildProfile(username));
            })
            .AllowAnonymous();

        app.MapGet("/api/me/preferences", async (AppDbContext db, CancellationToken ct) =>
            {
                var settings = await db.Settings.AsNoTracking().FirstOrDefaultAsync(s => s.Id == 1, ct);
                if (string.IsNullOrWhiteSpace(settings?.UserPreferencesJson))
                {
                    return Results.Ok(new Dictionary<string, object>());
                }

                var doc = JsonDocument.Parse(settings.UserPreferencesJson);
                return Results.Ok(doc.RootElement.Clone());
            })
            .RequireAuthorization();

        app.MapPut("/api/me/preferences", async (JsonElement body, AppDbContext db, CancellationToken ct) =>
            {
                var settings = await db.Settings.FirstOrDefaultAsync(s => s.Id == 1, ct);
                if (settings is null)
                {
                    settings = new BotSettings { Id = 1 };
                    db.Settings.Add(settings);
                }

                settings.UserPreferencesJson = body.GetRawText();
                settings.UpdatedAt = DateTimeOffset.UtcNow;
                await db.SaveChangesAsync(ct);

                return Results.NoContent();
            })
            .RequireAuthorization();
    }

    private static UserProfileDto BuildProfile(string username) =>
        new("admin", username, username, $"{username}@homelab.local", AdminPermissions);

    // Password changed in the panel (hash in DB) wins over ADMIN_PASSWORD from env
    private static bool VerifyPassword(BotSettings? settings, string password, BotEnvOptions options) =>
        settings?.AdminPasswordHash is { } hash
            ? Hasher.VerifyHashedPassword(settings, hash, password) != PasswordVerificationResult.Failed
            : ConstantTimeEquals(password, options.AdminPassword);

    private static bool ConstantTimeEquals(string left, string right)
    {
        var leftBytes = Encoding.UTF8.GetBytes(left);
        var rightBytes = Encoding.UTF8.GetBytes(right);
        return CryptographicOperations.FixedTimeEquals(leftBytes, rightBytes);
    }
}
