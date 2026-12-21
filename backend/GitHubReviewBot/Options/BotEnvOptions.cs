namespace GitHubReviewBot.Options;

public sealed class BotEnvOptions
{
    public const string SectionName = "Bot";

    public string AdminUsername { get; set; } = "admin";
    public string AdminPassword { get; set; } = "admin";
    public string? GitHubToken { get; set; }
    public string? DiscordBotToken { get; set; }
    public string DatabasePath { get; set; } = "data/github-bot.db";
    public int DefaultPollIntervalSeconds { get; set; } = 60;
}
