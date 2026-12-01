using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.AI;

namespace Catalyzer.Cabinet
{
    /// <summary>
    /// Short titles for ideas and notes (2.4.0). Aaron types into the Google Tasks widget's one box, so the task's
    /// "title" is the whole idea. A title is 1–4 words, at most 30 characters, plain English, semi-formal, Title Case.
    /// The model writes it; <see cref="Clean"/> enforces the rule whatever the model says; with no model (Ollama off,
    /// or a laptop without it) <see cref="Fallback"/> makes one from the first words and marks it <c>auto</c>, so
    /// RETITLE can do it properly later. The full text is always kept as the body, word for word.
    /// Talks to any <see cref="IChatClient"/> (Microsoft.Extensions.AI): today the local Ollama, tomorrow anything.
    /// </summary>
    public static class Titles
    {
        public const int MaxWords = 4, MaxChars = 30;
        public sealed class Named { public string Title, By, Model; }

        public const string Prompt =
            "You name short personal notes and ideas. Reply with ONLY the title: 1 to 4 words, at most 30 characters, " +
            "plain English, semi-formal, Title Case, no quotes, no punctuation at the end. Use only what the note says; " +
            "name its main subject. Examples:\n" +
            "Note: Use the sound of a woodpecker as percussion in a song -> Woodpecker Percussion\n" +
            "Note: Dentist tomorrow -> Dentist Appointment\n" +
            "Note: A story about a bird who lives in a forest increasingly encroached by man, it calls every day and gets replies -> Last Bird Song\n" +
            "Note: Healthy cost effective affordable food competitive with Doritos at the front of the store -> Healthy Snack Brand";

        /// <summary>Title Case keeps these lowercase unless they're the first word (Aaron, 2026-12-01: capital words,
        /// prepositions lowercase): articles, short conjunctions and the prepositions.</summary>
        private static readonly HashSet<string> Small = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "a", "an", "the", "and", "but", "or", "nor", "so", "yet", "vs",
            "about", "above", "across", "after", "against", "along", "among", "around", "as", "at", "before", "behind",
            "below", "beneath", "beside", "between", "beyond", "by", "despite", "down", "during", "except", "for", "from",
            "in", "inside", "into", "near", "of", "off", "on", "onto", "out", "outside", "over", "past", "per", "since",
            "through", "throughout", "till", "to", "toward", "towards", "under", "underneath", "until", "unto", "upon",
            "via", "with", "within", "without",
        };

        /// <summary>The rule, applied to anything: one line, no quotes or labels, only letters, digits, spaces, hyphens,
        /// apostrophes and &amp;; Title Case; at most 4 words and 30 characters (words dropped from the end). Null when
        /// nothing is left.</summary>
        public static string Clean(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;
            var s = raw.Replace("\r", "\n").Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l != "") ?? "";
            s = Regex.Replace(s, @"^(title|name)\s*[:\-–]\s*", "", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"^.*?->\s*", "");
            var sb = new StringBuilder();
            foreach (var c in s) sb.Append(char.IsLetterOrDigit(c) || c == '-' || c == '\'' || c == '&' ? c : ' ');
            var words = sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => w.Trim('-', '\'')).Where(w => w != "").ToList();
            if (words.Count == 0) return null;
            words = words.Take(MaxWords).Select((w, i) => Case(w, i)).ToList();
            while (words.Count > 1 && string.Join(" ", words).Length > MaxChars) words.RemoveAt(words.Count - 1);
            var t = string.Join(" ", words);
            if (t.Length > MaxChars) t = t.Substring(0, MaxChars).TrimEnd('-', ' ');
            return t == "" ? null : t;
        }

        /// <summary>Title Case for a title Aaron wrote: his words and punctuation as they are, only the capitals change
        /// (first letters up, the small words down unless first; ALL-CAPS words like DVD kept).</summary>
        public static string TitleCase(string title)
        {
            if (string.IsNullOrWhiteSpace(title)) return title;
            var parts = Regex.Split(title.Trim(), @"(\s+)");
            int n = 0;
            for (int k = 0; k < parts.Length; k++)
            {
                var p = parts[k];
                if (p.Trim() == "") continue;
                var m = Regex.Match(p, @"^([^\p{L}\p{N}]*)([\p{L}\p{N}][\p{L}\p{N}'’\-\.]*)(.*)$");
                if (m.Success)
                {
                    var w = m.Groups[2].Value;
                    if (w.Skip(1).Any(char.IsUpper) && char.IsLower(w[0])) { n++; continue; }   // camelCase names stay as written
                    var cased = (w.Length > 1 && w.All(c => !char.IsLetter(c) || char.IsUpper(c))) ? w
                        : (n > 0 && !m.Groups[1].Value.Contains('(') && Small.Contains(w)) ? w.ToLowerInvariant()
                        : char.ToUpper(w[0], CultureInfo.InvariantCulture) + w.Substring(1);
                    // keep Aaron's own inner capitals (iPhone, McDonald) - only the first letter is changed
                    parts[k] = m.Groups[1].Value + cased + m.Groups[3].Value;
                }
                n++;
            }
            return string.Concat(parts);
        }

        private static string Case(string w, int i)
        {
            if (w.Length > 1 && w.All(c => !char.IsLetter(c) || char.IsUpper(c))) return w;              // NASA, DVD, 3D
            if (i > 0 && Small.Contains(w)) return w.ToLowerInvariant();
            return char.ToUpper(w[0], CultureInfo.InvariantCulture) + w.Substring(1);
        }

        /// <summary>No model: the first words, cleaned. Marked <c>auto</c> so RETITLE improves it later.</summary>
        public static Named Fallback(string text)
        {
            var t = Clean(text) ?? "Untitled";
            return new Named { Title = t, By = "auto" };
        }

        /// <summary>A title from the model, cleaned; the fallback if the model fails, times out or answers nothing.</summary>
        public static async Task<Named> Name(IChatClient client, string model, string text, CancellationToken ct = default)
        {
            text = (text ?? "").Trim();
            if (client == null || text == "") return Fallback(text);
            try
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(TimeSpan.FromSeconds(30));
                var msgs = new List<ChatMessage> { new ChatMessage(ChatRole.System, Prompt), new ChatMessage(ChatRole.User, "Note: " + (text.Length > 1500 ? text.Substring(0, 1500) : text)) };
                var r = await client.GetResponseAsync(msgs, new ChatOptions { Temperature = 0.2f, MaxOutputTokens = 24, ModelId = model }, cts.Token);
                var t = Clean(r.Text);
                return t == null ? Fallback(text) : new Named { Title = t, By = "ai", Model = model };
            }
            catch (Exception ex) when (!(ex is OperationCanceledException) || !ct.IsCancellationRequested)
            {
                Log.Write("titles: " + ex.Message);
                return Fallback(text);
            }
        }
    }
}
