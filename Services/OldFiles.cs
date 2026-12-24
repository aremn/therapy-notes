using System.IO;
using System.Text.Json;

namespace AudioRecorderTrayApp.Services
{
    /// <summary>Earlier versions kept sessions and the sign-in as plain text. Encrypts what they left.</summary>
    public static class OldFiles
    {
        private static readonly (string Folder, string Pattern, Func<string, string> Content)[] Kinds =
        [
            ("dialogues", "*.txt", text => text),
            ("dialogues", "*.json", TextOfDialogue),
            ("mappings", "*.json", json => json),
            ("analysis", "*.json", json => json),
            ("", "session.json", json => json)
        ];

        public static void Encrypt()
        {
            foreach (var (folder, pattern, content) in Kinds)
            {
                var directory = Path.Combine(PrivateFile.Root, folder);
                if (!Directory.Exists(directory))
                    continue;
                foreach (var plain in Directory.GetFiles(directory, pattern))
                {
                    try
                    {
                        Encrypt(plain, content(File.ReadAllText(plain)));
                    }
                    catch (Exception ex)
                    {
                        // One damaged file must not keep the program from starting. The file stays as it was.
                        Logger.Error($"The old file {plain} was not encrypted: {ex.GetType().Name}");
                    }
                }
            }

            // The log of the old alias store. The program has one log now.
            var oldLog = Path.Combine(PrivateFile.Root, "mappings", "mappingstore.log");
            if (File.Exists(oldLog))
                File.Delete(oldLog);
        }

        private static void Encrypt(string plain, string text)
        {
            var path = Path.ChangeExtension(plain, PrivateFile.Extension);
            // A newer encrypted file means that only the deletion failed last time.
            if (!File.Exists(path) || File.GetLastWriteTimeUtc(path) < File.GetLastWriteTimeUtc(plain))
                PrivateFile.Write(path, text);
            if (PrivateFile.Read(path) is null)
                throw new IOException("The encrypted copy is missing.");
            File.Delete(plain);
        }

        private static string TextOfDialogue(string json)
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind == JsonValueKind.Object
                ? document.RootElement.GetProperty("Text").GetString() ?? ""
                : throw new JsonException("Not a dialogue.");
        }
    }
}
