using System.Text.RegularExpressions;
using AudioRecorderTrayApp.Models;

namespace AudioRecorderTrayApp.Services
{
    /// <summary>
    /// Turns a session into bubbles. Their order must match the numbered lines the model saw, because
    /// key topics point to them by number.
    /// </summary>
    public static class TranscriptLines
    {
        private static readonly Regex SpeakerPrefix = new(@"^(?:(therapist|терапевт)|client|клиент|unknown):\s*", RegexOptions.IgnoreCase);

        public static List<TranscriptLine> FromSegments(IEnumerable<SpeakerSegment> segments, Dictionary<string, string>? names) =>
            segments
                .Where(segment => !string.IsNullOrWhiteSpace(segment.Text)) // ToPlainText skips them too
                .Select(segment => new TranscriptLine
                {
                    IsTherapist = string.Equals(segment.Speaker, "therapist", StringComparison.OrdinalIgnoreCase),
                    Text = Clean(segment.Text, names),
                    Time = FormatTime(segment.Start)
                })
                .ToList();

        /// <summary>For old sessions without segments. Lines without a speaker are assumed to alternate.</summary>
        public static List<TranscriptLine> FromText(string text, Dictionary<string, string>? names)
        {
            var lines = new List<TranscriptLine>();
            var therapistIsNext = true;
            foreach (var line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var prefix = SpeakerPrefix.Match(line);
                lines.Add(new TranscriptLine
                {
                    IsTherapist = prefix.Success ? prefix.Groups[1].Success : therapistIsNext,
                    Text = Clean(line, names)
                });
                if (!prefix.Success)
                    therapistIsNext = !therapistIsNext;
            }
            return lines;
        }

        /// <summary>The line a topic points to: "[12]", "12", or "[12]" at the start of its text.</summary>
        public static int? LineNumber(KeyTopic topic)
        {
            var match = Regex.Match(topic.Timestamp ?? "", @"\[(\d+)\]|^\s*(\d+)\s*$");
            if (!match.Success)
                match = Regex.Match(topic.Topic ?? "", @"^\[(\d+)\]");
            return match.Success && int.TryParse(match.Value.Trim('[', ']', ' '), out var number) ? number : null;
        }

        public static string FormatTime(double seconds)
        {
            var time = TimeSpan.FromSeconds(seconds);
            return time.ToString(time.TotalHours >= 1 ? @"h\:mm\:ss" : @"mm\:ss");
        }

        private static string Clean(string text, Dictionary<string, string>? names)
        {
            text = SpeakerPrefix.Replace(MappingUtils.ApplyReverseMapping(text, names).Trim(), "");
            var quoted = text.Length >= 2 && (text[0], text[^1]) is ('"', '"') or ('“', '”');
            return quoted ? text[1..^1] : text;
        }
    }
}
