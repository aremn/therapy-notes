using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace AudioRecorderTrayApp.Services
{
    /// <summary>
    /// Text files that only this Windows user can read. An unreadable file is an error and never a missing one:
    /// otherwise the next save would replace it.
    /// </summary>
    public static class PrivateFile
    {
        public const string Extension = ".bin";

        internal static string Root { get; set; } = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AudioRecorderTrayApp");

        public static string PathOf(string folder, string id)
        {
            foreach (var c in Path.GetInvalidFileNameChars())
                id = id.Replace(c, '_');
            return Path.Combine(Root, folder, id + Extension);
        }

        public static void Write(string path, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            AtomicFile.WriteAllBytes(path, ProtectedData.Protect(Encoding.UTF8.GetBytes(text), null, DataProtectionScope.CurrentUser));
        }

        /// <summary>File.Delete alone fails if the whole folder is missing, as it is before the first save.</summary>
        public static void Delete(string path)
        {
            if (File.Exists(path))
                File.Delete(path);
        }

        public static string? Read(string path) => File.Exists(path)
            ? Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(path), null, DataProtectionScope.CurrentUser))
            : null;
    }
}
