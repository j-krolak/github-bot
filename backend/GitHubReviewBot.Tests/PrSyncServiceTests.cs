using GitHubReviewBot.Data;
using GitHubReviewBot.Data.Entities;
using GitHubReviewBot.Services;
using GitHubReviewBot.Services.Models;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace GitHubReviewBot.Tests;

public sealed class PrSyncServiceTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private readonly SqliteConnection _connection;
    private readonly AppDbContext _db;

    public PrSyncServiceTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options;

        _db = new AppDbContext(options);
        _db.Database.EnsureCreated();
        _db.Settings.Add(new BotSettings { Id = 1 });
        _db.SaveChanges();
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    [Fact]
    public async Task InitialSync_PostsPrAndPingsMappedReviewers_WithoutSpammingOldComments()
    {
        var repo = SeedRepo(ignoreDrafts: true);
        SeedUser("alice", 1001);
        SeedUser("bob", 1002);

        var github = new FakeGitHubClient
        {
            OpenPrs =
            [
                new GitHubPrSummary(
                    42,
                    "Add SQLite support",
                    "https://github.com/acme/app/pull/42",
                    "alice",
                    "feat/sqlite",
                    "main",
                    false,
                    PullRequestStatus.Open,
                    ["bob"],
                    T0
                ),
            ],
            Activities =
            {
                [42] = new GitHubPrActivity(
                    [],
                    [
                        new GitHubPrComment(
                            999,
                            "bob",
                            "Old comment before bot started",
                            "https://github.com/c/999",
                            null,
                            DateTimeOffset.UtcNow.AddHours(-1),
                            false
                        ),
                    ]
                ),
            },
        };

        var discord = new FakeDiscordService();
        var sut = new PrSyncService(_db, github, discord, NullLogger<PrSyncService>.Instance);

        var summary = await sut.SyncAllRepositoriesAsync();

        Assert.Equal(1, summary.PullRequestsPosted);
        Assert.Equal(0, summary.ThreadNotificationsSent);
        Assert.Single(discord.SentMessages);
        Assert.Equal([1002UL], discord.SentMessages[0].Mentions);
        Assert.Empty(discord.CreatedThreads);
        Assert.Empty(discord.ThreadMessages);

        var tracked = await _db.PullRequests.SingleAsync();
        Assert.Equal(42, tracked.PrNumber);
        Assert.Equal(5000UL, tracked.DiscordMessageId);
        Assert.Null(tracked.DiscordThreadId);
    }

    [Fact]
    public async Task NewCommentAndReview_OpensThreadAndPingsAuthor_AndUpdatesMainEmbed()
    {
        var repo = SeedRepo();
        SeedUser("alice", 1001);
        SeedUser("bob", 1002);

        var github = new FakeGitHubClient
        {
            OpenPrs =
            [
                new GitHubPrSummary(
                    7,
                    "Fix auth",
                    "https://github.com/acme/app/pull/7",
                    "alice",
                    "fix/auth",
                    "main",
                    false,
                    PullRequestStatus.Open,
                    ["bob"],
                    T0
                ),
            ],
            Activities = { [7] = new GitHubPrActivity([], []) },
        };

        var discord = new FakeDiscordService();
        var sut = new PrSyncService(_db, github, discord, NullLogger<PrSyncService>.Instance);

        await sut.SyncAllRepositoriesAsync();

        // Bob submits Changes Requested + inline code comment
        github.OpenPrs =
        [
            new GitHubPrSummary(
                7,
                "Fix auth",
                "https://github.com/acme/app/pull/7",
                "alice",
                "fix/auth",
                "main",
                false,
                PullRequestStatus.Open,
                [],
                T0.AddMinutes(1)
            ),
        ];
        github.Activities[7] = new GitHubPrActivity(
            [
                new GitHubPrReview(
                    201,
                    "bob",
                    "CHANGES_REQUESTED",
                    "Please add null check",
                    "https://github.com/r/201",
                    DateTimeOffset.UtcNow
                ),
            ],
            [
                new GitHubPrComment(
                    -301,
                    "bob",
                    "Potential NRE here",
                    "https://github.com/rc/301",
                    "Auth.cs",
                    DateTimeOffset.UtcNow,
                    true
                ),
            ]
        );

        var secondSync = await sut.SyncAllRepositoriesAsync();

        Assert.Equal(1, secondSync.PullRequestsUpdated);
        Assert.Equal(2, secondSync.ThreadNotificationsSent);
        Assert.Single(discord.UpdatedMessages);
        Assert.Single(discord.CreatedThreads);
        Assert.Equal(2, discord.ThreadMessages.Count);
        Assert.All(discord.ThreadMessages, m => Assert.Contains(1001UL, m.Mentions));
        Assert.Contains(
            "Changes Requested",
            PrStateEvaluator.ComputeOverallStatusBadge(
                discord.UpdatedMessages[0].Model.State,
                discord.UpdatedMessages[0].Model.IsDraft,
                discord.UpdatedMessages[0].Model.RequestedReviewers,
                discord.UpdatedMessages[0].Model.ReviewerStates
            )
        );

        // Now Alice replies -> reuses existing thread and pings Bob!
        github.OpenPrs = [github.OpenPrs[0] with { UpdatedAt = T0.AddMinutes(2) }];
        github.Activities[7] = new GitHubPrActivity(
            github.Activities[7].Reviews,
            [
                .. github.Activities[7].Comments,
                new GitHubPrComment(
                    302,
                    "alice",
                    "Fixed in latest commit!",
                    "https://github.com/c/302",
                    null,
                    DateTimeOffset.UtcNow.AddMinutes(1),
                    false
                ),
            ]
        );

        await sut.SyncAllRepositoriesAsync();

        Assert.Single(discord.CreatedThreads); // Thread reused, not recreated
        Assert.Equal(3, discord.ThreadMessages.Count);
        Assert.Contains(1002UL, discord.ThreadMessages[2].Mentions);
    }

    [Fact]
    public async Task PrMerged_UpdatesEmbedToMergedAndPostsClosingNoteInExistingThread()
    {
        var repo = SeedRepo();
        SeedUser("alice", 1001);
        SeedUser("bob", 1002);

        var github = new FakeGitHubClient
        {
            OpenPrs =
            [
                new GitHubPrSummary(
                    11,
                    "Deploy script",
                    "https://github.com/acme/app/pull/11",
                    "alice",
                    "feat/deploy",
                    "main",
                    false,
                    PullRequestStatus.Open,
                    ["bob"],
                    T0
                ),
            ],
            Activities = { [11] = new GitHubPrActivity([], []) },
        };

        var discord = new FakeDiscordService();
        var sut = new PrSyncService(_db, github, discord, NullLogger<PrSyncService>.Instance);

        await sut.SyncAllRepositoriesAsync();

        // Bob approves -> opens thread
        github.OpenPrs =
        [
            new GitHubPrSummary(
                11,
                "Deploy script",
                "https://github.com/acme/app/pull/11",
                "alice",
                "feat/deploy",
                "main",
                false,
                PullRequestStatus.Open,
                [],
                T0.AddMinutes(1)
            ),
        ];
        github.Activities[11] = new GitHubPrActivity(
            [new GitHubPrReview(501, "bob", "APPROVED", "LGTM!", "https://github.com/r/501", DateTimeOffset.UtcNow)],
            []
        );
        await sut.SyncAllRepositoriesAsync();

        // PR disappears from Open list and GitHub detail reports Merged
        github.OpenPrs = [];
        github.Details[11] = new GitHubPrSummary(
            11,
            "Deploy script",
            "https://github.com/acme/app/pull/11",
            "alice",
            "feat/deploy",
            "main",
            false,
            PullRequestStatus.Merged,
            [],
            T0.AddMinutes(2)
        );

        await sut.SyncAllRepositoriesAsync();

        var tracked = await _db.PullRequests.SingleAsync();
        Assert.Equal(PullRequestStatus.Merged, tracked.State);
        Assert.Equal(PullRequestStatus.Merged, discord.UpdatedMessages.Last().Model.State);
        Assert.Contains("zmergowany", discord.ThreadMessages.Last().Content, StringComparison.OrdinalIgnoreCase);
        Assert.Equal([tracked.DiscordThreadId!.Value], discord.ArchivedThreads);
    }

    [Fact]
    public async Task ThreadName_FollowsReviewStatus_AndRetriesWhenRateLimited()
    {
        SeedRepo();
        var pr = new GitHubPrSummary(
            12,
            "Status",
            "https://github.com/acme/app/pull/12",
            "alice",
            "status",
            "main",
            false,
            PullRequestStatus.Open,
            ["bob"],
            T0
        );
        var github = new FakeGitHubClient { OpenPrs = [pr] };
        var discord = new FakeDiscordService();
        var sut = new PrSyncService(_db, github, discord, NullLogger<PrSyncService>.Instance);
        await sut.SyncAllRepositoriesAsync();

        // A comment opens the thread while the review is still pending
        github.OpenPrs = [pr with { UpdatedAt = T0.AddMinutes(1) }];
        github.Activities[12] = new GitHubPrActivity(
            [],
            [new GitHubPrComment(1, "bob", "Looking", "", null, T0, false)]
        );
        await sut.SyncAllRepositoriesAsync();
        Assert.Equal("👀 PR #12: Status", Assert.Single(discord.CreatedThreads).Name);
        Assert.Empty(discord.RenamedThreads);

        // Approved, but Discord rate limits the rename
        discord.RenameRateLimited = true;
        github.OpenPrs = [pr with { RequestedReviewers = [], UpdatedAt = T0.AddMinutes(2) }];
        github.Activities[12] = new GitHubPrActivity(
            [new GitHubPrReview(2, "bob", "APPROVED", "", "", T0)],
            github.Activities[12].Comments
        );
        await sut.SyncAllRepositoriesAsync();
        Assert.Empty(discord.RenamedThreads);
        var messages = discord.ThreadMessages.Count;

        // PR unchanged on GitHub: the rename is retried once, without repeating messages
        discord.RenameRateLimited = false;
        await sut.SyncAllRepositoriesAsync();
        await sut.SyncAllRepositoriesAsync();
        Assert.Equal("✅ PR #12: Status", Assert.Single(discord.RenamedThreads).Name);
        Assert.Equal(messages, discord.ThreadMessages.Count);
    }

    [Fact]
    public async Task DraftPr_IsIgnoredUntilReady_WhenIgnoreDraftsEnabled()
    {
        SeedRepo(ignoreDrafts: true);
        SeedUser("bob", 1002);

        var github = new FakeGitHubClient
        {
            OpenPrs =
            [
                new GitHubPrSummary(
                    99,
                    "WIP feature",
                    "https://github.com/acme/app/pull/99",
                    "alice",
                    "wip",
                    "main",
                    true,
                    PullRequestStatus.Open,
                    ["bob"],
                    T0
                ),
            ],
            Activities = { [99] = new GitHubPrActivity([], []) },
        };

        var discord = new FakeDiscordService();
        var sut = new PrSyncService(_db, github, discord, NullLogger<PrSyncService>.Instance);

        await sut.SyncAllRepositoriesAsync();
        Assert.Empty(discord.SentMessages);

        // Ready for review!
        github.OpenPrs =
        [
            new GitHubPrSummary(
                99,
                "WIP feature",
                "https://github.com/acme/app/pull/99",
                "alice",
                "wip",
                "main",
                false,
                PullRequestStatus.Open,
                ["bob"],
                T0.AddMinutes(1)
            ),
        ];

        await sut.SyncAllRepositoriesAsync();
        Assert.Single(discord.SentMessages);
    }

    [Fact]
    public async Task UnchangedPr_SkipsActivityCalls_UntilGitHubUpdatedAtChanges()
    {
        SeedRepo();

        var github = new FakeGitHubClient
        {
            OpenPrs =
            [
                new GitHubPrSummary(
                    5,
                    "Refactor",
                    "https://github.com/acme/app/pull/5",
                    "alice",
                    "refactor",
                    "main",
                    false,
                    PullRequestStatus.Open,
                    [],
                    T0
                ),
            ],
        };

        var discord = new FakeDiscordService();
        var sut = new PrSyncService(_db, github, discord, NullLogger<PrSyncService>.Instance);

        await sut.SyncAllRepositoriesAsync();
        await sut.SyncAllRepositoriesAsync();
        Assert.Equal(1, github.ActivityCalls);

        // A new review lands -> GitHub bumps updated_at
        github.OpenPrs = [github.OpenPrs[0] with { UpdatedAt = T0.AddMinutes(1) }];
        github.Activities[5] = new GitHubPrActivity(
            [new GitHubPrReview(601, "bob", "APPROVED", "LGTM", "https://github.com/r/601", DateTimeOffset.UtcNow)],
            []
        );

        await sut.SyncAllRepositoriesAsync();
        Assert.Equal(2, github.ActivityCalls);
        Assert.Single(discord.ThreadMessages);
    }

    [Fact]
    public async Task ConcurrentSyncs_PostNewPrOnlyOnce()
    {
        var repo = SeedRepo();

        var github = new FakeGitHubClient
        {
            Delay = TimeSpan.FromMilliseconds(50),
            OpenPrs =
            [
                new GitHubPrSummary(
                    8,
                    "Race",
                    "https://github.com/acme/app/pull/8",
                    "alice",
                    "race",
                    "main",
                    false,
                    PullRequestStatus.Open,
                    [],
                    T0
                ),
            ],
        };

        var discord = new FakeDiscordService();
        using var otherScopeDb = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options
        );
        var background = new PrSyncService(_db, github, discord, NullLogger<PrSyncService>.Instance);
        var manual = new PrSyncService(otherScopeDb, github, discord, NullLogger<PrSyncService>.Instance);

        // Background cycle and a manual per-repo sync overlap
        await Task.WhenAll(background.SyncAllRepositoriesAsync(), manual.SyncSingleRepositoryAsync(repo.Id));

        Assert.Single(discord.SentMessages);
        Assert.Single(_db.PullRequests);
    }

    private MonitoredRepository SeedRepo(bool ignoreDrafts = true)
    {
        var repo = new MonitoredRepository
        {
            Owner = "acme",
            Name = "app",
            DiscordChannelId = 90001,
            IsEnabled = true,
            IgnoreDrafts = ignoreDrafts,
        };
        _db.Repositories.Add(repo);
        _db.SaveChanges();
        return repo;
    }

    private void SeedUser(string login, ulong discordId)
    {
        _db.UserMappings.Add(new UserMapping { GitHubUsername = login, DiscordUserId = discordId });
        _db.SaveChanges();
    }

    private sealed class FakeGitHubClient : IGitHubPrClient
    {
        public List<GitHubPrSummary> OpenPrs { get; set; } = [];
        public Dictionary<int, GitHubPrSummary> Details { get; } = [];
        public Dictionary<int, GitHubPrActivity> Activities { get; } = [];
        public int ActivityCalls { get; private set; }
        public TimeSpan Delay { get; set; }

        public async Task<IReadOnlyList<GitHubPrSummary>> GetOpenPullRequestsAsync(
            string owner,
            string repo,
            string? tokenOverride,
            CancellationToken ct = default
        )
        {
            await Task.Delay(Delay, ct);
            return OpenPrs;
        }

        public Task<GitHubPrSummary?> GetPullRequestDetailAsync(
            string owner,
            string repo,
            int prNumber,
            string? tokenOverride,
            CancellationToken ct = default
        )
        {
            Details.TryGetValue(prNumber, out var detail);
            return Task.FromResult(detail);
        }

        public Task<GitHubPrActivity> GetPullRequestActivityAsync(
            string owner,
            string repo,
            int prNumber,
            string? tokenOverride,
            CancellationToken ct = default
        )
        {
            ActivityCalls++;
            if (Activities.TryGetValue(prNumber, out var activity))
            {
                return Task.FromResult(activity);
            }

            return Task.FromResult(new GitHubPrActivity([], []));
        }

        public Task<IReadOnlyList<string>> GetAssigneesAsync(
            string owner,
            string repo,
            string? tokenOverride,
            CancellationToken ct = default
        ) => Task.FromResult<IReadOnlyList<string>>([]);

        public Task<(bool Success, string Message)> ValidateTokenAsync(string token, CancellationToken ct = default) =>
            Task.FromResult((true, "ok"));

        public Task<RepoTestResult> TestRepositoryAccessAsync(
            string owner,
            string repo,
            string? tokenOverride,
            CancellationToken ct = default
        ) => Task.FromResult(new RepoTestResult(true, "ok", "main", OpenPrs.Count));
    }

    private sealed class FakeDiscordService : IDiscordNotificationService
    {
        private ulong _nextMsgId = 5000;
        private ulong _nextThreadId = 8000;

        public bool IsConfigured => true;
        public List<(ulong ChannelId, DiscordPrEmbedModel Model, ulong[] Mentions)> SentMessages { get; } = [];
        public List<(ulong ChannelId, ulong MessageId, DiscordPrEmbedModel Model)> UpdatedMessages { get; } = [];
        public List<(ulong ChannelId, ulong MessageId, string Name, ulong ThreadId)> CreatedThreads { get; } = [];
        public List<(ulong ThreadId, string Content, ulong[] Mentions)> ThreadMessages { get; } = [];

        public Task<ulong> SendPullRequestMessageAsync(
            ulong channelId,
            DiscordPrEmbedModel model,
            IReadOnlyCollection<ulong> mentionUserIds,
            CancellationToken ct = default
        )
        {
            var id = _nextMsgId++;
            SentMessages.Add((channelId, model, mentionUserIds.ToArray()));
            return Task.FromResult(id);
        }

        public Task UpdatePullRequestMessageAsync(
            ulong channelId,
            ulong messageId,
            DiscordPrEmbedModel model,
            CancellationToken ct = default
        )
        {
            UpdatedMessages.Add((channelId, messageId, model));
            return Task.CompletedTask;
        }

        public Task<ulong> EnsureThreadAsync(
            ulong channelId,
            ulong messageId,
            ulong? existingThreadId,
            string threadName,
            CancellationToken ct = default
        )
        {
            if (existingThreadId.HasValue)
            {
                return Task.FromResult(existingThreadId.Value);
            }

            var id = _nextThreadId++;
            CreatedThreads.Add((channelId, messageId, threadName, id));
            return Task.FromResult(id);
        }

        public Task SendThreadMessageAsync(
            ulong threadId,
            string content,
            IReadOnlyCollection<ulong> mentionUserIds,
            CancellationToken ct = default
        )
        {
            ThreadMessages.Add((threadId, content, mentionUserIds.ToArray()));
            return Task.CompletedTask;
        }

        public List<(ulong ThreadId, string Name)> RenamedThreads { get; } = [];
        public bool RenameRateLimited { get; set; }

        public Task<bool> RenameThreadAsync(ulong threadId, string threadName, CancellationToken ct = default)
        {
            if (RenameRateLimited)
            {
                return Task.FromResult(false);
            }

            RenamedThreads.Add((threadId, threadName));
            return Task.FromResult(true);
        }

        public List<ulong> ArchivedThreads { get; } = [];

        public Task ArchiveThreadAsync(ulong threadId, CancellationToken ct = default)
        {
            ArchivedThreads.Add(threadId);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<DiscordMember>> GetGuildMembersAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<DiscordMember>>([]);

        public Task<(bool Success, string Message)> ValidateTokenAsync(string token, CancellationToken ct = default) =>
            Task.FromResult((true, "ok"));

        public Task<(bool Success, string Message)> TestChannelAsync(
            ulong channelId,
            bool sendTestMessage,
            CancellationToken ct = default
        ) => Task.FromResult((true, "ok"));
    }
}
