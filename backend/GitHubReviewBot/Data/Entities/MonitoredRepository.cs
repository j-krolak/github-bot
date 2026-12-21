namespace GitHubReviewBot.Data.Entities;

public sealed class MonitoredRepository
{
    public int Id { get; set; }
    public required string Owner { get; set; }
    public required string Name { get; set; }
    public ulong DiscordChannelId { get; set; }
    public bool IsEnabled { get; set; } = true;
    public bool IgnoreDrafts { get; set; } = true;
    public string? CustomGitHubToken { get; set; }
    public DateTimeOffset? LastPolledAt { get; set; }
    public string? LastError { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public string FullName => $"{Owner}/{Name}";

    public ICollection<TrackedPullRequest> PullRequests { get; set; } = [];
}
