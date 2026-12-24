using System.Threading;
using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Input;
using System.Windows;
using System.Security.Cryptography;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Postgrest.Attributes;
using Postgrest.Models;

namespace AudioRecorderTrayApp
{
    public class AppConfiguration
    {
        public HotkeySettings Hotkey { get; set; } = new HotkeySettings();
        public string Theme { get; set; } = "Системная";
        public string? SelectedMicrophoneId { get; set; }
        public double MicrophoneVolume { get; set; } = 1.0;
        public double SystemVolume { get; set; } = 1.0;
        public bool AutoRecordOnCall { get; set; } = false;
        public System.Windows.Point? IndicatorPosition { get; set; }
        public bool EncryptMetadata { get; set; } = true;
        public string? ProtectedClientKey { get; set; }

        [JsonIgnore]
        public bool EncryptAudio => true;

        [JsonIgnore]
        public bool RedactTranscripts => true;
        public bool VerboseTranscriberLogging { get; set; } = false;

        [JsonIgnore]
        public bool NatashaWholeText => true;

        [JsonIgnore]
        public bool NumberTranscriptForLLM => true;

        public string PythonPath { get; set; } = ".venv\\Scripts\\python.exe";
        public string NatashaScript { get; set; } = "natasha_redact.py";
        public string EnhancerScript { get; set; } = "enhancer.py";
        public string? SelectedClientId { get; set; }
    }

    public class HotkeySettings
    {
        public Key Key { get; set; } = Key.F2;
        public ModifierKeys Modifiers { get; set; } = ModifierKeys.Control | ModifierKeys.Shift;
    }

    public static class AppSettings
    {
        public static event Action<HotkeySettings>? HotkeyChanged;
        private static readonly string _filePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AudioRecorderTrayApp", "settings.json");
        public static AppConfiguration Current { get; private set; } = new AppConfiguration();

        private static byte[]? _clientKey;
        public static void Load() => Current = Read(_filePath);

        internal static AppConfiguration Read(string path)
        {
            if (!File.Exists(path))
                return new AppConfiguration();
            try
            {
                return JsonSerializer.Deserialize<AppConfiguration>(File.ReadAllText(path)) ?? new AppConfiguration();
            }
            catch (JsonException ex)
            {
                // The file also holds the client key, so the next save must not replace it.
                var copy = $"{path}.{DateTime.Now:yyyyMMdd-HHmmss}.broken";
                File.Move(path, copy);
                Services.Logger.Error($"Settings were unreadable and moved to {copy}: {ex.Message}");
                return new AppConfiguration();
            }
        }

        public static void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_filePath)!);
                Services.AtomicFile.WriteAllText(_filePath, JsonSerializer.Serialize(Current));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Services.Logger.Error($"Settings were not saved: {ex.Message}");
            }
        }

        public static void SaveAndNotifyHotkey(HotkeySettings newHotkey)
        {
            Current.Hotkey = newHotkey;
            Save();
            HotkeyChanged?.Invoke(Current.Hotkey);
        }

        private static readonly SemaphoreSlim _clientKeyLock = new(1, 1);

        /// <summary>The key that encrypts uploads. It is kept only after the server has it, or the server could not read them.</summary>
        public static async Task<byte[]> GetOrCreateClientKeyAsync()
        {
            await _clientKeyLock.WaitAsync();
            try
            {
                return _clientKey ??= ReadClientKey() ?? await CreateClientKeyAsync();
            }
            finally
            {
                _clientKeyLock.Release();
            }
        }

        private static byte[]? ReadClientKey()
        {
            if (string.IsNullOrEmpty(Current.ProtectedClientKey))
                return null;
            try
            {
                return ProtectedData.Unprotect(Convert.FromBase64String(Current.ProtectedClientKey), null, DataProtectionScope.CurrentUser);
            }
            catch (Exception ex) when (ex is CryptographicException or FormatException)
            {
                // Windows can only decrypt it for the account that saved it.
                Services.Logger.Error($"The saved client key is unreadable, a new one will be created: {ex.Message}");
                return null;
            }
        }

        private static async Task<byte[]> CreateClientKeyAsync()
        {
            var session = App.Supabase.Auth.CurrentSession ?? throw new InvalidOperationException("Пользователь не аутентифицирован для получения ключа.");
            var key = RandomNumberGenerator.GetBytes(32);
            using var http = new HttpClient();
            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
            var response = await http.PostAsJsonAsync(App.SupabaseBaseUrl + "/functions/v1/save-client-key", new { clientKeyBase64 = Convert.ToBase64String(key) });
            response.EnsureSuccessStatusCode();
            Current.ProtectedClientKey = Convert.ToBase64String(ProtectedData.Protect(key, null, DataProtectionScope.CurrentUser));
            Save();
            return key;
        }
    }

    [Table("profiles")]
    public class Profile : BaseModel
    {
        [PrimaryKey("id")]
        public Guid Id { get; set; }

        [Column("client_key")]
        public string? ClientKey { get; set; }
    }
}
