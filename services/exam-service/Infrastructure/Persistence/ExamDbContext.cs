using exam_service.Domains.Entities;
using Microsoft.EntityFrameworkCore;

namespace exam_service.Infrastructure.Persistence;

public class ExamDbContext : DbContext
{
    public ExamDbContext(DbContextOptions<ExamDbContext> dbContextOptions) : base(dbContextOptions)
    {
    }

    public DbSet<Exam> Exams => Set<Exam>();
    public DbSet<ExamSection> ExamSections => Set<ExamSection>();
    public DbSet<ExamQuestion> ExamQuestions => Set<ExamQuestion>();
    public DbSet<ExamQuestionGroup> ExamQuestionGroups => Set<ExamQuestionGroup>();
    public DbSet<ExamOption> ExamOptions => Set<ExamOption>();
    public DbSet<EditorialAuditLog> EditorialAuditLogs => Set<EditorialAuditLog>();

    protected override void OnModelCreating(ModelBuilder mb)
    {
        base.OnModelCreating(mb);
        mb.Entity<Exam>(e =>
        {
            e.ToTable("exams");
            e.HasKey(x => x.Id);
            e.Property(x => x.Slug).IsRequired();
            e.HasIndex(x => x.Slug).IsUnique();
            e.HasIndex(x => x.ArtifactSha256).IsUnique().HasFilter("\"ArtifactSha256\" IS NOT NULL");
            e.Property(x => x.VisibilityScope).HasMaxLength(64).HasDefaultValue("PUBLIC");
            e.Property(x => x.RemedialBlueprintJson).HasColumnType("jsonb");
            e.HasIndex(x => x.VisibilityScope);
            e.HasIndex(x => x.OwnerUserId);
            e.Property(x => x.CreatedAt).HasDefaultValueSql("now()");
        });
        mb.Entity<ExamSection>(e =>
        {
            e.ToTable("exam_sections");
            e.HasKey(x => x.Id);

            e.Property(x => x.Title).IsRequired();
            e.HasIndex(x => new { x.ExamId, x.Idx });

            e.HasOne(x => x.Exam)
                .WithMany(x => x.Sections)
                .HasForeignKey(x => x.ExamId)
                .OnDelete(DeleteBehavior.Cascade)
                .IsRequired();
        });
        mb.Entity<ExamQuestion>(e =>
        {
            e.ToTable("exam_questions");
            e.HasKey(x => x.Id);

            e.Property(x => x.Type).IsRequired();
            e.Property(x => x.Skill).IsRequired();
            e.Property(x => x.PromptMd).IsRequired();
            e.Property(x => x.BlankAcceptTexts).HasColumnType("jsonb");
            e.Property(x => x.BlankAcceptRegex).HasColumnType("jsonb");
            e.Property(x => x.MatchPairs).HasColumnType("jsonb");
            e.Property(x => x.OrderCorrects).HasColumnType("text[]");
            e.Property(x => x.ShortAnswerAcceptTexts).HasColumnType("text[]");
            e.Property(x => x.ShortAnswerAcceptRegex).HasColumnType("text[]");
            e.Property(x => x.WordList).HasColumnType("text[]");
            e.Property(x => x.EvidenceJson).HasColumnType("jsonb");
            e.Property(x => x.KcTag).HasMaxLength(128);

            e.HasIndex(x => new { x.SectionId, x.Idx });

            e.HasOne(x => x.Section)
                .WithMany(x => x.Questions)
                .HasForeignKey(x => x.SectionId)
                .OnDelete(DeleteBehavior.Cascade)
                .IsRequired();

            e.HasOne(x => x.Group)
                .WithMany(x => x.Questions)
                .HasForeignKey(x => x.GroupId)
                .OnDelete(DeleteBehavior.SetNull)
                .IsRequired(false);
        });
        mb.Entity<ExamQuestionGroup>(e =>
        {
            e.ToTable("exam_question_groups");
            e.HasKey(x => x.Id);
            e.Property(x => x.InstructionMd).IsRequired();
            e.HasIndex(x => new { x.SectionId, x.Idx });

            e.HasOne(x => x.Section)
                .WithMany(x => x.QuestionGroups)
                .HasForeignKey(x => x.SectionId)
                .OnDelete(DeleteBehavior.Cascade)
                .IsRequired();
        });
        mb.Entity<ExamOption>(e =>
        {
            e.ToTable("exam_options");
            e.HasKey(x => x.Id);
            e.Property(x => x.ContentMd).IsRequired();
            e.HasIndex(x => new { x.QuestionId, x.Idx });
            e.HasOne(x => x.Question).WithMany(x => x.Options).HasForeignKey(x => x.QuestionId)
                .OnDelete(DeleteBehavior.Cascade).IsRequired();
        });
        mb.Entity<EditorialAuditLog>(e =>
        {
            e.ToTable("editorial_audit_logs");
            e.HasKey(x => x.Id);
            e.Property(x => x.ActorRole).HasMaxLength(64).IsRequired();
            e.Property(x => x.Action).HasMaxLength(64).IsRequired();
            e.Property(x => x.TargetType).HasMaxLength(64).IsRequired();
            e.Property(x => x.TargetId).HasMaxLength(128);
            e.Property(x => x.RevisionSha256).HasMaxLength(64);
            e.Property(x => x.DetailsJson).HasColumnType("jsonb");
            e.Property(x => x.CreatedAtUtc).HasDefaultValueSql("now()");
            e.HasIndex(x => x.ExamId);
            e.HasIndex(x => x.Action);
            e.HasIndex(x => x.CreatedAtUtc);
        });
    }
}
