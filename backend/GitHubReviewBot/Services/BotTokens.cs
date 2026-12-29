using GitHubReviewBot.Data.Entities;
using GitHubReviewBot.Options;
using Microsoft.Extensions.Options;

namespace GitHubReviewBot.Services;

/// <summary>
/// Effective GitHub / Discord tokens. A token saved in the panel (database) wins over .env;
/// singleton so a change applies to the next request without a restart.
/// </summary>
public sealed class BotTokens(IOptions<BotEnvOptions> env)
{
    private string? _gitHubFromDb;
    private string? _discordFromDb;

    public string? GitHub => NullIfBlank(_gitHubFromDb) ?? NullIfBlank(env.Value.GitHubToken);
    public string? Discord => NullIfBlank(_discordFromDb) ?? NullIfBlank(env.Value.DiscordBotToken);

    /// <summary>"db", "env" or null when the token is missing.</summary>
    public string? GitHubSource => Source(_gitHubFromDb, env.Value.GitHubToken);
    public string? DiscordSource => Source(_discordFromDb, env.Value.DiscordBotToken);

    public void Apply(BotSettings settings)
    {
        _gitHubFromDb = settings.GitHubToken;
        _discordFromDb = settings.DiscordBotToken;
    }

    private static string? Source(string? fromDb, string? fromEnv) =>
        NullIfBlank(fromDb) is not null ? "db"
        : NullIfBlank(fromEnv) is not null ? "env"
        : null;

    private static string? NullIfBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
