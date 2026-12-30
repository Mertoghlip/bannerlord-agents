using System.Globalization;
using System.Text;

namespace BannerlordAgents.WarRoom
{
    /// <summary>
    /// The war room's settings, in warroom.txt in the agent's folder (one "key = value" per line; written with the
    /// defaults the first time). The model, how hard it thinks (normal and urgent pokes), how long a call may take,
    /// and where Claude Code is.
    /// </summary>
    internal sealed class Config
    {
        public string AgentDir = @"C:\Users\karab\Projects\orc-war-council";
        /// <summary>The agent channel, a folder inside the agent's: the bridge's agent_dir points here.</summary>
        public string Channel = "warroom";
        /// <summary>Where this war room writes its logs (empty: %LOCALAPPDATA%\BannerlordAgents\logs\warroom). A second agent's war room keeps its own (since 0.8).</summary>
        public string LogDir = "";
        public string Model = "claude-opus-5-5";
        /// <summary>Claude Code's effort level for an ordinary poke, and for an urgent one (low, medium, high, xhigh, max).</summary>
        public string Effort = "high";
        public string UrgentEffort = "high";
        /// <summary>
        /// The most it may think, in tokens, for an ordinary poke and an urgent one (Claude Code's MAX_THINKING_TOKENS).
        /// Its answer time is almost exactly its thinking time, so this is the main dial for speed. 0: no cap.
        /// </summary>
        public int ThinkingCap = 3000;
        public int UrgentThinkingCap = 5000;
        /// <summary>Words in a poke's reasons that make it urgent.</summary>
        public string[] Urgent = { "is besieged", "laid siege", "passed from", "declared war", "Enemy army in view", "was taken prisoner", "army has formed", "fell", "striking the besiegers" };
        public int TimeoutSeconds = 240;
        /// <summary>Empty: the newest Claude Code that VS Code's extension carries, else "claude" on the path.</summary>
        public string ClaudePath = "";
        /// <summary>Lessons kept in the notes; past this, the chronicler merges them.</summary>
        public int MaxLessons = 15;
        /// <summary>Let the agent read its look-up files (lookups\&lt;id&gt;.txt) and its chronicle during a call.</summary>
        public bool Lookups = true;
        /// <summary>Offer the agent the "ask the way" tool in its answers and councils (0.7, docs/ROUTES.md), once the walking map is copied.</summary>
        public bool RouteTool = true;
        /// <summary>
        /// How the realm remembers (docs/MEMORY.md): "written", a fresh call each poke with the story so far, the notes and
        /// the chronicle; or "conversation", one long conversation resumed each poke, for comparison.
        /// </summary>
        public string MemoryMode = "written";
        /// <summary>New chronicle lines before the chronicler rewrites the story so far, in a quiet moment.</summary>
        public int StoryEvery = 12;
        public int StoryWords = 450;
        /// <summary>The chronicler's model (empty: the agent's), effort and thinking cap.</summary>
        public string StoryModel = "";
        public string StoryEffort = "medium";
        public int StoryThinkingCap = 2000;
        /// <summary>In the one-long-conversation mode: past this many tokens, the next poke starts a new conversation from the notes.</summary>
        public int ConversationLimit = 180000;
        /// <summary>
        /// The council of war (docs/WARROOM.md): a slower call on its own thread that sees the whole realm (council.txt) and
        /// may reorder any lord. It sits after the first look, after the big events below, and at least every
        /// council_every_hours in-game hours, never sooner than council_gap_hours after the last one (the first look excepted).
        /// The fast answers go on meanwhile; one of them that orders a lord first wins over the council's order for that lord.
        /// </summary>
        public bool Council = true;
        public double CouncilEveryHours = 24;
        public double CouncilGapHours = 6;
        public string[] CouncilAfter = { "First look since the campaign was loaded", "passed from", "declared war on", "made peace", "is besieged by", "army has formed", "offers peace", "offers an alliance", "offers a call to war" };
        public string CouncilEffort = "high";
        public int CouncilThinkingCap = 12000;
        public int CouncilTimeoutSeconds = 420;
        /// <summary>An extra council as the player's own battle begins, while the game's clock stands still (0.15.1). The regular councils keep their times.</summary>
        public bool CouncilAtBattle = true;
        /// <summary>
        /// How each call asks for the model's thinking (0.13, the training record): "summarized" keeps the API's summary of it in the
        /// call's raw.jsonl and thinking.txt; "omitted" leaves it out; empty asks nothing (Claude Code's own default).
        /// </summary>
        public string ThinkingDisplay = "summarized";
        /// <summary>How long the prompt cache keeps what each fresh call writes (0.17.7, Claude.CacheTtl): "5m", "1h", or empty for Claude Code's default (one hour).</summary>
        public string CacheTtl = "5m";

