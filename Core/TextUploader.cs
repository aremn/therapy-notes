using System.Collections.Concurrent;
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

        private static readonly ConcurrentDictionary<string, bool> Sending = new();

        /// <summary>The local id of the session and the id it has now.</summary>
        public static event Action<string, string>? AnalysisCompleted;
        public static event Action<string>? AnalysisFailed;

        /// <summary>Call it before the work on a session starts. False if the session is already being sent.</summary>
        public static bool TryBegin(string localSessionId) => Sending.TryAdd(localSessionId, true);

        public static bool IsSending(string sessionId) => Sending.ContainsKey(sessionId);

        public static async Task UploadAsync(string text, int durationSeconds, string localSessionId, string? remoteClientId)
        {
            var account = App.Supabase.Auth.CurrentSession?.User?.Id;
            try
            {
                var signIn = App.Supabase.Auth.CurrentSession ?? throw new InvalidOperationException("Пользователь не аутентифицирован.");
                if (!SessionStore.MayBeSentBy(signIn.User?.Id, localSessionId))
                    throw new InvalidOperationException("Сессия записана под другим аккаунтом.");
                var remoteId = await Api.SubmitAsync(
                    App.SupabaseBaseUrl + "/functions/v1/submit-for-analysis",
                    signIn.AccessToken!,
                    NumberLines(text),
                    await AppSettings.GetOrCreateClientKeyAsync(),
                    durationSeconds,
                    remoteClientId);
                var sessionId = MarkAsSent(localSessionId, remoteId);
                Sending.TryRemove(localSessionId, out _);
                Notify("Анализ успешно завершен!");
                AnalysisCompleted?.Invoke(localSessionId, sessionId);
            }
            catch (SignInExpiredException)
            {
                var signedIn = AuthHelper.SignInAgain();
                if (signedIn && App.Supabase.Auth.CurrentSession?.User?.Id != account)
                {
                    Notify("Вы вошли под другим аккаунтом. Сессия не отправлена.");
                    signedIn = false;
                }

                if (signedIn)
                    await UploadAsync(text, durationSeconds, localSessionId, remoteClientId);
                else
                    ReportFailure(localSessionId);
            }
            catch (Exception ex)
            {
                Logger.Error($"Session {localSessionId} was not sent: {ex}");
                Notify($"Ошибка отправки: {ex.Message}");
                ReportFailure(localSessionId);
            }
        }

        public static void ReportFailure(string localSessionId)
        {
            Sending.TryRemove(localSessionId, out _);
            AnalysisFailed?.Invoke(localSessionId);
        }

        /// <summary>Returns the id the session has now. It stays readable under its local id if it cannot be moved.</summary>
        private static string MarkAsSent(string localId, string? remoteId)
        {
            try
            {
                SessionStore.MarkUploaded(localId);
                if (remoteId == null)
                {
                    Logger.Warn($"The server gave no id, session {localId} keeps its local one");
                    return localId;
                }

                SessionMove.ToRemoteId(localId, remoteId);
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

        /// <summary>The report refers to lines by these numbers. Empty lines are not shown, so they get none.</summary>
        internal static string NumberLines(string text) =>
            string.Concat(text.ReplaceLineEndings("\n").Split('\n')
                .Select(line => line.TrimEnd())
                .Where(line => line.Length > 0)
                .Select((line, number) => (Regex.IsMatch(line, @"^\[\d+\]\s") ? line : $"[{number}] {line}") + Environment.NewLine));
    }
}
