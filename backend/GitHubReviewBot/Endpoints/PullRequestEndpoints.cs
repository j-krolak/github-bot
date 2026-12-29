using GitHubReviewBot.Data;
using GitHubReviewBot.Data.Entities;
using GitHubReviewBot.Services;
using Microsoft.EntityFrameworkCore;

namespace GitHubReviewBot.Endpoints;

public static class PullRequestEndpoints
{
    public static void MapPullRequestEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/pull-requests").RequireAuthorization();

        group.MapGet("/", async (int? repositoryId, string? state, AppDbContext db, CancellationToken ct) =>
        {
            var query = db.PullRequests.AsNoTracking().Include(p => p.Repository).AsQueryable();

            if (repositoryId.HasValue)
            {
                query = query.Where(p => p.RepositoryId == repositoryId.Value);
            }

            if (
                !string.IsNullOrWhiteSpace(state)
                && Enum.TryParse<PullRequestStatus>(state, ignoreCase: true, out var parsedState)
            )
            {
                query = query.Where(p => p.State == parsedState);
            }

            // SQLite can't ORDER BY DateTimeOffset, so sort in memory
            // ponytail: loads every matching PR before Take; fine for homelab volumes, add an indexed sort column if it grows
            var items = (await query.ToListAsync(ct))
                .OrderBy(p => p.State)
                .ThenByDescending(p => p.UpdatedAt)
                .Take(200)
                .ToList();

            var result = items
                .Select(p =>
                {
                    var requested = PrStateEvaluator.DeserializeOrDefault<List<string>>(p.RequestedReviewersJson, []);
                    var states = PrStateEvaluator.DeserializeOrDefault<Dictionary<string, string>>(
                        p.ReviewerStatesJson,
                        []
                    );
                    var badge = PrStateEvaluator.ComputeOverallStatusBadge(p.State, p.IsDraft, requested, states);

                    return new TrackedPullRequestDto(
                        p.Id,
                        p.RepositoryId,
                        p.Repository.FullName,
                        p.PrNumber,
                        p.Title,
                        p.HtmlUrl,
                        p.AuthorLogin,
                        p.HeadBranch,
                        p.BaseBranch,
                        p.IsDraft,
                        p.State.ToString(),
                        badge,
                        requested,
                        states,
                        p.DiscordChannelId.ToString(),
                        p.DiscordMessageId?.ToString(),
                        p.DiscordThreadId?.ToString(),
                        p.CreatedAt,
                        p.UpdatedAt
                    );
                })
                .ToList();

            return Results.Ok(result);
        });

        group.MapPost("/{id:int}/refresh", async (int id, PrSyncService syncService, CancellationToken ct) =>
        {
            var refreshed = await syncService.RefreshPullRequestAsync(id, ct);
            return refreshed ? Results.Ok(new { refreshed = true }) : Results.NotFound();
        });

        group.MapDelete("/{id:int}", async (int id, AppDbContext db, CancellationToken ct) =>
        {
            var pr = await db.PullRequests.FirstOrDefaultAsync(p => p.Id == id, ct);
            if (pr is null)
            {
                return Results.NotFound();
            }

            db.PullRequests.Remove(pr);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
    }
}
