using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SoulChallenge.Domain;

namespace SoulChallenge.Infrastructure;

public sealed class ApplicationUser : IdentityUser<Guid>;

public sealed class RefreshToken
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public Guid SessionId { get; set; }
    public string Hash { get; set; } = "";
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? ConsumedAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
}

public sealed class Store(DbContextOptions<Store> options) : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<Challenge> Challenges => Set<Challenge>();
    public DbSet<ChallengeSession> Sessions => Set<ChallengeSession>();
    public DbSet<ConsentRevision> Consents => Set<ConsentRevision>();
    public DbSet<QuestionnaireTemplate> Templates => Set<QuestionnaireTemplate>();
    public DbSet<Question> Questions => Set<Question>();
    public DbSet<QuestionVersion> Versions => Set<QuestionVersion>();
    public DbSet<ChallengeQuestion> Presented => Set<ChallengeQuestion>();
    public DbSet<QuestionSelectionHistory> SelectionHistory => Set<QuestionSelectionHistory>();
    public DbSet<AnalysisJob> Jobs => Set<AnalysisJob>();
    public DbSet<AnalysisReport> Reports => Set<AnalysisReport>();
    public DbSet<ReportRevision> ReportRevisions => Set<ReportRevision>();
    public DbSet<ResultRevealSession> Reveals => Set<ResultRevealSession>();
    public DbSet<DeletionRequest> Deletions => Set<DeletionRequest>();
    public DbSet<AuditLog> Audit => Set<AuditLog>();
    public DbSet<ApplicationSetting> Settings => Set<ApplicationSetting>();
    public DbSet<AiRequestUsage> AiUsage => Set<AiRequestUsage>();

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) }
    };

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);
        b.Entity<RefreshToken>(e =>
        {
            e.HasIndex(x => x.Hash).IsUnique();
            e.HasIndex(x => x.SessionId);
            e.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<Challenge>(e =>
        {
            e.Property(x => x.Revision).IsConcurrencyToken();
            e.Property(x => x.BankVersion).HasMaxLength(16).HasDefaultValue(BankVersions.V1);
            e.Property(x => x.Language).HasMaxLength(2).HasDefaultValue("en");
            JsonColumn(e.Property(x => x.SelectionPool));
            JsonColumn(e.Property(x => x.PreliminarySummary));
            JsonColumn(e.Property(x => x.PreliminaryAi));
            e.HasIndex(x => x.LiveAiDueAt).HasFilter("\"LiveAiDueAt\" IS NOT NULL");
            e.HasIndex(x => x.Status);
            e.HasIndex(x => x.CreatedAt);
            e.HasIndex(x => x.InvitationHash).IsUnique();
            e.HasOne<QuestionnaireTemplate>().WithMany().HasForeignKey(x => x.TemplateId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<ChallengeSession>(e =>
        {
            e.HasKey(x => x.ChallengeId);
            e.HasIndex(x => x.TokenHash).IsUnique();
            Parent(e, x => x.ChallengeId);
        });
        b.Entity<ConsentRevision>(e => { e.HasIndex(x => new { x.ChallengeId, x.At }); Parent(e, x => x.ChallengeId); });
        b.Entity<Question>(e =>
        {
            e.HasKey(x => x.Code);
            e.Property(x => x.Code).HasMaxLength(48);
            e.Property(x => x.BankVersion).HasMaxLength(16).HasDefaultValue(BankVersions.V1);
            e.HasIndex(x => new { x.BankVersion, x.Active });
        });
        b.Entity<QuestionVersion>(e =>
        {
            e.HasKey(x => new { x.QuestionCode, x.Version });
            e.HasOne<Question>().WithMany(x => x.Versions).HasForeignKey(x => x.QuestionCode);
            JsonColumn(e.Property(x => x.Definition));
        });
        b.Entity<ChallengeQuestion>(e =>
        {
            e.HasIndex(x => new { x.ChallengeId, x.Position }).IsUnique();
            e.HasIndex(x => new { x.Status, x.Deadline });
            JsonColumn(e.Property(x => x.Snapshot));
            Parent(e, x => x.ChallengeId);
        });
        b.Entity<QuestionSelectionHistory>(e =>
        {
            e.HasKey(x => x.ChallengeId);
            e.Property(x => x.BankVersion).HasMaxLength(16);
            e.Property(x => x.ReservationKey).HasMaxLength(64);
            e.Property(x => x.SequenceFingerprint).HasMaxLength(64);
            e.Property(x => x.SetFingerprint).HasMaxLength(64);
            e.HasIndex(x => x.ReservationKey).IsUnique();
            e.HasIndex(x => new { x.BankVersion, x.CompletedAt });
            Parent(e, x => x.ChallengeId);
        });
        b.Entity<AnalysisJob>(e =>
        {
            e.HasKey(x => x.ChallengeId);
            e.HasIndex(x => new { x.Status, x.AvailableAt });
            Parent(e, x => x.ChallengeId);
        });
        b.Entity<AnalysisReport>(e =>
        {
            e.HasKey(x => x.ChallengeId);
            e.HasIndex(x => x.Id).IsUnique();
            e.HasIndex(x => x.Status);
            JsonColumn(e.Property(x => x.Content));
            JsonColumn(e.Property(x => x.Ai));
            Parent(e, x => x.ChallengeId);
        });
        b.Entity<ReportRevision>(e =>
        {
            e.HasIndex(x => new { x.ChallengeId, x.At });
            JsonColumn(e.Property(x => x.Commentary));
            Parent(e, x => x.ChallengeId);
        });
        b.Entity<ResultRevealSession>(e =>
        {
            e.HasIndex(x => new { x.ChallengeId, x.StartsAt });
            e.HasIndex(x => x.ExpiresAt);
            Parent(e, x => x.ChallengeId);
        });
        b.Entity<DeletionRequest>(e => { e.HasKey(x => x.ChallengeId); Parent(e, x => x.ChallengeId); });
        b.Entity<AuditLog>(e =>
        {
            e.HasIndex(x => x.At);
            e.HasOne<Challenge>().WithMany().HasForeignKey(x => x.ChallengeId).OnDelete(DeleteBehavior.SetNull);
        });
        b.Entity<ApplicationSetting>(e =>
        {
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.AiProvider).HasMaxLength(16);
        });
        b.Entity<AiRequestUsage>().HasKey(x => x.Day);
    }

    private static void JsonColumn<T>(PropertyBuilder<T> property) =>
        property.HasColumnType("jsonb").HasConversion(
            value => JsonSerializer.Serialize(value, Json),
            json => JsonSerializer.Deserialize<T>(json, Json)!);

    private static void Parent<T>(EntityTypeBuilder<T> entity, System.Linq.Expressions.Expression<Func<T, object?>> key)
        where T : class => entity.HasOne<Challenge>().WithMany().HasForeignKey(key).OnDelete(DeleteBehavior.Cascade);

    public async Task<Challenge?> LockChallenge(Guid id, CancellationToken ct) =>
        (await Challenges.FromSqlInterpolated($"""SELECT * FROM "Challenges" WHERE "Id" = {id} FOR UPDATE""").ToListAsync(ct)).SingleOrDefault();

    public Task<ConsentRevision?> CurrentConsent(Guid id, CancellationToken ct) =>
        Consents.AsNoTracking().Where(x => x.ChallengeId == id).OrderByDescending(x => x.At).ThenByDescending(x => x.Id).FirstOrDefaultAsync(ct);

    public Task<List<ChallengeQuestion>> QuestionsFor(Guid id, CancellationToken ct) =>
        Presented.Where(x => x.ChallengeId == id).OrderBy(x => x.Position).ToListAsync(ct);

    public Task<ResultRevealSession?> CurrentReveal(Guid id, CancellationToken ct) =>
        Reveals.Where(x => x.ChallengeId == id).OrderByDescending(x => x.StartsAt).ThenByDescending(x => x.Id).FirstOrDefaultAsync(ct);

    public void Log(DateTimeOffset at, string action, Guid? id = null) => Audit.Add(new() { At = at, Action = action, ChallengeId = id });
}
