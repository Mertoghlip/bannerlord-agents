using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace BannerlordAgents
{
    /// <summary>
    /// settings.txt in %LOCALAPPDATA%\BannerlordAgents: "key = value" lines, with # starting a comment. The console
    /// commands change these and save the file, so a choice survives a restart.
    /// </summary>
    internal static class Settings
    {
        /// <summary>
        /// The realms under watch: kingdom ids or names, comma-separated (since 0.8: more than one realm can have its own agent,
        /// each with its own channel folder). The first is the main one: the console's views and the sight check are its.
        /// </summary>
        public static string Watch = "mistymountainorcs";
        /// <summary>
        /// The agents' folders (since 0.9), each with its own agent.txt (realm, mode, lords, channel): "agents = &lt;folder&gt;; &lt;folder&gt;".
        /// When set, the agents are these, and watch, agent, agent_lords and agent_dir below are not used (Agents.Configured).
        /// </summary>
        public static readonly List<string> AgentFolders = new List<string>();
        /// <summary>Channel folders for the realms after the first ("agent_dir.&lt;realm id&gt; = path"); the first uses agent_dir.</summary>
        public static readonly Dictionary<string, string> AgentDirs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>The watched realms as written, in order.</summary>
        public static List<string> WatchList()
        {
            var list = new List<string>();
            foreach (string w in (Watch ?? "").Split(','))
                if (w.Trim().Length > 0 && !list.Contains(w.Trim(), StringComparer.OrdinalIgnoreCase)) list.Add(w.Trim());
            return list;
        }

        /// <summary>A realm's channel folder: agent_dir for the first realm, agent_dir.&lt;realm&gt; (or agent_&lt;realm&gt; beside the settings) for the others.</summary>
        public static string AgentFolderFor(string realm, bool first)
        {
            if (first || string.IsNullOrEmpty(realm)) return AgentFolder;
            return AgentDirs.TryGetValue(realm, out string d) && !string.IsNullOrWhiteSpace(d) ? d.Trim() : Path.Combine(Paths.Root, "agent_" + realm);
        }
        /// <summary>All of the bridge's work: views, pokes, the recorder and the order checks.</summary>
        public static bool Bridge = true;
        /// <summary>The recorder of the player's own decisions.</summary>
        public static bool Record = true;
        /// <summary>The once-a-second performance log.</summary>
        public static bool Perf = true;
        /// <summary>On-screen messages when the watched realm is poked or a hand order changes.</summary>
        public static bool Notify = true;
        /// <summary>The agent channel: off, shadow (orders checked and logged, not carried out) or live.</summary>
        public static string Agent = "off";
        /// <summary>In live mode, which of the watched realm's lords obey the agent: "all", or hero ids/names, comma-separated.</summary>
        public static string AgentLords = "all";
        /// <summary>Where the agent channel lives; empty means %LOCALAPPDATA%\BannerlordAgents\agent.</summary>
        public static string AgentDir = "";
        /// <summary>
        /// Enemy lords seen further than this (map units) from all of the realm's holdings poke only when they head for
        /// one of them or chase one of its parties. Armies always poke.
        /// </summary>
        public static float SightingDistance = 30f;

        // ---- the logs (docs/LOGGING.md) ----

        /// <summary>
        /// How much the logs record: "full" (everything; for the first tests) or "everyday", which leaves out the two
        /// pieces that touch the game many times a second: the fast watch on ordered lords and the movement watcher.
        /// </summary>
        public static string Detail = "full";
        /// <summary>The movement watcher: names whatever changes the plan of a lord holding our order (full detail only).</summary>
        public static bool Witness = true;
        /// <summary>Records the game's own AI weighing its options, for the watched realm's lords.</summary>
        public static bool AiReasons = true;
        /// <summary>Serious alarms also appear on screen, at most one a minute.</summary>
        public static bool ScreenAlarms = true;
        /// <summary>Minutes without any answer from the agent, after a poke, before the alarm.</summary>
        public static double AnswerAlarmMinutes = 5;
        /// <summary>When the game's thread stops moving, run the outside probe that says where it is stuck.</summary>
        public static bool FreezeProbe = true;

        // ---- the dashboard (0.7, docs/DASHBOARD.md) ----

        /// <summary>
        /// The live map: the walking map exported once per map, each lord's planned way in the hourly copy, and every hour a
        /// picture of the world and of what each realm sees, for the dashboard and the agent's "ask the way" tool.
        /// </summary>
        public static bool Dashboard = true;
        /// <summary>The lieutenant (0.10): the game's clock stops while the player types to it in the campaign map's chat box, and runs again when the box closes.</summary>
        public static bool LieutenantPause = true;
        /// <summary>The siege food rule (0.19.5, SiegeFood): a besieged castle or town about to run out of food draws on the food its lords inside carry.</summary>
        public static bool SiegeFood = true;
        /// <summary>The garrison keeper (0.32.0, Garrisons): the lieutenant's garrison plans kept, its garrison and holding orders taken. It acts only while the lieutenant is live.</summary>
        public static bool Garrisons = true;
        /// <summary>My lieutenant is woken when the game refused orders of its answer, to tell me in a line (Dec 25, LieutenantWakes; "lieutenant_refusals").</summary>
        public static bool LieutenantRefusals = true;
        /// <summary>0.24.6 (RulingClanUpkeep): in a playerless run the ruling clan (the game's player clan, which the player does not lead then) gets the game's daily clan upkeep too.</summary>
        public static bool RulingClanUpkeep = true;
        /// <summary>The siege drill (0.20.0, SiegeDrill): the computer's camps build every tower and the ram, then mass trebuchets in reserve and roll them out together; defenders against the player keep fire catapults up.</summary>
        public static bool SiegeDrill = true;
        /// <summary>
        /// Off (Dec 25; a proposal, besiege.leaderless): where the leader of a siege camp of a realm with an agent has no siege order, the strongest lord there who has one decides on the engines and the
        /// storm. Off: besiege.leader-decides as it stands, no other lord's order takes the leader's place.
        /// </summary>
        public static bool StrongestDecides;
        /// <summary>
        /// The campaign map's pace (0.20.3, MapSpeedPatch): the game's clock and every party's march run at this share of the game's own pace, at play
        /// and fast-forward alike (1: the game's own, 18 in-game hours a real minute at play). Nov 17: the agents' answers landed 12 to 19 in-game hours
        /// after the picture they read, and Dol Guldur kept changing its plans; I halved it.
        /// </summary>
        public static double MapSpeed = 1.0;
        /// <summary>
        /// The map's pace while every agent sleeps (0.26.0, MapPace): in a test run with nobody playing, the map runs at this share of the game's own pace while no agent
        /// is awake, and at MapSpeed from the moment one is (0: off, always MapSpeed; 4: the game's own fast-forward, the most allowed).
        /// </summary>
        public static double MapSpeedAsleep = 0;
        /// <summary>0.26.0 (MapPace): the chronicler's calls, and the hours its day pages fall due, count as an agent awake (off: the map may run fast while it writes).</summary>
        public static bool ChroniclerAwake = true;
        /// <summary>
        /// 0.26.1 (RecruitTour.Standing): your realm's lords and any lord our orders hold take, where they stand, every volunteer they can reach and pay for, as the
        /// computer's lords do in TFAOMFixes (off: the game's own one volunteer a notable an hour on a roll).
        /// </summary>
        public static bool RecruitAllReachable = true;
        /// <summary>
        /// 0.29.3 (FallenJoin): a fallen evil realm's houses join the evil realm with a castle or town nearest their home, and once a day any landless house of an
        /// evil people with no realm does the same (off: the game's own way, such houses wander and are ended 28 days later unless a realm takes them in).
        /// Off unless set: on in my games (arm.ps1 A and B), off in the playerless test runs so they compare with the runs before it.
        /// </summary>
        public static bool FallenJoin = false;
        /// <summary>
        /// 0.30.0 (WayPool): threads of the helper's own, on the efficiency cores, that work out the ways a page or a muster needs side by side (0: none, every way on the
        /// helper's one thread as before). The answers are the same either way; only their wait changes.
        /// </summary>
        public static int RouteThreads = 6;
        /// <summary>
        /// The memory tidy on the campaign map (0.22.1, MemoryTidy): the game's own letting-go of unused engine resources and pictures, which it does only at screen
        /// changes, made on the map once its reserved memory has grown this many MB since its lowest point (while the clock stands; the second while it runs).
        /// </summary>
        public static bool MemoryTidy = true;
        public static int MemoryTidyMb = 1500, MemoryTidyRunningMb = 3000;
        /// <summary>
        /// The battle recorder (0.34.0, BattleRecorder, docs/BATTLE-DISCOVERY.md): a read-only record of each battle the player fights in a scene (formations,
        /// orders, the game's battle AI, sight) into the campaign's data folder as battle-(time).jsonl. Off by default; it never gives an order or changes the AI.
        /// </summary>
        public static bool BattleRecord = false;
        /// <summary>How many frames a second of battle time the battle recorder writes (0.5 to 10).</summary>
        public static double BattleRecordHz = 2;
        /// <summary>The battle recorder's survey of the ground (0.34.2, BattleGroundSurvey): off, the recording goes on without the "ground" line.</summary>
        public static bool BattleGround = true;
        /// <summary>The survey asks for each separate piece of walking ground whether a way leads there (BattleGroundSurvey.Reached).</summary>
        public static bool BattleGroundWays = true;
        /// <summary>How many loads of a campaign keep their hourly pictures (for rewinding on the dashboard).</summary>
        public static int KeepLoads = 12;
        /// <summary>
        /// The helper's speed test (0.12.0, PerfRecord): how many hourly copies of the world each launch saves, from how many
        /// in-game hours into a load, for "SmokeTest --perf". 0 hours: none.
        /// </summary>
        public static int PerfRecordHours = 12;
        public static int PerfRecordAfter = 24;
        /// <summary>
        /// Test runs (0.11, docs/RUNS.md): the save a run starts from, how many in-game days it lasts, the rival realms it keeps
        /// numbers for, and the kingdom whose commander is tested (empty: the player's realm when the run's save is loaded).
        /// </summary>
        public static string RunSave = "TEST START";
        /// <summary>
        /// Whether a save is one a run starts from (0.23.0: run_save may name several, separated by ";", so my own runs' start save and the playerless one
        /// made from it both ready a run).
        /// </summary>
        public static bool IsRunSave(string save)
        {
            if (string.IsNullOrWhiteSpace(save)) return false;
            string s = save.Trim();
            return RunSave.Split(';').Any(x => string.Equals(x.Trim(), s, StringComparison.OrdinalIgnoreCase));
        }
        public static int RunDays = 60;
        public static List<string> RunRivals = new List<string> { "mistymountainorcs", "dolguldur" };
        public static string RunKingdom = "";
        /// <summary>
        /// The backup's place (0.13.1, Oct 28: the data stays local for now, on the D: drive): when a run ends,
        /// Runs.exe copies the records folder and every agent's folder there, after the run's bundle. Empty: no backup.
        /// </summary>
        public static string Backup = "";
        /// <summary>
        /// The war room's program (0.13.5): at each load, an agent switched on whose war room is not running is started with it, with no
        /// window (WarRooms.Check). Empty: an alarm says which is not running.
        /// </summary>
        public static string WarRoom = "";

        /// <summary>Lines of settings.txt that were not understood, for the start-up self-check.</summary>
        public static readonly List<string> Unknown = new List<string>();

        public static bool Full => Detail == "full";

        public static string AgentFolder => string.IsNullOrWhiteSpace(AgentDir) ? Path.Combine(Paths.Root, "agent") : AgentDir.Trim();

        private static string FilePath => Path.Combine(Paths.Root, "settings.txt");

        public static void Load()
        {
            Unknown.Clear();
            try
            {
                if (!File.Exists(FilePath)) { Save(); return; }
                bool missing = false;
                var seen = new HashSet<string>();
                foreach (string raw in File.ReadAllLines(FilePath))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("#")) continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) { Unknown.Add(line); continue; }
                    string key = line.Substring(0, eq).Trim().ToLowerInvariant();
                    string value = line.Substring(eq + 1).Trim();
                    seen.Add(key);
                    if (key.StartsWith("agent_dir.", StringComparison.Ordinal) && key.Length > 10) { AgentDirs[key.Substring(10)] = value; continue; }
                    if (key == "agents") { AgentFolders.Clear(); AgentFolders.AddRange(value.Split(';').Select(x => x.Trim()).Where(x => x.Length > 0)); continue; }
                    switch (key)
                    {
                        case "watch": if (value.Length > 0) Watch = value; break;
                        case "bridge": Bridge = On(value, Bridge); break;
                        case "record": Record = On(value, Record); break;
                        case "perf": Perf = On(value, Perf); break;
                        case "notify": Notify = On(value, Notify); break;
                        case "agent": Agent = Mode(value); break;
                        case "agent_lords": AgentLords = value.Length > 0 ? value : "all"; break;
                        case "agent_dir": AgentDir = value; break;
                        case "sighting_distance":
                            if (float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float sd) && sd > 0) SightingDistance = sd;
                            else Unknown.Add(line);
                            break;
                        case "detail": Detail = DetailLevel(value); break;
                        case "witness": Witness = On(value, Witness); break;
                        case "ai_reasons": AiReasons = On(value, AiReasons); break;
                        case "screen_alarms": ScreenAlarms = On(value, ScreenAlarms); break;
                        case "answer_alarm_minutes":
                            if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double m) && m > 0) AnswerAlarmMinutes = m;
                            else Unknown.Add(line);
                            break;
                        case "freeze_probe": FreezeProbe = On(value, FreezeProbe); break;
                        case "dashboard": Dashboard = On(value, Dashboard); break;
                        case "lieutenant_pause": LieutenantPause = On(value, LieutenantPause); break;
                        case "siege_food": SiegeFood = On(value, SiegeFood); break;
                        case "garrisons": Garrisons = On(value, Garrisons); break;
                        case "lieutenant_refusals": LieutenantRefusals = On(value, LieutenantRefusals); break;
                        case "ruling_clan_upkeep": RulingClanUpkeep = On(value, RulingClanUpkeep); break;
                        case "siege_drill": SiegeDrill = On(value, SiegeDrill); break;
                        case "siege_strongest_decides": StrongestDecides = On(value, StrongestDecides); break;
                        case "map_speed":
                            if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double ms) && ms >= 0.1 && ms <= 4) MapSpeed = ms;
                            else Unknown.Add(line);
                            break;
                        case "map_speed_asleep":
                            if (value.Trim().Equals("off", StringComparison.OrdinalIgnoreCase)) MapSpeedAsleep = 0;
                            else if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double ma) && (ma == 0 || (ma >= 0.1 && ma <= 4))) MapSpeedAsleep = ma;
                            else Unknown.Add(line);
                            break;
                        case "chronicler_awake": ChroniclerAwake = On(value, ChroniclerAwake); break;
                        case "recruit_all_reachable": RecruitAllReachable = On(value, RecruitAllReachable); break;
                        case "fallen_join": FallenJoin = On(value, FallenJoin); break;
                        case "route_threads":
                            if (value.Trim().Equals("off", StringComparison.OrdinalIgnoreCase)) RouteThreads = 0;
                            else if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int rt) && rt >= 0 && rt <= 14) RouteThreads = rt;
                            else Unknown.Add(line);
                            break;
                        case "memory_tidy": MemoryTidy = On(value, MemoryTidy); break;
                        case "battle_record": BattleRecord = On(value, BattleRecord); break;
                        case "battle_ground": BattleGround = On(value, BattleGround); break;
                        case "battle_ground_ways": BattleGroundWays = On(value, BattleGroundWays); break;
                        case "battle_record_hz":
                            if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double bh) && bh >= 0.5 && bh <= 10) BattleRecordHz = bh;
                            else Unknown.Add(line);
                            break;
                        case "memory_tidy_mb":
                            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int tm) && tm >= 200) MemoryTidyMb = tm;
                            else Unknown.Add(line);
                            break;
                        case "memory_tidy_running_mb":
                            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int trm) && trm >= 200) MemoryTidyRunningMb = trm;
                            else Unknown.Add(line);
                            break;
                        case "keep_loads":
                            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int kl) && kl >= 1) KeepLoads = kl;
                            else Unknown.Add(line);
                            break;
                        case "perf_record_hours":
                            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int ph) && ph >= 0) PerfRecordHours = ph;
                            else Unknown.Add(line);
                            break;
                        case "perf_record_after":
                            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int pa) && pa >= 0) PerfRecordAfter = pa;
                            else Unknown.Add(line);
                            break;
                        case "run_save": if (value.Length > 0) RunSave = value; break;
                        case "run_days":
                            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int rd) && rd >= 1) RunDays = rd;
                            else Unknown.Add(line);
                            break;
                        case "run_rivals": RunRivals = value.Split(';', ',').Select(x => x.Trim()).Where(x => x.Length > 0).ToList(); break;
                        case "run_kingdom": RunKingdom = value; break;
                        case "backup": Backup = value; break;
                        case "war_room": WarRoom = value; break;
                        default: Unknown.Add(line); break;
                    }
                }
                // a file from an older version gets the new keys written in, so they can be found and changed
                foreach (string k in new[] { "lieutenant_refusals", "sighting_distance", "detail", "witness", "ai_reasons", "screen_alarms", "answer_alarm_minutes", "freeze_probe", "dashboard", "keep_loads", "lieutenant_pause", "siege_food", "garrisons", "ruling_clan_upkeep", "siege_drill", "siege_strongest_decides", "map_speed", "map_speed_asleep", "chronicler_awake", "recruit_all_reachable", "fallen_join", "route_threads", "memory_tidy", "memory_tidy_mb", "memory_tidy_running_mb", "battle_record", "battle_record_hz", "battle_ground",
                                             "perf_record_hours", "perf_record_after", "run_save", "run_days", "run_rivals", "run_kingdom", "backup", "war_room" })
                    if (!seen.Contains(k)) missing = true;
                if (missing) Save();
            }
            catch (Exception e) { Log.Line("settings could not be read, defaults used: " + e.Message); }
        }

        public static void Save()
        {
            try
            {
                var sb = new StringBuilder();
                sb.AppendLine("# Bannerlord Agents settings. One \"key = value\" per line; the console commands change these.");
                sb.AppendLine("# the agents: their folders, each with its own agent.txt (realm, mode, lords); when set, watch, agent, agent_lords and agent_dir are not used");
                sb.AppendLine("agents = " + string.Join("; ", AgentFolders));
                sb.AppendLine("watch = " + Watch);
                sb.AppendLine("bridge = " + (Bridge ? "on" : "off"));
                sb.AppendLine("record = " + (Record ? "on" : "off"));
                sb.AppendLine("perf = " + (Perf ? "on" : "off"));
                sb.AppendLine("notify = " + (Notify ? "on" : "off"));
                sb.AppendLine("# agent channel: off, shadow (orders checked, not carried out) or live; agent_lords = all or hero ids/names");
                sb.AppendLine("agent = " + Agent);
                sb.AppendLine("agent_lords = " + AgentLords);
                sb.AppendLine("agent_dir = " + AgentDir);
                foreach (KeyValuePair<string, string> kv in AgentDirs) sb.AppendLine("agent_dir." + kv.Key + " = " + kv.Value);
                sb.AppendLine("# pokes: enemy lords further than this from all the realm's holdings poke only when heading for one or chasing its parties");
                sb.AppendLine("sighting_distance = " + SightingDistance.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("# logs (docs/LOGGING.md): detail = full or everyday; witness and ai_reasons are the two game hooks");
                sb.AppendLine("detail = " + Detail);
                sb.AppendLine("witness = " + (Witness ? "on" : "off"));
                sb.AppendLine("ai_reasons = " + (AiReasons ? "on" : "off"));
                sb.AppendLine("screen_alarms = " + (ScreenAlarms ? "on" : "off"));
                sb.AppendLine("answer_alarm_minutes = " + AnswerAlarmMinutes.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("freeze_probe = " + (FreezeProbe ? "on" : "off"));
                sb.AppendLine("# the dashboard (docs/DASHBOARD.md): the walking map, planned ways and the hourly pictures; keep_loads = loads of a campaign kept for rewinding");
                sb.AppendLine("dashboard = " + (Dashboard ? "on" : "off"));
                sb.AppendLine("keep_loads = " + KeepLoads.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("# the lieutenant (docs/LIEUTENANT.md): the game's clock stops while you type to it in the campaign map's chat box");
                sb.AppendLine("lieutenant_pause = " + (LieutenantPause ? "on" : "off"));
                sb.AppendLine("# a besieged castle or town about to run out of food draws on the food its lords inside carry (the game's own rule: off)");
                sb.AppendLine("siege_food = " + (SiegeFood ? "on" : "off"));
                sb.AppendLine("# 0.32.0: the garrison keeper: your lieutenant's garrison plans for your realm's castles and towns (Improved Garrisons' settings, transfers, guard parties, the lords' draw) kept each day, and its garrison and building orders taken; only while your lieutenant is live (off: none of it)");
                sb.AppendLine("garrisons = " + (Garrisons ? "on" : "off"));
                sb.AppendLine("# your lieutenant is woken once when the game refused orders of its answer, and tells you in a line what did not go through (each time one more call of its; off: it learns it with your next words)");
                sb.AppendLine("lieutenant_refusals = " + (LieutenantRefusals ? "on" : "off"));
                sb.AppendLine("# 0.24.6: in a playerless run the ruling clan (the game's player clan, which the player does not lead then) gets the game's daily clan upkeep too: wage limits by gold, governors, garrison wages and recruiting");
                sb.AppendLine("ruling_clan_upkeep = " + (RulingClanUpkeep ? "on" : "off"));
                sb.AppendLine("# the siege drill: the computer's camps build every siege tower and the ram, then mass trebuchets in reserve and roll them out together, and against you in person swap them for fire onagers; defenders against your own siege keep fire catapults up (the game's own siege strategies: off)");
                sb.AppendLine("siege_drill = " + (SiegeDrill ? "on" : "off"));
                sb.AppendLine("# where the leader of an agent's siege camp has no siege order: on, the strongest lord there who has one decides on the engines and the storm; off, nobody's order does");
                sb.AppendLine("siege_strongest_decides = " + (StrongestDecides ? "on" : "off"));
                sb.AppendLine("# the campaign map's pace: the clock and every march at this share of the game's own, at play and fast-forward alike (1: the game's own, 18 in-game hours a real minute at play; 0.5: half; from 0.1 to 4)");
                sb.AppendLine("map_speed = " + MapSpeed.ToString("0.###", CultureInfo.InvariantCulture));
                sb.AppendLine("# 0.26.0: in a test run with nobody playing, the map's pace while every agent sleeps; it drops to map_speed the moment one wakes and until its answer is carried out, so an answer takes the same in-game hours as at the steady pace (0 or off: always map_speed; 4: the game's own fast-forward, the most allowed)");
                sb.AppendLine("map_speed_asleep = " + (MapSpeedAsleep > 0 ? MapSpeedAsleep.ToString("0.###", CultureInfo.InvariantCulture) : "0"));
                sb.AppendLine("# 0.26.0: the chronicler's calls, and the hours its day pages fall due, count as an agent awake (off: the map may run fast while it writes, and its pages may come later in in-game hours than at the steady pace)");
                sb.AppendLine("chronicler_awake = " + (ChroniclerAwake ? "on" : "off"));
                sb.AppendLine("# 0.26.1: your realm's lords and any lord our orders hold take, where they stand, every volunteer they can reach and pay for (no dice), as the computer's lords do with TFAOMFixes' recruiting (off: the game's own rule, one volunteer a notable an hour on a roll)");
                sb.AppendLine("recruit_all_reachable = " + (RecruitAllReachable ? "on" : "off"));
                sb.AppendLine("# 0.29.3: a fallen evil realm's houses join the evil realm with a castle or town nearest their home, and once a day any landless house of an evil people with no realm does the same (off: the game's own way; arm.ps1 sets it on for A and B, off for the C arms)");
                sb.AppendLine("fallen_join = " + (FallenJoin ? "on" : "off"));
                sb.AppendLine("# 0.30.0: threads on the efficiency cores that work out the ways a look-up page or a muster needs side by side, beside the helper's own (0 or off: every way on the helper's one thread; the answers are the same either way)");
                sb.AppendLine("route_threads = " + RouteThreads.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("# the memory tidy (docs/ENGINE-NOTES.md): on the campaign map the game lets go of unused models and pictures only at screen changes; this does it on the map once the game's memory has grown memory_tidy_mb since its low point (memory_tidy_running_mb while the clock runs), at most every 3 minutes (off: only at screen changes, as the game does)");
                sb.AppendLine("memory_tidy = " + (MemoryTidy ? "on" : "off"));
                sb.AppendLine("memory_tidy_mb = " + MemoryTidyMb.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("memory_tidy_running_mb = " + MemoryTidyRunningMb.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("# 0.34.0: the battle recorder (docs/BATTLE-DISCOVERY.md): a read-only record of each battle you fight in a scene (formations, your orders, the game's battle AI, sight) as battle-(time).jsonl in the campaign's data folder, battle_record_hz frames a second (off: nothing recorded; it never gives an order or changes the AI)");
                sb.AppendLine("battle_record = " + (BattleRecord ? "on" : "off"));
                sb.AppendLine("battle_record_hz = " + BattleRecordHz.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("# 0.34.2: the battle recorder's survey of the ground (heights, what stands on it, where soldiers can walk, water, marked places, a castle's objects), a little each frame from the battle's start (off: the recording goes on without it)");
                sb.AppendLine("battle_ground = " + (BattleGround ? "on" : "off"));
                sb.AppendLine("# 0.37.0: the survey asks the game once for each separate piece of walking ground whether a way leads there (off: ground nobody can get to counts as passable in the survey, as before)");
                sb.AppendLine("battle_ground_ways = " + (BattleGroundWays ? "on" : "off"));
                sb.AppendLine("# the helper's speed test (docs/LOGGING.md): hourly copies of the world each launch saves for SmokeTest --perf, from this many in-game hours into a load (0 hours: none)");
                sb.AppendLine("perf_record_hours = " + PerfRecordHours.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("perf_record_after = " + PerfRecordAfter.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("# test runs (docs/RUNS.md): the saves a run starts from (several separated by ;), its length in in-game days, the rival realms it keeps numbers for, and the kingdom tested (empty: yours at the save)");
                sb.AppendLine("run_save = " + RunSave);
                sb.AppendLine("run_days = " + RunDays.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("run_rivals = " + string.Join("; ", RunRivals));
                sb.AppendLine("run_kingdom = " + RunKingdom);
                sb.AppendLine("# the backup (docs/LOGGING.md): where Runs.exe copies the records and the agents' folders when a run ends (empty: none)");
                sb.AppendLine("backup = " + Backup);
                sb.AppendLine("# the war room's program (docs/WARROOM.md): at each load, an agent switched on whose war room is not running is started with it (empty: an alarm says so)");
                sb.AppendLine("war_room = " + WarRoom);
                File.WriteAllText(FilePath, sb.ToString());
            }
            catch (Exception e) { Log.Line("settings could not be saved: " + e.Message); }
        }

        public static string Mode(string value)
        {
            string v = (value ?? "").Trim().ToLowerInvariant();
            return v == "shadow" || v == "live" ? v : "off";
        }

        public static string DetailLevel(string value)
        {
            string v = (value ?? "").Trim().ToLowerInvariant();
            return v == "everyday" ? "everyday" : "full";
        }

        public static bool On(string value, bool fallback)
        {
            switch ((value ?? "").Trim().ToLowerInvariant())
            {
                case "on": case "true": case "yes": case "1": return true;
                case "off": case "false": case "no": case "0": return false;
                default: return fallback;
            }
        }
    }
}
