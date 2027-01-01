using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Newtonsoft.Json.Linq;

namespace BannerlordAgents
{
    /// <summary>
    /// The agent channel: plain files through which an agent outside the game (for the first tests, a separate Claude
    /// Code chat; later the war room) plays the watched realm. It sees only what the realm sees, and acts only through
    /// orders that the game checks.
    ///
    /// The bridge writes, in the realm's channel folder (Settings.AgentFolderFor):
    /// - pokes.log: one line per poke ("#12 | Summer 3, 1085, 14:00 | Enemy army in view: ..."). The agent watches it.
    ///   Poke numbers carry on across loads, so a number never means two different pokes.
    /// - poke.txt: the latest poke, written (swapped in whole) before its line appears in pokes.log: which number to
    ///   answer, the mode, and the full report with the reasons for the poke.
    /// - report.txt and council.txt: the situation now and the council's briefing, written when the war room puts a
    ///   council-request*.json in orders\ as a council sits (0.12.0); the lieutenant's report.txt every in-game hour.
    /// - spare.txt: the in-game hour, written as the player's own battle begins, for the war room's extra council (0.15.1). No agent reads it.
    /// - receipts.log: one line per order the agent gave (applied, checked in shadow mode, or refused and why), how long
    ///   the answer took after its poke, and later what became of each order. When the game's clock is stopped, a file
    ///   is acknowledged at once as RECEIVED and its orders answered when the clock runs again.
    /// The agent writes each answer as a JSON file into orders\. The folder is watched (Windows tells us when a file
    /// appears; a slow check every 10 s is the safety net). Each file is read once, answered in receipts.log, and moved
    /// to orders\done\. Files written before this game session began are set aside unread in orders\stale\, and an
    /// answer to a poke from before the last load is refused: the situation it answered no longer exists.
    ///
    /// Since 0.8 every watched realm has a channel of its own (Channel), in its own folder, numbering its own pokes; an
    /// answer in a realm's folder can order only that realm's lords. The first realm's channel is agent_dir.
    ///
    /// Modes (Settings.Agent): off; shadow (every order is checked against the game and receipted, none carried out);
    /// live (orders are carried out, but only by the lords in Settings.AgentLords). Worker thread, except Start; the
    /// orders themselves are carried out on the game's thread (Orders.FromAgent).
    /// </summary>
    internal static class AgentChannel
    {
        internal sealed class AgentOrder
        {
            public string File;
            /// <summary>For the next order of one done at once (a gift): the file of the answer both came in by; null for any other.</summary>
            public string Of;
            public int Index;
            public int Poke = -1;
            public string Lord, Do, Target, At, Why;
            /// <summary>The realm whose channel the order came in by (null: the first realm's, or the console).</summary>
            public string Realm;
            public readonly List<string> Lords = new List<string>();
            /// <summary>The holdings a tool that takes "places" works through (0.13): ids or names, in the order given.</summary>
            public readonly List<string> Places = new List<string>();
            public readonly Dictionary<string, double> Settings = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            /// <summary>It came out of an answer of my lieutenant's own (Dec 30, lieutenant.starts-whose): its answers lie in files named chat-N.json, which no other agent's do; one that comes by another way says so itself.</summary>
            public bool OfLieutenant { get => _ofLieutenant || System.Text.RegularExpressions.Regex.IsMatch(File ?? "", @"^chat-\d+\.json$"); set => _ofLieutenant = value; }
            private bool _ofLieutenant;
            /// <summary>Those of its settings that my starting values put in (Dec 30, OrderStarts); none but in my lieutenant's orders.</summary>
            public readonly List<string> Starts = new List<string>();
            /// <summary>The order to start when this one finishes (same lord).</summary>
            public JObject Then;
            /// <summary>The order as written (the lieutenant's party_ai reads its settings from it, 0.11.1).</summary>
            public JObject Raw;
            public DateTime Received;
            /// <summary>The tool run the order started (0.13, the episode index), once the game's thread started it; 0 for none.</summary>
            public int ToolRun;
            /// <summary>A guard order its lord goes on by himself, and after what (Runner.GoOnGuard): nobody gave it, so no receipt is written; null for an order given.</summary>
            public string ByItself;
            /// <summary>The next order of one that is over (then), or the guard its lord goes on: it starts even when it is the very order he still holds.</summary>
            public bool Follows;
            /// <summary>An order out of a front in my lieutenant's hands (Dec 30, FrontTalk): it is answered in that front's own receipts.</summary>
            public bool Front;
            /// <summary>The agent's own tool the order names, from its answer or its realm's library (0.13, OwnTools); null for ours.</summary>
            public Tools.ToolDef Tool;
            /// <summary>Why it can't be read (Dec 26, orders.read-alone): it is refused as its answer is taken; null for one that can.</summary>
            public string Unread;
            /// <summary>The first of its next orders that can't be read, left out with what was to follow it (orders.next-unreadable), and why: told in a receipt of its own; null for none.</summary>
            public string NextLeft, NextWhy;
            /// <summary>It stands for such a next order in its receipt: it never started.</summary>
            public bool LeftOut;
            /// <summary>Every order of the same answer, this one among them (Dec 7, KNOWN-FAULTS 43: a join is taken only when its army exists or a gather of the same answer forms it); null for one alone.</summary>
            public List<AgentOrder> Siblings;
        }

        /// <summary>
        /// What one answer file holds besides its orders (0.13): what kind of call wrote it (an answer or a council), the war room's
        /// folder for that call, and its tools, diplomatic acts and letters (each list as written; null when absent).
        /// </summary>
        internal sealed class Answer
        {
            public string Kind = "answer", Call, File;
            /// <summary>Its file could not be opened: it says nothing about the answer, which is read once the file is let go (Dec 26, orders.answer-once).</summary>
            public bool Closed;
            public int Poke = -1, Orders;
            public JArray ToolList, DiplomacyList, LetterList;
            /// <summary>Its watches (0.18, Watches): kept, changed or ended.</summary>
            public JArray WatchList;
            /// <summary>Its words to the commander of its army in battles against me (battle-word): kept, changed or ended.</summary>
            public JArray WordList;
            public int Tools => ToolList?.Count ?? 0;
            public int Diplomacy => DiplomacyList?.Count ?? 0;
            public int Letters => LetterList?.Count ?? 0;
            public int Watches => WatchList?.Count ?? 0;
            public int Words => WordList?.Count ?? 0;
        }

        /// <summary>The keys of an order that are not settings; any other number in an order is taken as a setting.</summary>
        private static readonly HashSet<string> OrderKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "lord", "do", "order", "verb", "target", "at", "place", "why", "lords", "settings", "then", "poke", "places",
            "tool_hash"   // the fingerprint of an agent's own order (Channel.Attach): one of digits alone, or with one e among them, reads as a number (Dec 30)
        };

        private static Timer _fallback;

        /// <summary>Is any agent's channel on (shadow or live)? Each agent has its own mode (Agents, since 0.9).</summary>
        public static bool On => Agents.AnyOn;

        /// <summary>Every agent's channel, in the order the settings list the agents.</summary>
        public static List<Channel> All => Agents.All.Select(a => a.Channel).ToList();

        /// <summary>The channel of the agent listed first (the console's and the smoke test's default).</summary>
        public static Channel Primary => Agents.For(null).Channel;

        /// <summary>A realm's channel (the first agent's for null or a realm without an agent).</summary>
        public static Channel For(string realm) => Agents.For(realm).Channel;

        /// <summary>The first agent's channel folder.</summary>
        public static string Dir => Primary.Dir;

        /// <summary>At session start: the slow safety-net check every 10 s, which also keeps each folder watch in place.</summary>
        public static void Start()
        {
            if (_fallback != null) return;
            _fallback = new Timer(_ =>
            {
                if (!On || !Live.CampaignRunning) return;
                foreach (Channel c in All.Concat(FrontTalk.Channels))
                {
                    c.EnsureWatcher();
                    c.RequestScan();
                }
            }, null, 1000, 10000);
        }

        /// <summary>The first agent's mode, in words (the console).</summary>
        public static string ModeText() => Primary.ModeText();

        /// <summary>A mode in words, as the agent reads it.</summary>
        public static string ModeText(string mode, string lords)
        {
            switch (mode)
            {
                case "live":
                    return "LIVE. " + (Text.Plain(lords ?? "all") == "all" ? "Every lord of yours obeys your orders."
                           : "Only these lords obey: " + lords + ". The others are led by the game's own AI, and orders for them are refused.");
                case "shadow":
                    return "SHADOW. Every order is checked against the game and answered in receipts.log, but none is carried out yet.";
                default:
                    return "OFF.";
            }
        }

        /// <summary>One line for the black box and agents.health (each realm's channel, when there is more than one).</summary>
        public static string StatusLine()
        {
            List<Channel> all = All;
            return all.Count == 1 ? all[0].StatusLine() : string.Join(" | ", all.Select(c => c.Realm + ": " + c.StatusLine()));
        }

        // the session's sums, for the summary and the console
        public static int AnswerFiles => All.Sum(c => c.AnswerFiles);
        public static int OrdersReceived => All.Sum(c => c.OrdersReceived);
        public static int Applied => All.Sum(c => c.Applied);
        public static int Checked => All.Sum(c => c.Checked);
        public static int Refused => All.Sum(c => c.Refused);
        /// <summary>Seconds since the oldest poke still waiting for any answer, in any channel, for the health row.</summary>
        public static double WaitingSeconds => All.Max(c => c.WaitingSeconds);

        /// <summary>Any thread: asks the worker to look at every orders folder.</summary>
        public static void RequestScan() { foreach (Channel c in All.Concat(FrontTalk.Channels)) c.RequestScan(); }

        /// <summary>Worker: the player's own battle has begun, so the game's clock stands still for minutes: each realm agent's war room may sit an extra council (0.15.1).</summary>
        public static void PlayerBattle(double hours)
        {
            foreach (Channel c in All) c.PlayerBattle(hours);
            Diag.Event("agent", "the player's battle began", new { hours, date = Text.When(hours) });
        }

        /// <summary>Worker: looks at every orders folder now.</summary>
        public static void Scan() { foreach (Channel c in All.Concat(FrontTalk.Channels)) c.Scan(); }

        /// <summary>The answer to one order, in the channel it came by.</summary>
        public static void Receipt(AgentOrder a, string status, string reason, double hours) => (a != null && a.Front ? FrontTalk.Channel : For(a?.Realm)).Receipt(a, status, reason, hours);

        /// <summary>What became of a diplomatic act (0.13), in the channel it came by.</summary>
        public static void DiploReceipt(DiploAct a, string status, string reason, double hours) => For(a?.Realm).DiploReceipt(a, status, reason, hours);

        /// <summary>In every receipt that refuses an answer for the game it was written for.</summary>
        private const string BeforeLoad = ", from before the game was loaded again";
        /// <summary>Why an answer to a poke of the game before is refused.</summary>
        internal static string AnswersBefore(int poke) => "it answers poke #" + poke + BeforeLoad;
        /// <summary>Is this refusal such a one? No matter of this game's, so the chronicle leaves it out.</summary>
        internal static bool IsFromBefore(string status, string reason) => status == "refused" && reason != null && reason.Contains(BeforeLoad);
        /// <summary>How the receipt of an order or act begins: its poke and its answer's file; the file alone for one left with its game that answers no poke (the lieutenant's).</summary>
        internal static string ReceiptOf(int poke, string file, bool before) => before && poke < 0 && file != null ? file : "poke #" + poke + ", " + file;

        /// <summary>
        /// An agent's order or diplomatic act that still waited for the clock when another game was loaded (Dec 23, GameQueue): not carried out, answered in its receipts, and
        /// counted for the realm's first look at the loaded game (CarryOn.LeftNote). Any thread.
        /// </summary>
        internal static void LeftBehind(object of)
        {
            var o = of as AgentOrder;
            var d = of as DiploAct;
            if (o == null && d == null) return;
            int poke = o?.Poke ?? d.Poke;
            CarryOn.NoteLeft(o != null ? o.Realm : d.Realm, poke, o != null);
            double hours = Diag.Hours;
            string file = o != null ? o.File : d.File;
            string why = (poke >= 0 || file == null ? AnswersBefore(poke) : "it is of " + file + BeforeLoad) + ", and was still waiting for the game's clock then, so it was not carried out";
            void Tell() { if (o != null) Receipt(o, "refused", why, hours); else DiploReceipt(d, "refused", why, hours); }
            // the helper answers at once, in the channel of the game that was left; from the game's thread it is the helper's next job, before the load's reset
            if (Background.IsWorker) Tell();
            else Background.Post("an answer left with its game", Tell);
        }

        /// <summary>What became of an agent's order later (arrived, given again, ended), in the first realm's channel.</summary>
        public static void Event(string text) => Primary.Event(text);

        /// <summary>What became of an agent's order later, in that realm's channel.</summary>
        public static void Event(string realm, string text) => For(realm).Event(text);

        /// <summary>
        /// The library of orders each agent can give, written into its channel as tools.txt once a session (the war room's system prompt
        /// reads it): ours, Party AI Controls' for the lieutenant (0.11.1), and since 0.13 the realm's own kept tools with their records;
        /// and each tool's whole definition as tools\(name).json, ours and the realm's own (docs/PLAN-0.13.md A1). With a realm: only the
        /// channels serving it, when its own library changed.
        /// </summary>
        public static void WriteLibrary(string realm = null)
        {
            if (!On) return;
            List<string> problems = Tools.Library.Problems();
            if (problems.Count > 0 && realm == null)
                Diag.Alarm("tool_library", "The tool library has " + problems.Count + " problems, so some orders will not work: " + string.Join("; ", problems.Take(3)) + ".", true);
            string text = Tools.Library.Text();
            int written = 0;
            foreach (Channel c in All)
            {
                if (realm != null && c.Realm != realm) continue;
                string own = c.Realm != null ? Tools.OwnLibrary.TextFor(c.Realm) : "";
                Files.Overwrite(Path.Combine(c.Dir, "tools.txt"), (c.IsLieutenant ? text + PacRules.LibraryText() : text) + (own.Length > 0 ? "\n" + own : ""));
                c.WriteDefinitions();
                written++;
            }
            Diag.Event("tool", "library written", new { tools = Tools.Library.All.Count, problems, channels = written, realm });
        }

        /// <summary>The watchdog's checks (its own thread; reads plain fields only).</summary>
        public static void CheckAlive() { foreach (Channel c in All) c.CheckAlive(); }

