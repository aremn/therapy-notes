using System.Text.Json;
using AudioRecorderTrayApp.Models;

namespace AudioRecorderTrayApp.Services
{
    /// <summary>Gets the analysis of a session from this computer or from the server.</summary>
    public static class AnalysisReports
    {
        private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(5);
        private const int PollAttempts = 12;

        private static readonly JsonSerializerOptions Options = new()
        {
            PropertyNameCaseInsensitive = true,
            Converters = { new FlexibleStringListConverter() }
        };

        /// <summary>Returns null if the analysis is still not ready after a minute.</summary>
        public static async Task<AnalysisReport?> WaitAsync(string sessionId, CancellationToken cancellation)
        {
            if (LoadSaved(sessionId) is { } saved)
                return saved;
            for (var attempt = 0; attempt < PollAttempts; attempt++)
            {
                if (attempt > 0)
                    await Task.Delay(PollInterval, cancellation);
                if (await FetchAsync(sessionId, cancellation) is { } fetched)
                    return fetched;
            }
            return null;
        }

        /// <summary>Reads a report and puts the names back. The saved copy keeps the aliases.</summary>
        public static AnalysisReport? Parse(string json, Dictionary<string, string>? names) =>
            JsonSerializer.Deserialize<AnalysisReport>(MappingUtils.ApplyReverseMappingToJson(json, names), Options);

        private static AnalysisReport? LoadSaved(string sessionId)
        {
            try
            {
                var remoteId = RemoteLinkStore.Load(sessionId);
                var json = AnalysisStore.Load(string.IsNullOrWhiteSpace(remoteId) ? sessionId : remoteId);
                if (string.IsNullOrWhiteSpace(json))
                    return null;
                using var document = JsonDocument.Parse(json);
                // The answer to the upload, not a report.
                if (document.RootElement.TryGetProperty("success", out _))
                    return null;
                return Parse(json, MappingStore.Load(sessionId));
            }
            catch (Exception ex)
            {
                Logger.Error($"The saved analysis of {sessionId} cannot be read: {ex.Message}");
                return null;
            }
        }

        private static async Task<AnalysisReport?> FetchAsync(string sessionId, CancellationToken cancellation)
        {
            if (!Guid.TryParse(sessionId, out var id))
                return null;
            try
            {
                var row = await App.Supabase.From<TranscriptionReport>()
                    .Select("id, analysis_report_json")
                    .Filter("id", Postgrest.Constants.Operator.Equals, id.ToString())
                    .Single(cancellation);
                if (row?.Report?.ToString(Newtonsoft.Json.Formatting.None) is not { Length: > 0 } json)
                    return null;
                var report = Parse(json, MappingStore.Load(sessionId));
                if (report != null)
                    AnalysisStore.Save(sessionId, json);
                return report;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                Logger.Warn($"The analysis of {sessionId} was not received: {ex.Message}");
                return null;
            }
        }
    }
}
