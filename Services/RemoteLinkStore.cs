using System;
using System.IO;

namespace AudioRecorderTrayApp.Services
{
    public static class RemoteLinkStore
    {
        private static string RootDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AudioRecorderTrayApp", "links");

        private static string PathFor(string localId) => System.IO.Path.Combine(RootDir, Sanitize(localId) + ".txt");
        public static event Action<string, string>? Linked;
        public static void Save(string localId, string remoteId)
        {
            Directory.CreateDirectory(RootDir);
            AtomicFile.WriteAllText(PathFor(localId), remoteId ?? string.Empty);
        }

        public static string? Load(string localId)
        {
            var p = PathFor(localId);
            if (!File.Exists(p))
                return null;
            return File.ReadAllText(p).Trim();
        }

        /// <summary>
        /// Moves a session to the id the server gave it. Everything is copied before the list points to
        /// the new id, so if a step fails the session stays readable under its local id.
        /// </summary>
        public static void MoveToRemoteId(string localId, string remoteId)
        {
            Save(localId, remoteId);
            MappingStore.Save(remoteId, MappingStore.Load(localId) ?? throw Unreadable("names", localId));
            DialogueStore.Save(remoteId, DialogueStore.Load(localId) ?? throw Unreadable("text", localId));
            SegmentsStore.Save(remoteId, SegmentsStore.Load(localId) ?? throw Unreadable("segments", localId));
            if (AnalysisStore.Load(localId) is { Length: > 0 } analysis)
                AnalysisStore.Save(remoteId, analysis);
            SessionStore.ChangeId(localId, remoteId);
            DialogueStore.Delete(localId);
            SegmentsStore.Delete(localId);
            Linked?.Invoke(localId, remoteId);
        }

        private static InvalidOperationException Unreadable(string part, string id) =>
            new($"The {part} of session {id} cannot be read, so it keeps its local id.");

        private static string Sanitize(string id)
        {
            foreach (var c in System.IO.Path.GetInvalidFileNameChars())
                id = id.Replace(c, '_');
            return id;
        }
    }
}
