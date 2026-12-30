using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace BannerlordAgents.WarRoom
{
    /// <summary>
    /// The conversation of a front I have handed to my lieutenant (Dec 30; ontology unit front-room, contract handed-over, part 4). It runs in the lieutenant's war room beside the one the
    /// lieutenant has with me, on a thread of its own, so neither waits for the other and neither sees the other's answers. Its messages and answers lie in front\ inside the lieutenant's
    /// channel (chat.json, orders\chat-N.json, report.txt), its memory in memory-front\(campaign), its instructions are warroom-front.md. The model, the effort and all else come from the
    /// same warroom.txt. How a conversation is begun, carried on, taken back at a load, kept and handed over is the lieutenant's (LieutenantRoom); here is what differs: which message waits
    /// for an answer, what it holds, how the answer reads, and that a call is stopped once the game no longer waits for it.
    /// </summary>
    internal sealed class FrontRoom : LieutenantRoom
    {
        /// <summary>The section of the lieutenant's own instructions on handing over a front.</summary>
        internal const string Section = "## A front in your hands";
        internal const string Missing = "the instructions for a front's conversation are missing (warroom-front.md in your folder; scripts\\setup-agent.ps1 puts it there)";
        /// <summary>How every message of this conversation begins, so that it says which one it is.</summary>
        internal const string Mark = "THE FRONT IN YOUR HANDS: ";

        /// <summary>The longest the game waits for an answer before it asks once more or gives up (the upper end of lieutenant.task-waits): an older message is nobody's any more.</summary>
        private const double WaitedForMinutes = 10;
        /// <summary>How often a running call is checked for whether the game still waits for its answer (ms).</summary>
        private const int LookEveryMs = 250;

        private CancellationToken _stop;
        /// <summary>The message answered last, or passed by.</summary>
        private string _seen;
        /// <summary>The message whose answer was handed to the game last.</summary>
        private int _handed = -1;
        private string _head = Mark + "a front";
        private bool _missingSaid;

        public FrontRoom(Config c, string logDir = null) : base(c.ForFront(), logDir) { }

        /// <summary>The front's conversation beside the lieutenant's own, on its own thread, until stop.</summary>
        internal static Thread Beside(Config c, string logDir, CancellationToken stop)
        {
            var thread = new Thread(() =>
            {
                try { new FrontRoom(c, logDir).Run(stop); }
                catch (Exception e) { Disk.Say?.Invoke("Front: its conversation could not be begun (" + e.Message + "); the lieutenant's own goes on."); }
            }) { IsBackground = true, Name = "front" };
            thread.Start();
            return thread;
        }

        public override int Run(CancellationToken stop)
        {
            _stop = stop;
            Say("a front in the lieutenant's hands is answered beside its own conversation, in " + _c.ChannelDir + " (model " + _c.ContinuousModel + ", effort " + _c.ContinuousEffort + ").");
            bool kept = false;
            while (!stop.IsCancellationRequested)
            {
                // whatever goes wrong here ends neither this conversation nor the lieutenant's own
                try
                {
                    if (!kept) { kept = true; KeptTalk.KeepEvery(_c.MemoryDir, Say); }
                    JsonObject chat = ReadChat(_c.ChannelDir);
                    if (chat != null && Key(chat) is string key && key != _seen)
                    {
                        int n = (int)Num(chat["number"]);
                        if (Answered(chat, n)) { _seen = key; continue; }
                        string why = LeftBehind(chat);
                        if (why == null && (DateTime.UtcNow - ChatWritten()).TotalMinutes > WaitedForMinutes) why = "it is more than " + WaitedForMinutes.ToString("0", CultureInfo.InvariantCulture) + " minutes old, and the game no longer waits for an answer";
                        if (why != null) Say("Message #" + n + ": passed by, NOT ANSWERED: " + why + ".");
                        else
                        {
                            try { Answer(chat); }
                            catch (Exception e)
                            {
                                Say("Message #" + n + ": could not be answered (" + e.Message + ").");
                                if (!stop.IsCancellationRequested && _handed != n) Hand(chat, n, null);   // the answer is with the game already: no word that there was none
                            }
                        }
                        if (stop.IsCancellationRequested) break;
                        _seen = key;
                        continue;
                    }
                    HandoverIfDue();
                    SaveAgain();
                }
                catch (Exception e)
                {
                    Say("Something went wrong (" + e.Message + "); it goes on.");
                    stop.WaitHandle.WaitOne(1000);
                }
                stop.WaitHandle.WaitOne(200);
            }
            Say("stopped.");
            return 0;
        }

        // ---------- which message waits for an answer ----------

        /// <summary>A message's own mark. Its number alone doesn't do: the numbers begin at 1 with each campaign, and a load of an earlier save can bring one back. Null without a number.</summary>
        private static string Key(JsonObject chat) => Num(chat["number"]) < 0 ? null : string.Join("|", Str(chat["campaign"]), Str(chat["load_id"]), Num(chat["number"]).ToString(CultureInfo.InvariantCulture), Kind(chat));

        private static string Kind(JsonObject chat) => Str(chat["kind"])?.Trim().ToLowerInvariant() ?? "news";

        /// <summary>Has this message its answer already, from before this war room began? By the answer's file, written after the message, or by the conversation, which keeps the last one it answered.</summary>
        private bool Answered(JsonObject chat, int n)
        {
            DateTime asked = ChatWritten();
            string name = "chat-" + n.ToString(CultureInfo.InvariantCulture) + ".json", orders = Path.Combine(_c.ChannelDir, "orders");
            if (new[] { Path.Combine(orders, name), Path.Combine(orders, "done", name) }.Any(f => File.Exists(f) && File.GetLastWriteTimeUtc(f) >= asked)) return true;
            if (_talk != null) return false;
            string mem = Path.Combine(_c.MemoryDir, Safe(Str(chat["campaign"]) ?? "unknown"));
            if (!File.Exists(Path.Combine(mem, "conversation.json"))) return false;
            Talk t = Talk.Load(mem);
            return t.Number == n && t.Started && Str(chat["load_id"]) != null && t.LoadId == Str(chat["load_id"]);
        }

        /// <summary>
        /// Does the game no longer wait for the answer to this message? Then a newer one lies there that asks the same once more (again), or one of another load of the game. A newer one with other
        /// news waits its turn: the answer under way is still taken.
        /// </summary>
        private bool NobodyWaits(JsonObject chat)
        {
            JsonObject now = ReadChat(_c.ChannelDir);
            if (now == null || Key(now) is not string key || key == Key(chat)) return false;
            return Kind(now) == "again" || Str(now["load_id"]) != Str(chat["load_id"]) || Str(now["campaign"]) != Str(chat["campaign"]);
        }

        // ---------- a message ----------

        /// <summary>One message about the front, answered in its conversation.</summary>
        public override void Answer(JsonObject chat)
        {
            DateTime began = DateTime.Now;
            _lastUuid = null;
            int n = (int)Num(chat["number"]);
            string kind = Kind(chat), campaign = Str(chat["campaign"]), date = Str(chat["date"]) ?? "";
            double hours = Hours(chat["hours"]);
            _head = Mark + "\"" + (Str(chat["card"]?["name"]) ?? "a front") + "\" (task message #" + n + ", " + kind + (date.Length > 0 ? ", " + date : "") + ")";
            if (!File.Exists(_c.FrontTemplate))
            {
                if (!_missingSaid) Say("Message #" + n + ": NOT ASKED FOR AN ANSWER: " + Missing + ".");
                _missingSaid = true;
                Hand(chat, n, null);
                return;
            }
            _missingSaid = false;
            string memDir = Path.Combine(_c.MemoryDir, Safe(campaign ?? "unknown"));
            Directory.CreateDirectory(memDir);
            _campaign = campaign;
            _realm = RealmOf(chat);
            string carried = EnsureTalk(memDir, chat, hours);
            NewFront(memDir, chat, hours, date);
            CheckTranscript();
            TakeOut();
            bool opening = !_talk.Started;
            if (opening) { _talk.Sent.Clear(); _talk.SentAt.Clear(); _talk.Static.Clear(); }
            Action back = AsItStands();
            string report = Room.ReadShared(Path.Combine(_c.ChannelDir, "report.txt")) ?? "";
            string prompt = Look(chat, memDir, report, opening, carried, hours);
            Say("Message #" + n + " (" + kind + "): " + (opening ? "a new conversation" : "in the conversation (" + _talk.Tokens.ToString("N0", CultureInfo.InvariantCulture) + " tokens)") + "...");

            CallResult r;
            JsonObject answer = null;
            string folder, problem;
            var refused = new List<string>();
            bool retried = false;
            using (var drop = CancellationTokenSource.CreateLinkedTokenSource(_stop))
            using (Watch(chat, drop))
            {
                r = Converse(prompt, opening ? "opening" : "look", n, hours, out folder, drop.Token);
                problem = r.Ok ? Extract(r.Text, false, out answer, refused) : r.Error;
                if (answer == null && r.Ok)
                {
                    retried = true;
                    CallResult r2 = Converse("Your answer could not be read: " + problem + ". Reply again with ONLY the JSON object, nothing before or after it.", "look-retry", n, hours, out _, drop.Token);
                    // an order that still can't be read is the game's to refuse, by itself: the rest is carried out
                    problem = r2.Ok ? Extract(r2.Text, true, out answer, refused) : r2.Error;
                    r.Seconds += r2.Seconds;
                    r.OutTokens += r2.OutTokens;
                    r.Cost += r2.Cost;
                }
            }

            bool late = answer != null && NobodyWaits(chat), given = false;
            if (answer == null)
            {
                back();   // no answer: the conversation as it was before this message, which the next one follows
                if (_stop.IsCancellationRequested) { _talk.Save(); Say("Message #" + n + ": stopped with the war room, not answered."); return; }
                late = NobodyWaits(chat);
                if (!late) Hand(chat, n, null);
            }
            else
            {
                _talk.Unsent = null;   // told
                if (late) _talk.Unsent = "YOUR ANSWER TO MESSAGE #" + n + " CAME TOO LATE: the game had asked anew by then. Nothing in it was carried out, and your ruler has not read a word of it. Give again what still stands.";
                else given = Hand(chat, n, answer);
                if (given && refused.Count > 0) _talk.Unsent = "NOT GIVEN, of your answer to message #" + n + " (the rest of it went through):\n" + string.Join("\n", refused.Select(l => "- " + l));
                Disk.Record(Path.Combine(folder, "answer.json"), answer.ToJsonString(Plain));
                if (!double.IsNaN(hours)) _talk.LastHours = double.IsNaN(_talk.LastHours) ? hours : Math.Max(_talk.LastHours, hours);
                if (given || late) _talk.Number = n;
                _talk.Checkpoint(_lastUuid, hours, date, Str(chat["load_id"]));
            }
            if (late) problem = "nobody waited for it any more: the game had asked anew";
            _talk.Save();

            double seconds = (DateTime.Now - began).TotalSeconds;
            int orders = (answer?["orders"] as JsonArray)?.Count ?? 0, proposed = (answer?["propose"] as JsonArray)?.Count ?? 0;
            Log(new
            {
                kind = "front", call = opening ? "opening" : "look", why = kind, continuous = true, at = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture), chat = n, campaign, realm = _realm,
                front = Str(chat["card"]?["name"]), model = _c.ContinuousModel, effort = _c.ContinuousEffort, thinking_cap = _c.ContinuousThinkingCap, ok = given, problem, retried, seconds = Math.Round(seconds, 2),
                call_seconds = Math.Round(r.Seconds, 2), tokens_in = r.InTokens, tokens_out = r.OutTokens, thinking = r.Thinking, cache_read = r.CacheRead, cache_write = r.CacheWrite, cache_write_1h = r.CacheWrite1h,
                cost_usd_list = r.Cost, turns = r.Turns, orders, proposed, reported = Words(answer?["say"]) != null, asked = Words(answer?["ask"]) != null, ended = Words(answer?["ended"]), context_tokens = r.LastContext,
                conversation_tokens = _talk.Tokens, conversation_messages = _talk.Messages, new_conversation = opening, session = _talk.SessionId, message_chars = prompt.Length, folder, system_hash = _talk.SystemHash
            });
            Say("Message #" + n + (opening ? " (a new conversation)" : "") + ": " + (given ? "answered" : "NOT ANSWERED") + " in " + seconds.ToString("0.0", CultureInfo.InvariantCulture) + " s"
                + (given ? ", " + orders + " orders" + (proposed > 0 ? ", " + proposed + " proposed" : "") + (Words(answer["say"]) != null ? ", a report" : ", nothing to report") : "") + (problem != null ? " (" + problem + ")" : "") + ".");
            // grown to the end of what one conversation can hold: handed over once this message has its answer, since the next may be a danger
            if (_talk.Started && given && Room.HandoverTokens(_talk, _c, _talk.Tokens) >= _c.CompactHardTokens) Handover("this conversation is near the end of what one conversation can hold", n);
        }

        /// <summary>While a call runs: stops it once the game no longer waits for its answer.</summary>
        private Timer Watch(JsonObject chat, CancellationTokenSource drop) => new Timer(_ =>
        {
            try { if (!drop.IsCancellationRequested && NobodyWaits(chat)) drop.Cancel(); }
            catch (Exception) { }   // looked at again a moment later; an error on a timer's thread would end the program
        }, null, LookEveryMs, LookEveryMs);

        /// <summary>The conversation as it stands now, and how to put it back there: for a message that gets no answer. The next one then follows the last answer, as if this one had never been sent.</summary>
        private Action AsItStands()
        {
            Talk t = _talk;
            object[] shown = t.Mark();
            (bool started, string session, string from, string at) = (t.Started, t.SessionId, t.ForkFrom, t.ForkAt);
            (string uuid, int uuidAt, int messages, long tokens, long first) = (t.LastUuid, t.LastUuidAt, t.Messages, t.Tokens, t.FirstTokens);
            return () =>
            {
                t.Restore(shown);
                t.Started = started;
                (t.LastUuid, t.LastUuidAt, t.Messages, t.Tokens, t.FirstTokens) = (uuid, uuidAt, messages, tokens, first);
                (t.ForkFrom, t.ForkAt) = (from, at);
                t.SessionId = session;
                t.SinceCheckpoint = started;
                _lastUuid = null;
            };
        }

        /// <summary>What was sent after the last answer and got none (a call stopped, failed, or cut off with the war room) is taken out before the next message.</summary>
        private void TakeOut()
        {
            if (!_talk.Started) return;
            bool fork = _talk.ForkFrom != null;   // one that is taken back already only gets another name: Claude Code may have begun the last one
            if (!fork && (!_talk.SinceCheckpoint || string.IsNullOrEmpty(_talk.LastUuid))) return;
            Room.RetryFrom(_talk, false, ref fork, Say);
            _talk.Save();
        }

        /// <summary>
        /// Another front than the one this conversation is about, known by the hour it was handed over (the card's since): it gets a conversation of its own. A mark in the list of handovers says from
        /// where on they are the new one's, and a load of an earlier save sets it aside with them.
        /// </summary>
        private void NewFront(string memDir, JsonObject chat, double hours, string date)
        {
            string name = Str(chat["card"]?["name"]) ?? "";
            double since = Hours(chat["card"]?["since"]);
            JsonObject last = ReadHandovers(memDir).LastOrDefault(h => h["begun"] != null && !(h["void"] is JsonValue v && v.TryGetValue(out bool off) && off) && OfThisGame(h, chat));
            if (last != null)
            {
                bool sameHour = Math.Abs(Hours(last["since"]) - since) < 0.01;   // never when one of them isn't known
                // a front keeps its name or its hour when its card changes; handed over anew, it has another hour
                // two in the same hour: the game stood still while I took one back and handed over the next, so its first message tells them apart
                bool another = Kind(chat) == "begin" && Num(last["number"]) != Num(chat["number"]);
                if (sameHour && !another || Kind(chat) != "begin" && Str(last["begun"]) == name) return;
            }
            Disk.Append(Path.Combine(memDir, HandoverList), new JsonObject
            {
                ["begun"] = name, ["number"] = (int)Num(chat["number"]), ["since"] = double.IsNaN(since) ? null : since, ["hours"] = double.IsNaN(hours) ? null : hours, ["date"] = date, ["load"] = Str(chat["load_id"]), ["written"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
            }.ToJsonString() + "\n");
            _talk.Unsent = null;
            _talk.Reset("your ruler has handed you this front");
        }

        /// <summary>The realm whose map the questions are asked on: the message's own word, else the one of my newest words to the lieutenant, else the one of the newest load.</summary>
        private string RealmOf(JsonObject chat)
        {
            if (Str(chat["realm"]) is string said) return said;
            JsonObject mine = ReadChat(_c.SharedDir);
            if (mine != null && Str(mine["campaign"]) == Str(chat["campaign"]) && Str(mine["realm"]) is string there) return there;
            try
            {
                (string campaign, JsonObject load) = LoadedSince(DateTime.MinValue);
                if (string.Equals(campaign, Safe(Str(chat["campaign"]) ?? ""), StringComparison.OrdinalIgnoreCase))
                    return Str((load["agents"] as JsonArray)?.FirstOrDefault(a => a is JsonObject o && IsMine(Str(o["workspace"])))?["realm"]);
            }
            catch (Exception e) when (Disk.Refused(e) || e is JsonException) { }
            return null;
        }

        // ---------- what a message holds ----------

        private protected override string Headed(string prompt) => prompt.StartsWith(Mark, StringComparison.Ordinal) ? prompt : _head + "\n\n" + prompt;

        /// <summary>
        /// A look at the front (lieutenant.task-gets): its card, its news, what became of its orders, how each of its lords stands, the enemies and places of its area, what the realm's report has on
        /// them, its proposals, and my words about it since the last look. The first message of a conversation says besides why it begins, and brings the handover.
        /// </summary>
        internal string Look(JsonObject chat, string memDir, string report, bool opening, string carried, double hours)
        {
            var sb = new StringBuilder();
            sb.Append(_head).Append("\n\n");
            if (opening) Opening(sb, memDir, hours, chat);
            else if (carried != null) sb.Append(carried).Append("\n\n");
            if (_talk.Unsent != null) sb.Append(_talk.Unsent).Append("\n\n");
            if (!opening)
            {
                string library = Room.ReadShared(Path.Combine(_c.SharedDir, "tools.txt")), own = library != null ? Room.OwnToolsChange(_talk, library) : null;
                if (own != null) sb.Append(own).Append("\n\n");
                string told = Room.InstructionsChange(_talk, SystemFile(_talk.Routes), _systemHash, _logDir, Say);
                if (told != null) sb.Append(told).Append("\n\n");
            }

            List<string> card = Lines(chat["card_words"]);
            if (chat["card"] is JsonObject written) card.Add("As it is written: " + written.ToJsonString(Short));
            Block(sb, "YOUR CARD", card, "- (The game sent none.)");
            Block(sb, "WHAT HAPPENED SINCE YOUR LAST LOOK (danger first)", Lines(chat["news"]), "- Nothing.");
            List<string> became = Lines(chat["orders"]);
            if (became.Count == 0) became = NewReceipts(Path.Combine(_c.ChannelDir, "receipts.log")).Select(l => "- " + l).ToList();
            Block(sb, "WHAT BECAME OF THE ORDERS YOU GAVE (the game's own word; one that isn't said here to have begun hasn't begun)", became, "- Nothing new.");
            List<string> lords = Lines(chat["lords"]), area = Lines(chat["area"]);
            Block(sb, "YOUR LORDS, AND BY WHICH ORDER EACH STANDS", lords, "- Nothing is known of them now.");
            Block(sb, "THE ENEMIES AND PLACES OF YOUR AREA", area, "- No enemy in sight.");
            string more = OfTheReport(_talk, report, hours, Ids(chat["card"], chat["news"], chat["lords"], chat["area"]), lords.Count > 0, area.Count > 0);
            if (more.Length > 0) sb.Append("FROM THE REALM'S REPORT OF THIS HOUR (only what names your lords, your places and the enemies near them)\n\n").Append(more).Append('\n');
            Block(sb, "WHAT YOU PROPOSED TO YOUR RULER", Lines(chat["proposals"]));
            Block(sb, "YOUR QUESTION TO YOUR RULER, STILL OPEN (write it in \"ask\" again as long as it stands)", Lines(chat["question"]));
            // what the game's side sends beyond that, it sends for the front to know: under the field's own name, whole
            foreach (KeyValuePair<string, JsonNode> other in chat.Where(p => p.Value != null && !Known.Contains(p.Key))) Block(sb, other.Key.Replace('_', ' ').ToUpperInvariant(), Lines(other.Value));

            List<string> words = Lines(chat["words"], "");
            if (words.Count > 0) Block(sb, "WHAT YOUR RULER SAID ABOUT THIS FRONT SINCE YOUR LAST LOOK", words.Select(w => "\"" + w.Trim().Trim('"') + "\"").ToList());
            sb.Append("WHAT IS ASKED OF YOU NOW\n").Append(Asked(Kind(chat)));
            sb.Append(IsTrue(chat["report_due"]) ? " Your report to your ruler is due with this answer." : " No report is due by its interval; one of the moments for a report calls for one all the same.");
            if (chat["answers_left"] != null) sb.Append(" Answers this front still has in this hour of your ruler's own time: " + Num(chat["answers_left"]).ToString("0", CultureInfo.InvariantCulture) + ".");
            sb.Append('\n');
            return sb.ToString().Replace("\r\n", "\n");
        }

        /// <summary>The fields of a message that have a place of their own in what the front reads, or that say which game and which hour it is of.</summary>
        private static readonly HashSet<string> Known = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "number", "kind", "date", "hours", "campaign", "realm", "realm_name", "ruler", "load_id", "loaded_at", "save_history", "run", "arm", "card", "card_words", "news", "words", "lords", "area", "orders",
            "proposals", "question", "report_due", "answers_left"
        };

        private static string Asked(string kind) => kind switch
        {
            "begin" => "Your ruler has just handed you this front. Look at all of it, and give the orders it needs to be held and to go forward by your card.",
            "danger" => "One of your armies or places is in danger, and the game runs on while you think. Decide first about that, quickly and whole; the rest can wait for your next look.",
            "quiet" => "Nothing came for a while. Look whether everything still stands as your card wants it.",
            "words" => "Your ruler has spoken about this front: do what the words above ask, within your card, and answer them in \"say\".",
            "again" => "The game had no answer to its last message that it could use in time, so it asks once more: nothing of an earlier answer to it was carried out. Answer this one whole and quickly, without a look-up that can wait.",
            _ => "See what the news means for your front, and give the orders it calls for, if any."
        };

        /// <summary>The first message of a conversation: why it begins, and what the last one handed over.</summary>
        private void Opening(StringBuilder sb, string memDir, double hours, JsonObject chat)
        {
            string why = string.IsNullOrWhiteSpace(_talk.NextWhy) ? "your first look at this front" : _talk.NextWhy.Trim().TrimEnd('.');
            sb.Append("A NEW CONVERSATION ABOUT THIS FRONT BEGINS: " + why + ".\n");
            sb.Append("From here on it is your memory of the front: every message, your every answer and what you looked up stay in it until your next handover.\n\n");
            string handover = NewestHandover(memDir, hours, out string date, chat);
            if (handover != null) sb.Append("YOUR HANDOVER (written by you, as of " + date + ")\n").Append(handover.Trim()).Append("\n\n");
            if (PastTalk.OpeningLine(memDir, _talk.Past) is string past) sb.Append(past).Append("\n\n");
        }

        private static void Block(StringBuilder sb, string head, List<string> lines, string none = null)
        {
            if (lines.Count == 0 && none == null) return;
            sb.Append(head).Append('\n');
            if (lines.Count == 0) sb.Append(none).Append('\n');
            foreach (string l in lines) sb.Append(l).Append('\n');
            sb.Append('\n');
        }

        private static readonly JsonSerializerOptions Plain = new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping },
                                                      Short = new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

        /// <summary>What the game wrote into a field, line by line: a text's own lines, a list's items as list lines, a piece of news with its date and whether it is a danger, anything else as it is written.</summary>
        internal static List<string> Lines(JsonNode n, string bullet = "- ")
        {
            var list = new List<string>();
            void Item(string text)
            {
                string[] ls = text.Replace("\r", "").Split('\n').Select(l => l.TrimEnd()).Where(l => l.Length > 0).ToArray();
                for (int i = 0; i < ls.Length; i++) list.Add(i > 0 ? "  " + ls[i] : ls[i].StartsWith("- ", StringComparison.Ordinal) ? ls[i] : bullet + ls[i]);
            }
            switch (n)
            {
                case null: break;
                case JsonArray a:
                    foreach (JsonNode x in a)
                        if (x is JsonObject o) Item(Get(o, "text") is JsonNode t && Str(t) is string said ? (Get(o, "number") is JsonNode no ? (Str(no) ?? no.ToJsonString()) + ": " : "") + (IsTrue(Get(o, "danger")) ? "DANGER: " : "")
                                                    + (Hours(Get(o, "hours")) is double h && h > 0 ? Program.When(h) + ": " : "") + said.TrimEnd() + Besides(o) : o.ToJsonString(Short));
                        else if (x != null) Item(Str(x) ?? x.ToJsonString(Short));
                    break;
                case JsonObject parts:
                    foreach (KeyValuePair<string, JsonNode> p in parts)
                    {
                        List<string> under = Lines(p.Value, bullet);
                        if (under.Count > 0) list.Add(p.Key + ":");
                        list.AddRange(under);
                    }
                    break;
                default:
                    foreach (string l in (Str(n) ?? n.ToJsonString()).Replace("\r", "").Split('\n')) if (l.Trim().Length > 0) list.Add(l.TrimEnd());
                    break;
            }
            return list;
        }

        /// <summary>What an item says beside its text, for the front to know as well: " (kind battle, lord lord_E3_4)"; nothing when there is no more.</summary>
        private static string Besides(JsonObject o)
        {
            List<string> more = o.Where(p => p.Value != null && !new[] { "text", "number", "hours" }.Contains(p.Key, StringComparer.OrdinalIgnoreCase) && !(string.Equals(p.Key, "danger", StringComparison.OrdinalIgnoreCase) && p.Value is JsonValue d && d.TryGetValue(out bool _)))
                                 .Select(p => p.Key.Replace('_', ' ') + " " + (Str(p.Value) ?? p.Value.ToJsonString(Short))).ToList();
            return more.Count == 0 ? "" : " (" + string.Join(", ", more).Replace("\r", "").Replace('\n', ' ') + ")";
        }

        /// <summary>A field by its name in small or capital letters.</summary>
        private static JsonNode Get(JsonObject o, string name) => o.FirstOrDefault(p => string.Equals(p.Key, name, StringComparison.OrdinalIgnoreCase)).Value;

        private static bool IsTrue(JsonNode n) => n is JsonValue v && v.TryGetValue(out bool yes) && yes;

        private static readonly Regex Id = new Regex(@"\b[A-Za-z]+(?:_[A-Za-z0-9]+)+\b", RegexOptions.CultureInvariant);

        private static HashSet<string> Ids(params JsonNode[] of) => new HashSet<string>(of.Where(n => n != null).SelectMany(n => Id.Matches(n.ToJsonString(Short))).Select(m => m.Value), StringComparer.Ordinal);

        /// <summary>The parts of the report a front has to do with; of the two lists of lords and enemies only what the message doesn't bring by itself.</summary>
        private static readonly string[] Parts = { "YOUR ORDERS IN FORCE", "YOUR LORDS AND ARMIES", "YOUR HOLDINGS", "YOUR CAPTURED LORDS", "SIEGES AND BATTLES", "IN VIEW", "SEEN EARLIER", "ENEMY ARMIES' TRAILS", "ENEMY HOLDINGS NEAR", "RECENT HISTORY" };
        private const int PartLines = 20;

        /// <summary>
        /// The realm's report cut to a front: where the realm and I stand, and of the parts above the lines that name one of its lords, places or enemies, a part exactly as last shown in one line. What
        /// a part explains of the game's rules comes with it once a conversation. The rest is named, to be read in front/report.txt.
        /// </summary>
        internal static string OfTheReport(Talk talk, string report, double hours, HashSet<string> ids, bool lordsShown, bool areaShown)
        {
            var sb = new StringBuilder();
            List<KeyValuePair<string, string>> blocks = Room.Blocks(report);
            // many lines name a place by its name alone ("4.0 from your Goblin Town")
            var names = new List<string>();
            foreach (string l in blocks.Where(b => b.Key != null && Room.Key(b.Key).Contains("HOLDINGS")).SelectMany(b => b.Value.Split('\n')))
            {
                int open = l.IndexOf(" [", StringComparison.Ordinal), close = open < 0 ? -1 : l.IndexOf(']', open);
                if (close > 0 && l.StartsWith("- ", StringComparison.Ordinal) && ids.Contains(l.Substring(open + 2, close - open - 2))) names.Add(l.Substring(2, open - 2));
            }
            Regex named = names.Count > 0 ? new Regex(@"(?<!\w)(?:" + string.Join("|", names.Distinct().Select(Regex.Escape)) + @")(?!\w)", RegexOptions.CultureInvariant) : null;
            var left = new List<string>();
            foreach (KeyValuePair<string, string> b in blocks)
            {
                if (b.Key == null) { sb.Append(b.Value.TrimEnd()).Append("\n\n"); continue; }
                string key = Room.Key(b.Key);
                if (key.StartsWith("REPORT FOR", StringComparison.Ordinal) || key.StartsWith("YOUR RULER", StringComparison.Ordinal)) { sb.Append(Room.ShownIn(talk, b.Key, b.Value, hours, true)).Append("\n\n"); continue; }
                if (lordsShown && key.StartsWith("YOUR LORDS AND ARMIES", StringComparison.Ordinal) || areaShown && (key.StartsWith("IN VIEW", StringComparison.Ordinal) || key.StartsWith("SEEN EARLIER", StringComparison.Ordinal))) continue;
                List<string> all = b.Value.Split('\n').Select(l => l.TrimEnd()).Where(l => l.Length > 0).ToList();
                // hosts that gather are for every front to know of, whatever part of the report names them
                bool mine = Parts.Any(p => key.StartsWith(p, StringComparison.Ordinal)) || key.Contains("GATHER");
                List<string> lines = !mine ? new List<string>() : all.Where(l => Id.Matches(l).Any(m => ids.Contains(m.Value)) || named?.IsMatch(l) == true).ToList();
                if (key.StartsWith("RECENT HISTORY", StringComparison.Ordinal)) lines = lines.Where(l => talk.Static.Add("h:" + Room.Hash(l.Trim()))).ToList();
                if (lines.Count == 0) { left.Add(key); continue; }
                int more = lines.Count - PartLines;
                string rules = string.Concat(all.Where(l => l.Length >= 160 && !l.StartsWith("-", StringComparison.Ordinal) && !l.StartsWith(" ", StringComparison.Ordinal) && !lines.Contains(l)).Select(l => l + "\n"));
                sb.Append(Room.ShownIn(talk, b.Key, rules + string.Join("\n", lines.Take(PartLines)) + (more > 0 ? "\n- (" + more + " more in front/report.txt)" : ""), hours, true)).Append("\n\n");
            }
            if (left.Count > 0) sb.Append(Room.ShownIn(talk, "NOT SHOWN HERE (all of it is in front/report.txt)", string.Join("; ", left) + ".", hours, true)).Append('\n');
            return sb.ToString();
        }

        // ---------- its instructions ----------

        private static readonly Regex Borrowed = new Regex(@"^<<(.+)>>$", RegexOptions.Multiline | RegexOptions.CultureInvariant);

        /// <summary>
        /// warroom-front.md, with the parts it takes over from the lieutenant's own instructions as they stand now, so that both know the same rules of the game: a line &lt;&lt;## Asking the way&gt;&gt;
        /// stands for that section, and &lt;&lt;- How battles are joined&gt;&gt; for the line that begins so.
        /// </summary>
        private protected override string Template()
        {
            string own = File.ReadAllText(_c.FrontTemplate).Replace("\r", ""), lieutenants = (Room.ReadShared(_c.SystemTemplate) ?? "").Replace("\r", "");
            return Borrowed.Replace(own, m =>
            {
                string start = m.Groups[1].Value.Trim(), text = null;
                if (start.StartsWith("## ", StringComparison.Ordinal))
                {
                    int a = ("\n" + lieutenants).IndexOf("\n" + start + "\n", StringComparison.Ordinal), b = a < 0 ? -1 : lieutenants.IndexOf("\n## ", a + 3, StringComparison.Ordinal);
                    if (a >= 0) text = lieutenants.Substring(a, (b < 0 ? lieutenants.Length : b) - a).Trim();
                }
                else text = lieutenants.Split('\n').FirstOrDefault(l => l.StartsWith(start, StringComparison.Ordinal))?.TrimEnd();
                if (text == null) Say("warroom-front.md takes over \"" + start + "\" from the lieutenant's instructions, and it isn't there: left out.");
                return text ?? "";
            });
        }

        // ---------- the answer ----------

        /// <summary>
        /// The answer: the last JSON object in the text that has one of its fields. "say" may be null: nothing to report. Its orders must be orders at all, each naming a lord (what it only
        /// proposes may name a holding instead); told once, an order that still isn't goes along as it is (asItIs), for the game to refuse alone.
        /// </summary>
        internal static string Extract(string text, bool asItIs, out JsonObject answer, List<string> refused = null)
        {
            answer = null;
            refused?.Clear();
            if (string.IsNullOrWhiteSpace(text)) return "the answer was empty";
            string why = "there is no JSON object with \"say\" in it";
            JsonObject found = null;
            foreach (string candidate in Objects(text).Reverse())
            {
                try { if (Room.ReadWhole(candidate) is JsonObject o && new[] { "say", "orders", "propose", "ask", "ended", "detail" }.Any(o.ContainsKey)) { found = o; break; } }
                catch (JsonException e) { why = "it is not valid JSON (" + e.Message + ")"; }
            }
            if (found == null) return why;
            foreach (string list in new[] { "orders", "propose" })
            {
                if (found[list] == null) continue;
                if (found[list] is not JsonArray a) return "\"" + list + "\" is not a list";
                found[list] = a = ForEach(a, refused);
                for (int i = 0; i < a.Count && !asItIs; i++)
                    if (a[i] is not JsonObject o || Str(o["do"]) == null || list == "orders" && Str(o["lord"]) == null) return "order " + (i + 1) + " of \"" + list + "\" needs \"lord\" and \"do\"";
            }
            answer = found;
            return null;
        }

        /// <summary>
        /// One order written once for several lords ("each": their ids) as one order for each of them: 35 lords called back one by one took half a minute to write, with the enemy a day away. The
        /// game only ever sees orders for one lord. ("lords" is something else: those whom a lord waits for before a siege.) One that names a "lord" beside the list goes to nobody, for whom it is meant
        /// can't be told; refused says so. An empty list is no order.
        /// </summary>
        private static JsonArray ForEach(JsonArray orders, List<string> refused)
        {
            var all = new JsonArray();
            foreach (JsonNode n in orders)
            {
                if (n is not JsonObject o || o["each"] == null) { all.Add(n?.DeepClone()); continue; }
                List<string> each = (o["each"] is JsonArray a ? a.Select(Str) : new[] { Str(o["each"]) }).Select(x => x?.Trim() ?? "").ToList();
                if (o["lord"] != null)
                {
                    refused?.Add("\"" + (Str(o["do"]) ?? "an order") + "\"" + (Str(o["at"]) is string at ? " at " + at : "") + " with both \"lord\" (" + (Str(o["lord"]) ?? o["lord"].ToJsonString(Short)) + ") and \"each\" (" + string.Join(", ", each)
                                 + "): it went to none of them. Write either \"lord\" or \"each\", and give it again if it still stands.");
                    continue;
                }
                if (each.Any(x => x.Length == 0)) { all.Add(n.DeepClone()); continue; }   // no lord's name: asked for once more, as an order without one
                foreach (string lord in each.Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    var one = (JsonObject)o.DeepClone();
                    one.Remove("each");
                    one["lord"] = lord;
                    all.Add(one);
                }
            }
            return all;
        }

        /// <summary>A text of the answer, or null when there is none; "null" and "none" written as words are none.</summary>
        private static string Words(JsonNode n) => Str(n)?.Trim() is { Length: > 0 } s && s.ToLowerInvariant() is not ("null" or "none") ? s : null;

        /// <summary>The answer handed to the game, front\orders\chat-N.json; null: there was none, and the file says so at once, so the game needn't wait for it. False when its file stays refused.</summary>
        private bool Hand(JsonObject chat, int n, JsonObject answer)
        {
            string say = Words(answer?["say"]), detail = Words(answer?["detail"]), ended = Words(answer?["ended"]);
            if (ended == null && IsTrue(answer?["ended"])) ended = say ?? "the lieutenant gave no reason";
            // "say" is the first line, the one that stands in the game's log
            if (say?.IndexOfAny(new[] { '\n', '\r' }) is int nl && nl > 0) (say, detail) = (say.Substring(0, nl).Trim(), (say.Substring(nl + 1).Trim() + "\n\n" + detail).Trim());
            var file = new JsonObject
            {
                ["chat"] = n, ["say"] = say, ["detail"] = detail, ["orders"] = answer?["orders"]?.DeepClone() ?? new JsonArray(), ["propose"] = answer?["propose"]?.DeepClone() ?? new JsonArray(), ["ask"] = Words(answer?["ask"]),
                ["ended"] = ended, ["failed"] = answer == null, ["campaign"] = chat["campaign"]?.DeepClone(), ["load_id"] = chat["load_id"]?.DeepClone()   // which game it is for: the numbers begin at 1 in each
            };
            string dir = Path.Combine(_c.ChannelDir, "orders");
            if (Disk.Keep("The answer to message #" + n, () => { Directory.CreateDirectory(dir); Disk.Replace(Path.Combine(dir, "chat-" + n.ToString(CultureInfo.InvariantCulture) + ".json"), file.ToJsonString(Plain)); }))
            {
                if (answer != null) _handed = n;
                return true;
            }
            if (answer != null && _talk != null)
                _talk.Unsent = "YOUR ANSWER TO MESSAGE #" + n + " NEVER REACHED THE GAME: its file could not be written. Nothing in it was carried out, and your ruler has not read a word of it. Give again what still stands.";
            Say("Message #" + n + ": its answer could not be handed to the game. Nothing of it counts.");
            return false;
        }

        // ---------- the handover ----------

        private protected override string HandoverRequest(string why, string date, string report)
        {
            JsonObject chat = ReadChat(_c.ChannelDir);
            var facts = new List<string>();
            if (chat != null)
            {
                HashSet<string> lords = Ids(chat["card"]?["lords"]);
                foreach (KeyValuePair<string, string> b in Room.Blocks(report).Where(b => b.Key != null && (Room.Key(b.Key) == "YOUR ORDERS IN FORCE" || Room.Key(b.Key) == "YOUR LORDS AND ARMIES")))
                {
                    List<string> own = b.Value.Split('\n').Where(l => Id.Matches(l).Any(m => lords.Contains(m.Value))).ToList();
                    if (own.Count > 0) facts.Add(Room.Key(b.Key) + " (your front's)\n" + string.Join("\n", own));
                }
            }
            // the front's name and its last message stand in the conversation; this is no look, so its first line doesn't read like one
            return Mark + "its conversation ends here\n\nWRITE YOUR HANDOVER NOW: " + why.TrimEnd('.') + ". This conversation ends with it. The next message about this front begins a new one that holds only your instructions, this handover, "
                   + "and what every message brings (your card, the news, how your lords stand, the enemies and places of your area), so put in it everything you will need that those do not hold (this conversation "
                   + "stays readable word for word through the past question, but keep at hand what you will need). Write it as \"Your handover\" in your instructions says, in its parts and in your own voice, "
                   + "as plain text beginning with the word HANDOVER and the date (" + date + "). No JSON and no orders: your orders in force carry on as they are." + HandoverFacts(facts, date);
        }
    }
}
