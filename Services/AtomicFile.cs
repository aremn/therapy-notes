using System.IO;
using System.Text;

namespace AudioRecorderTrayApp.Services
{
    /// <summary>Replaces a file in one step, so a crash or a full disk leaves the old content readable.</summary>
    public static class AtomicFile
    {
        public static void WriteAllText(string path, string text, Encoding? encoding = null)
        {
            encoding ??= new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
            WriteAllBytes(path, [.. encoding.GetPreamble(), .. encoding.GetBytes(text)]);
        }

        public static void WriteAllBytes(string path, byte[] bytes)
        {
            var temporary = $"{path}.{Guid.NewGuid():N}.tmp";
            try
            {
                using (var stream = new FileStream(temporary, FileMode.CreateNew))
                {
                    stream.Write(bytes);
                    stream.Flush(flushToDisk: true);
                }

                File.Move(temporary, path, overwrite: true);
            }
            finally
            {
                File.Delete(temporary);
            }
        }
    }
}
