using GitHubReviewBot.Services.Models;

namespace GitHubReviewBot.Services;

public interface IGitHubPrClient
{
    Task<IReadOnlyList<GitHubPrSummary>> GetOpenPullRequestsAsync(
        string owner,
        string repo,
        string? tokenOverride,
        CancellationToken ct = default
    );

    Task<GitHubPrSummary?> GetPullRequestDetailAsync(
        string owner,
        string repo,
        int prNumber,
        string? tokenOverride,
        CancellationToken ct = default
    );

    Task<GitHubPrActivity> GetPullRequestActivityAsync(
        string owner,
        string repo,
        int prNumber,
        string? tokenOverride,
        CancellationToken ct = default
    );

    Task<IReadOnlyList<string>> GetAssigneesAsync(
        string owner,
        string repo,
        string? tokenOverride,
        CancellationToken ct = default
    );

    Task<(bool Success, string Message)> ValidateTokenAsync(string token, CancellationToken ct = default);

    Task<RepoTestResult> TestRepositoryAccessAsync(
        string owner,
        string repo,
        string? tokenOverride,
        CancellationToken ct = default
    );
}
