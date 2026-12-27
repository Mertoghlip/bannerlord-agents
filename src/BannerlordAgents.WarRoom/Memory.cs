using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace BannerlordAgents.WarRoom
{
    /// <summary>One line of the realm's chronicle, as the bridge writes it into the channel (chronicle.jsonl).</summary>
    internal sealed class ChronicleLine
    {
        public double Hours;
        public string Date = "", Kind = "", Text = "";
    }

    /// <summary>
    /// A realm's memory between the agent's answers (docs/MEMORY.md), one folder per campaign in the agent's folder
    /// (memory\&lt;campaign&gt;\):
    /// - notes.md, the ruler's notes, which only the agent changes, through its answers: its plan (replaced), what it
    ///   knows about each enemy (one line per name, replaced by name) and its lessons (added; the chronicler merges them
    ///   when there are too many);
    /// - story.md, the story so far, which the chronicler rewrites from the bridge's chronicle in quiet moments;
    /// - state.json: how far the story reaches, the last poke answered and its in-game hour, this load of the game, and
    ///   the conversation (in the one-long-conversation mode);
    /// - snapshots.jsonl: the notes and the story after every change, with the in-game hour, so a reload of an earlier
    ///   save cuts the memory back to that date.
    /// Each file is written beside the old one and swapped in.
    /// </summary>
    internal sealed class Memory
    {
        public readonly string Campaign, Dir;
        public string Notes = "", Story = "";
        public double StoryHours = double.NaN, LastHours = double.NaN;
        public string StoryDate = "", LoadId = "", SessionId;
        /// <summary>The test run and arm of the latest poke (0.13): each snapshot of the notes and story carries them, for the run's bundle.</summary>
        public string Run, Arm;
        public int LastPoke = -1;
        public long SessionTokens;
        public bool SessionStarted;
        /// <summary>Goes up at every cut-back, so a story written meanwhile, from lines now cut, is thrown away.</summary>
        public int Generation;
        /// <summary>
        /// The pages of the realm's files the agent and its chronicler write (war room 0.20, docs/FILES.md): "plan/front-south" to its text, when, why and by whom. Kept in
        /// pages.json and in every snapshot, so a load puts back the pages of its save's history, as it does the notes. Keys starting with "." are the memory's own marks.
        /// </summary>
        public Dictionary<string, PageRec> Pages = new Dictionary<string, PageRec>(StringComparer.Ordinal);

        private static readonly object Gate = new object();
        public const string Title = "# Notes of the war council";

        private Memory(string campaign, string dir)
        {
            Campaign = campaign;
            Dir = dir;
            _snapshots = new LineFile(SnapshotFile, "The memory's snapshot");
        }

        private readonly LineFile _snapshots;

        private string NotesFile => Path.Combine(Dir, "notes.md");
        private string StoryFile => Path.Combine(Dir, "story.md");
        private string StateFile => Path.Combine(Dir, "state.json");
        private string SnapshotFile => Path.Combine(Dir, "snapshots.jsonl");
        private string PagesFile => Path.Combine(Dir, "pages.json");
        public string HistoryDir => Path.Combine(Dir, "history");

        /// <summary>
        /// The memory of one campaign. The first time, the old single journal (journal.md, from before memory was kept per
        /// campaign) becomes its notes: the plan and the lessons carry over, the list of lords' tasks does not (the orders in
        /// force say it every poke). The journal is then renamed, so it is never read twice.
        /// </summary>
        /// <param name="nowHours">The in-game hour of the poke that opens it. Notes taken over from the old journal are
        /// kept as of that hour, so loading a save from before it starts the realm afresh: the journal belonged to another
        /// run of the game (first live test, Oct 9: a Summer 9 save got notes written at Summer 17).</param>
        /// <exception cref="IOException">A file of it is there and cannot be read (Dec 25): the memory is not opened on empty notes, which the next save would write over the real ones.</exception>
        public static Memory Open(Config c, string campaign, Action<string> say, double nowHours = double.NaN)
        {
            string safe = Safe(string.IsNullOrWhiteSpace(campaign) ? "unknown" : campaign);
            var m = new Memory(campaign ?? "unknown", Path.Combine(c.MemoryDir, safe));
            bool fresh = !m.Load();
            Directory.CreateDirectory(m.Dir);
            if (fresh)
            {
                string plan = "(not set yet)", lessons = "";
                bool migrated = false;
                if (File.Exists(c.Journal) && m.Campaign != "unknown")
                {
                    Dictionary<string, string> old = Sections(Disk.Read(c.Journal));
                    plan = Get(old, "Standing plan") ?? Get(old, "Plan") ?? plan;
                    lessons = Get(old, "Lessons") ?? "";
                    string stamp = "journal-before-memory-" + DateTime.Now.ToString("yyyyMMdd-HHmm", CultureInfo.InvariantCulture);
                    string moved = Path.Combine(c.AgentDir, stamp + ".md");
                    for (int i = 2; File.Exists(moved); i++) moved = Path.Combine(c.AgentDir, stamp + "-" + i + ".md");
                    Disk.Move(c.Journal, moved);
                    migrated = true;
                    say("Memory: the old journal became the notes of campaign " + m.Campaign + " (its plan and lessons); it is kept as " + Path.GetFileName(moved) + ".");
                }
                m.Notes = Compose(plan, new List<KeyValuePair<string, string>>(), Bullets(lessons));
                bool rest = m.Story.Length > 0 || m.Pages.Count > 0;
                if (rest) say("Memory: campaign " + m.Campaign + " has no notes.md, so its notes begin anew; its story and pages are there and stay.");
                m.Save();
                // empty notes hold at any date; the old journal's, or a story found without its notes, only from now on (a save from before starts afresh)
                m.Snapshot((migrated || rest) && !double.IsNaN(nowHours) ? nowHours : -1, "", -1, migrated ? "seed from the old journal" : "seed");
            }
            else if (m._recovered) m.Save();
            return m;
        }

        /// <summary>
        /// The memory as its files hold it; false when there are no notes at all (a new start: whatever of the others is there is kept). Until Dec 25 notes or a story that could not be
        /// read counted as empty, and the next save wrote that over them: the handover was gone. A file that reads but lost what it held (left blank or full of zeros by a power cut, or
        /// cut short) is set aside, and what the last copy in snapshots.jsonl holds of it is taken.
        /// </summary>
        private bool Load()
        {
            string notes = Disk.Read(NotesFile), story = Disk.Read(StoryFile), pages = Disk.Read(PagesFile), state = Disk.Read(StateFile);
            bool noState = false;
            try
            {
                if (state != null && JsonNode.Parse(state) is JsonObject s)
                {
                    StoryHours = Num(s["story_hours"]);
                    StoryDate = (string)s["story_date"] ?? "";
                    LastHours = Num(s["last_hours"]);
                    LastPoke = (int?)s["last_poke"] ?? -1;
                    LoadId = (string)s["load_id"] ?? "";
                    SessionId = (string)s["session_id"];
                    SessionTokens = (long?)s["session_tokens"] ?? 0;
                    SessionStarted = (bool?)s["session_started"] ?? false;
                    _stateWritten = state;
                }
            }
            catch (JsonException e) { noState = true; Disk.SetAside(StateFile, e.Message); /* a state file cut short: the notes and the story are what matter */ }

            JsonObject copy = null;
            // what the last copy holds of a file, the file itself set aside; null when no copy holds anything of it
            JsonNode Copied(string path, string key, string why)
            {
                copy ??= LastCopy() ?? new JsonObject();
                JsonNode held = copy[key];
                if (held is JsonValue v && v.TryGetValue(out string s) && Lost(s)) held = null;
                Disk.SetAside(path, why, held == null ? null : "its last copy" + ((string)copy["date"] is string d && d.Length > 0 ? " (" + d + ")" : "") + " is taken instead");
                _recovered = true;
                return held;
            }
            const string Blank = "it is blank or full of zeros, as a power cut can leave it";
            if (notes != null && Lost(notes)) notes = (string)Copied(NotesFile, "notes", Blank);
            Notes = notes ?? "";
            // a story may well be empty (none written yet): it is lost only when state.json tells of one, or is lost itself
            if (story != null && Lost(story) && (story.Contains('\0') || noState || !double.IsNaN(StoryHours)))
            {
                story = (string)Copied(StoryFile, "story", Blank);
                StoryHours = Num(copy["story_hours"]);
                StoryDate = (string)copy["story_date"] ?? "";
            }
            Story = story ?? "";
            try { Pages = PagesFrom(pages != null ? JsonNode.Parse(pages) : null); }
            catch (JsonException e) { Pages = PagesFrom(Copied(PagesFile, "pages", e.Message)); }
            return notes != null;
        }

        /// <summary>Something of it was taken from its last copy, or lost, as it was read: written out at once (Open).</summary>
        private bool _recovered;

        /// <summary>Does a text of the memory hold nothing, or zeros where its words were?</summary>
        private static bool Lost(string text) => string.IsNullOrWhiteSpace(text) || text.Contains('\0');

        /// <summary>The last copy of the notes, the story and the pages that is of this memory as state.json tells of it: one made in its load of the game, else one from no later than its hour.</summary>
        private JsonObject LastCopy()
        {
            JsonObject ours = null, any = null;
            foreach (string line in _snapshots.Lines())
            {
                try
                {
                    if (JsonNode.Parse(line) is not JsonObject o) continue;
                    if (LoadId.Length > 0 && (string)o["load"] == LoadId) ours = o;
                    double h = Num(o["hours"]);
                    if (double.IsNaN(LastHours) || double.IsNaN(h) || h <= LastHours + 0.01) any = o;
                }
                catch (JsonException) { }
            }
            return ours ?? any;
        }

        private bool _refused;
        /// <summary>state.json as it was last read or written.</summary>
        private string _stateWritten;

        /// <summary>The last Save was refused, or a snapshot waits: what is in memory is newer than its files (SaveAgain).</summary>
        public bool Unsaved => _refused || _snapshots.Waits;

        /// <summary>
        /// The memory written to its files. One that stays refused ends nothing (Dec 23): the log says so, the war room goes on with what it has in memory, and it is written at the next save
        /// or in the next quiet moment. Each is written on its own (Dec 25: notes.md held kept the story, the pages and the state from being written too, and a war room stopped then lost
        /// them all). state.json comes last and never tells of more than the others hold: with one of them refused it stays as it was, but for the conversation, which has a file of
        /// its own and is not known again without it. True when all were written.
        /// </summary>
        public bool Save()
        {
            lock (Gate)
            {
                int[] waits = _refused ? Disk.Once : null;   // a file that was just refused for a second is not waited for again and again
                var held = new List<string>();
                bool Write(string path, string text)
                {
                    try { Disk.Replace(path, text, waits); return true; }
                    catch (Exception e) when (Disk.Refused(e))
                    {
                        held.Add(Path.GetFileName(path) + ": " + e.Message.TrimEnd('.'));
                        if (waits == null) waits = Disk.Brief;
                        return false;
                    }
                }
                var pretty = new JsonSerializerOptions { WriteIndented = true };
                bool all = Write(NotesFile, Notes) & Write(StoryFile, Story) & Write(PagesFile, PagesJson().ToJsonString(pretty));
                JsonObject s = all ? new JsonObject
                {
                    ["campaign"] = Campaign, ["story_hours"] = double.IsNaN(StoryHours) ? null : StoryHours, ["story_date"] = StoryDate,
                    ["last_hours"] = double.IsNaN(LastHours) ? null : LastHours, ["last_poke"] = LastPoke, ["load_id"] = LoadId
                } : _stateWritten != null ? JsonNode.Parse(_stateWritten) as JsonObject : null;
                if (s != null)
                {
                    s["session_id"] = SessionId;
                    s["session_tokens"] = SessionTokens;
                    s["session_started"] = SessionStarted;
                    string state = s.ToJsonString(pretty);
                    if (Write(StateFile, state)) _stateWritten = state;
                }
                _refused = held.Count > 0;
                if (_refused) Disk.Say?.Invoke("The memory could not be written (" + string.Join("; ", held) + ").");
                _snapshots.Write(waits);
                return !_refused;
            }
        }

        /// <summary>The notes and the story as they stand, kept with the in-game hour they are good for.</summary>
        public void Snapshot(double hours, string date, int poke, string why)
        {
            lock (Gate)
            {
                var o = new JsonObject
                {
                    ["hours"] = double.IsNaN(hours) ? null : hours, ["date"] = date, ["poke"] = poke, ["why"] = why, ["load"] = string.IsNullOrEmpty(LoadId) ? null : LoadId, ["at"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                    ["run"] = Run, ["arm"] = Arm,
                    ["notes"] = Notes, ["story"] = Story, ["story_hours"] = double.IsNaN(StoryHours) ? null : StoryHours, ["story_date"] = StoryDate,
                    ["pages"] = Pages.Count > 0 ? PagesJson() : null
                };
                _snapshots.Add(o.ToJsonString());
            }
        }

        /// <summary>
        /// A save was loaded, with the history the bridge found for it (since 0.9.1: which game sessions its world lived
        /// through, each up to the hour it was saved at). The notes and the story go back to the last copy written within that
        /// history, and no copy is dropped, so a later load of another save, earlier, later or on another branch of play, finds
        /// its own. Returns the date gone back to.
        /// </summary>
        public string Restore(List<KeyValuePair<string, double>> before, double loadedAt)
        {
            lock (Gate)
            {
                JsonObject last = null;
                foreach (string line in _snapshots.Lines())   // refused for good: thrown, with nothing changed yet
                {
                    try
                    {
                        if (JsonNode.Parse(line) is not JsonObject o) continue;
                        if (InHistory(before, (string)o["load"], Num(o["hours"]))) last = o;
                    }
                    catch (JsonException) { }
                }
                Notes = (string)last?["notes"] ?? Compose("(not set yet)", new List<KeyValuePair<string, string>>(), new List<string>());
                Story = (string)last?["story"] ?? "";
                StoryHours = Num(last?["story_hours"]);
                StoryDate = (string)last?["story_date"] ?? "";
                Pages = PagesFrom(last?["pages"]);
                LastHours = loadedAt;
                Generation++;
                SessionId = null;   // a conversation held another history; it starts afresh
                SessionTokens = 0;
                SessionStarted = false;
                Save();
                return (string)last?["date"] ?? "";
            }
        }

        /// <summary>Was a copy written by that session (null: before copies were labelled) at that hour within this history?</summary>
        internal static bool InHistory(List<KeyValuePair<string, double>> before, string load, double hours)
        {
            foreach (KeyValuePair<string, double> s in before)
                if ((string.IsNullOrEmpty(s.Key) ? string.IsNullOrEmpty(load) : s.Key == load) && (double.IsNaN(s.Value) || double.IsNaN(hours) || hours <= s.Value + 0.01))
                    return true;
            return false;
        }

        /// <summary>
        /// An earlier save was loaded: the notes and the story go back to the last snapshot from no later than its date,
        /// and the snapshots after it are dropped. Returns the date gone back to.
        /// </summary>
        public string CutBack(double toHours)
        {
            lock (Gate)
            {
                var kept = new List<string>();
                JsonObject last = null;
                foreach (string line in _snapshots.Lines())
                {
                    try
                    {
                        if (JsonNode.Parse(line) is not JsonObject o) continue;
                        if (Num(o["hours"]) > toHours + 0.01) continue;
                        kept.Add(line);
                        last = o;
                    }
                    catch (JsonException) { }
                }
                Notes = (string)last?["notes"] ?? Compose("(not set yet)", new List<KeyValuePair<string, string>>(), new List<string>());
                Story = (string)last?["story"] ?? "";
                StoryHours = Num(last?["story_hours"]);
                StoryDate = (string)last?["story_date"] ?? "";
                Pages = PagesFrom(last?["pages"]);
                LastHours = toHours;
                Generation++;
                SessionId = null;   // a conversation held what came after; it starts afresh
                SessionTokens = 0;
                SessionStarted = false;
                _snapshots.CutTo(kept);
                Save();
                return (string)last?["date"] ?? "";
            }
        }

        // ---------- the notes ----------

        /// <summary>The agent's answer changes its notes: "plan" replaces the plan, "enemies" replaces each named note ("" removes it), "lessons" are added.</summary>
        public string Apply(JsonObject answer)
        {
            lock (Gate)
            {
                Dictionary<string, string> s = Sections(Notes);
                string plan = Get(s, "Plan") ?? "(not set yet)";
                List<KeyValuePair<string, string>> enemies = Enemies(Get(s, "Enemies") ?? "");
                List<string> lessons = Bullets(Get(s, "Lessons") ?? "");
                var changed = new List<string>();
                if (answer["plan"] is JsonValue pv && pv.TryGetValue(out string p) && !string.IsNullOrWhiteSpace(p)) { plan = p.Trim(); changed.Add("plan"); }
                if (answer["enemies"] is JsonObject eo)
                {
                    int n = 0;
                    foreach (KeyValuePair<string, JsonNode> kv in eo)
                    {
                        string name = kv.Key.Trim(), note = kv.Value?.ToString().Trim() ?? "";
                        if (name.Length == 0) continue;
                        int i = enemies.FindIndex(x => string.Equals(x.Key, name, StringComparison.OrdinalIgnoreCase));
                        if (note.Length == 0) { if (i >= 0) enemies.RemoveAt(i); }
                        else if (i >= 0) enemies[i] = new KeyValuePair<string, string>(enemies[i].Key, note);
                        else enemies.Add(new KeyValuePair<string, string>(name, note));
                        n++;
                    }
                    if (n > 0) changed.Add(n + (n == 1 ? " enemy" : " enemies"));
                }
                if (answer["lessons"] is JsonArray la)
                {
                    int n = 0;
                    foreach (JsonNode l in la)
                    {
                        string t = l?.ToString().Trim() ?? "";
                        if (t.Length > 0 && !lessons.Contains(t)) { lessons.Add(t); n++; }
                    }
                    if (n > 0) changed.Add(n + (n == 1 ? " lesson" : " lessons"));
                }
                if (changed.Count == 0) return "";
                Notes = Compose(plan, enemies, lessons);
                return string.Join(", ", changed);
            }
        }

        public List<string> Lessons() { lock (Gate) return Bullets(Get(Sections(Notes), "Lessons") ?? ""); }

        // ---------- the agent's pages (war room 0.20) ----------

        private JsonObject PagesJson()
        {
            var o = new JsonObject();
            foreach (KeyValuePair<string, PageRec> kv in Pages.OrderBy(kv => kv.Key, StringComparer.Ordinal))
                o[kv.Key] = new JsonObject { ["text"] = kv.Value.Text, ["date"] = kv.Value.Date, ["why"] = kv.Value.Why, ["by"] = kv.Value.By, ["hours"] = double.IsNaN(kv.Value.Hours) ? null : kv.Value.Hours };
            return o;
        }

        private static Dictionary<string, PageRec> PagesFrom(JsonNode node)
        {
            var d = new Dictionary<string, PageRec>(StringComparer.Ordinal);
            if (node is not JsonObject o) return d;
            foreach (KeyValuePair<string, JsonNode> kv in o)
                if (kv.Value is JsonObject p)
                    d[kv.Key] = new PageRec { Text = (string)p["text"] ?? "", Date = (string)p["date"] ?? "", Why = (string)p["why"] ?? "", By = (string)p["by"] ?? "you", Hours = Num(p["hours"]) };
            return d;
        }

        /// <summary>The pages of the agent's own files, first made from its notes when it has none yet (its plan, its note on each enemy, its lessons).</summary>
        public Dictionary<string, PageRec> PagesNow()
        {
            lock (Gate)
            {
                if (!Pages.Keys.Any(k => k.StartsWith("plan/", StringComparison.Ordinal) || k.StartsWith("notes/", StringComparison.Ordinal) || k.StartsWith("intelligence/", StringComparison.Ordinal)))
                {
                    Dictionary<string, string> s = Sections(Notes);
                    string plan = Get(s, "Plan");
                    if (plan != null) Pages["plan/the-plan"] = new PageRec { Text = plan, Why = "from your notes", By = "you" };
                    foreach (KeyValuePair<string, string> e in Enemies(Get(s, "Enemies") ?? ""))
                        Pages["intelligence/" + Shelf.Slug(e.Key)] = new PageRec { Text = e.Key + ": " + e.Value, Why = "from your notes", By = "you" };
                    List<string> lessons = Bullets(Get(s, "Lessons") ?? "");
                    if (lessons.Count > 0) Pages["notes/lessons"] = new PageRec { Text = string.Join("\n", lessons.Select(l => "- " + l)), Why = "from your notes", By = "you" };
                }
                return new Dictionary<string, PageRec>(Pages, StringComparer.Ordinal);
            }
        }

        /// <summary>The longest page the agent may write; a longer one is kept cut to it, and the receipt says so.</summary>
        public const int MaxPageChars = 12000;

        /// <summary>
        /// The pages an answer writes ("pages": [{"page": "plan/front-south", "text": "...", "why": "..."}], text "" removes it), and in files mode its plan, enemies and
        /// lessons as pages too. Each page replaced or removed goes into history\(file)\(page)\ with when and why. Returns the receipts, one per page.
        /// </summary>
        public List<string> ApplyPages(JsonObject answer, double hours, string date, string by = "you")
        {
            var notes = new List<string>();
            lock (Gate)
            {
                PagesNow();
                var writes = new List<(string page, string text, string why)>();
                if (answer["pages"] is JsonArray arr)
                    foreach (JsonObject w in arr.OfType<JsonObject>())
                        writes.Add(((MapView.S(w["page"]) ?? MapView.S(w["name"]) ?? "").Trim(), w["text"]?.ToString() ?? "", (MapView.S(w["why"]) ?? "").Trim()));   // read softly (Dec 26): a reason written as a list lost all its pages, its plan and the next review's hour
                else if (answer["pages"] is JsonObject po)
                    foreach (KeyValuePair<string, JsonNode> kv in po) writes.Add((kv.Key.Trim(), kv.Value?.ToString() ?? "", ""));
                if (answer["plan"] is JsonValue pv && pv.TryGetValue(out string plan) && !string.IsNullOrWhiteSpace(plan)) writes.Add(("plan/the-plan", plan, "your plan"));
                if (answer["enemies"] is JsonObject eo)
                    foreach (KeyValuePair<string, JsonNode> kv in eo) writes.Add(("intelligence/" + Shelf.Slug(kv.Key), (kv.Value?.ToString() ?? "").Length > 0 ? kv.Key + ": " + kv.Value : "", "your note on " + kv.Key));
                if (answer["lessons"] is JsonArray la)
                {
                    var add = la.Select(l => l?.ToString().Trim() ?? "").Where(l => l.Length > 0).ToList();
                    if (add.Count > 0)
                    {
                        string old = Pages.TryGetValue("notes/lessons", out PageRec lp) ? lp.Text.TrimEnd() : "";
                        writes.Add(("notes/lessons", (old.Length > 0 ? old + "\n" : "") + string.Join("\n", add.Where(a => !old.Contains(a)).Select(a => "- " + a)), "new lessons"));
                    }
                }
                foreach (var (raw, text, why) in writes)
                {
                    string page = raw.Replace('\\', '/').Trim('/').ToLowerInvariant();
                    if (page.StartsWith("files/", StringComparison.Ordinal)) page = page.Substring(6);
                    if (page.EndsWith(".md", StringComparison.Ordinal)) page = page.Substring(0, page.Length - 3);
                    int slash = page.IndexOf('/');
                    string file = slash > 0 ? page.Substring(0, slash) : page;
                    string name = slash > 0 ? Shelf.Slug(page.Substring(slash + 1)) : "";
                    if (!Shelf.AgentFiles.Contains(file) || name.Length == 0) { notes.Add(raw + ": refused (you write pages of plan, notes and intelligence only, as \"plan/<page>\")"); continue; }
                    page = file + "/" + name;
                    if (Shelf.Reserved.Contains(page)) { notes.Add(page + ": refused (the game keeps that page)"); continue; }
                    bool had = Pages.TryGetValue(page, out PageRec before);
                    string t = (text ?? "").Replace("\r", "").Trim();
                    if (had) Keep(page, before, t.Length == 0 ? "removed" : "replaced", why, date);
                    if (t.Length == 0)
                    {
                        if (had) { Pages.Remove(page); notes.Add(page + ": removed"); }
                        continue;
                    }
                    bool cut = t.Length > MaxPageChars;
                    if (cut) t = t.Substring(0, MaxPageChars);
                    Pages[page] = new PageRec { Text = t, Date = date ?? "", Why = why, By = by, Hours = hours };
                    notes.Add(page + (had ? ": rewritten" : ": written") + (cut ? " (cut to " + MaxPageChars + " characters)" : ""));
                }
            }
            return notes;
        }

        /// <summary>A page's version as it stood, into the history folder, before it is replaced or removed.</summary>
        private void Keep(string page, PageRec old, string how, string why, string date)
        {
            try
            {
                string dir = Path.Combine(HistoryDir, page.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(dir);
                string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);
                var sb = new StringBuilder();
                sb.Append("# ").Append(page).Append(" as written ").Append(old.Date.Length > 0 ? "at " + old.Date : "earlier").Append(" by ").Append(old.By).Append("; ").Append(how)
                  .Append(date != null && date.Length > 0 ? " at " + date : "").Append(why.Length > 0 ? " (" + why + ")" : "").Append('\n');
                if (old.Why.Length > 0) sb.Append("Why it was written: ").Append(old.Why).Append('\n');
                sb.Append('\n').Append(old.Text.TrimEnd()).Append('\n');
                File.WriteAllText(Path.Combine(dir, stamp + ".md"), sb.ToString(), new UTF8Encoding(false));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        /// <summary>The chronicler's pages (chronicle/...), written as the chronicler's, the old ones kept; not when the memory was cut back since it began (Dec 25): they tell of days that did not happen.</summary>
        public bool SetChroniclePages(Dictionary<string, string> pages, double hours, string date, double through, int generation)
        {
            lock (Gate)
            {
                if (generation != Generation) return false;
                foreach (KeyValuePair<string, string> kv in pages)
                {
                    string page = "chronicle/" + Shelf.Slug(kv.Key);
                    if (Pages.TryGetValue(page, out PageRec old) && old.Text.Trim() == kv.Value.Trim()) continue;
                    if (old != null) Keep(page, old, "replaced", "the chronicler's new version", date);
                    Pages[page] = new PageRec { Text = kv.Value.Trim(), Date = date ?? "", Why = "", By = "chronicler", Hours = hours };
                }
                Pages[".chronicle_through"] = new PageRec { Text = through.ToString("R", CultureInfo.InvariantCulture), By = "chronicler", Hours = hours };
                return true;
            }
        }

        /// <summary>The in-game hour the chronicler's day pages reach (NaN: none written yet).</summary>
        public double ChronicleThrough()
        {
            lock (Gate) return Pages.TryGetValue(".chronicle_through", out PageRec p) && double.TryParse(p.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out double h) ? h : double.NaN;
        }

        /// <summary>The story and the notes as they stand, read together (the chronicler may be writing the story meanwhile).</summary>
        public void View(out string story, out double storyHours, out string storyDate, out string notes, out int generation)
        {
            lock (Gate)
            {
                story = Story;
                storyHours = StoryHours;
                storyDate = StoryDate;
                notes = NotesBody();
                generation = Generation;
            }
        }

        /// <summary>A new story so far from the chronicler, unless the memory was cut back since it began.</summary>
        public bool SetStory(string story, double hours, string date, int generation)
        {
            lock (Gate)
            {
                if (generation != Generation) return false;
                Story = story.Trim();
                StoryHours = hours;
                StoryDate = date;
                return true;
            }
        }

        /// <summary>The chronicler's merged lessons replace the ones it was given; any the agent added meanwhile are kept after them.</summary>
        public void ReplaceLessons(List<string> given, List<string> merged)
        {
            lock (Gate)
            {
                Dictionary<string, string> s = Sections(Notes);
                List<string> now = Bullets(Get(s, "Lessons") ?? "");
                var final = merged.Where(x => x.Trim().Length > 0).Select(x => x.Trim()).ToList();
                foreach (string l in now) if (!given.Contains(l) && !final.Contains(l)) final.Add(l);
                Notes = Compose(Get(s, "Plan") ?? "(not set yet)", Enemies(Get(s, "Enemies") ?? ""), final);
            }
        }

        /// <summary>The notes as the agent reads them: without their title.</summary>
        public string NotesBody()
        {
            string t = Notes.Replace("\r", "");
            if (t.StartsWith("# ", StringComparison.Ordinal)) { int nl = t.IndexOf('\n'); t = nl < 0 ? "" : t.Substring(nl + 1); }
            return t.Trim();
        }

        public static string Compose(string plan, List<KeyValuePair<string, string>> enemies, List<string> lessons)
        {
            var sb = new StringBuilder();
            sb.Append(Title).Append("\n\n## Plan\n").Append(plan.Trim()).Append("\n\n## Enemies\n");
            if (enemies.Count == 0) sb.Append("(none noted yet)\n");
            foreach (KeyValuePair<string, string> e in enemies) sb.Append("- ").Append(e.Key).Append(": ").Append(e.Value).Append('\n');
            sb.Append("\n## Lessons\n");
            if (lessons.Count == 0) sb.Append("(none yet)\n");
            foreach (string l in lessons) sb.Append("- ").Append(l).Append('\n');
            return sb.ToString();
        }

        /// <summary>"## heading" sections of a markdown file, by heading.</summary>
        public static Dictionary<string, string> Sections(string text)
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string head = null;
            var body = new StringBuilder();
            foreach (string raw in (text ?? "").Replace("\r", "").Split('\n'))
            {
                if (raw.StartsWith("## ", StringComparison.Ordinal))
                {
                    if (head != null) d[head] = body.ToString().Trim();
                    head = raw.Substring(3).Trim();
                    body.Clear();
                    continue;
                }
                if (raw.StartsWith("# ", StringComparison.Ordinal)) continue;
                if (head != null) body.Append(raw).Append('\n');
            }
            if (head != null) d[head] = body.ToString().Trim();
            return d;
        }

        private static string Get(Dictionary<string, string> s, string head)
            => s.TryGetValue(head, out string v) && v.Length > 0 && !v.StartsWith("(not set", StringComparison.Ordinal) && !v.StartsWith("(none", StringComparison.Ordinal) ? v : null;

        private static List<string> Bullets(string text)
            => text.Replace("\r", "").Split('\n').Select(x => x.Trim()).Where(x => x.StartsWith("- ", StringComparison.Ordinal)).Select(x => x.Substring(2).Trim()).Where(x => x.Length > 0).ToList();

        private static List<KeyValuePair<string, string>> Enemies(string text)
        {
            var list = new List<KeyValuePair<string, string>>();
            foreach (string b in Bullets(text))
            {
                int c = b.IndexOf(": ", StringComparison.Ordinal);
                list.Add(c > 0 ? new KeyValuePair<string, string>(b.Substring(0, c).Trim(), b.Substring(c + 2).Trim()) : new KeyValuePair<string, string>(b, ""));
            }
            return list;
        }

        // ---------- the chronicle ----------

        /// <summary>The bridge's chronicle in the channel (chronicle.jsonl), oldest first; empty when there is none yet.</summary>
        public static List<ChronicleLine> ReadChronicle(string channelDir)
        {
            var list = new List<ChronicleLine>();
            string all = Room.ReadShared(Path.Combine(channelDir, "chronicle.jsonl"));
            if (string.IsNullOrEmpty(all)) return list;
            foreach (string line in all.Split('\n'))
            {
                if (line.Trim().Length < 2) continue;
                try
                {
                    if (JsonNode.Parse(line) is not JsonObject o) continue;
                    list.Add(new ChronicleLine { Hours = Num(o["hours"]), Date = (string)o["date"] ?? "", Kind = (string)o["kind"] ?? "", Text = (string)o["text"] ?? "" });
                }
                catch (JsonException) { /* the last line, still being written */ }
            }
            return list.Where(l => !double.IsNaN(l.Hours)).OrderBy(l => l.Hours).ToList();
        }

        // ---------- files ----------

        private static double Num(JsonNode n)
        {
            if (n is JsonValue v)
            {
                if (v.TryGetValue(out double d)) return d;
                if (v.TryGetValue(out long l)) return l;
                if (v.TryGetValue(out string s) && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double p)) return p;
            }
            return double.NaN;
        }

        /// <summary>A file of the memory (or of the war room) replaced in whole, with a few tries (Disk); throws when it stays refused.</summary>
        public static void Write(string path, string text)
        {
            Disk.Replace(path, text);
        }

        internal static string Safe(string id)
        {
            var sb = new StringBuilder(id.Length);
            foreach (char c in id) sb.Append(char.IsLetterOrDigit(c) || c == '_' || c == '-' ? c : '_');
            return sb.ToString();
        }
    }
}
