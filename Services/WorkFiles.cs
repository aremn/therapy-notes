using System.Diagnostics;
using System.IO;

namespace AudioRecorderTrayApp.Services
{
    /// <summary>
    /// Input files of the scripts: plain copies of a session, deleted right after use. Every running copy of the
    /// program has its own folder, so after a crash the next start can tell what nobody needs any more.
    /// </summary>
    internal static class WorkFiles
    {
        internal static string Root { get; set; } = Path.Combine(Path.GetTempPath(), "AudioRecorderTrayApp");

        public static string NewPath(string extension)
        {
            var folder = Directory.CreateDirectory(Path.Combine(Root, Environment.ProcessId.ToString()));
            return Path.Combine(folder.FullName, Guid.NewGuid().ToString("N") + extension);
        }

        public static void DeleteLeftovers()
        {
            if (!Directory.Exists(Root))
                return;
            var running = Process.GetProcesses().Select(process => process.Id.ToString()).ToHashSet();
            foreach (var folder in Directory.GetDirectories(Root).Where(folder => !running.Contains(Path.GetFileName(folder))))
            {
                try
                {
                    Directory.Delete(folder, recursive: true);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    Logger.Error($"{folder} was not deleted: {ex.Message}");
                }
            }
        }
    }
}
