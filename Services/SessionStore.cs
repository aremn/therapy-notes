using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
namespace AudioRecorderTrayApp.Services
{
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
        private static readonly string RootDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AudioRecorderTrayApp", "sessions");
        private static readonly string FilePath = Path.Combine(RootDir, "sessions.json");
        public static IReadOnlyList<SessionMeta> LoadAll()
        {
            try
            {
                if (!File.Exists(FilePath))
                    return Array.Empty<SessionMeta>();
                var json = File.ReadAllText(FilePath);
                var list = JsonSerializer.Deserialize<List<SessionMeta>>(json) ?? new List<SessionMeta>();
                return list.OrderByDescending(s => s.CreatedAtUtc).ToList();
            }
            catch
            {
                return Array.Empty<SessionMeta>();
            }
        }
        public static void AddOrUpdate(SessionMeta meta)
        {
            try
            {
                Directory.CreateDirectory(RootDir);
                var cur = new List<SessionMeta>(LoadAll());
                var idx = cur.FindIndex(x => string.Equals(x.Id, meta.Id, StringComparison.OrdinalIgnoreCase));
                if (idx >= 0)
                    cur[idx] = meta;
                else
                    cur.Add(meta);
                var json = JsonSerializer.Serialize(cur, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(FilePath, json);
                SessionsChanged?.Invoke();
            }
            catch
            {
            }
        }
        public static void Remove(string id)
        {
            try
            {
                var cur = new List<SessionMeta>(LoadAll());
                cur.RemoveAll(x => string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase));
                Directory.CreateDirectory(RootDir);
                var json = JsonSerializer.Serialize(cur, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(FilePath, json);
                SessionsChanged?.Invoke();
            }
            catch
            {
            }
        }
    }
}