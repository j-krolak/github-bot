using GitHubReviewBot.Data;
using GitHubReviewBot.Data.Entities;
using GitHubReviewBot.Services;
using GitHubReviewBot.Services.Models;
using Microsoft.EntityFrameworkCore;

namespace GitHubReviewBot.Endpoints;

public static class UserMappingEndpoints
{
    public static void MapUserMappingEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/users").RequireAuthorization();

        group.MapGet("/", async (AppDbContext db, CancellationToken ct) =>
        {
            var entities = await db.UserMappings.AsNoTracking().OrderBy(u => u.GitHubUsername).ToListAsync(ct);

            var users = entities
                .Select(u => new UserMappingDto(
                    u.Id,
                    u.GitHubUsername,
                    u.DiscordUserId.ToString(),
                    u.DisplayName,
                    u.CreatedAt
                ))
                .ToList();

            return Results.Ok(users);
        });

        // GitHub logins to pick from: repo assignees + authors of tracked PRs
        group.MapGet(
            "/github-suggestions",
            async (AppDbContext db, IGitHubPrClient gitHub, ILoggerFactory loggerFactory, CancellationToken ct) =>
            {
                var logins = await db.PullRequests.Select(p => p.AuthorLogin).Distinct().ToListAsync(ct);
                var repos = await db.Repositories.AsNoTracking().Where(r => r.IsEnabled).ToListAsync(ct);

                foreach (var repo in repos)
                {
                    try
                    {
                        logins.AddRange(
                            await gitHub.GetAssigneesAsync(repo.Owner, repo.Name, repo.CustomGitHubToken, ct)
                        );
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        // No access to one repo shouldn't hide the rest; the login can still be typed by hand
                        loggerFactory
                            .CreateLogger("UserMappings")
                            .LogWarning(ex, "Could not load assignees for {Repo}", repo.FullName);
                    }
                }

                return Results.Ok(
                    logins
                        .Where(l => !l.EndsWith("[bot]", StringComparison.OrdinalIgnoreCase))
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .Order(StringComparer.OrdinalIgnoreCase)
                        .ToList()
                );
            }
        );

        // Members of every Discord server the bot is in
        group.MapGet(
            "/discord-suggestions",
            async (IDiscordNotificationService discord, ILoggerFactory loggerFactory, CancellationToken ct) =>
            {
                if (!discord.IsConfigured)
                {
                    return Results.Ok(Array.Empty<DiscordMember>());
                }

                try
                {
                    var members = await discord.GetGuildMembersAsync(ct);

                    return Results.Ok(
                        members
                            .DistinctBy(m => m.Id)
                            .OrderBy(m => m.DisplayName, StringComparer.OrdinalIgnoreCase)
                            .ToList()
                    );
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    loggerFactory.CreateLogger("UserMappings").LogWarning(ex, "Could not load Discord members");
                    return Results.BadRequest(new { message = ex.Message });
                }
            }
        );

        group.MapPost("/", async (UpsertUserMappingRequest request, AppDbContext db, CancellationToken ct) =>
        {
            var login = request.GitHubUsername.Trim().TrimStart('@');
            if (string.IsNullOrWhiteSpace(login))
            {
                return Results.BadRequest(new { message = "GitHub username is required." });
            }

            if (!ulong.TryParse(request.DiscordUserId.Trim(), out var discordId) || discordId == 0)
            {
                return Results.BadRequest(new { message = "Discord User ID must be a valid numeric snowflake." });
            }

            var exists = await db.UserMappings.AnyAsync(u => u.GitHubUsername.ToLower() == login.ToLower(), ct);

            if (exists)
            {
                return Results.Conflict(new { message = $"Mapping for GitHub user '{login}' already exists." });
            }

            var mapping = new UserMapping
            {
                GitHubUsername = login,
                DiscordUserId = discordId,
                DisplayName = string.IsNullOrWhiteSpace(request.DisplayName) ? null : request.DisplayName.Trim(),
                CreatedAt = DateTimeOffset.UtcNow,
            };

            db.UserMappings.Add(mapping);
            await db.SaveChangesAsync(ct);

            return Results.Created(
                $"/api/users/{mapping.Id}",
                new UserMappingDto(
                    mapping.Id,
                    mapping.GitHubUsername,
                    mapping.DiscordUserId.ToString(),
                    mapping.DisplayName,
                    mapping.CreatedAt
                )
            );
        });

        group.MapPut(
            "/{id:int}",
            async (int id, UpsertUserMappingRequest request, AppDbContext db, CancellationToken ct) =>
            {
                var mapping = await db.UserMappings.FirstOrDefaultAsync(u => u.Id == id, ct);
                if (mapping is null)
                {
                    return Results.NotFound();
                }

                var login = request.GitHubUsername.Trim().TrimStart('@');
                if (string.IsNullOrWhiteSpace(login))
                {
                    return Results.BadRequest(new { message = "GitHub username is required." });
                }

                if (!ulong.TryParse(request.DiscordUserId.Trim(), out var discordId) || discordId == 0)
                {
                    return Results.BadRequest(new { message = "Discord User ID must be a valid numeric snowflake." });
                }

                var duplicate = await db.UserMappings.AnyAsync(
                    u => u.Id != id && u.GitHubUsername.ToLower() == login.ToLower(),
                    ct
                );

                if (duplicate)
                {
                    return Results.Conflict(new { message = $"Mapping for GitHub user '{login}' already exists." });
                }

                mapping.GitHubUsername = login;
                mapping.DiscordUserId = discordId;
                mapping.DisplayName = string.IsNullOrWhiteSpace(request.DisplayName)
                    ? null
                    : request.DisplayName.Trim();

                await db.SaveChangesAsync(ct);

                return Results.Ok(
                    new UserMappingDto(
                        mapping.Id,
                        mapping.GitHubUsername,
                        mapping.DiscordUserId.ToString(),
                        mapping.DisplayName,
                        mapping.CreatedAt
                    )
                );
            }
        );

        group.MapDelete("/{id:int}", async (int id, AppDbContext db, CancellationToken ct) =>
        {
            var mapping = await db.UserMappings.FirstOrDefaultAsync(u => u.Id == id, ct);
            if (mapping is null)
            {
                return Results.NotFound();
            }

            db.UserMappings.Remove(mapping);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
    }
}
