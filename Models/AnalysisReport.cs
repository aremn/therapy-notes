using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Newtonsoft.Json;
using Postgrest.Attributes;
using Postgrest.Models;
using JsonSerializer = System.Text.Json.JsonSerializer;

namespace AudioRecorderTrayApp
{
    // Accepts either a JSON array of strings or a single string; returns a List<string>.
    public sealed class FlexibleStringListConverter : System.Text.Json.Serialization.JsonConverter<List<string>>
    {
        // Without it "null" never gets to Read, and the list becomes null.
        public override bool HandleNull => true;

        public override List<string> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.Null)
                return new List<string>();

            if (reader.TokenType == JsonTokenType.StartArray)
            {
                var list = new List<string>();
                while (reader.Read())
                {
                    if (reader.TokenType == JsonTokenType.EndArray)
                        break;
                    // Parse full element to preserve numbers/bools/objects as string
                    using (var elemDoc = System.Text.Json.JsonDocument.ParseValue(ref reader))
                    {
                        list.Add(elemDoc.RootElement.ToString());
                    }
                }
                return list;
            }

            if (reader.TokenType == JsonTokenType.String)
            {
                var s = reader.GetString() ?? string.Empty;
                // If string looks like a JSON array, try to parse it; else split by commas
                if (s.Length > 0 && s.TrimStart().StartsWith("["))
                {
                    try
                    {
                        var parsed = System.Text.Json.JsonSerializer.Deserialize<List<string>>(s, options);
                        return parsed ?? new List<string>();
                    }
                    catch (System.Text.Json.JsonException)
                    {
                        // Not an array after all, so it is split like any other text.
                    }
                }
                var parts = s.Split(new[] { ',', ';', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                var list = new List<string>(parts.Length);
                foreach (var p in parts)
                {
                    var item = p.Trim();
                    if (item.Length > 0)
                        list.Add(item);
                }
                if (list.Count == 0)
                    list.Add(s); // keep original as single element if no separators
                return list;
            }

            // Any other token: try to get raw text
            using (var elemDoc = System.Text.Json.JsonDocument.ParseValue(ref reader))
            {
                var raw = elemDoc.RootElement.ToString();
                return string.IsNullOrWhiteSpace(raw) ? new List<string>() : new List<string> { raw };
            }
        }

        public override void Write(Utf8JsonWriter writer, List<string> value, JsonSerializerOptions options)
        {
            writer.WriteStartArray();
            foreach (var s in value ?? new List<string>())
            {
                writer.WriteStringValue(s);
            }
            writer.WriteEndArray();
        }
    }


    public class AnalysisReport
    {
        [JsonPropertyName("summary")]
        public string? Summary { get; set; }

        [JsonPropertyName("key_topics_with_timestamps")]
        public List<KeyTopic> KeyTopicsWithTimestamps { get; set; } = new();

        [JsonPropertyName("emotion_analysis")]
        public EmotionAnalysis? EmotionAnalysis { get; set; }

        [JsonPropertyName("client_analysis")]
        public ClientAnalysis? ClientAnalysis { get; set; }

        [JsonPropertyName("session_analysis")]
        public SessionAnalysis? SessionAnalysis { get; set; }

        [JsonPropertyName("therapist_analysis")]
        public TherapistAnalysis? TherapistAnalysis { get; set; }

        [JsonPropertyName("speech_balance_ratio")]
        [System.Text.Json.Serialization.JsonConverter(typeof(RatioConverter))]
        public double? SpeechBalanceRatio { get; set; }
    }


    public class KeyTopic
    {
        [JsonPropertyName("timestamp")]
        public string Timestamp { get; set; } = string.Empty;

        [JsonPropertyName("topic")]
        public string Topic { get; set; } = string.Empty;
    }


    public class EmotionAnalysis
    {
        [JsonPropertyName("interpretation")]
        public string Interpretation { get; set; } = string.Empty;

        [JsonPropertyName("chart_data")]
        public ChartData ChartData { get; set; } = new();
    }


    public class ChartData
    {
        [JsonPropertyName("segments")]
        [System.Text.Json.Serialization.JsonConverter(typeof(FlexibleStringListConverter))]
        public List<string> Segments { get; set; } = new();

        [JsonPropertyName("fear_anxiety")]
        public List<double> FearAnxiety { get; set; } = new();

        [JsonPropertyName("shame")]
        public List<double> Shame { get; set; } = new();

        [JsonPropertyName("anger")]
        public List<double> Anger { get; set; } = new();

        [JsonPropertyName("joy_interest")]
        public List<double> JoyInterest { get; set; } = new();
    }


    public class ClientAnalysis
    {
        [JsonPropertyName("active_schemas")]
        [System.Text.Json.Serialization.JsonConverter(typeof(FlexibleStringListConverter))]
        public List<string> ActiveSchemas { get; set; } = new();

        [JsonPropertyName("modes")]
        [System.Text.Json.Serialization.JsonConverter(typeof(FlexibleStringListConverter))]
        public List<string> Modes { get; set; } = new();

        [JsonPropertyName("coping_strategies")]
        [System.Text.Json.Serialization.JsonConverter(typeof(FlexibleStringListConverter))]
        public List<string> CopingStrategies { get; set; } = new();
    }


    public class SessionAnalysis
    {
        [JsonPropertyName("therapist_techniques")]
        [System.Text.Json.Serialization.JsonConverter(typeof(FlexibleStringListConverter))]
        public List<string> TherapistTechniques { get; set; } = new();

        [JsonPropertyName("working_alliance")]
        public string WorkingAlliance { get; set; } = string.Empty;

        [JsonPropertyName("homework")]
        public string Homework { get; set; } = string.Empty;
    }


    public class TherapistAnalysis
    {
        [JsonPropertyName("strengths")]
        [System.Text.Json.Serialization.JsonConverter(typeof(FlexibleStringListConverter))]
        public List<string> Strengths { get; set; } = new();

        [JsonPropertyName("growth_areas")]
        [System.Text.Json.Serialization.JsonConverter(typeof(FlexibleStringListConverter))]
        public List<string> GrowthAreas { get; set; } = new();

        [JsonPropertyName("therapist_schemas_and_modes")]
        public string TherapistSchemasAndModes { get; set; } = string.Empty;
    }

    /// <summary>A share from 0 to 1. Anything else becomes null, so the report never shows an invented number.</summary>
    public sealed class RatioConverter : System.Text.Json.Serialization.JsonConverter<double?>
    {
        public override double? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            using var document = JsonDocument.ParseValue(ref reader);
            var parsed = double.TryParse(document.RootElement.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var value);
            return parsed && value is >= 0 and <= 1 ? value : null;
        }

        public override void Write(Utf8JsonWriter writer, double? value, JsonSerializerOptions options) =>
            JsonSerializer.Serialize(writer, value);
    }

    [Table("messages")]
    public class ChatMessageDto : BaseModel
    {
        [PrimaryKey("id", false)]
        public Guid Id { get; set; }

        [Column("transcription_id")]
        public Guid TranscriptionId { get; set; }

        [Column("role")]
        public string Role { get; set; } = string.Empty;

        [Column("content")]
        public string Content { get; set; } = string.Empty;

        [Column("created_at")]
        [JsonProperty("created_at")]
        public DateTime CreatedAt { get; set; }
    }
}
