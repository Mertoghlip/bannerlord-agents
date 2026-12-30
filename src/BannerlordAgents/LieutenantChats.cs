using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;

namespace BannerlordAgents
{
    /// <summary>
    /// The lieutenant's talks with the ruler in his other saves (0.16, Nov 7: I want it to have access to chats from other saves, so I can reference
    /// them). The conversation of the save being played is conversation.txt (0.11.1); since 0.16 every other save, of this campaign or another, gets
    /// its talk in the channel's other_chats folder: the whole conversation that save had lived through when it was last saved (the lines its history
    /// holds, History.HoldsLine, from the campaign's lieutenant\chat.jsonl and the save's note in saves.jsonl), oldest first and dated like
    /// conversation.txt, and index.txt lists them, newest save first, with their dates and sizes. Written at each load, on the helper's thread; the
    /// folder is ours alone, so files of saves no longer there are taken away. Game-free.
    ///
    /// Since 0.31.1 (Dec 15: at a load of my A game the helper spent 100 s on this, with 770 saves, mostly the test runs' own, and everything else waited
    /// behind it): each campaign's chat.jsonl is read once, not once a save; a save's lines are worked out only from the steps of its history whose sessions
    /// said something, once for every save with the same such steps; saves that hold the very same conversation share one file and one line of the index
    /// (it names them all); and the work goes in small steps (Steps), so the helper's other work goes on between them.
    ///
    /// Order news isn't in these files, and each says so (Dec 30, when all of it began to be kept, hundreds of lines a day): they are for what was said, and with it hardly two saves would
    /// hold the same conversation any more, each a file of many thousand lines.
    /// </summary>
    internal static class LieutenantChats
    {
        public const string Folder = "other_chats";

        /// <summary>One conversation: the newest save that holds it, its campaign, dates, the lines for the lieutenant, and the other saves holding the very same.</summary>
        internal sealed class Talk
        {
            public string Save, Campaign, Date, Wall, File, First, Last;
            public int Lines, Words;
            public string Text;
            /// <summary>The other saves holding the very same conversation, newest first (0.31.1).</summary>
            public List<string> Also = new List<string>();
            internal List<KeyValuePair<string, JObject>> Saves = new List<KeyValuePair<string, JObject>>();
        }

        /// <summary>
        /// Writes other_chats for a lieutenant's channel at once: every save of every campaign under dataRoot with something said in it, but the save being
        /// played (save, of campaign). Returns the talks written, one per conversation.
        /// </summary>
        public static List<Talk> Write(string channelDir, string dataRoot, string campaign, string save)
        {
            List<Talk> talks = null;
            foreach (object step in Steps(channelDir, dataRoot, campaign, save, t => talks = t)) { }
            return talks ?? new List<Talk>();
        }

        /// <summary>How many saves' histories one step reads, and how many files one step writes or takes away (0.31.1).</summary>
        private const int SavesAStep = 60, FilesAStep = 25;

