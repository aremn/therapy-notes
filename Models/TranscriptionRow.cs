using System;
using Postgrest.Attributes;
using Postgrest.Models;
namespace AudioRecorderTrayApp.Models
{
    [Table("transcriptions")]
    public class TranscriptionRow : BaseModel
    {
        [PrimaryKey("id")]
        public Guid Id { get; set; }
        [Column("mapping")]
        public string? Mapping { get; set; }
    }
}