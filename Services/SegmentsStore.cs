using System.IO;
using System.Text.Json;
using AudioRecorderTrayApp.Models;

namespace AudioRecorderTrayApp.Services
{
    /// <summary>Who said what and when.</summary>
    public static class SegmentsStore
    {
        private static string PathOf(string sessionId) => PrivateFile.PathOf("segments", sessionId);

        public static void Save(string sessionId, IList<SpeakerSegment> segments) =>
            PrivateFile.Write(PathOf(sessionId), JsonSerializer.Serialize(segments));

        public static IList<SpeakerSegment>? Load(string sessionId) =>
            PrivateFile.Read(PathOf(sessionId)) is { } json ? JsonSerializer.Deserialize<List<SpeakerSegment>>(json) : null;

        public static void Delete(string sessionId) => PrivateFile.Delete(PathOf(sessionId));
    }
}
