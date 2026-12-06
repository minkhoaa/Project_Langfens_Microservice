using attempt_service.Domain.Entities;
using MassTransit;
using Microsoft.EntityFrameworkCore;

namespace attempt_service.Infrastructure.Persistence;

public class AttemptDbContext : DbContext
{
    public AttemptDbContext(DbContextOptions<AttemptDbContext> options) : base(options)
    {
    }

    public DbSet<Attempt> Attempts { get; set; }
    public DbSet<AttemptAnswer> AttemptAnswers { get; set; }
    public DbSet<PlacementResult> PlacementResults { get; set; }
    public DbSet<StudyGoal> StudyGoals { get; set; }
    public DbSet<QuestionBookmark> QuestionBookmarks { get; set; }
    public DbSet<Note> Notes { get; set; }
    public DbSet<LearnerActivity> LearnerActivities { get; set; }
    public DbSet<LearnerDiagnosticProfile> LearnerDiagnosticProfiles { get; set; }
    public DbSet<LearnerSkillSnapshot> LearnerSkillSnapshots { get; set; }



    protected override void OnModelCreating(ModelBuilder app)
    {
        base.OnModelCreating(app);
        app.AddInboxStateEntity();
        app.AddOutboxMessageEntity();
        app.AddOutboxStateEntity();

        app.Entity<Attempt>(a =>
        {
            a.ToTable("attempts");
            a.Property(x => x.Status)
                .HasColumnName("status")
                .HasMaxLength(16)
                .IsRequired();
            a.Property(x => x.PaperJson).HasColumnType("jsonb");

            a.Property(x => x.RawScore).HasPrecision(6, 2);
            a.Property(x => x.ScaledScore).HasPrecision(6, 2);

            // Indexes
            a.HasIndex(x => new { x.UserId, x.Status }).HasDatabaseName("idx_attempt_user_status");
            a.HasIndex(x => new { x.ExamId, x.Status }).HasDatabaseName("idx_attempt_exam_status");
        });

        app.Entity<AttemptAnswer>(aa =>
        {
            aa.ToTable("attempt_answer");
            aa.HasOne(x => x.Attempt)
                .WithMany(x => x.Answers)
                .HasForeignKey(x => x.AttemptId)
                .OnDelete(DeleteBehavior.Cascade);

            aa.Property(x => x.SelectedOptionIds).HasColumnType("uuid[]");
            aa.Property(x => x.AwardedPoints).HasPrecision(6, 2);
            aa.Property(x => x.RagFeedbackJson).HasColumnType("jsonb");

            aa.HasIndex(x => new { x.AttemptId, x.QuestionId })
                .IsUnique()
                .HasDatabaseName("uq_attempt_answer_attempt_question");
        });
        app.Entity<PlacementResult>(a =>
        {
            a.ToTable("placement_result");
            a.HasOne(k => k.Attempt)
            .WithMany(k => k.PlacementResults)
            .HasForeignKey(p => p.AttemptId);
            a.Property(x => x.Version).IsRowVersion();
            a.HasIndex(k => new { k.UserId, k.CreatedAt });
            a.HasIndex(k => k.ExamId);
            a.HasIndex(k => k.AttemptId).IsUnique();
        });

        app.Entity<StudyGoal>(sg =>
        {
            sg.ToTable("study_goals");
            sg.Property(x => x.TargetBandScore).HasPrecision(3, 1);
            sg.Property(x => x.StudyHoursPerDay).HasPrecision(3, 1);
            sg.Property(x => x.FocusSkills).HasColumnType("text[]");
            sg.HasIndex(x => x.UserId).HasDatabaseName("idx_study_goal_user");
        });

        app.Entity<QuestionBookmark>(qb =>
        {
            qb.ToTable("question_bookmarks");
            qb.HasIndex(x => new { x.UserId, x.QuestionId })
                .IsUnique()
                .HasDatabaseName("uq_bookmark_user_question");
            qb.HasIndex(x => x.UserId).HasDatabaseName("idx_bookmark_user");
            qb.HasIndex(x => x.CreatedAt).HasDatabaseName("idx_bookmark_created");
        });

        app.Entity<Note>(n =>
        {
            n.ToTable("notes");
            n.HasIndex(x => x.UserId).HasDatabaseName("idx_note_user");
            n.HasIndex(x => new { x.UserId, x.AttemptId }).HasDatabaseName("idx_note_user_attempt");
            n.HasIndex(x => x.CreatedAt).HasDatabaseName("idx_note_created");
        });

        app.Entity<LearnerActivity>(la =>
        {
            la.ToTable("learner_activities");
            la.Property(x => x.Skill).HasMaxLength(32).IsRequired();
            la.Property(x => x.ActivityType).HasMaxLength(64).IsRequired();
            la.Property(x => x.EvidenceSource).HasMaxLength(64).IsRequired();
            la.Property(x => x.KcTag).HasMaxLength(128);
            la.Property(x => x.ProvenanceJson).HasColumnType("jsonb");
            la.HasIndex(x => x.EventId).IsUnique().HasDatabaseName("uq_learner_activity_event");
            la.HasIndex(x => new { x.UserId, x.OccurredAtUtc }).HasDatabaseName("idx_learner_activity_user_occurred");
            la.HasIndex(x => new { x.UserId, x.Skill, x.OccurredAtUtc }).HasDatabaseName("idx_learner_activity_user_skill");
            la.HasIndex(x => new { x.UserId, x.KcTag }).HasDatabaseName("idx_learner_activity_user_kc");
        });

        app.Entity<LearnerDiagnosticProfile>(dp =>
        {
            dp.ToTable("learner_diagnostic_profiles");
            dp.Property(x => x.Skill).HasMaxLength(32).IsRequired();
            dp.Property(x => x.KcTag).HasMaxLength(128).IsRequired();
            dp.Property(x => x.LastEvidenceSource).HasMaxLength(64);
            dp.Property(x => x.LastProvenanceJson).HasColumnType("jsonb");
            dp.HasIndex(x => new { x.UserId, x.KcTag }).IsUnique().HasDatabaseName("uq_learner_diag_user_kc");
            dp.HasIndex(x => new { x.UserId, x.IsWeak }).HasDatabaseName("idx_learner_diag_user_weak");
            dp.HasIndex(x => new { x.UserId, x.Skill }).HasDatabaseName("idx_learner_diag_user_skill");
        });

        app.Entity<LearnerSkillSnapshot>(ss =>
        {
            ss.ToTable("learner_skill_snapshots");
            ss.Property(x => x.Skill).HasMaxLength(32).IsRequired();
            ss.Property(x => x.EstimatedBand).HasPrecision(3, 1);
            ss.Property(x => x.ScorerProvenance).HasMaxLength(256);
            ss.HasIndex(x => new { x.UserId, x.Skill }).IsUnique().HasDatabaseName("uq_learner_snapshot_user_skill");
        });
    }
}

