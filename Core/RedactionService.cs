using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using AudioRecorderTrayApp.Services;

namespace AudioRecorderTrayApp
{
    public static class RedactionService
    {
        /// <summary>
        /// Marks personal data as "[KIND: original]". The caller uploads the result, so this method
        /// throws when the redaction fails and never returns the original text instead.
        /// </summary>
        public static async Task<string> RedactAsync(string text, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(text))
                return text;

            var scriptPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "natasha_redact.py");
            var inputFile = Path.Combine(Path.GetTempPath(), $"natasha_input_{Guid.NewGuid():N}.txt");
            string? result;
            try
            {
                await File.WriteAllTextAsync(inputFile, text, ct);
                result = await PythonService.RunScriptAsync(scriptPath, $"\"{inputFile}\"");
            }
            finally
            {
                File.Delete(inputFile);
            }

            result = result?.Replace("\uFFFD", string.Empty).Trim();
            if (string.IsNullOrEmpty(result))
                throw new InvalidOperationException("PII redaction failed. The text was not sent.");
            return result;
        }
    }
}
