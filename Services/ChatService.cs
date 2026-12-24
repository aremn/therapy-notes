using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using AudioRecorderTrayApp.Models;

namespace AudioRecorderTrayApp.Services
{
    public static class ChatService
    {
        private static readonly HttpClient _httpClient = new();
        private class ChatRequest
        {
            public string transcriptionId { get; set; } = string.Empty;
            public string userQuestion { get; set; } = string.Empty;
        }

        private class ChatResponse
        {
            public string? answer { get; set; }
            public string? error { get; set; }
        }

        public static async Task<List<ChatMessage>> LoadHistoryAsync(string sessionId)
        {
            if (!Guid.TryParse(sessionId, out var id))
                return [];
            var response = await App.Supabase.From<ChatMessageDto>()
                .Select("role, content")
                .Filter("transcription_id", Postgrest.Constants.Operator.Equals, id.ToString())
                .Order("created_at", Postgrest.Constants.Ordering.Ascending)
                .Get();
            var names = MappingStore.Load(sessionId);
            return response.Models
                .Select(row => new ChatMessage { IsMine = row.Role == "user", Text = MappingUtils.ApplyReverseMapping(row.Content, names) })
                .ToList();
        }

        /// <summary>Asks about a session. Names in the question leave this computer as aliases, and the answer gets them back.</summary>
        public static async Task<string?> AskAboutAnalysisAsync(string sessionId, string question)
        {
            if (App.Supabase.Auth.CurrentSession?.AccessToken == null)
            {
                throw new InvalidOperationException("Пользователь не авторизован.");
            }

            var aliases = MappingStore.Load(sessionId) ?? new Dictionary<string, string>();
            var mapping = AnonymizationService.Mapping.FromAliases(aliases);
            mapping.ReserveAliasesOf(DialogueStore.Load(sessionId) ?? string.Empty);
            question = AnonymizationService.ReplaceKnown(question, mapping);
            question = await AnonymizationService.ApplyNatashaAndBuildMappingAsync(question, mapping);
            var known = aliases.Count;
            foreach (var (original, alias) in mapping.Map)
                aliases.TryAdd(alias, original);
            if (aliases.Count > known)
                MappingStore.Save(sessionId, aliases);
            var edgeFunctionUrl = App.SupabaseBaseUrl + "/functions/v1/query-analysis-report";
            var request = new HttpRequestMessage(HttpMethod.Post, edgeFunctionUrl);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", App.Supabase.Auth.CurrentSession.AccessToken);
            request.Content = JsonContent.Create(new ChatRequest { transcriptionId = sessionId, userQuestion = question });
            var response = await _httpClient.SendAsync(request);
            if (!response.IsSuccessStatusCode)
            {
                var errorBody = await response.Content.ReadAsStringAsync();
                throw new HttpRequestException($"Ошибка сервера ({response.StatusCode}): {errorBody}");
            }

            var responseBody = await response.Content.ReadFromJsonAsync<ChatResponse>();
            if (!string.IsNullOrEmpty(responseBody?.error))
            {
                throw new Exception($"Ошибка от ассистента: {responseBody.error}");
            }

            return responseBody?.answer is { } answer ? MappingUtils.ApplyReverseMapping(answer, aliases) : null;
        }
    }
}
