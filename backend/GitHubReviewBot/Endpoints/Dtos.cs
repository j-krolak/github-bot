using GitHubReviewBot.Data.Entities;

namespace GitHubReviewBot.Endpoints;

public sealed record LoginRequest(string Username, string Password);

public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);

public sealed record UserProfileDto(
    string Id,
    string Username,
    string Name,
    string Email,
    string[] Permissions
);

public sealed record RepositoryDto(
    int Id,
    string Owner,
    string Name,
    string FullName,
    string DiscordChannelId,
    bool IsEnabled,
    bool IgnoreDrafts,
    bool HasCustomToken,
    DateTimeOffset? LastPolledAt,
    string? LastError,
    DateTimeOffset CreatedAt,
    int OpenPrCount
);

public sealed record UpsertRepositoryRequest(
    string Owner,
    string Name,
    string DiscordChannelId,
    bool IsEnabled,
    bool IgnoreDrafts,
    string? CustomGitHubToken,
    bool ClearCustomToken = false
);

public sealed record UserMappingDto(
    int Id,
    string GitHubUsername,
    string DiscordUserId,
    string? DisplayName,
    DateTimeOffset CreatedAt
);

public sealed record UpsertUserMappingRequest(
    string GitHubUsername,
    string DiscordUserId,
    string? DisplayName
);

public sealed record TrackedPullRequestDto(
    int Id,
    int RepositoryId,
    string RepositoryFullName,
    int PrNumber,
    string Title,
    string HtmlUrl,
    string AuthorLogin,
    string HeadBranch,
    string BaseBranch,
    bool IsDraft,
    string State,
    string StatusBadge,
    IReadOnlyList<string> RequestedReviewers,
    IReadOnlyDictionary<string, string> ReviewerStates,
    string DiscordChannelId,
    string? DiscordMessageId,
    string? DiscordThreadId,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt
);

public sealed record BotSettingsDto(
    int PollIntervalSeconds,
    bool OpenThreadOnComments,
    bool OpenThreadOnReviews,
    bool NotifyNewReviewersInThread,
    bool HasGitHubToken,
    bool HasDiscordToken,
    string? GitHubTokenSource,
    string? DiscordTokenSource,
    DateTimeOffset UpdatedAt
);

public sealed record UpdateTokenRequest(string? Token);

public sealed record UpdateBotSettingsRequest(
    int PollIntervalSeconds,
    bool OpenThreadOnComments,
    bool OpenThreadOnReviews,
    bool NotifyNewReviewersInThread
);

public sealed record TestDiscordChannelRequest(
    string ChannelId,
    bool SendTestMessage = true
);

public sealed record SyncLogDto(
    int Id,
    DateTimeOffset Timestamp,
    string Level,
    string? RepositoryFullName,
    string Message
);

public sealed record DashboardDto(
    int TotalRepositories,
    int EnabledRepositories,
    int OpenPullRequests,
    int AwaitingReviewCount,
    int MergedPullRequests,
    int UserMappingsCount,
    bool HasGitHubToken,
    bool HasDiscordToken,
    bool IsSyncing,
    DateTimeOffset? LastSyncStartedAt,
    DateTimeOffset? LastSyncCompletedAt,
    string? LastSyncError,
    int PollIntervalSeconds,
    IReadOnlyList<SyncLogDto> RecentLogs
);