        // ---------- continuous agents (0.18, memory = continuous; docs/WARROOM.md#continuous-agents-since-018) ----------

        /// <summary>The model of a continuous conversation: the one-million-token window ("[1m]"), so a conversation can grow past half a million tokens before its handover.</summary>
        public string ContinuousModel = "claude-opus-5-5[1m]";
        /// <summary>One effort and one thinking cap for every call of a conversation: either changing mid-conversation makes the next call write the whole conversation into the cache again.</summary>
        public string ContinuousEffort = "high";
        public int ContinuousThinkingCap = 6000;
        /// <summary>The longest a wake's call may take, in seconds (a review and a handover get council_timeout_seconds).</summary>
        public int ContinuousTimeoutSeconds = 240;
        /// <summary>
        /// The handover's moments and sizes: as the player's own battle begins (the clock stands still), once the conversation holds at least compact_at_tokens; as the game
        /// closes, at least compact_at_close_tokens; and at any wake past compact_hard_tokens, so a conversation never reaches the window's end.
        /// </summary>
        // war room 0.20.7 (Nov 25): handovers earlier (run 20261125-0020-C2 carried one conversation of about 670,000 tokens for 177 days, its answers emptier and emptier)
        public long CompactAtTokens = 250_000, CompactAtCloseTokens = 250_000, CompactHardTokens = 300_000;
        /// <summary>
        /// Dec 7 (KNOWN-FAULTS 53): the handover counts the conversation's growth since its opening, not its whole size, so long instructions do not hand over sooner: a conversation
        /// is as far along as compact_at_tokens when it has grown this much past its opening's size (the three sizes above move with it; 0: the whole size, as before). 175,000 is
        /// what the facts-only agent grew before its handovers at 250,000 (its openings a mean 75,600 tokens in runs 20261205-1200-C2 and 20261206-0712-C2, 20 and 17 handovers);
        /// the doctrine agent's openings were a median 108,600, so it handed over at 142,000 of growth, 29 times.
        /// </summary>
        public long CompactGrowthTokens = 175_000;
        /// <summary>
        /// Dec 7 (KNOWN-FAULTS 24): the chronicler writes its day pages this many in-game days at a time (1: every day, as before). Its daily call cost a fifth of a run, and the
        /// agent read one of its pages in 200 days.
        /// </summary>
        public int ChronicleEveryDays = 7;
        /// <summary>The wakes a day the agent is told it should keep to (told, not enforced).</summary>
        public int WakeBudget = 12;
        /// <summary>
        /// How a continuous agent learns the war (war room 0.20, docs/FILES.md): "report" (the reports pushed in each message, as before) or "files" (its realm's files: each
        /// message says only what woke it, and the agent reads the pages it needs, by their paths or its questions).
        /// </summary>
        public string Context = "report";
        public bool Files => Continuous && string.Equals(Context, "files", StringComparison.OrdinalIgnoreCase);
        /// <summary>
        /// A human plays this game in person (war room 0.20.2; warroom.txt's human_player, on unless "none"): with none (the C runs, where a stand-in waits in a town),
        /// the instructions' "## The human player" gives way to a short "## No human player" and their other mentions of him go (Room.NoHumanPlayer).
        /// </summary>
        public bool HumanPlayer = true;
        /// <summary>
        /// War room 0.27.1 (Dec 16): the human player's field battles are fought on ground made from the campaign map (warroom.txt human_battlefields = map, set by
        /// arm.ps1 -Battlefields for my own games started with the generated battlefields). Without it the instructions' line on that ground goes (Room.NoMapBattlefields),
        /// so the test runs and a game on the game's own battlefields read them as before.
        /// </summary>
        public bool MapBattlefields;
        /// <summary>
        /// War room 0.20.5 (Nov 24, the facts-only test): with chances_page = off the files keep no "chances to strike" page (lone enemy lords our doctrine's rule
        /// picks out as easy prey), so an agent on facts-only instructions finds its targets itself.
        /// </summary>
        public bool ChancesPage = true;
        /// <summary>
        /// War room 0.25.0 (Dec 13, docs/MAPS.md): the maps. maps_pages: a files agent's shelf holds pictures of its realm and its fronts (maps\), drawn at every build;
        /// map_tool: the "show me the map" question; decision_maps: an answer that besieges, gathers an army or relieves gets the map of that decision before its
        /// orders go out, and may change them; danger_page: the shelf's "danger" page, the same danger facts in words. All off unless set (the test arms switch them).
        /// maps_placebo (the test's check that the agent looks): blank (the ground only, no marks) or stale (the marks of the realm's view a day older), else off.
        /// </summary>
        public bool MapsPages, MapTool, DecisionMaps, DangerPage;
        public string MapsPlacebo = "off";
        /// <summary>War room 0.20.7 (Nov 25): every lord must hold an order of the agent's (Room.Lords.cs): its reviews list the lords with none and ask until each has one; the war room gives any left its standing order.</summary>
        public bool EveryLordOrdered = true;
        /// <summary>War room 0.20.7 (Nov 25): a strategy review sits at least this often, in in-game hours, whatever review_in says (0: only when the agent sets one).</summary>
        public double ReviewEveryHours = 24;
        /// <summary>A files agent's instructions: each "## " section of it takes the place of the same section, over warroom-continuous.md.</summary>
        public string FilesTemplate => Path.Combine(AgentDir, "warroom-files.md");

