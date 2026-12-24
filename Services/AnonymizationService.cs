using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using AudioRecorderTrayApp.Models;

namespace AudioRecorderTrayApp.Services
{
    public static class AnonymizationService
    {
        public sealed class Mapping
        {
            public Dictionary<string, string> Map { get; } = new(StringComparer.OrdinalIgnoreCase);

            private readonly Dictionary<string, int> _counters = new();
            public string GetOrAdd(string original, string tagPrefix)
            {
                string key = tagPrefix == "PERSON" ? NormalizeName(original) : original;
                if (Map.TryGetValue(key, out var alias))
                    return alias;
                if (tagPrefix == "PERSON")
                {
                    var existingAlias = TryResolvePartialName(key);
                    if (existingAlias != null)
                        return existingAlias;
                }

                if (!_counters.TryGetValue(tagPrefix, out var count))
                    count = 0;
                count++;
                _counters[tagPrefix] = count;
                var next = $"{tagPrefix}_{count}";
                Map[key] = next;
                return next;
            }

            private static string NormalizeName(string name)
            {
                if (string.IsNullOrWhiteSpace(name))
                    return name;
                return string.Join(" ", name.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(word => char.ToUpper(word[0]) + word.Substring(1).ToLower()));
            }

            private string? TryResolvePartialName(string name)
            {
                var nameParts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (nameParts.Length == 1)
                {
                    var singleWord = nameParts[0].ToLower();
                    foreach (var kvp in Map)
                    {
                        var existingParts = kvp.Key.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                        if (kvp.Value.StartsWith("PERSON_") && existingParts.Length > 1 && existingParts.Any(part => part.ToLower() == singleWord))
                        {
                            Map[name] = kvp.Value;
                            return kvp.Value;
                        }
                    }
                }

                return null;
            }

            /// <summary>What each alias stands for. "Иван" shares the alias of "Иван Петров", and the full name is always added first.</summary>
            public Dictionary<string, string> Originals()
            {
                var originals = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var (original, alias) in Map)
                    originals.TryAdd(alias, original);
                return originals;
            }

            /// <summary>Continues the numbering of a saved session.</summary>
            public static Mapping FromAliases(IReadOnlyDictionary<string, string> aliasToOriginal)
            {
                var mapping = new Mapping();
                foreach (var (alias, original) in aliasToOriginal)
                {
                    mapping.Map[original] = alias;
                    mapping.Reserve(alias);
                }

                return mapping;
            }

            /// <summary>An imported text may have aliases already. They stand for other people, so new ones get higher numbers.</summary>
            public void ReserveAliasesOf(string text)
            {
                foreach (Match alias in Regex.Matches(text, @"\[([A-Z]+_\d{1,6})\]"))
                    Reserve(alias.Groups[1].Value);
            }

            private void Reserve(string alias)
            {
                var split = alias.LastIndexOf('_');
                var (prefix, number) = (alias[..split], int.Parse(alias[(split + 1)..]));
                _counters[prefix] = Math.Max(number, _counters.GetValueOrDefault(prefix));
            }
        }

        public static async Task<string> ApplyNatashaAndBuildMappingAsync(string input, Mapping mapping, CancellationToken ct = default)
        {
            var redacted = await RedactionService.RedactAsync(input ?? string.Empty, ct).ConfigureAwait(false);
            return ReplaceTags(redacted, mapping);
        }

        /// <summary>Replaces every "[KIND: original]" tag with a numbered alias. Inside, "]" and "\" follow a "\".</summary>
        public static string ReplaceTags(string redacted, Mapping mapping)
        {
            mapping.ReserveAliasesOf(redacted);
            return Regex.Replace(redacted, @"\[(PER|ORG|LOC|EMAIL|PHONE|URL|DATE|ADDRESS):((?:[^\]\\]|\\.)+)\]", m =>
            {
                var kind = MapKind(m.Groups[1].Value);
                var surface = Regex.Replace(m.Groups[2].Value, @"\\(.)", "$1").Trim();
                if (string.IsNullOrEmpty(surface))
                    return m.Value;
                var alias = mapping.GetOrAdd(surface, kind);
                return $"[{alias}]";
            });
        }

        /// <summary>Hides names the session already knows, also where entity detection misses them, such as in lower case.</summary>
        public static string ReplaceKnown(string text, Mapping mapping)
        {
            var parts = from person in mapping.Map
                        where person.Value.StartsWith("PERSON_")
                        from part in person.Key.Split(' ')
                        where part.Length > 2
                        select KeyValuePair.Create(part, person.Value);
            foreach (var (original, alias) in mapping.Map.Concat(parts).OrderByDescending(pair => pair.Key.Length))
                text = Regex.Replace(text, $@"(?<!\w){Regex.Escape(original)}(?!\w)", $"[{alias}]", RegexOptions.IgnoreCase);
            return text;
        }

        private static string MapKind(string natashaKind)
        {
            return natashaKind switch
            {
                "PER" => "PERSON",
                "ORG" => "ORG",
                "LOC" => "LOC",
                _ => natashaKind?.ToUpperInvariant() ?? "ENTITY"
            };
        }

        public static async Task<(List<SpeakerSegment> segments, string plainText, Mapping mapping)> AnonymizeWholeTextAsync(IEnumerable<SpeakerSegment> mergedSegments, CancellationToken ct = default)
        {
            var mapping = new Mapping();
            var ordered = mergedSegments.Where(s => !string.IsNullOrWhiteSpace(s.Text)).OrderBy(s => s.Start).ToList();
            var whole = string.Join('\n', ordered.Select(s => s.Text.ReplaceLineEndings(" ").Trim()));
            var redacted = await ApplyNatashaAndBuildMappingAsync(whole, mapping, ct).ConfigureAwait(false);
            var segments = SplitByLine(redacted, ordered);
            return (segments, DialogueFormatter.ToPlainText(segments), mapping);
        }

        /// <summary>Gives every segment its redacted line. A different number of lines would put words into another person's mouth.</summary>
        public static List<SpeakerSegment> SplitByLine(string redacted, List<SpeakerSegment> segments)
        {
            var lines = redacted.Split('\n');
            if (segments.Count > 0 && lines.Length != segments.Count)
                throw new InvalidOperationException($"Redaction turned {segments.Count} lines into {lines.Length}. The text was not sent.");
            return segments.Select((s, i) => new SpeakerSegment { Speaker = s.Speaker, Start = s.Start, End = s.End, Text = lines[i].Trim() }).ToList();
        }
    }
}
