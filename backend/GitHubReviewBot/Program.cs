using GitHubReviewBot.Data;
using GitHubReviewBot.Data.Entities;
using GitHubReviewBot.Endpoints;
using GitHubReviewBot.Options;
using GitHubReviewBot.Services;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;

DotEnvLoader.LoadIfPresent();

var builder = WebApplication.CreateBuilder(args);

// Bind configuration from appsettings.json + standard Docker-friendly environment variables
var botOptions = new BotEnvOptions();
builder.Configuration.GetSection(BotEnvOptions.SectionName).Bind(botOptions);

botOptions.AdminUsername = Environment.GetEnvironmentVariable("ADMIN_USERNAME") ?? botOptions.AdminUsername;
botOptions.AdminPassword = Environment.GetEnvironmentVariable("ADMIN_PASSWORD") ?? botOptions.AdminPassword;
botOptions.GitHubToken = Environment.GetEnvironmentVariable("GITHUB_TOKEN") ?? botOptions.GitHubToken;
botOptions.DiscordBotToken = Environment.GetEnvironmentVariable("DISCORD_BOT_TOKEN") ?? botOptions.DiscordBotToken;
botOptions.DatabasePath = Environment.GetEnvironmentVariable("DATABASE_PATH") ?? botOptions.DatabasePath;

if (int.TryParse(Environment.GetEnvironmentVariable("POLL_INTERVAL_SECONDS"), out var envPoll) && envPoll >= 15)
{
    botOptions.DefaultPollIntervalSeconds = envPoll;
}

builder.Services.Configure<BotEnvOptions>(opt =>
{
    opt.AdminUsername = botOptions.AdminUsername;
    opt.AdminPassword = botOptions.AdminPassword;
    opt.GitHubToken = botOptions.GitHubToken;
    opt.DiscordBotToken = botOptions.DiscordBotToken;
    opt.DatabasePath = botOptions.DatabasePath;
    opt.DefaultPollIntervalSeconds = botOptions.DefaultPollIntervalSeconds;
});

// Ensure SQLite parent directory exists
var dbFullPath = Path.GetFullPath(botOptions.DatabasePath);
var dbDir = Path.GetDirectoryName(dbFullPath);
if (!string.IsNullOrWhiteSpace(dbDir))
{
    Directory.CreateDirectory(dbDir);
}

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlite($"Data Source={dbFullPath};Cache=Shared;Default Timeout=5")
);

// Application services
builder.Services.AddSingleton<BotTokens>();
builder.Services.AddSingleton<SyncCoordinator>();
builder.Services.AddSingleton<IGitHubPrClient, OctokitGitHubPrClient>();
builder.Services.AddSingleton<IDiscordNotificationService, NetCordNotificationService>();
builder.Services.AddScoped<PrSyncService>();
builder.Services.AddHostedService<PrMonitorBackgroundService>();

// Cookie session authentication for @eappflow/ui-shell (mode: "session")
builder
    .Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = "gh_review_bot_session";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        options.SlidingExpiration = true;
        options.ExpireTimeSpan = TimeSpan.FromDays(14);
        options.Events.OnRedirectToLogin = ctx =>
        {
            ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        };
        options.Events.OnRedirectToAccessDenied = ctx =>
        {
            ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        };
    });

builder.Services.AddAuthorization();

var app = builder.Build();

// Initialize SQLite database with WAL mode and default BotSettings row
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await db.Database.EnsureCreatedAsync();
    await db.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL; PRAGMA busy_timeout=5000;");

    // EnsureCreated doesn't add columns to an existing database
    async Task AddColumnIfMissing(string table, string column)
    {
        var exists =
            await db
                .Database.SqlQuery<int>(
                    $"SELECT COUNT(*) AS Value FROM pragma_table_info({table}) WHERE name = {column}"
                )
                .SingleAsync() > 0;
        if (!exists)
        {
            // DDL can't take parameters; table/column are hardcoded below
            var ddl = $"ALTER TABLE \"{table}\" ADD COLUMN \"{column}\" TEXT NULL;";
            await db.Database.ExecuteSqlRawAsync(ddl);
        }
    }

    await AddColumnIfMissing("Settings", "AdminPasswordHash");
    await AddColumnIfMissing("PullRequests", "GitHubUpdatedAt");
    await AddColumnIfMissing("PullRequests", "DiscordThreadName");
    await AddColumnIfMissing("Settings", "GitHubToken");
    await AddColumnIfMissing("Settings", "DiscordBotToken");

    if (!await db.Settings.AnyAsync(s => s.Id == 1))
    {
        db.Settings.Add(
            new BotSettings
            {
                Id = 1,
                PollIntervalSeconds = Math.Clamp(botOptions.DefaultPollIntervalSeconds, 15, 3600),
                OpenThreadOnComments = true,
                OpenThreadOnReviews = true,
                NotifyNewReviewersInThread = true,
                UpdatedAt = DateTimeOffset.UtcNow,
            }
        );
        await db.SaveChangesAsync();
    }

    app.Services.GetRequiredService<BotTokens>().Apply(await db.Settings.AsNoTracking().FirstAsync(s => s.Id == 1));
}

app.UseDefaultFiles();
app.UseStaticFiles();

app.UseAuthentication();
app.UseAuthorization();

app.MapAuthEndpoints();
app.MapRepositoryEndpoints();
app.MapUserMappingEndpoints();
app.MapPullRequestEndpoints();
app.MapSystemEndpoints();

// SPA fallback for Vue Router history mode (only for non-API routes)
app.MapFallbackToFile("index.html");

app.Run();
