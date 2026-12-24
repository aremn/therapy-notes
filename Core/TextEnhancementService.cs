using System.Diagnostics;
using System.IO;
using System.Text;
using AudioRecorderTrayApp.Services;

namespace AudioRecorderTrayApp.Core
{
    public static class TextEnhancementService
    {
        private static readonly TimeSpan Limit = TimeSpan.FromMinutes(5);

        /// <summary>Corrects recognition mistakes. The report does not depend on it, so a failure returns the same text.</summary>
        public static async Task<string> EnhanceAsync(string text)
        {
            var input = Path.GetTempFileName();
            try
            {
                await File.WriteAllTextAsync(input, text, Encoding.UTF8);
                var script = Path.Combine(AppContext.BaseDirectory, AppSettings.Current.EnhancerScript);
                var start = new ProcessStartInfo(PythonService.GetPythonPath())
                {
                    ArgumentList = { "-X", "utf8", script, input },
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8,
                    CreateNoWindow = true
                };
                return await RunAsync(start, Limit) ?? text;
            }
            catch (Exception ex)
            {
                Logger.Error($"The text was not enhanced: {ex}");
                return text;
            }
            finally
            {
                File.Delete(input);
            }
        }

        /// <summary>Returns what the program printed, or null if it failed or ran longer than the limit.</summary>
        internal static async Task<string?> RunAsync(ProcessStartInfo start, TimeSpan limit)
        {
            using var process = Process.Start(start) ?? throw new InvalidOperationException("The enhancer did not start.");
            var output = process.StandardOutput.ReadToEndAsync();
            var errors = process.StandardError.ReadToEndAsync();
            using var timeout = new CancellationTokenSource(limit);
            try
            {
                await process.WaitForExitAsync(timeout.Token);
            }
            catch (OperationCanceledException)
            {
                process.Kill(entireProcessTree: true);
                Logger.Warn($"The enhancer was stopped after {limit.TotalSeconds:0} s");
                return null;
            }

            var text = (await output).Trim();
            Logger.Info($"Enhancer: exit code {process.ExitCode}, {text.Length} characters. {(await errors).Trim()}");
            return process.ExitCode == 0 && text.Length > 0 ? text : null;
        }
    }
}
