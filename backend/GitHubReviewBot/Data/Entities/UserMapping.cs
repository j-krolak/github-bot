namespace GitHubReviewBot.Data.Entities;

public sealed class UserMapping
{
    public int Id { get; set; }
    public required string GitHubUsername { get; set; }
    public ulong DiscordUserId { get; set; }
    public string? DisplayName { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
