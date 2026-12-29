using System.Text;
using GitHubReviewBot.Data.Entities;
using GitHubReviewBot.Services.Models;
using NetCord;
using NetCord.Rest;

namespace GitHubReviewBot.Services;

public sealed class NetCordNotificationService(BotTokens tokens, ILogger<NetCordNotificationService> logger)
    : IDiscordNotificationService
{
    private sealed record CachedClient(string Token, RestClient Client);

    // ponytail: the previous client isn't disposed on a token change (rare, and a sync may still be using it)
    private CachedClient? _cached;

    private RestClient? Client
    {
        get
        {
            var token = tokens.Discord;
            if (token is null)
            {
                return null;
            }

            var cached = _cached;
            if (cached?.Token != token)
            {
                cached = new CachedClient(token, new RestClient(new BotToken(token)));
                _cached = cached;
            }

            return cached.Client;
        }
    }

    public bool IsConfigured => Client is not null;

    public async Task<ulong> SendPullRequestMessageAsync(
        ulong channelId,
        DiscordPrEmbedModel model,
        IReadOnlyCollection<ulong> mentionUserIds,
        CancellationToken ct = default
    )
    {
        var client = RequireClient();

        var content = BuildInitialMessageContent(model, mentionUserIds);
        var embed = BuildPrEmbed(model);

        var allowedMentions =
            mentionUserIds.Count > 0
                ? new AllowedMentionsProperties().WithEveryone(false).WithAllowedUsers(mentionUserIds.Distinct())
                : AllowedMentionsProperties.None;

        var message = new MessageProperties()
            .WithContent(content)
            .WithEmbeds([embed])
            .WithAllowedMentions(allowedMentions);

        var sent = await client.SendMessageAsync(channelId, message, cancellationToken: ct);
        return sent.Id;
    }

    public async Task UpdatePullRequestMessageAsync(
        ulong channelId,
        ulong messageId,
        DiscordPrEmbedModel model,
        CancellationToken ct = default
    )
    {
        var client = RequireClient();
        var embed = BuildPrEmbed(model);
        var content = BuildUpdatedMessageContent(model);

        await client.ModifyMessageAsync(
            channelId,
            messageId,
            options =>
            {
                options.Content = content;
                options.Embeds = [embed];
                options.AllowedMentions = AllowedMentionsProperties.None;
            },
            cancellationToken: ct
        );
    }

    public async Task<ulong> EnsureThreadAsync(
        ulong channelId,
        ulong messageId,
        ulong? existingThreadId,
        string threadName,
        CancellationToken ct = default
    )
    {
        if (existingThreadId.HasValue)
        {
            return existingThreadId.Value;
        }

        var client = RequireClient();
        var safeName = PrStateEvaluator.Truncate(threadName, 95);
        if (string.IsNullOrWhiteSpace(safeName))
        {
            safeName = "PR Discussion";
        }

        var properties = new GuildThreadFromMessageProperties(safeName).WithAutoArchiveDuration(
            ThreadArchiveDuration.ThreeDays
        );

        var thread = await client.CreateGuildThreadAsync(channelId, messageId, properties, cancellationToken: ct);
        return thread.Id;
    }

    public async Task SendThreadMessageAsync(
        ulong threadId,
        string content,
        IReadOnlyCollection<ulong> mentionUserIds,
        CancellationToken ct = default
    )
    {
        var client = RequireClient();

        var allowedMentions =
            mentionUserIds.Count > 0
                ? new AllowedMentionsProperties().WithEveryone(false).WithAllowedUsers(mentionUserIds.Distinct())
                : AllowedMentionsProperties.None;

        var message = new MessageProperties()
            .WithContent(PrStateEvaluator.Truncate(content, 1950))
            .WithAllowedMentions(allowedMentions);

        await client.SendMessageAsync(threadId, message, cancellationToken: ct);
    }

    public async Task<bool> RenameThreadAsync(ulong threadId, string threadName, CancellationToken ct = default)
    {
        // Discord allows only 2 renames per 10 minutes per thread; NoRetry keeps the sync from waiting that long.
        // An archived thread (reopened PR, inactivity) can only be edited if it's unarchived in the same request.
        try
        {
            await RequireClient()
                .ModifyGuildChannelAsync(
                    threadId,
                    o => o.WithName(PrStateEvaluator.Truncate(threadName, 95)).WithArchived(false),
                    new RestRequestProperties().WithRateLimitHandling(RestRateLimitHandling.NoRetry),
                    ct
                );
            return true;
        }
        catch (RestRateLimitedException)
        {
            return false;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Could not rename Discord thread {ThreadId}", threadId);
            return true;
        }
    }

    public async Task ArchiveThreadAsync(ulong threadId, CancellationToken ct = default)
    {
        // Best-effort: a failure here must not abort the sync, or the closing note would be re-posted next poll.
        // The bot created the thread, so no Manage Threads permission is needed; a later message auto-unarchives it.
        try
        {
            await RequireClient().ModifyGuildChannelAsync(threadId, o => o.WithArchived(true), cancellationToken: ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Could not archive Discord thread {ThreadId}", threadId);
        }
    }

    public async Task<IReadOnlyList<DiscordMember>> GetGuildMembersAsync(CancellationToken ct = default)
    {
        var client = RequireClient();
        var members = new List<DiscordMember>();

        await foreach (var guild in client.GetCurrentUserGuildsAsync().WithCancellation(ct))
        {
            // Listing members requires the privileged Server Members Intent (Developer Portal → Bot)
            await foreach (var user in client.GetGuildUsersAsync(guild.Id).WithCancellation(ct))
            {
                if (!user.IsBot)
                {
                    var avatar = user.GetGuildAvatarUrl() ?? user.GetAvatarUrl() ?? user.DefaultAvatarUrl;
                    members.Add(
                        new DiscordMember(
                            user.Id.ToString(),
                            user.Username,
                            user.Nickname ?? user.GlobalName ?? user.Username,
                            guild.Name,
                            avatar.ToString(64)
                        )
                    );
                }
            }
        }

        return members;
    }

    public async Task<(bool Success, string Message)> ValidateTokenAsync(string token, CancellationToken ct = default)
    {
        try
        {
            using var client = new RestClient(new BotToken(token));
            var bot = await client.GetCurrentUserAsync(cancellationToken: ct);
            return (true, $"Discord: {bot.Username}");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return (false, $"Discord: {ex.Message}");
        }
    }

    public async Task<(bool Success, string Message)> TestChannelAsync(
        ulong channelId,
        bool sendTestMessage,
        CancellationToken ct = default
    )
    {
        if (!IsConfigured)
        {
            return (false, "DISCORD_BOT_TOKEN is not configured.");
        }

        try
        {
            var client = RequireClient();
            var channel = await client.GetChannelAsync(channelId, cancellationToken: ct);

            if (sendTestMessage)
            {
                var embed = new EmbedProperties()
                    .WithTitle("GitHub Review Bot – Test połączenia")
                    .WithDescription("Bot poprawnie komunikuje się z tym kanałem Discord.")
                    .WithColor(new Color(0x22C55E))
                    .WithTimestamp(DateTimeOffset.UtcNow);

                await client.SendMessageAsync(
                    channelId,
                    new MessageProperties().WithEmbeds([embed]).WithAllowedMentions(AllowedMentionsProperties.None),
                    cancellationToken: ct
                );
            }

            var channelName = channel is IGuildChannel guildChannel ? $"#{guildChannel.Name}" : channel.Id.ToString();
            return (true, $"Connected to Discord channel {channelName} ({channelId}).");
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Discord channel test failed for {ChannelId}", channelId);
            return (false, ex.Message);
        }
    }

    private RestClient RequireClient() =>
        Client ?? throw new InvalidOperationException("Discord bot token is not configured (set DISCORD_BOT_TOKEN).");

    private static string BuildInitialMessageContent(
        DiscordPrEmbedModel model,
        IReadOnlyCollection<ulong> mentionUserIds
    )
    {
        if (mentionUserIds.Count == 0)
        {
            return $"🔔 Nowy PR do review w **{model.RepositoryFullName}**";
        }

        var pings = string.Join(" ", mentionUserIds.Distinct().Select(id => $"<@{id}>"));
        return $"👀 {pings} — nowy PR do review w **{model.RepositoryFullName}**";
    }

    private static string BuildUpdatedMessageContent(DiscordPrEmbedModel model)
    {
        var badge = PrStateEvaluator.ComputeOverallStatusBadge(
            model.State,
            model.IsDraft,
            model.RequestedReviewers,
            model.ReviewerStates
        );

        var icon = PrStateEvaluator.GetStatusEmoji(badge);
        if (model.State is PullRequestStatus.Merged or PullRequestStatus.Closed)
        {
            return $"{icon} **{badge}** — `{model.RepositoryFullName}` #{model.PrNumber}";
        }

        var reviewers = model
            .RequestedReviewers.Select(login =>
                model.UserMap.TryGetValue(login, out var id) ? $"<@{id}>" : $"`{login}`"
            )
            .ToList();

        return reviewers.Count > 0
            ? $"{icon} **{badge}** — Reviewerzy: {string.Join(" ", reviewers)}"
            : $"{icon} **{badge}** — `{model.RepositoryFullName}` #{model.PrNumber}";
    }

    private static EmbedProperties BuildPrEmbed(DiscordPrEmbedModel model)
    {
        var badge = PrStateEvaluator.ComputeOverallStatusBadge(
            model.State,
            model.IsDraft,
            model.RequestedReviewers,
            model.ReviewerStates
        );

        var color = GetStatusColor(badge);
        var emoji = PrStateEvaluator.GetStatusEmoji(badge);

        var reviewersText = FormatReviewersField(model.RequestedReviewers, model.ReviewerStates, model.UserMap);

        var fields = new List<EmbedFieldProperties>
        {
            new EmbedFieldProperties().WithName("Status").WithValue($"{emoji} {badge}").WithInline(true),
            new EmbedFieldProperties().WithName("Autor").WithValue(model.AuthorDisplay).WithInline(true),
            new EmbedFieldProperties()
                .WithName("Branch")
                .WithValue($"`{model.HeadBranch}` → `{model.BaseBranch}`")
                .WithInline(true),
            new EmbedFieldProperties().WithName("Reviewerzy").WithValue(reviewersText).WithInline(false),
        };

        return new EmbedProperties()
            .WithTitle(PrStateEvaluator.Truncate($"[{model.RepositoryFullName}] #{model.PrNumber}: {model.Title}", 250))
            .WithUrl(model.HtmlUrl)
            .WithColor(color)
            .WithFields(fields)
            .WithFooter(new EmbedFooterProperties().WithText($"GitHub Review Bot • {model.RepositoryFullName}"))
            .WithTimestamp(DateTimeOffset.UtcNow);
    }

    private static string FormatReviewersField(
        IReadOnlyList<string> requestedReviewers,
        IReadOnlyDictionary<string, string> reviewerStates,
        IReadOnlyDictionary<string, ulong> userMap
    )
    {
        var allLogins = requestedReviewers
            .Concat(reviewerStates.Keys)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (allLogins.Count == 0)
        {
            return "_Brak przypisanych reviewerów_";
        }

        var sb = new StringBuilder();
        foreach (var login in allLogins)
        {
            var isPending = requestedReviewers.Contains(login, StringComparer.OrdinalIgnoreCase);
            reviewerStates.TryGetValue(login, out var state);

            var statusLabel = isPending
                ? "⏳ Oczekuje na review"
                : state?.ToUpperInvariant() switch
                {
                    "APPROVED" => "✅ Zatwierdzone",
                    "CHANGES_REQUESTED" => "🔴 Wymaga zmian",
                    "COMMENTED" => "💬 Skomentowane",
                    "DISMISSED" => "⚪ Odrzucone",
                    _ => "⏳ Oczekuje",
                };

            var display = userMap.TryGetValue(login, out var id) ? $"<@{id}> (`{login}`)" : $"`{login}`";

            sb.AppendLine($"• {display} — {statusLabel}");
        }

        return PrStateEvaluator.Truncate(sb.ToString(), 1000);
    }

    private static Color GetStatusColor(string badge) =>
        badge switch
        {
            "Merged" => new Color(0xA855F7),
            "Closed" => new Color(0x64748B),
            "Approved" => new Color(0x22C55E),
            "Changes Requested" => new Color(0xEF4444),
            "Draft" => new Color(0x94A3B8),
            "Awaiting Review" => new Color(0xF59E0B),
            _ => new Color(0x3B82F6),
        };
}
