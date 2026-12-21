namespace GitHubReviewBot.Data.Entities;

public sealed class SyncLog
{
    public int Id { get; set; }
    public DateTimeOffset Timestamp { get; set; } = DateTimeOffset.UtcNow;
    public required string Level { get; set; }
    public string? RepositoryFullName { get; set; }
    public required string Message { get; set; }
}
