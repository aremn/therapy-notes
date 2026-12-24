using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AudioRecorderTrayApp.Services;

namespace AudioRecorderTrayApp.Core
{
    /// <summary>The server no longer accepts the sign-in.</summary>
    public sealed class SignInExpiredException() : Exception("Срок входа истёк. Войдите снова.");

    /// <summary>Sends redacted text for analysis, encrypted with the client key.</summary>
    public sealed class AnalysisApi(HttpClient http, TimeSpan firstDelay)
    {
        private const int Attempts = 3;
        private static readonly string[] IdNames = ["transcriptionId", "transcription_id", "recording_id", "id"];

        /// <summary>
        /// Returns the id the server gave the session, or null if the answer has none.
        /// Network errors and server errors are tried again, a refusal is not.
        /// </summary>
        public async Task<string?> SubmitAsync(string url, string accessToken, string text, byte[] key, int durationSeconds, string? clientId)
        {
            var payload = Encrypt(text, key, durationSeconds, clientId);
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(payload) };
                    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
                    using var response = await http.SendAsync(request);
                    if (response.StatusCode == HttpStatusCode.Unauthorized)
                        throw new SignInExpiredException();
                    var body = await response.Content.ReadAsStringAsync();
                    if (response.IsSuccessStatusCode)
                        return FindId(body);
                    Logger.Error($"The analysis server answered {(int)response.StatusCode}: {body[..Math.Min(body.Length, 400)]}");
                    if ((int)response.StatusCode < 500 || attempt == Attempts)
                        throw new InvalidOperationException($"Ошибка сервера: {(int)response.StatusCode}");
                }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && attempt < Attempts)
                {
                    Logger.Warn($"Attempt {attempt} to send the session failed: {ex.Message}");
                }

                await Task.Delay(firstDelay * attempt);
            }
        }

        private static Dictionary<string, object?> Encrypt(string text, byte[] key, int durationSeconds, string? clientId)
        {
            var nonce = RandomNumberGenerator.GetBytes(12);
            var plain = Encoding.UTF8.GetBytes(text);
            var encrypted = new byte[plain.Length];
            var tag = new byte[16];
            using var aes = new AesGcm(key, tag.Length);
            aes.Encrypt(nonce, plain, encrypted, tag);
            return new()
            {
                ["payload_ct"] = Convert.ToBase64String(encrypted),
                ["payload_nonce"] = Convert.ToBase64String(nonce),
                ["payload_tag"] = Convert.ToBase64String(tag),
                ["duration_seconds"] = durationSeconds,
                ["client_id"] = clientId
            };
        }

        /// <summary>The id is at the top of the answer or inside "data" or "result".</summary>
        private static string? FindId(string body)
        {
            try
            {
                using var document = JsonDocument.Parse(body);
                var root = document.RootElement;
                return IdIn(root) ?? IdIn(Child(root, "data")) ?? IdIn(Child(root, "result"));
            }
            catch (JsonException ex)
            {
                // The server accepted the session, so it must not be sent again.
                Logger.Error($"The answer of the analysis server is not JSON: {ex.Message}");
                return null;
            }
        }

        private static string? IdIn(JsonElement? element) =>
            IdNames.Select(name => Child(element, name)?.ToString()).FirstOrDefault(id => !string.IsNullOrWhiteSpace(id));

        private static JsonElement? Child(JsonElement? element, string name) =>
            element is { ValueKind: JsonValueKind.Object } parent && parent.TryGetProperty(name, out var child) ? child : null;
    }
}
