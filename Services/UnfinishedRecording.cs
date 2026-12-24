using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

namespace AudioRecorderTrayApp.Services
{
    /// <summary>
    /// A note on the disk that a recording has no transcript yet. It is written when the recording starts, so the
    /// session survives an exit, a crash or a restart of Windows. The open file shows other copies of the program
    /// that somebody is working on it.
    /// </summary>
    public sealed class UnfinishedRecording : IDisposable
    {
        private const string Folder = "unfinished";
        private readonly string _path;
        private readonly FileStream _claim;

        public RecordedAudio Audio { get; }

        private UnfinishedRecording(string path, RecordedAudio audio, FileStream claim) => (_path, Audio, _claim) = (path, audio, claim);

        public static UnfinishedRecording Begin(RecordedAudio audio)
        {
            var path = PrivateFile.PathOf(Folder, Guid.NewGuid().ToString("N"));
            PrivateFile.Write(path, JsonSerializer.Serialize(audio));
            return new UnfinishedRecording(path, audio, Claim(path));
        }

        /// <summary>Recordings that an earlier run left. The ones in use by another copy are not included.</summary>
        public static List<UnfinishedRecording> TakeAll()
        {
            var taken = new List<UnfinishedRecording>();
            var folder = Path.Combine(PrivateFile.Root, Folder);
            if (!Directory.Exists(folder))
                return taken;
            foreach (var path in Directory.GetFiles(folder, "*" + PrivateFile.Extension))
            {
                try
                {
                    var audio = JsonSerializer.Deserialize<RecordedAudio>(PrivateFile.Read(path) ?? throw new FileNotFoundException(null, path))!;
                    taken.Add(new UnfinishedRecording(path, audio, Claim(path)));
                }
                catch (Exception ex) when (ex is IOException or CryptographicException or JsonException)
                {
                    Logger.Warn($"The unfinished recording {path} was not taken: {ex.Message}");
                }
            }

            return taken.OrderBy(recording => recording.Audio.StartedAtUtc).ToList();
        }

        private static FileStream Claim(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.None);

        /// <summary>The transcript is saved, so the audio is not needed any more.</summary>
        public void Finish() => Delete(_path, Audio.MicPath, Audio.SystemPath);

        /// <summary>Another try would give the same result, so the next start leaves the recording alone.</summary>
        public void KeepAudioOnly() => Delete(_path);

        // The note goes first, because the next start must not look for audio that is already deleted.
        private void Delete(params string[] paths)
        {
            Dispose();
            foreach (var path in paths)
            {
                try
                {
                    File.Delete(path);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    Logger.Error($"{path} was not deleted: {ex.Message}");
                }
            }
        }

        public void Dispose() => _claim.Dispose();
    }
}