        // ---------- numbering (the campaign's poke file) ----------

        internal static string NumberFile(string campaignPokesFile)
            => Path.Combine(Path.GetDirectoryName(campaignPokesFile), Path.GetFileNameWithoutExtension(campaignPokesFile) + ".number");

        /// <summary>
        /// The highest poke number a campaign has used, kept in pokes_&lt;realm&gt;.number beside its poke file. The first
        /// time, it is read from the whole poke file: each of its lines holds a whole report, longer than any tail worth
        /// reading, so a look at the file's end found no number and the numbers began again at #1 (first live test, Oct 9).
        /// </summary>
        internal static int HighestIn(string campaignPokesFile)
        {
            if (campaignPokesFile == null) return 0;
            try
            {
                string kept = NumberFile(campaignPokesFile);
                if (System.IO.File.Exists(kept) && int.TryParse(System.IO.File.ReadAllText(kept).Trim(), NumberStyles.Integer, Text.Inv, out int n)) return n;
                if (!System.IO.File.Exists(campaignPokesFile)) return 0;
                const string marker = "{\"type\":\"poke\",\"number\":";
                int best = 0;
                using (var fs = new FileStream(campaignPokesFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var sr = new StreamReader(fs, Encoding.UTF8))
                {
                    string line;
                    while ((line = sr.ReadLine()) != null)
                    {
                        if (!line.StartsWith(marker, StringComparison.Ordinal)) continue;
                        int j = marker.Length;
                        while (j < line.Length && char.IsDigit(line[j])) j++;
                        if (int.TryParse(line.Substring(marker.Length, j - marker.Length), NumberStyles.Integer, Text.Inv, out int v) && v > best) best = v;
                    }
                }
                return best;
            }
            catch (Exception e)
            {
                Diag.Swallowed("reading the campaign's highest poke number", e);
                return 0;
            }
        }

        /// <summary>The last number after the marker in the end of a file (lines start with it when atLineStart).</summary>
        internal static int LastNumberIn(string path, string marker, bool atLineStart)
        {
            try
            {
                if (path == null || !System.IO.File.Exists(path)) return 0;
                string tail;
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    long start = Math.Max(0, fs.Length - 64 * 1024);
                    fs.Seek(start, SeekOrigin.Begin);
                    using (var sr = new StreamReader(fs, Encoding.UTF8)) tail = sr.ReadToEnd();
                }
                int best = 0, at = -1;
                if (atLineStart)
                {
                    int i = tail.LastIndexOf("\n" + marker, StringComparison.Ordinal);
                    if (i >= 0) at = i + 1 + marker.Length;
                    else if (tail.StartsWith(marker, StringComparison.Ordinal)) at = marker.Length;
                }
                else
                {
                    int i = tail.LastIndexOf(marker, StringComparison.Ordinal);
                    if (i >= 0) at = i + marker.Length;
                }
                if (at < 0) return 0;
                int j = at;
                while (j < tail.Length && char.IsDigit(tail[j])) j++;
                if (j > at) int.TryParse(tail.Substring(at, j - at), out best);
                return best;
            }
            catch (Exception e)
            {
                Diag.Swallowed("reading the last poke number", e);
                return 0;
            }
        }

        // ---------- reading an answer ----------

        /// <summary>
        /// Reads one answer file: {"poke": 12, "orders": [{"lord": ..., "do": ..., "target": ..., "why": ...}], "note": ...}.
        /// A bare list of orders, or a single order, is accepted too.
        /// </summary>
        public static bool Parse(string path, out int poke, out List<AgentOrder> orders, out string error) => Parse(path, out poke, out orders, out _, out error);

