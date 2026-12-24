using System.Net.Http;
using System.Text.RegularExpressions;
using AudioRecorderTrayApp.Core;
using AudioRecorderTrayApp.Services;

namespace AudioRecorderTrayApp
{
    /// <summary>Sends a saved session for analysis and tells the windows how it went.</summary>
    public static class TextUploader
    {
        private static readonly AnalysisApi Api = new(
            new HttpClient { Timeout = TimeSpan.FromMinutes(5) }, firstDelay: TimeSpan.FromSeconds(2));

        /// <summary>The local id of the session and the id it has now.</summary>
        public static event Action<string, string>? AnalysisCompleted;
        public static event Action? AnalysisFailed;

        public static async Task UploadAsync(string text, int durationSeconds, string localSessionId, string? remoteClientId)
        {
            try
            {
                var signIn = App.Supabase.Auth.CurrentSession ?? throw new InvalidOperationException("Пользователь не аутентифицирован.");
                var remoteId = await Api.SubmitAsync(
                    App.SupabaseBaseUrl + "/functions/v1/submit-for-analysis",
                    signIn.AccessToken!,
                    NumberLines(text),
                    await AppSettings.GetOrCreateClientKeyAsync(),
                    durationSeconds,
                    remoteClientId);
                var sessionId = MoveToRemoteId(localSessionId, remoteId);
                Notify("Анализ успешно завершен!");
                AnalysisCompleted?.Invoke(localSessionId, sessionId);
            }
            catch (SignInExpiredException)
            {
                if (AuthHelper.SignInAgain())
                    await UploadAsync(text, durationSeconds, localSessionId, remoteClientId);
                else
                    ReportFailure();
            }
            catch (Exception ex)
            {
                Logger.Error($"Session {localSessionId} was not sent: {ex}");
                Notify($"Ошибка отправки: {ex.Message}");
                ReportFailure();
            }
        }

        public static void ReportFailure() => AnalysisFailed?.Invoke();

        /// <summary>Returns the id the session has now. It stays readable under its local id if it cannot be moved.</summary>
        private static string MoveToRemoteId(string localId, string? remoteId)
        {
            if (remoteId == null)
            {
                Logger.Warn($"The server gave no id, session {localId} keeps its local one");
                return localId;
            }

            try
            {
                RemoteLinkStore.MoveToRemoteId(localId, remoteId);
                return remoteId;
            }
            catch (Exception ex)
            {
                Logger.Error($"Session {localId} keeps its local id: {ex.Message}");
                return localId;
            }
        }

        private static void Notify(string text) =>
            System.Windows.Application.Current.Dispatcher.Invoke(() => new NotificationWindow(text).Show());

        /// <summary>The report refers to lines by these numbers.</summary>
        internal static string NumberLines(string text) =>
            string.Concat(text.ReplaceLineEndings("\n").Split('\n')
                .Select((line, number) => (Text: line.TrimEnd(), Number: number))
                .Where(line => line.Text.Length > 0)
                .Select(line => (Regex.IsMatch(line.Text, @"^\[\d+\]\s") ? line.Text : $"[{line.Number}] {line.Text}") + Environment.NewLine));
    }
}
