using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace BannerlordAgents.WarRoom
{
    /// <summary>
    /// The continuous lieutenant (0.18.4, war room; docs/LIEUTENANT.md#one-conversation-since-0184): one conversation with the ruler instead of a fresh call per message,
    /// kept as the realm agents keep theirs (Talk, conversation.json in the campaign's memory folder). Its first message carries its handover (if it wrote one), the save's
    /// conversation so far, what became of its orders, the waiting proposal and the whole report of the hour; each later message only what is new: the ruler's words, what
    /// became of its orders since its last answer, what the ruler did by the buttons, the letters, the waiting proposal, and the report with each section exactly as it last
    /// saw it in a line, the big lists whole only every few hours (the whole report of the hour is report.txt, which it may read), and only the chronicle's new lines.
    /// The conversation ends only with its handover: at the ruler's battle (spare.txt, the clock stands still) once it holds compact_at_tokens, at the game's close once it
    /// holds compact_at_close_tokens, or before a message once it holds compact_hard_tokens. Loading the game where the conversation left off carries it on; loading an
    /// earlier save begins a new one, from the last handover written before that save's day. Every call of a conversation has the same instructions, tools, model,
    /// effort and thinking cap (continuous_*), so each reads the conversation from the one-hour cache.
    /// </summary>
    internal partial class LieutenantRoom
    {
        private protected Talk _talk;
        private protected string _talkDir, _campaign, _realm;
        private DateTime _lastCallEnded = DateTime.MinValue, _gameLooked = DateTime.MinValue, _spareWord = DateTime.MinValue;
        private bool _gameSeen;
        /// <summary>The last message id a call of this message reached (0.18.7), checkpointed once it is answered.</summary>
        private protected string _lastUuid;
        /// <summary>War room 0.27.0: the maps the last call drew (show_map).</summary>
        private int _lastMaps;

        /// <summary>The handovers written in a campaign, one line each (hours, date, file, void), so a reload of an earlier save takes the one of its day.</summary>
        internal const string HandoverList = "lieutenant-handovers.jsonl";

        /// <summary>
        /// The report's big lists, shown whole again only this many in-game hours after this conversation last saw them; in between, a line says whether they changed
        /// (and that report.txt holds them as of the hour). Everything else is shown whole, or in a line when exactly as last shown.
        /// </summary>
        internal static readonly Dictionary<string, double> BigLists = new Dictionary<string, double>(StringComparer.Ordinal)
        {
            ["YOUR LORDS AND ARMIES"] = 6, ["IN VIEW"] = 6, ["YOUR REALM IN SUM"] = 12, ["SEEN EARLIER"] = 12, ["ENEMY ARMIES' TRAILS"] = 12,
            ["YOUR HOLDINGS"] = 24, ["ENEMY HOLDINGS NEAR"] = 24, ["ENEMY REALMS"] = 24, ["DIPLOMACY"] = 24, ["YOUR PURSE"] = 24,
            ["YOUR OWN BATTLES"] = 24, ["ALLIES AND JOINT PLANS"] = 24, ["YOUR CAPTURED LORDS"] = 24
        };

        private void SayContinuous()
        {
            Say("One conversation (continuous): model " + _c.ContinuousModel + ", effort " + _c.ContinuousEffort + ", "
                + (_c.ContinuousThinkingCap > 0 ? "thinking up to " + _c.ContinuousThinkingCap + " tokens" : "thinking as long as it needs") + ", "
                + (_c.ContinuousTimeoutSeconds > 0 ? "at most " + _c.ContinuousTimeoutSeconds + " s a call" : "no time limit") + ", the same for every call of a conversation; Claude Code at " + _claude);
            Say("Handed over at the ruler's battle past " + _c.CompactAtTokens.ToString("N0", CultureInfo.InvariantCulture) + " tokens, at the game's close past "
                + _c.CompactAtCloseTokens.ToString("N0", CultureInfo.InvariantCulture) + ", before any message past " + _c.CompactHardTokens.ToString("N0", CultureInfo.InvariantCulture) + ".");
            // 0.18.10: the agent's own copies of its conversations, before the first message
            KeptTalk.KeepEvery(_c.MemoryDir, Say);
        }

        /// <summary>
        /// Before a message: the conversation's transcript (or the one it is to be taken back into) put back from the agent's own copy when Claude Code has deleted it; gone both
        /// ways, the conversation cannot be carried on, so this message begins a new one from the latest handover and the notes (0.18.10, KeptTalk).
        /// </summary>
        private protected void CheckTranscript()
        {
            if (_talk == null || !_talk.Started || _talkDir == null) return;
            string need = _talk.ForkFrom != null && _talk.ForkAt != null ? _talk.ForkFrom : _talk.SessionId;
            if (KeptTalk.Ensure(_talkDir, need, _c.SharedDir, Say) != KeptTalk.State.Missing) return;
            Say("Continuous: conversation " + need + " has no transcript left, in Claude Code or in the agent's own copies; this message begins a new conversation from the latest handover.");
            _talk.Reset("the record of your last conversation was lost, so this one begins from your latest handover and notes");
        }

        // ---------- a message ----------

        /// <summary>One message of the ruler's, answered in the conversation (begun with the opening when there is none yet, or it was handed over).</summary>
        public void AnswerContinuous(JsonObject chat)
        {
            DateTime began = DateTime.Now, written = ChatWritten();
            _lastUuid = null;
            int n = (int)Num(chat["number"]);
            string campaign = Str(chat["campaign"]), realm = Str(chat["realm"]), said = Str(chat["said"]) ?? "";
            int pending = chat["pending"] is JsonObject p ? (int)Num(p["chat"]) : -1;
            double hours = Hours(chat["hours"]);
            string memDir = Path.Combine(_c.MemoryDir, Safe(campaign ?? "unknown"));
            Directory.CreateDirectory(memDir);
            _campaign = campaign;
            _realm = realm;
            string carried = EnsureTalk(memDir, chat, hours);
            CheckTranscript();
            if (_talk.Started && Room.HandoverTokens(_talk, _c, _talk.Tokens) >= _c.CompactHardTokens) Handover("this conversation is near the end of what one conversation can hold", n);
            bool opening = !_talk.Started;
            if (opening) { _talk.Sent.Clear(); _talk.SentAt.Clear(); _talk.Static.Clear(); }
            object[] mark = _talk.Mark();
            _talk.Sent.TryGetValue(ReceiptKey, out string receiptsShown);
            CatchUp(chat, written);   // a message sent before the last answer had reached the game
            string report = Room.ReadShared(Path.Combine(_c.ChannelDir, "report.txt")) ?? "(The realm's report is not written yet: the game writes it every in-game hour.)";
            string prompt = (opening ? Opening(chat, memDir, report, hours) : Later(chat, report, carried, hours)).Replace("\r\n", "\n");
            Say("Message #" + n + ": " + (IsWatchMessage(chat) ? "(from its watches)" : "\"" + Short(said, 80) + "\"") + ": " + (opening ? "a new conversation" : "in the conversation (" + _talk.Tokens.ToString("N0", CultureInfo.InvariantCulture) + " tokens)") + "...");
            CallResult r = Converse(prompt, opening ? "opening" : "chat", n, hours, out string folder);
            if (!Reached(r)) _talk.Restore(mark);
            else _talk.Unsent = null;   // told
            JsonObject answer = null;
            string problem = r.Ok ? ExtractAnswer(r.Text, out answer) : r.Error;
            if (NoFront(answer) is string none)
            {
                // asked again, so that my words have a true answer now, and not one about a front that never began
                answer = null;
                problem = "it takes on a front (\"task\"), and none can be handed to you: " + none + ". Leave \"task\" out and tell your ruler so";
            }
            bool retried = false;
            if (answer == null && r.Ok)
            {
                retried = true;
                CallResult r2 = Converse("Your answer could not be read: " + problem + ". Reply again with ONLY the JSON object, nothing before or after it.", "chat-retry", n, hours, out _);
                problem = r2.Ok ? ExtractAnswer(r2.Text, out answer) : r2.Error;
                r.Seconds += r2.Seconds;
                r.OutTokens += r2.OutTokens;
                r.Cost += r2.Cost;
            }
            bool given = Give(chat, n, ref answer, pending, ref problem);
            if (!given || problem != null) ReceiptsNotTold(receiptsShown);
            Disk.Record(Path.Combine(folder, "answer.json"), answer.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            if (given) Remember(Path.Combine(memDir, "chat.jsonl"), n, chat, answer);
            if (!double.IsNaN(hours)) _talk.LastHours = double.IsNaN(_talk.LastHours) ? hours : Math.Max(_talk.LastHours, hours);
            _talk.Number = n;
            _talk.Save();
            _talk.Checkpoint(_lastUuid, hours, Str(chat["date"]), Str(chat["load_id"]));
            double seconds = (DateTime.Now - began).TotalSeconds;
            int proposed = (answer["propose"] as JsonArray)?.Count ?? 0, carriedOut = answer["carry_out"] is JsonValue cv && cv.TryGetValue(out bool cb) && cb ? (answer["orders"] as JsonArray)?.Count ?? 0 : 0;
            Log(new
            {
                kind = "chat", call = opening ? "opening" : "chat", continuous = true, at = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture), chat = n, campaign, realm, said,
                model = _c.ContinuousModel, effort = _c.ContinuousEffort, thinking_cap = _c.ContinuousThinkingCap, ok = problem == null, problem, retried, seconds = Math.Round(seconds, 2),
                call_seconds = Math.Round(r.Seconds, 2), tokens_in = r.InTokens, tokens_out = r.OutTokens, thinking = r.Thinking, cache_read = r.CacheRead, cache_write = r.CacheWrite,
                cache_write_1h = r.CacheWrite1h, cost_usd_list = r.Cost, turns = r.Turns, proposed, carried = carriedOut, pending, memory = "continuous", context_tokens = r.LastContext,
                conversation_tokens = _talk.Tokens, conversation_messages = _talk.Messages, new_conversation = opening, session = _talk.SessionId, message_chars = prompt.Length,
                folder, run = Str(chat["run"]), arm = Str(chat["arm"]), system_hash = _talk.SystemHash, thinking_chars = r.ThinkingText.Length,
                // the answer this message was sent before, told in it (LastAnswer)
                unseen_answer = chat["unseen"] is JsonObject un ? (int?)Num(un["chat"]) : null,
                // war room 0.27.0: written by its watches (no words from the ruler), the watch news it carried, the watches it set, and the maps it drew
                from_watch = IsWatchMessage(chat), watch_news = (chat["watch_news"] as JsonArray)?.Count ?? 0, watches_set = (answer["watch"] as JsonArray)?.Count ?? 0, maps_asked = _lastMaps
            });
            Say("Message #" + n + (opening ? " (a new conversation)" : "") + ": answered in " + seconds.ToString("0.0", CultureInfo.InvariantCulture) + " s" + (proposed > 0 ? ", proposing " + proposed + " orders" : "")
                + (carriedOut > 0 ? ", carrying out " + carriedOut + " orders" : "") + "; the conversation holds " + _talk.Tokens.ToString("N0", CultureInfo.InvariantCulture) + " tokens" + (problem != null ? " (" + problem + ")" : "") + ".");
        }

        // ---------- the messages ----------

        /// <summary>
        /// The first message of a conversation: why it begins, the handover of its day (or none yet), then the whole message a fresh call would have had: the save's
        /// conversation so far, what became of its orders lately, the proposal waiting, the whole report of the hour, the chronicle's index, Party AI Controls, the words.
        /// </summary>
        internal string Opening(JsonObject chat, string memDir, string report, double hours)
        {
            var sb = new StringBuilder();
            string why = string.IsNullOrWhiteSpace(_talk.NextWhy) ? "your first conversation with your ruler in this campaign" : _talk.NextWhy.Trim().TrimEnd('.');
            sb.AppendLine("A NEW CONVERSATION WITH YOUR RULER BEGINS: " + why + ".");
            sb.AppendLine("From here on this conversation is your memory: your ruler's every message, your every answer and what you looked up stay in it until your next handover. "
                          + "Each later message brings only what is new (see \"How you are asked\" in your instructions).");
            sb.AppendLine();
            string handover = NewestHandover(memDir, hours, out string date, chat);
            if (handover != null)
            {
                sb.AppendLine("YOUR HANDOVER (written by you, as of " + date + ")");
                sb.AppendLine(handover.Trim());
            }
            else sb.AppendLine("(No handover yet: this is your first conversation in this campaign. The conversation in this save so far, your chronicle and the report below are your memory.)");
            sb.AppendLine();
            // the conversation that wrote the handover took that answer for given
            if (_talk.Unsent != null) sb.AppendLine(_talk.Unsent).AppendLine();
            string past = PastTalk.OpeningLine(memDir, _talk.Past);
            if (past != null) sb.AppendLine(past).AppendLine();
            List<string> receipts = Receipts(Path.Combine(_c.ChannelDir, "receipts.log"), OpeningReceipts, null, out string newest);
            if (newest != null) _talk.Sent[ReceiptKey] = newest;
            string chronicle = string.Join("\n\n", new[] { ChronicleIndex(_c.ChannelDir), OtherTalksNote(_c.ChannelDir) }.Where(x => x != null));
            string pac = Str(chat["party_ai"]);
            if (pac != null && pac.Trim().Length > 0) Room.ShownIn(_talk, "PARTY AI CONTROLS NOW", pac.Trim(), hours, false);
            sb.Append(Message(chat, ReadHistory(Path.Combine(memDir, "chat.jsonl"), HistoryLines), OpeningReport(_talk, report, hours), receipts, chronicle, _talk));
            return sb.ToString();
        }

        /// <summary>A later message of the conversation: only what is new since the last answer, and the report less what the conversation already holds.</summary>
        internal string Later(JsonObject chat, string report, string carried, double hours)
        {
            var sb = new StringBuilder();
            if (carried != null) sb.AppendLine(carried).AppendLine();
            if (_talk.Unsent != null) sb.AppendLine(_talk.Unsent).AppendLine();   // an answer of its that never reached me (Give)
            string library = Room.ReadShared(Path.Combine(_c.ChannelDir, "tools.txt"));
            string own = library != null ? Room.OwnToolsChange(_talk, library) : null;
            if (own != null) sb.AppendLine(own).AppendLine();
            // the instructions and the order library as they stand now, against what this conversation knows (war room 0.19.2)
            if (_talk.Started)
            {
                string nowFile = SystemFile(_talk.Routes);
                string told = Room.InstructionsChange(_talk, nowFile, _systemHash, _logDir, Say);
                if (told != null) sb.AppendLine(told).AppendLine();
            }
            Middle(sb, chat, NewReceipts(Path.Combine(_c.ChannelDir, "receipts.log")), "WHAT BECAME OF ORDERS SINCE YOUR LAST ANSWER (receipts.log, newest last)", "- Nothing new.");
            bool wake = IsWatchMessage(chat);
            if (wake)
            {
                sb.AppendLine("THE REALM NOW (only what has to do with what woke you; the whole report of this hour is report.txt)");
                sb.Append(WakeReport(_talk, report, hours, IdsIn(chat))).AppendLine();
            }
            else
            {
                sb.AppendLine("THE REALM NOW (the report of the hour, less what this conversation holds: a section exactly as you last saw it is one line, and the big lists come whole every few hours; "
                              + "the whole report of this hour is report.txt)");
                sb.Append(SlimReport(_talk, report, hours)).AppendLine();
            }
            string index = wake ? null : ChronicleIndex(_c.ChannelDir);
            if (index != null) sb.AppendLine(index).AppendLine();
            string pac = wake ? null : Str(chat["party_ai"]);
            if (pac != null && pac.Trim().Length > 0) sb.AppendLine(Room.ShownIn(_talk, "PARTY AI CONTROLS NOW", pac.Trim(), hours, true)).AppendLine();
            WatchBlocks(sb, chat, _talk, hours);   // war room 0.27.0
            Words(sb, chat);
            return sb.ToString();
        }

        /// <summary>The key under which the conversation keeps the last line of receipts.log it was shown.</summary>
        private const string ReceiptKey = "#receipts";

        /// <summary>The receipts after the last line of receipts.log this conversation was shown (the newest few when it knows of none), and the file's last line kept.</summary>
        private protected List<string> NewReceipts(string file)
        {
            _talk.Sent.TryGetValue(ReceiptKey, out string last);
            List<string> receipts = Receipts(file, last != null ? LaterReceipts : OpeningReceipts, last, out string newest);
            if (newest != null) _talk.Sent[ReceiptKey] = newest;
            return receipts;
        }

        /// <summary>The message had no answer that counts, so its receipts are not told yet: the next one brings them again (Dec 30), after the line shown before it (null: none).</summary>
        private void ReceiptsNotTold(string shown)
        {
            if (shown != null) _talk.Sent[ReceiptKey] = shown;
            else _talk.Sent.Remove(ReceiptKey);
        }

        /// <summary>The whole report for an opening, each section kept as shown (so later messages can shorten it) and the chronicle's lines marked as seen.</summary>
        internal static string OpeningReport(Talk talk, string report, double hours)
        {
            var sb = new StringBuilder();
            foreach (KeyValuePair<string, string> b in Room.Blocks(report))
            {
                if (b.Key == null) { sb.AppendLine(b.Value.TrimEnd()).AppendLine(); continue; }
                if (Room.Key(b.Key).StartsWith("RECENT HISTORY", StringComparison.Ordinal))
                    foreach (string l in b.Value.Replace("\r", "").Split('\n')) if (l.Trim().Length > 0) talk.Static.Add("h:" + Room.Hash(l.Trim()));
                sb.AppendLine(Room.ShownIn(talk, b.Key, b.Value, hours, false)).AppendLine();
            }
            return sb.ToString().TrimEnd() + "\n";
        }

        /// <summary>
        /// The report for a later message: a big list shown within its hours becomes a line (changed or not); the chronicle's recent history only its lines not yet shown;
        /// any other section whole, or in a line when exactly as last shown, its rule paragraphs once a conversation.
        /// </summary>
        internal static string SlimReport(Talk talk, string report, double hours)
        {
            var sb = new StringBuilder();
            foreach (KeyValuePair<string, string> b in Room.Blocks(report))
            {
                string head = b.Key, body = b.Value;
                if (head == null) { sb.AppendLine(body.TrimEnd()).AppendLine(); continue; }
                string key = Room.Key(head);
                if (key.StartsWith("RECENT HISTORY", StringComparison.Ordinal))
                {
                    List<string> fresh = body.Replace("\r", "").Split('\n').Select(l => l.TrimEnd()).Where(l => l.Trim().Length > 0 && talk.Static.Add("h:" + Room.Hash(l.Trim()))).ToList();
                    sb.AppendLine(fresh.Count == 0 ? head + ": nothing new since your last message." : head + " (only its lines new since your last message)\n" + string.Join("\n", fresh)).AppendLine();
                    continue;
                }
                KeyValuePair<string, double> every = BigLists.FirstOrDefault(kv => key.StartsWith(kv.Key, StringComparison.Ordinal));
                if (every.Key != null && talk.SentAt.TryGetValue(key, out double at) && !double.IsNaN(hours) && !double.IsNaN(at) && hours - at < every.Value)
                {
                    bool same = talk.Sent.TryGetValue(key, out string was) && was == Room.Hash(body.Trim());
                    string ago = Math.Max(0, Math.Round(hours - at)).ToString("0", CultureInfo.InvariantCulture);
                    sb.AppendLine(same ? head + ": as in your last message that showed it."
                                       : head + ": changed since you saw it " + ago + " hours ago; the whole of it as of this hour is in report.txt (read the part you need).").AppendLine();
                    continue;
                }
                sb.AppendLine(Room.ShownIn(talk, head, body, hours, true)).AppendLine();
            }
            return sb.ToString().TrimEnd() + "\n";
        }

        // ---------- the report for a message without words of the ruler's (Dec 25) ----------

        /// <summary>The parts of the report such a message has whole: where the realm stands in a line or two, the ruler himself, and the fights going on.</summary>
        private static readonly string[] WakeWhole = { "REPORT FOR", "SITUATION", "YOUR RULER", "SIEGES AND BATTLES" };
        internal const int WakeLines = 12;
        private static readonly Regex IdRule = new Regex(@"\b[A-Za-z]+(?:_[A-Za-z0-9]+)+\b", RegexOptions.CultureInvariant);

        /// <summary>The ids of lords, armies and holdings that what woke it names: in the watches' news, in the watches these come from, and in the orders refused.</summary>
        internal static HashSet<string> IdsIn(JsonObject chat)
        {
            var ids = new HashSet<string>(StringComparer.Ordinal);
            void From(string text) { foreach (Match m in IdRule.Matches(text ?? "")) ids.Add(m.Value); }
            List<string> news = (chat["watch_news"] as JsonArray)?.Select(Str).Where(x => x != null).ToList() ?? new List<string>();
            foreach (string l in news) From(l);
            foreach (JsonNode l in chat["refused"] as JsonArray ?? new JsonArray()) From(Str(l));
            // a watch's own line under YOUR WATCHES has what its names stand for
            foreach (string l in (Str(chat["watches"]) ?? "").Replace("\r", "").Split('\n'))
                if (l.StartsWith("- ", StringComparison.Ordinal) && news.Any(n => n.Contains("\"" + l.Substring(2).Split(' ', ':')[0] + "\"", StringComparison.Ordinal))) From(l);
            return ids;
        }

        /// <summary>
        /// The report for a message from its watches or about refused orders: until Dec 25 it had nearly all of it, 86,000 letters on average for an answer of a sentence or two. Now the
        /// ruler, the fights and what names those that woke it; the other parts are named, to be read in report.txt when the answer needs them. What is left out is not marked as shown, so the
        /// ruler's next words bring it as they would have.
        /// </summary>
        internal static string WakeReport(Talk talk, string report, double hours, HashSet<string> ids)
        {
            var sb = new StringBuilder();
            var left = new List<string>();
            foreach (KeyValuePair<string, string> b in Room.Blocks(report))
            {
                if (b.Key == null) { sb.AppendLine(b.Value.TrimEnd()).AppendLine(); continue; }
                string key = Room.Key(b.Key);
                if (WakeWhole.Any(w => key.StartsWith(w, StringComparison.Ordinal))) { sb.AppendLine(Room.ShownIn(talk, b.Key, b.Value, hours, true)).AppendLine(); continue; }
                List<string> lines = b.Value.Replace("\r", "").Split('\n').Select(l => l.TrimEnd()).Where(l => l.Length > 0 && IdRule.Matches(l).Any(m => ids.Contains(m.Value))).ToList();
                if (lines.Count == 0) { left.Add(key); continue; }
                sb.AppendLine(b.Key + " (only the lines on what woke you" + (lines.Count > WakeLines ? ", " + WakeLines + " of " + lines.Count : "") + ")");
                foreach (string l in lines.Take(WakeLines)) sb.AppendLine(l);
                sb.AppendLine();
            }
            if (left.Count > 0) sb.AppendLine("Not shown, all of it in report.txt: " + string.Join("; ", left) + ". PARTY AI CONTROLS comes with your ruler's words.");
            return sb.ToString().TrimEnd() + "\n";
        }

        // ---------- the conversation's calls ----------

        /// <summary>
        /// One call in the conversation: begun under a new session (the first) or resumed, with the instructions and tools it began with, its one effort and thinking cap,
        /// the one-hour cache and Claude Code's compaction off. A call that stalls or runs away is asked once more. The conversation's size is kept after each.
        /// </summary>
        private protected CallResult Converse(string prompt, string kind, int n, double hours, out string folder, CancellationToken cancel = default)
        {
            prompt = Headed(prompt);
            bool fresh = !_talk.Started;
            RouteTool routes = Routes(_campaign, _realm, n);
            if (fresh)
            {
                _talk.SessionId = Guid.NewGuid().ToString();
                _talk.Routes = routes != null;
                _talk.PastTool = _talk.Past.Count > 0;
                _talk.SystemFile = SystemFile(_talk.Routes);
                _talk.SystemHash = _systemHash;
                _talk.StartedHours = hours;
                _talk.StartedWall = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                _talk.StartedWhy = _talk.NextWhy ?? "";
                _talk.OwnTools = Room.OwnToolNames(Room.ReadShared(Path.Combine(_c.SharedDir, "tools.txt")) ?? "");
                _talk.ToldHash = null;
                _talk.Save();
            }
            else if (_talk.SystemFile == null || !File.Exists(_talk.SystemFile))
            {
                _talk.SystemFile = SystemFile(_talk.Routes);
                if (_systemHash != _talk.SystemHash) Say("Continuous: the instructions this conversation began with are gone and their text has changed since; the next call writes the conversation into the cache again.");
                _talk.SystemHash = _systemHash;
            }
            // the same tools in every call: none when the conversation began without them
            if (!_talk.Routes) routes = null;
            else if (routes == null) Say("Continuous: the questions are not ready now; this call goes without them, so the conversation is written into the cache again.");
            // 0.18.9: its earlier conversations word for word, when it began with some (on their own when the way-finding questions are not offered)
            if (_talk.PastTool && _talkDir != null)
            {
                routes ??= new RouteTool(RouteTool.DefaultRoot(), _logDir, _campaign, _realm, n, _c.IsFront ? "front" : "chat") { ChannelDir = _c.SharedDir, BookOnly = true };
                routes.PastMem = _talkDir;
                routes.PastIds = _talk.Past;
            }
            folder = Path.Combine(_logDir, "calls", DateTime.Now.ToString("yyyyMMdd"), DateTime.Now.ToString("HHmmss") + (_c.IsFront ? "-front-" : "-") + kind + "-" + n);
            Directory.CreateDirectory(folder);
            Disk.Record(Path.Combine(folder, "prompt.txt"), prompt);
            // a conversation taken back to an earlier save (0.18.7) resumes the old session just after its checkpoint, as the new session
            bool fork = !fresh && _talk.ForkFrom != null && _talk.ForkAt != null;
            if (!fresh && !fork) { _talk.SinceCheckpoint = true; _talk.Save(); }   // 0.18.8: whatever this call leaves in the conversation is past the last checkpoint
            if (!fresh && _talkDir != null) KeptTalk.Ensure(_talkDir, fork ? _talk.ForkFrom : _talk.SessionId, _c.SharedDir, Say);   // 0.18.10: put back if Claude Code deleted it
            CallResult Call() => Claude.Run(_claude, _talk.SystemFile, prompt, _c.ContinuousModel, _c.ContinuousEffort, _c.SharedDir, _c.Lookups, _c.ContinuousTimeoutSeconds, _c.ContinuousThinkingCap,
                                      fork ? _talk.ForkFrom : _talk.SessionId, !fresh, cancel, tools: routes, env: Room.ContinuousEnv, stallSeconds: kind.StartsWith("handover", StringComparison.Ordinal) ? Claude.HandoverStallSeconds : 0,
                                      forkAt: fork ? _talk.ForkAt : null, forkTo: fork ? _talk.SessionId : null);
            CallResult r = Call();
            // a stall or a runaway asked once more (0.18); Dec 7 (KNOWN-FAULTS 20): a call that died or ended in Claude Code's own error asked again at once, twice at most, from just
            // after the last message the conversation reached, its error output kept in the call's folder (Room.RetryWanted, RetryFrom, KeepFailure)
            double lost = 0;
            int attempt = 1;
            for (; !r.Ok && Room.RetryWanted(r, attempt); attempt++)
            {
                Room.KeepFailure(folder, attempt, r);
                Say(kind + " #" + n + ": the call " + (r.Runaway ? "ran away" : r.Stalled ? "stalled" : "failed (" + (r.Error ?? "").Split('\n')[0] + ")") + " after " + r.Seconds.ToString("0", CultureInfo.InvariantCulture) + " s; asking again.");
                lost += r.Seconds;
                Room.RetryFrom(_talk, fresh, ref fork, Say);
                _talk.Save();
                if (!r.Stalled && !r.Runaway && Room.RetryPauseMs > 0) Thread.Sleep(Room.RetryPauseMs);
                r = Call();
            }
            if (!r.Ok) Room.KeepFailure(folder, attempt, r);
            r.Seconds += lost;
            _lastMaps = routes?.MapsAsked ?? 0;   // war room 0.27.0
            Disk.Record(Path.Combine(folder, kind.EndsWith("retry", StringComparison.Ordinal) ? "raw-retry.jsonl" : "raw.jsonl"), r.Raw ?? "");
            Room.KeepThinking(folder, r);
            // a resumed session's cost as Claude Code reports it is the session's running total: this call's own is what it added
            if (r.Cost > 0)
            {
                double total = r.Cost;
                r.Cost = total >= _talk.CostSoFar - 1e-9 ? total - _talk.CostSoFar : total;
                _talk.CostSoFar = total;
            }
            if (Reached(r))
            {
                _talk.Started = true;
                _talk.Messages++;
                if (fork) _talk.ForkFrom = _talk.ForkAt = null;
                if (r.LastUuid != null && !kind.StartsWith("handover", StringComparison.Ordinal)) _lastUuid = r.LastUuid;
                long size = r.LastContext > 0 ? r.LastContext : r.InTokens + r.CacheRead + r.CacheWrite + r.OutTokens;
                if (size > 0) _talk.Tokens = size;
                Room.NoteReached(_talk, r, fresh);
            }
            _talk.Save();
            if (_talkDir != null) KeptTalk.Keep(_talkDir, _talk.SessionId, Say);   // 0.18.10: the agent's own copy, brought up to date
            _lastCallEnded = DateTime.Now;
            return r;
        }

        /// <summary>A message as it goes out: a front's says in its first line which conversation it is.</summary>
        private protected virtual string Headed(string prompt) => prompt;

        private protected static bool Reached(CallResult r) => r.Ok || (r.Raw != null && r.Raw.Contains("\"type\":\"assistant\""));

        // ---------- the campaign's conversation, and a reload ----------

        /// <summary>
        /// The conversation of the message's campaign. A new load of the game at or after the hour the conversation reached carries it on (told, when it had begun); a
        /// load of an earlier save sets aside the handovers written after that save's hour and begins a new conversation, told why.
        /// </summary>
        internal string EnsureTalk(string memDir, JsonObject chat, double hours)
        {
            if (_talk == null || !string.Equals(_talkDir, memDir, StringComparison.OrdinalIgnoreCase))
            {
                _talk = Talk.Load(memDir);
                _talkDir = memDir;
                Say("Memory of campaign " + Path.GetFileName(memDir) + ": " + (_talk.Started ? "its conversation holds " + _talk.Tokens.ToString("N0", CultureInfo.InvariantCulture) + " tokens" : "no conversation yet") + ".");
            }
            string loadId = Str(chat["load_id"]);
            if (string.IsNullOrEmpty(loadId) || loadId == _talk.LoadId) return null;
            _talk.AfterHandover = false;
            double loadedAt = Hours(chat["loaded_at"]), point = !double.IsNaN(loadedAt) ? loadedAt : hours;
            // 0.18.10: the agent's own copies of every conversation this campaign's memory names; 0.18.9: the earlier conversations this save's history holds, kept word for word (a handover's copy not made yet is made now)
            KeptTalk.KeepAll(memDir, _talk, out _, Say);
            PastTalk.Mend(memDir, Say);
            _talk.Past = PastTalk.Visible(memDir, SaveHistory(chat), point);
            _talk.Save();
            bool known = !double.IsNaN(_talk.LastHours);
            // 0.18.8: something was sent after the last checkpoint (a message unanswered, a handover that never came): that is past the save too, so back to the checkpoint
            if (known && !double.IsNaN(point) && point >= _talk.LastHours - 0.5 && _talk.SinceCheckpoint && _talk.RollBack(SaveHistory(chat), point, out string kept))
            {
                _talk.LoadId = loadId;
                _talk.LastHours = point;
                _talk.Save();
                Say("Memory: the game was loaded again at " + Program.When(point) + "; what the conversation was sent after its answer of " + kept + " is taken out, and it carries on from that answer.");
                return "THE GAME WAS LOADED AGAIN at " + Program.When(point) + ". This conversation has been taken back to just after your answer of " + kept + ": anything sent after it did not happen in this game.";
            }
            if (_talk.AfterHandover)
            {
                // the last mark was a handover: the next message begins the conversation that follows it
                _talk.LoadId = loadId;
                _talk.LastHours = point;
                _talk.Save();
                return null;
            }
            // a save of another game than the one this conversation is of, though it is later by its hour: not carried on (Dec 30). It is this one's when it came through the session the conversation
            // was in last, or through that of its last answer
            List<KeyValuePair<string, double>> before = SaveHistory(chat);
            bool elsewhere = known && !double.IsNaN(point) && point >= _talk.LastHours - 0.5 && _talk.HeldBy(before) == false && !Memory.InHistory(before, _talk.LoadId, _talk.LastHours - 0.5);
            if (!elsewhere && (!known || double.IsNaN(point) || point >= _talk.LastHours - 0.5))
            {
                _talk.LoadId = loadId;
                _talk.Save();
                if (!_talk.Started || !known) return null;
                string at = double.IsNaN(point) ? "the hour this conversation reached" : Program.When(point);
                Say("Memory: the game was loaded again at " + at + ", where the conversation left off; it carries on.");
                return "THE GAME WAS LOADED AGAIN at " + at + ", where this conversation left off. Your orders in force carry on as the report says.";
            }
            int set = VoidHandoversAfter(memDir, point);
            // the campaign's one conversation, taken back to just where it stood at the save (0.18.7); a new one only when the save is older than it
            if (_talk.RollBack(SaveHistory(chat), point, out string back))
            {
                _talk.LoadId = loadId;
                _talk.LastHours = point;
                _talk.Save();
                Say("Memory: an earlier save was loaded (" + Program.When(point) + "): the conversation goes back to its answer of " + back + " (" + _talk.Tokens.ToString("N0", CultureInfo.InvariantCulture) + " tokens) and carries on from there.");
                return (elsewhere ? "THE GAME WAS LOADED FROM A SAVE OF ANOTHER GAME than the one this conversation went on with, of " : "THE GAME WAS LOADED FROM AN EARLIER SAVE, of ") + Program.When(point) + ". This conversation has been taken back to where it stood then, just after your answer of " + back
                       + (elsewhere ? ": what it went on with is of the other game, and what you said and ordered between that answer and this save it no longer holds. Your orders in force are as the report says."
                                    : ": what was said, ordered and learned after that did not happen. Your orders in force are as they stood at that save.");
            }
            // the save's history last saw a handover (0.18.8): the next message begins the conversation that follows it, from it
            if (_talk.AfterHandover)
            {
                _talk.LoadId = loadId;
                _talk.LastHours = point;
                _talk.Save();
                Say("Memory: a save from after the handover of " + back + " was loaded: the next message begins a new conversation from it.");
                return null;
            }
            _talk.Unsent = null;   // of a game that did not happen
            _talk.Reset("the game was loaded from a save of " + Program.When(point) + (elsewhere ? ", of another game than the one your last conversation went on with, so what it held did not happen here" : ", earlier than your last conversation reached, so what it held after that day did not happen") + "; you begin from what you knew then");
            _talk.LoadId = loadId;
            _talk.LastHours = point;
            _talk.Save();
            Say("Memory: an earlier save was loaded (" + Program.When(point) + "): the next message begins a new conversation" + (set > 0 ? "; " + set + " handover" + (set == 1 ? "" : "s") + " written after that day set aside" : "") + ".");
            return null;
        }

        /// <summary>
        /// The newest handover of the campaign written at or before this hour and not set aside, or null when there is none. Throws when the list or that handover is there and can't be read:
        /// it counted as none (until Dec 25), so a new conversation began with no memory, or with an older one, and nothing said so.
        /// </summary>
        internal static string NewestHandover(string memDir, double hours, out string date, JsonObject chat = null)
        {
            date = "";
            foreach (JsonObject h in ReadHandovers(memDir).AsEnumerable().Reverse())
            {
                if (h["void"] is JsonValue v && v.TryGetValue(out bool off) && off) continue;
                double at = Hours(h["hours"]);
                if (!double.IsNaN(hours) && !double.IsNaN(at) && at > hours + 0.5) continue;
                if (!OfThisGame(h, chat)) continue;
                if (h["begun"] != null) return null;   // a front was handed over here: the handovers before it are of another one (FrontRoom)
                string file = Path.Combine(memDir, Str(h["file"]) ?? "");
                string text = Str(h["file"]) != null ? Disk.Read(file) : null;
                if (string.IsNullOrWhiteSpace(text)) continue;
                date = Str(h["date"]) ?? "";
                return text;
            }
            return null;
        }

        /// <summary>Sets aside the handovers written after this hour (a save from before them was loaded); how many.</summary>
        /// <summary>Was a handover, or a front's beginning, written in a session the loaded save came through? One from before Dec 30 doesn't say its session: it counts, as then.</summary>
        internal static bool OfThisGame(JsonObject h, JsonObject chat)
            => chat == null || SaveHistory(chat) is not List<KeyValuePair<string, double>> before || before.Count == 0 || Str(h["load"]) is not string load || load == Str(chat["load_id"]) || Memory.InHistory(before, load, Hours(h["hours"]));

        internal static int VoidHandoversAfter(string memDir, double hours)
        {
            List<JsonObject> all = ReadHandovers(memDir);
            int set = 0;
            foreach (JsonObject h in all)
            {
                double at = Hours(h["hours"]);
                bool off = h["void"] is JsonValue v && v.TryGetValue(out bool b) && b;
                if (!off && !double.IsNaN(at) && at > hours + 0.5) { h["void"] = true; set++; }
            }
            if (set > 0) Memory.Write(Path.Combine(memDir, HandoverList), string.Join("\n", all.Select(h => h.ToJsonString())) + "\n");
            return set;
        }

        /// <summary>A handover kept: its text as handover-(time).md in the campaign's memory folder, and its line in the list.</summary>
        internal static string KeepHandover(string memDir, string text, double hours, string date, string load = null)
        {
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture), name = "handover-" + stamp + ".md";
            for (int k = 2; File.Exists(Path.Combine(memDir, name)); k++) name = "handover-" + stamp + "-" + k + ".md";
            Disk.Write(Path.Combine(memDir, name), text + "\n");
            var line = new JsonObject { ["hours"] = double.IsNaN(hours) ? null : hours, ["date"] = date, ["load"] = load, ["file"] = name, ["written"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) };
            Disk.Append(Path.Combine(memDir, HandoverList), line.ToJsonString() + "\n");
            return name;
        }

        private protected static List<JsonObject> ReadHandovers(string memDir)
        {
            var list = new List<JsonObject>();
            string text = Disk.Read(Path.Combine(memDir, HandoverList));
            if (text == null) return list;
            foreach (string l in text.Split('\n'))
            {
                if (string.IsNullOrWhiteSpace(l)) continue;
                try { if (JsonNode.Parse(l) is JsonObject o) list.Add(o); }
                catch (JsonException) { }
            }
            return list;
        }

        // ---------- the handover ----------

        /// <summary>
        /// The moments of a handover: the ruler's own battle beginning (spare.txt fresh; the clock stands still), once the conversation holds compact_at_tokens; the game
        /// closing (its program gone, after it was seen running), once it holds compact_at_close_tokens and the conversation's cache is still warm.
        /// </summary>
        private protected void HandoverIfDue()
        {
            bool battle = SpareWord();
            bool closed = GameClosed();
            if (_talk == null || !_talk.Started) return;
            // Dec 7 (KNOWN-FAULTS 53): the conversation's growth past its opening, as the realm agents' (Room.HandoverTokens)
            long size = Room.HandoverTokens(_talk, _c, _talk.Tokens);
            if (battle && size >= _c.CompactAtTokens) Handover("your ruler's battle has begun, and the clock stands still while it lasts", _talk.Number);
            else if (closed && size >= _c.CompactAtCloseTokens && (DateTime.Now - _lastCallEnded).TotalMinutes < 55) Handover("your ruler has closed the game", _talk.Number);
        }

        /// <summary>The game has just said the ruler's own battle began (spare.txt), once each time; a word older than two minutes is let go.</summary>
        private bool SpareWord()
        {
            string file = Path.Combine(_c.SharedDir, "spare.txt");
            try
            {
                if (!File.Exists(file)) return false;
                DateTime written = File.GetLastWriteTimeUtc(file);
                if (written == _spareWord) return false;
                _spareWord = written;
                return (DateTime.UtcNow - written).TotalSeconds <= Room.SpareFreshSeconds;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        /// <summary>The game's program has gone, having been seen running by this war room: true once. Looked at every five seconds.</summary>
        private bool GameClosed()
        {
            if ((DateTime.Now - _gameLooked).TotalSeconds < 5) return false;
            _gameLooked = DateTime.Now;
            if (Room.GameRunning()) { _gameSeen = true; return false; }
            if (!_gameSeen) return false;
            _gameSeen = false;
            Say("Continuous: the game has been closed.");
            return true;
        }

        /// <summary>
        /// "WarRoom handover --dir (lieutenant) [--why text]" (0.19): the lieutenant writes its handover now, in the campaign of the ruler's newest words, and its conversation ends, so his
        /// next message begins a new one from it under the instructions as they stand then. Run with the war room stopped. 0 when it was written, or there was nothing to hand over.
        /// </summary>
        internal int HandoverNow(string why)
        {
            JsonObject chat = ReadChat(_c.ChannelDir);
            if (chat == null) { Say("Handover: no words from the ruler yet, so there is no conversation to hand over."); return 0; }
            string campaign = Str(chat["campaign"]);
            string memDir = Path.Combine(_c.MemoryDir, Safe(campaign ?? "unknown"));
            if (!Directory.Exists(memDir)) { Say("Handover: no memory for campaign " + campaign + "."); return 0; }
            _campaign = campaign;
            _realm = Str(chat["realm"]);
            EnsureTalk(memDir, chat, Hours(chat["hours"]));
            if (_talk == null || !_talk.Started) { Say("Handover: no conversation under way, so the ruler's next message begins a new one anyway."); return 0; }
            return Handover(why, _talk.Number) ? 0 : 1;
        }

        /// <summary>The report's sections the handover's part on orders takes: the orders in force and every lord's doing now.</summary>
        private static readonly string[] FactSections = { "YOUR ORDERS IN FORCE", "YOUR LORDS AND ARMIES" };

        /// <summary>
        /// The lieutenant writes its handover in the conversation, in the shape its instructions give; it is kept in the campaign's memory folder with its hour, and the
        /// conversation ends: the ruler's next message begins a new one from it. True when it was written.
        /// </summary>
        internal bool Handover(string why, int n)
        {
            if (_talk == null || !_talk.Started || _talkDir == null) return false;
            if (NotItsGame() is string other)
            {
                Say("Handover: put off, NOT ASKED for: " + other + ", so the report here may be another game's. The conversation carries on.");
                return false;
            }
            // paid for only when it could be kept (Dec 25): with its list held, every message past the ceiling paid for one
            if (Disk.CannotAdd(Path.Combine(_talkDir, HandoverList)) is string held)
            {
                Say("Handover: put off, NOT ASKED for: it could not be kept now (" + held.TrimEnd('.') + "). The conversation carries on.");
                return false;
            }
            DateTime began = DateTime.Now;
            string report = Room.ReadShared(Path.Combine(_c.ChannelDir, "report.txt")) ?? "";
            string date = ReportDate(report) ?? Str(ReadChat(_c.ChannelDir)?["date"]) ?? "";
            double hours = _talk.LastHours;
            long before = _talk.Tokens;
            string prompt = HandoverRequest(why, date, report);
            Say("Handover (" + why + "): the conversation holds " + before.ToString("N0", CultureInfo.InvariantCulture) + " tokens...");
            CallResult r = Converse(prompt, "handover", n, hours, out string folder);
            string text = r.Ok ? Room.HandoverText(r.Text) : null;
            bool retried = false;
            if (text == null && r.Ok)
            {
                retried = true;
                CallResult r2 = Converse("That is not a handover in the shape your instructions give. Write it again: plain text beginning with HANDOVER, every part in it.", "handover-retry", n, hours, out _);
                text = r2.Ok ? Room.HandoverText(r2.Text) : null;
                r.Seconds += r2.Seconds;
                r.OutTokens += r2.OutTokens;
                r.Cost += r2.Cost;
            }
            // the conversation ends only with its handover written (Dec 23): refused, it carries on
            bool kept = text != null && Disk.Keep("The handover", () => KeepHandover(_talkDir, text, hours, date, _talk.LoadId));
            string refused = text != null && !kept ? "its file could not be written" : null;
            if (kept)
            {
                Disk.Record(Path.Combine(folder, "handover.md"), text + "\n", new UTF8Encoding(false));
                string ended = _talk.SessionId;
                _talk.MarkHandover(hours, date, _talk.LoadId, why.TrimEnd('.'), ended);
                PastTalk.KeepEnded(_talk, _talkDir, ended, hours, date, _talk.LoadId, why.TrimEnd('.'), Say);
                _talk.Reset("your last conversation ended with the handover below (" + why.TrimEnd('.') + ", " + date + ")");
            }
            double seconds = (DateTime.Now - began).TotalSeconds;
            Log(new
            {
                kind = "handover", continuous = true, at = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture), chat = n, when = date, why, model = _c.ContinuousModel,
                effort = _c.ContinuousEffort, thinking_cap = _c.ContinuousThinkingCap, ok = kept, retried, seconds = Math.Round(seconds, 2), call_seconds = Math.Round(r.Seconds, 2),
                tokens_in = r.InTokens, tokens_out = r.OutTokens, thinking = r.Thinking, cache_read = r.CacheRead, cache_write = r.CacheWrite, cache_write_1h = r.CacheWrite1h, cost_usd_list = r.Cost,
                conversation_tokens = before, handover_words = Room.Words(text), campaign = _campaign, folder, problem = kept ? null : r.Error ?? refused ?? "no handover in its answer"
            });
            Say(kept ? "Handover written (" + Room.Words(text) + " words, " + seconds.ToString("0", CultureInfo.InvariantCulture) + " s); the ruler's next message begins a new conversation from it."
                     : "Handover: NOT WRITTEN (" + (r.Error ?? refused ?? "no handover in its answer") + "); the conversation carries on.");
            return kept;
        }

        /// <summary>What it is asked for its handover: what the next conversation will hold without it, and the game's own list of its orders.</summary>
        private protected virtual string HandoverRequest(string why, string date, string report)
        {
            var facts = new List<string>();
            foreach (KeyValuePair<string, string> b in Room.Blocks(report))
                if (b.Key != null && FactSections.Any(f => Room.Key(b.Key).StartsWith(f, StringComparison.Ordinal))) facts.Add((b.Key + "\n" + b.Value.TrimEnd()).Trim());
            string pac = Str(ReadChat(_c.ChannelDir)?["party_ai"]);
            if (pac != null && pac.Trim().Length > 0) facts.Add("PARTY AI CONTROLS NOW\n" + pac.Trim());
            return "WRITE YOUR HANDOVER NOW: " + why.TrimEnd('.') + ". This conversation ends with it. Your ruler's next message begins a new conversation that holds only your instructions, "
                   + "this handover, the latest lines of your conversation with him in this save (the whole of it is conversation.txt), what became of your orders lately and the realm's report "
                   + "of the hour, so put in it everything you will need that those do not hold (this conversation stays readable word for word through the past question, but keep at hand "
                   + "what you will need). Write it as \"Your handover\" in your instructions says, in its parts and in your own voice, "
                   + "as plain text beginning with the word HANDOVER and the date (" + date + "). No JSON and no orders: your orders in force carry on as they are."
                   + HandoverFacts(facts, date);
        }

        private protected static string HandoverFacts(List<string> facts, string date) => facts.Count == 0 ? ""
            : " Write the part on orders in force from the game's own list below (as of " + (date.Length > 0 ? date : "its last report") + "), adding what only you know: why each lord has his order and what would end it.\n\n" + string.Join("\n\n", facts) + "\n";

        /// <summary>The date on the report's first line ("SITUATION AT Summer 20, 1087, 22:00 (refreshed ...)"), or null.</summary>
        internal static string ReportDate(string report)
        {
            string first = (report ?? "").Replace("\r", "").Split('\n').FirstOrDefault(l => l.StartsWith("SITUATION AT ", StringComparison.Ordinal));
            if (first == null) return null;
            string d = first.Substring("SITUATION AT ".Length);
            int b = d.IndexOf(" (", StringComparison.Ordinal);
            return (b > 0 ? d.Substring(0, b) : d).Trim();
        }

        /// <summary>The save's history as the message carries it (save_history.before, module 0.18.5): the game's sessions its world lived through, each to its hour; null without one.</summary>
        internal static List<KeyValuePair<string, double>> SaveHistory(JsonObject chat)
        {
            if (chat?["save_history"] is not JsonObject h || h["before"] is not JsonArray steps) return null;
            var list = new List<KeyValuePair<string, double>>();
            foreach (JsonNode st in steps) list.Add(new KeyValuePair<string, double>(st?["load"] is JsonValue lv && lv.TryGetValue(out string l) ? l : null, Hours(st?["until"])));
            return list;
        }

        /// <summary>An in-game hour from a message's field: NaN when it is missing or not a number.</summary>
        private protected static double Hours(JsonNode n)
        {
            if (n is JsonValue v)
            {
                if (v.TryGetValue(out double d)) return d;
                if (v.TryGetValue(out long l)) return l;
                if (v.TryGetValue(out int i)) return i;
            }
            return double.NaN;
        }

        // ---------- for the self-test ----------

        internal Talk TalkNow => _talk;
        internal void UseForTest(Talk t, string dir) { _talk = t; _talkDir = dir; }
    }
}
