using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AudioRecorderTrayApp.Models;
using AudioRecorderTrayApp.Core;

namespace AudioRecorderTrayApp.Services
{
    /// <summary>The model may have missed quiet speech, so the audio stays for the user to decide.</summary>
    public sealed class NoSpeechException(RecordedAudio audio)
        : Exception($"В записи не распознана речь. Аудио осталось в папке {System.IO.Path.GetDirectoryName(audio.MicPath)}");

    public static class UploadOrchestrator
    {
        public sealed class Output
        {
            public List<SpeakerSegment> Segments { get; set; } = new();
            public string PlainText { get; set; } = string.Empty;
            public AnonymizationService.Mapping Mapping { get; set; } = new();
            public int DurationSeconds { get; set; }
            public string Id { get; set; } = string.Empty;
        }

        public static async Task<Output> ProcessAndUploadAsync(RecordedAudio audio, CancellationToken ct = default)
        {
            var therapist = await TranscriptionService.TranscribeFileToSegmentsAsync(audio.MicPath, "therapist", ct);
            var client = await TranscriptionService.TranscribeFileToSegmentsAsync(audio.SystemPath, "client", ct);
            if (therapist.Count + client.Count == 0)
                throw new NoSpeechException(audio);
            Logger.Info($"Anonymization start: therapistSegs={therapist.Count} clientSegs={client.Count}");
            var pipeline = await ClientPipeline.BuildAsync(therapist, client, ct);
            Logger.Info($"Anonymization done: textLen={pipeline.PlainText.Length} mapCount={pipeline.Mapping.Map.Count}");
            var lastEnd = 0.0;
            foreach (var s in pipeline.Segments)
                if (s.End > lastEnd)
                    lastEnd = s.End;
            var duration = audio.DurationSeconds > 0 ? audio.DurationSeconds : (int)Math.Round(lastEnd);
            return SaveAndUpload(audio.SessionId, audio.AccountId, pipeline, duration, "Сессия", audio.Client, audio.StartedAtUtc);
        }

        public static async Task<Output> ProcessAndUploadTextAsync(string rawText, CancellationToken ct = default)
        {
            Logger.Info("Starting text processing pipeline.");
            var client = CurrentClientService.CurrentClient;
            var segments = ParseText(rawText);
            Logger.Info($"Parsed the text into {segments.Count} speaker segments.");
            var therapistSegments = segments.Where(s => s.Speaker == "therapist").ToList();
            var clientSegments = segments.Where(s => s.Speaker == "client").ToList();
            Logger.Info($"Anonymization start: therapistSegs={therapistSegments.Count} clientSegs={clientSegments.Count}");
            var pipeline = await ClientPipeline.BuildAsync(therapistSegments, clientSegments, ct);
            Logger.Info($"Anonymization done: textLen={pipeline.PlainText.Length} mapCount={pipeline.Mapping.Map.Count}");
            return SaveAndUpload(Guid.NewGuid(), App.Supabase.Auth.CurrentSession?.User?.Id, pipeline, segments.Count * SecondsPerLine, "Сессия (текст)", client, DateTime.UtcNow);
        }

        /// <summary>A text has no times, so every line gets the same length.</summary>
        private const int SecondsPerLine = 5;

        internal static List<SpeakerSegment> ParseText(string rawText)
        {
            var segments = new List<SpeakerSegment>();
            var lines = rawText.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var line in lines)
            {
                var trimmedLine = line.Trim();
                string speaker = "unknown";
                string content = trimmedLine;
                var lowerTrimmedLine = trimmedLine.ToLowerInvariant();
                if (lowerTrimmedLine.StartsWith("therapist:") || lowerTrimmedLine.StartsWith("терапевт:") || lowerTrimmedLine.StartsWith("them:"))
                {
                    speaker = "therapist";
                    content = trimmedLine.Substring(trimmedLine.IndexOf(':') + 1).Trim();
                }
                else if (lowerTrimmedLine.StartsWith("client:") || lowerTrimmedLine.StartsWith("клиент:") || lowerTrimmedLine.StartsWith("me:"))
                {
                    speaker = "client";
                    content = trimmedLine.Substring(trimmedLine.IndexOf(':') + 1).Trim();
                }
                else
                {
                    Logger.Warn($"Line does not specify speaker, skipping it");
                }

                if (speaker != "unknown")
                {
                    var start = segments.Count * SecondsPerLine;
                    segments.Add(new SpeakerSegment { Speaker = speaker, Text = content, Start = start, End = start + SecondsPerLine });
                }
            }

