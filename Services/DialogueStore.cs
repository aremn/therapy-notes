using System.IO;

namespace AudioRecorderTrayApp.Services
{
    /// <summary>The redacted text of a session.</summary>
    public static class DialogueStore
    {
        private static string PathOf(string sessionId) => PrivateFile.PathOf("dialogues", sessionId);

        public static void Save(string sessionId, string dialogue) => PrivateFile.Write(PathOf(sessionId), dialogue);

        public static string? Load(string sessionId) => PrivateFile.Read(PathOf(sessionId));

        public static void Delete(string sessionId) => PrivateFile.Delete(PathOf(sessionId));
    }
}
