using System;
using Postgrest.Attributes;
using Postgrest.Models;
namespace AudioRecorderTrayApp.Models
{
    [Table("mapping")]
    public class MappingRow : BaseModel
    {
        [Column("transcription_id")]
        public Guid TranscriptionId { get; set; }
        [Column("mapping")]
        public string Mapping { get; set; } = string.Empty;
    }
}