            if (segments.Count == 0)
            {
                throw new InvalidOperationException("The provided text is empty or in an incorrect format.");
            }

            return segments;
        }

        /// <summary>
        /// Saves the session on this computer, then sends the redacted text in the background.
        /// A session whose alias map or segments cannot be saved is not uploaded: its report could never be read.
        /// </summary>
        private static Output SaveAndUpload(Guid sessionId, string? accountId, ClientPipeline.Result pipeline, int duration, string titlePrefix, Client? client, DateTime startedAtUtc)
        {
            var id = sessionId.ToString("D");
            MappingStore.Save(id, pipeline.Mapping.Originals());
            SegmentsStore.Save(id, pipeline.Segments);
            DialogueStore.Save(id, pipeline.PlainText);
            SessionStore.AddOrUpdate(new SessionStore.SessionMeta
            {
                Id = id,
                CreatedAtUtc = startedAtUtc,
                DurationSeconds = duration,
                Title = $"{titlePrefix} {startedAtUtc.ToLocalTime():dd.MM.yyyy HH:mm}",
                ClientId = client?.Id,
                AccountId = accountId,
                AwaitsUpload = true
            });
            Logger.Info($"Session saved locally id={id}");
            TextUploader.TryBegin(id);
            _ = Task.Run(() => EnhanceAndUploadAsync(id, pipeline.PlainText, pipeline.Segments, duration, client?.RemoteId));

            return new Output
            {
                Segments = pipeline.Segments,
                PlainText = pipeline.PlainText,
                Mapping = pipeline.Mapping,
                DurationSeconds = duration,
                Id = id
            };
        }

        /// <summary>Sends a saved session that did not reach the server.</summary>
        public static async Task SendAgainAsync(string id)
        {
            if (!TextUploader.TryBegin(id))
                return;
            try
            {
                var session = SessionStore.LoadAll().First(s => s.Id == id);
                var text = DialogueStore.Load(id) ?? throw new InvalidOperationException("Текст сессии не найден.");
                var client = session.ClientId == null ? null : await ClientStore.GetByIdAsync(session.ClientId);
                await TextUploader.UploadAsync(text, session.DurationSeconds, id, client?.RemoteId);
            }
            catch
            {
                TextUploader.ReportFailure(id);
                throw;
            }
        }

        private static async Task EnhanceAndUploadAsync(string id, string plainText, List<SpeakerSegment> segments, int duration, string? remoteClientId)
        {
            try
            {
                // Returns the same text when enhancement is off or fails.
                var text = await TextEnhancementService.EnhanceAsync(plainText);
                if (text != plainText)
                {
                    // The report refers to lines by number, so the sent text and the shown segments must have the same lines.
                    if (TryApplyEnhancedTextToSegments(text, segments) is { } updated)
                    {
                        DialogueStore.Save(id, text);
                        SegmentsStore.Save(id, updated);
                    }
                    else
                    {
                        Logger.Warn($"Session {id}: the corrected text has other lines, sending the original");
                        text = plainText;
                    }
                }

                await TextUploader.UploadAsync(text, duration, id, remoteClientId);
            }
            catch (Exception ex)
            {
                Logger.Error($"Session {id} was not sent for analysis: {ex}");
                TextUploader.ReportFailure(id);
            }
        }

        /// <summary>
        /// Puts corrected lines back into the segments they came from.
        /// Returns null if the lines do not match, because a guess would move words to another speaker or time.
        /// </summary>
        public static List<SpeakerSegment>? TryApplyEnhancedTextToSegments(string enhancedText, List<SpeakerSegment> segments)
        {
            var lines = DialogueFormatter.RemoveLineNumbers(enhancedText).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (lines.Length != segments.Count)
                return null;
            var updated = new List<SpeakerSegment>(segments.Count);
            foreach (var (line, segment) in lines.Zip(segments))
            {
                var prefix = segment.Speaker + ":";
                if (!line.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    return null;
                var text = line[prefix.Length..].Trim();
                if (text.Length == 0)
                    return null;
                updated.Add(new SpeakerSegment { Speaker = segment.Speaker, Start = segment.Start, End = segment.End, Text = text });
            }

            return updated;
        }
    }
}
