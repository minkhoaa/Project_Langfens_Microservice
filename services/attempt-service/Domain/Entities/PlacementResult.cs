using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace attempt_service.Domain.Entities
{
    public class PlacementResult
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public Guid Id { get; set; }
        public Guid UserId { get; set; }
        public Guid ExamId { get; set; }
        public Guid AttemptId { get; set; }


        public int ReadingCorrect { get; set; }
        public int ReadingTotal { get; set; }
        public int ListeningCorrect { get; set; }
        public int ListeningTotal { get; set; }
        public decimal? WritingBand { get; set; }
        public decimal? SpeakingBand { get; set; }
        public int TotalCorrect { get; set; }
        public string Level { get; set; } = default!;
        public decimal Band { get; set; } = default!;
        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

        /// <summary>
        /// Full Writing grading response as JSON (includes CriterionScores, Suggestions, etc.)
        /// </summary>
        [Column(TypeName = "jsonb")]
        public string? WritingGradeJson { get; set; }

        /// <summary>
        /// Full Speaking grading response as JSON (includes CriterionScores, Suggestions, etc.)
        /// </summary>
        [Column(TypeName = "jsonb")]
        public string? SpeakingGradeJson { get; set; }

        /// <summary>
        /// PostgreSQL xmin optimistic concurrency token to serialize concurrent Writing/Speaking updates.
        /// </summary>
        public uint Version { get; set; }

        public Attempt Attempt { get; set; } = default!;
    }
}