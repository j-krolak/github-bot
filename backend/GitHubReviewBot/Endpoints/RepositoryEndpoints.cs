using GitHubReviewBot.Data;
using GitHubReviewBot.Data.Entities;
using GitHubReviewBot.Services;
using Microsoft.EntityFrameworkCore;

namespace GitHubReviewBot.Endpoints;

public static class RepositoryEndpoints
{
    public static void MapRepositoryEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/repositories").RequireAuthorization();

        group.MapGet("/", async (AppDbContext db, CancellationToken ct) =>
        {
            var rows = await db
                .Repositories.AsNoTracking()
                .Select(r => new
                {
                    Repo = r,
                    OpenPrCount = r.PullRequests.Count(p => p.State == PullRequestStatus.Open),
                })
                .ToListAsync(ct);

            var repos = rows.Select(x => ToDto(x.Repo, x.OpenPrCount))
                .OrderBy(r => r.FullName, StringComparer.OrdinalIgnoreCase)
                .ToList();

            return Results.Ok(repos);
        });

        group.MapPost("/", async (UpsertRepositoryRequest request, AppDbContext db, CancellationToken ct) =>
        {
            var owner = request.Owner.Trim();
            var name = request.Name.Trim();

            if (string.IsNullOrWhiteSpace(owner) || string.IsNullOrWhiteSpace(name))
            {
                return Results.BadRequest(new { message = "Owner and repository name are required." });
            }

            if (!ulong.TryParse(request.DiscordChannelId.Trim(), out var channelId) || channelId == 0)
            {
                return Results.BadRequest(new { message = "Discord Channel ID must be a valid numeric snowflake." });
            }

            var exists = await db.Repositories.AnyAsync(
                r => r.Owner.ToLower() == owner.ToLower() && r.Name.ToLower() == name.ToLower(),
                ct
            );

            if (exists)
            {
                return Results.Conflict(new { message = $"Repository {owner}/{name} is already monitored." });
            }

            var repo = new MonitoredRepository
            {
                Owner = owner,
                Name = name,
                DiscordChannelId = channelId,
                IsEnabled = request.IsEnabled,
                IgnoreDrafts = request.IgnoreDrafts,
                CustomGitHubToken = string.IsNullOrWhiteSpace(request.CustomGitHubToken)
                    ? null
                    : request.CustomGitHubToken.Trim(),
                CreatedAt = DateTimeOffset.UtcNow,
            };

            db.Repositories.Add(repo);
            await db.SaveChangesAsync(ct);

            return Results.Created($"/api/repositories/{repo.Id}", ToDto(repo, 0));
        });

        group.MapPut(
            "/{id:int}",
            async (int id, UpsertRepositoryRequest request, AppDbContext db, CancellationToken ct) =>
            {
                var repo = await db.Repositories.FirstOrDefaultAsync(r => r.Id == id, ct);
                if (repo is null)
                {
                    return Results.NotFound();
                }

                var owner = request.Owner.Trim();
                var name = request.Name.Trim();

                if (string.IsNullOrWhiteSpace(owner) || string.IsNullOrWhiteSpace(name))
                {
                    return Results.BadRequest(new { message = "Owner and repository name are required." });
                }

                if (!ulong.TryParse(request.DiscordChannelId.Trim(), out var channelId) || channelId == 0)
                {
                    return Results.BadRequest(
                        new { message = "Discord Channel ID must be a valid numeric snowflake." }
                    );
                }

                var duplicate = await db.Repositories.AnyAsync(
                    r => r.Id != id && r.Owner.ToLower() == owner.ToLower() && r.Name.ToLower() == name.ToLower(),
                    ct
                );

                if (duplicate)
                {
                    return Results.Conflict(new { message = $"Repository {owner}/{name} already exists." });
                }

                repo.Owner = owner;
                repo.Name = name;
                repo.DiscordChannelId = channelId;
                repo.IsEnabled = request.IsEnabled;
                repo.IgnoreDrafts = request.IgnoreDrafts;

                if (request.ClearCustomToken)
                {
                    repo.CustomGitHubToken = null;
                }
                else if (!string.IsNullOrWhiteSpace(request.CustomGitHubToken))
                {
                    repo.CustomGitHubToken = request.CustomGitHubToken.Trim();
                }

                await db.SaveChangesAsync(ct);

                var openCount = await db.PullRequests.CountAsync(
                    p => p.RepositoryId == repo.Id && p.State == PullRequestStatus.Open,
                    ct
                );

                return Results.Ok(ToDto(repo, openCount));
            }
        );

        group.MapDelete("/{id:int}", async (int id, AppDbContext db, CancellationToken ct) =>
        {
            var repo = await db.Repositories.FirstOrDefaultAsync(r => r.Id == id, ct);
            if (repo is null)
            {
                return Results.NotFound();
            }

            db.Repositories.Remove(repo);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        group.MapPost(
            "/{id:int}/test",
            async (
                int id,
                AppDbContext db,
                IGitHubPrClient gitHubClient,
                IDiscordNotificationService discord,
                CancellationToken ct
            ) =>
            {
                var repo = await db.Repositories.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, ct);
                if (repo is null)
                {
                    return Results.NotFound();
                }

                var ghResult = await gitHubClient.TestRepositoryAccessAsync(
                    repo.Owner,
                    repo.Name,
                    repo.CustomGitHubToken,
                    ct
                );
                var discordResult = await discord.TestChannelAsync(repo.DiscordChannelId, sendTestMessage: false, ct);

                return Results.Ok(
                    new { gitHub = ghResult, discord = new { discordResult.Success, discordResult.Message } }
                );
            }
        );

        group.MapPost("/{id:int}/sync", async (int id, PrSyncService syncService, CancellationToken ct) =>
        {
            try
            {
                var summary = await syncService.SyncSingleRepositoryAsync(id, ct);
                return Results.Ok(summary);
            }
            catch (KeyNotFoundException)
            {
                return Results.NotFound();
            }
        });
    }

    private static RepositoryDto ToDto(MonitoredRepository r, int openCount) =>
        new(
            r.Id,
            r.Owner,
            r.Name,
            r.FullName,
            r.DiscordChannelId.ToString(),
            r.IsEnabled,
            r.IgnoreDrafts,
            !string.IsNullOrWhiteSpace(r.CustomGitHubToken),
            r.LastPolledAt,
            r.LastError,
            r.CreatedAt,
            openCount
        );
}
