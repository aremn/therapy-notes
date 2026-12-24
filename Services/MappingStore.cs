using System.Text.Json;

namespace AudioRecorderTrayApp.Services
{
    /// <summary>The names behind the aliases of a session.</summary>
    public static class MappingStore
    {
        private static string PathOf(string sessionId) => PrivateFile.PathOf("mappings", sessionId);

        public static void Save(string sessionId, Dictionary<string, string> aliasToOriginal) =>
            PrivateFile.Write(PathOf(sessionId), JsonSerializer.Serialize(aliasToOriginal));

        public static Dictionary<string, string>? Load(string sessionId) =>
            PrivateFile.Read(PathOf(sessionId)) is { } json ? JsonSerializer.Deserialize<Dictionary<string, string>>(json) : null;

        public static void Delete(string sessionId) => System.IO.File.Delete(PathOf(sessionId));
    }
}