        /// <summary>The same, with what else the answer holds (0.13): its kind, its call's folder, its tools, diplomatic acts and letters.</summary>
        public static bool Parse(string path, out int poke, out List<AgentOrder> orders, out Answer answer, out string error)
        {
            poke = -1;
            orders = new List<AgentOrder>();
            answer = new Answer { File = Path.GetFileName(path) };
            error = null;
            string text;
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var sr = new StreamReader(fs)) text = sr.ReadToEnd();
            }
            catch (Exception e) { error = e.Message; answer.Closed = true; return false; }
            JToken root;
            try { root = JToken.Parse(text); }
            catch (Exception e) { error = "not valid JSON: " + e.Message; return false; }

            JArray list;
            if (root is JObject obj)
            {
                poke = int.TryParse(Word(obj["poke"]), NumberStyles.Integer, Text.Inv, out int number) ? number : -1;
                list = obj["orders"] as JArray;
                // one order, or a word, where the list belongs: read as the only one
                if (list == null && !OrderFields.Empty(obj["orders"])) list = new JArray(obj["orders"]);
                if (list == null && obj["lord"] != null)
                {
                    var alone = (JObject)obj.DeepClone();
                    alone.Remove("poke");   // the answer's own, read above
                    list = new JArray(alone);
                }
                if (list == null) list = new JArray();
                answer.Kind = (Word(obj["kind"]) ?? "answer").Trim().ToLowerInvariant();
                answer.Call = Word(obj["call"]);
                answer.ToolList = ListOf(obj["tools"]);
                answer.DiplomacyList = ListOf(obj["diplomacy"]);
                answer.LetterList = ListOf(obj["letters"]);
                answer.WatchList = obj["watch"] as JArray ?? obj["watches"] as JArray ?? ListOf(obj["watch"]);
                answer.WordList = ListOf(obj["battle_word"]);
            }
            else if (root is JArray arr) list = arr;
            else { error = "expected an object with \"orders\""; return false; }

            int i = 0;
            foreach (JToken t in list)
            {
                AgentOrder a = ReadOne(t, ++i, poke, Path.GetFileName(path));
                a.Index = i;
                orders.Add(a);
            }
            answer.Poke = poke;
            answer.Orders = orders.Count;
            return true;
        }

        // ontology:begin read-answer
        /// <summary>
        /// One order of an answer, read by itself (Dec 26, orders.read-alone). One that can't be read has the reason in Unread. Of its next orders the first that can't be read is left
        /// out, with all that was to follow it (NextLeft, orders.next-unreadable). Until then an order that was only a word, and next orders written as a list, were gone without a word;
        /// a list where a word belongs broke the reading off, at every look anew, so none of the realm's answers was read any more.
        /// </summary>
        private static AgentOrder ReadOne(JToken t, int index, int poke, string file)
        {
            string why = t is JObject ? WhyUnread(t) : "order " + index + " of your answer isn't written as an order: each is an object of its own, for example {\"lord\": \"...\", \"do\": \"...\"}";
            var o = t as JObject;
            if (why != null) return new AgentOrder { File = file, Poke = poke, Received = DateTime.Now, Lord = Word(o?["lord"]), Do = string.IsNullOrEmpty(LieutenantWords.VerbOf(o)) ? null : LieutenantWords.VerbOf(o), Raw = o, Unread = why };
            string left = null, leftWhy = null;
            for (JObject at = o; left == null && at != null; at = at["then"] as JObject)
            {
                Settle(at);
                JToken next = at["then"];
                if (next == null) break;
                if (!OrderFields.Empty(next))
                {
                    // new numbers for an order under way take none (orders.next-at-once); it was gone without a word
                    leftWhy = string.Equals(LieutenantWords.VerbOf(at), "adjust", StringComparison.OrdinalIgnoreCase) ? "adjust takes no next order" : WhyUnread(next);
                    if (leftWhy == null) continue;
                    left = LieutenantWords.Called(next);
                }
                at.Remove("then");
            }
            AgentOrder a = OrderFrom(o, null, poke, file);
            a.NextLeft = left;
            a.NextWhy = leftWhy;
            return a;
        }

        /// <summary>
        /// An order that can be read, put as everything behind this reads it, each of its next ones like the order itself: its name under "do", a place or lord written as a list as the first of it, words
        /// alone in its lists, and a number in quotes as a number. A next order was looked into in five places, each its own way: a list in its "at" threw there, after the answer's letters were sent.
        /// </summary>
        private static void Settle(JObject o)
        {
            if (o["do"] == null)
            {
                string key = o["order"] != null ? "order" : "verb";
                if (o[key] != null) { o["do"] = o[key]; o.Remove(key); }
            }
            foreach (string k in new[] { "at", "place", "target" })
                if (o[k] is JArray) { string word = Str(o[k]); if (word == null) o.Remove(k); else o[k] = word; }
            if (o["at"]?.Type == JTokenType.Null) o.Remove("at");   // the place may stand under "place"
            foreach (JProperty p in Numbers(o).ToList())
                if (p.Value.Type == JTokenType.String && Number((string)p.Value, out double d)) p.Value = d;
        }

        private static bool Number(string text, out double d) => double.TryParse(text, NumberStyles.Float, Text.Inv, out d) && !double.IsNaN(d) && !double.IsInfinity(d);

        /// <summary>What stands in an order where its numbers do: in "settings", or under a name of its own at the top.</summary>
        private static IEnumerable<JProperty> Numbers(JObject o) => ((o["settings"] as JObject)?.Properties() ?? Enumerable.Empty<JProperty>()).Concat(o.Properties().Where(p => !OrderKeys.Contains(p.Name)));

        /// <summary>Has our order of this name a number called so? An adjust's can be any order's. (One of the agent's own orders is looked into once it is known which: OwnNumbers.)</summary>
        private static bool HasNumber(string verb, string name)
        {
            switch ((verb ?? "").Trim().ToLowerInvariant())
            {
                case "gift": return name == "amount" || name == "keep";
                case "grain": return name == "amount" || name == "keep_days";
                case "wages": return name == "cap";
                case "boost": return name == "cohesion";
                case "adjust": return Tools.Library.All.Values.Any(d => d.Settings.ContainsKey(name));
                default: return Tools.Library.Get((verb ?? "").Trim().ToLowerInvariant())?.Settings.ContainsKey(name) == true;
            }
        }

        /// <summary>
        /// The first of an order's numbers that is none, in words for the agent; null when all are. Anything in "settings" is one, at the top only what the order has a number for, since a remark of the
        /// agent's own may stand there. Yes and no are refused, not guessed at: for a storm 0 is the game's own commander, not "no storm".
        /// </summary>
        internal static string BadNumber(JObject o, Func<string, bool> has)
        {
            foreach (JProperty p in Numbers(o))
            {
                if (p.Parent == o && !has(p.Name)) continue;
                JToken v = p.Value;
                if (v.Type == JTokenType.Integer || v.Type == JTokenType.Float || OrderFields.Empty(v) || (v.Type == JTokenType.String && Number((string)v, out _))) continue;
                return "\"" + p.Name + "\" is " + (v.Type == JTokenType.Boolean ? ((bool)v ? "true" : "false") : v is JArray ? "a list" : v is JObject ? "an object" : "a word") + ", and a number belongs there";
            }
            return null;
        }

        /// <summary>Why this can't be read as an order (LieutenantWords.Unread, one reading for every agent), with what is of the wrong kind named; null when it can.</summary>
        private static string WhyUnread(JToken t) => (t is JObject o ? WrongKind(o) : null) ?? LieutenantWords.Unread(t);

        /// <summary>What in an order is of the wrong kind, in words for the agent (orders.unreadable); null when nothing is.</summary>
        private static string WrongKind(JObject o)
        {
            string Is(string k) => "\"" + k + "\" is " + (o[k] is JArray ? "a list" : o[k] is JObject ? "an object" : "neither a list nor an object");
            foreach (string k in new[] { "do", "order", "verb", "lord", "why" })
                if (o[k] is JContainer) return Is(k) + ", and " + (k == "why" ? "a sentence" : "one word") + " belongs there";
            JToken poke = o["poke"];
            if (poke != null && poke.Type != JTokenType.Null && !int.TryParse(Word(poke), NumberStyles.Integer, Text.Inv, out _)) return "\"poke\" is no whole number";
            foreach (string k in new[] { "at", "place", "target" })
                if (o[k] is JObject || (o[k] is JArray a && a.Count > 0 && !(a[0] is JValue))) return (o[k] is JObject ? Is(k) : "\"" + k + "\" holds no word") + ", and one word belongs there";
            foreach (string k in new[] { "lords", "places" })
            {
                if (o[k] == null || o[k].Type == JTokenType.Null || o[k].Type == JTokenType.String) continue;
                if (!(o[k] is JArray l)) return "\"" + k + "\" is " + (o[k] is JObject ? "an object" : "no word") + ", and a list of words belongs there";
                if (l.FirstOrDefault(x => x is JContainer) is JToken wrong) return "\"" + k + "\" holds " + (wrong is JObject ? "an object" : "a list") + ", and it is a list of words";
            }
            if (!OrderFields.Empty(o["settings"]) && !(o["settings"] is JObject)) return Is("settings").Replace("neither a list nor an object", "a word or a number") + ", and an object with names and numbers belongs there";
            return BadNumber(o, name => HasNumber(LieutenantWords.VerbOf(o), name));
        }

        /// <summary>What belongs in a list, written without one: a list of one (null for nothing).</summary>
        private static JArray ListOf(JToken t) => t as JArray ?? (OrderFields.Empty(t) ? null : new JArray(t));

        /// <summary>Where a next order leads or whom it is aimed at, with a space before it, for the line of the order before it; empty for neither. A place written as a list is the first of it, as when its turn comes.</summary>
        internal static string Where(JObject next)
        {
            string at = Str(next["at"]) ?? Str(next["target"]);
            return at != null ? " " + at : "";
        }

        /// <summary>A value written as one word or number; null for anything else (a list, an object, nothing).</summary>
        internal static string Word(JToken t) => t is JValue v && v.Type != JTokenType.Null ? Convert.ToString(v.Value, CultureInfo.InvariantCulture) : null;

        /// <summary>
        /// For the tests alone (null in the game): called with an answer's file, an agent's once its letters and acts are handled and before its orders are, my lieutenant's before it is read; one that
        /// throws breaks the answer off.
        /// </summary>
        internal static Action<string> Answering;
        // ontology:end read-answer

        /// <summary>
        /// A bare number, or one in quotes (Dec 30: "keep_days": "5" on a way that doesn't pass Settle was dropped without a word, and the usual number taken). What is no number at all is
        /// refused before it comes here, with the reason (BadNumber).
        /// </summary>
        private static bool IsNumber(JToken v, out double n)
        {
            n = 0;
            if (v.Type == JTokenType.Integer || v.Type == JTokenType.Float) { n = (double)v; return true; }
            return v.Type == JTokenType.String && double.TryParse((string)v, NumberStyles.Float, Text.Inv, out n) && !double.IsNaN(n) && !double.IsInfinity(n);
        }

        /// <summary>
        /// One order from its JSON: lord, do, at (a holding) or target (a lord), lords (a list), settings (numbers, also
        /// accepted at the order's top level), why, and then (the next order, for the same lord). Also used for "then".
        /// </summary>
        public static AgentOrder OrderFrom(JObject o, string lord, int poke, string file)
        {
            var a = new AgentOrder
            {
                File = file, Index = 1, Poke = (int?)o["poke"] ?? poke, Received = DateTime.Now,
                Lord = (string)o["lord"] ?? lord, Do = (string)(o["do"] ?? o["order"] ?? o["verb"]),
                Target = Str(o["target"]), At = Str(o["at"] ?? o["place"]), Why = (string)o["why"], Then = o["then"] as JObject, Raw = o
            };
            JToken lords = o["lords"];
            if (lords is JArray arr) a.Lords.AddRange(arr.Select(Str).Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()));
            else if (lords != null && lords.Type == JTokenType.String) a.Lords.AddRange(((string)lords).Split(',').Select(x => x.Trim()).Where(x => x.Length > 0));
            // a tool's list of holdings (0.13): ids or names, in order
            JToken places = o["places"];
            if (places is JArray pa) a.Places.AddRange(pa.Select(Str).Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()));
            else if (places != null && places.Type == JTokenType.String) a.Places.AddRange(((string)places).Split(',').Select(x => x.Trim()).Where(x => x.Length > 0));
            if (o["settings"] is JObject set)
                foreach (JProperty p in set.Properties())
                    if (IsNumber(p.Value, out double n)) a.Settings[p.Name] = n;
            foreach (JProperty p in o.Properties())
                if (!OrderKeys.Contains(p.Name) && IsNumber(p.Value, out double n)) a.Settings[p.Name] = n;
            if (o[OrderStarts.Mark] is JArray put) a.Starts.AddRange(put.Select(x => (string)x).Where(a.Settings.ContainsKey));
            // a next order naming a tool its answer wrote carries that tool's fingerprint (Channel.Attach): it starts that very tool
            if (o["tool_hash"] is JValue th && th.Type == JTokenType.String) a.Tool = Tools.OwnLibrary.ByHash((string)th);
            return a;
        }

        /// <summary>
        /// An answer's orders with its gifts of gold first, then its wage caps, the rest in the order given (0.16: a recruiting order is checked against the cap the
        /// answer sets; 0.18.3: and against the gold a gift in the same answer brings).
        /// </summary>
        /// <summary>A planned follow-up's kind, by its answer file's name (Dec 7, KNOWN-FAULTS 29): "review" (a council's answer), "lords question", or null for a wake's own answer.</summary>
        public static string FollowUpKind(string file) => Channel.IsReviewFile(file) ? "review" : Channel.IsLordsFile(file) ? "lords question" : null;

        public static List<AgentOrder> WagesFirst(List<AgentOrder> orders)
            => orders.OrderBy(o => string.Equals((o.Do ?? "").Trim(), "gift", StringComparison.OrdinalIgnoreCase) ? 0 : string.Equals((o.Do ?? "").Trim(), "wages", StringComparison.OrdinalIgnoreCase) ? 1 : 2).ToList();

        /// <summary>An id written as a string, a number or ["id"].</summary>
        internal static string Str(JToken t)
        {
            if (t == null || t.Type == JTokenType.Null) return null;
            if (t is JArray a) return a.Count > 0 ? Str(a[0]) : null;
            return ((string)t)?.Trim().Trim('[', ']');
        }
    }

    /// <summary>One watched realm's agent channel (AgentChannel): its folder, its pokes, the answers in it and their receipts.</summary>
    internal sealed class Channel
    {
        private sealed class PokeInfo
        {
            public DateTime Wall;
            public double Hours;
            public int Answers;
        }

        /// <summary>The late answer's record of this channel's pokes (0.13.22, LateAnswer).</summary>
        private readonly LateAnswer.Book _late = new LateAnswer.Book();

        /// <summary>The agent whose channel this is (Agents).</summary>
        private readonly RealmAgent _agent;

        private Timer _recheck;
        private FileSystemWatcher _watcher;
        private string _watchedDir;
        private int _scanQueued;
        private readonly Dictionary<int, PokeInfo> Pokes = new Dictionary<int, PokeInfo>();
        private readonly Dictionary<string, int> Unreadable = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        /// <summary>My lieutenant's answers whose file could not be opened, with how many looks found them so.</summary>
        private readonly Dictionary<string, int> _held = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private const int HeldTold = 5, HeldFast = 150;
        private readonly HashSet<string> Shown = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        /// <summary>
        /// The ids the agent itself wrote in its orders and watches this session (Dec 7, KNOWN-FAULTS 26): a receipt that quotes one back reveals nothing, so the fog check
        /// takes them as known (a watch naming Naltûr and a gift to Svana were flagged).
        /// </summary>
        private readonly HashSet<string> Named = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly Regex IdLike = new Regex(@"(?<![\w\]])\[?([A-Za-z][A-Za-z0-9]*_[A-Za-z0-9_]+)\]?", RegexOptions.Compiled);

        /// <summary>The ids the agent wrote this session (worker), for the fog check.</summary>
        public string[] NamedIds() => Named.ToArray();
        private static readonly Regex Brackets = new Regex(@"\[([^\]\s]+)\]", RegexOptions.Compiled);
        private string _shownFile;
        private int _lastPoke = -1, _before = -1, _next;
        private DateTime _sessionStart = DateTime.Now;
        private bool _leftoversChecked;
        private DateTime _waitingSince = DateTime.MinValue;
        private int _waitingFor = -1;
        private bool _silenceAlarmed, _scanAlarmed, _closed;
        /// <summary>The newest poke the agent has answered this session, and what happened since, for the next poke.</summary>
        private int _lastAnswered = -1;
        private readonly List<KeyValuePair<int, List<string>>> PokeReasons = new List<KeyValuePair<int, List<string>>>();
        /// <summary>The news that did not call the agent and rides each poke (0.15, the wake rule's digest).</summary>
        private readonly List<KeyValuePair<int, List<string>>> PokeDigests = new List<KeyValuePair<int, List<string>>>();
        private readonly List<KeyValuePair<DateTime, string>> Lines = new List<KeyValuePair<DateTime, string>>();

        /// <summary>When the folder was last checked (Stopwatch ticks); the watchdog alarms if this stops.</summary>
        public long LastScan;
        public int AnswerFiles, OrdersReceived, Applied, Checked, Refused;

        public Channel(RealmAgent agent) { _agent = agent; }

        /// <summary>The war room's request for its council's briefing, in the orders folder (0.12.0): council-request*.json.</summary>
        public const string BriefingRequest = "council-request";

        /// <summary>The realm (null: the stand-in agent before a campaign, or in the smoke test).</summary>
        public string Realm => _agent.Realm;
        public string Dir => _agent.Config.ChannelDir;
        public bool On => _agent.On;
        public string Mode => _agent.Config.Mode;
        public string ModeText() => AgentChannel.ModeText(_agent.Config.Mode, _agent.Config.Lords);
        /// <summary>The player's lieutenant's channel (since 0.10): it gets the player's words (chat.json), never pokes.</summary>
        public bool IsLieutenant => _agent.Config.IsLieutenant;
        /// <summary>A news wake's report for this agent (0.14): full, shadow or theatre.</summary>
        public string NewsMode => _agent.Config.News;
        /// <summary>The newest poke sent (-1: none yet this session).</summary>
        public int LastPoke => _lastPoke;
        /// <summary>The newest poke sent has had no answer yet (0.15: the wake rule waits for it, so the next report is fresh when the war room can read it).</summary>
        public bool AwaitingAnswer => _lastPoke >= 0 && _lastPoke > _lastAnswered;

        /// <summary>The in-game hour and date, each reported hour, for the war room's council clock between pokes (0.15: fewer pokes must not make councils late).</summary>
        public void Clock(double hours) => Files.Overwrite(Path.Combine(Dir, "clock.txt"), hours.ToString("R", Text.Inv) + "\n" + Text.When(hours));

        /// <summary>
        /// The player's own battle has begun (0.15.1): told to a realm agent's war room, which may sit an extra council or, continuous, write its handover. Since 0.18.2
        /// the lieutenant's war room is told too: a continuous lieutenant writes its handover there while the clock stands still.
        /// </summary>
        public void PlayerBattle(double hours)
        {
            if (On) Files.Overwrite(Path.Combine(Dir, "spare.txt"), hours.ToString("R", Text.Inv));
        }

        /// <summary>The news that did not call the agent, to ride poke n (0.15): told in WHAT CHANGED, where the council's words are read too.</summary>
        public void Digest(int n, List<string> lines)
        {
            PokeDigests.Add(new KeyValuePair<int, List<string>>(n, lines));
            if (PokeDigests.Count > 300) PokeDigests.RemoveRange(0, PokeDigests.Count - 300);
        }

        // ---------- the lieutenant's chat (0.10) ----------

        /// <summary>The highest chat number in the channel's chats.log, so numbers carry on across loads (-1: none yet).</summary>
        public int LastChatNumber() => AgentChannel.LastNumberIn(Path.Combine(Dir, "chats.log"), "#", true);

        /// <summary>
        /// The player's words for the lieutenant: the save's whole conversation so far (conversation.txt, which the lieutenant may
        /// read, 0.11.1), chat.json (swapped in whole), then a line in chats.log. Worker.
        /// </summary>
        public void WriteChat(int n, object chat, string said, string conversation = null, string watches = null)
        {
            Paths.Ensure(OrdersDir);
            if (conversation != null)
                Files.Overwrite(Path.Combine(Dir, "conversation.txt"), "THE WHOLE CONVERSATION WITH YOUR RULER IN THIS SAVE (oldest first)\n" + (conversation.Length > 0 ? conversation : "(nothing yet)") + "\n");
            string line = Json.Line(chat);
            // 0.31.0: the lieutenant's watches as they stand on this hour (YOUR WATCHES), read here on the helper's thread, which owns them
            if (watches != null)
            {
                Newtonsoft.Json.Linq.JObject o = Newtonsoft.Json.Linq.JObject.Parse(line);
                o["watches"] = watches;
                line = o.ToString(Newtonsoft.Json.Formatting.None);
            }
            Files.Overwrite(Path.Combine(Dir, "chat.json"), line);
            Files.Append(Path.Combine(Dir, "chats.log"), "#" + n + " | " + DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture) + " | you: " + said);
            Files.FlushAll();
        }
        private string OrdersDir => Path.Combine(Dir, "orders");
        /// <summary>In an alarm, which realm's channel (only when there is more than one).</summary>
        private string Whose => Realm != null && Agents.All.Count > 1 ? "(" + Realm + ") " : "";

        /// <summary>Seconds since the oldest poke still waiting for any answer, for the health row.</summary>
        public double WaitingSeconds => _waitingSince == DateTime.MinValue ? 0 : (DateTime.Now - _waitingSince).TotalSeconds;

        /// <summary>The channel is replaced (a new campaign): its folder is no longer watched, and it reads no more answers (a look at the folder may still be queued).</summary>
        public void Close()
        {
            _closed = true;
            try { _watcher?.Dispose(); } catch { }
            _watcher = null;
            try { _recheck?.Dispose(); } catch { }
            _recheck = null;
        }

        /// <summary>A new campaign session (worker): forget the last one's pokes; ids it was shown are kept per campaign and realm.</summary>
        public void Reset(string dataDir)
        {
            Pokes.Clear();
            Unreadable.Clear();
            _held.Clear();
            Shown.Clear();
            Named.Clear();
            _lastPoke = -1;
            _before = -1;
            _next = 0;
            _sessionStart = DateTime.Now;
            _leftoversChecked = false;
            _waitingSince = DateTime.MinValue;
            _waitingFor = -1;
            _silenceAlarmed = false;
            _lastAnswered = -1;
            PokeReasons.Clear();
            PokeDigests.Clear();
            _late.Clear();
            Lines.Clear();
            AnswerFiles = OrdersReceived = Applied = Checked = Refused = 0;
            _shownFile = dataDir != null ? Path.Combine(dataDir, Realm == null ? "ids_shown.txt" : "ids_shown_" + Realm + ".txt") : null;
            try
            {
                if (_shownFile != null && System.IO.File.Exists(_shownFile))
                    foreach (string id in System.IO.File.ReadAllLines(_shownFile)) if (id.Trim().Length > 0) Shown.Add(id.Trim());
            }
            catch (Exception e) { Diag.Swallowed("reading the ids shown to the agent", e); }
            _lagFile = dataDir != null ? Path.Combine(dataDir, Realm == null ? "order_delay.json" : "order_delay_" + Realm + ".json") : null;
            ReadLags();
        }

        /// <summary>One line for the black box and agents.health.</summary>
        public string StatusLine()
        {
            string wait = _waitingSince == DateTime.MinValue ? "no poke waiting" : "poke #" + _waitingFor + " unanswered for " + (int)WaitingSeconds + " s";
            return Mode + "; last poke #" + _lastPoke + "; " + wait + "; answer files " + AnswerFiles + ", orders " + OrdersReceived
                   + " (" + Applied + " applied, " + Checked + " checked, " + Refused + " refused)";
        }

        // ---------- numbering ----------

        /// <summary>
        /// The next poke number. Numbers carry on from the channel's pokes.log and this campaign's own poke file, so a
        /// number never comes back after a load. Worker thread.
        /// </summary>
        public int NextNumber(string campaignPokesFile)
        {
            EnsureBefore(campaignPokesFile);
            if (_next <= _before) _next = _before + 1;
            int n = _next++;
            if (campaignPokesFile != null) Files.Overwrite(AgentChannel.NumberFile(campaignPokesFile), n.ToString(Text.Inv));
            return n;
        }

        private void EnsureBefore(string campaignPokesFile)
        {
            if (_before >= 0) return;
            string realm = Realm ?? Brain.Latest?.Watched;
            if (campaignPokesFile == null && realm != null) campaignPokesFile = Path.Combine(Brain.Dir, "pokes_" + realm + ".jsonl");
            _before = Math.Max(AgentChannel.LastNumberIn(Path.Combine(Dir, "pokes.log"), "#", true), AgentChannel.HighestIn(campaignPokesFile));
            _next = _before + 1;
            if (_before > 0) Diag.Event("agent", "poke numbers carry on", new { realm = Realm, from = _before + 1 });
        }

        /// <summary>The highest number a poke to this agent has had in this campaign, also when none was sent yet in this session, where LastPoke knows none (Dec 30, RetreatRest). Worker thread.</summary>
        public int HighestPoke
        {
            get { EnsureBefore(null); return Math.Max(_before, _next - 1); }
        }

        // ---------- what the agent reads ----------

        /// <summary>The newest poke the agent answered this session (-1 before its first answer).</summary>
        public int LastAnswered => _lastAnswered;

        /// <summary>
        /// What the agent has not heard since its last answer: the reasons of the pokes that came after the one it
        /// answered (the current poke's own reasons are in WHY YOU ARE ASKED NOW), and what became of its orders.
        /// </summary>
        public string SinceLastAnswer(int current, View now = null)
        {
            if (_lastAnswered < 0 || !Pokes.TryGetValue(_lastAnswered, out PokeInfo last))
                return "- This is the first poke you answer in this game session; the report below has everything.";
            var sb = new StringBuilder();
            // 0.13.22: an answer that took effect hours after its report comes first, with what changed meanwhile where its orders act
            string late = now != null ? _late.Tell(now, current, Realm) : null;
            if (late != null) sb.AppendLine(late);
            var seen = new HashSet<string>();
            int shown = 0, more = 0;
            foreach (KeyValuePair<int, List<string>> kv in PokeReasons)
            {
                if (kv.Key <= _lastAnswered || kv.Key >= current) continue;
                foreach (string r in kv.Value)
                {
                    if (!seen.Add(r)) continue;
                    if (shown >= 40) { more++; continue; }
                    sb.AppendLine("- (#" + kv.Key + ") " + r);
                    shown++;
                }
            }
            if (more > 0) sb.AppendLine("- ... and " + more + " more.");
            if (shown == 0) sb.AppendLine("- No other pokes came since your last answer (to #" + _lastAnswered + ").");
            var quiet = new List<string>();
            foreach (KeyValuePair<int, List<string>> kv in PokeDigests)
                if (kv.Key > _lastAnswered && kv.Key <= current)
                    foreach (string r in kv.Value) if (seen.Add(r)) quiet.Add(r);
            if (quiet.Count > 0)
            {
                sb.AppendLine("Quieter news since then, which did not call you:");
                foreach (string q in quiet.Take(40)) sb.AppendLine("- " + q);
                if (quiet.Count > 40) sb.AppendLine("- ... and " + (quiet.Count - 40) + " more.");
            }
            // the tools' call-backs are already among the reasons above
            List<string> lines = Lines.Where(l => l.Key >= last.Wall && !l.Value.StartsWith("tool: ", StringComparison.Ordinal)).Select(l => l.Value).ToList();
            if (lines.Count > 0)
            {
                sb.AppendLine("What became of your orders since then:");
                foreach (string l in lines.Skip(Math.Max(0, lines.Count - 30))) sb.AppendLine("- " + l);
                if (lines.Count > 30) sb.AppendLine("- (" + (lines.Count - 30) + " earlier lines are in receipts.log)");
            }
            return sb.ToString().TrimEnd();
        }

        /// <summary>
        /// A poke for the agent: poke.json (for the war room: the number, the in-game hour, the campaign, the realm and
        /// this load, by which it tells a reloaded save), then poke.txt, then its line in pokes.log, each swapped in whole.
        /// </summary>
        public void OnPoke(int n, double hours, List<Trigger> triggers, string report, object meta = null, string stale = null, View view = null)
        {
            _lastPoke = n;
            Pokes[n] = new PokeInfo { Wall = DateTime.Now, Hours = hours };
            _late.Poked(n, hours, view);
            PokeReasons.Add(new KeyValuePair<int, List<string>>(n, triggers.Select(t => t.Text).ToList()));
            if (PokeReasons.Count > 300) PokeReasons.RemoveRange(0, PokeReasons.Count - 300);
            if (_waitingSince == DateTime.MinValue) { _waitingSince = DateTime.Now; _waitingFor = n; }
            Paths.Ensure(OrdersDir);
            Files.Overwrite(Path.Combine(Dir, "poke.json"), Json.Line(meta ?? new { Number = n, Hours = hours, Date = Text.When(hours) }));
            string head = "POKE #" + n + ", " + Text.When(hours) + "\n"
                          + "Answer with one orders file in orders\\ that says \"poke\": " + n + ".\n"
                          + "Your orders right now: " + ModeText() + "\n" + (stale ?? "") + "\n";
            Files.Overwrite(Path.Combine(Dir, "poke.txt"), head + report);
            string first = triggers.Count > 0 ? triggers[0].Text : "";
            Files.Append(Path.Combine(Dir, "pokes.log"), "#" + n + " | " + Text.When(hours) + " | " + first + (triggers.Count > 1 ? " (and " + (triggers.Count - 1) + " more)" : ""));
            Files.FlushAll();
            RememberIds(report);
            // 0.26.0: the map keeps the steady pace until it is answered
            MapPace.NotePokes(true);
        }

        /// <summary>The situation report (report.txt): the lieutenant's every in-game hour, a realm agent's when its war room asks for its council (0.12.0).</summary>
        public void OnHour(double hours, string report)
        {
            string head = "SITUATION AT " + Text.When(hours) + " (" + (IsLieutenant ? "refreshed every in-game hour" : "written for your council of war")
                          + (_lastPoke >= 0 ? "; the latest poke is #" + _lastPoke : "") + ")\n"
                          + "Your orders right now: " + ModeText() + "\n\n";
            Files.Overwrite(Path.Combine(Dir, "report.txt"), head + report);
            RememberIds(report);
        }

        /// <summary>The briefing for a council of war (Facts.Council), written when the war room asks as a council sits (0.12.0; every in-game hour before).</summary>
        public void WriteCouncil(string text)
        {
            Files.Overwrite(Path.Combine(Dir, "council.txt"), text);
            RememberIds(text);
        }

        /// <summary>Every id the agent is shown, so an order naming any other id can be flagged.</summary>
        /// <summary>Text the agent may be shown on asking (0.14: a news wake's question book): its ids count as shown, as a report's do.</summary>
        public void Shows(string text) => RememberIds(text);

        private void RememberIds(string report)
        {
            List<string> fresh = null;
            foreach (Match m in Brackets.Matches(report ?? ""))
            {
                string id = m.Groups[1].Value;
                if (id == "brackets") continue;   // the report's own "Ids in [brackets]" line
                if (Shown.Add(id)) (fresh ?? (fresh = new List<string>())).Add(id);
            }
            if (fresh == null || _shownFile == null) return;
            try { System.IO.File.AppendAllLines(_shownFile, fresh); }
            catch (Exception e) { Diag.Swallowed("keeping the ids shown to the agent", e); }
        }

        /// <summary>Look-up files written, and left alone because nothing in them changed.</summary>
        internal sealed class LookupCount
        {
            public int Written, Unchanged;
        }

        /// <summary>
        /// The look-up files, one per id, for details on request; files no longer written are removed. Since 0.12.0 only the files
        /// whose text changed are written, and in place: written beside the old one and swapped in, 216 of them took 1.2 s with the
        /// virus scanner holding each new file (run 20261025-1417-C2), and a look-up is one small file the agent reads whole.
        /// </summary>
        public LookupCount WriteLookups(Dictionary<string, string> files)
        {
            if (!On || files == null) return null;
            string dir = Paths.Ensure(Path.Combine(Dir, "lookups"));
            var count = new LookupCount();
            var keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, string> kv in files)
            {
                string name = Safe(kv.Key) + ".txt";
                keep.Add(name);
                if (Files.WriteIfChanged(Path.Combine(dir, name), kv.Value)) count.Written++;
                else count.Unchanged++;
            }
            try
            {
                foreach (string f in Directory.GetFiles(dir, "*.txt"))
                    if (!keep.Contains(Path.GetFileName(f)))
                    {
                        System.IO.File.Delete(f);
                        Files.Forget(f);
                    }
            }
            catch (Exception e) { Diag.Swallowed("tidying the look-up files", e); }
            Diag.Count("files:look-ups written", count.Written);
            Diag.Count("files:look-ups unchanged", count.Unchanged);
            return count;
        }

        // ---------- a news wake's clock and question book (0.14) ----------

        private readonly List<double> _lags = new List<double>();
        private readonly HashSet<int> _lagPokes = new HashSet<int>();
        private const int LagsKept = 60, LagsNeeded = 5;

        /// <summary>
        /// In-game hours from a poke to its fast answer's first order taking effect, over this session's last 60 answers: as a rule (the median)
        /// and one answer in ten (the 90th); the run's measures (7 and 20 hours, Nov 2) until five answers are in.
        /// </summary>
        public void Lag(out double usual, out double late) => Spread(_lags, Theatre.DefaultUsualLag, Theatre.DefaultLateLag, out usual, out late);

        // 0.25.0 (item 11): review answers measured apart, from the hour of the briefing the review read to its first order taking effect
        private readonly List<double> _reviewLags = new List<double>();
        private readonly HashSet<string> _reviewFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<int> _reviewPokes = new HashSet<int>();
        private readonly Dictionary<string, double> _reviewRead = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        private double _briefingHours = double.NaN;
        private long _usualBits = BitConverter.DoubleToInt64Bits(Theatre.DefaultUsualLag);
        /// <summary>The run's measure of review answers (run 20261125-2341-C2: a median 16.4 hours from the wake, 45 of 143 at 20 or more), until five are in.</summary>
        public const double DefaultReviewUsualLag = 16, DefaultReviewLateLag = 30;

        /// <summary>In-game hours from a review's briefing to its answer's first order taking effect, as a rule and for one review in ten (0.25.0, item 11).</summary>
        public void ReviewLag(out double usual, out double late) => Spread(_reviewLags, DefaultReviewUsualLag, DefaultReviewLateLag, out usual, out late);

        /// <summary>The wake answers' usual delay, for the game's thread (votes): kept as plain bits, written by the worker.</summary>
        public double UsualLagNow => BitConverter.Int64BitsToDouble(Interlocked.Read(ref _usualBits));

        /// <summary>A review's briefing was written from this hour (Brain.Briefing): the hour its answer's delay counts from.</summary>
        public void BriefingWritten(double hours) => _briefingHours = hours;

        /// <summary>An answer file read (Answered): a review's is timed from the briefing written last, and its poke marks the lords question after it as the review's.</summary>
        internal void ReviewAnswerRead(string file, int poke)
        {
            if (!IsReviewFile(file)) return;
            if (!double.IsNaN(_briefingHours)) _reviewRead[file] = _briefingHours;
            if (poke >= 0) _reviewPokes.Add(poke);
        }

        /// <summary>Has this campaign measured enough wake answers (else the earlier runs' figure stands, and is said to be one)?</summary>
        public bool LagMeasured => _lags.Count >= LagsNeeded;
        /// <summary>The same for review answers.</summary>
        public bool ReviewLagMeasured => _reviewLags.Count >= LagsNeeded;

        // Dec 7 (KNOWN-FAULTS 21: after each game launch the first five reviews were told 16 hours, the figure of run 20261125-2341-C2, where this run measured 4 to 6):
        // the measures are kept in the campaign's records, per realm, and taken up again at the next load
        private string _lagFile;

        /// <summary>The measures kept from an earlier game session of this campaign, taken up when none is measured yet this launch.</summary>
        private void ReadLags()
        {
            if (_lagFile == null || _lags.Count > 0 || _reviewLags.Count > 0 || !System.IO.File.Exists(_lagFile)) return;
            try
            {
                JObject o = JObject.Parse(System.IO.File.ReadAllText(_lagFile));
                foreach (JToken t in o["wake"] as JArray ?? new JArray()) if (t.Type == JTokenType.Float || t.Type == JTokenType.Integer) _lags.Add((double)t);
                foreach (JToken t in o["review"] as JArray ?? new JArray()) if (t.Type == JTokenType.Float || t.Type == JTokenType.Integer) _reviewLags.Add((double)t);
                if (_lags.Count > LagsKept) _lags.RemoveRange(0, _lags.Count - LagsKept);
                if (_reviewLags.Count > LagsKept) _reviewLags.RemoveRange(0, _reviewLags.Count - LagsKept);
                Lag(out double usualNow, out _);
                Interlocked.Exchange(ref _usualBits, BitConverter.DoubleToInt64Bits(usualNow));
                Diag.Event("agent", "order delay taken up", new { realm = Realm, wake = _lags.Count, review = _reviewLags.Count });
            }
            catch (Exception e) { Diag.Swallowed("reading the kept order delay", e); }
        }

        /// <summary>The measures written down, for the next game session of this campaign (once per measured answer).</summary>
        private void KeepLags()
        {
            if (_lagFile == null) return;
            try { Files.Overwrite(_lagFile, Json.Line(new { Realm, Wake = _lags.Select(x => Math.Round(x, 2)).ToList(), Review = _reviewLags.Select(x => Math.Round(x, 2)).ToList() })); }
            catch (Exception e) { Diag.Swallowed("keeping the order delay", e); }
        }

        private static void Spread(List<double> lags, double usualDefault, double lateDefault, out double usual, out double late)
        {
            usual = usualDefault;
            late = lateDefault;
            if (lags.Count < LagsNeeded) return;
            List<double> sorted = lags.OrderBy(x => x).ToList();
            usual = sorted[sorted.Count / 2];
            late = Math.Max(usual, sorted[Math.Min(sorted.Count - 1, (int)Math.Ceiling(sorted.Count * 0.9) - 1)]);
        }

        /// <summary>Is this answer file a review's (a council answer, "poke-N-council-...")?</summary>
        internal static bool IsReviewFile(string file) => file != null && file.IndexOf("-council-", StringComparison.OrdinalIgnoreCase) >= 0;
        /// <summary>Is this answer file the follow-up question about lords with no order ("poke-N-lords-...")?</summary>
        internal static bool IsLordsFile(string file) => file != null && file.IndexOf("-lords-", StringComparison.OrdinalIgnoreCase) >= 0;

        /// <summary>
        /// The question book of a poke (book\poke-N.json) or a council (book\council.json), for the war room's look_up, list and chronicle
        /// questions; written before the poke itself, and only the newest 40 poke books are kept.
        /// </summary>
        public void WriteBook(string name, string json)
        {
            if (!On || json == null) return;
            string dir = Paths.Ensure(Path.Combine(Dir, "book"));
            Files.Overwrite(Path.Combine(dir, name + ".json"), json);
            try
            {
                List<FileInfo> old = new DirectoryInfo(dir).GetFiles("poke-*.json").OrderByDescending(f => f.LastWriteTimeUtc).Skip(40).ToList();
                foreach (FileInfo f in old) f.Delete();
            }
            catch (Exception e) { Diag.Swallowed("tidying the question books", e); }
        }

        /// <summary>The war room's request for the newest hour before a question (0.18.1), in the orders folder: book-request*.json.</summary>
        public const string BookRequest = "book-request";

        /// <summary>
        /// Module 0.30.0: the war room's request for one page made on asking (an enemy's page whose first line only its book or look-up files hold), in the orders folder:
        /// page-request*.json, {"page": its tag}. Answered in book\pages\(request).txt: "ok" or "none: why" on the first line, then the page.
        /// </summary>
        public const string PageRequest = "page-request";

        /// <summary>The answer to a page request (module 0.30.0): written beside and moved in whole, so the war room never reads half of it; answers older than five minutes go.</summary>
        public void WritePage(string request, string page, string problem)
        {
            if (!On || string.IsNullOrEmpty(request)) return;
            try
            {
                string dir = Paths.Ensure(Path.Combine(Dir, "book", "pages"));
                string to = Path.Combine(dir, request + ".txt"), tmp = to + ".part";
                System.IO.File.WriteAllText(tmp, (page != null ? "ok" : "none: " + (problem ?? "not made")) + "\n" + (page ?? ""), new UTF8Encoding(false));
                if (System.IO.File.Exists(to)) System.IO.File.Delete(to);
                System.IO.File.Move(tmp, to);
                foreach (string f in Directory.GetFiles(dir))
                    if ((DateTime.UtcNow - System.IO.File.GetLastWriteTimeUtc(f)).TotalMinutes > 5) System.IO.File.Delete(f);
            }
            catch (Exception e) { Diag.Swallowed("writing a page made on asking", e); }
        }

        /// <summary>
        /// Has the war room given up on this request for the newest hour (0.25.0, item 12, contract (c): an empty book-request-ID.withdrawn beside where the request was)? The
        /// mark is taken away when it is found; the request itself went when it was read. Worker.
        /// </summary>
        public bool Withdrawn(string request)
        {
            if (string.IsNullOrEmpty(request)) return false;
            string f = Path.Combine(OrdersDir, request + ".withdrawn");
            try
            {
                if (!System.IO.File.Exists(f)) return false;
                System.IO.File.Delete(f);
                Diag.Event("agent", "book request withdrawn", new { realm = Realm, request });
                return true;
            }
            catch (Exception e) { Diag.Swallowed("reading a withdrawn book request", e); return false; }
        }

        /// <summary>Withdrawn marks nobody took away (their request was written before they came) go after two minutes (0.25.0).</summary>
        private void TidyWithdrawn()
        {
            try
            {
                foreach (string f in Directory.GetFiles(OrdersDir, "*.withdrawn"))
                    if ((DateTime.UtcNow - System.IO.File.GetLastWriteTimeUtc(f)).TotalMinutes > 2) System.IO.File.Delete(f);
            }
            catch (Exception e) { Diag.Swallowed("tidying withdrawn book requests", e); }
        }

        /// <summary>
        /// The answer to a request for the newest hour (0.18.1): book\now.txt, written after the book and the view file, naming the request, the hour they are of, its date,
        /// and what went wrong (empty when nothing did). The war room waits for its own request's name in it.
        /// </summary>
        public void BookStamp(string request, double hours, string problem)
        {
            if (!On) return;
            string dir = Paths.Ensure(Path.Combine(Dir, "book"));
            Files.Overwrite(Path.Combine(dir, "now.txt"), (request ?? "") + "\n" + (double.IsNaN(hours) ? "" : hours.ToString("R", Text.Inv)) + "\n" + (double.IsNaN(hours) ? "" : Text.When(hours)) + "\n" + (problem ?? "") + "\n");
        }

        /// <summary>Each tool's whole definition as tools\(name).json (0.13, A1): ours and the realm's own kept tools; files no longer written are removed.</summary>
        public void WriteDefinitions()
        {
            string dir = Paths.Ensure(Path.Combine(Dir, "tools"));
            var keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            void Put(string name, string json)
            {
                if (json == null) return;
                string file = Safe(name) + ".json";
                keep.Add(file);
                Files.WriteIfChanged(Path.Combine(dir, file), json);
            }
            foreach (Tools.ToolDef d in Tools.Library.All.Values) Put(d.Name, d.Json);
            if (Realm != null)
                foreach (KeyValuePair<string, string> kv in Tools.OwnLibrary.Definitions(Realm)) Put(kv.Key, kv.Value);
            try
            {
                foreach (string f in Directory.GetFiles(dir, "*.json"))
                    if (!keep.Contains(Path.GetFileName(f)))
                    {
                        System.IO.File.Delete(f);
                        Files.Forget(f);
                    }
            }
            catch (Exception e) { Diag.Swallowed("tidying the tools' definitions", e); }
        }

        private static string Safe(string id)
        {
            var sb = new StringBuilder(id.Length);
            foreach (char c in id) sb.Append(char.IsLetterOrDigit(c) || c == '_' || c == '-' ? c : '_');
            return sb.ToString();
        }

        // ---------- what the agent writes ----------

        public void EnsureWatcher()
        {
            string dir = OrdersDir;
            if (_watcher != null && string.Equals(_watchedDir, dir, StringComparison.OrdinalIgnoreCase)) return;
            try
            {
                _watcher?.Dispose();
                Paths.Ensure(dir);
                var w = new FileSystemWatcher(dir, "*.json")
                {
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size,
                    IncludeSubdirectories = false,
                    InternalBufferSize = 64 * 1024
                };
                w.Created += (s, e) => RequestScan();
                w.Changed += (s, e) => RequestScan();
                w.Renamed += (s, e) => RequestScan();
                w.Error += (s, e) =>
                {
                    Diag.Swallowed("watching the agent's orders folder", e.GetException());
                    _watcher = null;
                    RequestScan();
                };
                w.EnableRaisingEvents = true;
                _watcher = w;
                _watchedDir = dir;
                Diag.Event("agent", "watching the orders folder", new { realm = Realm, dir });
            }
            catch (Exception e)
            {
                _watcher = null;
                Diag.Swallowed("watching the agent's orders folder", e);
            }
        }

        /// <summary>Any thread: asks the worker to look at the orders folder (once, however many times it is asked meanwhile).</summary>
        public void RequestScan()
        {
            if (!On || !Live.CampaignRunning) return;
            if (Interlocked.Exchange(ref _scanQueued, 1) == 1) return;
            Background.PostFirst("agent orders folder", () =>
            {
                try { Scan(); }
                finally { Interlocked.Exchange(ref _scanQueued, 0); }
            });
        }

        private readonly object _scanGate = new object();

        /// <summary>
        /// One look into the orders folder, one at a time whichever thread asks (Dec 27, orders.answer-once). In the game only the helper looks; in the tests their own thread does too, and both together
        /// could take the same answer.
        /// </summary>
        public void Scan() { lock (_scanGate) ScanNow(); }

        private void ScanNow()
        {
            LastScan = System.Diagnostics.Stopwatch.GetTimestamp();
            _scanAlarmed = false;
            // a game was loaded and this is still the channel of the one that was left (Dec 23): what lies in the folder waits for the loaded game's channel, which knows what it may take
            if (_closed || Background.HelperBehind) return;
            if (!Directory.Exists(OrdersDir)) { Paths.Ensure(OrdersDir); return; }
            if (!_leftoversChecked) SetAsideLeftovers();
            TidyWithdrawn();
            bool fresh = false;
            foreach (string f in Directory.GetFiles(OrdersDir, "*.json").OrderBy(System.IO.File.GetLastWriteTimeUtc))
            {
                // the war room asks for its council's briefing (0.12.0): written from the newest hour (it moves the request in whole); since 0.25.0 in small steps
                // between the helper's other jobs (Writes), the hour's fresh book with it
                if (Path.GetFileName(f).StartsWith(BriefingRequest, StringComparison.OrdinalIgnoreCase))
                {
                    try { System.IO.File.Delete(f); }
                    catch (Exception e) { Diag.Swallowed("removing the war room's request for a briefing", e); }
                    try { Brain.Briefing(_agent); }
                    catch (Exception e) { Diag.Error("writing the council's briefing", e); }
                    continue;
                }
                // the war room asks for the newest hour before a question of the agent's (0.18.1): the question book and the view file written afresh, since 0.25.0 in
                // small steps (Writes), skipped when the war room withdraws the request first
                if (Path.GetFileName(f).StartsWith(BookRequest, StringComparison.OrdinalIgnoreCase))
                {
                    string request = Path.GetFileNameWithoutExtension(f);
                    try { System.IO.File.Delete(f); }
                    catch (Exception e) { Diag.Swallowed("removing the war room's request for a fresh book", e); }
                    try { Brain.FreshBook(_agent, request); }
                    catch (Exception e) { Diag.Error("writing the question book on the war room's asking", e); BookStamp(request, double.NaN, "it could not be written (" + e.Message + ")"); }
                    continue;
                }
                // module 0.30.0: the war room asks for one page made on asking (an agent's look_up of an enemy whose first line only it holds); the request is moved in whole
                if (Path.GetFileName(f).StartsWith(PageRequest, StringComparison.OrdinalIgnoreCase))
                {
                    string request = Path.GetFileNameWithoutExtension(f), key = null;
                    try { key = (string)Newtonsoft.Json.Linq.JObject.Parse(System.IO.File.ReadAllText(f))["page"]; }
                    catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                    {
                        Unreadable.TryGetValue(f, out int pageTries);
                        if (pageTries + 1 < 5) { Unreadable[f] = pageTries + 1; fresh = true; continue; }
                    }
                    catch (Exception e) { Diag.Swallowed("reading the war room's request for a page", e); }
                    Unreadable.Remove(f);
                    try { System.IO.File.Delete(f); }
                    catch (Exception e) { Diag.Swallowed("removing the war room's request for a page", e); }
                    if (string.IsNullOrWhiteSpace(key)) { WritePage(request, null, "the request named no page"); continue; }
                    try { Brain.PageOnRequest(_agent, request, key); }
                    catch (Exception e) { Diag.Error("making a page on the war room's asking", e); WritePage(request, null, "it could not be made (" + e.Message + ")"); }
                    continue;
                }
                // the war room's "check a tool" asks for a try on the newest hour (0.13): answered at once (it moves the request in whole)
                if (Path.GetFileName(f).StartsWith(ToolCheckRequest, StringComparison.OrdinalIgnoreCase))
                {
                    // Dec 7 (KNOWN-FAULTS 60): a request that cannot be read yet (still being written: "being used by another process") waits for the next look, as an
                    // unreadable answer does, five looks at most; it was answered "The request could not be read." on the first failed read
                    Unreadable.TryGetValue(f, out int checkTries);
                    if (!AnswerToolCheck(f, checkTries + 1 >= 5)) { Unreadable[f] = checkTries + 1; fresh = true; continue; }
                    Unreadable.Remove(f);
                    continue;
                }
                if ((DateTime.UtcNow - System.IO.File.GetLastWriteTimeUtc(f)).TotalMilliseconds < 300) { fresh = true; continue; }   // still being written
                if (_handled.Count > 0 && _handled.Contains(FileKey(f))) { MoveDone(f); continue; }
                // the lieutenant's answer to the player's words (0.10): its own path, through the game's thread
                if (Path.GetFileName(f).StartsWith("chat-", StringComparison.OrdinalIgnoreCase))
                {
                    // only the lieutenant answers the player (Dec 24): from any other agent's folder such a file would give orders, and the player's gold, on words never said to it
                    if (!_agent.Config.IsLieutenant)
                    {
                        MoveDone(f);
                        Diag.Count("agent:chat files not taken");
                        Diag.Event("answer", "chat file from no lieutenant", new { realm = Realm, file = Path.GetFileName(f) });
                        Line("file " + Path.GetFileName(f) + ": NOT TAKEN, only the ruler's lieutenant answers his words, so nothing in it was carried out");
                        continue;
                    }
                    // ontology:begin read-answer
                    // one that another program holds says nothing about the answer: it is read once it is let go (Dec 26, orders.answer-once)
                    if (!Opens(f))
                    {
                        _held.TryGetValue(f, out int looks);
                        _held[f] = ++looks;
                        // told once, after some two seconds, as a realm agent's is (Dec 27: nobody learned of it, and my lieutenant seemed to go on thinking)
                        if (looks == HeldTold) Diag.Alarm("lieutenant_held", "The lieutenant's answer " + Path.GetFileName(f) + " is there, but its file can't be opened, as when another program holds it. It is read once it can be.");
                        if (looks < HeldFast) fresh = true;   // after about a minute the slow look goes on with it
                        continue;
                    }
                    _held.Remove(f);
                    // reading it that breaks off isn't tried again (Dec 26, lieutenant.answer-broken): nothing of it has reached the game, since it is handed over in the last step
                    string chatError, sayAgain = "";
                    bool taken;
                    try { AgentChannel.Answering?.Invoke(f); taken = FrontTalk.Owns(this) ? FrontTalk.ReadAnswer(f, Realm, out chatError) : Lieutenant.ReadAnswer(f, Realm, out chatError); }
                    catch (Exception e)
                    {
                        Diag.Error("reading the lieutenant's answer", e);
                        taken = false;
                        chatError = e.Message.TrimEnd('.');
                        sayAgain = " Nothing of it was carried out: say your words of " + Path.GetFileNameWithoutExtension(f) + " again if they still stand.";
                    }
                    if (!taken)
                    {
                        Unreadable.TryGetValue(f, out int tries);
                        if (sayAgain.Length == 0 && ++tries < 5) { Unreadable[f] = tries; fresh = true; continue; }
                        Diag.Alarm("lieutenant_unreadable", "The lieutenant's answer " + Path.GetFileName(f) + " could not be read (" + chatError + ")." + sayAgain);
                    }
                    Unreadable.Remove(f);
                    MoveDone(f, taken || sayAgain.Length > 0);
                    // ontology:end read-answer
                    continue;
                }
                if (!AgentChannel.Parse(f, out int poke, out List<AgentChannel.AgentOrder> orders, out AgentChannel.Answer ans, out string error))
                {
                    Unreadable.TryGetValue(f, out int tries);
                    if (++tries < 5) { Unreadable[f] = tries; fresh = true; continue; }
                    Unreadable.Remove(f);
                    bool gone = !ans.Closed && MoveDone(f, false);   // one that another program holds stays where it is, and is read once it is let go
                    Diag.Count("agent:unreadable");
                    Diag.Event("answer", "unreadable", new { realm = Realm, file = Path.GetFileName(f), error });
                    Diag.Alarm("agent_unreadable", Whose + "An answer file from the agent could not be read: " + Path.GetFileName(f) + " (" + error + ")." + (gone ? "" : " It is tried again."));
                    if (gone) Line("file " + Path.GetFileName(f) + ": UNREADABLE and so REFUSED whole, nothing in it was carried out (" + error + ")");
                    continue;
                }
                Unreadable.Remove(f);
                // ontology:begin read-answer
                try
                {
                    foreach (AgentChannel.AgentOrder o in orders) o.Realm = Realm;
                    Episodes.Answer(Realm, poke, Path.GetFileName(f), ans, Diag.Hours);
                    Answered(f, poke, orders, ans);
                }
                catch (Exception e) { BrokeOff(f, poke, e); }
                // ontology:end read-answer
                MoveDone(f);
            }
            // 0.26.0: the pokes still waiting, once this look's orders are handed to the game's thread
            MapPace.NotePokes();
            if (fresh)
            {
                if (_recheck == null) _recheck = new Timer(_ => RequestScan(), null, Timeout.Infinite, Timeout.Infinite);
                _recheck.Change(400, Timeout.Infinite);
            }
        }

        // ontology:begin read-answer
        /// <summary>The answers that were handled and whose file could not be set aside, by name and time: they are not handled again (Dec 26, orders.broken-answer; until then their orders and letters went out at each look).</summary>
        private readonly HashSet<string> _handled = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private static bool Opens(string f)
        {
            try { using (new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) return true; }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return false; }
        }

        private static string FileKey(string f) => f + " " + System.IO.File.GetLastWriteTimeUtc(f).Ticks;

        /// <summary>
        /// Handling an answer broke off for a reason nobody foresaw (Dec 26, orders.broken-answer): the alarm, and a line for the agent, whose next message brings it. The file is set aside after it as
        /// every answer's is. Until then it stayed in the folder: each look handled its letters again and broke off at the same place, and no later answer was read.
        /// </summary>
        private void BrokeOff(string f, int poke, Exception e)
        {
            string name = Path.GetFileName(f);
            Diag.Error("handling an agent's answer", e);
            Diag.Count("agent:broke off");
            Diag.Event("answer", "broke off", new { realm = Realm, file = name, poke, error = e.Message });
            Diag.Alarm("agent_answer_broke_off", Whose + "Handling the agent's answer " + name + " broke off (" + e.Message + "). It is set aside and not read again.");
            Line("poke #" + poke + ", " + name + ": BROKE OFF. All its orders were REFUSED, since handling the answer broke off (" + e.Message.TrimEnd('.') + "). Its letters, acts, tools and watches count where a receipt of theirs says so, now or once the clock runs.");
        }
        // ontology:end read-answer

        /// <summary>One answer file: timed against its poke, checked, and handed to the game's thread (or refused here).</summary>
        private void Answered(string f, int poke, List<AgentChannel.AgentOrder> orders, AgentChannel.Answer ans = null)
        {
            string name = Path.GetFileName(f);
            AnswerFiles++;
            Diag.Count("agent:files");
            // Dec 7 (KNOWN-FAULTS 29): every order of the file counts, those refused here (from before a load, their tool refused) too, so applied, checked and refused add up
            OrdersReceived += orders.Count;
            if (orders.Count > 0) Diag.Count("agent:orders", orders.Count);
            // 0.25.0 (item 11): a review's answer is timed from the hour of the briefing it read
            ReviewAnswerRead(name, poke);
            DateTime written = SafeCreation(f);
            DateTime read = DateTime.Now;
            Pokes.TryGetValue(poke, out PokeInfo pi);
            double afterPoke = pi != null ? (written - pi.Wall).TotalSeconds : -1;
            int newer = poke >= 0 && _lastPoke > poke ? _lastPoke - poke : 0;
            // Dec 7 (KNOWN-FAULTS 29): a review's answer and the lords question after a wake are follow-ups by design, counted by kind, never as second answers or as
            // answers to a poke already replaced (235 and 196 of the run's such counts were these)
            string followUp = AgentChannel.FollowUpKind(name);
            bool duplicate = followUp == null && pi != null && pi.Answers > 0;
            if (pi != null && followUp == null) pi.Answers++;
            bool earlier = poke >= 0 && !Pokes.ContainsKey(poke);
            if (afterPoke >= 0) Diag.Sample("agent:answer seconds", afterPoke);
            if (followUp != null) Diag.Count("agent:follow-up:" + followUp);
            else if (newer > 0 && !earlier) Diag.Count("agent:outdated");
            if (duplicate) Diag.Count("agent:duplicate");
            if (poke < 0) Diag.Count("agent:no poke number");
            Diag.Event("answer", "file", new
            {
                realm = Realm, file = name, poke, orders = orders.Count, written = written.ToString("HH:mm:ss.fff"), read_delay_s = Math.Round((read - written).TotalSeconds, 2),
                after_poke_s = afterPoke >= 0 ? Math.Round(afterPoke, 1) : (double?)null, newer_pokes_out = newer, duplicate, clock_running = Watchdog.ClockRunning
            });
            if (_silenceAlarmed) Log.Line(Whose + "The agent answered again, " + (int)((DateTime.Now - _waitingSince).TotalMinutes) + " minutes after poke #" + _waitingFor + ".");
            _silenceAlarmed = false;
            _waitingSince = DateTime.MinValue;
            _waitingFor = -1;
            if (poke >= 0 && pi != null && poke > _lastAnswered) _lastAnswered = poke;

            EnsureBefore(null);
            // Dec 7 (KNOWN-FAULTS 55): an answer that comes after the load to a wake made at or before the save this session loaded from is taken, as one waiting at the load is
            if (poke >= 0 && poke <= _before && !Pokes.ContainsKey(poke) && !_takenAtLoad.Contains(name) && CarryOn.TakesByPoke(Realm, poke)) TakeAtLoad(name, poke, written);
            if (poke >= 0 && poke <= _before && !Pokes.ContainsKey(poke) && !_takenAtLoad.Contains(name))
            {
                Diag.Count("agent:before load", orders.Count);
                foreach (AgentChannel.AgentOrder o in orders)
                    Receipt(o, "refused", AgentChannel.AnswersBefore(poke) + "; the situation has changed, so nothing in it was carried out", Diag.Hours);
                if (orders.Count == 0 || ans?.Tools > 0) Line("file " + name + " (poke #" + poke + "): answers a poke from before the game was loaded again; nothing changes" + (ans?.Tools > 0 ? ", its tools included" : ""));
                return;
            }
            // the answer's own tools first (0.13, docs/PLAN-0.13.md A8): checked, then kept, changed, retired or used once, so its orders can name them
            var refusedTools = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, Tools.ToolDef> theirs = ans?.Tools > 0 ? TakeTools(name, poke, ans, refusedTools) : null;
            // its diplomatic acts (0.13, B2): checked here against the realm's screens as last copied, carried out on the game's thread
            if (ans?.Diplomacy > 0) TakeDiplomacy(name, poke, ans);
            // its letters to allies (0.13, B5): checked and delivered here
            if (ans?.Letters > 0) TakeLetters(name, poke, ans);
            // its watches (0.18): kept, changed or ended here, read every hour from the next
            if (ans?.Watches > 0) TakeWatches(name, poke, ans);
            // its words to its army's commander: at once, also while the clock stands still; one that waited for it would come after the battle it was meant for (battle-word.at-once)
            if (ans?.Words > 0) TakeWords(name, poke, ans, orders);
            AgentChannel.Answering?.Invoke(f);
            if (orders.Count == 0) { if (theirs == null && !(ans?.Diplomacy > 0) && !(ans?.Letters > 0) && !(ans?.Watches > 0) && !(ans?.Words > 0)) Line("file " + name + " (poke #" + poke + "): no orders in it; nothing changes"); return; }
            // ontology:begin read-answer
            foreach (AgentChannel.AgentOrder o in orders.Where(x => x.Unread == null)) { Attach(o, theirs); OwnNumbers(o); NotAhead(o, poke); }
            // what can't be read is refused by itself, and the rest goes on (Dec 26, orders.read-alone)
            foreach (AgentChannel.AgentOrder o in orders.Where(x => x.Unread != null)) Receipt(o, "refused", o.Unread, Diag.Hours);
            orders = orders.Where(o => o.Unread == null).ToList();
            // ontology:end read-answer
            foreach (AgentChannel.AgentOrder o in orders) CheckIds(o);
            List<AgentChannel.AgentOrder> refused = orders.Where(o => refusedTools.ContainsKey((o.Do ?? "").Trim())).ToList();
            foreach (AgentChannel.AgentOrder o in refused)
                Receipt(o, "refused", "its tool " + o.Do.Trim().ToLowerInvariant() + " was refused (" + refusedTools[o.Do.Trim()] + ")", Diag.Hours);
            orders = orders.Except(refused).ToList();
            if (orders.Count == 0) return;
            // ontology:begin read-answer
            // a next order that can't be read is left out and told; its lord's own order goes on (orders.next-unreadable)
            foreach (AgentChannel.AgentOrder o in orders.Where(x => x.NextLeft != null))
                Receipt(new AgentChannel.AgentOrder { File = "then", Index = 1, Poke = o.Poke, Received = o.Received, Realm = o.Realm, Lord = o.Lord, Do = o.NextLeft, LeftOut = true },
                        "refused", o.NextWhy + ". It is left out with all that was to follow it; the order before it is not touched by this", Diag.Hours);
            // ontology:end read-answer
            // what this answer's orders name, for a late answer's note in the next poke (0.13.22); a council answers from its own briefing, not the poke's report
            if (ans == null || ans.Kind == "answer") _late.Answered(poke, orders);
            if (!Watchdog.ClockRunning)
            {
                Diag.Count("agent:waited for clock", orders.Count);
                Line("poke #" + poke + ", " + name + ": RECEIVED " + orders.Count + " order" + (orders.Count == 1 ? "" : "s") + ". The game's clock is stopped right now "
                     + "(paused, in a menu or in a battle), so they will be checked and carried out when it runs again, and answered here then.");
            }
            // wage caps first (0.16): a recruiting order he cannot pay for is refused up front, so a cap the same answer raises counts, wherever it stands in the answer
            orders = AgentChannel.WagesFirst(orders);
            foreach (AgentChannel.AgentOrder o in orders) o.Siblings = orders;
            foreach (AgentChannel.AgentOrder o in orders)
            {
                AgentChannel.AgentOrder order = o;
                Background.ToMain.Enqueue(() => Orders.FromAgent(order), order);
            }
        }

        /// <summary>
        /// An answer's tools (0.13, A8), each checked and then kept, changed, retired or used once in the realm's library (in shadow mode
        /// checked only); each answered in receipts.log. Returns the usable ones by name for this answer's orders; refused gets the others.
        /// </summary>
        private Dictionary<string, Tools.ToolDef> TakeTools(string file, int poke, AgentChannel.Answer ans, Dictionary<string, string> refused)
        {
            var written = new Dictionary<string, Tools.ToolDef>(StringComparer.OrdinalIgnoreCase);
            Tools.OwnLibrary lib = Tools.OwnLibrary.For(Realm);
            double hours = Diag.Hours;
            bool changed = false;
            int i = 0;
            foreach (JToken t in ans.ToolList)
            {
                i++;
                Tools.OwnLibrary.Taken r;
                try
                {
                    r = lib != null ? lib.Take(t as JObject, poke, ans.Kind, file, hours, Mode == "shadow")
                                    : new Tools.OwnLibrary.Taken { Name = AgentChannel.Word((t as JObject)?["name"]), Status = "refused", Reason = "your realm has no library: no agent folder serves it" };
                }
                catch (Exception e)
                {
                    Diag.Error("taking an agent's tool", e);
                    r = new Tools.OwnLibrary.Taken { Name = AgentChannel.Word((t as JObject)?["name"]), Status = "refused", Reason = "it could not be read (" + e.Message + ")" };
                }
                ToolReceipt(poke, file, i, r, hours);
                if (r.Name == null) continue;
                if (r.Usable) written[r.Name] = r.Def;
                else if (r.Status == "refused") refused[r.Name] = r.Reason;
                if (r.Status == "kept" || r.Status == "changed" || r.Status == "retired") changed = true;
            }
            if (changed) AgentChannel.WriteLibrary(Realm);
            return written;
        }

        /// <summary>
        /// An answer's diplomatic acts (0.13, B2): each checked against the realm's screens as last copied (refused here with its reason, or
        /// checked only in shadow mode), else handed to the game's thread, which checks the game's own conditions again and carries it out.
        /// </summary>
        private void TakeDiplomacy(string file, int poke, AgentChannel.Answer ans)
        {
            DiploView v = Realm != null && _agent.Latest?.Diplomacy != null && _agent.Latest.Diplomacy.TryGetValue(Realm, out DiploView dv) ? dv : null;
            int i = 0;
            foreach (JToken t in ans.DiplomacyList)
            {
                i++;
                DiploAct a = null;
                string why = t is JObject ? null : "write each act as an object, for example {\"act\": \"propose_peace\", \"with\": \"...\"}";
                try { if (t is JObject o) a = DiploAct.From(o, poke, file, i); }
                catch (Exception e) { why = "it could not be read (" + e.Message.TrimEnd('.') + ")"; }   // Dec 26, orders.read-alone: until then it took the rest of the answer along
                a = a ?? new DiploAct { File = file, Index = i, Poke = poke, Act = AgentChannel.Word((t as JObject)?["act"]) ?? "?" };
                a.Realm = Realm;
                why = why ?? DiploRules.Check(a, v, out _);
                if (why != null) { DiploReceipt(a, "refused", why, Diag.Hours); continue; }
                if (Mode == "shadow") { DiploReceipt(a, "checked", "valid: " + a + " (shadow mode: not carried out)", Diag.Hours); continue; }
                DiploAct act = a;
                Background.ToMain.Enqueue(() => Diplomacy.FromAgent(act), act);
            }
        }

        /// <summary>An answer's letters (0.13, B5): each to an ally whose ruler reads letters, delivered with its joint plan if it carries one (in shadow mode checked only).</summary>
        private void TakeLetters(string file, int poke, AgentChannel.Answer ans)
        {
            int i = 0;
            foreach (JToken t in ans.LetterList)
            {
                i++;
                var l = t as JObject;
                string to = AgentChannel.Word(l?["to"]), status, reason;
                if (Mode == "shadow")
                {
                    reason = l == null ? "write each letter as an object" : Allies.CanWrite(_agent.Latest, Realm, to);
                    status = reason == null ? "checked" : "refused";
                    if (reason == null) reason = "valid (shadow mode: not sent)";
                }
                else
                {
                    try { reason = Allies.Send(_agent.Latest, Realm, l, "agent", poke, out status); }
                    catch (Exception e) { status = "refused"; reason = "it could not be sent (" + e.Message + ")"; Diag.Error("sending an agent's letter", e); }
                }
                LetterReceipt(poke, file, i, to, status, reason, Diag.Hours);
            }
        }

        /// <summary>
        /// An answer's watches (0.18, Watches): each checked against the realm's newest hour and kept, changed or ended, in shadow mode too (a watch moves no one, it only
        /// wakes the agent); each answered in receipts.log, which the next poke's WHAT CHANGED carries.
        /// </summary>
        private void TakeWatches(string file, int poke, AgentChannel.Answer ans)
        {
            int i = 0;
            foreach (JToken t in ans.WatchList)
            {
                i++;
                foreach (Match idm in IdLike.Matches(t?.ToString(Newtonsoft.Json.Formatting.None) ?? "")) Named.Add(idm.Groups[1].Value);
                Watches.Taken r;
                try { r = Watches.Take(_agent.Watches, t as JObject, poke, _agent.Latest, _agent.Memory.LastSeen, Realm); }
                catch (Exception e)
                {
                    Diag.Error("taking an agent's watch", e);
                    r = new Watches.Taken { Name = AgentChannel.Word((t as JObject)?["name"]), Status = "refused", Reason = "it could not be read (" + e.Message + ")" };
                }
                Diag.Count("agent:watch " + r.Status);
                Line("poke #" + poke + ", " + file + " watch " + i + " (" + (r.Name ?? "?") + "): " + r.Status.ToUpperInvariant() + ". " + (r.Reason ?? "").TrimEnd('.') + ".");
                Brain.WriteOrder(new { Type = "agent_watch", Realm, Poke = poke, File = file, Index = i, r.Name, r.Status, r.Reason, Hours = Diag.Hours, Mode, Run = RunTags.Id, Arm = RunTags.Arm, Watch = t });
                Diag.Event("answer", "watch", new { realm = Realm, poke, file, index = i, name = r.Name, status = r.Status, reason = r.Reason });
            }
        }

        /// <summary>
        /// An answer's words to the commander of its army (battle-word): each kept, changed, ended or refused as a watch is, in shadow mode too, and answered in receipts.log. What stands counts from
        /// this moment on. My lieutenant has nobody to give one to.
        /// </summary>
        private void TakeWords(string file, int poke, AgentChannel.Answer ans, List<AgentChannel.AgentOrder> orders)
        {
            BattleWordWay.TakeUp();
            List<BattleWordOrder> under = null;
            string him = null;
            bool named = false;
            int i = 0;
            foreach (JToken t in ans.WordList)
            {
                i++;
                foreach (Match idm in IdLike.Matches(t?.ToString(Newtonsoft.Json.Formatting.None) ?? "")) Named.Add(idm.Groups[1].Value);
                BattleWordBook.Taken r = BattleWordWay.Gives(_agent)
                    ? _agent.Words.Take(t, BattleWordWay.Now, Bridge.LoadId, Bridge.CampaignId, poke, BattleWordWay.Who(_agent.Latest, Realm))
                    : new BattleWordBook.Taken { Who = AgentChannel.Word((t as JObject)?["for"]) ?? "?", Status = "refused", Reason = "only the agent of a realm has a commander to give a word to" };
                // a word moves nobody on the map: who is under orders against me all the same, once for an answer; with a lord's word only he (battle-word.moves-nobody, named-lords)
                if (r.Kind != null && (r.Kind == Battle.BattleWord.Lord || !named))
                {
                    under = under ?? BattleWordWay.UnderOrders(_agent, orders, out him);
                    string more = BattleWordBook.UnderOrders(him, r.Kind == Battle.BattleWord.Lord ? under.Where(x => x.Lord == r.For) : under);
                    if (r.Kind != Battle.BattleWord.Lord) named = true;
                    if (more != null) r.Reason = r.Reason.TrimEnd('.') + ". " + more;
                }
                Diag.Count("agent:battle word " + r.Status);
                Line("poke #" + poke + ", " + file + " word " + i + " (" + r.Who + "): " + r.Status.ToUpperInvariant() + ". " + r.Reason.TrimEnd('.') + ".");
                Brain.WriteOrder(new { Type = "agent_battle_word", Realm, Poke = poke, File = file, Index = i, r.Who, r.Status, r.Reason, Hours = Diag.Hours, Mode, Run = RunTags.Id, Arm = RunTags.Arm, Word = t });
                Diag.Event("answer", "battle word", new { realm = Realm, poke, file, index = i, who = r.Who, status = r.Status, reason = r.Reason });
            }
        }

        /// <summary>What became of one letter, in receipts.log, the orders' record and the episode index.</summary>
        public void LetterReceipt(int poke, string file, int index, string to, string status, string reason, double hours)
        {
            Diag.Count("agent:letter " + status);
            Line("poke #" + poke + ", " + file + " letter " + index + " (to " + (to ?? "?") + "): " + status.ToUpperInvariant() + ". " + reason.TrimEnd('.') + ".");
            Brain.WriteOrder(new { Type = "agent_letter", Realm, Poke = poke, File = file, Index = index, To = to, Status = status, Reason = reason, Hours = hours, Mode, Run = RunTags.Id, Arm = RunTags.Arm });
            Episodes.Letter(Realm, poke, file, index, to, status, reason, hours);
            if (status == "sent") _agent.Chronicle.Line(hours, "letter", "You wrote to " + to + ": " + reason.TrimEnd('.') + ".");
        }

        /// <summary>What became of one diplomatic act, in receipts.log, the orders' record, the episode index, the diplomacy book and the chronicle.</summary>
        public void DiploReceipt(DiploAct a, string status, string reason, double hours)
        {
            Diag.Count("agent:diplomacy " + status);
            Line(AgentChannel.ReceiptOf(a.Poke, a.File, AgentChannel.IsFromBefore(status, reason)) + " diplomacy " + a.Index + " (" + a + "): " + status.ToUpperInvariant() + ". " + reason.TrimEnd('.') + ".");
            Diag.Event("answer", "diplomacy", new { realm = Realm, poke = a.Poke, file = a.File, index = a.Index, act = a.Act, with = a.With, status, reason });
            Brain.WriteOrder(new
            {
                Type = "agent_diplomacy", Realm, a.Poke, a.File, a.Index, a.Act, a.With, a.Against, a.Clan, a.Policy, a.Vote, a.Option, a.Offer, a.Tribute, a.Days, a.Why,
                Status = status, Reason = reason, Hours = hours, Mode, Run = RunTags.Id, Arm = RunTags.Arm
            });
            Episodes.Diplomacy(Realm, a, status, reason, hours);
            DiploBook.Write(new { Type = "act", Realm, Run = RunTags.Id, Arm = RunTags.Arm, Hours = hours, a.Poke, a.File, a.Index, a.Act, a.With, a.Against, a.Clan, a.Policy, a.Vote, a.Option, a.Offer, a.Tribute, a.Days, a.Overrule, a.Why, Status = status, Reason = reason });
            string why = string.IsNullOrWhiteSpace(a.Why) ? "" : " Why: " + a.Why.Trim().TrimEnd('.') + ".";
            if (status == "applied") _agent.Chronicle.Line(hours, "diplomacy", "Your diplomacy: " + reason.TrimEnd('.') + "." + why);
            else if (status == "refused" && !AgentChannel.IsFromBefore(status, reason)) _agent.Chronicle.Line(hours, "refused", "Your diplomatic act (" + a + ") was refused: " + reason.TrimEnd('.') + "." + why);
        }

        /// <summary>An order naming a tool of its answer runs that very tool, else the realm's kept tool of that name; a next order (then) naming one carries its fingerprint.</summary>
        internal void Attach(AgentChannel.AgentOrder o, Dictionary<string, Tools.ToolDef> written)
        {
            string verb = (o.Do ?? "").Trim().ToLowerInvariant();
            if (written != null && written.TryGetValue(verb, out Tools.ToolDef d)) o.Tool = d;
            else if (Tools.Library.Get(verb) == null) o.Tool = Tools.OwnLibrary.Find(Realm, verb);
            for (JObject then = o.Then; then != null; then = then["then"] as JObject)
            {
                string next = ((string)then["do"] ?? "").Trim().ToLowerInvariant();
                Tools.ToolDef td = written != null && written.TryGetValue(next, out Tools.ToolDef w) ? w : Tools.Library.Get(next) == null ? Tools.OwnLibrary.Find(Realm, next) : null;
                if (td?.Hash != null) then["tool_hash"] = td.Hash;
            }
        }

        // ontology:begin read-answer
        /// <summary>The numbers of the agent's own orders, once it is known which they are (Attach): a wrong one at the order's top is refused like any other, in a next order too (Dec 26, orders.read-alone).</summary>
        private static void OwnNumbers(AgentChannel.AgentOrder o)
        {
            if (o.Tool != null && AgentChannel.BadNumber(o.Raw, o.Tool.Settings.ContainsKey) is string wrong) { o.Unread = wrong; return; }
            JObject before = o.Raw;
            for (JObject then = o.Then; then != null; before = then, then = then["then"] as JObject)
            {
                if (!(Tools.OwnLibrary.ByHash(AgentChannel.Word(then["tool_hash"])) is Tools.ToolDef d) || !(AgentChannel.BadNumber(then, d.Settings.ContainsKey) is string why)) continue;
                o.NextLeft = LieutenantWords.Called(then);
                o.NextWhy = why;
                before.Remove("then");
                if (before == o.Raw) o.Then = null;
                return;
            }
        }
        // ontology:end read-answer

        /// <summary>
        /// An order, or one of its next ones, that names a poke nobody has sent yet counts as an answer to the poke of the answer it stands in (Dec 30): by that number an order is told from one given
        /// before a retreat (RetreatRest).
        /// </summary>
        private void NotAhead(AgentChannel.AgentOrder o, int answers)
        {
            int highest = HighestPoke;
            if (o.Poke > highest) o.Poke = answers;
            for (JObject then = o.Then; then != null; then = then["then"] as JObject)
                if ((int?)then["poke"] > highest) then["poke"] = answers;
        }

        /// <summary>What became of one tool of an answer, in receipts.log, the orders' record, the episode index and the chronicle.</summary>
        public void ToolReceipt(int poke, string file, int index, Tools.OwnLibrary.Taken r, double hours)
        {
            Diag.Count("agent:tool " + r.Status);
            Line("poke #" + poke + ", " + file + " tool " + index + " (" + (r.Name ?? "?") + "): " + r.Status.Replace('_', '-').ToUpperInvariant() + ". " + r.Reason + ".");
            Diag.Event("answer", "tool", new { realm = Realm, poke, file, index, name = r.Name, version = r.Version, status = r.Status, reason = r.Reason, hash = r.Hash });
            Brain.WriteOrder(new
            {
                Type = "agent_tool", Realm, Poke = poke, File = file, Index = index, r.Name, Version = r.Version > 0 ? r.Version : (int?)null, r.Status, r.Reason, r.Hash,
                Hours = hours, Mode, Run = RunTags.Id, Arm = RunTags.Arm
            });
            Episodes.Tool(Realm, poke, file, index, r.Name, r.Version, r.Status, r.Reason, r.Hash, hours);
            string about = r.Def?.About != null ? " (" + r.Def.About.Trim().TrimEnd('.') + ")" : "";
            if (r.Status == "kept" || r.Status == "changed") _agent.Chronicle.Line(hours, "tool", "You kept a tool of your own: " + r.Name + " v" + r.Version + about + ".");
            else if (r.Status == "retired") _agent.Chronicle.Line(hours, "tool", "You retired your tool " + r.Name + " (v" + r.Version + ").");
        }

        /// <summary>The war room's "check a tool" asks for a try on the realm's newest hour (0.13, A4): orders\toolcheck-request-(id).json.</summary>
        public const string ToolCheckRequest = "toolcheck-request";

        /// <summary>
        /// A try asked for: answered from the realm's newest hour into toolcheck-(id).txt beside the channel's other files (the war room waits for it). False, with the
        /// request left for the next look, when it cannot be read yet and this is not the last try (Dec 7, KNOWN-FAULTS 60).
        /// </summary>
        internal bool AnswerToolCheck(string f, bool lastTry = true)
        {
            string text = null;
            try { text = System.IO.File.ReadAllText(f); }
            catch (Exception e)
            {
                if (!lastTry && (e is IOException || e is UnauthorizedAccessException)) { Diag.Count("agent:tool try waited for its file"); return false; }
                Diag.Swallowed("reading the war room's request to try a tool", e);
            }
            try { System.IO.File.Delete(f); }
            catch (Exception e) { Diag.Swallowed("removing the war room's request to try a tool", e); }
            string id = Path.GetFileNameWithoutExtension(f).Substring(ToolCheckRequest.Length).Trim('-');
            string answer;
            try { answer = text == null ? "The request could not be read." : Tools.ToolTry.Answer(_agent, text); }
            catch (Exception e)
            {
                Diag.Error("trying a tool for the war room", e);
                answer = "The try could not be made (" + e.Message + ").";
            }
            Files.Overwrite(Path.Combine(Dir, "toolcheck-" + Safe(id) + ".txt"), answer);
            Diag.Count("agent:tool tries");
            return true;
        }

        /// <summary>An id the agent was never shown: made up, or learned outside its folder (the independence check).</summary>
        private void CheckIds(AgentChannel.AgentOrder o)
        {
            foreach (string v in new[] { o.Lord, o.Target, o.At }.Concat(o.Lords).Concat(o.Places))
            {
                if (string.IsNullOrWhiteSpace(v)) continue;
                string s = v.Trim().Trim('[', ']');
                if (s.IndexOf(' ') < 0 && s.IndexOf('_') >= 0) Named.Add(s);
                if (s.IndexOf(' ') >= 0 || s.IndexOf('_') < 0 || Tools.Spots.Is(s)) continue;   // a name, not an id; or a spot on the map (geography, never hidden)
                if (Shown.Contains(s)) continue;
                Diag.Count("agent:unknown id");
                Diag.Event("answer", "unknown id", new { realm = Realm, id = s, file = o.File, index = o.Index });
                Diag.Alarm("agent_unknown_id", Whose + "The agent named '" + s + "', which never appeared in a report it was given. It either made the id up or learned it outside its folder.",
                           false, new { id = s });
            }
        }

        // 0.25.0 (item 14): the answers from before this session taken at the load (CarryOn.TakesAtLoad), and what the first look says of the last answer
        private readonly HashSet<string> _takenAtLoad = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> _loadAnswerNotes = new List<string>();

        /// <summary>Worker: the orders folder's leftovers from before this session looked at now, if not yet (the first look's note needs them).</summary>
        public void CheckLeftovers()
        {
            if (!On || _leftoversChecked || !Directory.Exists(OrdersDir)) return;
            SetAsideLeftovers();
        }

        /// <summary>
        /// What the first look after a load says of the agent's last answer (0.25.0, item 14): whether an answer written after the save was taken or set aside, or that the last
        /// answer before the save had reached the game; and which of its orders and acts still waited for the clock, so that they are not in this game (Dec 23).
        /// Empty when nothing is known.
        /// </summary>
        public string LoadAnswerNote()
        {
            List<string> notes = _loadAnswerNotes.Concat(CarryOn.LeftNotes(Realm)).ToList();
            if (notes.Count > 0) return " " + string.Join(" ", notes);
            int answered = CarryOn.AnsweredAtSave(Realm);
            return answered >= 0 ? " Your last answer before the save (to #" + answered + ") had reached the game, and no answer of yours was waiting at the load." : "";
        }

        private void SetAsideLeftovers()
        {
            _leftoversChecked = true;
            _takenAtLoad.Clear();
            _loadAnswerNotes.Clear();
            try
            {
                foreach (string f in Directory.GetFiles(OrdersDir, "*.json"))
                {
                    DateTime written = System.IO.File.GetLastWriteTime(f);
                    if (written >= _sessionStart) continue;
                    string name = Path.GetFileName(f);
                    // an answer written after the save this session loaded from, to a wake made at or before it, is taken (0.25.0, item 14)
                    bool request = name.StartsWith(BriefingRequest, StringComparison.OrdinalIgnoreCase) || name.StartsWith(BookRequest, StringComparison.OrdinalIgnoreCase)
                                   || name.StartsWith(ToolCheckRequest, StringComparison.OrdinalIgnoreCase) || name.StartsWith("chat-", StringComparison.OrdinalIgnoreCase);
                    // Dec 7 (KNOWN-FAULTS 55): by its poke number alone, whenever it was written
                    if (!request && AgentChannel.Parse(f, out int poke, out _, out _) && CarryOn.TakesByPoke(Realm, poke))
                    {
                        TakeAtLoad(name, poke, written);
                        continue;
                    }
                    if (!request && AgentChannel.Parse(f, out int stalePoke, out _, out _))
                        _loadAnswerNotes.Add("Your answer to #" + stalePoke + " (written at " + written.ToString("HH:mm") + ") did not reach the game: it answers news from after the save this game was loaded from, so none of it was carried out. Give again any of its orders that still stand.");
                    string stale = Paths.Ensure(Path.Combine(OrdersDir, "stale"));
                    string to = Path.Combine(stale, Path.GetFileName(f));
                    if (System.IO.File.Exists(to)) to = Path.Combine(stale, Path.GetFileNameWithoutExtension(f) + "-" + DateTime.Now.ToString("HHmmssfff") + ".json");
                    System.IO.File.Move(f, to);
                    Diag.Count("agent:set aside");
                    Diag.Event("answer", "set aside", new { realm = Realm, file = Path.GetFileName(f), written = written.ToString("yyyy-MM-dd HH:mm:ss") });
                    Line("file " + Path.GetFileName(f) + ": SET ASIDE unread (in orders\\stale). It was written at " + written.ToString("HH:mm:ss")
                         + ", before this game session began, so it answers a situation that no longer exists.");
                }
            }
            catch (Exception e) { Diag.Swallowed("setting aside old answer files", e); }
        }

        /// <summary>
        /// An answer to a wake made at or before the save this session loaded from, taken (0.25.0, item 14; since Dec 7, KNOWN-FAULTS 55, by its poke number whenever it was
        /// written, at the load or after it): counted, and told in the first look's note, or the next poke's, and in receipts.log.
        /// </summary>
        private void TakeAtLoad(string name, int poke, DateTime written)
        {
            _takenAtLoad.Add(name);
            Diag.Count("agent:taken at load");
            Diag.Event("answer", "taken at load", new { realm = Realm, file = name, poke, written = written.ToString("yyyy-MM-dd HH:mm:ss") });
            DateTime saved = CarryOn.SavedUtc;
            bool afterSave = saved != DateTime.MinValue && written.ToUniversalTime() > saved;
            _loadAnswerNotes.Add(afterSave
                ? "Your answer to #" + poke + " was written after the save this game was loaded from, for news from before it, so it reached the game: its orders are given now."
                : "Your answer to #" + poke + ", for news from before the save this game was loaded from, had not reached the game when it saved, so it reached it now: its orders are given now.");
            Line("file " + name + " (poke #" + poke + "): TAKEN. It answers a wake made before the save this session was loaded from, and was written at " + written.ToString("HH:mm:ss")
                 + (afterSave ? ", after that save." : ", before that save, but had not reached the game when it saved."));
        }

        private static DateTime SafeCreation(string f)
        {
            try { return System.IO.File.GetCreationTime(f); }
            catch (Exception e) { Diag.Swallowed("reading a file's time", e); return DateTime.Now; }
        }

        /// <summary>Sets an answer's file aside; false when it can't be moved now. handled: what is in it was taken, or refused, so it isn't looked into again even while it lies there (orders.answer-once).</summary>
        private bool MoveDone(string f, bool handled = true)
        {
            try
            {
                string done = Paths.Ensure(Path.Combine(OrdersDir, "done"));
                string to = Path.Combine(done, Path.GetFileName(f));
                if (System.IO.File.Exists(to)) to = Path.Combine(done, Path.GetFileNameWithoutExtension(f) + "-" + DateTime.Now.ToString("HHmmssfff") + ".json");
                System.IO.File.Move(f, to);
                return true;
            }
            catch (Exception e)
            {
                if (handled) try { _handled.Add(FileKey(f)); } catch (Exception t) { Diag.Swallowed("reading a file's time", t); }
                Diag.Error("moving an answer file to done", e);
                Diag.Alarm("answer_not_moved", Whose + "An answer file could not be moved to done. " + (handled ? "It is handled and not read again: " : "It could not be read either and is tried again: ") + Path.GetFileName(f) + " (" + e.Message + ").");
                return false;
            }
        }

        /// <summary>The answer to one order, with how long it took after its poke and whether it waited for the clock.</summary>
        public void Receipt(AgentChannel.AgentOrder a, string status, string reason, double hours)
        {
            // Dec 7 (KNOWN-FAULTS 29): a next order (then) that starts gets a receipt of its own, so it counts as an order too (applied plus refused was more than the orders)
            if (a.File == "then")
            {
                OrdersReceived++;
                Diag.Count("agent:orders");
                Diag.Count("agent:next orders");
            }
            // Dec 7 (KNOWN-FAULTS 57): what the order's start had to say about itself (its caution 0) goes in its receipt, not in a wake of its own
            string startNote = status == "applied" ? Tools.Runner.TakeReceiptNote(a.ToolRun) : null;
            if (startNote != null) reason = (reason ?? "").TrimEnd('.', ' ') + ". Note: " + startNote;
            if (status == "applied") { Applied++; Diag.Count("agent:applied"); }
            else if (status == "checked") { Checked++; Diag.Count("agent:checked"); }
            else { Refused++; Diag.Count("agent:refused"); }
            string delay = "";
            bool before = AgentChannel.IsFromBefore(status, reason);
            double seconds = -1, gameHours = -1;
            if (a.Poke >= 0 && Pokes.TryGetValue(a.Poke, out PokeInfo t))
            {
                seconds = (a.Received - t.Wall).TotalSeconds;
                gameHours = hours - t.Hours;
                // when the answer took effect (0.13.22); a next order (then) starts later by design, so it does not count
                if (status == "applied" && a.File != "then") _late.Applied(a.Poke, hours);
                // a fast answer's lag, once per poke, for a news wake's clock (0.14): a council's answers take longer by design; 0.25.0: nor does the lords question after a review
                bool review = IsReviewFile(a.File), afterReview = IsLordsFile(a.File) && _reviewPokes.Contains(a.Poke);
                if (status == "applied" && a.File != "then" && !review && !afterReview && (a.File == null || a.File.IndexOf("council", StringComparison.OrdinalIgnoreCase) < 0) && gameHours >= 0 && _lagPokes.Add(a.Poke))
                {
                    _lags.Add(gameHours);
                    if (_lags.Count > LagsKept) _lags.RemoveAt(0);
                    Lag(out double usualNow, out _);
                    Interlocked.Exchange(ref _usualBits, BitConverter.DoubleToInt64Bits(usualNow));
                    KeepLags();
                }
                // 0.25.0 (item 11): a review's answer, once per file, from the hour of the briefing it read
                if (status == "applied" && review && _reviewRead.TryGetValue(a.File, out double read) && hours >= read && _reviewFiles.Add(a.File))
                {
                    _reviewLags.Add(hours - read);
                    if (_reviewLags.Count > LagsKept) _reviewLags.RemoveAt(0);
                    KeepLags();
                }
                // 0.25.0 (item 41): a next order (then) starts when the order before it ends, by design: its receipt says so, not a delay from the wake
                delay = a.LeftOut ? " It follows from poke #" + a.Poke + "." : a.File == "then"
                    ? " A next order (then), started when the order before it ended; it follows from poke #" + a.Poke + "."
                    : " Answered " + seconds.ToString("0", Text.Inv) + " s after poke #" + a.Poke + " (" + gameHours.ToString("0.0", Text.Inv) + " in-game hours).";
            }
            else if (a.Poke < 0 && !before) delay = " (The file gave no poke number, so the answer time is unknown.)";
            double waited = (DateTime.Now - a.Received).TotalSeconds;
            if (waited >= 2 && !before)
            {
                Diag.Sample("agent:wait seconds", waited);
                delay += " Carried out " + waited.ToString("0", Text.Inv) + " s after it was read, when the game's clock ran again.";
            }
            string what = (a.Lord ?? "?") + " " + (a.Do ?? "?") + (string.IsNullOrEmpty(a.Target) ? "" : " " + a.Target);
            Line(AgentChannel.ReceiptOf(a.Poke, a.File, before) + " order " + a.Index + " (" + what + "): " + status.ToUpperInvariant() + ". " + reason + "." + delay);
            // the chronicle keeps what was ordered, and what was refused and why (shadow mode's checks are not history)
            string why = string.IsNullOrWhiteSpace(a.Why) ? "" : " Why: " + a.Why.Trim().TrimEnd('.') + ".";
            ChronicleBook book = _agent.Chronicle;
            if (status == "applied") book.Line(hours, "order", "You ordered: " + reason.TrimEnd('.') + "." + why, a.At, a.Lord);
            else if (status == "refused" && !before)
                book.Line(hours, "refused", "Your order (" + (a.Lord ?? "?") + " " + (a.Do ?? "?") + (string.IsNullOrEmpty(a.At ?? a.Target) ? "" : " " + (a.At ?? a.Target))
                                            + ") was refused: " + reason.TrimEnd('.') + "." + why, a.At, a.Lord);
            Diag.Event("answer", "receipt", new { realm = Realm, poke = a.Poke, file = a.File, index = a.Index, lord = a.Lord, @do = a.Do, target = a.Target, status, reason,
                                                  answer_s = seconds >= 0 ? Math.Round(seconds, 1) : (double?)null, waited_s = Math.Round(waited, 1) });
            Brain.WriteOrder(new
            {
                Type = "agent_receipt", Realm, a.Poke, a.File, a.Index, a.Lord, a.Do, a.Target, a.Why, Status = status, Reason = reason,
                // 0.25.0 (item 41): a next order's time from the first order's wake is no answer delay: left out, and the receipt marked as a follow-on
                Hours = hours, AnswerSeconds = seconds >= 0 && a.File != "then" ? seconds : (double?)null, AnswerGameHours = gameHours >= 0 && a.File != "then" ? gameHours : (double?)null,
                FollowOn = a.File == "then" ? true : (bool?)null, Review = IsReviewFile(a.File) ? true : (bool?)null,
                WaitedSeconds = waited >= 2 ? waited : (double?)null, Mode, Run = RunTags.Id, Arm = RunTags.Arm, ToolRun = a.ToolRun > 0 ? a.ToolRun : (int?)null
            });
            Episodes.Receipt(Realm, a, status, reason, hours);
        }

        /// <summary>What became of an agent's order later (arrived, given again, ended).</summary>
        public void Event(string text) => Line(text);

        private void Line(string text)
        {
            Lines.Add(new KeyValuePair<DateTime, string>(DateTime.Now, text));
            if (Lines.Count > 400) Lines.RemoveRange(0, Lines.Count - 400);
            Files.Append(Path.Combine(Dir, "receipts.log"), DateTime.Now.ToString("HH:mm:ss") + "  " + text);
            Files.FlushAll();
        }

        // ---------- the watchdog's checks (its own thread; reads plain fields only) ----------

        public void CheckAlive()
        {
            if (!On || !Live.CampaignRunning) return;
            if (LastScan != 0 && Watchdog.Seconds(LastScan) > 30 && !_scanAlarmed)
            {
                _scanAlarmed = true;
                Diag.Alarm("scan_stopped", Whose + "The agent's orders folder has not been checked for " + (int)Watchdog.Seconds(LastScan) + " s; its answers would wait.");
            }
            DateTime since = _waitingSince;
            if (since == DateTime.MinValue || _silenceAlarmed) return;
            double minutes = (DateTime.Now - since).TotalMinutes;
            if (minutes < Settings.AnswerAlarmMinutes) return;
            _silenceAlarmed = true;
            Diag.Count("agent:silences");
            Diag.Alarm("agent_silent", Whose + "No answer from the agent for " + (int)minutes + " minutes, since poke #" + _waitingFor + ". Is the agent chat still watching for pokes?", true);
        }
    }
}
