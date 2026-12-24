using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace AudioRecorderTrayApp.Services
{
    /// <summary>Runs the Python scripts that are shipped next to the application.</summary>
    public static class PythonService
    {
        /// <summary>Returns what the script printed. Throws if it failed; stops it if the operation is cancelled.</summary>
        public static Task<string> RunScriptAsync(string script, string argument, CancellationToken ct = default)
        {
            var directory = AppContext.BaseDirectory;
            return RunAsync(new ProcessStartInfo(FindPython())
            {
                ArgumentList = { "-X", "utf8", Path.Combine(directory, script), argument },
                WorkingDirectory = directory
            }, ct);
        }

        internal static async Task<string> RunAsync(ProcessStartInfo start, CancellationToken ct)
        {
            start.RedirectStandardOutput = true;
            start.RedirectStandardError = true;
            start.StandardOutputEncoding = Encoding.UTF8;
            start.StandardErrorEncoding = Encoding.UTF8;
            start.CreateNoWindow = true;

            ct.ThrowIfCancellationRequested();
            var watch = Stopwatch.StartNew();
            using var process = Process.Start(start) ?? throw new InvalidOperationException($"{start.FileName} did not start.");
            var output = process.StandardOutput.ReadToEndAsync();
            var errors = process.StandardError.ReadToEndAsync();
            try
            {
                await process.WaitForExitAsync(ct);
            }
            catch (OperationCanceledException)
            {
                process.Kill(entireProcessTree: true);
                // Until it is gone, its input file cannot be deleted.
                await process.WaitForExitAsync(CancellationToken.None);
                throw;
            }

            var messages = (await errors).Trim();
            Logger.Info($"{string.Join(' ', start.ArgumentList)}: exit code {process.ExitCode} after {watch.Elapsed.TotalSeconds:0.0} s. {messages}");
            if (process.ExitCode != 0)
                throw new InvalidOperationException($"The script failed with exit code {process.ExitCode}: {messages}");
            return (await output).Trim();
        }

        private static string FindPython()
        {
            var configured = AppSettings.Current.PythonPath;
            foreach (var directory in new[] { Environment.CurrentDirectory, AppContext.BaseDirectory })
            {
                var path = Path.Combine(directory, configured);
                if (File.Exists(path))
                    return path;
            }

            var embedded = Path.Combine(AppContext.BaseDirectory, "python-embedded", "python.exe");
            return File.Exists(embedded)
                ? embedded
                : throw new FileNotFoundException($"Python was not found, neither at {configured} nor at {embedded}.");
        }
    }
}
