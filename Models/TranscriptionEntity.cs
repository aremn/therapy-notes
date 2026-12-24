using System;
using Postgrest.Attributes;
using Postgrest.Models;
namespace AudioRecorderTrayApp.Models
{
    [Table("transcriptions")]
    public class TranscriptionEntity : BaseModel
    {
        [PrimaryKey("id")]
        public Guid Id { get; set; }
        [Column("created_at")]
        public DateTime? CreatedAt { get; set; }
        [Column("creator_id")]
        public Guid? CreatorId { get; set; }
        [Column("anonymized_text")]
        public string? AnonymizedText { get; set; }
        [Column("duration_seconds")]
        public int? DurationSeconds { get; set; }
        [Column("analysis_status")]
        public string? AnalysisStatus { get; set; }
        [Column("summary")]
        public string? Summary { get; set; }
        [Column("key_topics")]
        public string? KeyTopics { get; set; }
        [Column("sentiment_analysis")]
        public string? SentimentAnalysis { get; set; }
        [Column("action_items")]
        public string? ActionItems { get; set; }
        [Column("error_message")]
        public string? ErrorMessage { get; set; }
        [Column("mapping")]
        public string? Mapping { get; set; }
    }
}