using System;
using System.Diagnostics;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;
using System.Collections.Generic;
using AudioRecorderTrayApp.Core;

namespace AudioRecorderTrayApp
{
    public static class TextUploader
    {
        /// <summary>The local id of the session and the id it has now.</summary>
        public static event Action<string, string>? AnalysisCompleted;
        public static event Action? AnalysisFailed;
        private static string Truncate(string? s, int max)
        {
            if (string.IsNullOrEmpty(s))
                return string.Empty;
            return s.Length <= max ? s : s.Substring(0, max) + "…";
        }

        private sealed class EncPayload
        {
            public string Ct { get; set; } = string.Empty;
            public string Nonce { get; set; } = string.Empty;
            public string Tag { get; set; } = string.Empty;
        }

        private static EncPayload EncryptString(string plaintext, byte[] key)
        {
            var nonce = RandomNumberGenerator.GetBytes(12);
            var tag = new byte[16];
            var pt = System.Text.Encoding.UTF8.GetBytes(plaintext ?? string.Empty);
            var ct = new byte[pt.Length];
            using var aes = new AesGcm(key, tagSizeInBytes: 16);
            aes.Encrypt(nonce, pt, ct, tag);
            return new EncPayload
            {
                Ct = Convert.ToBase64String(ct),
                Nonce = Convert.ToBase64String(nonce),
                Tag = Convert.ToBase64String(tag)
            };
        }

