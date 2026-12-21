using GitHubReviewBot.Data.Entities;

namespace GitHubReviewBot.Services.Models;

public sealed record GitHubPrSummary(
    int Number,
    string Title,
    string HtmlUrl,
    string AuthorLogin,
    string HeadBranch,
    string BaseBranch,
    bool IsDraft,
    PullRequestStatus State,
    IReadOnlyList<string> RequestedReviewers,
    DateTimeOffset UpdatedAt
);

public sealed record GitHubPrReview(
    long Id,
    string AuthorLogin,
    string State,
    string? Body,
    string HtmlUrl,
    DateTimeOffset SubmittedAt
);

public sealed record GitHubPrComment(
    long Id,
    string AuthorLogin,
    string Body,
    string HtmlUrl,
    string? FilePath,
    DateTimeOffset CreatedAt,
    bool IsCodeReviewComment
);

public sealed record GitHubPrActivity(
    IReadOnlyList<GitHubPrReview> Reviews,
    IReadOnlyList<GitHubPrComment> Comments
);

public sealed record DiscordPrEmbedModel(
    string RepositoryFullName,
    int PrNumber,
    string Title,
    string HtmlUrl,
    string AuthorLogin,
    string AuthorDisplay,
    string HeadBranch,
    string BaseBranch,
    bool IsDraft,
    PullRequestStatus State,
    IReadOnlyList<string> RequestedReviewers,
    IReadOnlyDictionary<string, string> ReviewerStates,
    IReadOnlyDictionary<string, ulong> UserMap
);

// Id as string: Discord snowflakes don't fit in a JS number
public sealed record DiscordMember(
    string Id,
    string Username,
    string DisplayName,
    string GuildName,
    string AvatarUrl
);

public sealed record RepoTestResult(
    bool Success,
    string Message,
    string? DefaultBranch = null,
    int? OpenPullRequestCount = null
);

public sealed record SyncSummary(
    int RepositoriesChecked,
    int PullRequestsPosted,
    int PullRequestsUpdated,
    int ThreadNotificationsSent,
    int Errors
);