        /// <summary>What the folder's agent is (its agent.txt's kind, since 0.10): "realm" answers pokes; "lieutenant" answers the player's chat (LieutenantRoom).</summary>
        public string Kind = "realm";
        public bool IsLieutenant => Kind == "lieutenant";

        public string ChannelDir => Path.Combine(AgentDir, Channel);
        /// <summary>These are the settings of the conversation about a front in the lieutenant's hands (FrontRoom), beside its own in the same folder: ForFront.</summary>
        public bool IsFront { get; private set; }
        /// <summary>The channel the game writes for every conversation of this folder (the order library, the look-ups, the chronicle) and answers its questions in: the lieutenant's own.</summary>
        public string SharedDir => IsFront ? Path.GetDirectoryName(ChannelDir) : ChannelDir;
        /// <summary>The instructions of a front's conversation; without them no front can be handed over.</summary>
        public string FrontTemplate => Path.Combine(AgentDir, "warroom-front.md");

        /// <summary>The same settings for a front's conversation: the same model, effort and thinking, a channel and a memory of its own. It is always one conversation, whatever the lieutenant's own memory is.</summary>
        public Config ForFront()
        {
            var f = (Config)MemberwiseClone();
            if (IsFront) return f;
            f.IsFront = true;
            f.Channel = Path.Combine(Channel, "front");
            if (Continuous) return f;
            f.MemoryMode = "continuous";
            f.ContinuousModel = Model;
            f.ContinuousEffort = Effort;
            f.ContinuousThinkingCap = ThinkingCap;
            f.ContinuousTimeoutSeconds = TimeoutSeconds;
            return f;
        }