        public static async Task UploadAsync(string rawText, int durationSeconds, string localSessionId, string? remoteClientId)
        {
            var completed = false;
            try
            {
                var user = App.Supabase.Auth.CurrentUser;
                if (user == null)
                    throw new Exception("Пользователь не аутентифицирован.");
                if (string.IsNullOrWhiteSpace(rawText))
                    return;
                var anonymizedText = rawText;
                if (AppSettings.Current.NumberTranscriptForLLM)
                {
                    anonymizedText = NumberLines(anonymizedText);
                }

                var clientKey = await AppSettings.GetOrCreateClientKeyAsync();
                var enc = EncryptString(anonymizedText ?? string.Empty, clientKey);
                var payload = new
                {
                    payload_ct = enc.Ct,
                    payload_nonce = enc.Nonce,
                    payload_tag = enc.Tag,
                    duration_seconds = durationSeconds,
                    client_id = remoteClientId
                };
                var edgeFunctionUrl = App.SupabaseBaseUrl + "/functions/v1/submit-for-analysis";
                var byteLen = System.Text.Encoding.UTF8.GetByteCount(anonymizedText ?? string.Empty);
                Services.Logger.Info($"UploadAsync: url={edgeFunctionUrl} duration={durationSeconds} textBytes={byteLen}");
                var maxAttempts = 3;
                var delayMs = 2000;
                string? okBody = null;
                for (int attempt = 1; attempt <= maxAttempts; attempt++)
                {
                    using var httpClient = new HttpClient
                    {
                        Timeout = TimeSpan.FromMinutes(5)
                    };
                    httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", App.Supabase.Auth.CurrentSession!.AccessToken);
                    Services.Logger.Info($"UploadAsync attempt {attempt}/{maxAttempts}...");
                    try
                    {
                        var started = DateTime.UtcNow;
                        Services.Logger.Info($"UploadAsync HTTP POST begin at {started:O}");
                        var response = await httpClient.PostAsJsonAsync(edgeFunctionUrl, payload);
                        var ended = DateTime.UtcNow;
                        Services.Logger.Info($"UploadAsync HTTP POST end at {ended:O} took={(ended - started).TotalMilliseconds:F0}ms status={(int)response.StatusCode} {response.StatusCode}");
                        if ((int)response.StatusCode >= 500)
                        {
                            var body = await response.Content.ReadAsStringAsync();
                            Services.Logger.Warn($"UploadAsync server error {response.StatusCode}: {Truncate(body, 400)}");
                            if (attempt == maxAttempts)
                                throw new Exception($"Ошибка сервера: {response.StatusCode}");
                        }
                        else if (!response.IsSuccessStatusCode)
                        {
                            var errorBody = await response.Content.ReadAsStringAsync();
                            Services.Logger.Error($"UploadAsync failed: {response.StatusCode} {Truncate(errorBody, 600)}");
                            throw new Exception($"Ошибка сервера: {response.StatusCode}. {errorBody}");
                        }
                        else
                        {
                            okBody = await response.Content.ReadAsStringAsync();
                            break;
                        }
                    }
                    catch (TaskCanceledException tex)
                    {
                        Services.Logger.Warn($"UploadAsync timeout on attempt {attempt}: {tex.Message}");
                        if (attempt == maxAttempts)
                            throw;
                    }
                    catch (HttpRequestException hrex)
                    {
                        Services.Logger.Warn($"UploadAsync network error on attempt {attempt}: {hrex.Message}");
                        if (attempt == maxAttempts)
                            throw;
                    }

                    await Task.Delay(delayMs);
                    delayMs = Math.Min(delayMs * 2, 10000);
                }

                var sessionId = localSessionId;
                if (okBody == null)
                    throw new Exception("Не удалось получить ответ от сервера");
                Services.Logger.Info($"UploadAsync OK: response length={okBody.Length}");
                try
                {
                    using var doc = JsonDocument.Parse(okBody);
                    var root = doc.RootElement;
                    static string? GetAnyId(JsonElement e)
                    {
                        string? id = TryGetString(e, "transcriptionId") ?? TryGetString(e, "transcription_id") ?? TryGetString(e, "recording_id") ?? TryGetString(e, "id");
                        if (!string.IsNullOrWhiteSpace(id))
                            return id;
                        if (e.ValueKind == JsonValueKind.Object)
                        {
                            if (e.TryGetProperty("data", out var d))
                            {
                                id = TryGetString(d, "transcriptionId") ?? TryGetString(d, "transcription_id") ?? TryGetString(d, "recording_id") ?? TryGetString(d, "id");
                                if (!string.IsNullOrWhiteSpace(id))
                                    return id;
                            }

                            if (e.TryGetProperty("result", out var r))
                            {
                                id = TryGetString(r, "transcriptionId") ?? TryGetString(r, "transcription_id") ?? TryGetString(r, "recording_id") ?? TryGetString(r, "id");
                                if (!string.IsNullOrWhiteSpace(id))
                                    return id;
                            }
                        }

                        return null;
                    }

                    var remoteId = GetAnyId(root);
                    if (!string.IsNullOrWhiteSpace(remoteId))
                    {
                        Services.RemoteLinkStore.MoveToRemoteId(localSessionId, remoteId);
                        sessionId = remoteId;
                        Services.Logger.Info($"Session moved: local={localSessionId} -> remote={remoteId}");
                    }
                    else
                    {
                        Services.Logger.Warn($"UploadAsync: remote id not found in response; analytics will not auto-link to local session {localSessionId}");
                    }
                }
                catch (Exception ex)
                {
                    Services.Logger.Warn($"UploadAsync: session {localSessionId} keeps its local id: {ex.Message}");
                }

                System.Windows.Application.Current.Dispatcher.Invoke(() => new NotificationWindow("Анализ успешно завершен!").Show());
                completed = true;
                AnalysisCompleted?.Invoke(localSessionId, sessionId);
            }
            catch (Exception ex)when (AuthHelper.IsJwtExpiredError(ex))
            {
                await AuthHelper.HandleJwtExpiredAsync(ex);
            }
            catch (Exception ex)
            {
                Services.Logger.Error($"UploadAsync exception: {ex}");
                Debug.WriteLine($"!!! ОШИБКА ОТПРАВКИ ТЕКСТА: {ex}");
                System.Windows.Application.Current.Dispatcher.Invoke(() => new NotificationWindow($"Ошибка отправки: {ex.Message}").Show());
            }
            finally
            {
                if (!completed)
                    ReportFailure();
            }
        }

        public static void ReportFailure() => AnalysisFailed?.Invoke();

        private static string NumberLines(string input)
        {
            if (string.IsNullOrWhiteSpace(input))
                return input ?? string.Empty;
            var lines = input.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            var sb = new System.Text.StringBuilder(input.Length + lines.Length * 6);
            for (int i = 0; i < lines.Length; i++)
            {
                var line = lines[i].TrimEnd();
                if (line.Length == 0)
                    continue;
                if (System.Text.RegularExpressions.Regex.IsMatch(line, @"^\[\d+\]\s"))
                {
                    sb.AppendLine(line);
                }
                else
                {
                    sb.Append('[').Append(i).Append("] ").AppendLine(line);
                }
            }

            return sb.ToString();
        }

        private static string? TryGetString(JsonElement root, string name)
        {
            if (root.ValueKind != JsonValueKind.Object)
                return null;
            if (!root.TryGetProperty(name, out var v))
                return null;
            return v.ValueKind == JsonValueKind.String ? v.GetString() : v.ToString();
        }
    }
}
