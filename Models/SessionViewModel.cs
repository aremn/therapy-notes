namespace AudioRecorderTrayApp
{
    public sealed class SessionViewModel
    {
        public string Id { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string CreatedAtLocal { get; set; } = string.Empty;
        public int DurationSeconds { get; set; }
    }
}