        public string FilePath => Path.Combine(AgentDir, "warroom.txt");
        /// <summary>The single journal from before memory was kept per campaign; it becomes the first campaign's notes.</summary>
        public string Journal => Path.Combine(AgentDir, "journal.md");
        public string MemoryDir => Path.Combine(AgentDir, IsFront ? "memory-front" : "memory");
        public string SystemTemplate => Path.Combine(AgentDir, "warroom-system.md");
        /// <summary>A news wake's sections of the instructions (0.14, theatre mode): each takes the place of the same section of warroom-system.md.</summary>
        public string NewsTemplate => Path.Combine(AgentDir, "warroom-news.md");
        public string ChroniclerTemplate => Path.Combine(AgentDir, "chronicler-system.md");
        public bool Conversation => string.Equals(MemoryMode, "conversation", StringComparison.OrdinalIgnoreCase);
        /// <summary>A continuous agent (0.18): one conversation per realm, waking on its own watches, with strategy reviews and handovers in it (Room.RunContinuous).</summary>
        public bool Continuous => string.Equals(MemoryMode, "continuous", StringComparison.OrdinalIgnoreCase);
        /// <summary>A continuous agent's instructions: each "## " section of it takes the place of the same section of warroom-system.md.</summary>
        public string ContinuousTemplate => Path.Combine(AgentDir, "warroom-continuous.md");

