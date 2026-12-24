namespace AudioRecorderTrayApp.Services
{
    /// <summary>Gives a sent session the id the server knows it by.</summary>
    public static class SessionMove
    {
        public static event Action<string, string>? Moved;

        /// <summary>
        /// Everything is copied before the list points to the new id, so if a step fails the session stays
        /// readable under its local id. The local copies hold real names, so they are deleted.
        /// </summary>
        public static void ToRemoteId(string localId, string remoteId)
        {
            MappingStore.Save(remoteId, MappingStore.Load(localId) ?? throw Unreadable("names", localId));
            DialogueStore.Save(remoteId, DialogueStore.Load(localId) ?? throw Unreadable("text", localId));
            SegmentsStore.Save(remoteId, SegmentsStore.Load(localId) ?? throw Unreadable("segments", localId));
            if (AnalysisStore.Load(localId) is { Length: > 0 } analysis)
                AnalysisStore.Save(remoteId, analysis);
            SessionStore.ChangeId(localId, remoteId);
            Moved?.Invoke(localId, remoteId);

            MappingStore.Delete(localId);
            DialogueStore.Delete(localId);
            SegmentsStore.Delete(localId);
            AnalysisStore.Delete(localId);
        }

        private static InvalidOperationException Unreadable(string part, string id) =>
            new($"The {part} of session {id} cannot be read, so it keeps its local id.");
    }
}
