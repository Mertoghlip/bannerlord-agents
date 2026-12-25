using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace BannerlordAgents
{
    /// <summary>
    /// What wakes my lieutenant without a word of mine, beside its watches' conditions (Dec 25; the entries lieutenant.refused, watch-held and reports-together): orders of its answer
    /// that the game refused, told once the answer's last order has had its turn; watches given before the game has run an hour, kept until it has; regular reports of several watches
    /// that come together. Such a wake never gives an order: what it would do is a proposal (LieutenantRules.WatchProposal). It needs no game: the smoke test reads it.
    /// </summary>
    internal static class LieutenantWakes
    {
        // ---------- orders the game refused ----------

        /// <summary>One answer's orders, acts and letters: how many there were, and what the game said of those it refused.</summary>
        private sealed class Tally
        {
            public int All;
            public readonly List<string> Refused = new List<string>();
        }
        private static readonly Dictionary<int, Tally> Answers = new Dictionary<int, Tally>();
        internal const int MostNamed = 8, LongestReason = 240;

        public static void Reset() => Answers.Clear();

        /// <summary>An answer is carried out: so many orders, acts and letters. Its proposal, approved while some of these still wait, joins them: a refusal noted before stays (Dec 25).</summary>
        public static void Given(int chat, int all)
        {
            if (Answers.TryGetValue(chat, out Tally t)) t.All += all;
            else Answers[chat] = new Tally { All = all };
        }

        /// <summary>One of them was refused, in the words the lieutenant's conversation keeps. next: what was to come after one of them, refused at once, is one more (lieutenant.refused-next).</summary>
        public static void Refused(int chat, string what, bool next = false)
        {
            if (!Answers.TryGetValue(chat, out Tally t)) return;
            t.Refused.Add((what ?? "").Trim().Trim('(', ')'));
            if (next) t.All++;
        }

        /// <summary>The answer's last order has had its turn: what the lieutenant is told of those refused (null: none was, or it is told already).</summary>
        public static string Done(int chat)
        {
            if (!Answers.TryGetValue(chat, out Tally t)) return null;
            Answers.Remove(chat);
            if (t.Refused.Count == 0) return null;
            List<string> named = t.Refused.Distinct().Take(MostNamed).Select(r => r.Length > LongestReason ? r.Substring(0, LongestReason).TrimEnd() + "..." : r.TrimEnd('.')).ToList();
            return "Of the " + t.All + " order" + (t.All == 1 ? "" : "s") + " in your answer to message #" + chat + " (diplomatic acts and letters counted) the game refused " + Math.Min(t.Refused.Count, t.All) + ": " + string.Join("; ", named)
                   + (t.Refused.Distinct().Count() > MostNamed ? "; and more (receipts.log has them all)" : "") + ".";
        }

        // ---------- regular reports together ----------

        /// <summary>How soon another watch's report must be due to come along (the entry lieutenant.reports-hours).</summary>
        internal const double ReportsHours = 6;

        /// <summary>
        /// When a regular report is among what the watches turned up this hour (found), those of the other watches due within ReportsHours come along, each from now on at its own pace again.
        /// </summary>
        public static void Together(List<Watch> watches, double hours, List<Trigger> found)
        {
            if (!found.Any(t => t.Kind == "check_in")) return;
            foreach (Watch w in watches)
            {
                if (w.CheckEvery <= 0 || double.IsNaN(w.LastCheck) || w.LastCheck >= hours - 1e-6) continue;
                double due = w.LastCheck + w.CheckEvery - hours;
                if (due > ReportsHours + 1e-6) continue;
                string start = "Your watch \"" + w.Name + "\"";
                if (found.Any(t => t.Text != null && t.Text.StartsWith(start, StringComparison.Ordinal))) continue;   // a condition of it turned true this very hour
                found.Add(new Trigger
                {
                    Hours = hours, Kind = "check_in",
                    Text = "Check-in on your watch \"" + w.Name + "\" (every " + Tools.ToolDef.Num(w.CheckEvery) + " hours" + (w.Why != null ? "; " + w.Why.TrimEnd('.') : "") + "; it was due in " + Tools.ToolDef.Num(Math.Round(due)) + " and comes along): "
                           + (w.When.Count == 0 ? "it has no conditions; this is the look you asked for." : "none of its conditions has turned true.")
                });
                w.LastCheck = hours;
            }
        }

        // ---------- watches given before the first hour ----------

        /// <summary>A "watch" list of an answer that came before the game had run an hour since the load: its names can only be checked on an hour. Helper's thread.</summary>
        internal sealed class Held
        {
            public JArray Watch;
            public int Chat, Load;
            public bool AfterFix;
        }
        private static readonly List<Held> Waiting = new List<Held>();

        public static void Hold(JArray watch, int chat, bool afterFix, int load) => Waiting.Add(new Held { Watch = watch, Chat = chat, AfterFix = afterFix, Load = load });

        /// <summary>For a save made before that hour: the watches held, put with those the save writes down (saved), as its load reads them: with the hour each ends, and in place of an older one of its name.</summary>
        public static void WithHeld(JArray saved, double hours, int load)
        {
            foreach (Held h in Waiting.Where(x => x.Load == load))
                foreach (JObject o in h.Watch.OfType<JObject>())
                {
                    string name = NameOf(o);
                    foreach (JToken old in saved.Where(x => (string)x["name"] == name).ToList()) old.Remove();
                    if (name == null || Ends(o)) continue;
                    var w = (JObject)o.DeepClone();
                    double lasts = o["until"] is JValue u && (u.Type == JTokenType.Integer || u.Type == JTokenType.Float) && (double)u > 0 ? Math.Min((double)u, Watches.MaxHours) : Watches.DefaultHours;
                    w["name"] = name;
                    w["until"] = hours + lasts;
                    w["since"] = hours;
                    w["poke"] = h.Chat;
                    saved.Add(w);
                }
        }

        /// <summary>
        /// Those of this load, in their order; none is kept after. Of several for one watch only the last counts (Dec 25): until then an older one was called refused for a fault put right
        /// since. One given and ended again meanwhile was never there, unless it stands from the save (standing): then its end counts.
        /// </summary>
        public static List<Held> TakeHeld(int load, IEnumerable<string> standing = null)
        {
            List<Held> mine = Waiting.Where(h => h.Load == load).ToList();
            Waiting.Clear();
            var there = new HashSet<string>(standing ?? new string[0], StringComparer.Ordinal);
            var given = new HashSet<string>(mine.SelectMany(h => h.Watch).Where(w => !Ends(w)).Select(NameOf).Where(n => n != null), StringComparer.Ordinal);
            var later = new HashSet<string>(StringComparer.Ordinal);
            foreach (Held h in Enumerable.Reverse(mine))
            {
                var last = new List<JToken>();
                foreach (JToken w in h.Watch.Reverse())
                    if (!(NameOf(w) is string name) || (later.Add(name) && !(Ends(w) && given.Contains(name) && !there.Contains(name)))) last.Insert(0, w);
                h.Watch = new JArray(last);
            }
            return mine.Where(h => h.Watch.Count > 0).ToList();
        }

        /// <summary>A watch's name as it is kept; null for none.</summary>
        private static string NameOf(JToken watch) => ((watch as JObject)?["name"] as JValue)?.ToString().Trim().ToLowerInvariant() is string n && n.Length > 0 ? n : null;

        private static bool Ends(JToken watch) => new[] { "end", "retire" }.Any(k => (watch as JObject)?[k] is JValue v && v.Type == JTokenType.Boolean && (bool)v);

        /// <summary>Under YOUR WATCHES while no hour has run since the load: the list is empty then, and until Dec 25 the lieutenant took its watches for lost and gave them again.</summary>
        internal const string BeforeTheFirstHour = "\r\n(The game has not run an hour since the load. The watches you had at the save are taken up with its first hour, so they are not lost and need not be given again; one you give now starts then too.)";
    }
}
