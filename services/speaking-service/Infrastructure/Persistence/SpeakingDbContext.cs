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
            option.Property(a => a.Version).IsConcurrencyToken();
            option.Property(a => a.Mode).HasMaxLength(20);
            option.Property(a => a.Status).HasMaxLength(20);
            option.Property(a => a.Reference).HasMaxLength(6000);
            option.Property(a => a.AudioSha256).HasMaxLength(64);
            option.Property(a => a.OriginalSha256).HasMaxLength(64);
        });

        app.Entity<RoleplaySession>(option =>
        {
            option.ToTable("roleplay_sessions");
            option.HasIndex(s => new { s.UserId, s.ExternalSessionId }).IsUnique();
            option.HasIndex(s => new { s.UserId, s.UpdatedAt });
            option.Property(s => s.ExternalSessionId).HasMaxLength(128);
            option.Property(s => s.ScenarioSlug).HasMaxLength(128);
            option.Property(s => s.ScenarioTitle).HasMaxLength(256);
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

        app.Entity<SpeakingExam>(option =>
        {
            option.ToTable("speaking_exams");
            option.HasKey(o => o.Id);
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
    }

    public DbSet<RoleplaySession> RoleplaySessions => Set<RoleplaySession>();
    public DbSet<RoleplayTurn> RoleplayTurns => Set<RoleplayTurn>();
    public DbSet<PronunciationAnalysis> PronunciationAnalyses => Set<PronunciationAnalysis>();
    public DbSet<SpeakingExam> SpeakingExams { get; set; } = null!;
    public DbSet<SpeakingSubmission> SpeakingSubmissions { get; set; } = null!;
    public DbSet<SpeakingEvaluation> SpeakingEvaluations { get; set; } = null!;
}
