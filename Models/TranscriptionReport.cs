using Newtonsoft.Json.Linq;
using Postgrest.Attributes;
using Postgrest.Models;

namespace AudioRecorderTrayApp.Models
{
    [Table("transcriptions")]
    public class TranscriptionReport : BaseModel
    {
        [PrimaryKey("id")]
        public Guid Id { get; set; }

        [Column("analysis_report_json")]
        public JToken? Report { get; set; }
    }
}
