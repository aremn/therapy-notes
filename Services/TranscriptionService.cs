using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using AudioRecorderTrayApp.Models;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace AudioRecorderTrayApp.Services
{
    public class WordTimestamp
    {
        public string word { get; set; } = "";
        public double start { get; set; }
        public double end { get; set; }
    }

    public static class TranscriptionService
    {
        public static async Task<List<SpeakerSegment>> TranscribeFileToSegmentsAsync(string filePath, string speakerLabel, CancellationToken ct = default)
        {
            var prepared = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.wav");
            try
            {
                await Task.Run(() => ConvertForModel(filePath, prepared), ct);
                var words = await PythonService.RunScriptAsync("gigaam_transcribe.py", prepared, ct);
                var segments = AggregateWordsToSegments(JsonSerializer.Deserialize<List<WordTimestamp>>(words)!, speakerLabel);
                Logger.Info($"Transcribed the {speakerLabel} track: {segments.Count} segments");
                return segments;
            }
            finally
            {
                // It is a recording of a session, so it must not stay on the disk.
                File.Delete(prepared);
            }
        }

        internal static List<SpeakerSegment> AggregateWordsToSegments(List<WordTimestamp> words, string speakerLabel, double maxGapSeconds = 1.0)
        {
            if (words == null || !words.Any())
                return new List<SpeakerSegment>();
            var segments = new List<SpeakerSegment>();
            var currentSegment = new SpeakerSegment
            {
                Speaker = speakerLabel,
                Text = words[0].word,
                Start = words[0].start,
                End = words[0].end
            };
            for (int i = 1; i < words.Count; i++)
            {
                var currentWord = words[i];
                var previousWord = words[i - 1];
                if (currentWord.start - previousWord.end <= maxGapSeconds)
                {
                    currentSegment.Text += " " + currentWord.word;
                    currentSegment.End = currentWord.end;
                }
                else
                {
                    segments.Add(currentSegment);
                    currentSegment = new SpeakerSegment
                    {
                        Speaker = speakerLabel,
                        Text = currentWord.word,
                        Start = currentWord.start,
                        End = currentWord.end
                    };
                }
            }

            segments.Add(currentSegment);
            return segments;
        }

        /// <summary>Writes the recording as 16-bit mono at 16 kHz.</summary>
        internal static void ConvertForModel(string source, string target)
        {
            using var reader = new AudioFileReader(source);
            ISampleProvider samples = reader;
            if (samples.WaveFormat.Channels != 1)
                samples = new Mono(samples);
            if (samples.WaveFormat.SampleRate != 16000)
                samples = new WdlResamplingSampleProvider(samples, 16000);
            WaveFileWriter.CreateWaveFile16(target, samples);
        }

        /// <summary>The average of all channels. NAudio's own converter takes stereo only, and speakers can have 6 or 8.</summary>
        private sealed class Mono(ISampleProvider source) : ISampleProvider
        {
            public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(source.WaveFormat.SampleRate, 1);

            public int Read(float[] buffer, int offset, int count)
            {
                var channels = source.WaveFormat.Channels;
                var samples = new float[count * channels];
                var frames = source.Read(samples, 0, samples.Length) / channels;
                for (var frame = 0; frame < frames; frame++)
                {
                    var sum = 0f;
                    for (var channel = 0; channel < channels; channel++)
                        sum += samples[frame * channels + channel];
                    buffer[offset + frame] = sum / channels;
                }

                return frames;
            }
        }
    }
}
