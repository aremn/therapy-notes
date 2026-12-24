using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using AudioRecorderTrayApp.Models;

namespace AudioRecorderTrayApp.Services
{
    public static class ClientPipeline
    {
        public sealed class Result
        {
            public List<SpeakerSegment> Segments { get; set; } = new();
            public string PlainText { get; set; } = string.Empty;
            public AnonymizationService.Mapping Mapping { get; set; } = new();
        }

        public static async Task<Result> BuildAsync(IEnumerable<SpeakerSegment> therapistSegments, IEnumerable<SpeakerSegment> clientSegments, System.Threading.CancellationToken ct = default)
        {
            var merged = DiarizationService.MergeTimeline(therapistSegments, clientSegments);
            var (segments, plainText, mapping) = await AnonymizationService.AnonymizeWholeTextAsync(merged, ct).ConfigureAwait(false);
            return new Result { Segments = segments, PlainText = plainText, Mapping = mapping };
        }
    }
}
