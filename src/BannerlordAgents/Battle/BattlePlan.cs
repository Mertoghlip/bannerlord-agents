using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace BannerlordAgents.Battle
{
    /// <summary>
    /// The plan of the realm's agent for its commander, read out of that agent's own folder (contract battle-word, section 1). An agent that works from files writes its plan on pages, and
    /// its notes stay an empty form: until Dec 30, 2026 the commander got that form. The battle room calls this, never the game. It only reads, and nothing here throws.
    /// </summary>
    internal static class BattlePlan
    {
        /// <summary>How long the heads, the texts and the blank lines between them may be together (battle-talk.plan-most).</summary>
        internal const int Most = 8000;
        internal const string None = "Your realm's agent has written no plan yet.", Unreadable = "The plan of your realm's agent can't be read just now.",
            BeforeTheLoad = "The game has been loaded since your realm's agent last wrote: this may be the plan from before that.";
        private const string Folder = "plan/", Main = "the-plan", Notes = "its notes", CutHere = "(cut here)";
        /// <summary>A page that is no more than this later than the battle's hour is one of the same hour.</summary>
        private const double SameHour = 0.01 + 1e-6;

        /// <summary>One page of the plan. Hours: when it was written, NaN when that isn't known.</summary>
        private sealed class Sheet
        {
            public string Name, Text, Date;
            public double Hours = double.NaN;
            public string Head => "[" + Name + ", " + (Date != null ? "written " + Date : Name == Notes ? "not known when they were written" : "not known when it was written") + "]";
            public string Whole => Head + "\n" + Text;
        }

        /// <summary>
        /// folder: the agent's memory folder of this campaign. hours: the battle's hour. load: which load of a save this is. near: names and ids of the battle's place and of the lord who
        /// leads the army; may be empty or null. names: id to name. Never null, never empty: always something to read.
        /// </summary>
        internal static string Read(string folder, double hours, string load, IEnumerable<string> near, IDictionary<string, string> names)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(folder)) return None;
                bool later = false;
                List<Sheet> plan = Pages(Path.Combine(folder, "pages.json"), hours, ref later);
                // the notes have no hour: where a page was left out because it came later, they would bring back what was just left out
                if (plan != null && plan.Count == 0 && !later) plan = FromNotes(Path.Combine(folder, "notes.md"));
                if (plan == null) return Unreadable;
                if (plan.Count == 0) return None;
                foreach (Sheet s in plan) s.Text = Named(s.Text, names);
                string loaded = LoadOf(Path.Combine(folder, "state.json"));
                bool before = !string.IsNullOrWhiteSpace(loaded) && !string.IsNullOrWhiteSpace(load) && loaded.Trim() != load.Trim();
                return (before ? BeforeTheLoad + "\n" : "") + Fitted(plan, near);
            }
            catch (Exception) { return Unreadable; }
        }

        // ---------- what is read ----------

        /// <summary>The pages of the plan with something on them: the main one first, then the newest first. Null when the file is there and can't be read. later: one was left out because it came after the battle.</summary>
        private static List<Sheet> Pages(string path, double hours, ref bool later)
        {
            var l = new List<Sheet>();
            string text = TextOf(path, out bool there);
            if (!there) return l;
            JObject o = Object(text);
            if (o == null) return null;
            foreach (JProperty p in o.Properties())
            {
                if (!p.Name.StartsWith(Folder, StringComparison.OrdinalIgnoreCase) || !(p.Value is JObject page) || page["text"]?.Type != JTokenType.String) continue;
                string written = Tidy((string)page["text"]);
                if (Empty(written)) continue;
                JToken h = page["hours"];
                var s = new Sheet
                {
                    Name = p.Name.Substring(Folder.Length), Text = written, Date = page["date"]?.Type == JTokenType.String && ((string)page["date"]).Trim().Length > 0 ? ((string)page["date"]).Trim() : null,
                    Hours = h != null && (h.Type == JTokenType.Integer || h.Type == JTokenType.Float) ? (double)h : double.NaN
                };
                if (s.Hours - hours > SameHour) { later = true; continue; }
                l.Add(s);
            }
            return l.OrderBy(s => IsMain(s) ? 0 : 1).ThenByDescending(s => double.IsNaN(s.Hours) ? double.NegativeInfinity : s.Hours).ToList();
        }

        private static bool IsMain(Sheet s) => string.Equals(s.Name, Main, StringComparison.OrdinalIgnoreCase);

        /// <summary>The plan of an agent that keeps it in its notes: what stands under "## Plan" and nothing else of them. Null when they can't be read.</summary>
        private static List<Sheet> FromNotes(string path)
        {
            var l = new List<Sheet>();
            string text = TextOf(path, out bool there);
            if (!there) return l;
            if (text == null) return null;
            var plan = new StringBuilder();
            bool on = false;
            foreach (string line in text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
            {
                if (line.StartsWith("## ", StringComparison.Ordinal)) { on = string.Equals(line.Substring(3).Trim(), "Plan", StringComparison.OrdinalIgnoreCase); continue; }
                if (on) plan.Append(line).Append('\n');
            }
            string written = Tidy(plan.ToString());
            if (!Empty(written)) l.Add(new Sheet { Name = Notes, Text = written });
            return l;
        }

        /// <summary>Which load of a save the folder belongs to; null when nothing says so.</summary>
        private static string LoadOf(string path)
        {
            string text = TextOf(path, out bool there);
            JToken id = there && text != null ? Object(text)?["load_id"] : null;
            return id?.Type == JTokenType.String ? (string)id : null;
        }

        private static string Tidy(string text) => text.Replace("\r\n", "\n").Replace('\r', '\n').Trim();

        /// <summary>Nothing, or the empty form, wherever it stands (battle-talk.plan-none).</summary>
        private static bool Empty(string text) => text.Length == 0 || string.Equals(Regex.Replace(text, @"\s+", ""), "(notsetyet)", StringComparison.OrdinalIgnoreCase);

        /// <summary>A file read whole while another program may write it; null when it is there and can't be read, also not a moment later.</summary>
        private static string TextOf(string path, out bool there)
        {
            for (int tried = 0; ; tried++)
            {
                try
                {
                    there = File.Exists(path);
                    if (!there) return null;
                    using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (var sr = new StreamReader(fs)) return sr.ReadToEnd();
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    there = true;
                    if (tried >= 3) return null;
                    Thread.Sleep(40);
                }
            }
        }

        /// <summary>Dates stay the text they are.</summary>
        private static JObject Object(string text)
        {
            if (text == null) return null;
            try { using (var r = new JsonTextReader(new StringReader(text)) { DateParseHandling = DateParseHandling.None }) return JToken.ReadFrom(r) as JObject; }
            catch (Exception) { return null; }
        }

        // ---------- the text ----------

        /// <summary>All of it, or as much as there is room for: cut at the end of a line, and with the names of the pages that are left out (battle-talk.plan-cut).</summary>
        private static string Fitted(List<Sheet> plan, IEnumerable<string> near)
        {
            string all = string.Join("\n\n", plan.Select(s => s.Whole));
            if (all.Length <= Most) return all;
            List<string> close = (near ?? Enumerable.Empty<string>()).Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n.Trim()).ToList();
            plan = plan.OrderBy(s => IsMain(s) ? 0 : close.Any(n => Stands(s.Text, n)) ? 1 : 2).ToList();   // within each the newest stays first
            var sb = new StringBuilder();
            var left = new List<Sheet>();
            bool full = false;
            foreach (Sheet s in plan)
            {
                string gap = sb.Length > 0 ? "\n\n" : "";
                if (!full && sb.Length + gap.Length + s.Whole.Length <= Most) { sb.Append(gap).Append(s.Whole); continue; }
                string part = full ? null : Part(s, Most - sb.Length - gap.Length, sb.Length == 0);
                full = true;
                if (part == null) left.Add(s); else sb.Append(gap).Append(part).Append('\n').Append(CutHere);
            }
            if (left.Count > 0) sb.Append("\nLeft out for their length: ").Append(string.Join(", ", left.Select(s => s.Name + (s.Date != null ? " (" + s.Date + ")" : ""))));
            return sb.ToString();
        }

        /// <summary>The lines of a page that find room, its head included; null when not even its first one does. first: nothing stands before it, so its first line is cut inside rather than left out.</summary>
        private static string Part(Sheet s, int room, bool first)
        {
            string whole = s.Whole;
            int head = s.Head.Length, end = room <= head ? -1 : whole.LastIndexOf('\n', Math.Min(room, whole.Length - 1));
            if (end > head) return whole.Substring(0, end).TrimEnd();
            if (!first || room <= head + 1) return null;
            int space = whole.LastIndexOf(' ', Math.Min(room, whole.Length - 1));
            return whole.Substring(0, space > head + 1 ? space : Math.Min(room, whole.Length)).TrimEnd();
        }

        /// <summary>It stands in the text as a whole word, capitals aside.</summary>
        private static bool Stands(string text, string word)
        {
            for (int i = text.IndexOf(word, StringComparison.OrdinalIgnoreCase); i >= 0; i = text.IndexOf(word, i + 1, StringComparison.OrdinalIgnoreCase))
                if ((i == 0 || !InWord(text[i - 1])) && (i + word.Length >= text.Length || !InWord(text[i + word.Length]))) return true;
            return false;
        }

        // ---------- the names beside the ids ----------

        private const string Letter = @"[\p{L}\p{M}\p{Nd}_]";
        private static readonly Regex Words = new Regex(Pattern(Letter + "+"), RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private static string Pattern(string id)
        {
            string whole = "(?<!" + Letter + ")(?<id>" + id + ")(?!" + Letter + ")";
            return @"\[" + whole + @"\]|" + whole;
        }
        private static bool InWord(char c) => c == '_' || char.IsLetterOrDigit(c);

        /// <summary>
        /// A text with the names beside its ids (battle-talk.ids-named): the realm's agent writes ids, and the commander knows only names. "lord_3_1 holds [castle_B]" becomes
        /// "Khamûl [lord_3_1] holds Caras [castle_B]". Where the name stands before the id already nothing changes.
        /// </summary>
        internal static string Named(string text, IDictionary<string, string> names)
        {
            if (string.IsNullOrEmpty(text) || names == null || names.Count == 0) return text;
            try
            {
                // an id that is more than one word by itself (a dash in it) is looked for as it is, the longest first
                List<string> odd = names.Keys.Where(k => !string.IsNullOrEmpty(k) && k.Any(c => !InWord(c))).OrderByDescending(k => k.Length).ToList();
                Regex ids = odd.Count == 0 ? Words : new Regex(Pattern("(?:" + string.Join("|", odd.Select(Regex.Escape)) + "|" + Letter + "+)"), RegexOptions.CultureInvariant);
                return ids.Replace(text, m =>
                {
                    string id = m.Groups["id"].Value;
                    if (!names.TryGetValue(id, out string name) || string.IsNullOrWhiteSpace(name) || name.Trim() == id || Before(text, m.Index, name.Trim())) return m.Value;
                    return name.Trim() + " [" + id + "]";
                });
            }
            catch (Exception) { return text; }
        }

        /// <summary>The name stands right before this place, with nothing but spaces, "(" or "[" between them.</summary>
        private static bool Before(string text, int at, string name)
        {
            while (at > 0 && (text[at - 1] == ' ' || text[at - 1] == '\t' || text[at - 1] == '\u00A0' || text[at - 1] == '(' || text[at - 1] == '[')) at--;
            int from = at - name.Length;
            return from >= 0 && string.Compare(text, from, name, 0, name.Length, StringComparison.OrdinalIgnoreCase) == 0 && (from == 0 || !InWord(text[from - 1]) || !InWord(name[0]));
        }
    }
}
