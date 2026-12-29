using GitHubReviewBot.Data.Entities;
using GitHubReviewBot.Services.Models;
using Octokit;

namespace GitHubReviewBot.Services;

public sealed class OctokitGitHubPrClient(BotTokens tokens) : IGitHubPrClient
{
    private GitHubClient CreateClient(string? tokenOverride)
    {
        var client = new GitHubClient(new ProductHeaderValue("GitHubReviewBot", "1.0.0"));
        var token = !string.IsNullOrWhiteSpace(tokenOverride) ? tokenOverride.Trim() : tokens.GitHub;

        if (!string.IsNullOrWhiteSpace(token))
        {
            client.Credentials = new Credentials(token);
        }

        return client;
    }

    public async Task<IReadOnlyList<GitHubPrSummary>> GetOpenPullRequestsAsync(
        string owner,
        string repo,
        string? tokenOverride,
        CancellationToken ct = default
    )
    {
        ct.ThrowIfCancellationRequested();
        var client = CreateClient(tokenOverride);

        var request = new PullRequestRequest
        {
            State = ItemStateFilter.Open,
            SortProperty = PullRequestSort.Updated,
            SortDirection = SortDirection.Descending,
        };

        var prs = await client.PullRequest.GetAllForRepository(owner, repo, request);
        return prs.Select(MapPullRequest).ToList();
    }

    public async Task<GitHubPrSummary?> GetPullRequestDetailAsync(
        string owner,
        string repo,
        int prNumber,
        string? tokenOverride,
        CancellationToken ct = default
    )
    {
        ct.ThrowIfCancellationRequested();
        var client = CreateClient(tokenOverride);

        try
        {
            var pr = await client.PullRequest.Get(owner, repo, prNumber);
            return MapPullRequest(pr);
        }
        catch (NotFoundException)
        {
            return null;
        }
    }

    public async Task<GitHubPrActivity> GetPullRequestActivityAsync(
        string owner,
        string repo,
        int prNumber,
        string? tokenOverride,
        CancellationToken ct = default
    )
    {
        ct.ThrowIfCancellationRequested();
        var client = CreateClient(tokenOverride);

        var reviewsTask = client.PullRequest.Review.GetAll(owner, repo, prNumber);
        var issueCommentsTask = client.Issue.Comment.GetAllForIssue(owner, repo, prNumber);
        var reviewCommentsTask = client.PullRequest.ReviewComment.GetAll(owner, repo, prNumber);

        await Task.WhenAll(reviewsTask, issueCommentsTask, reviewCommentsTask);

        var reviews = reviewsTask
            .Result.Where(r => r.User is not null)
            .Select(r => new GitHubPrReview(
                r.Id,
                r.User.Login,
                r.State.StringValue ?? r.State.Value.ToString().ToUpperInvariant(),
                r.Body,
                r.HtmlUrl ?? string.Empty,
                r.SubmittedAt
            ))
            .ToList();

        var comments = new List<GitHubPrComment>();

        foreach (var comment in issueCommentsTask.Result)
        {
            if (comment.User is null)
            {
                continue;
            }

            comments.Add(
                new GitHubPrComment(
                    comment.Id,
                    comment.User.Login,
                    comment.Body ?? string.Empty,
                    comment.HtmlUrl ?? string.Empty,
                    null,
                    comment.CreatedAt,
                    false
                )
            );
        }

        foreach (var comment in reviewCommentsTask.Result)
        {
            if (comment.User is null)
            {
                continue;
            }

            // Offset review comment IDs into a distinct namespace if needed, though GitHub IDs are unique per type.
            // Use negative sign for PR review comments to guarantee zero collision with IssueComment IDs.
            comments.Add(
                new GitHubPrComment(
                    -comment.Id,
                    comment.User.Login,
                    comment.Body ?? string.Empty,
                    comment.HtmlUrl ?? string.Empty,
                    comment.Path,
                    comment.CreatedAt,
                    true
                )
            );
        }

        return new GitHubPrActivity(reviews, comments);
    }

    public async Task<IReadOnlyList<string>> GetAssigneesAsync(
        string owner,
        string repo,
        string? tokenOverride,
        CancellationToken ct = default
    )
    {
        ct.ThrowIfCancellationRequested();
        var client = CreateClient(tokenOverride);

        var assignees = await client.Issue.Assignee.GetAllForRepository(owner, repo);
        return assignees.Select(u => u.Login).ToList();
    }

    public async Task<(bool Success, string Message)> ValidateTokenAsync(string token, CancellationToken ct = default)
    {
        try
        {
            var user = await CreateClient(token).User.Current();
            return (true, $"GitHub: {user.Login}");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return (false, $"GitHub: {ex.Message}");
        }
    }

    public async Task<RepoTestResult> TestRepositoryAccessAsync(
        string owner,
        string repo,
        string? tokenOverride,
        CancellationToken ct = default
    )
    {
        ct.ThrowIfCancellationRequested();
        var client = CreateClient(tokenOverride);

        try
        {
            var repository = await client.Repository.Get(owner, repo);
            var openPrs = await client.PullRequest.GetAllForRepository(
                owner,
                repo,
                new PullRequestRequest { State = ItemStateFilter.Open },
                new ApiOptions { PageSize = 50, PageCount = 1 }
            );

            return new RepoTestResult(
                true,
                $"Connected to {repository.FullName}.",
                repository.DefaultBranch,
                openPrs.Count
            );
        }
        catch (Exception ex)
        {
            return new RepoTestResult(false, ex.Message);
        }
    }

    private static GitHubPrSummary MapPullRequest(PullRequest pr)
    {
        var status =
            pr.Merged ? PullRequestStatus.Merged
            : pr.State.Value == ItemState.Closed ? PullRequestStatus.Closed
            : PullRequestStatus.Open;

        var requested = pr.RequestedReviewers?.Where(u => !string.IsNullOrWhiteSpace(u.Login))
            .Select(u => u.Login)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList()
            ?? [];

        return new GitHubPrSummary(
            pr.Number,
            pr.Title ?? $"PR #{pr.Number}",
            pr.HtmlUrl ?? string.Empty,
            pr.User?.Login ?? "unknown",
            pr.Head?.Ref ?? string.Empty,
            pr.Base?.Ref ?? string.Empty,
            pr.Draft,
            status,
            requested,
            pr.UpdatedAt
        );
    }
}
