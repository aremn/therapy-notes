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
                using var timeout = new CancellationTokenSource(Limit);
                var enhanced = await PythonService.RunScriptAsync(AppSettings.Current.EnhancerScript, input, timeout.Token);
                return enhanced.Length > 0 ? enhanced : text;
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
    }
}
