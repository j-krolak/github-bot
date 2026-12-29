using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GitHubReviewBot.Data.Entities;
using GitHubReviewBot.Services.Models;

namespace GitHubReviewBot.Services;

public static class PrStateEvaluator
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static Dictionary<string, string> ComputeReviewerStates(IReadOnlyList<GitHubPrReview> reviews)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var review in reviews.OrderBy(r => r.SubmittedAt).ThenBy(r => r.Id))
        {
            if (string.IsNullOrWhiteSpace(review.AuthorLogin))
            {
                continue;
            }

            var normalized = review.State.ToUpperInvariant();
            if (normalized is "PENDING")
            {
                continue;
            }

            if (normalized is "APPROVED" or "CHANGES_REQUESTED" or "DISMISSED")
            {
                result[review.AuthorLogin] = normalized;
            }
            else if (normalized == "COMMENTED" && !result.ContainsKey(review.AuthorLogin))
            {
                result[review.AuthorLogin] = "COMMENTED";
            }
        }

        return result;
    }

    public static string ComputeOverallStatusBadge(
        PullRequestStatus state,
        bool isDraft,
        IReadOnlyList<string> requestedReviewers,
        IReadOnlyDictionary<string, string> reviewerStates
    )
    {
        if (state == PullRequestStatus.Merged)
        {
            return "Merged";
        }

        if (state == PullRequestStatus.Closed)
        {
            return "Closed";
        }

        if (isDraft)
        {
            return "Draft";
        }

        if (reviewerStates.Values.Any(v => v.Equals("CHANGES_REQUESTED", StringComparison.OrdinalIgnoreCase)))
        {
            return "Changes Requested";
        }

        if (
            reviewerStates.Values.Any(v => v.Equals("APPROVED", StringComparison.OrdinalIgnoreCase))
            && requestedReviewers.Count == 0
        )
        {
            return "Approved";
        }

        if (requestedReviewers.Count > 0)
        {
            return "Awaiting Review";
        }

        return "Open";
    }

    public static string GetStatusEmoji(string badge) =>
        badge switch
        {
            "Merged" => "🟣",
            "Closed" => "⚫",
            "Approved" => "✅",
            "Changes Requested" => "🔴",
            "Draft" => "📝",
            "Awaiting Review" => "👀",
            _ => "🔵",
        };

    public static string ComputeMessageHash(DiscordPrEmbedModel model)
    {
        var payload = new
        {
            model.RepositoryFullName,
            model.PrNumber,
            model.Title,
            model.HtmlUrl,
            model.AuthorLogin,
            model.HeadBranch,
            model.BaseBranch,
            model.IsDraft,
            model.State,
            Requested = model.RequestedReviewers.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToArray(),
            States = model
                .ReviewerStates.OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase)
                .Select(kv => $"{kv.Key}:{kv.Value}")
                .ToArray(),
        };

        var json = JsonSerializer.Serialize(payload, JsonOptions);
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(json));
        return Convert.ToHexString(bytes);
    }

    public static List<string> FindNewReviewers(
        IReadOnlyCollection<string> previousRequested,
        IReadOnlyCollection<string> currentRequested
    )
    {
        var previousSet = new HashSet<string>(previousRequested, StringComparer.OrdinalIgnoreCase);
        return currentRequested
            .Where(r => !previousSet.Contains(r))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static List<GitHubPrReview> FindNewReviews(
        IReadOnlyCollection<long> knownReviewIds,
        IReadOnlyList<GitHubPrReview> currentReviews
    )
    {
        var known = new HashSet<long>(knownReviewIds);
        return currentReviews
            .Where(r => !known.Contains(r.Id))
            .Where(r => !r.State.Equals("PENDING", StringComparison.OrdinalIgnoreCase))
            .OrderBy(r => r.SubmittedAt)
            .ThenBy(r => r.Id)
            .ToList();
    }

    public static List<GitHubPrComment> FindNewComments(
        IReadOnlyCollection<long> knownCommentIds,
        IReadOnlyList<GitHubPrComment> currentComments
    )
    {
        var known = new HashSet<long>(knownCommentIds);
        return currentComments.Where(c => !known.Contains(c.Id)).OrderBy(c => c.CreatedAt).ThenBy(c => c.Id).ToList();
    }

    public static string FormatUserMention(
        string gitHubLogin,
        IReadOnlyDictionary<string, ulong> userMap,
        out ulong? discordUserId
    )
    {
        if (userMap.TryGetValue(gitHubLogin, out var id))
        {
            discordUserId = id;
            return $"<@{id}> (`{gitHubLogin}`)";
        }

        discordUserId = null;
        return $"`{gitHubLogin}`";
    }

    public static string Truncate(string? text, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var cleaned = text.Trim().Replace("\r\n", "\n");
        if (cleaned.Length <= maxLength)
        {
            return cleaned;
        }

        return cleaned[..(maxLength - 1)].TrimEnd() + "…";
    }

    public static T DeserializeOrDefault<T>(string? json, T fallback)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return fallback;
        }

        try
        {
            return JsonSerializer.Deserialize<T>(json, JsonOptions) ?? fallback;
        }
        catch
        {
            return fallback;
        }
    }

    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, JsonOptions);
}
