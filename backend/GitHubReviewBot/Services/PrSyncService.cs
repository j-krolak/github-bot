using GitHubReviewBot.Data;
using GitHubReviewBot.Data.Entities;
using GitHubReviewBot.Services.Models;
using Microsoft.EntityFrameworkCore;

namespace GitHubReviewBot.Services;

public sealed class PrSyncService(
    AppDbContext db,
    IGitHubPrClient gitHubClient,
    IDiscordNotificationService discord,
    ILogger<PrSyncService> logger
)
{
    // One sync at a time: the background loop, a per-repo sync and a PR refresh run in different
    // scopes and would otherwise both post the same new PR to Discord
    private static readonly SemaphoreSlim SyncLock = new(1, 1);

    public Task<SyncSummary> SyncAllRepositoriesAsync(CancellationToken ct = default) =>
        LockedAsync(() => SyncAllCoreAsync(ct), ct);

    public Task<SyncSummary> SyncSingleRepositoryAsync(int repositoryId, CancellationToken ct = default) =>
        LockedAsync(() => SyncSingleCoreAsync(repositoryId, ct), ct);

    public Task<bool> RefreshPullRequestAsync(int trackedPrId, CancellationToken ct = default) =>
        LockedAsync(() => RefreshCoreAsync(trackedPrId, ct), ct);

    private static async Task<T> LockedAsync<T>(Func<Task<T>> action, CancellationToken ct)
    {
        await SyncLock.WaitAsync(ct);
        try
        {
            return await action();
        }
        finally
        {
            SyncLock.Release();
        }
    }

    private async Task<SyncSummary> SyncAllCoreAsync(CancellationToken ct)
    {
        var repos = await db.Repositories.Where(r => r.IsEnabled).OrderBy(r => r.Id).ToListAsync(ct);

        int posted = 0,
            updated = 0,
            threadNotifications = 0,
            errors = 0;

        foreach (var repo in repos)
        {
            ct.ThrowIfCancellationRequested();
            var result = await SyncRepositoryInternalAsync(repo, ct);
            posted += result.PullRequestsPosted;
            updated += result.PullRequestsUpdated;
            threadNotifications += result.ThreadNotificationsSent;
            errors += result.Errors;
        }

        await TrimOldLogsAsync(ct);
        return new SyncSummary(repos.Count, posted, updated, threadNotifications, errors);
    }

    private async Task<SyncSummary> SyncSingleCoreAsync(int repositoryId, CancellationToken ct)
    {
        var repo = await db.Repositories.FirstOrDefaultAsync(r => r.Id == repositoryId, ct)
            ?? throw new KeyNotFoundException($"Repository {repositoryId} not found.");

        var result = await SyncRepositoryInternalAsync(repo, ct);
        await TrimOldLogsAsync(ct);
        return result;
    }

    private async Task<bool> RefreshCoreAsync(int trackedPrId, CancellationToken ct)
    {
        var tracked = await db
            .PullRequests.Include(p => p.Repository)
            .FirstOrDefaultAsync(p => p.Id == trackedPrId, ct);

        if (tracked is null)
        {
            return false;
        }

        var settings = await GetOrCreateSettingsAsync(ct);
        var userMap = await LoadUserMapAsync(ct);

        var detail = await gitHubClient.GetPullRequestDetailAsync(
            tracked.Repository.Owner,
            tracked.Repository.Name,
            tracked.PrNumber,
            tracked.Repository.CustomGitHubToken,
            ct
        );

        if (detail is null)
        {
            return false;
        }

        var activity = await gitHubClient.GetPullRequestActivityAsync(
            tracked.Repository.Owner,
            tracked.Repository.Name,
            tracked.PrNumber,
            tracked.Repository.CustomGitHubToken,
            ct
        );

        await ProcessTrackedPrAsync(
            tracked.Repository,
            tracked,
            detail,
            activity,
            settings,
            userMap,
            forceEmbedUpdate: true,
            ct
        );
        await db.SaveChangesAsync(ct);
        return true;
    }

    private async Task<SyncSummary> SyncRepositoryInternalAsync(MonitoredRepository repo, CancellationToken ct)
    {
        int posted = 0,
            updated = 0,
            threadNotifications = 0,
            errors = 0;

        try
        {
            var settings = await GetOrCreateSettingsAsync(ct);
            var userMap = await LoadUserMapAsync(ct);

            var openPrs = await gitHubClient.GetOpenPullRequestsAsync(
                repo.Owner,
                repo.Name,
                repo.CustomGitHubToken,
                ct
            );

            var openNumbers = openPrs.Select(p => p.Number).ToHashSet();

            var trackedPrs = await db.PullRequests.Where(p => p.RepositoryId == repo.Id).ToListAsync(ct);

            var trackedByNumber = trackedPrs.ToDictionary(p => p.PrNumber);

            // 1. Handle open PRs
            foreach (var pr in openPrs)
            {
                ct.ThrowIfCancellationRequested();

                trackedByNumber.TryGetValue(pr.Number, out var existing);

                if (existing is null && repo.IgnoreDrafts && pr.IsDraft)
                {
                    continue;
                }

                // Reviews, comments and reviewer changes bump updated_at, so an unchanged PR needs no activity calls
                if (existing?.DiscordMessageId is not null && existing.GitHubUpdatedAt == pr.UpdatedAt)
                {
                    continue;
                }

                var activity = await gitHubClient.GetPullRequestActivityAsync(
                    repo.Owner,
                    repo.Name,
                    pr.Number,
                    repo.CustomGitHubToken,
                    ct
                );

                if (existing is null)
                {
                    var created = await CreateAndPostPrAsync(repo, pr, activity, userMap, ct);
                    if (created)
                    {
                        posted++;
                    }
                }
                else
                {
                    var (embedUpdated, threadMsgs) = await ProcessTrackedPrAsync(
                        repo,
                        existing,
                        pr,
                        activity,
                        settings,
                        userMap,
                        forceEmbedUpdate: false,
                        ct
                    );
                    if (embedUpdated)
                    {
                        updated++;
                    }

                    threadNotifications += threadMsgs;
                }
            }

            // 2. Check previously open tracked PRs that are no longer open (Merged or Closed)
            var disappearedOpenPrs = trackedPrs
                .Where(p => p.State == PullRequestStatus.Open && !openNumbers.Contains(p.PrNumber))
                .ToList();

            foreach (var tracked in disappearedOpenPrs)
            {
                ct.ThrowIfCancellationRequested();

                var detail = await gitHubClient.GetPullRequestDetailAsync(
                    repo.Owner,
                    repo.Name,
                    tracked.PrNumber,
                    repo.CustomGitHubToken,
                    ct
                );

                if (detail is null)
                {
                    continue;
                }

                var activity = await gitHubClient.GetPullRequestActivityAsync(
                    repo.Owner,
                    repo.Name,
                    tracked.PrNumber,
                    repo.CustomGitHubToken,
                    ct
                );

                var (embedUpdated, threadMsgs) = await ProcessTrackedPrAsync(
                    repo,
                    tracked,
                    detail,
                    activity,
                    settings,
                    userMap,
                    forceEmbedUpdate: false,
                    ct
                );
                if (embedUpdated)
                {
                    updated++;
                }

                threadNotifications += threadMsgs;
            }

            repo.LastPolledAt = DateTimeOffset.UtcNow;
            repo.LastError = null;

            if (posted > 0 || updated > 0 || threadNotifications > 0)
            {
                AddLog(
                    "Info",
                    repo.FullName,
                    $"Synced: {posted} posted, {updated} updated, {threadNotifications} thread notifications."
                );
            }

            await db.SaveChangesAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            errors++;
            repo.LastPolledAt = DateTimeOffset.UtcNow;
            repo.LastError = ex.Message;
            logger.LogError(ex, "Error syncing repository {Repo}", repo.FullName);
            AddLog("Error", repo.FullName, ex.Message);
            await db.SaveChangesAsync(ct);
        }

        return new SyncSummary(1, posted, updated, threadNotifications, errors);
    }

    private async Task<bool> CreateAndPostPrAsync(
        MonitoredRepository repo,
        GitHubPrSummary pr,
        GitHubPrActivity activity,
        IReadOnlyDictionary<string, ulong> userMap,
        CancellationToken ct
    )
    {
        var reviewerStates = PrStateEvaluator.ComputeReviewerStates(activity.Reviews);
        var embedModel = BuildEmbedModel(repo.FullName, pr, reviewerStates, userMap);
        var hash = PrStateEvaluator.ComputeMessageHash(embedModel);

        ulong? messageId = null;
        if (discord.IsConfigured && repo.DiscordChannelId > 0)
        {
            var mentionIds = pr
                .RequestedReviewers.Where(userMap.ContainsKey)
                .Select(login => userMap[login])
                .Distinct()
                .ToList();

            messageId = await discord.SendPullRequestMessageAsync(repo.DiscordChannelId, embedModel, mentionIds, ct);
        }

        var tracked = new TrackedPullRequest
        {
            RepositoryId = repo.Id,
            PrNumber = pr.Number,
            Title = pr.Title,
            HtmlUrl = pr.HtmlUrl,
            AuthorLogin = pr.AuthorLogin,
            HeadBranch = pr.HeadBranch,
            BaseBranch = pr.BaseBranch,
            IsDraft = pr.IsDraft,
            State = pr.State,
            RequestedReviewersJson = PrStateEvaluator.Serialize(pr.RequestedReviewers),
            ReviewerStatesJson = PrStateEvaluator.Serialize(reviewerStates),
            // Seed existing activity IDs on first discovery so old comments do not spam a thread.
            KnownReviewIdsJson = PrStateEvaluator.Serialize(activity.Reviews.Select(r => r.Id).Distinct().ToList()),
            KnownCommentIdsJson = PrStateEvaluator.Serialize(activity.Comments.Select(c => c.Id).Distinct().ToList()),
            DiscordChannelId = repo.DiscordChannelId,
            DiscordMessageId = messageId,
            LastMessageHash = messageId.HasValue ? hash : null,
            GitHubUpdatedAt = pr.UpdatedAt,
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow,
        };

        db.PullRequests.Add(tracked);
        return messageId.HasValue;
    }

    private async Task<(bool EmbedUpdated, int ThreadMessagesSent)> ProcessTrackedPrAsync(
        MonitoredRepository repo,
        TrackedPullRequest tracked,
        GitHubPrSummary pr,
        GitHubPrActivity activity,
        BotSettings settings,
        IReadOnlyDictionary<string, ulong> userMap,
        bool forceEmbedUpdate,
        CancellationToken ct
    )
    {
        var previousRequested = PrStateEvaluator.DeserializeOrDefault<List<string>>(tracked.RequestedReviewersJson, []);
        var knownReviewIds = PrStateEvaluator.DeserializeOrDefault<List<long>>(tracked.KnownReviewIdsJson, []);
        var knownCommentIds = PrStateEvaluator.DeserializeOrDefault<List<long>>(tracked.KnownCommentIdsJson, []);
        var previousState = tracked.State;

        var reviewerStates = PrStateEvaluator.ComputeReviewerStates(activity.Reviews);
        var newReviewers = PrStateEvaluator.FindNewReviewers(previousRequested, pr.RequestedReviewers);
        var newReviews = PrStateEvaluator.FindNewReviews(knownReviewIds, activity.Reviews);
        var newComments = PrStateEvaluator.FindNewComments(knownCommentIds, activity.Comments);

        var embedModel = BuildEmbedModel(repo.FullName, pr, reviewerStates, userMap);
        var newHash = PrStateEvaluator.ComputeMessageHash(embedModel);

        bool embedUpdated = false;
        int threadMessagesSent = 0;
        bool retryRename = false;

        if (discord.IsConfigured && repo.DiscordChannelId > 0)
        {
            if (tracked.DiscordMessageId is null)
            {
                var mentionIds = pr
                    .RequestedReviewers.Where(userMap.ContainsKey)
                    .Select(login => userMap[login])
                    .Distinct()
                    .ToList();

                tracked.DiscordChannelId = repo.DiscordChannelId;
                tracked.DiscordMessageId = await discord.SendPullRequestMessageAsync(
                    repo.DiscordChannelId,
                    embedModel,
                    mentionIds,
                    ct
                );
                tracked.LastMessageHash = newHash;
                embedUpdated = true;
            }
            else if (forceEmbedUpdate || !string.Equals(tracked.LastMessageHash, newHash, StringComparison.Ordinal))
            {
                await discord.UpdatePullRequestMessageAsync(
                    tracked.DiscordChannelId,
                    tracked.DiscordMessageId.Value,
                    embedModel,
                    ct
                );
                tracked.LastMessageHash = newHash;
                embedUpdated = true;
            }

            if (tracked.DiscordMessageId.HasValue)
            {
                var badge = PrStateEvaluator.ComputeOverallStatusBadge(
                    pr.State,
                    pr.IsDraft,
                    pr.RequestedReviewers,
                    reviewerStates
                );
                var threadName = $"{PrStateEvaluator.GetStatusEmoji(badge)} PR #{pr.Number}: {pr.Title}";
                var hadThread = tracked.DiscordThreadId.HasValue;

                // 1. Newly assigned reviewers -> open/use thread and ping them
                if (settings.NotifyNewReviewersInThread && newReviewers.Count > 0 && pr.State == PullRequestStatus.Open)
                {
                    var mentionIds = new List<ulong>();
                    var reviewerDisplay = new List<string>();
                    foreach (var login in newReviewers)
                    {
                        var text = PrStateEvaluator.FormatUserMention(login, userMap, out var id);
                        reviewerDisplay.Add(text);
                        if (id.HasValue)
                        {
                            mentionIds.Add(id.Value);
                        }
                    }

                    tracked.DiscordThreadId = await discord.EnsureThreadAsync(
                        tracked.DiscordChannelId,
                        tracked.DiscordMessageId.Value,
                        tracked.DiscordThreadId,
                        threadName,
                        ct
                    );

                    await discord.SendThreadMessageAsync(
                        tracked.DiscordThreadId.Value,
                        $"👀 Przypisano do review: {string.Join(", ", reviewerDisplay)}\n🔗 {pr.HtmlUrl}",
                        mentionIds,
                        ct
                    );
                    threadMessagesSent++;
                }

                // 2. New reviews submitted -> open/use thread and ping PR author
                if (settings.OpenThreadOnReviews && newReviews.Count > 0)
                {
                    foreach (var review in newReviews)
                    {
                        // Skip empty COMMENTED review wrappers (the actual inline comment arrives via PR review comments)
                        if (
                            review.State.Equals("COMMENTED", StringComparison.OrdinalIgnoreCase)
                            && string.IsNullOrWhiteSpace(review.Body)
                        )
                        {
                            continue;
                        }

                        var mentionIds = new List<ulong>();
                        var targetText = string.Empty;
                        if (!review.AuthorLogin.Equals(pr.AuthorLogin, StringComparison.OrdinalIgnoreCase))
                        {
                            targetText =
                                PrStateEvaluator.FormatUserMention(pr.AuthorLogin, userMap, out var authorId) + " — ";
                            if (authorId.HasValue)
                            {
                                mentionIds.Add(authorId.Value);
                            }
                        }

                        var (icon, label) = review.State.ToUpperInvariant() switch
                        {
                            "APPROVED" => ("✅", "zatwierdził(a) PR"),
                            "CHANGES_REQUESTED" => ("🔴", "poprosił(a) o zmiany"),
                            "DISMISSED" => ("⚪", "odrzucił(a) review"),
                            _ => ("💬", "dodał(a) review"),
                        };

                        var bodySnippet = string.IsNullOrWhiteSpace(review.Body)
                            ? string.Empty
                            : $"\n> {PrStateEvaluator.Truncate(review.Body, 400).Replace("\n", "\n> ")}";

                        var link = string.IsNullOrWhiteSpace(review.HtmlUrl) ? pr.HtmlUrl : review.HtmlUrl;

                        tracked.DiscordThreadId = await discord.EnsureThreadAsync(
                            tracked.DiscordChannelId,
                            tracked.DiscordMessageId.Value,
                            tracked.DiscordThreadId,
                            threadName,
                            ct
                        );

                        await discord.SendThreadMessageAsync(
                            tracked.DiscordThreadId.Value,
                            $"{icon} {targetText}**{review.AuthorLogin}** {label}{bodySnippet}\n🔗 {link}",
                            mentionIds,
                            ct
                        );
                        threadMessagesSent++;
                    }
                }

                // 3. New PR comments / replies -> open/use thread and ping the other party
                if (settings.OpenThreadOnComments && newComments.Count > 0)
                {
                    foreach (var comment in newComments)
                    {
                        var mentionIds = new List<ulong>();
                        var recipients = new List<string>();

                        if (!comment.AuthorLogin.Equals(pr.AuthorLogin, StringComparison.OrdinalIgnoreCase))
                        {
                            // Reviewer / other user commented -> ping PR author
                            recipients.Add(
                                PrStateEvaluator.FormatUserMention(pr.AuthorLogin, userMap, out var authorId)
                            );
                            if (authorId.HasValue)
                            {
                                mentionIds.Add(authorId.Value);
                            }
                        }
                        else
                        {
                            // PR author replied -> ping reviewers (requested or who previously reviewed)
                            var reviewerLogins = pr
                                .RequestedReviewers.Concat(reviewerStates.Keys)
                                .Where(l => !l.Equals(pr.AuthorLogin, StringComparison.OrdinalIgnoreCase))
                                .Distinct(StringComparer.OrdinalIgnoreCase)
                                .ToList();

                            foreach (var login in reviewerLogins)
                            {
                                recipients.Add(PrStateEvaluator.FormatUserMention(login, userMap, out var id));
                                if (id.HasValue)
                                {
                                    mentionIds.Add(id.Value);
                                }
                            }
                        }

                        var recipientPrefix =
                            recipients.Count > 0 ? string.Join(" ", recipients) + " — " : string.Empty;

                        var location = string.IsNullOrWhiteSpace(comment.FilePath)
                            ? "dodał(a) komentarz w PR"
                            : $"skomentował(a) plik `{comment.FilePath}`";

                        var snippet = PrStateEvaluator.Truncate(comment.Body, 450).Replace("\n", "\n> ");
                        var link = string.IsNullOrWhiteSpace(comment.HtmlUrl) ? pr.HtmlUrl : comment.HtmlUrl;

                        tracked.DiscordThreadId = await discord.EnsureThreadAsync(
                            tracked.DiscordChannelId,
                            tracked.DiscordMessageId.Value,
                            tracked.DiscordThreadId,
                            threadName,
                            ct
                        );

                        await discord.SendThreadMessageAsync(
                            tracked.DiscordThreadId.Value,
                            $"💬 {recipientPrefix}**{comment.AuthorLogin}** {location}:\n> {snippet}\n🔗 {link}",
                            mentionIds,
                            ct
                        );
                        threadMessagesSent++;
                    }
                }

                // 4. Keep the status emoji in the thread name current (before archiving below)
                if (tracked.DiscordThreadId.HasValue && tracked.DiscordThreadName != threadName)
                {
                    // A thread created above already has the right name
                    if (!hadThread || await discord.RenameThreadAsync(tracked.DiscordThreadId.Value, threadName, ct))
                    {
                        tracked.DiscordThreadName = threadName;
                    }
                    else
                    {
                        retryRename = true;
                    }
                }

                // 5. If PR transitioned to Merged or Closed and a thread is already open, post a closing note
                if (
                    previousState == PullRequestStatus.Open
                    && pr.State != PullRequestStatus.Open
                    && tracked.DiscordThreadId.HasValue
                )
                {
                    var statusLine =
                        pr.State == PullRequestStatus.Merged
                            ? $"🟣 PR #{pr.Number} został **zmergowany**!"
                            : $"⚫ PR #{pr.Number} został **zamknięty** bez mergowania.";

                    await discord.SendThreadMessageAsync(tracked.DiscordThreadId.Value, statusLine, [], ct);
                    threadMessagesSent++;
                    await discord.ArchiveThreadAsync(tracked.DiscordThreadId.Value, ct);
                }
            }
        }

        // Persist updated PR metadata & seen IDs
        tracked.Title = pr.Title;
        tracked.HtmlUrl = pr.HtmlUrl;
        tracked.AuthorLogin = pr.AuthorLogin;
        tracked.HeadBranch = pr.HeadBranch;
        tracked.BaseBranch = pr.BaseBranch;
        tracked.IsDraft = pr.IsDraft;
        tracked.State = pr.State;
        // Null makes the next sync process this PR again instead of skipping it as unchanged
        tracked.GitHubUpdatedAt = retryRename ? null : pr.UpdatedAt;
        tracked.RequestedReviewersJson = PrStateEvaluator.Serialize(pr.RequestedReviewers);
        tracked.ReviewerStatesJson = PrStateEvaluator.Serialize(reviewerStates);
        tracked.KnownReviewIdsJson = PrStateEvaluator.Serialize(
            knownReviewIds.Concat(activity.Reviews.Select(r => r.Id)).Distinct().ToList()
        );
        tracked.KnownCommentIdsJson = PrStateEvaluator.Serialize(
            knownCommentIds.Concat(activity.Comments.Select(c => c.Id)).Distinct().ToList()
        );
        tracked.UpdatedAt = DateTimeOffset.UtcNow;

        return (embedUpdated, threadMessagesSent);
    }

    private static DiscordPrEmbedModel BuildEmbedModel(
        string repoFullName,
        GitHubPrSummary pr,
        IReadOnlyDictionary<string, string> reviewerStates,
        IReadOnlyDictionary<string, ulong> userMap
    )
    {
        var authorDisplay = userMap.TryGetValue(pr.AuthorLogin, out var authorId)
            ? $"<@{authorId}> (`{pr.AuthorLogin}`)"
            : $"`{pr.AuthorLogin}`";

        return new DiscordPrEmbedModel(
            repoFullName,
            pr.Number,
            pr.Title,
            pr.HtmlUrl,
            pr.AuthorLogin,
            authorDisplay,
            pr.HeadBranch,
            pr.BaseBranch,
            pr.IsDraft,
            pr.State,
            pr.RequestedReviewers,
            reviewerStates,
            userMap
        );
    }

    private async Task<Dictionary<string, ulong>> LoadUserMapAsync(CancellationToken ct)
    {
        var mappings = await db.UserMappings.AsNoTracking().ToListAsync(ct);
        var map = new Dictionary<string, ulong>(StringComparer.OrdinalIgnoreCase);
        foreach (var mapping in mappings)
        {
            map[mapping.GitHubUsername] = mapping.DiscordUserId;
        }

        return map;
    }

    private async Task<BotSettings> GetOrCreateSettingsAsync(CancellationToken ct)
    {
        var settings = await db.Settings.FirstOrDefaultAsync(s => s.Id == 1, ct);
        if (settings is not null)
        {
            return settings;
        }

        settings = new BotSettings { Id = 1 };
        db.Settings.Add(settings);
        await db.SaveChangesAsync(ct);
        return settings;
    }

    private void AddLog(string level, string? repoFullName, string message)
    {
        db.SyncLogs.Add(
            new SyncLog
            {
                Timestamp = DateTimeOffset.UtcNow,
                Level = level,
                RepositoryFullName = repoFullName,
                Message = PrStateEvaluator.Truncate(message, 1000),
            }
        );
    }

    private async Task TrimOldLogsAsync(CancellationToken ct)
    {
        var count = await db.SyncLogs.CountAsync(ct);
        if (count <= 200)
        {
            return;
        }

        var toRemove = await db.SyncLogs.OrderBy(l => l.Id).Take(count - 200).ToListAsync(ct);

        db.SyncLogs.RemoveRange(toRemove);
        await db.SaveChangesAsync(ct);
    }
}
