using System.IO;
using System.Text.Json;
using System.Threading;
using AudioRecorderTrayApp.Models;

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

            /// <summary>The account that was signed in when it was saved. It is not sent from another one.</summary>
            public string? AccountId { get; set; }

            /// <summary>The server has not accepted it for analysis yet.</summary>
            public bool AwaitsUpload { get; set; }

            // Older sessions store the client's name instead of the id.
            internal bool BelongsTo(Client client) => SameId(ClientId, client.Id) || SameId(ClientId, client.Name);
        }

        private static readonly object Gate = new();
        private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

        internal static string FilePath => Path.Combine(PrivateFile.Root, "sessions", "sessions.json");

        public static IReadOnlyList<SessionMeta> LoadAll()
        {
            lock (Gate)
                return Read().OrderByDescending(s => s.CreatedAtUtc).ToList();
        }

        /// <summary>The sessions of one client, or of all clients for null.</summary>
        public static IReadOnlyList<SessionMeta> LoadFor(Client? client) =>
            LoadAll().Where(session => client == null || session.BelongsTo(client)).ToList();

        /// <summary>An empty title brings the default one back.</summary>
        public static void Rename(string id, string title)
        {
            if (LoadAll().FirstOrDefault(s => SameId(s.Id, id)) is not { } session)
                return;
            var newTitle = string.IsNullOrWhiteSpace(title) ? null : title.Trim();
            if (newTitle == session.Title)
                return;
            // Only the title: an upload can change the rest of the session meanwhile.
            Change(sessions =>
            {
                foreach (var renamed in sessions.Where(s => SameId(s.Id, id)))
                    renamed.Title = newTitle;
            });
        }

        public static void AddOrUpdate(SessionMeta meta) => Change(sessions =>
        {
            var index = sessions.FindIndex(s => SameId(s.Id, meta.Id));
            if (index >= 0)
                sessions[index] = meta;
            else
                sessions.Add(meta);
        });

        /// <summary>Links the older sessions of a client to the id, so they stay with the client under a new name.</summary>
        public static void LinkById(Client client) => Change(sessions =>
        {
            foreach (var session in sessions.Where(s => s.BelongsTo(client)))
                session.ClientId = client.Id;
        });

        public static bool Contains(string id) => LoadAll().Any(s => SameId(s.Id, id));

        /// <summary>Sessions of older versions do not say whose they are.</summary>
        public static bool MayBeSentBy(string? account, string id) =>
            LoadAll().FirstOrDefault(s => SameId(s.Id, id))?.AccountId is not { } owner || owner == account;

        public static bool AwaitsUpload(string id) => LoadAll().Any(s => SameId(s.Id, id) && s.AwaitsUpload);

        public static void MarkUploaded(string id) => Change(sessions =>
        {
            foreach (var session in sessions.Where(s => SameId(s.Id, id)))
                session.AwaitsUpload = false;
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
                // Another copy of the program may be changing the list as well.
                using var others = new Mutex(false, @"Local\AudioRecorderTrayApp.sessions");
                try
                {
                    others.WaitOne();
                }
                catch (AbandonedMutexException)
                {
                    // That copy crashed. The file is replaced as a whole, so it is intact, and the mutex is ours.
                }

                try
                {
                    var sessions = Read();
                    change(sessions);
                    Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                    AtomicFile.WriteAllText(FilePath, JsonSerializer.Serialize(sessions, Options));
                }
                finally
                {
                    others.ReleaseMutex();
                }
            }

            SessionsChanged?.Invoke();
        }

        private static List<SessionMeta> Read() => File.Exists(FilePath)
            ? JsonSerializer.Deserialize<List<SessionMeta>>(File.ReadAllText(FilePath)) ?? []
            : [];

        private static bool SameId(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    }
}
