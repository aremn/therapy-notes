using AudioRecorderTrayApp.Services;

namespace AudioRecorderTrayApp
{
    public sealed class SessionViewModel(SessionStore.SessionMeta session)
    {
        public string Id { get; } = session.Id;
        public string CreatedAtLocal { get; } = session.CreatedAtUtc.ToLocalTime().ToString("dd.MM.yyyy HH:mm");
        public string Title { get; set; } = session.Title ?? $"Сессия {session.CreatedAtUtc.ToLocalTime():dd.MM.yyyy HH:mm}";
        public int DurationSeconds { get; } = session.DurationSeconds;
    }
}
