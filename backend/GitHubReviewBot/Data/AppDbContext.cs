using GitHubReviewBot.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace GitHubReviewBot.Data;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<MonitoredRepository> Repositories => Set<MonitoredRepository>();
    public DbSet<UserMapping> UserMappings => Set<UserMapping>();
    public DbSet<TrackedPullRequest> PullRequests => Set<TrackedPullRequest>();
    public DbSet<BotSettings> Settings => Set<BotSettings>();
    public DbSet<SyncLog> SyncLogs => Set<SyncLog>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<MonitoredRepository>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Owner).HasMaxLength(100).IsRequired();
            entity.Property(e => e.Name).HasMaxLength(150).IsRequired();
            entity.HasIndex(e => new { e.Owner, e.Name }).IsUnique();
            entity
                .HasMany(e => e.PullRequests)
                .WithOne(p => p.Repository)
                .HasForeignKey(p => p.RepositoryId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<UserMapping>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.GitHubUsername).HasMaxLength(100).IsRequired();
            entity.Property(e => e.DisplayName).HasMaxLength(120);
            entity.HasIndex(e => e.GitHubUsername).IsUnique();
        });

        modelBuilder.Entity<TrackedPullRequest>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Title).HasMaxLength(500).IsRequired();
            entity.Property(e => e.HtmlUrl).HasMaxLength(500).IsRequired();
            entity.Property(e => e.AuthorLogin).HasMaxLength(100).IsRequired();
            entity.Property(e => e.HeadBranch).HasMaxLength(250);
            entity.Property(e => e.BaseBranch).HasMaxLength(250);
            entity.HasIndex(e => new { e.RepositoryId, e.PrNumber }).IsUnique();
            entity.HasIndex(e => e.State);
        });

        modelBuilder.Entity<BotSettings>(entity =>
        {
            entity.HasKey(e => e.Id);
        });

        modelBuilder.Entity<SyncLog>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Level).HasMaxLength(20).IsRequired();
            entity.Property(e => e.RepositoryFullName).HasMaxLength(260);
            entity.HasIndex(e => e.Timestamp);
        });
    }
}
