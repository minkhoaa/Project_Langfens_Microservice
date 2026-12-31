using MassTransit;
using Microsoft.EntityFrameworkCore;
using writing_service.Domains.Entities;

namespace writing_service.Infrastructure.Persistence;

public class WritingDbContext(DbContextOptions<WritingDbContext> context) : DbContext(context)
{
    protected override void OnModelCreating(ModelBuilder app)
    {
        base.OnModelCreating(app);
        app.Entity<WritingExam>(option =>
        {
            option.ToTable("writing_exams");
            option.HasKey(o => o.Id);
        });
        app.Entity<WritingSubmission>(option =>
        {
            option.ToTable("writing_submissions");
            option.HasKey(o => o.Id);
            option.HasOne(o => o.WritingExam).WithMany(o => o.WritingSubmissions).HasForeignKey(o => o.ExamId);
            option.HasOne(o => o.ParentSubmission)
                .WithMany()
                .HasForeignKey(o => o.ParentSubmissionId)
                .OnDelete(DeleteBehavior.SetNull);
            option.HasIndex(o => o.ParentSubmissionId);
            option.HasIndex(o => o.UserId);
            option.HasIndex(o => o.GradingJobId)
                .IsUnique()
                .HasFilter("\"GradingJobId\" IS NOT NULL");
        });
        app.Entity<WritingEvaluation>(option =>
        {
            option.ToTable("writing_evaluation");
            option.HasKey(o => o.Id);
            option.HasOne(o => o.WritingSubmission).WithMany(o => o.WritingEvaluations).HasForeignKey(o => o.SubmissionId);
        });
        app.Entity<WritingGradingJob>(option =>
        {
            option.ToTable("writing_grading_jobs");
            option.HasKey(o => o.Id);
            option.Property(o => o.Version).IsConcurrencyToken();
            option.HasIndex(o => o.UserId);
            option.HasIndex(o => o.Status);
            option.HasIndex(o => new { o.Status, o.LeaseUntilUtc, o.NextRetryAtUtc });
            option.HasIndex(o => new { o.UserId, o.RequestId })
                .IsUnique()
                .HasFilter("\"RequestId\" IS NOT NULL");
        });

        app.AddInboxStateEntity();
        app.AddOutboxMessageEntity();
        app.AddOutboxStateEntity();
    }

    public DbSet<WritingExam> WritingExams { get; set; }
    public DbSet<WritingSubmission> WritingSubmissions { get; set; }
    public DbSet<WritingEvaluation> WritingEvaluations { get; set; }
    public DbSet<WritingGradingJob> WritingGradingJobs { get; set; }
}