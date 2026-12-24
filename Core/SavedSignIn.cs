using System.Text.Json;
using AudioRecorderTrayApp.Services;
using Supabase.Gotrue;
using Supabase.Gotrue.Interfaces;

namespace AudioRecorderTrayApp.Core
{
    /// <summary>
    /// Keeps the sign-in between starts. The client calls it after every sign-in and every refresh, because
    /// a refresh token works only once and the old one cannot open the next start.
    /// </summary>
    public sealed class SavedSignIn : IGotrueSessionPersistence<Session>
    {
        private static string FilePath => PrivateFile.PathOf("", "session");

        public void SaveSession(Session session) => PrivateFile.Write(FilePath, JsonSerializer.Serialize(session));

        /// <summary>
        /// Keeps the file. The client also calls this when a start has no network, and the program has no sign-out.
        /// A sign-in that is no longer accepted is replaced by the next one.
        /// </summary>
        public void DestroySession()
        {
        }

        public Session? LoadSession()
        {
            try
            {
                return PrivateFile.Read(FilePath) is { } json ? JsonSerializer.Deserialize<Session>(json) : null;
            }
            catch (Exception ex)
            {
                // The user signs in again.
                Logger.Warn($"The saved sign-in cannot be read: {ex.Message}");
                return null;
            }
        }
    }
}
