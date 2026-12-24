namespace AudioRecorderTrayApp.Services
{
    /// <summary>The report of a session as the server sent it, with aliases instead of names.</summary>
    public static class AnalysisStore
    {
        private static string PathOf(string sessionId) => PrivateFile.PathOf("analysis", sessionId);

        public static void Save(string sessionId, string json) => PrivateFile.Write(PathOf(sessionId), json);

        public static string? Load(string sessionId) => PrivateFile.Read(PathOf(sessionId));

        public static void Delete(string sessionId) => System.IO.File.Delete(PathOf(sessionId));
    }
}
