using GitHubReviewBot.Services.Models;

namespace GitHubReviewBot.Services;

public interface IDiscordNotificationService
{
    bool IsConfigured { get; }

    Task<ulong> SendPullRequestMessageAsync(
        ulong channelId,
        DiscordPrEmbedModel model,
        IReadOnlyCollection<ulong> mentionUserIds,
        CancellationToken ct = default);

    Task UpdatePullRequestMessageAsync(
        ulong channelId,
        ulong messageId,
        DiscordPrEmbedModel model,
        CancellationToken ct = default);

    Task<ulong> EnsureThreadAsync(
        ulong channelId,
        ulong messageId,
        ulong? existingThreadId,
        string threadName,
        CancellationToken ct = default);

    Task SendThreadMessageAsync(
        ulong threadId,
        string content,
        IReadOnlyCollection<ulong> mentionUserIds,
        CancellationToken ct = default);

    Task ArchiveThreadAsync(ulong threadId, CancellationToken ct = default);

    Task<IReadOnlyList<DiscordMember>> GetGuildMembersAsync(CancellationToken ct = default);

    Task<(bool Success, string Message)> ValidateTokenAsync(string token, CancellationToken ct = default);

    Task<(bool Success, string Message)> TestChannelAsync(
        ulong channelId,
        bool sendTestMessage,
        CancellationToken ct = default);
}
