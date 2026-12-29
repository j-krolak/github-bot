using GitHubReviewBot.Data;
using GitHubReviewBot.Data.Entities;
using GitHubReviewBot.Options;
using GitHubReviewBot.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace GitHubReviewBot.Endpoints;

public static class SystemEndpoints
{
    public static void MapSystemEndpoints(this WebApplication app)
    {
        app.MapGet("/api/health", () => Results.Ok(new { status = "ok", timestamp = DateTimeOffset.UtcNow }))
            .AllowAnonymous();

        var group = app.MapGroup("/api").RequireAuthorization();

        group.MapGet(
            "/dashboard",
            async (
                AppDbContext db,
                SyncCoordinator coordinator,
                BotTokens tokens,
                IOptions<BotEnvOptions> envOptions,
                CancellationToken ct
            ) =>
            {
                var totalRepos = await db.Repositories.CountAsync(ct);
                var enabledRepos = await db.Repositories.CountAsync(r => r.IsEnabled, ct);
                var openPrs = await db
                    .PullRequests.AsNoTracking()
                    .Where(p => p.State == PullRequestStatus.Open)
                    .ToListAsync(ct);
                var mergedPrs = await db.PullRequests.CountAsync(p => p.State == PullRequestStatus.Merged, ct);
                var usersCount = await db.UserMappings.CountAsync(ct);

                var awaitingReview = openPrs.Count(p =>
                    !p.IsDraft
                    && PrStateEvaluator.DeserializeOrDefault<List<string>>(p.RequestedReviewersJson, []).Count > 0
                );

                var settings = await db.Settings.AsNoTracking().FirstOrDefaultAsync(s => s.Id == 1, ct);
                var pollInterval = settings?.PollIntervalSeconds ?? envOptions.Value.DefaultPollIntervalSeconds;

                var logs = await db
                    .SyncLogs.AsNoTracking()
                    .OrderByDescending(l => l.Id)
                    .Take(20)
                    .Select(l => new SyncLogDto(l.Id, l.Timestamp, l.Level, l.RepositoryFullName, l.Message))
                    .ToListAsync(ct);

                return Results.Ok(
                    new DashboardDto(
                        totalRepos,
                        enabledRepos,
                        openPrs.Count,
                        awaitingReview,
                        mergedPrs,
                        usersCount,
                        tokens.GitHub is not null,
                        tokens.Discord is not null,
                        coordinator.IsSyncing,
                        coordinator.LastSyncStartedAt,
                        coordinator.LastSyncCompletedAt,
                        coordinator.LastError,
                        pollInterval,
                        logs
                    )
                );
            }
        );

        group.MapGet(
            "/settings",
            async (AppDbContext db, BotTokens tokens, IOptions<BotEnvOptions> envOptions, CancellationToken ct) =>
            {
                var settings = await db.Settings.AsNoTracking().FirstOrDefaultAsync(s => s.Id == 1, ct)
                    ?? new BotSettings
                    {
                        Id = 1,
                        PollIntervalSeconds = Math.Clamp(envOptions.Value.DefaultPollIntervalSeconds, 15, 3600),
                    };

                return Results.Ok(ToDto(settings, tokens));
            }
        );

        group.MapPut(
            "/settings",
            async (UpdateBotSettingsRequest request, AppDbContext db, BotTokens tokens, CancellationToken ct) =>
            {
                if (request.PollIntervalSeconds is < 15 or > 3600)
                {
                    return Results.BadRequest(new { message = "Poll interval must be between 15 and 3600 seconds." });
                }

                var settings = await db.Settings.FirstOrDefaultAsync(s => s.Id == 1, ct);
                if (settings is null)
                {
                    settings = new BotSettings { Id = 1 };
                    db.Settings.Add(settings);
                }

                settings.PollIntervalSeconds = request.PollIntervalSeconds;
                settings.OpenThreadOnComments = request.OpenThreadOnComments;
                settings.OpenThreadOnReviews = request.OpenThreadOnReviews;
                settings.NotifyNewReviewersInThread = request.NotifyNewReviewersInThread;
                settings.UpdatedAt = DateTimeOffset.UtcNow;

                await db.SaveChangesAsync(ct);

                return Results.Ok(ToDto(settings, tokens));
            }
        );

        // Save (validated first) or clear a token; an empty token falls back to .env
        group.MapPut(
            "/settings/tokens/{kind}",
            async (
                string kind,
                UpdateTokenRequest request,
                AppDbContext db,
                BotTokens tokens,
                IGitHubPrClient gitHub,
                IDiscordNotificationService discord,
                CancellationToken ct
            ) =>
            {
                if (kind is not ("github" or "discord"))
                {
                    return Results.NotFound();
                }

                var token = string.IsNullOrWhiteSpace(request.Token) ? null : request.Token.Trim();
                var message = "Token removed, falling back to .env.";

                if (token is not null)
                {
                    var (ok, validation) =
                        kind == "github"
                            ? await gitHub.ValidateTokenAsync(token, ct)
                            : await discord.ValidateTokenAsync(token, ct);
                    if (!ok)
                    {
                        return Results.BadRequest(new { message = validation });
                    }

                    message = validation;
                }

                var settings = await db.Settings.FirstAsync(s => s.Id == 1, ct);
                if (kind == "github")
                {
                    settings.GitHubToken = token;
                }
                else
                {
                    settings.DiscordBotToken = token;
                }

                settings.UpdatedAt = DateTimeOffset.UtcNow;
                await db.SaveChangesAsync(ct);
                tokens.Apply(settings);

                return Results.Ok(new { message, settings = ToDto(settings, tokens) });
            }
        );

        group.MapPost("/sync", (SyncCoordinator coordinator) =>
        {
            coordinator.RequestImmediateSync();
            return Results.Accepted(value: new { triggered = true });
        });

        group.MapGet("/logs", async (AppDbContext db, CancellationToken ct) =>
        {
            var logs = await db
                .SyncLogs.AsNoTracking()
                .OrderByDescending(l => l.Id)
                .Take(100)
                .Select(l => new SyncLogDto(l.Id, l.Timestamp, l.Level, l.RepositoryFullName, l.Message))
                .ToListAsync(ct);

            return Results.Ok(logs);
        });

        group.MapPost(
            "/discord/test",
            async (TestDiscordChannelRequest request, IDiscordNotificationService discord, CancellationToken ct) =>
            {
                if (!ulong.TryParse(request.ChannelId.Trim(), out var channelId) || channelId == 0)
                {
                    return Results.BadRequest(
                        new { message = "Channel ID must be a valid numeric Discord snowflake." }
                    );
                }

                var (success, message) = await discord.TestChannelAsync(channelId, request.SendTestMessage, ct);
                return Results.Ok(new { success, message });
            }
        );
    }

    private static BotSettingsDto ToDto(BotSettings settings, BotTokens tokens) =>
        new(
            settings.PollIntervalSeconds,
            settings.OpenThreadOnComments,
            settings.OpenThreadOnReviews,
            settings.NotifyNewReviewersInThread,
            tokens.GitHub is not null,
            tokens.Discord is not null,
            tokens.GitHubSource,
            tokens.DiscordSource,
            settings.UpdatedAt
        );
}