        public static Config Load(string agentDir)
        {
            var c = new Config();
            if (!string.IsNullOrWhiteSpace(agentDir)) c.AgentDir = agentDir;
            // the kind of agent, from the folder's agent.txt (the bridge's file; the war room only reads it)
            string agentTxt = Path.Combine(c.AgentDir, "agent.txt");
            if (File.Exists(agentTxt))
                foreach (string raw in File.ReadAllLines(agentTxt))
                {
                    string l = raw.Trim();
                    int e = l.IndexOf('=');
                    if (e > 0 && !l.StartsWith("#") && l.Substring(0, e).Trim().Equals("kind", StringComparison.OrdinalIgnoreCase))
                        c.Kind = l.Substring(e + 1).Trim().Equals("lieutenant", StringComparison.OrdinalIgnoreCase) ? "lieutenant" : "realm";
                }
            if (!File.Exists(c.FilePath)) { c.Save(); Claude.ThinkingDisplay = c.ThinkingDisplay; Claude.CacheTtl = c.CacheTtl; return c; }
            foreach (string raw in File.ReadAllLines(c.FilePath))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string k = line.Substring(0, eq).Trim().ToLowerInvariant(), v = line.Substring(eq + 1).Trim();
                switch (k)
                {
                    case "channel": if (v.Length > 0) c.Channel = v; break;
                    case "log_dir": c.LogDir = v; break;
                    case "model": if (v.Length > 0) c.Model = v; break;
                    case "effort": if (v.Length > 0) c.Effort = v; break;
                    case "urgent_effort": if (v.Length > 0) c.UrgentEffort = v; break;
                    case "thinking_cap": if (int.TryParse(v, out int tc) && tc >= 0) c.ThinkingCap = tc; break;
                    case "urgent_thinking_cap": if (int.TryParse(v, out int utc) && utc >= 0) c.UrgentThinkingCap = utc; break;
                    case "urgent": if (v.Length > 0) c.Urgent = v.Split('|').Select(x => x.Trim()).Where(x => x.Length > 0).ToArray(); break;
                    case "timeout_seconds": if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out int t) && (t > 10 || t == 0)) c.TimeoutSeconds = t; break;   // 0: no limit (0.13.5)
                    case "claude_path": c.ClaudePath = v; break;
                    case "max_lessons": if (int.TryParse(v, out int m) && m >= 0) c.MaxLessons = m; break;
                    case "lookups": c.Lookups = v == "on" || v == "true" || v == "yes"; break;
                    case "route_tool": c.RouteTool = v == "on" || v == "true" || v == "yes"; break;
                    case "memory": if (v == "written" || v == "conversation" || v == "continuous") c.MemoryMode = v; break;
                    case "continuous_model": if (v.Length > 0) c.ContinuousModel = v; break;
                    case "continuous_effort": if (v.Length > 0) c.ContinuousEffort = v; break;
                    case "continuous_thinking_cap": if (int.TryParse(v, out int ctk) && ctk >= 0) c.ContinuousThinkingCap = ctk; break;
                    case "continuous_timeout_seconds": if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out int cts) && (cts > 10 || cts == 0)) c.ContinuousTimeoutSeconds = cts; break;
                    case "compact_at_tokens": if (long.TryParse(v.Replace(",", "").Replace("_", ""), NumberStyles.Integer, CultureInfo.InvariantCulture, out long cat) && cat >= 50_000) c.CompactAtTokens = cat; break;
                    case "compact_at_close_tokens": if (long.TryParse(v.Replace(",", "").Replace("_", ""), NumberStyles.Integer, CultureInfo.InvariantCulture, out long cac) && cac >= 0) c.CompactAtCloseTokens = cac; break;
                    case "compact_hard_tokens": if (long.TryParse(v.Replace(",", "").Replace("_", ""), NumberStyles.Integer, CultureInfo.InvariantCulture, out long cht) && cht >= 100_000) c.CompactHardTokens = cht; break;
                    case "compact_growth_tokens": if (long.TryParse(v.Replace(",", "").Replace("_", ""), NumberStyles.Integer, CultureInfo.InvariantCulture, out long cgt) && (cgt == 0 || cgt >= 20_000)) c.CompactGrowthTokens = cgt; break;
                    case "chronicle_every_days": if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out int ced) && ced >= 1 && ced <= 30) c.ChronicleEveryDays = ced; break;
                    case "wake_budget": if (int.TryParse(v, out int wb) && wb > 0) c.WakeBudget = wb; break;
                    case "context": if (v == "report" || v == "files") c.Context = v; break;
                    case "human_player": c.HumanPlayer = !(v == "none" || v == "off" || v == "no" || v == "false"); break;
                    case "human_battlefields": c.MapBattlefields = v == "map" || v == "on" || v == "true" || v == "yes"; break;
                    case "chances_page": c.ChancesPage = !(v == "none" || v == "off" || v == "no" || v == "false"); break;
                    case "maps_pages": c.MapsPages = v == "on" || v == "true" || v == "yes"; break;
                    case "map_tool": c.MapTool = v == "on" || v == "true" || v == "yes"; break;
                    case "decision_maps": c.DecisionMaps = v == "on" || v == "true" || v == "yes"; break;
                    case "danger_page": c.DangerPage = v == "on" || v == "true" || v == "yes"; break;
                    case "maps_placebo": c.MapsPlacebo = v == "blank" || v == "stale" ? v : "off"; break;
                    case "every_lord_ordered": c.EveryLordOrdered = !(v == "none" || v == "off" || v == "no" || v == "false"); break;
                    case "review_every_hours": if (double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out double reh) && reh >= 0) c.ReviewEveryHours = reh; break;
                    case "story_every": if (int.TryParse(v, out int se) && se > 0) c.StoryEvery = se; break;
                    case "story_words": if (int.TryParse(v, out int sw) && sw >= 100) c.StoryWords = sw; break;
                    case "story_model": c.StoryModel = v; break;
                    case "story_effort": if (v.Length > 0) c.StoryEffort = v; break;
                    case "story_thinking_cap": if (int.TryParse(v, out int stc) && stc >= 0) c.StoryThinkingCap = stc; break;
                    case "conversation_limit": if (int.TryParse(v, out int cl) && cl >= 20000) c.ConversationLimit = cl; break;
                    case "council": c.Council = v == "on" || v == "true" || v == "yes"; break;
                    case "council_every_hours": if (double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out double ce) && ce >= 1) c.CouncilEveryHours = ce; break;
                    case "council_gap_hours": if (double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out double cg) && cg >= 0) c.CouncilGapHours = cg; break;
                    case "council_after": c.CouncilAfter = v.Split('|').Select(x => x.Trim()).Where(x => x.Length > 0).ToArray(); break;
                    case "council_effort": if (v.Length > 0) c.CouncilEffort = v; break;
                    case "council_thinking_cap": if (int.TryParse(v, out int ctc) && ctc >= 0) c.CouncilThinkingCap = ctc; break;
                    case "council_timeout_seconds": if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out int ct) && ct > 10) c.CouncilTimeoutSeconds = ct; break;
                    case "council_at_battle": c.CouncilAtBattle = v == "on" || v == "true" || v == "yes"; break;
                    case "thinking_display": c.ThinkingDisplay = v == "summarized" || v == "omitted" ? v : ""; break;
                    case "cache_ttl": c.CacheTtl = v == "5m" || v == "1h" ? v : ""; break;
                }
            }
            string text = File.ReadAllText(c.FilePath);
            // a settings file from before memory, the council, the thinking's summary, the cache's lifetime or continuous agents: the new keys are added
            if (!text.Contains("memory =") || !text.Contains("council =") || !text.Contains("route_tool =") || !text.Contains("thinking_display =") || !text.Contains("cache_ttl =") || !text.Contains("compact_at_tokens =")) c.Save();
            Claude.ThinkingDisplay = c.ThinkingDisplay;
            Claude.CacheTtl = c.CacheTtl;
            return c;
        }

        public void Save()
        {
            Directory.CreateDirectory(AgentDir);
            var sb = new StringBuilder();
            sb.AppendLine("# The war room's settings (scripts\\warroom.ps1 starts it). One \"key = value\" per line.");
            sb.AppendLine("channel = " + Channel);
            sb.AppendLine("# where its logs go (empty: %LOCALAPPDATA%\\BannerlordAgents\\logs\\warroom); a second agent's war room keeps its own");
            sb.AppendLine("log_dir = " + LogDir);
            sb.AppendLine("model = " + Model);
            sb.AppendLine("# effort: low, medium, high, xhigh or max; urgent pokes (any of the words below in their reasons) get urgent_effort");
            sb.AppendLine("effort = " + Effort);
            sb.AppendLine("urgent_effort = " + UrgentEffort);
            sb.AppendLine("urgent = " + string.Join(" | ", Urgent));
            sb.AppendLine("# the most it may think, in tokens (0: no cap); its answer time follows its thinking almost exactly");
            sb.AppendLine("thinking_cap = " + ThinkingCap.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("urgent_thinking_cap = " + UrgentThinkingCap.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("# the longest a call may take, in seconds (0: no limit; a call that goes silent for " + Claude.StallSeconds + " s is stopped all the same)");
            sb.AppendLine("timeout_seconds = " + TimeoutSeconds.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("# empty: the newest Claude Code in VS Code's extension folder, else claude on the path");
            sb.AppendLine("claude_path = " + ClaudePath);
            sb.AppendLine("max_lessons = " + MaxLessons.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("# let the agent read its look-up files and its whole chronicle during a call");
            sb.AppendLine("lookups = " + (Lookups ? "on" : "off"));
            sb.AppendLine("# offer the agent the \"ask the way\" tool (the way an army would march, its time and its crossings) once the walking map is copied");
            sb.AppendLine("route_tool = " + (RouteTool ? "on" : "off"));
            sb.AppendLine("# memory: written (a fresh call each poke, with the story so far, the notes and the chronicle), conversation (one long conversation, for comparison),");
            sb.AppendLine("# or continuous (0.18: one conversation per realm that wakes on its own watches, holds its strategy reviews in it, and writes a handover before it grows too long)");
            sb.AppendLine("memory = " + MemoryMode);
            sb.AppendLine("# continuous only: the model (\"[1m]\": the million-token window), one effort and thinking cap for every call of a conversation (changing either rewrites the cache), a wake's time limit");
            sb.AppendLine("continuous_model = " + ContinuousModel);
            sb.AppendLine("continuous_effort = " + ContinuousEffort);
            sb.AppendLine("continuous_thinking_cap = " + ContinuousThinkingCap.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("continuous_timeout_seconds = " + ContinuousTimeoutSeconds.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("# continuous only: the handover is written as the player's battle begins once the conversation holds compact_at_tokens, as the game closes once it holds");
            sb.AppendLine("# compact_at_close_tokens, and at any wake past compact_hard_tokens; then a new conversation starts from it");
            sb.AppendLine("compact_at_tokens = " + CompactAtTokens.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("compact_at_close_tokens = " + CompactAtCloseTokens.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("compact_hard_tokens = " + CompactHardTokens.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("# continuous only: the three sizes above count the conversation's growth past its opening's size, this much growth standing for compact_at_tokens (0: its whole size)");
            sb.AppendLine("compact_growth_tokens = " + CompactGrowthTokens.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("# continuous only: the wakes a day the agent is told to keep to (told, not enforced); its strategy reviews follow the council settings below");
            sb.AppendLine("wake_budget = " + WakeBudget.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("# continuous only (0.20.7): every lord must hold an order of the agent's (on/off), and a strategy review sits at least every review_every_hours in-game hours (0: only when the agent sets one)");
            sb.AppendLine("every_lord_ordered = " + (EveryLordOrdered ? "on" : "off"));
            sb.AppendLine("review_every_hours = " + ReviewEveryHours.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("# the chronicler rewrites the story so far after this many new chronicle lines, in a quiet moment, in at most story_words words");
            sb.AppendLine("story_every = " + StoryEvery.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("story_words = " + StoryWords.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("# the chronicler's model (empty: the agent's), effort and thinking cap");
            sb.AppendLine("story_model = " + StoryModel);
            sb.AppendLine("story_effort = " + StoryEffort);
            sb.AppendLine("story_thinking_cap = " + StoryThinkingCap.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("# a files agent's chronicler writes its day pages this many in-game days at a time (1: every day)");
            sb.AppendLine("chronicle_every_days = " + ChronicleEveryDays.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("# conversation memory only: past this many tokens, the next poke starts a new conversation from the notes");
            sb.AppendLine("conversation_limit = " + ConversationLimit.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("# the council of war: a slower call beside the answers that sees the whole realm and may reorder any lord; it sits after the first look,");
            sb.AppendLine("# after any of the council_after words in a poke's reasons, and at least every council_every_hours in-game hours (never within council_gap_hours of the last)");
            sb.AppendLine("council = " + (Council ? "on" : "off"));
            sb.AppendLine("council_every_hours = " + CouncilEveryHours.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("council_gap_hours = " + CouncilGapHours.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("council_after = " + string.Join(" | ", CouncilAfter));
            sb.AppendLine("council_effort = " + CouncilEffort);
            sb.AppendLine("council_thinking_cap = " + CouncilThinkingCap.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("council_timeout_seconds = " + CouncilTimeoutSeconds.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("# an extra council as the player's own battle begins, while the game's clock stands still; the regular councils keep their times");
            sb.AppendLine("council_at_battle = " + (CouncilAtBattle ? "on" : "off"));
            sb.AppendLine("# the model's thinking: summarized (the API's summary of it is kept with each call, for the training record), omitted, or empty (Claude Code's default)");
            sb.AppendLine("thinking_display = " + ThinkingDisplay);
            sb.AppendLine("# how long the prompt cache keeps what each call writes: 5m (1.25 times the input price) or 1h (twice); empty: Claude Code's default (1h).");
            sb.AppendLine("# Each call's own report is used for under a minute, so 5m costs less; the one long conversation (memory = conversation) keeps the default.");
            sb.AppendLine("cache_ttl = " + CacheTtl);
            File.WriteAllText(FilePath, sb.ToString(), new UTF8Encoding(false));
        }
    }
}