        /// <summary>Write, in small steps (0.31.1): each yield lets the helper's other work in. done gets the talks at the end.</summary>
        public static IEnumerable Steps(string channelDir, string dataRoot, string campaign, string save, Action<List<Talk>> done)
        {
            var talks = new List<Talk>();
            if (string.IsNullOrEmpty(channelDir) || string.IsNullOrEmpty(dataRoot) || !Directory.Exists(dataRoot)) { done?.Invoke(talks); yield break; }
            foreach (string dir in Directory.GetDirectories(dataRoot))
            {
                string id = Path.GetFileName(dir), chat = Path.Combine(dir, "lieutenant", "chat.jsonl");
                if (!System.IO.File.Exists(chat)) continue;
                // every line once, and where each session's lines are
                List<JObject> all = ReadAll(chat);
                var byLoad = new Dictionary<string, List<int>>(StringComparer.Ordinal);
                for (int i = 0; i < all.Count; i++)
                {
                    string load = (string)all[i]["load"] ?? "";
                    if (!byLoad.TryGetValue(load, out List<int> list)) byLoad[load] = list = new List<int>();
                    list.Add(i);
                }
                yield return null;
                // each save's lines, worked out once for every save whose history has the same steps where something was said
                // a history's lines by the steps that matter (null: nothing said to the lieutenant in them), and each conversation by its lines
                var held = new Dictionary<string, string>(StringComparer.Ordinal);
                var linesOf = new Dictionary<string, List<int>>(StringComparer.Ordinal);
                var byLines = new Dictionary<string, Talk>(StringComparer.Ordinal);
                int read = 0;
                foreach (KeyValuePair<string, JObject> kv in History.LatestNotes(dir))
                {
                    if (id == campaign && kv.Key == save) continue;
                    History h = History.FromNote(kv.Value);
                    var said = h.Before.Where(st => byLoad.ContainsKey(st.Load ?? "")).ToList();
                    string key = string.Join("|", said.Select(st => (st.Load ?? "") + "@" + st.Until.ToString("R", Text.Inv) + "@" + st.Wall?.Written));
                    if (!held.TryGetValue(key, out string same))
                    {
                        List<int> found = Held(all, byLoad, new History { Load = h.Load, Before = said, Save = h.Save, Found = h.Found });
                        same = found.Any(i => (string)all[i]["k"] == "you") ? string.Join(",", found) : null;
                        held[key] = same;
                        if (same != null) linesOf[same] = found;
                    }
                    if (++read % SavesAStep == 0) yield return null;
                    if (same == null) continue;
                    List<int> lines = linesOf[same];
                    if (!byLines.TryGetValue(same, out Talk t))
                    {
                        List<JObject> ls = lines.Select(i => all[i]).ToList();
                        List<string> shown = ls.Select(l => Lieutenant.ForLieutenant(l, true)).Where(x => x != null).ToList();
                        double first = ls.Select(l => (double?)l["h"] ?? double.NaN).Where(x => !double.IsNaN(x)).DefaultIfEmpty(double.NaN).Min();
                        double last = ls.Select(l => (double?)l["h"] ?? double.NaN).Where(x => !double.IsNaN(x)).DefaultIfEmpty(double.NaN).Max();
                        byLines[same] = t = new Talk
                        {
                            Campaign = id, Lines = shown.Count, Words = ls.Count(l => (string)l["k"] == "you"), Text = string.Join("\n", shown),
                            First = double.IsNaN(first) ? null : Text.When(first), Last = double.IsNaN(last) ? null : Text.When(last)
                        };
                    }
                    t.Saves.Add(kv);
                }
                // each conversation under its newest save, the others holding it named with it
                foreach (Talk t in byLines.Values)
                {
                    List<KeyValuePair<string, JObject>> saves = Newest(t.Saves, kv => (string)kv.Value["wall"]);
                    t.Save = saves[0].Key;
                    t.Date = (string)saves[0].Value["date"];
                    t.Wall = (string)saves[0].Value["wall"];
                    t.Also = saves.Skip(1).Select(kv => kv.Key).ToList();
                    t.Saves = null;
                }
                talks.AddRange(byLines.Values);
                yield return null;
            }
            talks = Newest(talks, t => t.Wall);
            bool many = talks.Select(t => t.Campaign).Distinct().Count() > 1 || talks.Any(t => t.Campaign != campaign);
            string folder = Path.Combine(channelDir, Folder);
            Directory.CreateDirectory(folder);
            var written = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "index.txt" };
            int n = 0;
            foreach (Talk t in talks)
            {
                string name = FileName(t.Save + (many && t.Campaign != campaign ? " (" + t.Campaign + ")" : ""), written);
                t.File = Folder + "/" + name;
                Files.Overwrite(Path.Combine(folder, name), "THE CONVERSATION WITH YOUR RULER IN THE SAVE '" + t.Save + "'" + (t.Campaign != campaign ? " OF ANOTHER CAMPAIGN" : "")
                                                         + (t.Also.Count > 0 ? " (AND " + t.Also.Count + " OTHER SAVE" + (t.Also.Count == 1 ? "" : "S") + " HOLDING THE VERY SAME, LISTED IN index.txt)" : "")
                                                         + ", AS IT WAS WHEN LAST SAVED (" + (t.Date ?? "?") + "; oldest first; without the order news of those days)\n" + t.Text + "\n");
                if (++n % FilesAStep == 0) yield return null;
            }
            var sb = new StringBuilder();
            sb.AppendLine("YOUR TALKS WITH YOUR RULER IN HIS OTHER SAVES (written at this load; the save he plays now is conversation.txt)");
            sb.AppendLine("Each file is the whole conversation a save had lived through when it was last saved, oldest first and dated as conversation.txt is. A save played on from another shares its beginning. "
                          + "Saves that hold the very same conversation (often a test run's own saves) share one file and one line here, which names them all. "
                          + "When the ruler refers to another save, an earlier test or something said there, read the file of that save, from where it bears on his words (an offset and a limit), not all of it.");
            if (talks.Count == 0) sb.AppendLine("(none: nothing was said to you in any other save)");
            foreach (Talk t in talks)
                sb.AppendLine("- '" + t.Save + "'" + (t.Campaign != campaign ? " (another campaign, " + t.Campaign + ")" : "") + ": saved at " + (t.Date ?? "?") + " (" + Clock(t.Wall) + "); "
                              + t.Words + (t.Words == 1 ? " message" : " messages") + " from him, " + t.Lines + " lines, " + (t.First ?? "?") + " to " + (t.Last ?? "?") + "; " + t.File
                              + (t.Also.Count > 0 ? "; the very same conversation is in " + t.Also.Count + " other save" + (t.Also.Count == 1 ? "" : "s") + ": " + string.Join(", ", t.Also.Select(a => "'" + a + "'")) : ""));
            Files.Overwrite(Path.Combine(folder, "index.txt"), sb.ToString());
            n = 0;
            foreach (string f in Directory.GetFiles(folder, "*.txt"))
                if (!written.Contains(Path.GetFileName(f)))
                {
                    try { System.IO.File.Delete(f); }
                    catch (IOException e) { Diag.Swallowed("an old file of the lieutenant's other talks", e); }
                    if (++n % (FilesAStep * 4) == 0) yield return null;
                }
            done?.Invoke(talks);
        }

