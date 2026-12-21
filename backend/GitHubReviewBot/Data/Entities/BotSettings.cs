namespace GitHubReviewBot.Data.Entities;

public sealed class BotSettings
{
    public int Id { get; set; } = 1;
    public int PollIntervalSeconds { get; set; } = 60;
    public bool OpenThreadOnComments { get; set; } = true;
    public bool OpenThreadOnReviews { get; set; } = true;
    public bool NotifyNewReviewersInThread { get; set; } = true;
    public string? UserPreferencesJson { get; set; }
    public string? AdminPasswordHash { get; set; }
    public string? GitHubToken { get; set; }
    public string? DiscordBotToken { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}
