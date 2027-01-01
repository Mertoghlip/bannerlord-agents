using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace BannerlordAgents.WarRoom
{
    /// <summary>
    /// A continuous agent's conversation (0.18), as the war room keeps it between calls, in the campaign's memory folder (conversation.json): Claude Code's session,
    /// the system prompt it began with (kept for its whole life, so the cache holds), whether it was offered the way-finding questions, its size, the sections of the
    /// report it has already been shown, its own tools as it was last told them, its wakes by in-game day, and its strategy reviews' hours.
    /// </summary>
    internal sealed class Talk
    {
        public string SessionId, SystemFile, SystemHash, LoadId;
        public bool Started, Routes;
        public long Tokens;
        /// <summary>
        /// The conversation's cost so far as Claude Code reports it: a resumed session's total_cost_usd is the whole session's (seen Nov 10: two calls, 0.086 then 0.094),
        /// so each call's own cost is the difference.
        /// </summary>
        public double CostSoFar;
        public int Messages, Wakes, Reviews, Number;
        public double StartedHours = double.NaN, LastReviewHours = double.NaN, NextReviewHours = double.NaN;
        /// <summary>The continuous lieutenant (0.18.4): the latest in-game hour its conversations reached in this save's line, kept through a handover, so an earlier save's load is known.</summary>
        public double LastHours = double.NaN;
        public string StartedWall = "", StartedWhy = "";
        /// <summary>Why the next conversation begins (the handover that ended the last one, a reload), told at its start.</summary>
        public string NextWhy;
        /// <summary>
        /// A conversation taken back to an earlier save (0.18.7): its next call resumes session ForkFrom just after message ForkAt, as the new session SessionId
        /// (--resume-session-at, --fork-session); cleared once that call reaches it.
        /// </summary>
        public string ForkFrom, ForkAt;
        /// <summary>
        /// Something was sent to the conversation after its last checkpoint (0.18.8): a call not yet answered, or one that never was (Nov 11: two handover requests
        /// at my siege stalled and stayed in the conversations; my save from before the siege was later than the agents' last answers, so they carried on with them).
        /// A load of a save from no later than then takes the conversation back to the checkpoint even when it comes after it.
        /// </summary>
        public bool SinceCheckpoint;
        /// <summary>
        /// The earlier conversations of the loaded save's history, kept word for word (0.18.9, PastTalk), by id, oldest first: set at each load and handover, never by Reset.
        /// </summary>
        public List<string> Past = new List<string>();
        /// <summary>This conversation offers the past question: decided at its start (there were earlier conversations then), so its tools stay the same in every call.</summary>
        public bool PastTool;
        /// <summary>Each section of a report shown in this conversation, by heading: its text's fingerprint and the in-game hour it was last shown.</summary>
        public Dictionary<string, string> Sent = new Dictionary<string, string>(StringComparer.Ordinal);
        public Dictionary<string, double> SentAt = new Dictionary<string, double>(StringComparer.Ordinal);
        /// <summary>The long explanatory lines already shown (a section's rules of the game, the same every time), by fingerprint.</summary>
        public HashSet<string> Static = new HashSet<string>(StringComparer.Ordinal);
        /// <summary>The agent's own tools as this conversation knows them ("name vN").</summary>
        public List<string> OwnTools = new List<string>();
        /// <summary>
        /// The instructions and order library this conversation has been told of, by their text's fingerprint (war room 0.19.2): null, those it began with (SystemHash).
        /// A conversation keeps the instructions it began with; when they change, its next message tells what changed, and this moves on.
        /// </summary>
        public string ToldHash;
        /// <summary>
        /// The in-game hour of each wake, the newest 400 (war room 0.20.1; until then wakes were counted by day, Nov 20: a new conversation was told "39 wakes today"
        /// counting the wakes of my earlier loads of that same day). "Wakes today" counts this in-game day's up to the hour asked; a load drops those after the loaded
        /// hour, since they did not happen in this game.
        /// </summary>
        public List<double> WakeHours = new List<double>();

        public int WakesOn(double hours)
        {
            if (double.IsNaN(hours) || WakeHours == null) return 0;
            double day = Math.Floor(hours / 24);
            return WakeHours.Count(h => Math.Floor(h / 24) == day && h <= hours + 1e-6);
        }

        public void AddWake(double hours)
        {
            if (double.IsNaN(hours)) return;
            WakeHours.Add(hours);
            if (WakeHours.Count > 400) WakeHours.RemoveRange(0, WakeHours.Count - 400);
        }

        /// <summary>At a load: the wakes after the loaded hour did not happen in this game. Returns how many were dropped.</summary>
        public int ForgetWakesAfter(double hours) => double.IsNaN(hours) || WakeHours == null ? 0 : WakeHours.RemoveAll(h => h > hours + 1e-6);
        /// <summary>How this conversation learns the war (war room 0.20): "report" (null in conversations begun before) or "files"; a conversation of the other kind is not carried on.</summary>
        public string Context;
        /// <summary>The money lists as this conversation's last review digest showed them, compared by band (war room 0.22.0, item 6: shown again only when they changed).</summary>
        public string DigestMoney;
        /// <summary>
        /// Dec 7 (KNOWN-FAULTS 53): the conversation's size after its opening (its first call, or the strategy review that follows a wake it began on): the handover counts the
        /// growth past it (Room.HandoverTokens). 0: not known (a conversation begun by an older war room), so its whole size counts, as before.
        /// </summary>
        public long FirstTokens;
        /// <summary>
        /// Dec 7 (KNOWN-FAULTS 20): the last message id a call reached, and the count of messages then: a call that fails after the message went is asked again from just
        /// after it (a fork, as a reload takes a conversation back), so the failed message and Claude Code's made-up "No response requested." never stay in the conversation.
        /// Used only while no other call came since (the count still matches).
        /// </summary>
        public string LastUuid;
        public int LastUuidAt = -1;
        /// <summary>
        /// What the next message opens with (Dec 25): news and notes no message has brought the agent yet, such as that an answer of its never reached the game. Kept here and not in the
        /// war room, so a restart does not lose them, a load takes them back with the conversation, and another campaign's agent is never told them.
        /// </summary>
        public string Unsent;
        /// <summary>Why a strategy review is wanted, whatever hour is set (Dec 25, kept here as Unsent is): a big event, or a new conversation's opening review still to come, or lost.</summary>
        public string ReviewWanted;

        [System.Text.Json.Serialization.JsonIgnore] public string Path;

        public static Talk Load(string dir)
        {
            string path = System.IO.Path.Combine(dir, "conversation.json");
            Talk t = null;
            string text = Disk.Read(path);   // refused for good: thrown, never taken for a conversation not begun
            try { if (text != null) t = JsonSerializer.Deserialize<Talk>(text, Options); }
            catch (JsonException e) { Disk.SetAside(path, e.Message); t = null; }
            t ??= new Talk();
            t.Path = path;
            t.Sent ??= new Dictionary<string, string>(StringComparer.Ordinal);
            t.SentAt ??= new Dictionary<string, double>(StringComparer.Ordinal);
            t.Static ??= new HashSet<string>(StringComparer.Ordinal);
            t.OwnTools ??= new List<string>();
            t.WakeHours ??= new List<double>();
            t.Past ??= new List<string>();
            return t;
        }

        private bool _refused;
        /// <summary>The last Save was refused, or a checkpoint waits: its files are older than this (SaveAgain).</summary>
        [System.Text.Json.Serialization.JsonIgnore] public bool Unsaved => _refused || _marks?.Waits == true;

        private LineFile _marks;
        /// <summary>The checkpoints and the handovers' marks (checkpoints.jsonl); only with a Path.</summary>
        private LineFile Marks => _marks ??= new LineFile(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Path), CheckpointFile), "A checkpoint of the conversation");

        /// <summary>The conversation's state written, and the checkpoints that wait. As the memory's (Memory.Save): one that stays refused is told in the log and written again later, and ends nothing.</summary>
        public bool Save()
        {
            if (Path == null) return true;
            int[] waits = _refused ? Disk.Once : null;
            _refused = !Disk.Keep("The conversation's state", () => Disk.Replace(Path, JsonSerializer.Serialize(this, Options), waits));
            return Marks.Write(Disk.Once) && !_refused;
        }

        /// <summary>What the conversation has been shown, copied before a message is built: a call that never reached the conversation gives it back (Restore).</summary>
        public object[] Mark() => new object[] { new Dictionary<string, string>(Sent), new Dictionary<string, double>(SentAt), new HashSet<string>(Static), new List<string>(OwnTools), ToldHash, DigestMoney };

        public void Restore(object[] mark)
        {
            Sent = (Dictionary<string, string>)mark[0];
            SentAt = (Dictionary<string, double>)mark[1];
            Static = (HashSet<string>)mark[2];
            OwnTools = (List<string>)mark[3];
            ToldHash = mark.Length > 4 ? (string)mark[4] : ToldHash;
            DigestMoney = mark.Length > 5 ? (string)mark[5] : DigestMoney;
        }

        /// <summary>The conversation ends (a handover, a reload): the next wake begins a new one, told why.</summary>
        public void Reset(string why)
        {
            SessionId = SystemFile = SystemHash = null;
            ForkFrom = ForkAt = null;
            SinceCheckpoint = false;
            Started = Routes = PastTool = false;
            Tokens = 0;
            CostSoFar = 0;
            Messages = Wakes = Reviews = 0;
            StartedHours = LastReviewHours = NextReviewHours = double.NaN;
            StartedWall = StartedWhy = "";
            Sent.Clear();
            SentAt.Clear();
            Static.Clear();
            OwnTools.Clear();
            ToldHash = null;
            DigestMoney = null;
            FirstTokens = 0;
            LastUuid = null;
            LastUuidAt = -1;
            NextWhy = why;
            Save();
        }

        // ---------- checkpoints: the conversation taken back to an earlier save (0.18.7) ----------

        /// <summary>The checkpoints of a campaign's conversations, one line each, oldest first, beside conversation.json.</summary>
        public const string CheckpointFile = "checkpoints.jsonl";

        /// <summary>
        /// After a message of the conversation has been answered: the conversation's state as it stands, with the in-game hour of the message and the id of the last
        /// message of its answer, so that loading a save from that hour or later (before the next) takes the conversation back to just there. Nov 11: I want each
        /// campaign to have just one conversation, rolled back to exactly where it was before I saved, when I load an earlier save.
        /// </summary>
        public void Checkpoint(string uuid, double hours, string date, string load)
        {
            if (Path == null || string.IsNullOrEmpty(uuid) || string.IsNullOrEmpty(SessionId) || double.IsNaN(hours)) return;
            var line = JsonNode.Parse(JsonSerializer.Serialize(this, Options)) as JsonObject;
            if (line == null) return;
            line["cp_uuid"] = uuid;
            line["cp_session"] = SessionId;
            line["cp_hours"] = hours;
            line["cp_date"] = date ?? "";
            line["cp_load"] = string.IsNullOrEmpty(load) ? null : load;
            line["cp_written"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            line.Remove("SinceCheckpoint");
            SinceCheckpoint = false;
            Marks.Add(line.ToJsonString());
        }

        /// <summary>
        /// A handover was written (0.18.8): a mark in the checkpoints, so a save made after it, in its history, begins the conversation that follows the handover
        /// (Nov 11: my save after the siege would otherwise have taken the agents back into the conversation they had just handed over).
        /// </summary>
        public void MarkHandover(double hours, string date, string load, string why, string session = null)
        {
            if (Path == null || double.IsNaN(hours)) return;
            var line = new JsonObject
            {
                ["cp_handover"] = true, ["cp_hours"] = hours, ["cp_date"] = date ?? "", ["cp_load"] = string.IsNullOrEmpty(load) ? null : load, ["cp_why"] = why ?? "", ["cp_session"] = session, ["cp_unsent"] = Unsent, ["cp_wanted"] = ReviewWanted,
                ["cp_written"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
            };
            Marks.Add(line.ToJsonString());
        }

        /// <summary>The checkpoints and marks as they stand, those that wait to be written too. Throws when their file is there and cannot be read.</summary>
        public List<string> Checkpoints() => Path == null ? new List<string>() : Marks.Lines();

        /// <summary>
        /// Is the last answer of this conversation one that a save holds, by the sessions its world came through (before)? Null when that can't be told: no such list, or no answer noted yet. The hour
        /// alone doesn't say it: a save of a game I had left can be later than anything this conversation knows (Dec 30).
        /// </summary>
        internal bool? HeldBy(List<KeyValuePair<string, double>> before)
        {
            if (before == null || before.Count == 0) return null;
            foreach (string line in Checkpoints().AsEnumerable().Reverse())
                try
                {
                    // half an hour, as everywhere here: an answer given just after the save was made carries on from it. One from before the sessions were noted can't be told
                    if (JsonNode.Parse(line) is JsonObject o && o["cp_hours"] is JsonValue v && v.TryGetValue(out double h))
                        return o["cp_load"] is JsonValue lv && lv.TryGetValue(out string l) ? Memory.InHistory(before, l, h - 0.5) : null;
                }
                catch (JsonException) { }
            return null;
        }

        /// <summary>The last RollBack found a handover as the save's last mark: the conversation was reset to begin from it (and RollBack said false).</summary>
        [System.Text.Json.Serialization.JsonIgnore] public bool AfterHandover;

        /// <summary>
        /// A save from this in-game hour was loaded, earlier than the conversation reached: the conversation taken back to its last checkpoint within the save's
        /// history (the game's sessions its world lived through, each to the hour it left it, as the memory's snapshots are chosen), or, with no history, at or before the hour
        /// (its state as it was then, and its next call resumes the session just after that answer, as a new session), the checkpoints after it dropped, since
        /// what followed did not happen. False when there is none so early: the save is older than the campaign's first conversation. Checkpoints that cannot be read are thrown, with nothing
        /// changed yet (marks: read before, Checkpoints); that the later ones cannot be dropped now breaks nothing off (Dec 25: it left the conversation half taken back), they are dropped later.
        /// </summary>
        public bool RollBack(List<KeyValuePair<string, double>> before, double hours, out string date, List<string> marks = null)
        {
            date = "";
            AfterHandover = false;
            if (Path == null || double.IsNaN(hours)) return false;
            List<string> lines = marks ?? Checkpoints();
            int at = -1;
            for (int i = 0; i < lines.Count; i++)
            {
                try
                {
                    if (JsonNode.Parse(lines[i]) is not JsonObject o || o["cp_hours"] is not JsonValue v || !v.TryGetValue(out double h)) continue;
                    // a checkpoint of that save's own history: made in one of its sessions, no later than the hour the save's world left it (a new run from the
                    // same start save is another history, even at the same hour)
                    bool ours = before != null && before.Count > 0 ? Memory.InHistory(before, o["cp_load"] is JsonValue lv && lv.TryGetValue(out string l) ? l : null, h) : h <= hours + 0.5;
                    if (ours) at = i;
                }
                catch (JsonException) { }
            }
            if (at < 0) return false;
            Talk then;
            JsonObject cp;
            try
            {
                cp = (JsonObject)JsonNode.Parse(lines[at]);
                // the save's history last saw a handover (0.18.8): its conversation is the one that begins from the handover, not the one before it
                if (cp["cp_handover"] is JsonValue hv && hv.TryGetValue(out bool isHandover) && isHandover)
                {
                    date = cp["cp_date"]?.GetValue<string>() ?? "";
                    Marks.CutTo(lines.Take(at + 1));
                    Unsent = cp["cp_unsent"]?.GetValue<string>();
                    ReviewWanted = cp["cp_wanted"]?.GetValue<string>();
                    string why = cp["cp_why"]?.GetValue<string>() ?? "your last conversation ended with your handover";
                    Reset("your last conversation ended with your handover (" + why + ", " + date + ")");
                    AfterHandover = true;
                    return false;
                }
                then = JsonSerializer.Deserialize<Talk>(lines[at], Options);
            }
            catch (JsonException) { return false; }
            if (then == null) return false;
            CopyFrom(then);
            ForkFrom = cp["cp_session"]?.GetValue<string>();
            ForkAt = cp["cp_uuid"]?.GetValue<string>();
            date = cp["cp_date"]?.GetValue<string>() ?? "";
            if (ForkFrom == null || ForkAt == null) return false;
            SessionId = Guid.NewGuid().ToString();
            Started = true;
            NextWhy = null;
            Marks.CutTo(lines.Take(at + 1));
            Save();
            return true;
        }

        /// <summary>Everything a checkpoint holds, copied in (the file this conversation is kept in stays its own).</summary>
        private void CopyFrom(Talk o)
        {
            SessionId = o.SessionId; SystemFile = o.SystemFile; SystemHash = o.SystemHash; LoadId = o.LoadId;
            Started = o.Started; Routes = o.Routes; PastTool = o.PastTool; Tokens = o.Tokens; CostSoFar = o.CostSoFar;
            Messages = o.Messages; Wakes = o.Wakes; Reviews = o.Reviews; Number = o.Number;
            StartedHours = o.StartedHours; LastReviewHours = o.LastReviewHours; NextReviewHours = o.NextReviewHours; LastHours = o.LastHours;
            StartedWall = o.StartedWall ?? ""; StartedWhy = o.StartedWhy ?? ""; NextWhy = o.NextWhy;
            Sent = o.Sent ?? new Dictionary<string, string>(StringComparer.Ordinal);
            SentAt = o.SentAt ?? new Dictionary<string, double>(StringComparer.Ordinal);
            Static = o.Static ?? new HashSet<string>(StringComparer.Ordinal);
            OwnTools = o.OwnTools ?? new List<string>();
            ToldHash = o.ToldHash;
            DigestMoney = o.DigestMoney;
            Unsent = o.Unsent;
            ReviewWanted = o.ReviewWanted;
            FirstTokens = o.FirstTokens;
            LastUuid = null;   // a checkpoint is forked from its own message (ForkAt), not from this
            LastUuidAt = -1;
            WakeHours = o.WakeHours != null ? new List<double>(o.WakeHours) : new List<double>();
            ForkFrom = ForkAt = null;
            SinceCheckpoint = false;
        }

        private static readonly JsonSerializerOptions Options = new JsonSerializerOptions
        {
            WriteIndented = true, IncludeFields = true, NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals
        };
    }

    /// <summary>
    /// Continuous agents (0.18, docs/WARROOM.md#continuous-agents-since-018): one conversation per realm instead of a fresh call per poke. The game wakes the agent only
    /// on its own watches, their check-ins, the lords they follow and the locked wakes (agent.txt: wake = self); each wake's message is the news and what bears on it,
    /// less what the conversation already holds (Slim). Strategy reviews sit in the same conversation, at the hour the agent sets (review_in), or at once after a big event.
    /// The conversation ends only with the agent's handover, written as the player's battle begins (the clock stands still) or as the game closes, once it has
    /// grown past its size (compact_at_tokens, compact_at_close_tokens), or at any wake past compact_hard_tokens; the next wake begins a new conversation from the
    /// handover, the notes, the chronicle since and a fresh briefing. Every call of a conversation has the same system prompt, tools, model, effort and thinking cap,
    /// so each reads the conversation from the cache (the one-hour cache, Claude Code's own compaction off).
    /// </summary>
    internal sealed partial class Room
    {
        private Talk _talk;
        // the newest hour asked of the game before a question (FreshNow): the fresh book, and when it came
        private string _freshPath;
        private DateTime _freshAt = DateTime.MinValue;
        /// <summary>The game missed a fresh snapshot in the call under way (0.22.1): cleared as each call (not the chronicler's) begins, in BusyEnter.</summary>
        private volatile bool _freshMissed;
        private DateTime _reviewFailedAt = DateTime.MinValue, _gameLooked = DateTime.MinValue, _spareWord = DateTime.MinValue;
        private bool _gameSeen;
        /// <summary>The last message id a call of this wake or review reached (0.18.7), checkpointed at its end.</summary>
        private string _lastUuid;

        /// <summary>The settings every call of a continuous conversation carries: the one-hour cache, and Claude Code's own compaction off.</summary>
        internal static readonly Dictionary<string, string> ContinuousEnv = new Dictionary<string, string> { ["CLAUDE_CODE_PROMPT_CACHE_TTL"] = "1h", ["DISABLE_AUTO_COMPACT"] = "1" };

        // ---------- the loop ----------

        public int RunContinuous(CancellationToken stop)
        {
            Say("War room " + typeof(Room).Assembly.GetName().Version + ": a continuous agent in " + _c.ChannelDir);
            Say("Model " + _c.ContinuousModel + ", effort " + _c.ContinuousEffort + ", thinking up to " + _c.ContinuousThinkingCap + " tokens a call, the same for every call of a conversation.");
            Say("One conversation, handed over at the player's battle past " + _c.CompactAtTokens.ToString("N0", CultureInfo.InvariantCulture) + " tokens, at the game's close past "
                + _c.CompactAtCloseTokens.ToString("N0", CultureInfo.InvariantCulture) + ", at any wake past " + _c.CompactHardTokens.ToString("N0", CultureInfo.InvariantCulture)
                + (_c.CompactGrowthTokens > 0 ? " (counted by its growth past its opening: " + _c.CompactGrowthTokens.ToString("N0", CultureInfo.InvariantCulture) + " of growth stands for " + _c.CompactAtTokens.ToString("N0", CultureInfo.InvariantCulture) + ")" : "")
                + ". Ctrl+C stops it.");
            _lastAnswered = LastAnsweredOnDisk();
            // war room 0.22.0: refusals from before this start are not told again; each poke's big news kept as it comes, calls running or not
            MarkRefusals();
            WatchPokes();
            if (_c.Files) Say("It learns the war from its realm's files (" + Path.Combine(_c.ChannelDir, Shelf.DirName) + "): each message says only what woke it.");
            // 0.18.10: the agent's own copies of its conversations, before the first wake
            KeptTalk.KeepEvery(_c.MemoryDir, Say);
            int waitingSaid = -2;
            while (!stop.IsCancellationRequested)
            {
                try
                {
                    int newest = NewestPoke(out string text, out string when);
                    // war room 0.22.0 (item 36): the run has ended: no call of any kind, and its wakes are not answered later
                    if (RunFinished())
                    {
                        if (newest > _lastAnswered) _lastAnswered = newest;
                        WriteDue();
                        stop.WaitHandle.WaitOne(1000);
                        continue;
                    }
                    if (newest > _lastAnswered && text != null && WaitsForMemory(stop)) continue;
                    if (newest > _lastAnswered && text != null && MayAsk())
                    {
                        if (!WakeStands("Wake #" + newest, newest, out PokeMeta meta)) continue;
                        int calls = _calls, noted = _noted;
                        // war room 0.22.5: the busy mark from taking the wake up to its answer written (the game keeps the steady pace while it is there)
                        BusyEnter("wake");
                        try
                        {
                            if (!MemoryUp("Wake #" + newest, () => _carried = Join(_carried, EnsureContinuous(meta)))) continue;
                            // war room 0.22.0 (item 22): a strategy review more than 12 in-game hours overdue sits before a routine wake (one that is no siege, battle or capture)
                            double wakeHours = meta?.Hours ?? double.NaN;
                            // (Dec 25: in the wake's own campaign, taken up just above; and never before a load's first wake, which tells the conversation of the load)
                            if (_mem != null && _talk != null && _talk.Started && _carried == null && ReviewBeforeWake(text, wakeHours) && Fresh(out _))
                            {
                                Say("A strategy review " + Math.Round(ReviewOverdue(wakeHours)) + " in-game hours overdue sits before routine wake #" + newest + ".");
                                try { if (!Review(ReviewDue(wakeHours) ?? "your strategy review is overdue")) _reviewFailedAt = DateTime.Now; }
                                catch (Exception e) { _reviewFailedAt = DateTime.Now; Say("Strategy review: " + Fault(e) + "; tried again in five minutes."); }
                                continue;   // the wake is answered next
                            }
                            Wake(newest, when, text, meta);
                        }
                        catch (Exception e)
                        {
                            bool paid = _calls != calls;
                            if (!SayFailed("Wake #" + newest, newest, e, calls, noted)) { KeepUnsentNews(paid ? BrokeOffNote("wake #" + newest) : NoAnswerNote("wake #" + newest, e.Message)); _talk?.Save(); }
                        }
                        finally
                        {
                            WriteDue();
                            BusyExit("wake");
                        }
                        _lastAnswered = newest;
                        continue;
                    }
                    try
                    {
                        HandoverIfDue();
                        ReviewIfDue();
                        ChronicleIfDue(stop);
                        WriteDue();
                    }
                    catch (Exception e)
                    {
                        _reviewFailedAt = _handoverFailedAt = DateTime.Now;
                        Say("Continuous: " + Fault(e) + "; tried again in five minutes.");
                    }
                    if (waitingSaid != _lastAnswered) { Say("Waiting for the next wake (last answered #" + _lastAnswered + (_talk != null && _talk.Started ? "; the conversation holds " + _talk.Tokens.ToString("N0", CultureInfo.InvariantCulture) + " tokens" : "") + ")."); waitingSaid = _lastAnswered; }
                    SaveAgain();
                    stop.WaitHandle.WaitOne(250);
                }
                catch (Exception e) { GoOn(e, stop); }
            }
            _pokeWatch?.Dispose();
            _savedAgain = DateTime.MinValue;
            SaveAgain();   // the last chance of what could not be written
            ClearDue();
            Say("Stopped.");
            return 0;
        }

        /// <summary>What the campaign's memory, taken up before the wake is asked, has to tell in it (a load: EnsureContinuous).</summary>
        private string _carried;

        // ---------- a wake ----------

        /// <summary>One wake answered in the conversation: begun with the opening when there is none yet (or it was handed over). details: poke.json's, when they were read already.</summary>
        internal CallResult Wake(int number, string when, string pokeText, PokeMeta details = null)
        {
            DateTime noticed = DateTime.Now;
            _lastUuid = null;
            PokeMeta meta = details ?? ReadMeta(number);
            if (meta != null && !double.IsNaN(meta.Hours)) _pokeHours = meta.Hours;
            string carried = Join(_carried, EnsureContinuous(meta));
            _carried = null;
            CheckTranscript();
            carried = SwitchContext(carried);
            if (meta != null) { _mem.Run = meta.Run; _mem.Arm = meta.Arm; }
            string why = Section(pokeText, "WHY YOU ARE ASKED NOW");
            // war room 0.22.0 (item 6): a conversation past its ceiling answers this wake first, in the old conversation (the window holds a million tokens), and hands over
            // straight after; until then all 15 handovers came first and their wakes were answered 22 to 47 in-game hours late
            bool opening = !_talk.Started;
            bool firstLook = why.IndexOf("First look", StringComparison.OrdinalIgnoreCase) >= 0;
            // Dec 7 (KNOWN-FAULTS 19, 56): a files agent's conversation that begins on a wake (one waiting at the handover, or come during it) answers that wake first, briefly, with
            // where its handover is, and sits the full opening review right after: the opening review on the wake made it wait 67 to 293 s, a median 22 in-game hours (a first look
            // is the whole realm already, so it stays one message)
            bool brief = opening && _c.Files && !firstLook;
            if (opening) { _talk.Sent.Clear(); _talk.SentAt.Clear(); _talk.Static.Clear(); }
            object[] mark = _talk.Mark();
            var sb = new StringBuilder();
            double wakeHours = meta?.Hours ?? _pokeHours;
            int today = _talk.WakesOn(wakeHours);
            List<Unordered> openingUnordered = null;
            // war room 0.22.0 (items 13, 15, 17): the big news since the last message, what of the last answer was not carried out, and the wakes that got no call
            NoteWatchEnds(pokeText, meta?.Date ?? when);
            NoteLordsWoken(why, wakeHours);
            string news = OpenWith(meta, pokeText);
            if (_c.Files)
            {
                // a files agent (war room 0.20): its files built from this wake's book, and its message only what woke it; its shelf counts this wake among today's
                _wakesTodayForShelf = today + 1;
                BuildShelf(meta, BookFor(meta, number) ?? NewestBook(meta, number), pokeText, why: why);
                _wakesTodayForShelf = -1;
                if (opening) sb.Append(FilesOpening(wakeFirst: brief));
                sb.Append(news);
                string fnotes = Join(carried, InstructionsNote());
                if (!string.IsNullOrEmpty(fnotes)) sb.AppendLine(fnotes.TrimEnd()).AppendLine();
                sb.Append(FilesWake(number, why, _shelf?.KnownLordNames));
                // war room 0.20.7: a conversation's first answer is a review too: its digest, and its lords with no order put to it again after it (0.21.0); since Dec 7 only on a
                // first look, the review following a wake's brief answer otherwise
                if (opening && !brief) { sb.AppendLine().Append(ReviewDigest(wakeHours)); openingUnordered = _c.EveryLordOrdered ? _digestUnordered : null; }
            }
            else
            {
                if (opening) sb.Append(Opening(meta, number, firstLook ? null : "the wake that brought you here", out _));
                sb.Append(news);
                string notes = Join(Join(carried, OwnToolsNote()), InstructionsNote());
                if (!string.IsNullOrEmpty(notes)) sb.AppendLine(notes.TrimEnd()).AppendLine();
                sb.Append(Slim(pokeText, meta?.Hours ?? _pokeHours, opening));
                sb.AppendLine().AppendLine("Wakes today (this in-game day): " + (today + 1) + ", this one included; keep to about " + _c.WakeBudget + " a day.");
            }
            string prompt = sb.ToString().Replace("\r\n", "\n");

            CallResult r = Converse(prompt, opening ? "opening" : "wake", number, opening || firstLook ? Math.Max(_c.ContinuousTimeoutSeconds, _c.CouncilTimeoutSeconds) : _c.ContinuousTimeoutSeconds, meta, out string folder, out bool retriedStall);
            if (!Reached(r)) _talk.Restore(mark);
            JsonObject answer = null;
            string problem = r.Ok ? Extract(r.Text, number, out answer) : r.Error;
            bool retried = false;
            if (answer == null && r.Ok)
            {
                retried = true;
                CallResult r2 = Converse("Your answer to wake #" + number + " could not be read: " + problem + ". Reply again with ONLY the JSON object, nothing before or after it.", "wake-retry", number, _c.ContinuousTimeoutSeconds, meta, out _, out _);
                problem = r2.Ok ? Extract(r2.Text, number, out answer) : r2.Error;
                r.Add(r2);
            }
            if (answer != null) answer = DecisionCheck(answer, number, meta, "wake", r);   // 0.25.0, option 3 (docs/MAPS.md)
            string changed = "";
            int orders = answer?["orders"] is JsonArray arr ? arr.Count : 0;
            _lastAnswered = Math.Max(_lastAnswered, number);
            string lost = null;
            if (answer != null)
            {
                // war room 0.22.0: a watch the game would refuse for its names is caught here (item 15); the lords the answer leaves to the game's AI for a while (item 31)
                CheckWatchNames(answer);
                if (!Give(number, answer, "wake #" + number, null, folder, ref problem, out lost)) answer = null;
            }
            if (answer != null)
            {
                changed = Remember(answer, number, when, meta);
                TakeLeaves(answer, wakeHours, meta?.Date ?? when);
                // war room 0.22.0 (item 22): a conversation's first answer counts as its review once it has landed, at the hour it reaches the game, not the wake's (a brief one
                // does not: the opening review follows it)
                AfterContinuous(answer, opening && !brief ? LandedHours(wakeHours) : wakeHours, opening && !brief);
                Disk.Record(Path.Combine(folder, "answer.json"), answer.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
                // war room 0.21.0: lords still without an order wake the agent, after the first answer as after a review, and after a wake those not asked about in the last day
                // (after a brief opening, the opening review's digest asks about them)
                if (_c.Files)
                {
                    if (opening && !brief) AskAfterReview(number, answer, meta, openingUnordered, "opening");
                    else if (!brief) AskAfterWake(number, answer, meta);
                }
            }
            // a big event calls a strategy review at once (council_after; not the first look, whose report is the whole realm already): kept in 0.18.2's agent-set reviews
            string searched = WithoutReports(why);
            if (!firstLook)
                foreach (string w in _c.CouncilAfter)
                {
                    if (w.StartsWith("First look", StringComparison.OrdinalIgnoreCase)) continue;
                    int i = searched.IndexOf(w, StringComparison.OrdinalIgnoreCase);
                    if (i < 0) continue;
                    string line = searched.Substring(searched.LastIndexOf('\n', i) + 1);
                    int end = line.IndexOf('\n');
                    _talk.ReviewWanted = (end > 0 ? line.Substring(0, end) : line).Trim().TrimStart('-', ' ');
                    break;
                }
            // what the next message tells and which review is to come, before the conversation's state is written and its checkpoint made (Dec 25: they were in neither)
            if (answer == null)
            {
                // Dec 7 (KNOWN-FAULTS 20): the next message says this one got no answer
                KeepUnsentNews(lost ?? NoAnswerNote("wake #" + number, problem, read: r.Ok));
                if (opening && !brief) WantOpeningAgain(wakeHours);   // its answer would have been its conversation's first review
            }
            bool openingReview = brief && _talk.Started && !RunFinished();
            if (openingReview) _talk.ReviewWanted = _talk.ReviewWanted == null || _talk.ReviewWanted.StartsWith(OpeningReviewWhy, StringComparison.Ordinal) ? OpeningReviewWhy : OpeningReviewWhy + "; and " + _talk.ReviewWanted.TrimEnd('.');
            _talk.AddWake(wakeHours);
            _talk.Wakes++;
            _talk.Number = number;
            _talk.Save();
            _mem.Save();
            _talk.Checkpoint(_lastUuid, meta?.Hours ?? _pokeHours, meta?.Date ?? when, meta?.LoadId ?? _mem.LoadId);
            double seconds = (DateTime.Now - noticed).TotalSeconds;
            LogCall("answer", "wake", r, number, when, meta, folder, answer, problem, retried, retriedStall, seconds, prompt.Length, opening, why: null, changed: changed);
            if (answer != null)
                Say("Wake #" + number + (opening ? " (a new conversation)" : "") + ": " + orders + " order" + (orders == 1 ? "" : "s") + (Count(answer, "watch") > 0 ? ", " + Count(answer, "watch") + " watch" + (Count(answer, "watch") == 1 ? "" : "es") : "")
                    + (Count(answer, BattleWordKey) > 0 ? ", " + Count(answer, BattleWordKey) + " word" + (Count(answer, BattleWordKey) == 1 ? "" : "s") + " to its commander" : "")
                    + " in " + seconds.ToString("0.0", CultureInfo.InvariantCulture) + " s; the conversation holds " + _talk.Tokens.ToString("N0", CultureInfo.InvariantCulture) + " tokens" + (changed.Length > 0 ? ". Notes: " + changed : "") + ".");
            else Say("Wake #" + number + ": NO ANSWER (" + problem + ") after " + seconds.ToString("0.0", CultureInfo.InvariantCulture) + " s.");
            _lastCallEnded = DateTime.Now;
            // Dec 7 (KNOWN-FAULTS 19): the opening review right after a brief first answer, in the same busy hold, unless another wake waits (then the loop answers it first, and the
            // review sits once none does: it is wanted)
            if (openingReview)
            {
                if (!WakeWaiting() && !Review(_talk.ReviewWanted)) _reviewFailedAt = DateTime.Now;
            }
            // war room 0.22.0 (item 6): past the hard ceiling, the handover follows the answer, and the next conversation begins at once while no wake waits; Dec 7 (KNOWN-FAULTS 61):
            // the busy mark held over the handover and the opening together (the wake's own hold already covers them; held here too, so the gap between them is never unmarked)
            else if (_talk.Started && HandoverTokens(_talk.Tokens) >= _c.CompactHardTokens && !RunFinished() && HandoverMayBeTried && OtherCampaign(true) == null)
                Hold("handover", () => HandoverThenOpen("this conversation is near the end of what one conversation can hold", meta));
            return r;
        }

        /// <summary>Why the review after a new conversation's brief first answer sits (KNOWN-FAULTS 19).</summary>
        internal const string OpeningReviewWhy = "your new conversation's opening strategy review, after the wake it began on";

        /// <summary>Why it sits again when that answer did not count.</summary>
        internal const string OpeningAgainWhy = "your new conversation's opening strategy review once more, since your first answer did not count";

        /// <summary>
        /// A conversation's opening whose answer did not count (Dec 23): nothing else would have it sit again, since a new conversation has no hour of a review yet, neither one set nor
        /// a last one to count a day from. Where one is due already it stays as it is.
        /// </summary>
        private void WantOpeningAgain(double hours)
        {
            if (_talk.Started && double.IsNaN(_talk.LastReviewHours) && ReviewDue(hours) == null) _talk.ReviewWanted = OpeningAgainWhy;
        }

        /// <summary>
        /// The note a message that got no answer leaves for the next one (Dec 7, KNOWN-FAULTS 20: the agent learned of a missed review only from the gap; "I missed the last review").
        /// </summary>
        internal static string NoAnswerNote(string what, string problem, bool read = false)
        {
            string p = (problem ?? "").Trim();
            int nl = p.IndexOf('\n');
            if (nl > 0) p = p.Substring(0, nl);
            if (p.Length > 160) p = p.Substring(0, 160) + "...";
            return "Your last message (" + what + ") got no answer: " + (read ? "your answer could not be read" : "the call failed before you replied") + (p.Length > 0 ? " (" + p.TrimEnd('.') + ")" : "")
                   + ", so nothing of it was carried out.";
        }

        /// <summary>The same when the message was asked and our own program broke off before its answer had reached the game (memory.goes-on): whether there was a reply isn't known here, so it isn't said.</summary>
        internal static string BrokeOffNote(string what) =>
            "Your last message (" + what + ") never brought an answer to the game: the program that passes your answers on broke off while it was being handled, so nothing of it was carried out.";

        /// <summary>
        /// The lords a wake names as left with no order (the module's "lords_no_order" line, Dec 7, KNOWN-FAULTS 17): put to the agent by the wake itself, so they count as asked about
        /// now and the lords question after its answer does not ask about them again.
        /// </summary>
        private void NoteLordsWoken(string why, double hours)
        {
            if (string.IsNullOrEmpty(why) || double.IsNaN(hours)) return;
            foreach (string raw in why.Replace("\r", "").Split('\n'))
            {
                string l = raw.TrimStart('-', ' ');
                if (!l.StartsWith(LordsNoOrderLine, StringComparison.Ordinal)) continue;
                foreach (Match m in Regex.Matches(l, @"\[([^\]\s]+)\]")) _askedAt[m.Groups[1].Value] = hours;
            }
        }

        /// <summary>How the module's line about lords left with no order begins (WakeRules: FreeLords).</summary>
        internal const string LordsNoOrderLine = "Lords left with no order";

        /// <summary>The range of review_in, in in-game hours: at most one review an hour, and none set further than ten days ahead.</summary>
        internal const double ReviewInMin = 1, ReviewInMax = 240;

        /// <summary>
        /// What an answer sets beyond its orders: the next strategy review's hour (review_in, or council_in), and for a review's answer, that a review sat. Since 0.18.2 only the
        /// agent sets when a review sits: a review that sets no next hour leaves none set (one set earlier by a wake's answer stands).
        /// </summary>
        private void AfterContinuous(JsonObject answer, double hours, bool review)
        {
            double? next = null;
            foreach (string k in new[] { "review_in", "council_in" })
                if (answer[k] is JsonValue v && v.TryGetValue(out double h)) { next = Math.Max(ReviewInMin, Math.Min(ReviewInMax, h)); break; }
            // war room 0.20.7: never further than a day ahead, and a review that sets none has the next a day after it
            if (_c.ReviewEveryHours > 0) next = next != null ? Math.Min(next.Value, _c.ReviewEveryHours) : review ? _c.ReviewEveryHours : (double?)null;
            if (double.IsNaN(hours)) return;
            if (review)
            {
                _talk.LastReviewHours = hours;
                _talk.Reviews++;
                _talk.NextReviewHours = next != null ? hours + next.Value : double.NaN;
                _talk.ReviewWanted = null;
            }
            else if (next != null) _talk.NextReviewHours = hours + next.Value;
        }

        // ---------- the conversation's calls ----------

        /// <summary>
        /// One call in the conversation: begun under a new session (the first) or resumed, with the system prompt and tools it began with, its one effort and thinking cap,
        /// the one-hour cache and Claude Code's compaction off. A call that stalls or runs away is asked once more. The conversation's size is kept after each.
        /// </summary>
        private CallResult Converse(string prompt, string kind, int number, int timeout, PokeMeta meta, out string folder, out bool retriedStall, IList<byte[]> images = null)
        {
            retriedStall = false;
            bool fresh = !_talk.Started;
            if (fresh)
            {
                _talk.SessionId = Guid.NewGuid().ToString();
                _mem.SessionId = _talk.SessionId;
                _mem.SessionStarted = false;
                RouteTool probe = Routes(meta ?? ReadMeta(-1), number, "opening", true);
                _talk.Routes = probe != null && !probe.BookOnly;
                _talk.PastTool = _talk.Past.Count > 0;
                _talk.SystemFile = SystemFile(_talk.Routes, false, true, _c.Files);
                _talk.SystemHash = _systemHash;
                _talk.StartedHours = meta?.Hours ?? _pokeHours;
                _talk.StartedWall = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                _talk.StartedWhy = _talk.NextWhy ?? "";
                _talk.LoadId = meta?.LoadId ?? _mem.LoadId;
                _talk.OwnTools = OwnToolNames(ReadShared(Path.Combine(_c.ChannelDir, "tools.txt")) ?? "");
                _talk.ToldHash = null;
                _talk.Context = ContextMode;
                _talk.Save();
            }
            else if (_talk.SystemFile == null || !File.Exists(_talk.SystemFile))
            {
                // its system prompt's file was cleared away: the same text written again keeps the cache only if nothing in it changed
                _talk.SystemFile = SystemFile(_talk.Routes, false, true, _c.Files);
                if (_systemHash != _talk.SystemHash) Say("Continuous: the system prompt this conversation began with is gone and its text has changed since; the next call writes the conversation into the cache again.");
                _talk.SystemHash = _systemHash;
            }
            RouteTool tools = ContinuousTools(meta ?? ReadMeta(-1), number, kind);
            folder = Path.Combine(_logDir, "calls", DateTime.Now.ToString("yyyyMMdd"), DateTime.Now.ToString("HHmmss") + "-" + kind + "-" + number);
            Directory.CreateDirectory(folder);
            Disk.Record(Path.Combine(folder, "prompt.txt"), prompt);
            Say((fresh ? "A new conversation" : "Conversation (" + _talk.Tokens.ToString("N0", CultureInfo.InvariantCulture) + " tokens)") + ": " + kind + " #" + number + "...");
            // a conversation taken back to an earlier save (0.18.7) resumes the old session just after its checkpoint, as the new session
            bool fork = !fresh && _talk.ForkFrom != null && _talk.ForkAt != null;
            if (!fresh && !fork) { _talk.SinceCheckpoint = true; _talk.Save(); }   // 0.18.8: whatever this call leaves in the conversation is past the last checkpoint
            if (!fresh) KeptTalk.Ensure(_mem.Dir, fork ? _talk.ForkFrom : _talk.SessionId, _c.ChannelDir, Say);   // 0.18.10: put back if Claude Code deleted it
            CallResult Call() => Guarded(kind, () => Claude.Run(_claude, _talk.SystemFile, prompt, _c.ContinuousModel, _c.ContinuousEffort, _c.ChannelDir, _c.Files, timeout, _c.ContinuousThinkingCap,
                                      fork ? _talk.ForkFrom : _talk.SessionId, !fresh, tools: tools, env: ContinuousEnv, stallSeconds: kind.StartsWith("handover", StringComparison.Ordinal) ? Claude.HandoverStallSeconds : 0,
                                      forkAt: fork ? _talk.ForkAt : null, forkTo: fork ? _talk.SessionId : null, images: images));
            CallResult r = Call();
            if (r.HandshakeLate) Say(kind + " #" + number + ": Claude Code took over 30 s to answer the tools' handshake; the message went anyway.");
            // a call that stalls or runs away is asked once more (0.18); Dec 7 (KNOWN-FAULTS 20): one that died without an answer, or that Claude Code ended in an error, is asked again
            // at once, twice at most, its error output kept in the call's folder (until then only its first line was kept, and the review was simply missed)
            double lost = 0;
            int attempt = 1;
            for (; !r.Ok && RetryWanted(r, attempt) && !RunFinished(); attempt++)
            {
                KeepFailure(folder, attempt, r);
                Say(kind + " #" + number + ": the call " + (r.Runaway ? "ran away" : r.Stalled ? "stalled" : "failed (" + FirstLine(r.Error) + ")") + " after " + r.Seconds.ToString("0", CultureInfo.InvariantCulture) + " s; asking again.");
                lost += r.Seconds;
                retriedStall = true;
                RetryFrom(_talk, fresh, ref fork, Say);
                _mem.SessionId = _talk.SessionId;
                _talk.Save();
                if (!r.Stalled && !r.Runaway && RetryPauseMs > 0) Thread.Sleep(RetryPauseMs);
                r = Call();
            }
            if (!r.Ok) KeepFailure(folder, attempt, r);
            r.Seconds += lost;
            Disk.Record(Path.Combine(folder, kind.EndsWith("retry", StringComparison.Ordinal) ? "raw-retry.jsonl" : "raw.jsonl"), r.Raw ?? "");
            KeepThinking(folder, r);
            // war room 0.22.0 (item 39): this call's own reads, kept with it before any follow-up question can make its own
            if (_c.Files) { AfterFilesCall(r); r.Reads = _lastReads; }
            // the session's running total, as Claude Code reports a resumed session's cost: this call's own is what it added
            if (r.Cost > 0)
            {
                double total = r.Cost;
                r.Cost = total >= _talk.CostSoFar - 1e-9 ? total - _talk.CostSoFar : total;
                _talk.CostSoFar = total;
            }
            if (r.Ok || (!fresh && r.Raw != null && r.Raw.Contains("\"type\":\"assistant\"")))
            {
                _talk.Started = true;
                _mem.SessionStarted = true;
                _talk.Messages++;
                if (fork) { _talk.ForkFrom = _talk.ForkAt = null; _mem.SessionId = _talk.SessionId; }
                if (r.LastUuid != null && !kind.StartsWith("handover", StringComparison.Ordinal)) _lastUuid = r.LastUuid;
                long size = r.LastContext > 0 ? r.LastContext : r.InTokens + r.CacheRead + r.CacheWrite + r.OutTokens;
                if (size > 0) _talk.Tokens = size;
                _mem.SessionTokens = _talk.Tokens;
                NoteReached(_talk, r, fresh);
                if (_talk.Unsent != null && prompt.Contains(_talk.Unsent, StringComparison.Ordinal)) _talk.Unsent = null;   // told: this message brought it (OpenWith)
            }
            _talk.Save();
            KeptTalk.Keep(_mem.Dir, _talk.SessionId, Say);   // 0.18.10: the agent's own copy, brought up to date
            _lastCallEnded = DateTime.Now;
            return r;
        }

        /// <summary>For the self-test: how long a retry of a failed call waits first (ms).</summary>
        internal static int RetryPauseMs = 2000;

        /// <summary>
        /// Is a failed call asked again (Dec 7, KNOWN-FAULTS 20)? A stall or a runaway once (attempt 1), as since 0.18; a call that ended with no answer by itself (Claude Code died) or
        /// in Claude Code's own error, twice. Never one stopped for its time (it would take as long again), cancelled, or refused because the run has finished.
        /// </summary>
        internal static bool RetryWanted(CallResult r, int attempt)
        {
            if (r == null || r.Ok) return false;
            if (r.Stalled || r.Runaway) return attempt <= 1;
            return (r.Died || r.Reported) && attempt <= 2;
        }

        /// <summary>
        /// Before a failed call is asked again (KNOWN-FAULTS 20): a conversation's first call, or a taken-back one's, is begun again under a new id (as since 0.18); a call within a
        /// conversation is asked again from just after the last message a call reached (a fork, as a reload takes it back), so what the failed call left (its message, the made-up
        /// "No response requested.") never stays in the conversation; when that message is not known, the conversation is resumed as it is.
        /// </summary>
        internal static void RetryFrom(Talk talk, bool fresh, ref bool fork, Action<string> say)
        {
            if (fresh || fork) { talk.SessionId = Guid.NewGuid().ToString(); return; }
            if (!string.IsNullOrEmpty(talk.LastUuid) && talk.LastUuidAt == talk.Messages && !string.IsNullOrEmpty(talk.SessionId))
            {
                talk.ForkFrom = talk.SessionId;
                talk.ForkAt = talk.LastUuid;
                talk.SessionId = Guid.NewGuid().ToString();
                fork = true;
                return;
            }
            say?.Invoke("Continuous: the last message this conversation reached is not known, so the failed call is asked again in the conversation as it stands.");
        }

        /// <summary>A call reached the conversation: the last message it reached (KNOWN-FAULTS 20), and a conversation's first call's size (KNOWN-FAULTS 53).</summary>
        internal static void NoteReached(Talk talk, CallResult r, bool fresh)
        {
            if (!string.IsNullOrEmpty(r.LastUuid)) { talk.LastUuid = r.LastUuid; talk.LastUuidAt = talk.Messages; }
            if (fresh && talk.Tokens > 0) talk.FirstTokens = talk.Tokens;
        }

        /// <summary>A failed call's whole error output and raw stream, kept in its folder (KNOWN-FAULTS 20: only the first line of the error output was kept, a line of "=" signs).</summary>
        internal static void KeepFailure(string folder, int attempt, CallResult r)
        {
            if (folder == null || r == null) return;
            try
            {
                string tag = attempt <= 1 ? "" : "-" + attempt;
                Disk.Record(Path.Combine(folder, "error" + tag + ".txt"), (r.Error ?? "no answer") + "\n\n" + (string.IsNullOrEmpty(r.ErrorOutput) ? "(Claude Code wrote nothing on its error output)" : r.ErrorOutput));
                if (r.Stalled || r.Runaway) Disk.Record(Path.Combine(folder, "raw-stalled" + tag + ".jsonl"), r.Raw ?? "");
                else Disk.Record(Path.Combine(folder, "raw-failed" + tag + ".jsonl"), r.Raw ?? "");
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private static string FirstLine(string s)
        {
            string t = (s ?? "").Trim();
            int nl = t.IndexOf('\n');
            return nl > 0 ? t.Substring(0, nl).Trim() : t;
        }

        /// <summary>
        /// Before a wake: the conversation's transcript (or the one it is to be taken back into) put back from the agent's own copy when Claude Code has deleted it; gone both
        /// ways, the conversation cannot be carried on, so this wake begins a new one from the handover and the notes (0.18.10, KeptTalk).
        /// </summary>
        private void CheckTranscript()
        {
            if (_talk == null || _mem == null || !_talk.Started) return;
            string need = _talk.ForkFrom != null && _talk.ForkAt != null ? _talk.ForkFrom : _talk.SessionId;
            if (KeptTalk.Ensure(_mem.Dir, need, _c.ChannelDir, Say) != KeptTalk.State.Missing) return;
            Say("Continuous: conversation " + need + " has no transcript left, in Claude Code or in the agent's own copies; this wake begins a new conversation from the handover and the notes.");
            _talk.Reset("the record of your last conversation was lost, so this one begins from your handover, your notes and a fresh report");
            _mem.SessionId = null;
            _mem.SessionStarted = false;
            _mem.SessionTokens = 0;
            _mem.Save();
        }

        /// <summary>
        /// The questions every call of the conversation is offered, the same set each time (a different set would make the next call write the conversation into the cache
        /// again): the way-finding questions when the conversation began with them, check_tool, and the question book's, read from the newest book in the channel.
        /// </summary>
        private RouteTool ContinuousTools(PokeMeta meta, int number, string call)
        {
            if (meta == null) return null;
            return new RouteTool(RouteTool.DefaultRoot(), _logDir, meta.Campaign, meta.Realm, number, call)
            {
                ChannelDir = _c.ChannelDir, BookPath = NewestBook(meta, number), ChronicleDir = _c.ChannelDir, Notes = NotesNow, BookOnly = !_talk.Routes, Refresh = FreshNow, PageRequest = PageNow,
                PastMem = _talk.PastTool ? _mem.Dir : null, PastIds = _talk.Past,
                // war room 0.22.0: the realm's measured enemy edge (item 9) and the usual order delay (item 4)
                EdgeFile = EdgeFile(), LagHours = UsualLag,
                // war room 0.25.1: the map question, offered with the way-finding ones (0.25.0 set it only on Room.Routes' tool, which a conversation's calls do not use)
                MapsOn = _c.MapTool && _talk.Routes,
                // a files agent's questions on its files (war room 0.20), offered from its conversation's start
                Shelf = _c.Files ? _shelf ??= new Shelf(_c.ChannelDir) { NoHumanPlayer = !_c.HumanPlayer, NoChancesPage = !_c.ChancesPage } : null, ShelfRefresh = _c.Files ? FilesRefresh : null, HistoryMem = _c.Files ? _mem.Dir : null
            };
        }

        /// <summary>The name the bridge looks for in the orders folder (its Channel.BookRequest), how long a question waits for the game, and how long a fresh book serves the next questions.</summary>
        internal const string BookRequest = "book-request";
        internal static TimeSpan FreshWait = TimeSpan.FromSeconds(8);
        internal const double FreshReuseSeconds = 2;

        /// <summary>
        /// The game's newest hour before a question of the agent's (0.18.1): asks the game to write the question book and the view file afresh from the newest hour it has
        /// copied (book-request in the orders folder), and waits for book\now.txt to name the request. The fresh book's path, or null when the game is not running or did not
        /// answer in time (the call's own book and view then answer). Questions asked together within two seconds share one fresh book.
        /// </summary>
        internal string FreshNow()
        {
            if (_freshPath != null && (DateTime.Now - _freshAt).TotalSeconds < FreshReuseSeconds) return _freshPath;
            if (!Fresh(out _) || !GameRunning()) return null;
            string orders = Path.Combine(_c.ChannelDir, "orders"), book = Path.Combine(_c.ChannelDir, "book");
            // war room 0.22.0 (item 12): a snapshot of this very in-game hour (the last one asked for, or the one the game wrote with a review's briefing) serves without
            // asking the game again: each request makes the game's one helper write several hundred thousand characters, in the lane that also moves the lords
            string same = SnapshotOfThisHour(book);
            if (same != null) { _freshPath = same; _freshAt = DateTime.Now; return same; }
            // war room 0.22.1 (Nov 26, run 20261126-1838-C2): once the game has missed a snapshot in this call, the rest of the call answers from the book it began
            // with; each later question no longer waits 8 s for another (one opening review waited 17 times, 2 1/4 minutes, about 20 in-game hours)
            if (_freshMissed) return null;
            Directory.CreateDirectory(orders);
            string id = BookRequest + "-" + DateTime.UtcNow.ToString("HHmmssfff", CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N").Substring(0, 6);
            string tmp = Path.Combine(_c.ChannelDir, id + ".json.part"), request = Path.Combine(orders, id + ".json");
            File.WriteAllText(tmp, "{\"asked\":\"" + DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture) + "\"}");
            Disk.Move(tmp, request);
            var wait = Stopwatch.StartNew();
            bool started = false;
            // Dec 7 (KNOWN-FAULTS 22): once the game says it has started this very book (book\started.txt names the request), the wait goes on up to FreshStartedWait: 61 of a run's
            // 97 withdrawn books were built whole and thrown away, a median 5 s of the helper's time each
            // (Dec 25: looked at once the time is up; it was looked at only in its last 60 ms, which a busy computer sleeps past, and the book was withdrawn though it had been started)
            while (true)
            {
                string[] stamp = (ReadShared(Path.Combine(book, "now.txt")) ?? "").Replace("\r", "").Split('\n');
                if (stamp.Length > 0 && stamp[0] == id)
                {
                    string problem = stamp.Length > 3 ? stamp[3].Trim() : "";
                    if (problem.Length > 0) { Say("Fresh book: the game could not write it (" + problem + ")."); return null; }
                    _freshPath = Path.Combine(book, "now.json");
                    _freshAt = DateTime.Now;
                    if (wait.Elapsed > FreshWait) Say("Fresh book: the game had started it, so the question waited " + wait.Elapsed.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture) + " s for it.");
                    return _freshPath;
                }
                if (wait.Elapsed >= (started ? FreshStartedWait : FreshWait) && (started || !(started = BookStarted(book, id)))) break;
                Thread.Sleep(50);
            }
            Withdraw(request, id);
            _freshMissed = true;
            Say("Fresh book: the game did not answer within " + (int)(started ? FreshStartedWait : FreshWait).TotalSeconds + " s" + (started ? " (it had started the book)" : "")
                + "; this question and the rest of this call are answered from the book the call began with.");
            return null;
        }

        /// <summary>
        /// War room 0.26.0 (module 0.30.0): an enemy's whole page asked of the game when the agent looks it up (GamePage); null when the game is not running or made none
        /// (the look-up then gives the page's first line and says so).
        /// </summary>
        internal string PageNow(string key)
        {
            if (!GameRunning()) return null;
            string page = GamePage.Ask(_c.ChannelDir, key, out string problem);
            if (page == null) Say("Page " + key + ": the game gave none (" + problem + ").");
            return page;
        }

        /// <summary>How long a question waits for a fresh book the game has said it started (KNOWN-FAULTS 22).</summary>
        internal static TimeSpan FreshStartedWait = TimeSpan.FromSeconds(30);

        /// <summary>The game has started writing the fresh book of this request (module: book\started.txt's first line names it).</summary>
        internal static bool BookStarted(string bookDir, string id)
        {
            string first = (ReadShared(Path.Combine(bookDir, "started.txt")) ?? "").Replace("\r", "").Split('\n')[0].Trim();
            return first.Length > 0 && first == id;
        }

        /// <summary>
        /// A snapshot request given up on (contract c, item 12): taken back while the game has not picked it up; once it has, an empty (id).withdrawn beside it tells the game to skip
        /// writing it (in 185 cases the game wrote a snapshot nobody used). True when the mark was written.
        /// </summary>
        internal static bool Withdraw(string request, string id)
        {
            bool taken = !File.Exists(request);
            if (!taken)
            {
                try { File.Delete(request); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                taken = File.Exists(request);   // still there: the game has it open
            }
            if (!taken) return false;
            try { File.WriteAllText(Path.Combine(Path.GetDirectoryName(request), id + ".withdrawn"), ""); return true; }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        private static readonly Regex BookHours = new Regex("\"hours\"\\s*:\\s*(-?[0-9.]+)", RegexOptions.Compiled);

        /// <summary>book\now.json when it is of the game's current in-game hour (clock.txt) and was written in the last ten minutes; null otherwise.</summary>
        internal string SnapshotOfThisHour(string bookDir)
        {
            string now = Path.Combine(bookDir, "now.json");
            try
            {
                if (!File.Exists(now) || (DateTime.Now - File.GetLastWriteTime(now)).TotalMinutes > 10) return null;
                ReadClock();
                if (double.IsNaN(_pokeHours)) return null;
                char[] head = new char[16384];
                int got;
                using (var fs = new FileStream(now, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var sr = new StreamReader(fs, Encoding.UTF8)) got = sr.ReadBlock(head, 0, head.Length);
                Match m = BookHours.Match(new string(head, 0, got));
                if (!m.Success || !double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double h)) return null;
                return Math.Floor(h + 1e-6) == Math.Floor(_pokeHours + 1e-6) ? now : null;
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        /// <summary>The game's newest hour for a review's files: a snapshot of this hour if there is one, else asked for.</summary>
        private string FreshBookOrAsk() => FreshNow();

        /// <summary>The question book of this poke, else the newest one in the channel, else this poke's path (the book's questions then say none is written yet).</summary>
        private string NewestBook(PokeMeta meta, int number)
        {
            string own = BookFor(meta, number);
            if (own != null) return own;
            string dir = Path.Combine(_c.ChannelDir, "book");
            try
            {
                if (Directory.Exists(dir))
                {
                    string newest = Directory.GetFiles(dir, "poke-*.json").OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
                    if (newest != null) return newest;
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return Path.Combine(dir, "poke-" + number + ".json");
        }

        // ---------- the opening of a conversation ----------

        /// <summary>
        /// The first message of a new conversation, before its wake or review: why it begins, the agent's handover (or the old story so far), its notes, its chronicle since
        /// the handover, and the whole realm now (the briefing, and the situation report unless the message that follows is itself the whole report: a first look).
        /// </summary>
        internal string Opening(PokeMeta meta, int number, string follows, out int gapLines)
        {
            gapLines = 0;
            _mem.View(out string story, out double storyHours, out string storyDate, out string notes, out _);
            var sb = new StringBuilder();
            string why = string.IsNullOrWhiteSpace(_talk.NextWhy) ? "the first of your realm's conversations" : _talk.NextWhy.Trim().TrimEnd('.');
            sb.AppendLine("A NEW CONVERSATION BEGINS: " + why + ".");
            sb.AppendLine("From here on this conversation is your memory: every wake, every strategy review and every answer of yours stays in it until your next handover.");
            sb.AppendLine();
            bool handover = story.StartsWith("HANDOVER", StringComparison.Ordinal);
            if (story.Length > 0)
            {
                sb.AppendLine(handover ? "YOUR HANDOVER (written by you, as of " + storyDate + ")" : "THE STORY SO FAR (as of " + storyDate + ", written by your chronicler before you kept your own memory)");
                sb.AppendLine(story.Trim());
            }
            else sb.AppendLine("(No handover yet: this is your realm's first conversation. Your notes and the report below are your memory.)");
            sb.AppendLine();
            string past = PastTalk.OpeningLine(_mem.Dir, _talk.Past);
            if (past != null) sb.AppendLine(past).AppendLine();
            sb.AppendLine("YOUR NOTES (your plan, what you know of each enemy, your lessons; change them with \"plan\", \"enemies\" and \"lessons\")");
            sb.AppendLine(notes);
            sb.AppendLine();
            List<ChronicleLine> gap = Gap(storyHours, meta);
            gapLines = gap.Count;
            if (gap.Count > 0)
            {
                sb.AppendLine("YOUR CHRONICLE SINCE " + (handover ? "THE HANDOVER" : story.Length > 0 ? "THE STORY" : "IT BEGAN") + " (" + gap.Count + " lines, oldest first)");
                int skip = Math.Max(0, gap.Count - MaxGapLines);
                if (skip > 0) sb.AppendLine("- (" + skip + " earlier lines: ask chronicle about a lord, holding or realm)");
                foreach (ChronicleLine l in gap.Skip(skip)) sb.AppendLine("- " + l.Date + " · " + l.Text);
                sb.AppendLine();
            }
            bool briefed = Fresh(out _) && BriefingFor(false);
            string briefing = briefed ? ReadShared(Path.Combine(_c.ChannelDir, "council.txt")) ?? "" : "";
            string situation = briefed && follows != null ? ReadShared(Path.Combine(_c.ChannelDir, "report.txt")) ?? "" : "";
            if (briefing.Length > 0 || situation.Length > 0)
            {
                sb.AppendLine("THE WHOLE REALM NOW (written for the start of this conversation)");
                if (briefing.Length > 0) sb.AppendLine(briefing.Trim()).AppendLine();
                if (situation.Length > 0) sb.AppendLine(Trim(situation, meta?.Hours ?? _pokeHours, review: false, opening: true).Trim()).AppendLine();
            }
            sb.AppendLine("Begin with a strategy review in this answer (see \"Strategy reviews\" in your instructions): set your watches, and \"review_in\" for your next review (nothing else calls one). " + (follows != null ? "The " + follows + " follows." : "Your first look follows."));
            sb.AppendLine();
            return sb.ToString();
        }

        // ---------- what a wake's message keeps ----------

        /// <summary>Sections a wake never repeats (the conversation already holds them): the chronicle's last two days.</summary>
        private static readonly string[] WakeDrops = { "RECENT HISTORY" };
        /// <summary>Sections a wake shows only this many in-game hours after it last showed them (unless they are the news's own): each region in a line, the purse.</summary>
        private static readonly Dictionary<string, double> WakeEvery = new Dictionary<string, double> { ["THE REST OF THE WAR"] = 12, ["YOUR PURSE"] = 24 };
        /// <summary>Sections a review leaves out when the briefing already has them.</summary>
        private static readonly string[] ReviewDups = { "YOUR PURSE", "YOUR ENEMY, THE HUMAN PLAYER", "YOUR CAPTURED LORDS" };

        /// <summary>
        /// A wake's message (0.18): the poke less what this conversation already holds. Kept whole: why it is woken, its watches, the clock and what changed. Left out: the
        /// chronicle's last two days. Shown again only after some hours: each region in a line, the purse. Any other section exactly as last shown becomes one line, and the
        /// long rule paragraphs a section opens with are shown once a conversation.
        /// </summary>
        internal string Slim(string pokeText, double hours, bool opening)
        {
            var sb = new StringBuilder();
            List<KeyValuePair<string, string>> blocks = Blocks(pokeText);
            foreach (KeyValuePair<string, string> b in blocks)
            {
                string head = b.Key, body = b.Value;
                if (head == null) { sb.AppendLine(body.TrimEnd()).AppendLine(); continue; }
                string key = Key(head);
                if (!opening && WakeDrops.Any(d => key.StartsWith(d, StringComparison.Ordinal))) continue;
                if (!opening && Always(key) == false)
                {
                    KeyValuePair<string, double> every = WakeEvery.FirstOrDefault(kv => key.StartsWith(kv.Key, StringComparison.Ordinal));
                    if (every.Key != null && _talk.SentAt.TryGetValue(every.Key, out double at) && !double.IsNaN(hours) && hours - at < every.Value)
                    {
                        sb.AppendLine(head + ": not repeated (shown " + Math.Round(hours - at) + " hours ago in this conversation; ask list for it now).").AppendLine();
                        continue;
                    }
                }
                sb.AppendLine(Shown(head, body, hours, mayShort: !opening && Always(key) == false)).AppendLine();
            }
            return sb.ToString().Replace("\r\n", "\n").TrimEnd() + "\n";
        }

        /// <summary>The situation report for a review or an opening: less what the briefing has (a review), less the chronicle's last two days (a review: the conversation holds them).</summary>
        internal string Trim(string report, double hours, bool review, bool opening)
        {
            var sb = new StringBuilder();
            foreach (KeyValuePair<string, string> b in Blocks(report))
            {
                if (b.Key == null) { sb.AppendLine(b.Value.TrimEnd()).AppendLine(); continue; }
                string key = Key(b.Key);
                if (review && (ReviewDups.Any(d => key.StartsWith(d, StringComparison.Ordinal)) || key.StartsWith("RECENT HISTORY", StringComparison.Ordinal))) continue;
                sb.AppendLine(Shown(b.Key, b.Value, hours, mayShort: review && !opening)).AppendLine();
            }
            return sb.ToString().Replace("\r\n", "\n").TrimEnd() + "\n";
        }

        /// <summary>A section as this message shows it: one line when it is exactly as the conversation last saw it (mayShort), and without the rule paragraphs it already saw.</summary>
        private string Shown(string head, string body, double hours, bool mayShort) => ShownIn(_talk, head, body, hours, mayShort);

        /// <summary>Shown, for any conversation (the continuous lieutenant's too, 0.18.4).</summary>
        internal static string ShownIn(Talk talk, string head, string body, double hours, bool mayShort)
        {
            string key = Key(head);
            string hash = Hash(body.Trim());
            if (mayShort && talk.Sent.TryGetValue(key, out string was) && was == hash)
                return head + ": as in your last message that showed it.";
            talk.Sent[key] = hash;
            talk.SentAt[key] = hours;
            var sb = new StringBuilder();
            sb.Append(head);
            foreach (string line in body.Split('\n'))
            {
                string l = line.TrimEnd();
                if (l.Length == 0) continue;
                // a rule paragraph (a long line that is no list item): once a conversation
                if (l.Length >= 160 && !l.StartsWith("-", StringComparison.Ordinal) && !l.StartsWith(" ", StringComparison.Ordinal))
                {
                    string h = Hash(l);
                    if (!talk.Static.Add(h)) continue;
                }
                sb.Append('\n').Append(l);
            }
            return sb.ToString();
        }

        /// <summary>The sections every wake shows whole (true), or that may be shortened (false).</summary>
        private static bool Always(string key) =>
            key.StartsWith("WHY YOU ARE ASKED NOW", StringComparison.Ordinal) || key.StartsWith("YOUR WATCHES", StringComparison.Ordinal) || key.StartsWith("THE CLOCK", StringComparison.Ordinal)
            || key.StartsWith("WHAT CHANGED", StringComparison.Ordinal) || key.StartsWith("REPORT FOR", StringComparison.Ordinal) || key.StartsWith("POKE #", StringComparison.Ordinal);

        /// <summary>A section's heading without its counts and dates in brackets, so "YOUR ORDERS IN FORCE HERE (18 of 50)" and "(17 of 50)" are one section.</summary>
        internal static string Key(string head)
        {
            int b = head.IndexOf(" (", StringComparison.Ordinal);
            string k = (b > 0 ? head.Substring(0, b) : head).Trim();
            int c = k.IndexOf(',');
            if (k.StartsWith("REPORT FOR", StringComparison.Ordinal) || k.StartsWith("POKE #", StringComparison.Ordinal)) return c > 0 ? k.Substring(0, c) : k;
            return k;
        }

        /// <summary>A report's blocks, split at its blank lines: each with its heading (its first line, when that is a heading) and the rest, or a null heading and all of it.</summary>
        internal static List<KeyValuePair<string, string>> Blocks(string text)
        {
            var list = new List<KeyValuePair<string, string>>();
            foreach (string block in (text ?? "").Replace("\r", "").Split(new[] { "\n\n" }, StringSplitOptions.RemoveEmptyEntries))
            {
                string b = block.Trim('\n');
                if (b.Trim().Length == 0) continue;
                int nl = b.IndexOf('\n');
                string first = (nl < 0 ? b : b.Substring(0, nl)).Trim();
                list.Add(IsHeading(first) ? new KeyValuePair<string, string>(first, nl < 0 ? "" : b.Substring(nl + 1)) : new KeyValuePair<string, string>(null, b));
            }
            return list;
        }

        /// <summary>A report's section heading: its words before any bracket in capitals ("HOLDINGS HERE (3 of your 55, ...)"); never a list item or the poke's own first line.</summary>
        internal static bool IsHeading(string line)
        {
            if (line.Length < 4 || line.StartsWith("-", StringComparison.Ordinal) || line.StartsWith("POKE #", StringComparison.Ordinal)) return false;
            int b = line.IndexOf(" (", StringComparison.Ordinal);
            string words = b > 0 ? line.Substring(0, b) : line;
            return words.Count(char.IsLetter) >= 4 && !words.Any(char.IsLower);
        }

        // ---------- its instructions and order library, told when they change (war room 0.19.2) ----------

        /// <summary>
        /// When the instructions or the order library changed since what this conversation knows (it keeps the system prompt it began with, so the cache
        /// holds): each line that is new or reads differently, as it now stands. Null for a conversation not yet begun, or nothing changed.
        /// </summary>
        private string InstructionsNote()
        {
            if (!_talk.Started) return null;
            string now = SystemFile(_talk.Routes, false, true, false);   // the instructions as they stand now (this conversation keeps its own)
            return InstructionsChange(_talk, now, _systemHash, _logDir, Say);
        }

        /// <summary>InstructionsNote, for any conversation (the continuous lieutenant's too): the text it knows against the text now, told once.</summary>
        internal static string InstructionsChange(Talk talk, string nowFile, string nowHash, string logDir, Action<string> say = null)
        {
            if (talk == null || !talk.Started || string.IsNullOrEmpty(nowHash)) return null;
            string known = talk.ToldHash ?? talk.SystemHash;
            if (string.IsNullOrEmpty(known) || known == nowHash) return null;
            string knownFile = Path.Combine(logDir, "system-" + known + ".md");
            if (!File.Exists(knownFile) && talk.SystemHash == known && talk.SystemFile != null) knownFile = talk.SystemFile;
            if (!File.Exists(knownFile) || nowFile == null || !File.Exists(nowFile))
            {
                talk.ToldHash = nowHash;
                say?.Invoke("Continuous: the instructions changed since this conversation began, but the text it knows is gone, so what changed cannot be told.");
                return null;
            }
            string note = InstructionsDiff(File.ReadAllText(knownFile), File.ReadAllText(nowFile), out int lines);
            talk.ToldHash = nowHash;
            if (note == null) return null;
            say?.Invoke("Continuous: the instructions changed since this conversation knew them (" + known + " to " + nowHash + "); its next message tells the " + lines + (lines == 1 ? " line" : " lines") + " that changed.");
            return note;
        }

        private static readonly Regex BoldBullet = new Regex(@"^- \*\*([^*]+)\*\*", RegexOptions.Compiled);
        private static readonly Regex Principle = new Regex(@"^(\d+)\. \*\*", RegexOptions.Compiled);
        private static readonly Regex CapsHeading = new Regex(@"^[A-Z][A-Z ,'\u2019-]{5,}(\s*\(|$)", RegexOptions.Compiled);

        /// <summary>A line's name, so a line that reads differently is known for the one it replaces: a bold bullet (an order, a rule), a numbered principle, a heading.</summary>
        private static string LineKey(string line)
        {
            Match m = BoldBullet.Match(line);
            if (m.Success) return "b:" + m.Groups[1].Value;
            m = Principle.Match(line);
            if (m.Success) return "p:" + m.Groups[1].Value;
            if (line.StartsWith("#", StringComparison.Ordinal)) return "h:" + line.TrimStart('#', ' ');
            return null;
        }

        private static bool IsInstructionsHeading(string line) => line.StartsWith("#", StringComparison.Ordinal) || CapsHeading.IsMatch(line)
                                                      || (line.EndsWith(":", StringComparison.Ordinal) && line.Length < 200 && !line.StartsWith("-", StringComparison.Ordinal));

        /// <summary>
        /// The lines of the instructions now that the old text lacks, under the heading each stands in, and those dropped, line by line (a paragraph or a bullet
        /// is one line in these files). The agent's own tools are left out: OwnToolsChange tells them. Null when nothing differs.
        /// </summary>
        internal static string InstructionsDiff(string before, string now, out int count)
        {
            count = 0;
            static List<string> Lines(string t) => t.Replace("\r", "").Split('\n').Select(l => l.TrimEnd()).Where(l => l.Trim().Length > 0).ToList();
            List<string> o = Lines(before), n = Lines(now);
            var oldSet = new HashSet<string>(o, StringComparer.Ordinal);
            var newSet = new HashSet<string>(n, StringComparer.Ordinal);
            var oldKeys = new HashSet<string>(o.Select(LineKey).Where(k => k != null), StringComparer.Ordinal);
            var newKeys = new HashSet<string>(n.Select(LineKey).Where(k => k != null), StringComparer.Ordinal);
            var body = new StringBuilder();
            string heading = null, shown = null;
            bool own = false;
            foreach (string line in n)
            {
                if (IsInstructionsHeading(line))
                {
                    heading = line.Trim();
                    own = line.StartsWith("YOUR OWN TOOLS", StringComparison.Ordinal);
                    if (oldSet.Contains(line) || own) continue;
                }
                if (own || oldSet.Contains(line)) continue;
                string key = LineKey(line);
                if (heading != shown && heading != null && heading != line.Trim()) { body.AppendLine().AppendLine("In " + heading.TrimStart('#', ' ').TrimEnd(':') + ":"); shown = heading; }
                body.AppendLine((key != null && oldKeys.Contains(key) ? "(reads differently now) " : "(new) ") + line);
                count++;
            }
            var gone = new List<string>();
            own = false;
            foreach (string line in o)
            {
                if (IsInstructionsHeading(line)) { own = line.StartsWith("YOUR OWN TOOLS", StringComparison.Ordinal); if (own) continue; }
                if (own || newSet.Contains(line)) continue;
                string key = LineKey(line);
                if (key != null && newKeys.Contains(key)) continue;
                gone.Add(line.Length > 160 ? line.Substring(0, 160) + "..." : line);
            }
            if (count == 0 && gone.Count == 0) return null;
            var sb = new StringBuilder();
            sb.AppendLine("YOUR INSTRUCTIONS CHANGED (this conversation keeps them word for word as they were when it began; below is each line that is new or reads differently now, as it now stands, and where it differs from what you have, it holds)");
            sb.Append(body.ToString().TrimStart('\n', '\r'));
            if (gone.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("No longer in your instructions:");
                foreach (string g in gone) sb.AppendLine("- " + g);
                count += gone.Count;
            }
            string text = sb.ToString().Replace("\r\n", "\n").TrimEnd();
            const int Cap = 60000;
            if (text.Length > Cap) text = text.Substring(0, Cap) + "\n... (more changed than one message tells; the lines above come first in your instructions)";
            return text;
        }

        // ---------- its own tools, told when they change ----------

        private static readonly Regex OwnTool = new Regex(@"^- \*\*([a-z0-9_]+)\*\* \(yours, (v\d+|one-off)\)", RegexOptions.Compiled | RegexOptions.Multiline);

        /// <summary>The agent's own tools in the order library ("name vN"), from its YOUR OWN TOOLS.</summary>
        internal static List<string> OwnToolNames(string library)
        {
            int i = library.IndexOf("YOUR OWN TOOLS", StringComparison.Ordinal);
            if (i < 0) return new List<string>();
            return OwnTool.Matches(library.Substring(i)).Select(m => m.Groups[1].Value + " " + m.Groups[2].Value).ToList();
        }

        /// <summary>
        /// When the agent's own tools changed since the conversation began (its system prompt keeps the library as it was then, so the cache holds): the tools kept or changed
        /// since, each with its line in the library, and those retired.
        /// </summary>
        private string OwnToolsNote()
        {
            string library = ReadShared(Path.Combine(_c.ChannelDir, "tools.txt"));
            if (library == null || !_talk.Started) return null;
            return OwnToolsChange(_talk, library);
        }

        /// <summary>OwnToolsNote, for any conversation (the continuous lieutenant's too, 0.18.4): null when its own tools are as the conversation knows them.</summary>
        internal static string OwnToolsChange(Talk talk, string library)
        {
            List<string> now = OwnToolNames(library);
            if (now.SequenceEqual(talk.OwnTools)) return null;
            var added = now.Except(talk.OwnTools).ToList();
            var gone = talk.OwnTools.Where(t => !now.Any(n => n.Split(' ')[0] == t.Split(' ')[0])).Select(t => t.Split(' ')[0]).ToList();
            talk.OwnTools = now;
            var sb = new StringBuilder();
            sb.AppendLine("YOUR OWN TOOLS CHANGED (your instructions keep the library as it was when this conversation began; this is what changed since)");
            int at = library.IndexOf("YOUR OWN TOOLS", StringComparison.Ordinal);
            string own = at >= 0 ? library.Substring(at).Replace("\r", "") : "";
            foreach (string t in added)
            {
                string name = t.Split(' ')[0];
                string line = own.Split('\n').FirstOrDefault(l => l.StartsWith("- **" + name + "**", StringComparison.Ordinal));
                sb.AppendLine(line ?? "- **" + name + "** (" + t.Split(' ')[1] + ")");
            }
            if (gone.Count > 0) sb.AppendLine("- Retired: " + string.Join(", ", gone) + ".");
            return sb.ToString().TrimEnd();
        }

        // ---------- the memory of the campaign, and a reload ----------

        /// <summary>
        /// The memory of the poke's campaign and its conversation. A new load of the game at the hour the conversation reached carries the conversation on (told); a load of an
        /// earlier save puts the memory back to that history, as the written memory does, and the next message begins a new conversation from the handover written before it.
        /// </summary>
        internal string EnsureContinuous(PokeMeta meta)
        {
            string campaign = meta?.Campaign ?? LatestCampaign() ?? _mem?.Campaign ?? "unknown";
            if (_mem == null || _mem.Campaign != campaign)
            {
                TakeUp(campaign, meta?.Hours ?? double.NaN);
                // ended during a repeated call (Dec 25): state.json still names the conversation that call was forked from (RetryFrom), which is whole. The next call forks it again, under
                // another new id, since Claude Code may have begun the last one
                if (_talk.ForkFrom != null && _talk.ForkAt != null && _talk.ForkFrom == _mem.SessionId) _talk.SessionId = _mem.SessionId = Guid.NewGuid().ToString();
                else if (_talk.SessionId != null && _talk.SessionId != _mem.SessionId) _talk.Reset("your memory was found without the conversation it belonged to");
                Say("Memory of campaign " + campaign + ": " + _mem.Dir + (_talk.Started ? "; its conversation holds " + _talk.Tokens.ToString("N0", CultureInfo.InvariantCulture) + " tokens" : "; no conversation yet") + ".");
            }
            if (meta == null || string.IsNullOrEmpty(meta.LoadId) || meta.LoadId == _mem.LoadId) return null;
            // read before anything is changed: refused, the load is taken up again from its beginning (Dec 25)
            List<string> marks = _talk.Checkpoints();
            int dropped = _talk.ForgetWakesAfter(meta.LoadedAt);
            ForgetLeavesAfter(meta.LoadedAt);   // war room 0.22.0: lords left to the game's AI after the loaded hour were never left in this game
            if (dropped > 0) Say("Memory: " + dropped + " wake" + (dropped == 1 ? "" : "s") + " after the loaded hour (" + meta.LoadedAtDate + ") no longer count among the day's wakes.");
            // 0.18.10: the agent's own copies of every conversation this campaign's memory names; 0.18.9: the earlier conversations this save's history holds, kept word for word (a handover's copy not made yet is made now)
            KeptTalk.KeepAll(_mem.Dir, _talk, out _, Say);
            PastTalk.Mend(_mem.Dir, Say);
            _talk.Past = PastTalk.Visible(_mem.Dir, meta.Before, meta.LoadedAt);
            _talk.Save();
            _talk.AfterHandover = false;
            bool samePoint = _talk.Started && _talk.SessionId == _mem.SessionId && !double.IsNaN(_mem.LastHours) && !double.IsNaN(meta.LoadedAt) && meta.LoadedAt >= _mem.LastHours - 0.5;
            // 0.18.8: something was sent after the last checkpoint (a call unanswered, a handover that never came): that is past the save too, so back to the checkpoint
            if (samePoint && _talk.SinceCheckpoint && _talk.RollBack(meta.Before, meta.LoadedAt, out string kept, marks))
            {
                _mem.LoadId = meta.LoadId;
                _mem.SessionId = _talk.SessionId;
                _mem.SessionStarted = true;
                _mem.SessionTokens = _talk.Tokens;
                _mem.Save();
                _talk.LoadId = meta.LoadId;
                _talk.Save();
                Say("Memory: the game was loaded again at " + meta.LoadedAtDate + "; what the conversation was sent after its answer of " + kept + " is taken out, and it carries on from that answer.");
                return "THE GAME WAS LOADED AGAIN at " + meta.LoadedAtDate + ". This conversation has been taken back to just after your answer of " + kept
                       + ": anything you were sent after it did not happen in this game. Your orders in force and your watches carry on as the news says.";
            }
            if (_talk.AfterHandover)
            {
                // the last mark was a handover: the next wake begins the conversation that follows it
                _mem.LoadId = meta.LoadId;
                _mem.Save();
                _talk.LoadId = meta.LoadId;
                _talk.Save();
                return null;
            }
            if (samePoint)
            {
                _mem.LoadId = meta.LoadId;
                _mem.Save();
                _talk.LoadId = meta.LoadId;
                _talk.Save();
                Say("Memory: the game was loaded again at " + meta.LoadedAtDate + ", where the conversation left off; it carries on.");
                return "THE GAME WAS LOADED AGAIN at " + meta.LoadedAtDate + ", where this conversation left off. Your orders in force and your watches carry on as the news says.";
            }
            bool had = _talk.Started;
            EnsureMemory(meta);
            // the campaign's one conversation, taken back to just where it stood at the save (0.18.7); a new one only when the save is older than it
            if (_talk.RollBack(meta.Before, meta.LoadedAt, out string back, marks))
            {
                _talk.LoadId = meta.LoadId;
                _talk.Save();
                _mem.SessionId = _talk.SessionId;
                _mem.SessionStarted = true;
                _mem.SessionTokens = _talk.Tokens;
                _mem.LoadId = meta.LoadId;
                _mem.Save();
                Say("Memory: an earlier save was loaded (" + meta.LoadedAtDate + "): the conversation goes back to its answer of " + back + " (" + _talk.Tokens.ToString("N0", CultureInfo.InvariantCulture) + " tokens) and carries on from there.");
                return "THE GAME WAS LOADED FROM AN EARLIER SAVE, of " + meta.LoadedAtDate + ". This conversation has been taken back to where it stood then, just after your answer of " + back
                       + ": what you saw, ordered and learned after that did not happen. Your orders in force and your watches are as they stood at that save.";
            }
            // the save's history last saw a handover (0.18.8): the next wake begins the conversation that follows it, from it
            if (_talk.AfterHandover)
            {
                _talk.LoadId = meta.LoadId;
                _talk.Save();
                Say("Memory: a save from after the handover of " + back + " was loaded: the next wake begins a new conversation from it.");
                return null;
            }
            _talk.Unsent = _talk.ReviewWanted = null;   // of a game that did not happen
            if (had || _talk.SessionId != null)
                _talk.Reset("the game was loaded from a save of " + meta.LoadedAtDate + ", earlier than your last conversation reached, so what it held after that day did not happen; it begins from what you knew then");
            return null;
        }

        // ---------- strategy reviews ----------

        /// <summary>
        /// Why a strategy review should sit now, or null: a big event in a wake's news (council_after), at once, or the hour the agent set for it (0.18.2). No daily default
        /// and no gap between reviews: without an hour set and no big event, none sits.
        /// </summary>
        internal string ReviewDue(double nowHours)
        {
            if (!_c.Council || _talk == null || !_talk.Started || double.IsNaN(nowHours)) return null;
            if ((_talk.Context ?? "report") != ContextMode) return null;   // a conversation of the other kind ends at the next wake (war room 0.20)
            if (_talk.ReviewWanted != null) return _talk.ReviewWanted;
            if (!double.IsNaN(_talk.NextReviewHours) && nowHours >= _talk.NextReviewHours - 1e-6) return "the hour you set for it has come";
            // war room 0.20.7: a review every day at least (run 20261125-0020-C2: the agent set them four to seven days apart and stopped minding its realm)
            if (_c.ReviewEveryHours > 0 && !double.IsNaN(_talk.LastReviewHours) && nowHours - _talk.LastReviewHours >= _c.ReviewEveryHours - 1e-6) return "a day has passed since your last strategy review (one sits every day)";
            return null;
        }

        private void ReviewIfDue()
        {
            if (_mem == null || _talk == null || !_talk.Started || (DateTime.Now - _reviewFailedAt).TotalMinutes < 5 || RunFinished() || OtherCampaign() != null) return;
            ReadClock();
            string why = ReviewDue(_pokeHours);
            if (why == null || !Fresh(out _) || !MayAsk()) return;
            // war room 0.22.5: the busy mark from the review's start (its briefing asked for) to its answer written
            Hold("review", () => { if (!Review(why)) _reviewFailedAt = DateTime.Now; });
        }

        /// <summary>
        /// War room 0.22.5 (the game's pace): the in-game hour the next strategy review falls due, by the same rules as ReviewDue: 0 when a big event wants one now, NaN when
        /// none is set (no conversation yet, councils off, a conversation of the other kind, or another campaign's loaded in the game).
        /// </summary>
        internal double NextReviewAt()
        {
            Talk talk = _talk;   // asked by the chronicler's thread too
            if (!_c.Council || talk == null || !talk.Started || OtherCampaign() != null) return double.NaN;
            if ((talk.Context ?? "report") != ContextMode) return double.NaN;
            if (talk.ReviewWanted != null) return 0;
            double at = talk.NextReviewHours;
            if (_c.ReviewEveryHours > 0 && !double.IsNaN(talk.LastReviewHours))
            {
                double every = talk.LastReviewHours + _c.ReviewEveryHours;
                at = double.IsNaN(at) ? every : Math.Min(at, every);
            }
            return at;
        }

        /// <summary>
        /// How long a review waits for the game to take the answer just before it (0.19); the self-test shortens it. War room 0.22.0 (item 22): 3 s, not 15 (the game takes an answer in a
        /// median 0.42 s, and each review began with about 24 s of waiting).
        /// </summary>
        internal static int ReviewWaitMs = 3000;

        /// <summary>
        /// A strategy review in the conversation (0.18): why it sits, the briefing of the whole realm from the game's newest hour, and the situation report less what the briefing and the
        /// conversation already hold. War room 0.22.0: a files agent's new conversation may begin with one (right after a handover, item 6), and every review opens with the big news,
        /// the refusals, and how long a review's orders take to land.
        /// </summary>
        internal bool Review(string why)
        {
            if (RunFinished()) return false;
            DateTime began = DateTime.Now;
            _lastUuid = null;
            if (OtherCampaign(true) is string other) { Say("Strategy review: not held. The game has loaded campaign " + other + ", and this conversation is of " + _mem.Campaign + "."); return false; }
            PokeMeta meta = ReadMeta(-1);
            if (meta == null) return false;
            int number = meta.Number;
            if (!double.IsNaN(_pokeHours) && _pokeHours > meta.Hours && _clockDate != null) { meta.Hours = _pokeHours; meta.Date = _clockDate; }
            bool opening = !_talk.Started;
            if (opening && !_c.Files) return false;   // a report agent's conversation begins with its next wake, as before
            if (!MayAsk()) return false;
            // 0.19: a review right after an answer waits for the game to take that answer's orders, so its briefing shows them, and is told what became of them
            string lastFile = _lastOrdersFile, fate = null;
            bool recent = lastFile != null && (DateTime.Now - _lastOrdersAt).TotalSeconds < 600;
            if (recent) fate = AnswerFate(lastFile, _receiptsMark, ReviewWaitMs);
            if (!BriefingFor(false)) return false;
            string briefing = ReadShared(Path.Combine(_c.ChannelDir, "council.txt")) ?? "";
            string situation = ReadShared(Path.Combine(_c.ChannelDir, "report.txt")) ?? "";
            var sb = new StringBuilder();
            if (opening) { _talk.Sent.Clear(); _talk.SentAt.Clear(); _talk.Static.Clear(); }
            object[] mark = _talk.Mark();
            if (_c.Files)
            {
                // a files agent's review (war room 0.20): its files built from the newest hour, and its message only that it sits and why
                BuildShelf(meta, FreshBookOrAsk() ?? NewestBook(meta, number), null, situation, briefing, fate: fate);
                if (opening) sb.Append(FilesOpening());
                sb.Append(OpenWith(meta, null));
                string fnotes = InstructionsNote();
                if (!string.IsNullOrEmpty(fnotes)) sb.AppendLine(fnotes).AppendLine();
                sb.Append(FilesReview(number, why));
                // war room 0.22.0 (item 11, contract e): how long a review's orders take to land, the game's own figure for review answers
                string lag = ReviewLagLine();
                if (lag != null) sb.Append(lag).Append('\n');
                // war room 0.20.7: the review's digest (the money, the lords with no order, the question); its lords still with no order put to it again after its answer (0.21.0)
                sb.AppendLine().Append(ReviewDigest(meta.Hours));
                _reviewUnordered = _c.EveryLordOrdered ? _digestUnordered : null;
                return ReviewCall(sb.ToString().Replace("\r\n", "\n"), why, meta, number, mark, began, briefing.Length, situation.Length, opening);
            }
            sb.Append(OpenWith(meta, null));
            string notes = Join(OwnToolsNote(), InstructionsNote());
            if (!string.IsNullOrEmpty(notes)) sb.AppendLine(notes).AppendLine();
            sb.AppendLine("STRATEGY REVIEW, " + meta.Date);
            sb.AppendLine("Why it sits now: " + why.TrimEnd('.') + ".");
            sb.AppendLine("This is not a wake: it is your strategy review (see \"Strategy reviews\" in your instructions). Answer with one JSON object that says \"poke\": " + number + ".");
            sb.AppendLine();
            if (recent)
            {
                sb.AppendLine(fate != null
                    ? "WHAT BECAME OF YOUR LAST ANSWER, as the game answered it (the briefing below was written after this):\n" + fate
                    : "YOUR LAST ANSWER had not reached the game when this review was written (the game may be paused); its orders are checked and carried out as the game takes them, and your next wake says what became of them. Do not give them again.");
                sb.AppendLine();
            }
            sb.AppendLine(briefing.Trim()).AppendLine();
            sb.Append(Trim(situation, meta.Hours, review: true, opening: false));
            return ReviewCall(sb.ToString().Replace("\r\n", "\n"), why, meta, number, mark, began, briefing.Length, situation.Length, false);
        }

        /// <summary>A review's call, its answer kept and logged (the report agent's and the files agent's alike); opening: it begins a new conversation.</summary>
        private bool ReviewCall(string prompt, string why, PokeMeta meta, int number, object[] mark, DateTime began, int briefingChars, int situationChars, bool opening = false)
        {
            // Dec 7 (KNOWN-FAULTS 53): the conversation's first review (its opening, or the one right after the wake it began on) sets the size its growth counts from
            bool firstReview = _talk.Reviews == 0 && _talk.Wakes <= 1;
            CallResult r = Converse(prompt, "review", number, _c.CouncilTimeoutSeconds, meta, out string folder, out bool stall);
            if (!Reached(r)) _talk.Restore(mark);
            JsonObject answer = null;
            string problem = r.Ok ? Extract(r.Text, number, out answer) : r.Error;
            bool retried = false;
            if (answer == null && r.Ok)
            {
                retried = true;
                CallResult r2 = Converse("Your review's answer could not be read: " + problem + ". Reply again with ONLY the JSON object, nothing before or after it.", "review-retry", number, _c.ContinuousTimeoutSeconds, meta, out _, out _);
                problem = r2.Ok ? Extract(r2.Text, number, out answer) : r2.Error;
                r.Add(r2);
            }
            if (answer != null) answer = DecisionCheck(answer, number, meta, "review", r);   // 0.25.0, option 3 (docs/MAPS.md)
            string changed = "", lost = null;
            if (answer != null)
            {
                answer["kind"] = "council";
                CheckWatchNames(answer);
                if (!Give(number, answer, "your strategy review", "council", folder, ref problem, out lost)) answer = null;
            }
            if (answer != null)
            {
                // it has sat from here on, whatever becomes of its records: until Dec 23 an error among them had it sit again in five minutes, and its orders given twice
                // war room 0.22.0 (item 22): a new conversation's first review counts once its answer has landed
                AfterContinuous(answer, opening ? LandedHours(meta.Hours) : meta.Hours, true);
                changed = Remember(answer, number, meta.Date, meta);
                TakeLeaves(answer, meta.Hours, meta.Date);
                Disk.Record(Path.Combine(folder, "answer.json"), answer.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
                if (firstReview && _talk.Tokens > 0) _talk.FirstTokens = _talk.Tokens;
            }
            List<Unordered> unordered = _reviewUnordered;
            _reviewUnordered = null;
            if (answer != null && unordered != null) AskAfterReview(number, answer, meta, unordered, opening ? "opening" : "review");
            if (answer != null) _missedUnordered = null;   // this review's own digest listed them
            else
            {
                // Dec 7 (KNOWN-FAULTS 20): the next message says this review got no answer, and its digest's lords are still put to the agent after its next wake's answer
                KeepUnsentNews((lost ?? NoAnswerNote("your strategy review: " + (why ?? "").Trim().TrimEnd('.'), problem, read: r.Ok)) + " The review sits again.");
                if (unordered != null && unordered.Count > 0) _missedUnordered = unordered;
                WantOpeningAgain(meta.Hours);
            }
            _talk.Save();
            _mem.Save();
            _talk.Checkpoint(_lastUuid, meta.Hours, meta.Date, meta.LoadId ?? _mem.LoadId);
            double seconds = (DateTime.Now - began).TotalSeconds;
            LogCall("council", "review", r, number, meta.Date, meta, folder, answer, problem, retried, stall, seconds, prompt.Length, opening, why, changed, briefingChars, situationChars,
                    openingReview: opening || (why ?? "").StartsWith(OpeningReviewWhy, StringComparison.Ordinal) || why == OpeningAgainWhy);
            int orders = answer?["orders"] is JsonArray a ? a.Count : 0;
            if (answer != null) Say("Strategy review" + (opening ? " (a new conversation)" : "") + ": " + orders + " order" + (orders == 1 ? "" : "s") + " in " + seconds.ToString("0", CultureInfo.InvariantCulture) + " s; next by " + Program.When(_talk.NextReviewHours) + ".");
            else Say("Strategy review: NO ANSWER (" + problem + ") after " + seconds.ToString("0", CultureInfo.InvariantCulture) + " s.");
            _lastCallEnded = DateTime.Now;
            return answer != null;
        }

        /// <summary>
        /// The in-game hour an answer reached the game (war room 0.22.0, item 22): the game's clock just after the call, which is when its orders go in; the hour asked when the
        /// clock says nothing newer. An opening counted as that hour's review even though its answer landed 25 to 47 hours later.
        /// </summary>
        private double LandedHours(double asked)
        {
            ReadClock();
            return !double.IsNaN(_pokeHours) && (double.IsNaN(asked) || _pokeHours > asked) ? _pokeHours : asked;
        }

        /// <summary>
        /// The game's own figure for how long a review's orders take to land (contract e: the delay line names "Review answers: about N hours (M for one in ten)"), from the clock
        /// line the files keep; null when the game gives none.
        /// </summary>
        internal string ReviewLagLine()
        {
            string clock = _shelf?.ClockLine ?? "";
            Match m = Regex.Match(clock, @"Review answers:[^()]*\([^)]*\)\.?");
            if (!m.Success) m = Regex.Match(clock, @"Review answers:.*?(\.(\s|$)|$)");
            return m.Success ? "How long a review's orders take to land, as the game measures it: " + m.Value.Trim() : null;
        }

        // ---------- the handover ----------

        private DateTime _handoverFailedAt = DateTime.MinValue;

        /// <summary>
        /// The moments of a handover: the player's own battle beginning (spare.txt fresh; the clock stands still), once the conversation holds compact_at_tokens; the game closing
        /// (its program gone, after it was seen running), once it holds compact_at_close_tokens and the conversation's cache is still warm; and (war room 0.22.0, item 6) a quiet
        /// moment once it holds compact_at_tokens: the game running and no wake waiting (the loop answers every wake first), right after a review, say.
        /// </summary>
        private void HandoverIfDue()
        {
            bool battle = SpareWord();
            bool closed = GameClosed();
            if (_mem == null || _talk == null || !_talk.Started || RunFinished() || OtherCampaign() != null) return;
            long size = HandoverTokens(_talk.Tokens);
            // Dec 7 (KNOWN-FAULTS 61): each handover with the opening after it under one busy mark, as a review is (ReviewIfDue): between the two nothing marked the war room busy, and a
            // memory restart saved and quit there
            if (battle && size >= _c.CompactAtTokens) Hold("handover", () => HandoverThenOpen("the human player's battle has begun, and the clock stands still while it lasts", null));
            else if (closed && size >= _c.CompactAtCloseTokens && (DateTime.Now - _lastCallEnded).TotalMinutes < 55) Hold("handover", () => Handover("the game has been closed", null));
            else if (QuietHandoverDue(_talk.Tokens) && Fresh(out _) && GameRunning() && !WakeWaiting())
                Hold("handover", () => { if (!HandoverThenOpen("this conversation has grown long, so it is handed over now, in a quiet moment with no wake waiting", null)) _handoverFailedAt = DateTime.Now; });
        }

        /// <summary>A quiet-moment handover is due: the conversation is as far as compact_at_tokens (HandoverTokens), and the last one that failed was five minutes ago or more.</summary>
        internal bool QuietHandoverDue(long tokens) => HandoverTokens(tokens) >= _c.CompactAtTokens && HandoverMayBeTried;

        /// <summary>The last handover that failed or was put off was five minutes ago or more.</summary>
        private bool HandoverMayBeTried => (DateTime.Now - _handoverFailedAt).TotalMinutes >= 5;

        /// <summary>
        /// Dec 7 (KNOWN-FAULTS 53): the size the handover's thresholds (compact_at_tokens, compact_at_close_tokens, compact_hard_tokens) are compared with: the conversation's growth
        /// past its opening, compact_growth_tokens of growth standing for compact_at_tokens, so the size of the instructions (the doctrine set is twice the facts-only set) no longer
        /// decides how often a conversation is handed over. Its whole size when the opening's size is not known or compact_growth_tokens is 0.
        /// </summary>
        internal long HandoverTokens(long tokens) => HandoverTokens(_talk, _c, tokens);

        internal static long HandoverTokens(Talk talk, Config c, long tokens)
        {
            if (talk == null || c == null || c.CompactGrowthTokens <= 0 || talk.FirstTokens <= 0) return tokens;
            return tokens - talk.FirstTokens + (c.CompactAtTokens - c.CompactGrowthTokens);
        }

        /// <summary>A wake waits to be answered.</summary>
        private bool WakeWaiting() => NewestPoke(out string t, out _) > _lastAnswered && t != null;

        /// <summary>
        /// The handover, and (a files agent, the game running, no wake waiting) the new conversation begun at once with a strategy review, so the next wake, however urgent, does not
        /// pay for the opening (item 6: openings took 100 to 287 s, 14 to 57 in-game hours). True when the handover was written.
        /// </summary>
        internal bool HandoverThenOpen(string why, PokeMeta meta)
        {
            if (!Handover(why, meta)) return false;
            if (_c.Files && !RunFinished() && Fresh(out _) && !WakeWaiting())
            {
                ReadClock();
                if (!Review("your new conversation begins with this strategy review, in a quiet moment")) { _reviewFailedAt = DateTime.Now; Say("The new conversation did not begin in the quiet moment; the next wake begins it."); }
            }
            return true;
        }

        /// <summary>The game has just said the player's own battle began (spare.txt), once each time; a word older than two minutes (one from before this war room began) is let go.</summary>
        private bool SpareWord()
        {
            string file = Path.Combine(_c.ChannelDir, "spare.txt");
            try
            {
                if (!File.Exists(file)) return false;
                DateTime written = File.GetLastWriteTimeUtc(file);
                if (written == _spareWord) return false;
                _spareWord = written;
                return (DateTime.UtcNow - written).TotalSeconds <= SpareFreshSeconds;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        private static readonly Regex GameProcess = new Regex(@"^(Bannerlord(\.Native)?|Bannerlord\.BLSE\.\w+)$", RegexOptions.Compiled);

        /// <summary>Is the game's program running (under BLSE, Bannerlord.BLSE.Launcher)?</summary>
        internal static bool GameRunning()
        {
            if (GameRunningForTest.HasValue) return GameRunningForTest.Value;
            Process[] all;
            try { all = Process.GetProcesses(); }
            catch (Exception e) when (e is InvalidOperationException || e is System.ComponentModel.Win32Exception) { return true; }   // not known: not taken as closed
            bool found = false;
            foreach (Process p in all)
            {
                try { if (!found && GameProcess.IsMatch(p.ProcessName)) found = true; }
                catch (InvalidOperationException) { }
                finally { p.Dispose(); }
            }
            return found;
        }

        /// <summary>The game's program has gone, having been seen running by this war room: true once. Looked at every five seconds.</summary>
        private bool GameClosed()
        {
            if ((DateTime.Now - _gameLooked).TotalSeconds < 5) return false;
            _gameLooked = DateTime.Now;
            bool running = GameRunning();
            if (running) { _gameSeen = true; return false; }
            if (!_gameSeen) return false;
            _gameSeen = false;
            Say("Continuous: the game has been closed.");
            return true;
        }

        /// <summary>
        /// The agent writes its handover in the conversation (0.18), in the shape its instructions give; it is kept as the memory's story (with its snapshot, so a reload of an
        /// earlier save finds the handover of its day) and as handover-*.md, and the conversation ends: the next wake begins a new one from it. True when it was written.
        /// </summary>
        internal bool Handover(string why, PokeMeta meta)
        {
            if (_talk == null || !_talk.Started || RunFinished()) return false;
            // paid for only when it could be kept (Dec 23): the memory's files written now, as they must be after it (with story.md held, every wake past the ceiling paid for one)
            if (!_mem.Save())
            {
                _handoverFailedAt = DateTime.Now;
                Say("Handover: put off, NOT ASKED for: the memory's files cannot be written now, so it could not be kept. The conversation carries on; looked at again in five minutes.");
                return false;
            }
            DateTime began = DateTime.Now;
            meta ??= ReadMeta(-1);
            ReadClock();
            double hours = !double.IsNaN(_pokeHours) ? _pokeHours : meta?.Hours ?? double.NaN;
            string date = _clockDate ?? meta?.Date ?? "";
            int number = meta?.Number ?? Math.Max(0, _lastAnswered);
            long before = _talk.Tokens, firstBefore = _talk.FirstTokens;
            // the game's own list of the orders in force, the lords with none and the watches, for the handover's parts 4 and 5 (0.18.1): fresh when the game runs, else the last it wrote
            string facts = _c.Files ? null : HandoverFacts(GameRunning() && Fresh(out _));
            string prompt = _c.Files ? FilesHandoverPrompt(why, date) : "WRITE YOUR HANDOVER NOW: " + why.TrimEnd('.') + ". This conversation ends with it. Your next message begins a new conversation that holds only your instructions, "
                            + "this handover, your notes, your chronicle since and a fresh report of your realm, so put in it everything you will need that those do not hold "
                            + "(this conversation stays readable word for word through the past question, but keep at hand what you will need). Write it as "
                            + "\"Your handover\" in your instructions says, in its parts and in your own voice, as plain text beginning with the word HANDOVER and the date (" + date + "). No JSON and no orders: "
                            + "your orders in force and your watches carry on as they are."
                            + (facts != null ? " Write part 4 (orders in force) and part 5 (watches) from the game's own list below, adding what only you know: why each group has its order, what would end it, and which orders are on trial.\n\n" + facts : "");
            Say("Handover (" + why + "): the conversation holds " + before.ToString("N0", CultureInfo.InvariantCulture) + " tokens...");
            CallResult r = Converse(prompt, "handover", number, Math.Max(_c.CouncilTimeoutSeconds, 600), meta, out string folder, out bool stall);
            string text = r.Ok ? (_c.Files ? FilesHandover(r.Text, hours, date) : HandoverText(r.Text)) : null;
            bool retried = false;
            if (text == null && r.Ok)
            {
                retried = true;
                CallResult r2 = Converse(_c.Files ? "That is not a handover in the shape asked for. Reply again with ONLY the JSON object: {\"pages\": [...], \"handover\": \"HANDOVER ...\"}."
                                                  : "That is not a handover in the shape your instructions give. Write it again: plain text beginning with HANDOVER, every part in it.", "handover-retry", number, Math.Max(_c.CouncilTimeoutSeconds, 600), meta, out _, out _);
                text = r2.Ok ? (_c.Files ? FilesHandover(r2.Text, hours, date) : HandoverText(r2.Text)) : null;
                r.Seconds += r2.Seconds;
                r.OutTokens += r2.OutTokens;
                r.Cost += r2.Cost;
            }
            bool kept = false;
            string refused = null;
            if (text != null)
            {
                _mem.View(out _, out _, out _, out _, out int generation);
                // the conversation ends only with its handover written (Dec 23): refused, it carries on, and is handed over later
                kept = _mem.SetStory(text, hours, date, generation) && _mem.Save();
                if (!kept && _mem.Unsaved) refused = "its file could not be written";
                if (kept)
                {
                    _mem.Snapshot(hours, date, _mem.LastPoke, "handover");
                    Disk.Keep("The handover's own file", () => Disk.Write(Path.Combine(_mem.Dir, "handover-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".md"), text + "\n", new UTF8Encoding(false)));
                    Disk.Record(Path.Combine(folder, "handover.md"), text + "\n", new UTF8Encoding(false));
                    string ended = _talk.SessionId;
                    _talk.MarkHandover(hours, date, _mem.LoadId, why.TrimEnd('.'), ended);
                    PastTalk.KeepEnded(_talk, _mem.Dir, ended, hours, date, _mem.LoadId, why.TrimEnd('.'), Say);
                    _talk.Reset("your last conversation ended with your handover (" + why.TrimEnd('.') + ", " + date + ")");
                    _mem.SessionId = null;
                    _mem.SessionStarted = false;
                    _mem.SessionTokens = 0;
                    _mem.Save();
                }
            }
            double seconds = (DateTime.Now - began).TotalSeconds;
            Log(new
            {
                kind = "handover", continuous = true, at = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture), poke = number, when = date, why, model = _c.ContinuousModel,
                effort = _c.ContinuousEffort, thinking_cap = _c.ContinuousThinkingCap, ok = kept, retried, stall_retry = stall, seconds = Math.Round(seconds, 2), call_seconds = Math.Round(r.Seconds, 2),
                tokens_in = r.InTokens, tokens_out = r.OutTokens, thinking = r.Thinking, cache_read = r.CacheRead, cache_write = r.CacheWrite, cache_write_1h = r.CacheWrite1h, cost_usd_list = r.Cost,
                conversation_tokens = before, first_tokens = firstBefore > 0 ? firstBefore : (long?)null, handover_words = Words(text), facts_chars = facts?.Length ?? 0, campaign = _mem.Campaign, folder, run = RunTag(meta, out string hArm), arm = hArm, realm = meta?.Realm,
                problem = kept ? null : r.Error ?? refused ?? "no handover in its answer"
            });
            if (!kept) _handoverFailedAt = DateTime.Now;
            Say(kept ? "Handover written (" + Words(text) + " words, " + seconds.ToString("0", CultureInfo.InvariantCulture) + " s); the next wake begins a new conversation from it."
                     : "Handover: NOT WRITTEN (" + (r.Error ?? refused ?? "no handover in its answer") + "); the conversation carries on.");
            return kept;
        }

        /// <summary>The sections of a report the handover's list takes: every order in force (here and elsewhere), the lords with none, the watches.</summary>
        private static readonly string[] FactSections = { "YOUR ORDERS IN FORCE", "LORDS WITH NO ORDER", "YOUR WATCHES" };

        /// <summary>
        /// The game's own list for the handover's parts 4 and 5 (0.18.1): the orders in force, the lords with none and the watches, from the newest the game wrote. When the game
        /// runs (live), a fresh briefing is asked for first, so the situation report holds every order from its newest hour; at its close, the newer of the last situation report
        /// and the last wake's report (whose orders section names every other order in a line). Null when neither holds them.
        /// </summary>
        internal string HandoverFacts(bool live)
        {
            if (live) RequestBriefing(out _);
            string pokeFile = Path.Combine(_c.ChannelDir, "poke.txt"), reportFile = Path.Combine(_c.ChannelDir, "report.txt"), councilFile = Path.Combine(_c.ChannelDir, "council.txt");
            DateTime pokeAt = File.Exists(pokeFile) ? File.GetLastWriteTimeUtc(pokeFile) : DateTime.MinValue, reportAt = File.Exists(reportFile) ? File.GetLastWriteTimeUtc(reportFile) : DateTime.MinValue;
            if (pokeAt == DateTime.MinValue && reportAt == DateTime.MinValue) return null;
            bool fromReport = reportAt > pokeAt;
            string source = ReadShared(fromReport ? reportFile : pokeFile) ?? "";
            string council = fromReport ? ReadShared(councilFile) ?? "" : "";
            string asOf = fromReport ? DateAfter(council, "COUNCIL BRIEFING FOR") : DateAfter(source, "POKE #");
            var parts = new List<string>();
            var taken = new HashSet<string>(StringComparer.Ordinal);
            foreach (string text in new[] { source, council })
                foreach (KeyValuePair<string, string> b in Blocks(text))
                {
                    if (b.Key == null) continue;
                    string key = Key(b.Key), which = FactSections.FirstOrDefault(f => key.StartsWith(f, StringComparison.Ordinal));
                    if (which == null || !taken.Add(which)) continue;
                    parts.Add((b.Key + "\n" + b.Value.TrimEnd()).Trim());
                }
            if (!parts.Any(p => p.StartsWith("YOUR ORDERS IN FORCE", StringComparison.Ordinal))) return null;
            return "THE GAME'S OWN LIST FOR YOUR HANDOVER (as of " + (asOf.Length > 0 ? asOf : "its last report") + (live ? "" : ", the last the game wrote before it closed")
                   + "): your orders in force, the lords with none, and your watches. Orders you gave, or that ended, after that are in this conversation.\n\n" + string.Join("\n\n", parts) + "\n";
        }

        /// <summary>The date on a report's first line that begins so ("POKE #12, Autumn 3, 1087, 10:00"): what follows its first comma; empty when there is none.</summary>
        private static string DateAfter(string text, string prefix)
        {
            foreach (string line in (text ?? "").Replace("\r", "").Split('\n'))
            {
                if (!line.StartsWith(prefix, StringComparison.Ordinal)) continue;
                int c = line.IndexOf(", ", StringComparison.Ordinal);
                return c > 0 ? line.Substring(c + 2).Trim() : "";
            }
            return "";
        }

        /// <summary>The handover in an answer: from the word HANDOVER on, without code fences; null when there is none or it is too short to be one.</summary>
        internal static string HandoverText(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            string t = text.Replace("\r", "");
            int i = t.IndexOf("HANDOVER", StringComparison.Ordinal);
            if (i < 0) return null;
            t = t.Substring(i).Replace("```", "").Trim();
            return t.Length >= 400 ? t : null;
        }

        // ---------- for the self-test ----------

        internal Talk TalkNow => _talk;
        /// <summary>
        /// "WarRoom handover --dir (agent) [--why text]" (0.19): the agent writes its handover now, in the campaign of the newest poke, and its conversation ends, so the next wake begins a
        /// new one from it under the instructions as they stand then (Nov 13: the doctrine was rewritten, and each agent was to carry on in a fresh conversation without losing what it
        /// knew). Run with the war room stopped. 0 when it was written, or there was no conversation to hand over.
        /// </summary>
        internal int HandoverNow(string why)
        {
            PokeMeta meta = ReadMeta(-1);
            if (meta == null) { Say("Handover: no poke yet, so there is no conversation to hand over."); return 0; }
            if (!double.IsNaN(meta.Hours)) _pokeHours = meta.Hours;
            EnsureContinuous(meta);
            if (_talk == null || !_talk.Started) { Say("Handover: campaign " + (_mem?.Campaign ?? "?") + " has no conversation under way, so the next wake begins a new one anyway."); return 0; }
            return Handover(why, meta) ? 0 : 1;
        }

        internal void UseForTest(Memory m, Talk t) { _mem = m; _talk = t; }
        /// <summary>For the self-test (war room 0.22.0): whether the game's program counts as running (null: it is looked for).</summary>
        internal static bool? GameRunningForTest;
        internal void HandoverIfDueForTest() => HandoverIfDue();
        internal int LastAnsweredForTest { get => _lastAnswered; set => _lastAnswered = value; }
        internal void NoteOrderedForTest(JsonObject answer, double hours) => NoteOrdered(answer, hours);
        internal void AskAboutLordsForTest(int number, List<Unordered> lords, PokeMeta meta) => AskAboutLords(number, lords, meta, "wake", "after your answer to wake #" + number);
        internal void CheckTranscriptForTest() => CheckTranscript();
        internal void WantReview(string why) => _talk.ReviewWanted = why;
        /// <summary>For the self-test: the next review's hour an answer would leave (review true: the answer is a review's).</summary>
        internal double Review_In(string answer, double hours, bool review) { _talk.NextReviewHours = double.NaN; AfterContinuous((JsonObject)JsonNode.Parse(answer), hours, review); return _talk.NextReviewHours; }

        // ---------- helpers ----------

        /// <summary>Did the message reach the conversation (an answer, or at least the model began one)?</summary>
        private static bool Reached(CallResult r) => r.Ok || (r.Raw != null && r.Raw.Contains("\"type\":\"assistant\""));

        private static string DayKey(double hours) => double.IsNaN(hours) ? "?" : Math.Floor(hours / 24).ToString(CultureInfo.InvariantCulture);

        private void LogCall(string kind, string call, CallResult r, int number, string when, PokeMeta meta, string folder, JsonObject answer, string problem, bool retried, bool stall, double seconds,
                             int messageChars, bool opening, string why = null, string changed = "", int briefingChars = 0, int situationChars = 0, bool openingReview = false)
        {
            // war room 0.22.0: the run of the poke, else the run the game has open (item 40); the reads of this very call (item 39)
            string run = RunTag(meta, out string arm);
            var reads = r.Reads;
            Log(new
            {
                kind, call, continuous = true, at = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture), poke = number, when, why, model = _c.ContinuousModel,
                effort = _c.ContinuousEffort, thinking_cap = _c.ContinuousThinkingCap, ok = answer != null, problem, retried, stall_retry = stall,
                seconds = Math.Round(seconds, 2), call_seconds = Math.Round(r.Seconds, 2), api_ms = r.ApiMs, ttft_ms = r.TtftMs, turns = r.Turns,
                tokens_in = r.InTokens, tokens_out = r.OutTokens, thinking = r.Thinking, cache_read = r.CacheRead, cache_write = r.CacheWrite, cache_write_1h = r.CacheWrite1h, cost_usd_list = r.Cost,
                answer_began_ms = Math.Round(r.FirstTextMs), memory = "continuous", context_tokens = r.LastContext, conversation_tokens = _talk.Tokens, conversation_messages = _talk.Messages,
                new_conversation = opening, session = _talk.SessionId, notes_chars = _mem.Notes.Length, notes_changed = changed, campaign = _mem.Campaign,
                // Dec 7 (KNOWN-FAULTS 19, 53): the conversation's opening review (its first message, or the review right after the wake it began on), and the size its growth counts from
                opening_review = openingReview ? true : (bool?)null, first_tokens = _talk.FirstTokens > 0 ? _talk.FirstTokens : (long?)null,
                orders = answer?["orders"] is JsonArray a ? a.Count : 0, watches = Count(answer, "watch"), review_in = answer?["review_in"]?.ToString(), denied = r.Denied, folder, written = answer != null,
                run, arm, realm = meta?.Realm, system_hash = _talk.SystemHash, library_hash = LibraryHash(), thinking_chars = r.ThinkingText.Length,
                tools = Count(answer, "tools"), diplomacy = Count(answer, "diplomacy"), letters = Count(answer, "letters"), message_chars = messageChars,
                briefing_chars = briefingChars, situation_chars = situationChars, wakes_today = _talk.WakesOn(meta?.Hours ?? _pokeHours),
                // a files agent (war room 0.20): how long its files took to build, what they flagged, and what it read
                context = ContextMode, shelf_ms = _c.Files ? Math.Round(_lastShelfMs, 1) : (double?)null, shelf_changes = _c.Files ? _lastShelfChanges : (int?)null,
                pages_read = _c.Files ? reads.reads : (int?)null, read_steps = _c.Files ? reads.steps : (int?)null, opens = _c.Files ? reads.opens : (int?)null,
                pages = _c.Files ? reads.pages : null, page_writes = _c.Files && answer != null ? changed : null
            });
        }
    }
}
