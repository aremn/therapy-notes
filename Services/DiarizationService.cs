using System.Collections.Generic;
using System.Linq;
using AudioRecorderTrayApp.Models;

namespace AudioRecorderTrayApp.Services
{
    public static class DiarizationService
    {
        /// <summary>Puts the phrases of both speakers in order. A repeated "да" is an answer of its own, so nothing is removed.</summary>
        public static List<SpeakerSegment> MergeTimeline(IEnumerable<SpeakerSegment> therapist, IEnumerable<SpeakerSegment> client) =>
            therapist.Concat(client).OrderBy(s => s.Start).ThenBy(s => s.End)
                .Select(s => new SpeakerSegment { Speaker = s.Speaker, Text = s.Text.Trim(), Start = s.Start, End = s.End })
                .ToList();
    }
}
