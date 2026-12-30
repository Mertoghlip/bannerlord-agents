using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace BannerlordAgents.WarRoom
{
    /// <summary>
    /// Two messages close together (Dec 23). The game writes a message when the ruler sends it, so one sent while an answer is still being written holds nothing of that answer: not
    /// its orders, not its proposal, and the words it answered still stand there as unanswered. In my games since Nov 11 the lieutenant six times took such an answer for lost and gave
    /// its orders again; on Dec 21 that paid 293,973 gold twice. So the war room keeps the last answer it wrote, and a message written without it says what it gave and what became of
    /// it, from receipts.log. Only within one load of the game: after a load the ruler's words belong to another moment, and the save's own record holds.
    /// </summary>
    internal partial class LieutenantRoom
    {
        /// <summary>The last answer written for the game, and the message it answered.</summary>
        private sealed class LastAnswer
        {
            public int Chat;
            public string Load, Date, Say;
            /// <summary>The ruler's words it answered, oldest first (none when its watches wrote the message).</summary>
            public List<string> Words;
            public bool FromWatch;
            /// <summary>Just before its file was written: a message written by then cannot count it.</summary>
            public DateTime Written;
            /// <summary>How long receipts.log was then: what became of its orders comes after.</summary>
            public long ReceiptsFrom;
            public JsonObject Answer;
        }

        private LastAnswer _last;

        /// <summary>
        /// What the messages answered in this load of the game told of the load: the game's notes, and the orders the save did not hold (OfTheLoad). The game sends these with every
        /// message until it has taken an answer to one that carried them, so a message sent before that carries them again.
        /// </summary>
        private readonly HashSet<string> _told = new HashSet<string>(StringComparer.Ordinal);
        private string _toldLoad;

        /// <summary>The last line of order news, which only counts what isn't shown (the module's OrderNews.Told): word for word the same it can stand for other pieces, so it is never taken for told.</summary>
        private static readonly Regex Counts = new Regex(@"^(?:Your watches: )?(?:And )?\d[\d,. ]* more (?:lines?|since)\b", RegexOptions.CultureInvariant);

        private static IEnumerable<string> OfTheLoad(JsonObject chat)
            => new[] { "notes", "letters", "refused", "order_news" }.SelectMany(k => (chat[k] as JsonArray)?.Select(Str).Where(x => x != null) ?? Enumerable.Empty<string>()).Concat(chat["not_in_save"] is JsonObject lost ? new[] { lost.ToJsonString() } : new string[0]);

        /// <summary>
        /// How long after an answer the next message waits, at most, for the game to say what became of its orders. The game leaves an answer file alone for 0.3 s and writes its
        /// receipts once a second; with its clock standing still none come, and the message says the orders have not started.
        /// </summary>
        internal static int ReceiptWaitMs = 3000;

        /// <summary>Keeps the answer about to be written for the game; a call that failed (null) answered nothing, so its words still wait.</summary>
        private void KeepLast(JsonObject chat, JsonObject answer)
        {
            if (answer == null) { _last = null; return; }
            if (_toldLoad != Str(chat["load_id"])) _told.Clear();
            _toldLoad = Str(chat["load_id"]);
            _told.UnionWith(OfTheLoad(chat));
            var words = (chat["earlier"] as JsonArray)?.Select(Str).Where(w => !string.IsNullOrWhiteSpace(w)).ToList() ?? new List<string>();
            if (!string.IsNullOrWhiteSpace(Str(chat["said"]))) words.Add(Str(chat["said"]));
            var receipts = new FileInfo(Path.Combine(_c.ChannelDir, "receipts.log"));
            _last = new LastAnswer
            {
                Chat = (int)Num(chat["number"]), Load = Str(chat["load_id"]), Date = Str(chat["date"]), Say = (Str(answer["say"]) ?? "").Trim(), Words = words, FromWatch = IsWatchMessage(chat),
                Written = DateTime.UtcNow, ReceiptsFrom = receipts.Exists ? receipts.Length : 0, Answer = answer
            };
        }

        /// <summary>When chat.json was written (UTC); the far future when it is not there, so nothing is taken for missed.</summary>
        private protected DateTime ChatWritten()
        {
            string file = Path.Combine(_c.ChannelDir, "chat.json");
            return File.Exists(file) ? File.GetLastWriteTimeUtc(file) : DateTime.MaxValue;
        }

        /// <summary>
        /// Whether the game wrote this message without the last answer. The game says which answer it had taken last (answer_taken), and that alone decides. A game that does not say
        /// (before Dec 23) is read by two signs that cannot mislead: the words that answer answered still stand among the unanswered ones (every message between the two is the ruler's
        /// own, one word of his each: watches write none while an answer is awaited), or the message was written before the answer was. Never by the conversation the message carries:
        /// watch news cuts it short, so an answer he has read can be missing there, and his yes to it was taken for a yes to nothing.
        /// </summary>
        private static bool Missed(JsonObject chat, DateTime written, LastAnswer a)
        {
            int n = (int)Num(chat["number"]);
            if (a == null || n <= a.Chat || Str(chat["load_id"]) != a.Load) return false;
            if (chat["answer_taken"] != null) return (int)Num(chat["answer_taken"]) < a.Chat;
            return chat["earlier"] is JsonArray earlier && earlier.Count >= n - a.Chat || written <= a.Written;
        }

        /// <summary>How the conversation's lines show the ruler's words (the module's Lieutenant.ForLieutenant).</summary>
        private const string RulerLine = " · Ruler: ";

        /// <summary>
        /// A message the game wrote without the last answer, put right before the lieutenant reads it: "unseen" says what that answer gave and what became of it; the words it answered
        /// leave the unanswered ones and join the conversation so far, with the answer. Any other message is left as it is.
        /// </summary>
        private void CatchUp(JsonObject chat, DateTime written)
        {
            LastAnswer a = _last;
            if (!Missed(chat, written, a)) return;
            // what an answered message has told already is not told again: "give again what he still wants", read a second time, asks once more for what that answer gave
            if (chat["not_in_save"] is JsonObject lost && _told.Contains(lost.ToJsonString())) chat.Remove("not_in_save");
            foreach (string key in new[] { "notes", "letters", "refused", "order_news" })
                if (chat[key] is JsonArray told)
                    for (int i = told.Count - 1; i >= 0; i--) if (Str(told[i]) is string one && _told.Contains(one) && !(key == "order_news" && Counts.IsMatch(one))) told.RemoveAt(i);
            JsonObject answer = a.Answer;
            JsonArray List(string key) => answer[key] as JsonArray ?? new JsonArray();
            // the game's own rule (LieutenantRules.Gate, WatchProposal): an answer to the watches gives nothing, and what it would give waits as a proposal
            bool agreed = answer["carry_out"] is JsonValue v && v.TryGetValue(out bool yes) && yes, carry = agreed && !a.FromWatch;
            List<JsonObject> orders = carry ? List("orders").OfType<JsonObject>().ToList() : new List<JsonObject>();
            List<JsonNode> proposed = (agreed && a.FromWatch ? List("orders") : new JsonArray()).Concat(List("propose")).ToList();
            string[] parts = { "tools", "diplomacy", "letters" };
            int extras = parts.Sum(k => List(k).Count);
            bool gave = orders.Count + (carry ? extras : 0) > 0, proposes = proposed.Count + (carry ? 0 : extras) > 0;
            bool drop = answer["drop"] is JsonValue d && d.TryGetValue(out bool off) && off;

            var sb = new StringBuilder();
            sb.AppendLine("YOUR LAST ANSWER, TO MESSAGE #" + a.Chat + ", STANDS");
            sb.AppendLine("Your ruler sent the words below before that answer had reached the game. So he had not read it when he wrote, and what the game put in this message does not count it. "
                          + "It is not lost: the game takes your answers one after another.");
            string fate = gave ? Fate(sb, a, orders, carry ? parts.SelectMany(k => List(k).Select((x, i) => (Kind: Receipted[k], Index: i + 1, Words: InWords(k, x)))).ToList() : null) : null;
            if (gave) sb.AppendLine("Do not give any of these again: given twice, an order is carried out twice (a gift is paid twice, grain is sent twice). Give only what his words below add or change, and a refused order only put right.");
            else sb.AppendLine("It gave no orders.");
            if (proposes)
            {
                sb.AppendLine("It proposed what follows, which he had not read, so nothing in his words is a yes to it. Your next orders or proposal take its place, so put in \"propose\" again what still stands:");
                sb.AppendLine(new JsonArray(proposed.Select(o => o?.DeepClone()).ToArray()).ToJsonString());
                if (!carry) foreach (string k in parts) if (List(k).Count > 0) sb.AppendLine(k + ": " + List(k).ToJsonString());
            }
            if (answer["task"] != null) sb.AppendLine("It also held \"task\": " + answer["task"].ToJsonString() + ". That isn't lost either: don't write it again.");
            chat["unseen"] = new JsonObject { ["chat"] = a.Chat, ["text"] = sb.ToString().TrimEnd(), ["settled"] = gave || proposes || drop, ["proposes"] = proposes };

            // of the words said before these, the ones that answer has answered: all but those of the messages after it
            int n = (int)Num(chat["number"]);
            if (chat["earlier"] is JsonArray earlier)
                for (int answered = earlier.Count - (n - a.Chat - 1); answered > 0; answered--) earlier.RemoveAt(0);
            if (chat["history"] is JsonArray history)
            {
                int before = history.Count;
                foreach (string w in a.Words)
                {
                    string line = a.Date + RulerLine + w.Trim();
                    if (!history.Any(l => Str(l) == line)) history.Add(line);
                }
                if (a.Say.Length > 0) history.Add("  You: " + a.Say);
                chat["history_total"] = (int)Num(chat["history_total"]) + history.Count - before;
            }
            Say("Message #" + n + ": sent before the answer to #" + a.Chat + " had reached the game; told what that answer gave" + (fate != null ? " (" + fate + ")" : "") + ".");
        }

        /// <summary>A gift of the ruler's own gold (the module's LieutenantGold).</summary>
        private static bool FromPurse(JsonObject o) => FromRuler(o, "gift");
        /// <summary>Grain from the ruler's own inventory (LieutenantGrain).</summary>
        private static bool FromStores(JsonObject o) => FromRuler(o, "grain");
        private static bool FromRuler(JsonObject o, string what) => string.Equals(Str(o["do"])?.Trim(), what, StringComparison.OrdinalIgnoreCase) && string.Equals(Str(o["lord"])?.Trim(), "ruler", StringComparison.OrdinalIgnoreCase);

        /// <summary>The name receipts.log gives each part of an answer beside its orders.</summary>
        private static readonly Dictionary<string, string> Receipted = new Dictionary<string, string> { ["tools"] = "tool", ["diplomacy"] = "diplomacy", ["letters"] = "letter" };

        private static string InWords(string part, JsonNode x) => part == "tools" ? "the tool " + (Str(x?["name"]) ?? "?") : part == "letters" ? "the letter to " + (Str(x?["to"]) ?? "?")
            : ("the diplomatic act " + (Str(x?["act"]) ?? "?") + " " + (Str(x?["with"]) ?? "")).TrimEnd();

        /// <summary>
        /// What became of the answer's orders, by the game's receipts: started (a gift is then done), refused with the reason, not started; and of its tools, letters and diplomatic acts.
        /// Returns it in a few words for the log.
        /// </summary>
        private string Fate(StringBuilder sb, LastAnswer a, List<JsonObject> orders, List<(string Kind, int Index, string Words)> others)
        {
            Dictionary<(string, int), string> refusals = Receipts(a, orders.Count + others.Count, out HashSet<(string, int)> given, out SortedDictionary<int, string> next);
            var done = new List<JsonObject>();
            var waiting = new List<JsonObject>();
            var refused = new List<string>();
            for (int i = 1; i <= orders.Count; i++)
            {
                if (refusals.TryGetValue(("order", i), out string why)) refused.Add(InWords(new[] { orders[i - 1] }, orders) + ": " + why);
                else (given.Contains(("order", i)) ? done : waiting).Add(orders[i - 1]);
            }
            string Of(int k) => k == orders.Count ? "(all " + k + ")" : "(" + k + " of " + orders.Count + ")";
            sb.AppendLine((orders.Count > 0 ? "It gave " + orders.Count + " order" + (orders.Count == 1 ? "" : "s") + ". " : "It gave no orders to lords or holdings. ") + "By the game's receipts so far (the report below may be older):");
            if (done.Count > 0) sb.AppendLine("- Started " + Of(done.Count) + ": " + InWords(done, orders) + ".");
            if (refused.Count > 0)
            {
                sb.AppendLine("- Refused " + Of(refused.Count) + ":");
                foreach (string r in refused) sb.AppendLine("  - " + r);
            }
            if (waiting.Count > 0)
                sb.AppendLine("- Not started yet " + Of(waiting.Count) + ": " + InWords(waiting, orders) + ". The game gives orders a few at a time, and only while its clock runs; these start by themselves when it does. "
                              + "A save made before then does not hold them."
                              + (waiting.Any(FromPurse) ? " A gift from your ruler's purse that has not started can still be changed: a new one to the same lord takes its place (its amount is the new whole), and an amount of 0 takes it back." : "")
                              + (waiting.Any(FromStores) ? " So can an order for your ruler's grain that has not started, in the same way." : ""));
            // Dec 25: until then an order whose next one was refused at once read as started with it
            List<int> cut = next.Keys.Where(i => i >= 1 && i <= orders.Count && !refusals.ContainsKey(("order", i))).ToList();
            if (cut.Count > 0)
            {
                sb.AppendLine("- What was to come after " + (cut.Count == 1 ? "this one was refused; the order itself stands:" : "these " + cut.Count + " was refused; the orders themselves stand:"));
                foreach (int i in cut) sb.AppendLine("  - " + InWords(new[] { orders[i - 1] }, orders) + ": " + next[i]);
            }
            if (others.Count > 0) sb.AppendLine("It also held:");
            foreach ((string kind, int index, string words) in others)
                sb.AppendLine("- " + words + ": " + (refusals.TryGetValue((kind, index), out string no) ? "refused: " + no : given.Contains((kind, index)) ? "taken." : "no word from the game yet."));
            return done.Count + " started, " + refused.Count + " refused, " + waiting.Count + " not started" + (cut.Count > 0 ? ", " + cut.Count + " next refused" : "") + (others.Count > 0 ? "; " + others.Count + " tools, letters or acts" : "");
        }

        /// <summary>
        /// Orders in few words, alike ones together: "besiege castle_S5: lord_M6_5, lord_R1_3; gift lord_E6_1 (50000): lord_M1_1". An order's other lords are named only when the answer
        /// (all) gave them no such order of their own, as those called into an army.
        /// </summary>
        private static string InWords(IEnumerable<JsonObject> orders, List<JsonObject> all)
        {
            var groups = new List<KeyValuePair<string, List<string>>>();
            foreach (JsonObject o in orders)
            {
                string what = What(o);
                if (o["lords"] is JsonArray with)
                {
                    var own = new HashSet<string>(all.Where(x => What(x) == what).Select(x => Str(x["lord"])).Where(l => l != null), StringComparer.Ordinal);
                    List<string> others = with.Select(Str).Where(l => l != null && !own.Contains(l)).ToList();
                    if (others.Count > 0) what += " with " + string.Join(", ", others);
                }
                int g = groups.FindIndex(x => x.Key == what);
                if (g < 0) { g = groups.Count; groups.Add(new KeyValuePair<string, List<string>>(what, new List<string>())); }
                if (Str(o["lord"]) is string lord) groups[g].Value.Add(lord.Trim());
            }
            return string.Join("; ", groups.Select(x => x.Value.Count > 0 ? x.Key + ": " + string.Join(", ", x.Value) : x.Key));
        }

        /// <summary>What an order does, without its lord: the order, its place or target, a gift's amount, and what comes after it (then).</summary>
        private static string What(JsonObject o)
        {
            string place = Str(o["at"]) ?? Str(o["target"]) ?? Str(o["holding"]) ?? Str(o["name"]) ?? Str(o["template"]);
            IEnumerable<JsonObject> then = o["then"] is JsonObject one ? new[] { one } : o["then"] is JsonArray more ? more.OfType<JsonObject>() : Enumerable.Empty<JsonObject>();
            return (Str(o["do"]) ?? "?").Trim() + (place != null ? " " + place.Trim() : "") + (o["amount"] != null ? " (" + o["amount"].ToJsonString() + ")" : "") + string.Concat(then.Select(x => ", then " + What(x)));
        }

        private static readonly Regex ReceiptLine = new Regex(@"chat-(\d+)\.json (order|tool|diplomacy|letter) (\d+) \(.*?\): ([A-Z][A-Z-]+)\. ?(.*)$", RegexOptions.CultureInvariant);

        /// <summary>A next order (then) that could not be given: it has a receipt of its own, which names the answer (the module's Lieutenant.Carry).</summary>
        private static readonly Regex NextLine = new Regex(@"then order (\d+) \(.*?\): REFUSED\. (.*? written as its next order) in chat-(\d+)\.json(, was not given.*)$", RegexOptions.CultureInvariant);
        /// <summary>One refused in the same moment as the order before it was carried out stands in that order's receipt (the module's Orders.Issue and GiftAfter).</summary>
        private static readonly Regex NextRefused = new Regex(@"[Hh]is next order(?:, [^,]+,| \(then\)) was (?:refused|not given): .*$", RegexOptions.CultureInvariant);

        /// <summary>A receipt's words without its own on the answer's delay, which are no part of the reason.</summary>
        private static string Reason(string why)
        {
            int tail = why.IndexOf(" (The file gave no poke number", StringComparison.Ordinal);
            return Short((tail >= 0 ? why.Substring(0, tail) : why).Trim().TrimEnd('.'), 300) + ".";
        }

        /// <summary>
        /// The game's word on each part of the answer (its orders, tools, diplomatic acts and letters), by kind and place in the answer, from the lines receipts.log gained since: the
        /// refusals with their reasons, and those taken; next: what was to come after an order and was refused at once, by that order's place. Waits until every part has one, at most
        /// ReceiptWaitMs from the answer.
        /// </summary>
        private Dictionary<(string, int), string> Receipts(LastAnswer a, int expected, out HashSet<(string, int)> given, out SortedDictionary<int, string> next)
        {
            string file = Path.Combine(_c.ChannelDir, "receipts.log");
            while (true)
            {
                var refused = new Dictionary<(string, int), string>();
                given = new HashSet<(string, int)>();
                next = new SortedDictionary<int, string>();
                string chat = a.Chat.ToString(CultureInfo.InvariantCulture);
                foreach (string l in Since(file, a.ReceiptsFrom).Split('\n'))
                {
                    Match cut = NextLine.Match(l.TrimEnd('\r'));
                    if (cut.Success && cut.Groups[3].Value == chat) next[int.Parse(cut.Groups[1].Value, CultureInfo.InvariantCulture)] = Reason(cut.Groups[2].Value + cut.Groups[4].Value);
                    Match m = ReceiptLine.Match(l.TrimEnd('\r'));
                    if (!m.Success || m.Groups[1].Value != chat) continue;
                    (string, int) part = (m.Groups[2].Value, int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture));
                    if (m.Groups[4].Value != "REFUSED")
                    {
                        given.Add(part);
                        if (part.Item1 == "order" && NextRefused.Match(m.Groups[5].Value) is { Success: true } no) next[part.Item2] = Reason(no.Value);
                        continue;
                    }
                    refused[part] = Reason(m.Groups[5].Value);
                }
                if (given.Count + refused.Count >= expected || (DateTime.UtcNow - a.Written).TotalMilliseconds >= ReceiptWaitMs) return refused;
                Thread.Sleep(100);
            }
        }

        /// <summary>What a log gained after its first so many bytes (all of it when it is shorter now); empty when it cannot be read.</summary>
        private static string Since(string file, long from)
        {
            try
            {
                using var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                if (from <= fs.Length) fs.Seek(from, SeekOrigin.Begin);
                using var sr = new StreamReader(fs, Encoding.UTF8);
                return sr.ReadToEnd();
            }
            catch (IOException) { return ""; }
            catch (UnauthorizedAccessException) { return ""; }
        }
    }
}
