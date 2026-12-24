using System.IO;
using System.Text.Json;

namespace AudioRecorderTrayApp.Services
{
    /// <summary>
    /// The list of sessions on this computer. An unreadable list is an error and never an empty list:
    /// otherwise the next save would replace every session with one.
    /// </summary>
    public static class SessionStore
    {
        public static event Action? SessionsChanged;

        public sealed class SessionMeta
        {
            public string Id { get; set; } = string.Empty;
            public DateTime CreatedAtUtc { get; set; }
            public int DurationSeconds { get; set; }
            public string? Title { get; set; }
            public string? ClientId { get; set; }
        }

        private static readonly object Gate = new();
        private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

        internal static string FilePath { get; set; } = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "AudioRecorderTrayApp", "sessions", "sessions.json");

        public static IReadOnlyList<SessionMeta> LoadAll()
        {
            lock (Gate)
                return Read().OrderByDescending(s => s.CreatedAtUtc).ToList();
        }

        public static void AddOrUpdate(SessionMeta meta) => Change(sessions =>
        {
            var index = sessions.FindIndex(s => SameId(s.Id, meta.Id));
            if (index >= 0)
                sessions[index] = meta;
            else
                sessions.Add(meta);
        });

        public static void ChangeId(string oldId, string newId) => Change(sessions =>
        {
            foreach (var session in sessions.Where(s => SameId(s.Id, oldId)))
                session.Id = newId;
        });

        private static void Change(Action<List<SessionMeta>> change)
        {
            lock (Gate)
            {
                var sessions = Read();
                change(sessions);
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                AtomicFile.WriteAllText(FilePath, JsonSerializer.Serialize(sessions, Options));
            }

            SessionsChanged?.Invoke();
        }

        private static List<SessionMeta> Read() => File.Exists(FilePath)
            ? JsonSerializer.Deserialize<List<SessionMeta>>(File.ReadAllText(FilePath)) ?? []
            : [];

        private static bool SameId(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    }
}
