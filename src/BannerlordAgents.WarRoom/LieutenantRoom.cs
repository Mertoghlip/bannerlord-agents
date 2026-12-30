using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace BannerlordAgents.WarRoom
{
    /// <summary>
    /// The player's lieutenant's war room (0.10): instead of pokes it answers the player, who types to it in the campaign map's
    /// chat box (the bridge's Lieutenant writes each message as chat.json in the channel). Each answer is one fresh call: the
    /// lieutenant's instructions and the order library as the system prompt; as the message the conversation so far (its
    /// memory, memory\(campaign)\chat.jsonl), what became of its orders lately (receipts.log), the proposal waiting for the
    /// player's answer if any, the realm's report of the hour (report.txt, which says where the player's own party is), and
    /// the player's words. It can read its look-ups and ask the same questions as an agent (the way, battle odds, can catch,
    /// roads in). The answer goes to orders\chat-N.json: "say" (a few words for the chat box), "propose" (orders it would give),
    /// "carry_out" with "orders" (what the player has just agreed to), "drop" (the proposal is off), "detail" (a longer text,
    /// shown in a window that pauses the game). The war room adds "pending_chat", the waiting proposal's number from chat.json,
    /// so the bridge carries out only orders that answer a proposal (the player's yes), whatever the answer says.
    /// Since 0.11.1 the conversation is the save's, kept by the bridge (chat.json's "history", the whole in conversation.txt), not
    /// this room's memory, which is still written as a log; and each message has PARTY AI CONTROLS NOW (chat.json's "party_ai").
    /// </summary>
    internal partial class LieutenantRoom
    {
        private protected readonly Config _c;
        private protected readonly string _claude, _logDir;
        private int _lastAnswered = -1;
        private protected string _systemHash;
        private string _systemFile, _routesWhy;
        private static readonly object LogGate = new object();

        /// <summary>The exchanges of the conversation put in each message.</summary>
        public const int HistoryLines = 14;

        public LieutenantRoom(Config c, string logDir = null)
        {
            _c = c;
            _claude = Claude.Find(c.ClaudePath);
            _logDir = logDir ?? (!string.IsNullOrWhiteSpace(c.LogDir) ? c.LogDir.Trim() : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BannerlordAgents", "logs", "warroom-lieutenant"));
            Directory.CreateDirectory(_logDir);
            if (!c.IsFront) Disk.Say = Say;
        }

        public virtual int Run(CancellationToken stop)
        {
            Thread front = FrontRoom.Beside(_c, _logDir, stop);   // a front in its hands has a conversation and a thread of its own (FrontRoom)
            Say("Lieutenant " + typeof(LieutenantRoom).Assembly.GetName().Version + ": answering the player's words in " + _c.ChannelDir);
            if (_c.Continuous) SayContinuous();
            else
                Say("Model " + _c.Model + ", effort " + _c.Effort + ", " + (_c.ThinkingCap > 0 ? "thinking up to " + _c.ThinkingCap + " tokens" : "thinking as long as it needs") + ", "
                    + (_c.TimeoutSeconds > 0 ? "at most " + _c.TimeoutSeconds + " s a call" : "no time limit") + ", Claude Code at " + _claude);
            _lastAnswered = LastAnsweredOnDisk(_c.ChannelDir);
            int said = -2;
            while (!stop.IsCancellationRequested)
            {
                try
                {
                    JsonObject chat = ReadChat(_c.ChannelDir);
                    int n = chat != null ? (int)Num(chat["number"]) : -1;
                    if (chat != null && n > _lastAnswered)
                    {
                        if (LeftBehind(chat) is string since)
                        {
                            Say("Message #" + n + ": passed by, NOT ANSWERED: " + since + ", so no answer to it would count.");
                            _lastAnswered = n;
                            continue;
                        }
                        // whatever went wrong: a front's conversation runs in this program too, and isn't to end with this one (Dec 30: only errors of files and of reading an answer were caught)
                        try { Answer(chat); }
                        catch (Exception e)
                        {
                            // an answer already out stands: a second file for the same message would take its place, or be read after it
                            if (_given == n) Say("Message #" + n + ": its answer reached the game, but not all that follows it was done (" + e.Message + ").");
                            else
                            {
                                Say("Message #" + n + ": could not be answered (" + e.Message + ").");
                                Tell(n, new JsonObject { ["say"] = "(I could not answer that: " + e.Message + ")" });
                            }
                        }
                        _lastAnswered = n;
                        continue;
                    }
                    if (_c.Continuous)
                    {
                        try { HandoverIfDue(); }
                        catch (Exception e) { Say("Continuous: " + e.Message + "."); }
                    }
                    if (said != _lastAnswered) { Say("Waiting for the player's next words (last answered #" + _lastAnswered + (_talk != null && _talk.Started ? "; the conversation holds " + _talk.Tokens.ToString("N0", CultureInfo.InvariantCulture) + " tokens" : "") + ")."); said = _lastAnswered; }
                    SaveAgain();
                    stop.WaitHandle.WaitOne(200);
                }
                catch (Exception e)
                {
                    Say((Disk.Refused(e) ? "A file was refused (" : "Something went wrong (") + e.Message + "); the war room goes on.");
                    stop.WaitHandle.WaitOne(1000);
                }
            }
            front.Join(5000);
            Say("Stopped.");
            return 0;
        }

        /// <summary>One message of the player's, answered with one call.</summary>
        public virtual void Answer(JsonObject chat)
        {
            if (_c.Continuous) { AnswerContinuous(chat); return; }
            DateTime began = DateTime.Now, written = ChatWritten();
            int n = (int)Num(chat["number"]);
            string campaign = Str(chat["campaign"]), realm = Str(chat["realm"]), said = Str(chat["said"]) ?? "";
            int pending = chat["pending"] is JsonObject p ? (int)Num(p["chat"]) : -1;
            string memDir = Path.Combine(_c.MemoryDir, Safe(campaign ?? "unknown"));
            Directory.CreateDirectory(memDir);
            string historyFile = Path.Combine(memDir, "chat.jsonl");
            List<JsonObject> history = ReadHistory(historyFile, HistoryLines);
            string report = Room.ReadShared(Path.Combine(_c.ChannelDir, "report.txt")) ?? "(The realm's report is not written yet: the game writes it every in-game hour.)";
            CatchUp(chat, written);   // a message sent before the last answer had reached the game
            List<string> receipts = Receipts(Path.Combine(_c.ChannelDir, "receipts.log"), OpeningReceipts, null, out _);
            RouteTool routes = Routes(campaign, realm, n);
            string system = SystemFile(routes != null);
            string prompt = Message(chat, history, report, receipts, string.Join("\n\n", new[] { ChronicleIndex(_c.ChannelDir), OtherTalksNote(_c.ChannelDir) }.Where(x => x != null)));
            string folder = Path.Combine(_logDir, "calls", DateTime.Now.ToString("yyyyMMdd"), DateTime.Now.ToString("HHmmss") + "-chat-" + n);
            Directory.CreateDirectory(folder);
            if (_leftOut != null) prompt = _leftOut + "\n\n" + prompt;
            Disk.Record(Path.Combine(folder, "prompt.txt"), prompt);
            Say("Message #" + n + ": \"" + Short(said, 80) + "\": asking " + _c.Model + "...");
            CallResult r = Claude.Run(_claude, system, prompt, _c.Model, _c.Effort, _c.ChannelDir, _c.Lookups, _c.TimeoutSeconds, _c.ThinkingCap, tools: routes);
            if (!r.Ok && (r.Stalled || r.Runaway))
            {
                double lost = r.Seconds;
                r = Claude.Run(_claude, system, prompt, _c.Model, _c.Effort, _c.ChannelDir, _c.Lookups, _c.TimeoutSeconds, _c.ThinkingCap, tools: routes);
                r.Seconds += lost;
            }
            Disk.Record(Path.Combine(folder, "raw.jsonl"), r.Raw ?? "");
            JsonObject answer = null;
            if (r.Ok) _leftOut = null;   // read
            string problem = r.Ok ? ExtractAnswer(r.Text, out answer) : r.Error;
            if (answer == null && r.Ok)
            {
                CallResult r2 = Claude.Run(_claude, system, "Your answer could not be read: " + problem + ".\nHere it is:\n" + r.Text + "\n\nReply again with ONLY the JSON object, nothing before or after it.",
                                           _c.Model, "low", _c.ChannelDir, false, _c.TimeoutSeconds, 1000, tools: routes);
                problem = r2.Ok ? ExtractAnswer(r2.Text, out answer) : r2.Error;
                r.Seconds += r2.Seconds;
            }
            bool given = Give(chat, n, ref answer, pending, ref problem);
            Disk.Record(Path.Combine(folder, "answer.json"), answer.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            Room.KeepThinking(folder, r);
            if (given) Remember(historyFile, n, chat, answer);
            double seconds = (DateTime.Now - began).TotalSeconds;
            int proposed = (answer["propose"] as JsonArray)?.Count ?? 0, carried = answer["carry_out"] is JsonValue cv && cv.TryGetValue(out bool cb) && cb ? (answer["orders"] as JsonArray)?.Count ?? 0 : 0;
            Log(new
            {
                kind = "chat", at = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture), chat = n, campaign, realm, said, model = _c.Model, effort = _c.Effort,
                thinking_cap = _c.ThinkingCap, ok = problem == null, problem, seconds = Math.Round(seconds, 2), call_seconds = Math.Round(r.Seconds, 2), tokens_in = r.InTokens,
                tokens_out = r.OutTokens, thinking = r.Thinking, cache_read = r.CacheRead, cache_write = r.CacheWrite, cache_write_1h = r.CacheWrite1h, cost_usd_list = r.Cost, turns = r.Turns, proposed, carried, pending,
                ways_asked = routes?.Asked ?? 0, folder, run = Str(chat["run"]), arm = Str(chat["arm"]), system_hash = _systemHash, thinking_chars = r.ThinkingText.Length
            });
            Say("Message #" + n + ": answered in " + seconds.ToString("0.0", CultureInfo.InvariantCulture) + " s" + (proposed > 0 ? ", proposing " + proposed + " orders" : "")
                + (carried > 0 ? ", carrying out " + carried + " orders" : "") + (problem != null ? " (" + problem + ")" : "") + ".");
        }

        /// <summary>
        /// The orders waiting for the game's clock (0.15.2). Nov 6, test A1, the game paused from the load: with no word of them it took its orders for lost, and wrote all 80 and two
        /// whole tools again in every answer, 3.5 to 6.6 minutes each. Told, it took 33 s.
        /// </summary>
        private static void WaitingForClock(StringBuilder sb, JsonObject chat)
        {
            // what the loaded save did not hold (0.19.2): orders still waiting when it was made
            if (chat["not_in_save"] is JsonObject lost && Num(lost["orders"]) > 0)
            {
                int n = (int)Num(lost["orders"]);
                sb.AppendLine("ORDERS THE SAVE DID NOT HOLD");
                sb.AppendLine("This game was loaded from the save " + (Str(lost["save"]) ?? "") + ". When it was made, " + n + " of your orders had not started yet (the game gives orders only while its clock runs), "
                              + "so the save does not hold " + (n == 1 ? "it" : "them") + " and " + (n == 1 ? "it is" : "they are") + " not in force now, whatever this conversation says was given. Diplomatic acts and letters are counted with the orders. "
                              + "Look at what your ruler asked for and at the orders in force in the report, and give again what he still wants.");
                sb.AppendLine();
            }
            int orders = chat["orders_waiting"] != null ? (int)Num(chat["orders_waiting"]) : 0, answers = chat["answers_waiting"] != null ? (int)Num(chat["answers_waiting"]) : 0;
            if (orders <= 0) return;
            // a message sent before the last answer had reached the game counts only the orders of the answers before it, as they stood when it was sent; the last answer's have their own block
            bool unseen = chat["unseen"] is JsonObject;
            string which = orders + " order" + (orders == 1 ? "" : "s") + (unseen ? " you gave before that answer" : " of your last " + (answers > 1 ? answers + " answers" : "answer"))
                           + (unseen ? " had" : orders == 1 ? " has" : " have");
            sb.AppendLine("ORDERS WAITING FOR THE CLOCK");
            sb.AppendLine("The game gives orders a few at a time, and only while its clock runs; it stopped before reaching them, so " + (unseen ? "when your ruler sent the words below " : "") + which + " not started. Diplomatic acts and letters are counted with the orders. That is why they are not in force or in the receipts. Nothing is wrong with them. "
                          + "When the clock runs they start in the order you gave them, a later order for a lord replacing an earlier one (and a later gift from your ruler's purse to a lord, or a later order for grain of his, one that still waits). Do not give them again: give only what your ruler wants changed. "
                          + "A save made before they start does not hold them: if your ruler means to save, tell him to let the clock run until they are carried out.");
            sb.AppendLine();
        }

        /// <summary>
        /// My purse as it stood when I wrote (Dec 24), which gifts of my gold are paid from, and those agreed to that still wait for the clock. The report's YOUR PURSE has every clan's
        /// gold, but comes whole only once a day, and its hour can be older than my words. Nothing from a game that does not say.
        /// </summary>
        private static void Purse(StringBuilder sb, JsonObject chat)
        {
            if (chat["ruler_gold"] == null) return;
            sb.AppendLine("YOUR RULER'S PURSE");
            sb.AppendLine(((int)Num(chat["ruler_gold"])).ToString("N0", CultureInfo.InvariantCulture) + " gold when this message was sent (YOUR PURSE in report.txt has every clan's)."
                          + (Str(chat["gold_waiting"]) is string waiting ? " Not counted in it, gold from it that waits for the clock and leaves it by itself when it runs: " + waiting
                                                                         + ". Until then a new gift to one of these lords takes the place of his, so its amount is the new whole (20,000 more is the sum of both), and an amount of 0 takes his back; a new amount for a holding takes the place of the one that waits." : ""));
            if (Str(chat["building_gold"]) is string lies) sb.AppendLine("Set aside for building, out of the purse already: " + lies + ".");
            sb.AppendLine();
        }

        /// <summary>My grain as it stood when I wrote (Dec 30, the module's LieutenantGrain): what I have, what could go and what is on its way, and the orders for it that wait for the clock.</summary>
        private static void Grain(StringBuilder sb, JsonObject chat)
        {
            string grain = Str(chat["grain"]), waiting = Str(chat["grain_waiting"]);
            if (grain == null && waiting == null) return;
            sb.AppendLine("YOUR RULER'S GRAIN");
            if (grain != null) sb.AppendLine(grain);
            if (waiting != null)
                sb.AppendLine("Not counted in it, your orders for it that wait for the clock and send it by themselves when it runs: " + waiting
                              + ". Until then a new order for one of these lords takes the place of his, so its amount is the new whole (20 more is the sum of both), and an amount of 0 takes his back. Once it is sent neither can be done.");
            sb.AppendLine();
        }

        /// <summary>The message: the conversation so far, what became of its orders, the waiting proposal, the realm now, the player's words.</summary>
        internal static string Message(JsonObject chat, List<JsonObject> history, string report, List<string> receipts, string chronicle = null, Talk talk = null)
        {
            var sb = new StringBuilder();
            if (chat["history"] is JsonArray lines)
            {
                // since 0.11.1 the bridge keeps the conversation of the save being played and sends its latest lines; the whole of it is conversation.txt
                int total = (int)Num(chat["history_total"]);
                bool cut = total > lines.Count;
                sb.AppendLine("THE CONVERSATION IN THIS SAVE SO FAR (oldest first" + (cut ? "; its last " + lines.Count + " of " + total + " lines: the whole of it is in conversation.txt" : "") + ")");
                if (lines.Count == 0) sb.AppendLine("- (This is the first thing your ruler says to you in this save.)");
                foreach (JsonNode l in lines) sb.AppendLine(Str(l));
            }
            else
            {
                sb.AppendLine("THE CONVERSATION SO FAR (oldest first" + (history.Count >= HistoryLines ? "; the last " + HistoryLines + " exchanges" : "") + ")");
                if (history.Count == 0) sb.AppendLine("- (This is the first thing your ruler says to you in this campaign.)");
                foreach (JsonObject h in history)
                {
                    sb.AppendLine("- " + Str(h["date"]) + " · Ruler: " + Str(h["said"]));
                    string orders = Str(h["carried"]) != null ? " [you gave: " + Str(h["carried"]) + "]" : Str(h["proposed"]) != null ? " [you proposed: " + Str(h["proposed"]) + "]" : "";
                    sb.AppendLine("  You: " + Str(h["say"]) + orders);
                }
            }
            sb.AppendLine();
            Middle(sb, chat, receipts, "WHAT BECAME OF ORDERS LATELY (receipts.log, newest last)", "- Nothing yet.");
            sb.AppendLine("THE REALM NOW");
            sb.AppendLine(report.Trim());
            sb.AppendLine();
            if (!string.IsNullOrEmpty(chronicle)) sb.AppendLine(chronicle).AppendLine();
            if (Str(chat["party_ai"]) is string pac && pac.Trim().Length > 0)
            {
                sb.AppendLine("PARTY AI CONTROLS NOW");
                sb.AppendLine(pac.Trim());
                sb.AppendLine();
            }
            WatchBlocks(sb, chat, talk, Hours(chat["hours"]));
            Words(sb, chat);
            return sb.ToString();
        }

        /// <summary>The ruler's words: any said just before that waited for an answer, then the newest.</summary>
        private static void Words(StringBuilder sb, JsonObject chat)
        {
            // war room 0.27.0: a message the lieutenant's watches wrote, the ruler having said nothing
            if (IsWatchMessage(chat))
            {
                bool refused = chat["refused"] is JsonArray re && re.Count > 0, news = chat["watch_news"] is JsonArray wn && wn.Count > 0;
                sb.AppendLine("NO WORDS FROM YOUR RULER: THIS MESSAGE IS " + (refused ? news ? "ABOUT ORDERS THE GAME REFUSED, AND FROM YOUR WATCHES" : "ABOUT ORDERS THE GAME REFUSED" : "FROM YOUR WATCHES") + " (message #" + (int)Num(chat["number"]) + ", " + Str(chat["date"]) + ")");
                if (chat["earlier"] is JsonArray waiting && waiting.Count > 0)
                    foreach (JsonNode e in waiting) sb.AppendLine("(your ruler said just before) \"" + Str(e) + "\"");
                if (refused)
                    sb.AppendLine("Your ruler took these orders for given. Tell them now in one short sentence what did not go through and why, and what you would do instead if anything. An order your ruler has since changed or that no longer matters needs no word.");
                if (news || !refused) sb.AppendLine("Your ruler saw WHAT YOUR WATCHES TURNED UP as it happened, of the order news of lords you follow only the first lines. Report it to them now (Watches, in your instructions): what it means in a sentence or two, with the numbers that matter. Mend or end your watches in \"watch\" if this calls for it.");
                sb.AppendLine("Nothing you give in this answer is carried out: anything you would have done goes in \"propose\" and waits for their yes.");
                return;
            }
            sb.AppendLine("YOUR RULER SAYS (message #" + (int)Num(chat["number"]) + ", " + Str(chat["date"]) + ")");
            if (chat["earlier"] is JsonArray earlier && earlier.Count > 0)
                foreach (JsonNode e in earlier) sb.AppendLine("(said just before) \"" + Str(e) + "\"");
            sb.AppendLine("\"" + Str(chat["said"]) + "\"");
            // words left in a file for this load are among these (Dec 24)
            if (IsInBattle(chat))
                sb.AppendLine("(Your ruler wrote these words, or some of them, in a battle, not here; they say so. Take in what they say, answer it, and give what they ask for. They are no yes to a proposal of yours, and no gold is given on them: a gift from your ruler's purse, or gold for building out of it, waits as a proposal for your ruler's yes. So does grain from his inventory.)");
            else if (chat["gold_only_proposed"] is JsonValue g && g.TryGetValue(out bool only) && only)
                sb.AppendLine("(These words, or some of them, were left in a file for this load, not typed by your ruler. A gift from your ruler's purse, or gold for building out of it, is not given by this answer: it waits as a proposal for your ruler's yes. So does grain from his inventory.)");
        }

        /// <summary>Dec 25: among its words are some the ruler wrote in a battle (Lieutenant.OnPlayerSays, inBattle).</summary>
        internal static bool IsInBattle(JsonObject chat) => chat["in_battle"] is JsonValue v && v.TryGetValue(out bool yes) && yes;

        /// <summary>War room 0.27.0: the message was written by the lieutenant's watches, not the ruler.</summary>
        internal static bool IsWatchMessage(JsonObject chat) => string.Equals(Str(chat["kind"]), "watch", StringComparison.Ordinal);

        /// <summary>
        /// War room 0.27.0: what the lieutenant's watches turned up since its last answer (each line as the game read it: a condition turned true, a check-in, a followed lord's
        /// order news, a watch ended, carried on from the save or refused), and YOUR WATCHES as they stand (shortened to a line when exactly as this conversation last saw it).
        /// </summary>
        internal static void WatchBlocks(StringBuilder sb, JsonObject chat, Talk talk, double hours)
        {
            if (chat["refused"] is JsonArray refused && refused.Count > 0)
            {
                sb.AppendLine("WHAT THE GAME REFUSED OF YOUR ORDERS (your ruler has not been told)");
                foreach (JsonNode l in refused) sb.AppendLine("- " + Str(l));
                sb.AppendLine();
            }
            if (chat["watch_news"] is JsonArray news && news.Count > 0)
            {
                sb.AppendLine("WHAT YOUR WATCHES TURNED UP SINCE YOUR LAST ANSWER (oldest first, then the order news of lords you follow, the gravest first; your ruler saw each as it happened, of that order news the first lines)");
                foreach (JsonNode l in news) sb.AppendLine("- " + Str(l));
                sb.AppendLine();
            }
            string section = Str(chat["watches"]);
            if (string.IsNullOrWhiteSpace(section)) return;
            section = section.Replace("\r\n", "\n").Trim();
            int nl = section.IndexOf('\n');
            string head = nl < 0 ? section : section.Substring(0, nl), body = nl < 0 ? "" : section.Substring(nl + 1);
            sb.AppendLine(talk != null ? Room.ShownIn(talk, head, body, hours, true) : section).AppendLine();
        }

        /// <summary>
        /// Dec 30 (lieutenant.news-none-lost, news-no-new-right): what the game said of orders since the last message it answered, as the game's side drew it together (order_news). In every kind
        /// of message, and by itself: until then such lines came among the receipts and the conversation, and beyond the last few of them were lost.
        /// </summary>
        private static void OrderNews(StringBuilder sb, JsonObject chat)
        {
            if (chat["order_news"] is not JsonArray news || news.Count == 0) return;
            sb.AppendLine("ORDER NEWS SINCE YOUR LAST ANSWER (what the game said of orders in force and ended: the grave first, the gravest kind before the next, then the newest of the rest; news alike is one line with its newest numbers, and each piece stands word for word in conversation.txt)");
            foreach (JsonNode l in news) sb.AppendLine("- " + Str(l));
            if (news.Any(l => Str(l)?.Contains("GRAVE, ", StringComparison.Ordinal) == true)) sb.AppendLine("(Your ruler saw the gravest of these as they came. News is no order: what you would do about it, unless your ruler's words ask for it, you propose.)");
            sb.AppendLine();
        }

        /// <summary>What became of the orders, the orders waiting for the clock, what the ruler did by the window's buttons, the allies' letters, and the proposal waiting.</summary>
        private static void Middle(StringBuilder sb, JsonObject chat, List<string> receipts, string receiptsHead, string noReceipts)
        {
            sb.AppendLine(receiptsHead);
            receipts = receipts.Where(l => !Speaks.IsMatch(l)).ToList();
            if (receipts.Count == 0) sb.AppendLine(noReceipts);
            foreach (string l in receipts) sb.AppendLine("- " + l);
            sb.AppendLine();
            OrderNews(sb, chat);
            // the last answer, when this message was sent before it had reached the game (LastAnswer)
            var unseen = chat["unseen"] as JsonObject;
            if (unseen != null) sb.AppendLine(Str(unseen["text"])).AppendLine();
            WaitingForClock(sb, chat);
            Purse(sb, chat);
            Grain(sb, chat);
            // what the ruler did with a proposal by the window's buttons (0.10.1), since your last answer
            if (chat["notes"] is JsonArray notes && notes.Count > 0)
            {
                sb.AppendLine("WHAT YOUR RULER DID SINCE YOUR LAST ANSWER");
                foreach (JsonNode n in notes) sb.AppendLine("- " + Str(n));
                sb.AppendLine();
            }
            // its front (Dec 30): what that one's own conversation did, reported and asked since then, and its card as it stands
            if (FrontRoom.Lines(chat["front"]) is { Count: > 0 } front)
            {
                sb.AppendLine("YOUR FRONT (the one your ruler handed you; you run it in a conversation of its own)");
                foreach (string l in front) sb.AppendLine(l);
                sb.AppendLine();
            }
            // Dec 30 (lieutenant.old-sieges): what the loaded save holds from before orders had a limit
            if (chat["sieges_without_limit"] is JsonArray old && old.Count > 0)
            {
                sb.AppendLine("SIEGES UNDER WAY WITHOUT A LIMIT FOR PULLING BACK (ordered before there was one; the save your ruler loaded holds them)");
                foreach (JsonNode l in old) sb.AppendLine("- " + Str(l));
                sb.AppendLine("(Each goes on as it was given, and nothing calls its camp back when more enemies could come than it can face. Tell your ruler which they are, and offer to order them anew with a limit. Nothing changes without their word.)");
                sb.AppendLine();
            }
            // letters from your ruler's allies since your last answer (0.13): tell your ruler what they say and ask
            if (chat["letters"] is JsonArray mail && mail.Count > 0)
            {
                sb.AppendLine("LETTERS FROM YOUR RULER'S ALLIES SINCE YOUR LAST ANSWER (your ruler saw them in your window)");
                foreach (JsonNode m in mail) sb.AppendLine("- " + Str(m));
                sb.AppendLine();
            }
            if (chat["pending"] is JsonObject p && p["orders"] is JsonArray po)
            {
                // an answer he had not seen when he wrote may have given this proposal's orders or put another in its place, but it is the one his words can answer
                bool settled = unseen != null && unseen["settled"] is JsonValue sv && sv.TryGetValue(out bool st) && st;
                sb.AppendLine((settled ? "THE PROPOSAL YOUR RULER HAD BEFORE HIM WHEN HE WROTE (from message #" + (int)Num(p["chat"]) + "; your answer to #" + (int)Num(unseen["chat"]) + " has since dealt with it): "
                                       : "YOUR PROPOSAL WAITING FOR YOUR RULER'S ANSWER (from message #" + (int)Num(p["chat"]) + "): ") + Str(p["say"]));
                sb.AppendLine(po.ToJsonString());
                // its tools, diplomatic acts and letters wait for the same yes (0.13)
                foreach (string part in new[] { "tools", "diplomacy", "letters" })
                    if (p[part] is JsonArray pa && pa.Count > 0) sb.AppendLine(part + ": " + pa.ToJsonString());
                if (settled) sb.AppendLine("If his words below agree to any of it that your answer to #" + (int)Num(unseen["chat"]) + " did not already give, give that with \"carry_out\": true in \"orders\"; the rest of it is done with.");
                // Dec 25: words of a battle are no yes to it (LieutenantRules.InBattle has the last word)
                else if (IsInBattle(chat)) sb.AppendLine("It still waits. What your ruler wrote in a battle is no yes to it and no refusal, for they didn't have it before them there. While it waits, nothing such words ask for is carried out by your answer: it waits with it for their yes. Only words typed here, on the map, can agree to it; what they agree to you give with \"carry_out\": true in \"orders\". "
                              + "A proposal in this answer takes its place, so put in \"propose\" again what still stands of it.");
                else if (IsWatchMessage(chat)) sb.AppendLine("It still waits, and goes on waiting if you propose nothing. A proposal in this answer takes its place, so put in \"propose\" again what still stands of it.");
                // 0.13.8 (Oct 29): answered in words only, all of it, some of it, or some with changes
                else sb.AppendLine("If your ruler's words below agree to all or some of it, give what they agree to with \"carry_out\": true in \"orders\" (changed as they say),"
                              + " with its tools, diplomacy and letters in \"tools\", \"diplomacy\" and \"letters\" if they agree to those; what they want changed goes, changed, in \"propose\""
                              + " in the same answer, for their next words; what they refuse is left out.");
            }
            else if (IsWatchMessage(chat)) sb.AppendLine("No proposal of yours is waiting.");
            else sb.AppendLine((unseen != null && unseen["proposes"] is JsonValue pv && pv.TryGetValue(out bool pr) && pr ? "No other" : "No") + " proposal of yours is waiting. Orders your ruler's words below tell you to give go in \"orders\" with \"carry_out\": true; anything of your own idea goes in \"propose\" for their yes.");
            sb.AppendLine();
        }

        /// <summary>
        /// Where the realm's whole chronicle is and where its last days begin in it (0.13.16, Nov 1: the lieutenant was not able to
        /// see what happened at Nanduhirion: the report's recent history had cut the battle and the twelve captures, which were all in
        /// chronicle.txt, a file it was never told of). chronicle.txt is dated line by line, oldest first, too long to read whole, so the
        /// line each of the last days begins at lets it read just that day (the Read tool's offset). Null without one.
        /// </summary>
        internal static string ChronicleIndex(string dir, int days = 10)
        {
            string path = Path.Combine(dir ?? "", "chronicle.txt");
            if (!File.Exists(path)) return null;
            var starts = new List<KeyValuePair<string, int>>();
            int n = 0;
            try
            {
                using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var sr = new StreamReader(fs, Encoding.UTF8);
                string line;
                string last = null;
                while ((line = sr.ReadLine()) != null)
                {
                    n++;
                    // "Winter 1, 1087, 09:00 · ...": the day is what comes before the hour
                    int dot = line.IndexOf(" · ", StringComparison.Ordinal), comma = dot > 0 ? line.LastIndexOf(", ", dot, StringComparison.Ordinal) : -1;
                    if (comma <= 0) continue;
                    string day = line.Substring(0, comma);
                    if (day == last) continue;
                    last = day;
                    starts.Add(new KeyValuePair<string, int>(day, n));
                }
            }
            catch (Exception e) when (Disk.Refused(e)) { return null; }
            if (n == 0) return null;
            var where = starts.Skip(Math.Max(0, starts.Count - days)).Reverse().Select(s => s.Key + " at line " + s.Value.ToString("N0", CultureInfo.InvariantCulture));
            return "YOUR WHOLE CHRONICLE: chronicle.txt, " + n.ToString("N0", CultureInfo.InvariantCulture) + " lines, oldest first, every line dated. "
                   + "Where its last days begin: " + string.Join("; ", where) + ".";
        }

        /// <summary>
        /// The ruler's other saves the lieutenant has talked with him in (0.16, Nov 7: I want it to have access to chats from other saves, so I can reference
        /// them): the bridge writes each one's whole conversation into other_chats at every load, listed in other_chats/index.txt. Null when there are none.
        /// </summary>
        internal static string OtherTalksNote(string dir)
        {
            string index = Path.Combine(dir ?? "", "other_chats", "index.txt");
            if (!File.Exists(index)) return null;
            List<string> saves;
            try
            {
                using var fs = new FileStream(index, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var sr = new StreamReader(fs, Encoding.UTF8);
                saves = sr.ReadToEnd().Split('\n').Where(l => l.StartsWith("- '", StringComparison.Ordinal))
                          .Select(l => l.IndexOf('\'', 3) is int close && close > 3 ? l.Substring(2, close - 1) : null).Where(x => x != null).ToList();
            }
            catch (Exception e) when (Disk.Refused(e)) { return null; }
            if (saves.Count == 0) return null;
            return "YOUR TALKS IN YOUR RULER'S OTHER SAVES: other_chats/index.txt lists the " + saves.Count + " other save" + (saves.Count == 1 ? "" : "s") + " he has talked with you in ("
                   + string.Join(", ", saves.Take(12)) + (saves.Count > 12 ? ", and " + (saves.Count - 12) + " more" : "") + "), each with the whole of that save's conversation in a file of its own. "
                   + "When he refers to another save, an earlier test or something said there, read that file, from where it bears on his words.";
        }

        /// <summary>The answer object: the last JSON object in the text with "say"; its order lists checked (each order names a lord and an order).</summary>
        /// <summary>The orders that name a holding, not a lord (war room 0.28.0; the module's GarrisonOrders, 0.32.0): the realm's garrisons and the ruler's clan's buildings.</summary>
        internal static readonly HashSet<string> HoldingOrders = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "garrison_plan", "garrison_template", "garrison_defaults", "garrison_party", "projects" };

        internal static string ExtractAnswer(string text, out JsonObject answer)
        {
            answer = null;
            if (string.IsNullOrWhiteSpace(text)) return "the answer was empty";
            string lastError = "there is no JSON object with \"say\" in it";
            foreach (string candidate in Objects(text).Reverse())
            {
                try
                {
                    if (Room.ReadWhole(candidate) is JsonObject o && o["say"] != null) { answer = o; YesOrNo(o, "carry_out", "drop"); break; }
                }
                catch (JsonException e) { lastError = "it is not valid JSON (" + e.Message + ")"; }
            }
            if (answer == null) return lastError;
            foreach (string list in new[] { "propose", "orders" })
            {
                if (answer[list] == null) continue;
                if (answer[list] is not JsonArray a) { answer = null; return "\"" + list + "\" is not a list"; }
                int i = 0;
                foreach (JsonNode n in a)
                {
                    i++;
                    // the ruler's own army (my_army, 0.13.9) names no lord of its own: the ruler leads it; nor do the garrison and building orders (war room 0.28.0),
                    // which name a holding ("at")
                    JsonObject ord = n as JsonObject;
                    string verb = ord?["do"] is JsonValue dv && dv.TryGetValue(out string vv) ? vv.Trim() : null;
                    bool noLord = verb != null && (string.Equals(verb, "my_army", StringComparison.OrdinalIgnoreCase) || HoldingOrders.Contains(verb));
                    if (ord == null || ord["do"] == null || (ord["lord"] == null && !noLord)) { answer = null; return "order " + i + " of \"" + list + "\" needs \"lord\" and \"do\""; }
                    if (verb != null && HoldingOrders.Contains(verb) && !string.Equals(verb, "garrison_template", StringComparison.OrdinalIgnoreCase) && !string.Equals(verb, "garrison_defaults", StringComparison.OrdinalIgnoreCase)
                        && ord["at"] == null && ord["holding"] == null) { answer = null; return "order " + i + " of \"" + list + "\" (" + verb + ") needs \"at\": the holding it is for"; }
                }
            }
            return null;
        }

        /// <summary>A yes written as a word or a number made plain true, as the game reads it (Lieutenant.YesOrNo); anything else that is neither true nor false is left out, which means no.</summary>
        private static void YesOrNo(JsonObject o, params string[] keys)
        {
            foreach (string k in keys)
            {
                if (o[k] == null || o[k] is JsonValue b && b.TryGetValue(out bool _)) continue;
                string w = o[k] is JsonValue v ? v.ToString().Trim().ToLowerInvariant() : "";
                if (w is "true" or "yes" or "1") o[k] = true;
                else o.Remove(k);
            }
        }

        /// <summary>How the words begin that stand in for an answer when the call failed.</summary>
        internal const string CouldNot = "(I could not answer that";

        /// <summary>The answer for the bridge, orders\chat-N.json, swapped in whole; pending_chat is the war room's, never the model's.</summary>
        internal static void WriteAnswer(string channelDir, int n, JsonObject answer, int pending)
        {
            string dir = Path.Combine(channelDir, "orders");
            Directory.CreateDirectory(dir);
            var file = new JsonObject { ["chat"] = n, ["pending_chat"] = pending };
            // war room 0.27.0: "watch", the watches it sets, changes or ends (the game reads them as an agent's); Dec 30: "task", a front handed over, changed, spoken to or taken back, as it wrote it
            foreach (string k in new[] { "say", "propose", "carry_out", "orders", "drop", "detail", "tools", "diplomacy", "letters", "watch", "task" })
                if (answer[k] != null) file[k] = answer[k].DeepClone();
            // no answer at all, only the word that the call failed: what the message was to tell of a load still waits (the module's LoadTold)
            if (Str(answer["say"])?.StartsWith(CouldNot, StringComparison.Ordinal) == true) file["failed"] = true;
            Disk.Replace(Path.Combine(dir, "chat-" + n + ".json"), file.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        }

        // ---------- a file refused (Dec 23, Disk): the war room does not end of it, and no answer is given twice ----------

        /// <summary>The newest message whose answer is out (its file written).</summary>
        private int _given = -1;

        /// <summary>
        /// The answer (null: the call gave none) given to the ruler: its file written. One that stays refused was not given: nothing of it counts, the ruler is told so where that much
        /// can be written, and the lieutenant with his next message (Talk.Unsent: kept with the conversation, so a restart of the war room doesn't lose it, and a load takes it back too).
        /// False then; answer is what stands.
        /// </summary>
        private bool Give(JsonObject chat, int n, ref JsonObject answer, int pending, ref string problem)
        {
            if (NoFront(answer) is string none)
            {
                // it wrote one all the same: the game is to begin none, and the lieutenant hears why with its next message
                answer.Remove("task");
                Say("Message #" + n + ": " + none + ". That part of its answer is left out.");
                string left = "THE FRONT IN YOUR LAST ANSWER WAS LEFT OUT: " + none + ". No card was shown and nothing has begun. Tell your ruler so.";
                if (_talk != null) _talk.Unsent = left;
                else _leftOut = left;
            }
            KeepLast(chat, answer);
            bool answered = answer != null;
            answer ??= new JsonObject { ["say"] = "(I could not answer that: " + (problem ?? "no answer") + ")" };
            try
            {
                WriteAnswer(_c.ChannelDir, n, answer, pending);
                _given = n;
                return true;
            }
            catch (Exception e) when (Disk.Refused(e))
            {
                _last = null;
                problem = "the answer could not be handed to the game: " + e.Message;
                if (answered && _talk != null)
                    _talk.Unsent = (_talk.Unsent != null ? _talk.Unsent + "\n\n" : "") + "YOUR ANSWER TO MESSAGE #" + n + " NEVER REACHED YOUR RULER: its file could not be written. Nothing of it was carried out: no order, proposal, tool, "
                                   + "letter, diplomatic act or watch. He has not read a word of it either. Give or propose again what still stands.";
                Say("Message #" + n + ": " + problem + ". Nothing of it counts.");
                // begun as a failed call's word, so the game marks it so: what the message told of a load still waits (WriteAnswer)
                answer = new JsonObject { ["say"] = CouldNot + ": my answer could not be handed to the game, so nothing in it was carried out. Say it again, please.)" };
                Tell(n, answer);
                return false;
            }
        }

        /// <summary>The same for a lieutenant whose memory is written anew each time (memory = written), who has no conversation to keep it with: his next message begins with it.</summary>
        private string _leftOut;

        /// <summary>Why the front an answer shows a card for, or begins, can't be handed over: the instructions for its conversation aren't in the folder. Null when they are, or it does neither.</summary>
        private string NoFront(JsonObject answer) => answer?["task"] is JsonObject t && Str(t["do"])?.Trim().ToLowerInvariant() is "card" or "begin" && !File.Exists(_c.FrontTemplate) ? FrontRoom.Missing : null;

        /// <summary>A word to the ruler in place of an answer; when that is refused too, the log says so and he is answered with his next message.</summary>
        private void Tell(int n, JsonObject word)
        {
            if (Disk.Keep("A word to the ruler on message #" + n, () => WriteAnswer(_c.ChannelDir, n, word, -1))) _given = n;
        }

        private DateTime _savedAgain = DateTime.MinValue;

        /// <summary>In a quiet moment: the conversation's state, when its last save was refused, written again (every five seconds at most).</summary>
        private protected void SaveAgain()
        {
            if (_talk?.Unsaved != true || (DateTime.Now - _savedAgain).TotalMilliseconds < Disk.SaveAgainMs) return;
            _savedAgain = DateTime.Now;
            if (_talk.Save()) Say("What could not be written before is written now.");
        }

        /// <summary>The player's newest words (chat.json), or null.</summary>
        internal static JsonObject ReadChat(string channelDir)
        {
            try { return Room.ReadShared(Path.Combine(channelDir, "chat.json")) is string t ? JsonNode.Parse(t) as JsonObject : null; }
            catch (JsonException) { return null; }
        }

        /// <summary>The newest message already answered: the highest N among the answer files, in orders\ and orders\done\.</summary>
        internal static int LastAnsweredOnDisk(string channelDir)
        {
            int best = -1;
            foreach (string d in new[] { Path.Combine(channelDir, "orders"), Path.Combine(channelDir, "orders", "done") })
            {
                if (!Directory.Exists(d)) continue;
                foreach (string f in Directory.GetFiles(d, "chat-*.json"))
                    if (int.TryParse(Path.GetFileNameWithoutExtension(f).Substring(5), NumberStyles.Integer, CultureInfo.InvariantCulture, out int k) && k > best) best = k;
            }
            return best;
        }

        private static void Remember(string file, int n, JsonObject chat, JsonObject answer)
        {
            string Orders(JsonNode list) => list is JsonArray a && a.Count > 0 ? string.Join("; ", a.OfType<JsonObject>().Select(o => Str(o["lord"]) + " " + Str(o["do"]) + " " + (Str(o["at"]) ?? Str(o["target"]) ?? "").Trim())) : null;
            bool carried = answer["carry_out"] is JsonValue v && v.TryGetValue(out bool b) && b;
            var line = new JsonObject
            {
                ["chat"] = n, ["date"] = Str(chat["date"]), ["said"] = Str(chat["said"]), ["say"] = Str(answer["say"]),
                ["proposed"] = Orders(answer["propose"]), ["carried"] = carried ? Orders(answer["orders"]) : null
            };
            Disk.Keep("The conversation's record", () => Disk.Append(file, line.ToJsonString() + "\n"));
        }

        private static List<JsonObject> ReadHistory(string file, int last)
        {
            var list = new List<JsonObject>();
            string text = Room.ReadShared(file);
            if (text == null) return list;
            foreach (string l in text.Split('\n'))
            {
                if (string.IsNullOrWhiteSpace(l)) continue;
                try { if (JsonNode.Parse(l) is JsonObject o) list.Add(o); }
                catch (JsonException) { }
            }
            return list.Skip(Math.Max(0, list.Count - last)).ToList();
        }

        /// <summary>How many receipts a message shows at most: a first one, and a later one of those since the last answer.</summary>
        private const int OpeningReceipts = 12, LaterReceipts = 60;

        /// <summary>What an order says while it runs or as it ends goes into receipts.log too ("tool: ...", "order ended: ..."); that is order news and comes by itself (order_news).
        /// "order done: ..." is none: a lord who joined an army as ordered, or was called into one. It stays among the receipts.</summary>
        private static readonly Regex Speaks = new Regex(@"^(?:\d\d:\d\d:\d\d\s+)?(?:tool|order ended): ", RegexOptions.CultureInvariant);

        /// <summary>
        /// What receipts.log says of the orders given and refused, the newest so many (most), with a line on how many more there are; after: only those after this line, the last a message showed
        /// (null, or gone from the file: from its beginning). newest: the file's last line, for the next time (null: the file is empty).
        /// Dec 30: until then the last 12 or 60 lines of the file were looked at, whatever they were. With hundreds of lines a day of orders speaking, no receipt was left among them.
        /// </summary>
        private static List<string> Receipts(string file, int most, string after, out string newest)
        {
            string text = Room.ReadShared(file);
            string[] all = text == null ? new string[0] : text.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Trim().Length > 0).ToArray();
            newest = all.Length > 0 ? all[all.Length - 1] : null;
            int from = after != null ? Array.LastIndexOf(all, after) + 1 : 0;
            List<string> receipts = all.Skip(from).Where(l => !Speaks.IsMatch(l)).ToList();
            if (receipts.Count <= most) return receipts;
            int older = receipts.Count - most;
            return receipts.Skip(older).Prepend("(" + older.ToString("N0", CultureInfo.InvariantCulture) + " older one" + (older == 1 ? "" : "s") + (from > 0 ? " since then" : "") + " not shown here: receipts.log has " + (older == 1 ? "it" : "them") + ")").ToList();
        }

        /// <summary>War room 0.26.0: an enemy's whole page asked of the game (GamePage); null when the game is not running or made none.</summary>
        internal string PageNow(string key)
        {
            if (!Room.GameRunning()) return null;
            string page = GamePage.Ask(_c.SharedDir, key, out string problem);
            if (page == null) Say("Page " + key + ": the game gave none (" + problem + ").");
            return page;
        }

        private RouteTool Routes(string campaign, string realm, int n)
        {
            if (!_c.RouteTool || campaign == null || realm == null) return null;
            // war room 0.26.0: its look_up reads its look-up files, and asks the game for an enemy's whole page
            var tool = new RouteTool(RouteTool.DefaultRoot(), _logDir, campaign, realm, n, _c.IsFront ? "front" : "chat") { ChannelDir = _c.SharedDir, LookupsDir = Path.Combine(_c.SharedDir, "lookups"), PageRequest = PageNow };
            tool.MapsOn = _c.MapTool;   // war room 0.27.0: "show me the map" for the lieutenant too (docs/MAPS.md, docs/LIEUTENANT.md)
            if (!tool.Ready(out string why))
            {
                if (_routesWhy != why) { Say("The questions (the way, battle odds, can catch, roads in) are not offered: " + why + "."); _routesWhy = why; }
                return null;
            }
            _routesWhy = "ready";
            return tool;
        }

        /// <summary>The instructions as they stand in the folder: the lieutenant's own, here.</summary>
        private protected virtual string Template()
        {
            string template = File.Exists(_c.SystemTemplate) ? File.ReadAllText(_c.SystemTemplate)
                : "You are the lieutenant of a ruler in Mount & Blade II: Bannerlord. Answer with one JSON object: {\"say\": \"...\"}.";
            // one conversation (0.18.4): the sections of warroom-continuous.md in the lieutenant's folder put over its instructions, as for a continuous agent
            if (_c.Continuous)
            {
                if (File.Exists(_c.ContinuousTemplate)) template = Room.Overlay(template.Replace("\r", ""), File.ReadAllText(_c.ContinuousTemplate));
                else Say("No warroom-continuous.md in " + _c.AgentDir + ": the instructions say nothing of the one conversation or the handover (scripts\\setup-agent.ps1 -Continuous installs it).");
            }
            // no front can be handed over without the instructions for its conversation: the lieutenant knows it before it shows a card
            if (!File.Exists(_c.FrontTemplate) && template.Replace("\r", "").Contains("\n" + FrontRoom.Section + "\n"))
                template = Room.Overlay(template.Replace("\r", ""), FrontRoom.Section + "\n\nNo front can be handed to you now: " + FrontRoom.Missing + ". Never write \"task\". When your ruler wants to hand you a front, tell them so, and serve them there order by order, as anywhere.\n");
            return template;
        }

        /// <summary>The system prompt: the instructions and the order library; a section is left out when the call lacks its tool.</summary>
        private protected string SystemFile(bool routes)
        {
            string template = Template();
            if (!routes) template = Cut(Cut(template, "## Asking the way"), "## Checking a tool");
            // war room 0.27.0: the map question and how to read a map, only when the call offers it
            string maps = Room.LieutenantMapsSection(_c.MapTool && routes);
            if (maps != null) template = template.TrimEnd() + "\n\n" + maps.TrimEnd() + "\n";
            if (!_c.Lookups) template = Cut(template, "## Look-ups").TrimEnd() + "\n\nYou have no tools in this call: answer from the message alone.\n";
            string tools = Room.ReadShared(Path.Combine(_c.SharedDir, "tools.txt")) ?? "(the order library appears once the game has loaded a campaign)";
            string text = template.TrimEnd() + "\n\n" + tools.Trim() + "\n";
            string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).Substring(0, 12);
            if (hash == _systemHash && _systemFile != null && File.Exists(_systemFile)) return _systemFile;
            _systemHash = hash;
            _systemFile = Path.Combine(_logDir, "system-" + hash + ".md");
            Disk.Write(_systemFile, text);
            return _systemFile;
        }

        private static string Cut(string text, string heading)
        {
            int a = text.IndexOf(heading, StringComparison.Ordinal);
            if (a < 0) return text;
            int b = text.IndexOf("\n## ", a + 3, StringComparison.Ordinal);
            return text.Substring(0, a) + (b >= 0 ? text.Substring(b + 1) : "");
        }

        /// <summary>The balanced { ... } spans at the top level of a text, quotes and escapes respected.</summary>
        private protected static IEnumerable<string> Objects(string text)
        {
            int depth = 0, start = -1;
            bool inString = false, escape = false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (inString)
                {
                    if (escape) escape = false;
                    else if (c == '\\') escape = true;
                    else if (c == '"') inString = false;
                    continue;
                }
                if (c == '"' && depth > 0) { inString = true; continue; }
                if (c == '{') { if (depth == 0) start = i; depth++; }
                else if (c == '}' && depth > 0)
                {
                    depth--;
                    if (depth == 0 && start >= 0) { yield return Room.EscapeBreaks(text.Substring(start, i - start + 1)); start = -1; }
                }
            }
        }

        private protected static string Safe(string s) => new string(s.Select(ch => char.IsLetterOrDigit(ch) || ch == '_' || ch == '-' ? ch : '_').ToArray());
        private static string Short(string s, int n) => s.Length <= n ? s : s.Substring(0, n) + "...";
        private protected static string Str(JsonNode n) => n is JsonValue v && v.TryGetValue(out string s) ? s : null;

        private protected static double Num(JsonNode n)
        {
            if (n is JsonValue v)
            {
                if (v.TryGetValue(out double d)) return d;
                if (v.TryGetValue(out long l)) return l;
                if (v.TryGetValue(out int i)) return i;   // a value made from an int converts only to an int
            }
            return -1;
        }

        private protected void Log(object record)
        {
            string line = JsonSerializer.Serialize(record);
            if (_c.IsFront) line = "{\"talk\":\"front\"," + line.Substring(1);
            lock (LogGate) Disk.Keep("The calls' record", () => Disk.Append(Path.Combine(_logDir, "calls.jsonl"), line + "\n"));
        }

        public void Say(string text)
        {
            string line = DateTime.Now.ToString("HH:mm:ss") + "  " + (_c.IsFront ? "Front: " : "") + text;
            lock (LogGate)
            {
                Console.WriteLine(line);
                try { Disk.Append(Path.Combine(_logDir, "warroom-" + DateTime.Now.ToString("yyyyMMdd") + ".log"), line + Environment.NewLine, Disk.Brief); }
                catch (Exception e) when (Disk.Refused(e)) { }
            }
        }
    }
}