        /// <summary>How a line of order news is told from the rest before it is read (Lieutenant.KeepNews writes it; within a text the quotation marks would stand behind a backslash).</summary>
        private const string NewsMark = ",\"news\":{\"h\":";

        /// <summary>Every line of a chat.jsonl but its order news, as written (Json.Raw, 0.21.5); a line half-written when the game closed is passed by.</summary>
        private static List<JObject> ReadAll(string file)
        {
            var list = new List<JObject>();
            try
            {
                using (var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var sr = new StreamReader(fs, Encoding.UTF8))
                {
                    string line;
                    while ((line = sr.ReadLine()) != null)
                    {
                        if (line.Trim().Length == 0 || line.IndexOf(NewsMark, StringComparison.Ordinal) >= 0) continue;
                        try { list.Add(Json.Raw(line)); }
                        catch (Newtonsoft.Json.JsonException) { }
                    }
                }
            }
            catch (Exception e) { Diag.Swallowed("reading " + Path.GetFileName(file), e); }
            return list;
        }

        /// <summary>
        /// The lines a history holds, in the file's order, by the very rule LabelledLines.Read uses (History.HoldsLine), asked only of the lines of its own sessions
        /// (a line of no session of the history is never held).
        /// </summary>
        internal static List<int> Held(List<JObject> all, Dictionary<string, List<int>> byLoad, History h)
        {
            var loads = new HashSet<string>(h.Before.Select(st => st.Load ?? ""), StringComparer.Ordinal);
            if (!string.IsNullOrEmpty(h.Load)) loads.Add(h.Load);
            var idx = new List<int>();
            foreach (string load in loads)
                if (byLoad.TryGetValue(load, out List<int> lines))
                    foreach (int i in lines)
                    {
                        JObject o = all[i];
                        if (h.HoldsLine((string)o["load"], (double?)o["h"] ?? double.NaN, (string)o["w"])) idx.Add(i);
                    }
            idx.Sort();
            return idx;
        }

        /// <summary>Newest first by the wall clock (0.21.5: as an instant when the note says its offset, so saves made in another time zone sort right).</summary>
        private static List<T> Newest<T>(IEnumerable<T> items, Func<T, string> wall)
            => items.OrderByDescending(x => WallTime.Parse(wall(x))?.SortKey ?? DateTime.MinValue).ThenByDescending(x => wall(x) ?? "", StringComparer.Ordinal).ToList();

        /// <summary>A save's name as a file's: what Windows takes, unique in the folder.</summary>
        private static string FileName(string save, HashSet<string> taken)
        {
            var sb = new StringBuilder();
            foreach (char c in save.Trim()) sb.Append(Path.GetInvalidFileNameChars().Contains(c) ? '_' : c);
            string stem = sb.Length > 0 ? sb.ToString().TrimEnd('.', ' ') : "save", name = stem + ".txt";
            for (int n = 2; !taken.Add(name); n++) name = stem + " " + n + ".txt";
            return name;
        }

        /// <summary>The save's wall clock as its note wrote it (0.21.5: never turned into this computer's time zone).</summary>
        private static string Clock(string wall)
            => WallTime.Parse(wall) is WallTime w ? w.Clock.ToString("MMM d, yyyy HH:mm", Text.Inv) + " by the clock" : "when, not known";
    }
}
