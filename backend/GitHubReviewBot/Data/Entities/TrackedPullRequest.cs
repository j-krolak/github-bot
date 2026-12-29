namespace GitHubReviewBot.Data.Entities;

public enum PullRequestStatus
{
    Open = 0,
    Merged = 1,
    Closed = 2,
}

public sealed class TrackedPullRequest
{
    public int Id { get; set; }
    public int RepositoryId { get; set; }
    public MonitoredRepository Repository { get; set; } = null!;

    public int PrNumber { get; set; }
    public required string Title { get; set; }
    public required string HtmlUrl { get; set; }
    public required string AuthorLogin { get; set; }
    public string HeadBranch { get; set; } = string.Empty;
    public string BaseBranch { get; set; } = string.Empty;
    public bool IsDraft { get; set; }
    public PullRequestStatus State { get; set; } = PullRequestStatus.Open;

    public string RequestedReviewersJson { get; set; } = "[]";
    public string ReviewerStatesJson { get; set; } = "{}";
    public string KnownReviewIdsJson { get; set; } = "[]";
    public string KnownCommentIdsJson { get; set; } = "[]";

    public ulong DiscordChannelId { get; set; }
    public ulong? DiscordMessageId { get; set; }
    public ulong? DiscordThreadId { get; set; }
    public string? DiscordThreadName { get; set; }
    public string? LastMessageHash { get; set; }
    public DateTimeOffset? GitHubUpdatedAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}
