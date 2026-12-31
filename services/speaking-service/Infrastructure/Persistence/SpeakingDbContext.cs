using MassTransit;
using Microsoft.EntityFrameworkCore;
using speaking_service.Domains.Entities;

namespace speaking_service.Infrastructure.Persistence;

public class SpeakingDbContext(DbContextOptions<SpeakingDbContext> context) : DbContext(context)
{
    protected override void OnModelCreating(ModelBuilder app)
    {
        base.OnModelCreating(app);

        app.Entity<PronunciationAnalysis>(option =>
        {
            option.ToTable("pronunciation_analyses");
            option.HasKey(a => a.Id);
            option.HasIndex(a => new { a.UserId, a.RequestId }).IsUnique();
            option.HasIndex(a => a.ExpiresAt);
            option.HasIndex(a => new { a.Status, a.Deadline });
            option.HasIndex(a => new { a.Status, a.LeaseExpiresAt });
            option.Property(a => a.Version).IsConcurrencyToken();
            option.Property(a => a.Mode).HasMaxLength(20);
            option.Property(a => a.Accent).HasMaxLength(8);
            option.Property(a => a.Status).HasMaxLength(20);
            option.Property(a => a.Reference).HasMaxLength(6000);
            option.Property(a => a.AudioSha256).HasMaxLength(64);
            option.Property(a => a.OriginalSha256).HasMaxLength(64);
            option.Property(a => a.StorageObjectKey).HasMaxLength(512);
        });

        app.Entity<PronunciationDiagnosticSummary>(option =>
        {
            option.ToTable("pronunciation_diagnostic_summaries");
            option.HasKey(s => s.Id);
            option.HasIndex(s => s.AnalysisId).IsUnique();
            option.HasIndex(s => new { s.UserId, s.CreatedAt });
            option.Property(s => s.Mode).HasMaxLength(20);
            option.Property(s => s.Accent).HasMaxLength(8);
            option.Property(s => s.Status).HasMaxLength(20);
            option.Property(s => s.FluencyMetricsJson).HasColumnType("jsonb");
            option.Property(s => s.TopIssuesJson).HasColumnType("jsonb");
            option.Property(s => s.VersionsJson).HasColumnType("jsonb");
            option.Property(s => s.ReportSchemaVersion).HasMaxLength(64);
        });

        app.Entity<SpeakingGradingJob>(option =>
        {
            option.ToTable("speaking_grading_jobs");
            option.HasKey(j => j.Id);
            option.HasIndex(j => new { j.UserId, j.CreatedAt });
            option.HasIndex(j => new { j.Status, j.UpdatedAt });
            option.Property(j => j.Mode).HasMaxLength(20);
            option.Property(j => j.Accent).HasMaxLength(8);
            option.Property(j => j.Status).HasMaxLength(20);
            option.Property(j => j.AudioObjectKey).HasMaxLength(512);
            option.Property(j => j.Reference).HasMaxLength(6000);
            option.Property(j => j.ResultJson).HasColumnType("jsonb");
        });

        app.Entity<RoleplaySession>(option =>
        {
            option.ToTable("roleplay_sessions");
            option.HasIndex(s => new { s.UserId, s.ExternalSessionId }).IsUnique();
            option.HasIndex(s => new { s.UserId, s.UpdatedAt });
            option.Property(s => s.ExternalSessionId).HasMaxLength(128);
            option.Property(s => s.ScenarioSlug).HasMaxLength(128);
            option.Property(s => s.ScenarioTitle).HasMaxLength(256);
            option.Property(s => s.Mode).HasMaxLength(32).HasDefaultValue("roleplay");
            option.Property(s => s.Summary).HasMaxLength(4000);
            option.Property(s => s.SummaryJson).HasColumnType("jsonb");
            // PostgreSQL xmin serializes conflicting transcript/report writes without a new column.
            option.Property<uint>("Version").IsRowVersion();
            option.HasMany(s => s.Turns).WithOne().HasForeignKey(t => t.RoleplaySessionId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        app.Entity<RoleplayTurn>(option =>
        {
            option.ToTable("roleplay_turns");
            option.HasIndex(t => new { t.RoleplaySessionId, t.TurnIndex }).IsUnique();
            option.Property(t => t.Speaker).HasMaxLength(16);
            option.Property(t => t.FeedbackJson).HasColumnType("jsonb");
        });

        app.Entity<RoleplayScenario>(option =>
        {
            option.ToTable("roleplay_scenarios");
            option.HasKey(s => s.Id);
            option.HasIndex(s => s.Slug).IsUnique();
            option.Property(s => s.Slug).HasMaxLength(128);
            option.Property(s => s.Title).HasMaxLength(256);
            option.Property(s => s.Difficulty).HasMaxLength(32);
            option.Property(s => s.IeltsPart).HasMaxLength(32);
            option.Property(s => s.UserRole).HasMaxLength(512);
            option.Property(s => s.AgentRole).HasMaxLength(512);
            option.Property(s => s.TargetVocabularyJson).HasColumnType("jsonb");
            option.Property(s => s.TargetGrammarJson).HasColumnType("jsonb");
            option.Property(s => s.SuggestedTopicsJson).HasColumnType("jsonb");
        });

        app.Entity<LearnerMemoryFact>(option =>
        {
            option.ToTable("learner_memory_facts");
            option.HasKey(f => f.Id);
            option.HasIndex(f => new { f.UserId, f.CanonicalKey }).IsUnique();
            option.HasIndex(f => new { f.UserId, f.Status, f.LastSeenAt });
            option.Property(f => f.Skill).HasMaxLength(32);
            option.Property(f => f.Topic).HasMaxLength(128);
            option.Property(f => f.FactType).HasMaxLength(32);
            option.Property(f => f.CanonicalKey).HasMaxLength(160);
            option.Property(f => f.Summary).HasMaxLength(1000);
            option.Property(f => f.Status).HasMaxLength(32);
            option.Property(f => f.SourceSessionIdsJson).HasColumnType("jsonb");
        });

        app.Entity<SpeakingExam>(option =>
        {
            option.ToTable("speaking_exams");
            option.HasKey(o => o.Id);
            option.Property(o => o.SourceArtifactSha256).HasMaxLength(64);
            option.HasIndex(o => o.SourceArtifactSha256);
        });

        app.Entity<SpeakingSubmission>(option =>
        {
            option.ToTable("speaking_submissions");
            option.HasKey(o => o.Id);
            option.HasOne(o => o.SpeakingExam)
                .WithMany(o => o.SpeakingSubmissions)
                .HasForeignKey(o => o.ExamId);
        });

        app.Entity<SpeakingEvaluation>(option =>
        {
            option.ToTable("speaking_evaluations");
            option.HasKey(o => o.Id);
            option.HasOne(o => o.SpeakingSubmission)
                .WithMany(o => o.SpeakingEvaluations)
                .HasForeignKey(o => o.SubmissionId);
        });

        // MassTransit EF Core Outbox / Inbox
        app.AddInboxStateEntity();
        app.AddOutboxMessageEntity();
        app.AddOutboxStateEntity();
    }

    public DbSet<RoleplaySession> RoleplaySessions => Set<RoleplaySession>();
    public DbSet<RoleplayTurn> RoleplayTurns => Set<RoleplayTurn>();
    public DbSet<RoleplayScenario> RoleplayScenarios => Set<RoleplayScenario>();
    public DbSet<LearnerMemoryFact> LearnerMemoryFacts => Set<LearnerMemoryFact>();
    public DbSet<PronunciationAnalysis> PronunciationAnalyses => Set<PronunciationAnalysis>();
    public DbSet<PronunciationDiagnosticSummary> PronunciationDiagnosticSummaries => Set<PronunciationDiagnosticSummary>();
    public DbSet<SpeakingGradingJob> SpeakingGradingJobs => Set<SpeakingGradingJob>();
    public DbSet<SpeakingExam> SpeakingExams { get; set; } = null!;
    public DbSet<SpeakingSubmission> SpeakingSubmissions { get; set; } = null!;
    public DbSet<SpeakingEvaluation> SpeakingEvaluations { get; set; } = null!;
}
