using GitHubReviewBot.Data.Entities;
using GitHubReviewBot.Options;
using GitHubReviewBot.Services;
using Xunit;

namespace GitHubReviewBot.Tests;

public sealed class BotTokensTests
{
    [Fact]
    public void PanelTokenWinsOverEnv_AndBlankFallsBackToEnv()
    {
        var tokens = new BotTokens(
            Microsoft.Extensions.Options.Options.Create(
                new BotEnvOptions { GitHubToken = "env-gh", DiscordBotToken = "" }
            )
        );

        Assert.Equal("env-gh", tokens.GitHub);
        Assert.Equal("env", tokens.GitHubSource);
        Assert.Null(tokens.Discord);
        Assert.Null(tokens.DiscordSource);

        tokens.Apply(new BotSettings { GitHubToken = " db-gh ", DiscordBotToken = "db-dc" });
        Assert.Equal("db-gh", tokens.GitHub);
        Assert.Equal("db", tokens.GitHubSource);
        Assert.Equal("db-dc", tokens.Discord);

        tokens.Apply(new BotSettings { GitHubToken = "   ", DiscordBotToken = null });
        Assert.Equal("env-gh", tokens.GitHub);
        Assert.Null(tokens.Discord);
    }
}
