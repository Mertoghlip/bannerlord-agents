using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using TaleWorlds.Library;

namespace BannerlordAgents
{
    /// <summary>
    /// The worker's side of the bridge: what each realm remembers, when it gets poked, and every file written.
    ///
    /// A realm is poked, at most once per in-game hour, when:
    /// - an enemy army comes into its view, or an enemy lord comes within reach of its holdings (sighting_distance),
    ///   heads for one of them or chases one of its parties: for the first time, or after 12 hours without;
    /// - its ruler gets a notice (a war, a siege or raid on its lands, a holding taken, an army broken, ...), except
    ///   the ones kept quiet, such as fights with bandits, caravans and villagers (Notices);
    /// - a full day passes with nothing new.
    /// Enemy lords further off are still in the report, just not a reason to poke (docs/reports/2026-10-08-pokes.md).
    /// Everything that happens within the same hour is merged into one poke. The watched realm's pokes carry the
    /// full view and the written report an agent would read; the player's own pokes are kept so each recorded
    /// decision can say what the player had just seen. Every report is fog-checked before it is written, and every
    /// notice is followed to the poke that carried it (docs/LOGGING.md).
    /// Worker thread only.
    /// </summary>
    internal static class Brain
    {
        internal sealed class Memory
        {
            public readonly Dictionary<string, ViewParty> LastSeen = new Dictionary<string, ViewParty>();
            /// <summary>
            /// Parties dropped from LastSeen lately (forgotten after ForgetHours, or destroyed), with the hour and their lord, kept ForgottenKeepHours for the fog check
            /// (Dec 7, KNOWN-FAULTS 26: a question book built in steps from the memory was checked against it after the next hour's look had forgotten parties seen
            /// 72 hours before; 236 of the run's 242 flagged lines said "last seen 70 to 72 hours ago").
            /// </summary>
            public readonly Dictionary<string, KeyValuePair<double, string>> Forgotten = new Dictionary<string, KeyValuePair<double, string>>();
            public HashSet<string> SeenLastHour = new HashSet<string>();
            /// <summary>The last hour each enemy lord or army was in view and close enough to poke for.</summary>
            public readonly Dictionary<string, double> LastClose = new Dictionary<string, double>();
            public double Started = double.NaN;
            public double LastPoke = double.NaN;
            public readonly List<Notice> Pending = new List<Notice>();
            public readonly List<Notice> News = new List<Notice>();
            public readonly List<Trigger> Recent = new List<Trigger>();
            public readonly Dictionary<string, List<double>> Sightings = new Dictionary<string, List<double>>();
            /// <summary>Each enemy army's trail, by party id (Trails).</summary>
            public readonly Dictionary<string, ViewTrail> Trails = new Dictionary<string, ViewTrail>();
            public int Pokes, PokedHoursRunning;
            /// <summary>What the hourly look found to poke about (sightings, the first look), waiting for the next report round (0.12.0).</summary>
            public readonly List<Trigger> Waiting = new List<Trigger>();
            /// <summary>The news the wake rule sorted and has not sent yet (0.15, TakeSorted).</summary>
            public readonly List<Trigger> Held = new List<Trigger>();
            /// <summary>Each own holding last warned about for hunger (0.13.20, LowFood): the hour, and the days of food it had then.</summary>
            public readonly Dictionary<string, KeyValuePair<double, double>> HungerTold = new Dictionary<string, KeyValuePair<double, double>>();
            /// <summary>Each own lord staying in the heartland (module 0.27.7, Heartland): the hour his stay began, and the hour he was last told about, by party.</summary>
            public readonly Dictionary<string, double> HeartlandSince = new Dictionary<string, double>(StringComparer.Ordinal), HeartlandTold = new Dictionary<string, double>(StringComparer.Ordinal);
            /// <summary>
            /// The big quiet news since the realm's last poke (0.25.0, item 13; contract (d)): every capture of one of its lords, every holding of its lost or taken by it,
            /// every battle of its with more than 500 of its men lost, oldest first, in plain words; poke.json carries them as since_last and they are cleared then.
            /// </summary>
            public readonly List<string> SinceLast = new List<string>();
            /// <summary>
            /// The bandit hideouts the realm has seen with bands inside (module 0.33.0), as it last saw them: the hour, and what it held then. One seen empty is
            /// dropped (it is clear); one not seen for ForgetHours is forgotten. The tools strike only hideouts here (World.KnownHideouts).
            /// </summary>
            public readonly Dictionary<string, KeyValuePair<double, HideoutRow>> Hideouts = new Dictionary<string, KeyValuePair<double, HideoutRow>>(StringComparer.Ordinal);
        }

        /// <summary>
        /// The hunger warning (0.13.20, Nov 1: a low-food warning, "X has only N days of food for a siege, and enemies are near", with
        /// all the proposed optional extras): an own castle or town not besieged with food for under LowFoodDays of siege, and an
        /// enemy lord or army in view within LowFoodNear of it. Told again after LowFoodEvery hours, or sooner once its food falls by a day more.
        /// </summary>
        public const double LowFoodDays = 3, LowFoodNear = 40, LowFoodEvery = 24;

        /// <summary>An enemy army's trail: a new point after this many map units marched, or this many hours; kept two days, at most 12 points.</summary>
        private const float TrailStep = 10f;
        private const double TrailEvery = 6, TrailKeep = 48;
        private const int TrailMost = 12;

        private const double OutOfSightHours = 12;
        private const double ForgetHours = 72;

        /// <summary>
        /// The bandit hideouts the realm sees this hour into its memory (module 0.33.0): one with bands inside as it is now, one seen empty dropped as clear; any
        /// not seen for ForgetHours forgotten. Worker thread, in the hourly look.
        /// </summary>
        internal static void NoteHideouts(Memory m, Snapshot s)
        {
            if (m == null || s == null) return;
            if (s.WatchedHideouts != null)
                foreach (KeyValuePair<string, string> kv in s.WatchedHideouts)
                {
                    if (!s.HideoutById.TryGetValue(kv.Key, out HideoutRow h)) continue;
                    if (h.Bands > 0) m.Hideouts[h.Id] = new KeyValuePair<double, HideoutRow>(s.Hours, h);
                    else m.Hideouts.Remove(h.Id);
                }
            foreach (string id in m.Hideouts.Where(x => s.Hours - x.Value.Key > ForgetHours).Select(x => x.Key).ToList()) m.Hideouts.Remove(id);
        }
        /// <summary>How long a party dropped from the memory still counts as known to the fog check (Memory.Forgotten): longer than any book takes to build.</summary>
        private const double ForgottenKeepHours = 3;
        private const int SmallestLordParty = 50;

        private static readonly Dictionary<string, Memory> Mem = new Dictionary<string, Memory>();
        private static readonly List<string> RecentDecisions = new List<string>();
        private static readonly List<string> RecentPokes = new List<string>();
        private static string _dir;

        /// <summary>The latest hour, the whole copy (each agent keeps its own realm's view of it: RealmAgent.Latest).</summary>
        public static Snapshot Latest;
        public static int DecisionsWritten, PokesWatched, PokesPlayer;
        /// <summary>The in-game day tools.txt last took the kept tools' records (0.13).</summary>
        private static long _toolsDay = long.MinValue;

        public static string Dir => _dir ?? (_dir = Paths.Data("unknown"));

        /// <summary>
        /// A campaign was loaded, with one agent for one realm in agent_dir (the smoke test). loadedAt is the in-game hour of its
        /// save, so the chronicle can be cut back to it; history, the game's own lines about the realm (GameHistory), to start it.
        /// </summary>
        public static void Reset(string campaign, double loadedAt = double.NaN, string realm = null, List<ChronicleEntry> history = null)
            => Reset(campaign, loadedAt, realm != null ? new List<string> { realm } : new List<string>(),
                     realm != null && history != null ? new Dictionary<string, List<ChronicleEntry>> { [realm] = history } : null);

        /// <summary>The same, for realms whose channels the settings of 0.8 name (agent_dir, agent_dir.&lt;realm&gt;).</summary>
        public static void Reset(string campaign, double loadedAt, List<string> realms, Dictionary<string, List<ChronicleEntry>> histories)
            => Reset(campaign, loadedAt, realms.Select((r, i) => AgentConfig.FromSettings(r, Settings.AgentFolderFor(r, i == 0), Settings.Agent, Settings.AgentLords)).ToList(), histories);

        /// <summary>The history of the game now running (History, since 0.9.1): which records it lived through.</summary>
        public static History History = History.Unmarked("", double.NaN);

        /// <summary>
        /// A campaign was loaded, with its agents (Agents.Configured, each realm resolved), the game's own history of each realm,
        /// and which records are this game's history (History; for none, the unlabelled records up to the save's hour).
        /// </summary>
        public static void Reset(string campaign, double loadedAt, List<AgentConfig> agents, Dictionary<string, List<ChronicleEntry>> histories, History history = null)
        {
            History = history ?? History.Unmarked(Bridge.LoadId, loadedAt);
            Files.FlushAll();
            Mem.Clear();
            RecentDecisions.Clear();
            RecentPokes.Clear();
            Latest = null;
            Steps.Clear();
            RoundViews.Clear();
            SeatsNewest.Clear();
            SeatsReported.Clear();
            _publishedOf = null;
            _publishedHours = double.NaN;
            LtReportHours.Clear();
            LtLookupsHours.Clear();
            PageViews.Clear();
            _dashboardHours = double.NaN;
            _caughtUpOf = null;
            RoundWaited.Clear();
            DecisionsWritten = PokesWatched = PokesPlayer = 0;
            _dir = Paths.Data(campaign);
            MarkLoad(loadedAt, agents);
            Tools.Runner.Reset();
            HostBook.Reset();
            WakeRules.Reset();
            Writes.Reset();
            Outcomes.Reset();
            Episodes.Reset();
            RecordedReports.Clear();
            Agents.Reset(_dir, loadedAt, agents, histories, History);
            // each realm's own tools, read again from its folder (0.13), then every channel's library with them
            Tools.OwnLibrary.Reset();
            // the letters and joint plans of this save's history (0.13, B5)
            Allies.Reset(_dir, History);
            _toolsDay = long.MinValue;
            AgentChannel.WriteLibrary();
            Audit.Reset();
            LiveMap.Reset();
            // Dec 7 (KNOWN-FAULTS 50): only this save's history's won battles, and in a test run only the run's own
            Takings.Reset(_dir, History, Run.Current != null ? Run.Current.H0 : double.NaN);
            InPerson.Reset(_dir, History);
            BattleReportDesk.Reset(_dir, campaign, History, loadedAt);
        }

        /// <summary>
        /// Where each record file stood when this load began (loads.jsonl in the campaign's folder), so the dashboard's log can show
        /// one load's pokes, answers and receipts alone: a campaign reloaded from the same save repeats its hours. Each agent's war
        /// room logs where its warroom.txt says (log_dir), so each agent's own files are marked, and the load names its agents.
        /// </summary>
        private static void MarkLoad(double loadedAt, List<AgentConfig> agents)
        {
            try
            {
                string warroom = AgentConfig.DefaultLogDir;
                long Size(string dir, string f) { string p = Path.Combine(dir, f); return File.Exists(p) ? new FileInfo(p).Length : 0; }
                var offsets = new Dictionary<string, long>
                {
                    ["orders.jsonl"] = Size(_dir, "orders.jsonl"), ["notices.jsonl"] = Size(_dir, "notices.jsonl"),
                    ["calls.jsonl"] = Size(warroom, "calls.jsonl"), ["routes.jsonl"] = Size(warroom, "routes.jsonl")
                };
                var named = agents.Where(a => a?.Realm != null).ToList();
                foreach (AgentConfig a in named)
                {
                    offsets["pokes_" + a.Realm + ".jsonl"] = Size(_dir, "pokes_" + a.Realm + ".jsonl");
                    offsets["calls.jsonl@" + a.Realm] = Size(a.LogDir ?? warroom, "calls.jsonl");
                    offsets["routes.jsonl@" + a.Realm] = Size(a.LogDir ?? warroom, "routes.jsonl");
                }
                Files.Append(Path.Combine(_dir, "loads.jsonl"), Json.Line(new
                {
                    LoadId = Bridge.LoadId, LoadedAt = double.IsNaN(loadedAt) ? (double?)null : loadedAt, Realm = named.FirstOrDefault()?.Realm, Realms = named.Select(a => a.Realm).ToList(),
                    Agents = named.Select(a => new { a.Realm, a.Workspace, a.LogDir, a.Mode }).ToList(), History = History.ForAgent(), HistoryText = History.ToString(),
                    Wall = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", Text.Inv), Offsets = offsets
                }));
                Files.FlushAll();
            }
            catch (Exception e) { Diag.Swallowed("marking the load in loads.jsonl", e); }
        }

        /// <summary>The latest hour as this realm's agent has it (the whole copy for none).</summary>
        public static Snapshot LatestFor(string realm) => Agents.Of(realm)?.Latest ?? Latest;

        /// <summary>A tool's call-back (worker): a notice for its realm, so it reaches the agent with this hour's poke.</summary>
        public static void ToolNotice(string text, string party, double hours, string place = null, string realm = null, string news = null, string reason = null)
        {
            string fid = realm ?? Latest?.Watched;
            if (fid == null) return;
            OnNotice(new Notice { Id = NoticeIds.Next(), Hours = hours, Kind = "tool", Text = text, Factions = { fid }, Party = party, Place = place, News = news, Reason = reason });
        }

        /// <summary>Every id the agent may legitimately be shown this hour beyond the report's own lists (for the fog check).</summary>
        /// <summary>
        /// For the fog check, beyond the report's own lists: what the realm (realm) sees, remembers or holds orders on, its own
        /// lords riding in its armies (YOUR PURSE names them, 0.9.4; Oct 23 they were flagged), and the parties its poke is
        /// about (triggers), which the game's own news named to it whether or not its eyes saw them (Oct 22: a raider of its
        /// village, gone before the hour's look).
        /// </summary>
        internal static IEnumerable<string> Known(Snapshot s, string realm, Dictionary<string, Sighting> sees, Memory m, Tools.World w, List<Trigger> triggers = null,
                                                  Dictionary<string, ViewParty> lastSeen = null, Dictionary<string, ViewTrail> trails = null)
        {
            // the human player's own party and hero (0.17.3, Nov 8: the agents are told which party is the human player's, in plain words)
            if (s.PlayerParty != null)
            {
                yield return s.PlayerParty;
                if (s.PartyById.TryGetValue(s.PlayerParty, out PartyRow pp) && pp.Leader != null) yield return pp.Leader;
            }
            foreach (PartyRow r in s.Parties)
            {
                if (r.Kind != "lord" || r.Faction == null || r.Faction != realm) continue;
                yield return r.Id;
                if (r.Leader != null) yield return r.Leader;
            }
            if (triggers != null)
                foreach (Trigger t in triggers)
                {
                    // the place a poke's own news names (0.12.4: "Fight over a raid at Ufthak", one of the realm's lords there, flagged
                    // the ready-made fact "Near Ufthak [castle_village_GBC4_1]" in run 20261025-1831-C2)
                    if (t.Place != null) yield return t.Place;
                    if (t.Party == null || !s.PartyById.TryGetValue(t.Party, out PartyRow tr)) continue;
                    yield return tr.Id;
                    if (tr.Leader != null) yield return tr.Leader;
                }
            foreach (string id in sees.Keys)
            {
                yield return id;
                if (s.PartyById.TryGetValue(id, out PartyRow r) && r.Leader != null) yield return r.Leader;
            }
            // Dec 7 (KNOWN-FAULTS 26): the copy of the memory the pages were built from when one is given, the trails (their ids were never known), the parties dropped
            // from the memory in the last hours (a book built in steps may name them), the realm's own lords with no party, and the ids its agent itself named
            foreach (KeyValuePair<string, ViewParty> kv in lastSeen ?? m.LastSeen)
            {
                yield return kv.Key;
                if (kv.Value.Lord != null) yield return kv.Value.Lord;
            }
            foreach (KeyValuePair<string, ViewTrail> kv in trails ?? m.Trails)
            {
                yield return kv.Key;
                if (kv.Value?.Lord != null) yield return kv.Value.Lord;
            }
            foreach (KeyValuePair<string, KeyValuePair<double, string>> kv in m.Forgotten)
            {
                yield return kv.Key;
                if (kv.Value.Value != null) yield return kv.Value.Value;
            }
            // module 0.33.0: the bandit hideouts it has seen (a guard's strike on one names it), and those it sees now
            foreach (string id in m.Hideouts.Keys) yield return id;
            if (s.WatchedHideouts != null) foreach (string id in s.WatchedHideouts.Keys) yield return id;
            if (s.Unled != null)
                foreach (UnledRow u in s.Unled)
                {
                    yield return u.Hero;
                    if (u.Holding != null) yield return u.Holding;
                }
            if (s.Captives != null)
                foreach (CaptiveRow c in s.Captives)
                {
                    yield return c.Hero;
                    if (c.Holding != null) yield return c.Holding;
                    if (c.Party != null) yield return c.Party;
                    if (c.PartyLord != null) yield return c.PartyLord;
                }
            if (s.Clans != null) foreach (ClanRow c in s.Clans) if (c.Leader != null) yield return c.Leader;
            Channel named = realm != null ? Agents.Of(realm)?.Channel : null;
            if (named != null) foreach (string id in named.NamedIds()) yield return id;
            if (w != null) foreach (string id in Tools.Runner.Ids(w)) if (id != null) yield return id;
            // what its commander's reports name: its own lords stood there. A flagged line would come onto the ruler's screen, and nothing of a report may (battle-word.not-for-me)
            foreach (string id in BattleReportDesk.Ids(realm)) yield return id;
            // and the page of its words to its commander: the list of ids it has named begins anew at a load, but the words stand on
            foreach (string id in BattleReports.Ids(BattleWordWay.Page(s, realm))) yield return id;
            // what stands in a letter or a joint plan between this realm and another is known to both (reports.both-know, Jan 1, 2027; KNOWN-FAULTS 26)
            if (realm != null)
            {
                foreach (Allies.Letter l in Allies.AllLetters())
                    if (l.From == realm || l.To == realm) foreach (string id in BattleReports.Ids(l.Text)) yield return id;
                foreach (Allies.Plan p in Allies.AllPlans())
                    if (p.From == realm || p.To == realm) foreach (string id in BattleReports.Ids(Allies.PlanText(s, p).Trim('[', ']'))) yield return id;
            }
            // the holding of a siege or a battle the realm sees (0.11.3: a siege seen by its camp, the walls just beyond sight, flagged the place's id)
            foreach (SiegeRow g in s.Sieges) if (g.Besieger != null && sees.ContainsKey(g.Besieger)) yield return g.Settlement;
            foreach (BattleRow b in s.Battles) if (b.Settlement != null && b.Attackers.Parties.Concat(b.Defenders.Parties).Any(sees.ContainsKey)) yield return b.Settlement;
            // the realms, clans, policies, votes and offers of its ruler's own screens: its DIPLOMACY and OPEN VOTES sections (0.13.6)
            if (s.Diplomacy != null && realm != null && s.Diplomacy.TryGetValue(realm, out DiploView dv))
                foreach (string id in DiploRules.Ids(dv)) if (id != null) yield return id;
            // the player's own party, in the player's realm's report (the lieutenant's, 0.10)
            if (s.PlayerParty != null && s.PartyById.TryGetValue(s.PlayerParty, out PartyRow me) && me.Faction != null && me.Faction == s.Watched)
            {
                yield return me.Id;
                if (me.Leader != null) yield return me.Leader;
            }
        }

        /// <summary>A party about to leave the memory, kept a while for the fog check (Memory.Forgotten).</summary>
        private static void Forget(Memory m, string id, double hours)
        {
            if (m == null || id == null || !m.LastSeen.TryGetValue(id, out ViewParty vp)) return;
            m.Forgotten[id] = new KeyValuePair<double, string>(hours, vp?.Lord);
        }

        /// <summary>What a realm remembers: an agent's realm's is its agent's (RealmAgent.Memory); any other's (the player's) is kept here.</summary>
        public static Memory Get(string fid)
        {
            RealmAgent ag = Agents.Of(fid);
            if (ag != null) return ag.Memory;
            fid = fid ?? "none";
            if (!Mem.TryGetValue(fid, out Memory m)) Mem[fid] = m = new Memory();
            return m;
        }

        public static void OnNotice(Notice n)
        {
            Diag.Event("notice", n.Kind, new { id = n.Id, factions = n.Factions, party = n.Party, text = n.Text, quiet = n.Quiet });
            if (n.Factions.Count == 0) Diag.Count("notice:for no realm we follow");
            if (n.Kind == "party_destroyed" && n.Party != null)
            {
                foreach (Memory m in Mem.Values) { Forget(m, n.Party, n.Hours); m.LastSeen.Remove(n.Party); }
                foreach (RealmAgent a in Agents.All) { Forget(a.Memory, n.Party, n.Hours); a.Memory.LastSeen.Remove(n.Party); }
            }
            Files.Append(Path.Combine(Dir, "notices.jsonl"), Json.Line(n));
            Chronicle.FromNotice(n);
            if (n.Quiet != null)
            {
                // kept to the logs: no poke, not in the chronicle, and not in the report's news either
                Diag.Count("quiet");
                Diag.Count("quiet:" + n.Quiet);
                return;
            }
            if (n.RecordOnly) Diag.Count("notice:record only");
            foreach (string f in n.Factions.Distinct())
            {
                Memory m = Get(f);
                // 0.25.0 (item 13): the big quiet news rides the realm's next poke whatever wakes it
                if (n.Since != null && n.Since.TryGetValue(f, out string since) && since != null)
                {
                    m.SinceLast.Add(since);
                    if (m.SinceLast.Count > 200) m.SinceLast.RemoveRange(0, m.SinceLast.Count - 200);
                }
                if (!n.RecordOnly) m.Pending.Add(n);
                m.News.Add(n);
                m.News.RemoveAll(x => n.Hours - x.Hours > 48);
            }
        }

        /// <summary>
        /// The whole hour at once (the smoke test, and anything outside the bridge): its order rules and look (Decide), then
        /// every report step of the hour (NextStep). The bridge runs the two apart since 0.12.0: Decide on the helper's urgent
        /// lane every hour, the reports on its reporting lane for the newest hour only (Background).
        /// </summary>
        public static void OnHour(Snapshot s)
        {
            Decide(s);
            for (Action step = NextStep(); step != null; step = NextStep()) step();
        }

        /// <summary>
        /// The urgent part of an hour (0.12.0), every hour: the order rules of each agent's lords (their call-backs become notices
        /// for the next report), and what each realm sees (sightings, trails, the last-seen list), so nothing seen in an hour is
        /// lost when its report is folded into a later one. Kept short: it is what an order's lord waits on.
        /// </summary>
        public static void Decide(Snapshot s)
        {
            // an hour of the loaded game before the helper's own reset for it (urgent jobs go first): the agents and runs here are still the left game's; the next hour is decided
            if (Background.HelperBehind) return;
            long began = Stopwatch.GetTimestamp();
            var ms = new Dictionary<string, double>();
            double lagMs = s.Wall > 0 ? (DateTime.UtcNow.Ticks - s.Wall) / 10000.0 : -1;
            double behind = Background.OrdersBehind;
            Latest = s;
            Roads.Known = s.Roads != null;
            if (RetreatRest.Unnumbered(s.Hours).Count > 0) Orders.NumberRests(s.Hours);   // normally done at once after the retreat (Orders.RetreatMade)
            Timed(ms, "calibrate", () => Forecast.Calibrate(s));
            if (s.Sight != null) Timed(ms, "sight check", () => Audit.PlayerSight(s.Sight, s.Hours));
            // each agent's own hour, on its realm's view of the copy (since 0.9 every agent the same way)
            var seats = new List<KeyValuePair<RealmAgent, Snapshot>>();
            foreach (Snapshot v in s.SeatViews().Where(x => x.Watched != null))
            {
                RealmAgent ag = Agents.Serving(v.Watched);
                if (ag == null) continue;
                ag.Latest = v;
                seats.Add(new KeyValuePair<RealmAgent, Snapshot>(ag, v));
                SeatsNewest[v.Watched] = new KeyValuePair<RealmAgent, Snapshot>(ag, v);
            }
            Tools.Runner.TimesBegin();
            foreach (KeyValuePair<RealmAgent, Snapshot> kv in seats)
            {
                RealmAgent ag = kv.Key;
                Snapshot v = kv.Value;
                Chronicle.Ensure(v.Watched, Views.FactionName(v, v.Watched), v.Hours);
                if (v.WatchedSees == null) continue;
                // the tools first: their call-backs of this hour go out with the next poke
                Timed(ms, "orders", () => Tools.Runner.OnHour(v, ag));
                Timed(ms, "look", () => Observe(v, v.Watched, v.WatchedSees, v.HostileToWatched, false));
                // the enemy hosts it sees, for their numbers and their growth (Dec 30): every hour, also those no report is written in. No wake comes of it (reports.host-whose)
                Guarded("the enemy hosts of the hour", () => Timed(ms, "hosts", () => HostBook.Note(Tools.Runner.WorldFor(v))));
                Timed(ms, "front", () => FrontReading.Hour(v, ag));
                // the realm's numbers at each day's start, for the episode index (0.13, C4)
                if (ag.On && !ag.Config.IsLieutenant) Episodes.MaybeDay(v);
            }
            if (s.PlayerFaction != null && !seats.Any(kv => kv.Value.Watched == s.PlayerFaction))
                Timed(ms, "look", () => Observe(s, s.PlayerFaction, PlayerSees(s), s.HostileToPlayer, true));
            DropOrphanNotices(s);
            Timed(ms, "recruitment", () => { foreach (KeyValuePair<RealmAgent, Snapshot> kv in seats) Recruitment.OnHour(kv.Value); });
            // the kept tools' records in tools.txt, refreshed once a day (0.13): each change costs the war room one fresh cache write
            long day = (long)Math.Floor(s.Hours / 24);
            if (day != _toolsDay)
            {
                _toolsDay = day;
                foreach (string realm in Tools.OwnLibrary.TakeChanged()) AgentChannel.WriteLibrary(realm);
            }
            Background.DecidedHours = s.Hours;
            double total = Took(began);
            LastOrdersMs = ms;
            Diag.Sample("helper:orders ms", total);
            Diag.Event("hour", Text.When(s.Hours), new
            {
                parties = s.Parties.Count, settlements = s.Settlements.Count, worker_lag_ms = Math.Round(lagMs, 1), behind_hours = Math.Round(behind, 1),
                parts_ms = s.PartsMs?.Select(x => Math.Round(x, 3)).ToArray(), orders_ms = Round(ms), orders_total_ms = Math.Round(total, 1),
                orders = Tools.Runner.TimesTaken()   // by kind of order and by part (reports.orders-timed)
            });
            PerfRecord.Maybe(s);
        }

        // ---------- the reporting lane (0.12.0) ----------

        private static readonly Queue<Action> Steps = new Queue<Action>();
        private static readonly List<KeyValuePair<Snapshot, View>> RoundViews = new List<KeyValuePair<Snapshot, View>>();
        // each watched realm's newest hour (its agent and its view of it), and the one last reported
        private static readonly Dictionary<string, KeyValuePair<RealmAgent, Snapshot>> SeatsNewest = new Dictionary<string, KeyValuePair<RealmAgent, Snapshot>>();
        private static readonly Dictionary<string, Snapshot> SeatsReported = new Dictionary<string, Snapshot>();
        private static Snapshot _publishedOf;
        private static double _publishedHours = double.NaN;
        // 0.29.4 (CatchUp): the hour of the lieutenant's report and look-ups last written, by realm; of the dashboard's last picture; the newest hour a catch-up was
        // last weighed for; and what the round now running left waiting
        private static readonly Dictionary<string, double> LtReportHours = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, double> LtLookupsHours = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        private static double _dashboardHours = double.NaN;
        private static Snapshot _caughtUpOf;
        private static readonly List<string> RoundWaited = new List<string>();
        /// <summary>The parts of the latest hour's orders and look, and of the latest report round, in ms (the speed test reads them).</summary>
        public static Dictionary<string, double> LastOrdersMs = new Dictionary<string, double>(), LastRoundMs = new Dictionary<string, double>();

        /// <summary>
        /// The next report step, or null when the newest hour is reported (Background's reporting lane). A round reports the
        /// newest hour only: the checks, then each agent in a step of its own (its view, its poke with everything waiting since
        /// its last one, its look-ups), then the dashboard's picture. Hours that came while a round ran are folded into the next.
        /// Since 0.29.4 (CatchUp), with the newest hour reported and the clock stopped in a game somebody plays, what light rounds
        /// left waiting is written from the newest hour. After a load no round begins until each realm's history is whole (Dec 28, Chronicle.Awaited).
        /// </summary>
        public static Action NextStep()
        {
            if (Steps.Count == 0)
            {
                Snapshot s = Latest;
                if (s == null) return null;
                if (Chronicle.Awaited) return null;
                if (!ReferenceEquals(s, _publishedOf)) BeginRound(s);
                else if (!BeginCatchUp(s)) return null;
            }
            return Steps.Count > 0 ? Steps.Dequeue() : null;
        }

        private static void BeginRound(Snapshot s)
        {
            _publishedOf = s;
            RoundViews.Clear();
            RoundWaited.Clear();
            int folded = double.IsNaN(_publishedHours) ? 0 : Math.Max(0, (int)Math.Round(s.Hours - _publishedHours) - 1);
            var ms = new Dictionary<string, double>();
            var files = new FileTally();
            long began = Stopwatch.GetTimestamp();
            Steps.Enqueue(() => Timed(ms, "checks", () => Audit.CheckSnapshot(s)));
            foreach (string realm in SeatsNewest.Keys.ToList())
            {
                string r = realm;
                Steps.Enqueue(() => Guarded("the report of " + r, () => PublishSeat(r, ms, files, s.Hours)));
            }
            // your realm's report every hour while you play a test run of yours (A, B): the training record's quiet hours (0.13, C2)
            if (s.RecordHourly && s.PlayerFaction != null) Steps.Enqueue(() => Guarded("your realm's hourly record", () => Timed(ms, "record", () => RecordHour(s))));
            if (Settings.Dashboard) Steps.Enqueue(() => Guarded("writing the dashboard's hourly picture", () =>
            {
                // 0.29.4 (CatchUp): a light round draws it only once the last picture is DashboardMostHours old; the clock's stopping catches it up
                if (!CatchUp.DrawDashboard(CatchUp.Light(MapPace.Brakes, Watchdog.Speed, Background.PostedHours, s.Hours), _dashboardHours, s.Hours))
                {
                    RoundWaited.Add("dashboard");
                    Diag.Count("catch-up:the dashboard's picture waited");
                    return;
                }
                Timed(ms, "dashboard", () => DashboardHour(s, RoundViews.ToList()));
                _dashboardHours = s.Hours;
            }));
            Steps.Enqueue(() => EndRound(s, folded, ms, files, began));
        }

        private static double HourOf(Dictionary<string, double> hours, string realm) => realm != null && hours.TryGetValue(realm, out double h) ? h : double.NaN;

        /// <summary>
        /// 0.29.4 (CatchUp): the newest hour is reported and nothing else waits. In a game somebody plays with the clock stopped, what light rounds left waiting is
        /// written from that hour: the lieutenant's report and look-ups where they are older, and the dashboard's picture. Weighed once for each newest hour (a step
        /// that fails is not tried again until the next hour). False when there is nothing to do.
        /// </summary>
        private static bool BeginCatchUp(Snapshot s)
        {
            if (ReferenceEquals(s, _caughtUpOf) || !CatchUp.MayCatchUp(MapPace.Brakes, Watchdog.ClockRunning)) return false;
            _caughtUpOf = s;
            var ms = new Dictionary<string, double>();
            var files = new FileTally();
            var what = new List<string>();
            long began = Stopwatch.GetTimestamp();
            foreach (KeyValuePair<string, KeyValuePair<RealmAgent, Snapshot>> kv in SeatsNewest.ToList())
            {
                RealmAgent ag = kv.Value.Key;
                Snapshot v = kv.Value.Value;
                if (ag == null || !ag.On || !ag.Config.IsLieutenant || v == null || v.Watched == null || v.WatchedSees == null) continue;
                string realm = kv.Key;
                bool report = CatchUp.Behind(HourOf(LtReportHours, realm), v.Hours), look = CatchUp.Behind(HourOf(LtLookupsHours, realm), v.Hours);
                if (!report && !look) continue;
                what.Add("the lieutenant's " + (report && look ? "report and look-ups" : report ? "report" : "look-ups"));
                Steps.Enqueue(() => InSteps("the lieutenant's papers, caught up", LieutenantPapers(ag, v, realm, report, look, ms, files)));
            }
            if (Settings.Dashboard && CatchUp.Behind(_dashboardHours, s.Hours) && RoundViews.Count > 0)
            {
                what.Add("the dashboard's picture");
                List<KeyValuePair<Snapshot, View>> views = RoundViews.ToList();
                Steps.Enqueue(() => Guarded("the dashboard's picture, caught up", () =>
                {
                    Timed(ms, "dashboard", () => DashboardHour(s, views));
                    _dashboardHours = s.Hours;
                }));
            }
            if (what.Count == 0) return false;
            Steps.Enqueue(() =>
            {
                Diag.Count("catch-up:with the clock stopped");
                Diag.Event("catch-up", "with the clock stopped", new { hours = s.Hours, date = Text.When(s.Hours), what, ms = Round(ms), wall_ms = Math.Round(Took(began), 1), files_written = files.Written });
            });
            return true;
        }

        /// <summary>
        /// 0.29.4 (CatchUp): before my words go to the lieutenant (helper, regular lane, just ahead of the chat), its report and look-ups from the newest hour copied,
        /// where those it has are older. The clock is held while its window is open, so this is the catch-up the lieutenant reads.
        /// </summary>
        public static void LieutenantPapersNow(RealmAgent ag)
        {
            Snapshot v = ag?.Latest;
            if (v == null || !ag.On || !ag.Config.IsLieutenant || v.Watched == null || v.WatchedSees == null) return;
            string realm = v.Watched;
            Chronicle.ReadNow(realm, Views.FactionName(v, realm), v.Hours);
            bool report = CatchUp.Behind(HourOf(LtReportHours, realm), v.Hours), look = CatchUp.Behind(HourOf(LtLookupsHours, realm), v.Hours);
            if (!report && !look)
            {
                Diag.Count("catch-up:the lieutenant's papers already current");
                return;
            }
            long began = Stopwatch.GetTimestamp();
            var ms = new Dictionary<string, double>();
            var files = new FileTally();
            foreach (object step in LieutenantPapers(ag, v, realm, report, look, ms, files)) { }
            Diag.Count("catch-up:the lieutenant's papers before your words");
            Diag.Event("catch-up", "the lieutenant's papers before your words", new { hours = v.Hours, date = Text.When(v.Hours), report, lookups = look, ms = Round(ms), wall_ms = Math.Round(Took(began), 1) });
        }

        /// <summary>0.29.4 (CatchUp): the lieutenant's report (report) and look-ups (look) of one hour, in steps.</summary>
        private static IEnumerable LieutenantPapers(RealmAgent ag, Snapshot v, string realm, bool report, bool look, Dictionary<string, double> ms, FileTally files)
        {
            Memory m = Get(v.Watched);
            Tools.World w = Tools.Runner.WorldFor(v);
            if (report)
            {
                View view = null;
                string text = null;
                Timed(ms, "view", () => view = Views.Build(v, v.Watched, v.WatchedSees, v.HostileToWatched, m));
                Timed(ms, "report", () => text = Views.Report(view, null, new ReportExtras { InForce = Tools.Runner.InForce(w), Lookups = true, Ruler = Views.RulerLine(v), GarrisonLines = BannerlordAgents.Garrisons.GarrisonFacts.SectionFor(v.Watched) }));
                Timed(ms, "fog check", () => Audit.CheckReport(view, text, v.WatchedSees, v.InspectedByWatched, "hourly report", Known(v, v.Watched, v.WatchedSees, m, w)));
                if (!(HourOf(LtReportHours, realm) > v.Hours + 1e-6))
                {
                    Timed(ms, "files", () => ag.Channel.OnHour(v.Hours, text));
                    LtReportHours[realm] = v.Hours;
                }
                yield return null;
            }
            if (look)
                foreach (object step in LookupSteps(ag, realm, w, m, ms, files, v.Hours))
                    yield return step;
        }

        private static void EndRound(Snapshot s, int folded, Dictionary<string, double> ms, FileTally files, long began)
        {
            _publishedHours = s.Hours;
            Background.PublishedHours = s.Hours;
            Background.NoteRound(folded);
            LastRoundMs = ms;
            double work = ms.Values.Sum();
            Diag.Sample("helper:reports ms", work);
            if (folded > 0) Diag.Count("reports:hours folded", folded);
            Diag.Event("reports", Text.When(s.Hours), new
            {
                folded, behind_hours = Math.Round(Background.ReportsBehind, 1), ms = Round(ms), work_ms = Math.Round(work, 1), wall_ms = Math.Round(Took(began), 1),
                files_written = files.Written, files_unchanged = files.Unchanged,
                // 0.29.4 (CatchUp): what this light round left for the clock's stopping
                waited = RoundWaited.Count > 0 ? RoundWaited.ToList() : null
            });
        }

        /// <summary>
        /// The lieutenant's report on the spot (0.13.9): when the ruler speaks before any hour has been copied since the load (the game is loaded
        /// paused, and the lieutenant's window holds the clock), the game's thread copies one and this writes the lieutenant's report and look-ups
        /// from it, and nothing else of an hour: no orders stepped, no pokes, no day lines. Before, the lieutenant read the report the last session
        /// wrote (Oct 29, chat 11: written before the load, by the version before army lords were listed).
        /// </summary>
        public static void LieutenantReportNow(Snapshot s, string realm)
        {
            foreach (Snapshot v in s.SeatViews().Where(x => x.Watched == realm))
            {
                RealmAgent ag = Agents.Serving(v.Watched);
                if (ag == null || !ag.On || !ag.Config.IsLieutenant || v.WatchedSees == null || ag.Latest != null) continue;   // an hour came meanwhile: its report stands
                Memory m = Get(v.Watched);
                Chronicle.ReadNow(v.Watched, Views.FactionName(v, v.Watched), v.Hours);   // Dec 28: its recent history was missing here until the clock had run an hour
                View view = Views.Build(v, v.Watched, v.WatchedSees, v.HostileToWatched, m);
                Tools.World w = Tools.Runner.WorldFor(v);
                string report = Views.Report(view, null, new ReportExtras { InForce = Tools.Runner.InForce(w), Lookups = true, Ruler = Views.RulerLine(v), GarrisonLines = BannerlordAgents.Garrisons.GarrisonFacts.SectionFor(v.Watched) });
                Audit.CheckReport(view, report, v.WatchedSees, v.InspectedByWatched, "report written on the spot", Known(v, v.Watched, v.WatchedSees, m, w));
                ag.Channel.OnHour(v.Hours, report);
                ag.Channel.WriteLookups(Facts.Lookups(w, m.LastSeen, m.Trails, new HashSet<string>(StringComparer.OrdinalIgnoreCase), true));
                Diag.Count("lieutenant:report on the spot");
                Diag.Event("lieutenant", "report on the spot", new { hours = v.Hours, chars = report.Length });
            }
        }

        /// <summary>
        /// 0.31.0: the lieutenant's watches on its realm's newest hour (worker). At the first hour after a load, those kept at the save carry on; then each condition that turns
        /// true and each check-in come due goes to the ruler and the lieutenant (Lieutenant.Alert), and a watch that ends is told in the window and with the ruler's next words.
        /// </summary>
        private static void LieutenantWatches(RealmAgent ag, Snapshot v, Memory m)
        {
            if (Watches.TakePending(ag.Realm, out Newtonsoft.Json.Linq.JArray saved))
            {
                List<string> no = Watches.Import(ag.Watches, saved, v, m.LastSeen, ag.Realm);
                if (ag.Watches.Count > 0 || no.Count > 0) Lieutenant.WatchesCarried(ag.Watches.Select(w => w.Name).ToList(), no);
            }
            Lieutenant.TakeHeldWatches(ag, v, m.LastSeen);   // given before this first hour after a load (Dec 25)
            if (ag.Watches.Count == 0) return;
            List<Trigger> found = Watches.Hour(ag.Watches, v);
            LieutenantWakes.Together(ag.Watches, v.Hours, found);   // regular reports due soon come along (Dec 25)
            if (found.Count == 0) return;
            Lieutenant.Alert(found.Select(t => new KeyValuePair<string, string>(t.Kind, t.Text)).ToList(), Watches.Section(ag.Watches, v));
        }

        /// <summary>One watched realm's report of its newest hour: its view, its poke if anything waits, the lieutenant's hourly report. roundHours: the hour the round began with (0.29.4: the reports' lag counts from it).</summary>
        private static void PublishSeat(string realm, Dictionary<string, double> ms, FileTally files, double roundHours = double.NaN)
        {
            if (!SeatsNewest.TryGetValue(realm, out KeyValuePair<RealmAgent, Snapshot> seat)) return;
            RealmAgent ag = seat.Key;
            Snapshot v = seat.Value;
            if (v == null || v.Watched == null || v.WatchedSees == null || (SeatsReported.TryGetValue(realm, out Snapshot done) && ReferenceEquals(done, v))) return;
            SeatsReported[realm] = v;
            Memory m = Get(v.Watched);
            Timed(ms, "sight", () => Audit.Sight(v));
            List<Trigger> digest = null;
            // an agent that sets its own wakes (0.18): the watches it kept at the save taken up on its first hour, then every watch read on this hour
            if (ag.Config.WakeSelf)
                Timed(ms, "watches", () =>
                {
                    if (Watches.TakePending(ag.Realm, out Newtonsoft.Json.Linq.JArray saved))
                    {
                        List<string> no = Watches.Import(ag.Watches, saved, v, m.LastSeen, ag.Realm);
                        if (ag.Watches.Count > 0 || no.Count > 0)
                            m.Waiting.Add(new Trigger
                            {
                                Hours = v.Hours, Kind = "watch_carried",
                                Text = (ag.Watches.Count > 0 ? "The watches you had at the save carry on: " + string.Join(", ", ag.Watches.Select(w => w.Name)) + "." : "")
                                       + (no.Count > 0 ? (ag.Watches.Count > 0 ? " " : "") + "Not carried on: " + string.Join("; ", no) + "." : "")
                            });
                    }
                    m.Waiting.AddRange(Watches.Hour(ag.Watches, v));
                });
            // 0.31.0 (docs/LIEUTENANT.md "Watches"): the lieutenant's watches, set when the ruler asks it to look out for something, read on this hour as an agent's are;
            // what turns true is shown to the ruler at once and wakes the lieutenant to report it (Lieutenant.Alert)
            if (ag.On && ag.Config.IsLieutenant) Timed(ms, "watches", () => LieutenantWatches(ag, v, m));
            BattleReportDesk.Hour(ag, v.Hours);
            List<Trigger> triggers = ag.Config.WakeRule ? TakeSorted(v, m, ag.Channel, out digest, ag.Config.WakeSelf ? ag : null) : TakeTriggers(v, m);
            if (ag.Config.WakeSelf && triggers.Count > 0) Watches.Woke(ag.Watches, v.Hours);
            View view = null;
            // 0.25.0 (item 37, run 20261125-2341-C2: 3,419 full reports, 739 MB, for the Orcs and Dol Guldur, whose agents were off, against 427 for the live agent): a realm
            // whose agent is off gets no wake report, only its light map record for the dashboard; the news is still sorted, so nothing piles up for a later switch-on
            bool reportIt = ag.On || v.Watched == v.PlayerFaction;
            if ((triggers.Count > 0 && reportIt) || ag.On || Settings.Dashboard) Timed(ms, "view", () => view = Views.Build(v, v.Watched, v.WatchedSees, v.HostileToWatched, m));
            // Dec 7 (KNOWN-FAULTS 25): a poke's look-up pages in steps of their own (a whole poke was one step of 7 to 17 seconds, and every urgent job waited behind it)
            // Jan 1, 2027 (reports.none-for-mine): nor does my own realm while it has a lieutenant: he is woken by nothing of this, so nobody read it (1.25 s each, 103 of 246 s of an evening's reports)
            if (triggers.Count > 0 && ag.Config.IsLieutenant) Timed(ms, "news", () => NewsOfMine(v, triggers, digest));
            else if (triggers.Count > 0 && reportIt) InSteps("the poke of " + realm, PokeSteps(v, v.Watched, v.WatchedSees, v.HostileToWatched, m, view, triggers, ms, files, digest));
            else if (triggers.Count > 0) Diag.Count("wake:not reported, agent off");
            if (ag.Config.WakeRule) ag.Channel.Clock(v.Hours);
            if (view != null && (ag.On || Settings.Dashboard)) RoundViews.Add(new KeyValuePair<Snapshot, View>(v, view));
            // the lieutenant (0.10) serves the player: its report says where the player's own party is, and its look-ups are kept
            // fresh every hour, since it is never poked and answers whenever the player speaks. A realm agent's situation report
            // and council briefing are written when its war room asks, for the council (0.12.0, Briefing).
            if (ag.On && ag.Config.IsLieutenant && view != null)
            {
                Tools.World w = Tools.Runner.WorldFor(v);
                string report = null;
                Timed(ms, "report", () => report = Views.Report(view, null, new ReportExtras { InForce = Tools.Runner.InForce(w), Lookups = true, Ruler = Views.RulerLine(v), GarrisonLines = BannerlordAgents.Garrisons.GarrisonFacts.SectionFor(v.Watched) }));
                Timed(ms, "fog check", () => Audit.CheckReport(view, report, v.WatchedSees, v.InspectedByWatched, "hourly report", Known(v, v.Watched, v.WatchedSees, m, w)));
                // 0.29.4: never over a newer report (the one written before my words, from a newer hour)
                if (!(HourOf(LtReportHours, realm) > v.Hours + 1e-6))
                {
                    Timed(ms, "files", () => ag.Channel.OnHour(v.Hours, report));
                    LtReportHours[realm] = v.Hours;
                }
                // 0.29.4 (CatchUp): the look-ups wait while the clock runs at fast-forward or the reports are behind (they are read only when I speak to the lieutenant,
                // and are written from the newest hour when the clock stops and before my words go to it)
                if (CatchUp.Light(MapPace.Brakes, Watchdog.Speed, Background.PostedHours, double.IsNaN(roundHours) ? v.Hours : Math.Min(roundHours, v.Hours)))
                {
                    RoundWaited.Add("the lieutenant's look-ups");
                    Diag.Count("catch-up:the lieutenant's look-ups waited");
                }
                // Dec 7 (KNOWN-FAULTS 25): the lieutenant's hourly look-ups in steps too, from this hour's copy of the memory
                else InSteps("the lieutenant's look-ups", LookupSteps(ag, realm, w, m, ms, files, v.Hours));
            }
        }

        /// <summary>
        /// The lieutenant's look-up files in steps (Dec 7, KNOWN-FAULTS 25): built a few pages at a time from a copy of its memory, then written. Since 0.29.4 the
        /// hour they are of is kept (CatchUp), and they are never written over look-ups of a newer hour.
        /// </summary>
        private static IEnumerable LookupSteps(RealmAgent ag, string realm, Tools.World w, Memory m, Dictionary<string, double> ms, FileTally files, double hours)
        {
            var pages = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            // module 0.30.0: an enemy's file is its first line and how to ask for the rest (its look_up makes it when asked)
            IEnumerator built = Facts.LookupsSteps(w, new Dictionary<string, ViewParty>(m.LastSeen), new Dictionary<string, ViewTrail>(m.Trails), pages,
                                                   new HashSet<string>(StringComparer.OrdinalIgnoreCase), true).GetEnumerator();
            bool more = true;
            while (more)
            {
                long t0 = Stopwatch.GetTimestamp();
                more = built.MoveNext();
                ms["look-ups"] = (ms.TryGetValue("look-ups", out double before) ? before : 0) + Took(t0);
                if (more) yield return null;
            }
            if (HourOf(LtLookupsHours, realm) > hours + 1e-6)
            {
                Diag.Count("catch-up:older look-ups not written");
                yield break;
            }
            Timed(ms, "look-up files", () => files.Add(ag.Channel.WriteLookups(pages)));
            LtLookupsHours[realm] = hours;
        }

        /// <summary>
        /// A realm agent's situation report (report.txt) and council briefing (council.txt), from its newest hour, written when its
        /// war room asks for them as a council sits (0.12.0: they were rewritten every hour for every agent, and read only then).
        /// Since 0.25.0 (item 12) written in small steps between the helper's other jobs (Writes), and followed by that hour's fresh book, so the review's own request for
        /// the newest hour right after it is answered at once.
        /// </summary>
        public static void Briefing(RealmAgent ag) => Writes.Add("briefing of " + (ag?.Realm ?? "?"), BriefingSteps(ag));

        private static IEnumerable BriefingSteps(RealmAgent ag)
        {
            Snapshot v = ag?.Latest;
            if (v == null || v.Watched == null || v.WatchedSees == null)
            {
                Diag.Event("agent", "briefing not written", new { realm = ag?.Realm, why = "no hour copied yet" });
                yield break;
            }
            long began = Stopwatch.GetTimestamp();
            Memory m = Get(v.Watched);
            Tools.World w = Tools.Runner.WorldFor(v);
            View view = Views.Build(v, v.Watched, v.WatchedSees, v.HostileToWatched, m);
            yield return null;
            var extras = new ReportExtras { InForce = Tools.Runner.InForce(w), Lookups = true };
            if (ag.Config.WakeRule)
            {
                extras.Chances = Views.ChanceLines(view, (own, foe) => MarchHours(w, own, foe));
                // what the wake rule holds goes to the council, as the study walked it: the council hears it, so it no longer calls a fast answer; "now" lines still do
                List<Trigger> held = m.Held.Where(t => t.Lane != WakeRules.Now).ToList();
                if (held.Count > 0)
                {
                    extras.Held = string.Join("\n", held.Take(60).Select(t => "- " + t.Text)) + (held.Count > 60 ? "\n- ... and " + (held.Count - 60) + " more." : "");
                    m.Held.RemoveAll(t => t.Lane != WakeRules.Now);
                    m.Recent.AddRange(held);
                    Files.Append(Path.Combine(Dir, "wake_" + v.Watched + ".jsonl"), Json.Line(new { Type = "council", Realm = v.Watched, Run = v.Run, Arm = v.Arm, Hours = v.Hours, Lines = held.Count }));
                }
            }
            yield return null;
            string report = Views.Report(view, null, extras);
            yield return null;
            List<string> known = Known(v, v.Watched, v.WatchedSees, m, w).ToList();
            Audit.CheckReport(view, report, v.WatchedSees, v.InspectedByWatched, "council's situation report", known);
            yield return null;
            ag.Channel.OnHour(v.Hours, report);
            yield return null;
            // a self-waking agent's review (0.18) sees its watches with the realm
            // 0.20.4: the review is where plans are made, so it opens with the realm's own order delay too
            ag.Channel.Lag(out double usualLag, out double lateLag);
            // 0.25.0 (item 11): the review's own delay first, counted from this briefing's hour, then the wake answers'
            ag.Channel.ReviewLag(out double reviewUsual, out double reviewLate);
            ag.Channel.BriefingWritten(v.Hours);
            string briefing = Facts.Council(w);
            int head = briefing.IndexOf('\n');
            string delay = "\r\nYOUR ORDER DELAY\r\n- " + Views.LagLine(usualLag, lateLag, reviewUsual, reviewLate, reviewFirst: true, wakeMeasured: ag.Channel.LagMeasured, reviewMeasured: ag.Channel.ReviewLagMeasured) + " A review's delay counts from the hour of its briefing (" + Text.When(v.Hours) + ").\r\n";
            briefing = head < 0 ? briefing + delay : briefing.Substring(0, head + 1) + delay + briefing.Substring(head + 1);
            ag.Channel.WriteCouncil(briefing + (ag.Config.WakeSelf ? "\r\n\r\n" + Watches.Section(ag.Watches, v) + "\r\n" : ""));
            yield return null;
            if (ag.Config.Theatre)
            {
                // a news wake no longer writes the look-up files (its question book replaces them, 0.14), but a council, which keeps the whole
                // picture as before, still reads them: written for it, from its own hour
                var lookups = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                // module 0.30.0: an enemy's file is its first line and how to ask for the rest (look_up makes it when asked)
                foreach (object step in Facts.LookupsSteps(w, m.LastSeen, m.Trails, lookups, new HashSet<string>(StringComparer.OrdinalIgnoreCase), true)) yield return step;
                yield return null;
                try { if (lookups != null) ag.Channel.WriteLookups(lookups); }
                catch (Exception e) { Diag.Error("the council's look-up files", e); }
                yield return null;
            }
            double took = Took(began);
            Diag.Sample("helper:briefing ms", took);
            Diag.Event("agent", "briefing written", new { realm = ag.Realm, hours = v.Hours, date = Text.When(v.Hours), wall_ms = Math.Round(took, 1) });
            // 0.25.0 (item 12): that hour's fresh book, from the same view
            foreach (object step in BookSteps(ag, null, v, view)) yield return step;
        }

        /// <summary>
        /// The realm's question book and the view file of its way-finding questions, from its newest hour, on the war room's asking before a question of the agent's (0.18.1):
        /// whatever the agent asks, whenever it asks, is answered from the newest hour the game has copied, not from the hour of its wake. The book is built as a wake's is
        /// (every lord, holding and enemy, the lists by kind and region, the orders in force), fog-checked, and written as book\now.json; then the stamp book\now.txt names the
        /// request answered. Since 0.25.0 (item 12) written in small steps (Writes); a book of the hour before or this one (a briefing writes one) is used again with only the
        /// stamp written, and a request the war room has withdrawn (book-request-ID.withdrawn beside it, contract (c)) is skipped and the mark taken away.
        /// </summary>
        public static void FreshBook(RealmAgent ag, string request) => Writes.Add("fresh book of " + (ag?.Realm ?? "?"), BookSteps(ag, request, null, null), first: true);   // Dec 7 (KNOWN-FAULTS 22): ahead of any briefing

        /// <summary>
        /// Module 0.30.0 (Dec 14): one enemy's whole page on the war room's asking (page-request in the orders folder: an agent looked up a page its book or its look-up files
        /// hold as a first line), made from the newest hour copied, fog-checked as the book is, and written for the war room (Channel.WritePage). In the writes lane, ahead of
        /// any book: a page takes milliseconds where a whole book's pages took seconds.
        /// </summary>
        public static void PageOnRequest(RealmAgent ag, string request, string key) => Writes.Add("page of " + (ag?.Realm ?? "?"), PageSteps(ag, request, key), first: true);

        // the view and the ids known of the hour the last page asked for was made from, by realm: one view an hour for the fog check of the pages asked in it
        private static readonly Dictionary<string, KeyValuePair<Snapshot, KeyValuePair<View, List<string>>>> PageViews = new Dictionary<string, KeyValuePair<Snapshot, KeyValuePair<View, List<string>>>>();

        private static IEnumerable PageSteps(RealmAgent ag, string request, string key)
        {
            Snapshot v = ag?.Latest;
            if (v == null || v.Watched == null || v.WatchedSees == null)
            {
                ag?.Channel.WritePage(request, null, "no hour of your realm has been copied yet");
                yield break;
            }
            long began = Stopwatch.GetTimestamp();
            Memory m = Get(v.Watched);
            Tools.World w = Tools.Runner.WorldFor(v);
            string page = Facts.EnemyPageFor(w, key, new Dictionary<string, ViewParty>(m.LastSeen), new Dictionary<string, ViewTrail>(m.Trails));
            double pageMs = Took(began);
            if (page == null)
            {
                ag.Channel.WritePage(request, null, "your realm knows no enemy lord or army " + key + " now (one unseen for three days is forgotten, and one destroyed is gone)");
                Diag.Count("pages:not known");
                Diag.Event("agent", "page asked, none", new { realm = ag.Realm, key, hours = v.Hours });
                yield break;
            }
            yield return null;
            if (!PageViews.TryGetValue(v.Watched, out KeyValuePair<Snapshot, KeyValuePair<View, List<string>>> kept) || !ReferenceEquals(kept.Key, v))
            {
                View view = Views.Build(v, v.Watched, v.WatchedSees, v.HostileToWatched, m);
                kept = new KeyValuePair<Snapshot, KeyValuePair<View, List<string>>>(v, new KeyValuePair<View, List<string>>(view, Known(v, v.Watched, v.WatchedSees, m, w).ToList()));
                PageViews[v.Watched] = kept;
                yield return null;
            }
            Audit.CheckReport(kept.Value.Key, page, v.WatchedSees, v.InspectedByWatched, "page " + key + " on the war room's asking", kept.Value.Value);
            ag.Channel.Shows(page);
            ag.Channel.WritePage(request, page, null);
            double took = Took(began);
            Diag.Count("pages:made on asking");
            Diag.Sample("helper:page ms", took);
            Diag.Event("agent", "page made on asking", new { realm = ag.Realm, key, hours = v.Hours, page_ms = Math.Round(pageMs, 1), wall_ms = Math.Round(took, 1), chars = page.Length });
        }

        /// <summary>A book built within this many in-game hours of the newest is used again for a new request (0.25.0, item 12).</summary>
        public const double BookFreshHours = 1;

        private static IEnumerable BookSteps(RealmAgent ag, string request, Snapshot v0, View view0)
        {
            Snapshot v = v0 ?? ag?.Latest;
            if (v == null || v.Watched == null || v.WatchedSees == null)
            {
                if (request != null) ag?.Channel.BookStamp(request, double.NaN, "no hour of your realm has been copied yet");
                yield break;
            }
            if (request != null && ag.Channel.Withdrawn(request)) { Diag.Count("writes:withdrawn, skipped"); yield break; }
            double fresh = ag.FreshBookHours;
            if (!double.IsNaN(fresh) && v.Hours >= fresh - 1e-6 && v.Hours - fresh <= (v0 != null ? 1e-6 : BookFreshHours + 1e-6))
            {
                if (request != null) ag.Channel.BookStamp(request, fresh, null);
                yield break;
            }
            // Dec 7 (KNOWN-FAULTS 22): the war room told this very book is under way (book\started.txt names its request), so it keeps waiting for it instead of giving up at 8 s
            if (request != null) BookStarted(ag, request, v.Hours);
            // and between the steps: a request withdrawn after all is dropped at once (61 of a run's 97 withdrawn books were built whole, a median 5 s each, and thrown away); a book
            // of this hour or newer written meanwhile by the other job (a briefing's, or a request's that went ahead of it) answers it, and this one is not built
            bool Stop()
            {
                if (request != null && ag.Channel.Withdrawn(request)) { Diag.Count("writes:withdrawn, skipped"); return true; }
                double done = ag.FreshBookHours;
                if (double.IsNaN(done) || done < v.Hours - 1e-6) return false;
                if (request != null) ag.Channel.BookStamp(request, done, null);
                Diag.Count("writes:fresh book answered by another");
                return true;
            }
            long began = Stopwatch.GetTimestamp();
            Memory m = Get(v.Watched);
            Tools.World w = Tools.Runner.WorldFor(v);
            View view = view0;
            if (view == null)
            {
                view = Views.Build(v, v.Watched, v.WatchedSees, v.HostileToWatched, m);
                yield return null;
                if (Stop()) yield break;
            }
            var extras = new ReportExtras { InForce = Tools.Runner.InForce(w), Lookups = false, Chances = Views.ChanceLines(view, (own, foe) => MarchHours(w, own, foe)) };
            yield return null;
            if (Stop()) yield break;
            List<Views.Area> areas = Views.Areas(view);
            yield return null;
            if (Stop()) yield break;
            var pages = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var onRequest = new HashSet<string>(StringComparer.OrdinalIgnoreCase);   // module 0.30.0: enemy pages as first lines, the rest on asking
            foreach (object step in Facts.LookupsSteps(w, m.LastSeen, m.Trails, pages, onRequest))
            {
                yield return step;
                if (Stop()) yield break;
            }
            yield return null;
            if (Stop()) yield break;
            foreach (KeyValuePair<string, string> kv in Facts.EnemyHoldings(w, view)) pages[kv.Key] = kv.Value;
            pages.Remove("README");
            yield return null;
            if (Stop()) yield break;
            string book = Json.Line(Views.Book(view, extras, -1, areas, pages, onRequest));
            yield return null;
            if (Stop()) yield break;
            string bookText = Views.BookText(view, extras, areas, pages);
            yield return null;
            if (Stop()) yield break;
            Audit.CheckReport(view, bookText, v.WatchedSees, v.InspectedByWatched, "question book on the war room's asking", Known(v, v.Watched, v.WatchedSees, m, w).ToList());
            yield return null;
            if (Stop()) yield break;
            ag.Channel.WriteBook("now", book);
            yield return null;
            ag.Channel.Shows(bookText);
            yield return null;
            LiveMap.WriteView(v, view, v.Watched);
            ag.FreshBookHours = v.Hours;
            double took = Took(began);
            Diag.Sample("helper:fresh book ms", took);
            Diag.Event("agent", "fresh book written", new { realm = ag.Realm, hours = v.Hours, date = Text.When(v.Hours), wall_ms = Math.Round(took, 1), chars = book.Length, for_briefing = v0 != null });
            if (request != null) ag.Channel.BookStamp(request, v.Hours, null);
        }

        /// <summary>
        /// The mark that a fresh book of this request is under way (Dec 7, KNOWN-FAULTS 22): book\started.txt, the request's name and the hour, beside the stamp (book\now.txt) the war
        /// room waits for; the war room keeps waiting for a book its game has started. Overwritten by the next request; written only when the channel is on.
        /// </summary>
        private static void BookStarted(RealmAgent ag, string request, double hours)
        {
            if (ag?.Channel == null || !ag.Channel.On) return;
            try { Files.Overwrite(Path.Combine(ag.Channel.Dir, "book", "started.txt"), request + "\n" + hours.ToString("R", Text.Inv) + "\n"); }
            catch (Exception e) { Diag.Swallowed("marking a fresh book as started", e); }
        }

        private static void Guarded(string what, Action a)
        {
            try { a(); }
            catch (Exception e) { Diag.Error(what, e); }
        }

        /// <summary>
        /// A long piece of a report round in steps of its own (Dec 7, KNOWN-FAULTS 25): the first now, in the step running, each next one at the front of the round's queue,
        /// so it finishes before the round's other steps and an urgent job waits for one step at most.
        /// </summary>
        private static void InSteps(string what, IEnumerable steps)
        {
            IEnumerator e = steps.GetEnumerator();
            Action step = null;
            step = () =>
            {
                bool more;
                try { more = e.MoveNext(); }
                catch (Exception x) { more = false; Diag.Error(what, x); }
                if (!more) return;
                Action[] rest = Steps.ToArray();
                Steps.Clear();
                Steps.Enqueue(step);
                foreach (Action r in rest) Steps.Enqueue(r);
            };
            step();
        }

        /// <summary>
        /// Memory handed out by each part, MB, summed over the launch: kept only when the domain's monitoring is on, which only the speed test turns on
        /// (0.22.1: the helper's hour turned out to hand out about 460 MB; the game never turns it on).
        /// </summary>
        public static readonly Dictionary<string, double> PartMb = new Dictionary<string, double>();

        private static void Timed(Dictionary<string, double> ms, string part, Action a)
        {
            long t = Stopwatch.GetTimestamp();
            bool count = AppDomain.MonitoringIsEnabled;
            long a0 = count ? AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize : 0;
            try { a(); }
            finally
            {
                ms[part] = (ms.TryGetValue(part, out double before) ? before : 0) + Took(t);
                if (count) lock (PartMb) PartMb[part] = (PartMb.TryGetValue(part, out double mb) ? mb : 0) + (AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize - a0) / 1048576.0;
            }
        }

        private static double Took(long since) => (Stopwatch.GetTimestamp() - since) * 1000.0 / Stopwatch.Frequency;

        private static Dictionary<string, double> Round(Dictionary<string, double> ms) => ms.ToDictionary(kv => kv.Key, kv => Math.Round(kv.Value, 1));

        /// <summary>Files a round wrote, and those left alone because nothing in them changed.</summary>
        internal sealed class FileTally
        {
            public int Written, Unchanged;
            public void Add(Channel.LookupCount c) { if (c == null) return; Written += c.Written; Unchanged += c.Unchanged; }
        }

        /// <summary>The dashboard's frame of this hour (LiveMap): each watched realm's view, the player's, and each agent's view file for the "ask the way" tool.</summary>
        private static void DashboardHour(Snapshot s, List<KeyValuePair<Snapshot, View>> views)
        {
            var realms = new Dictionary<string, RealmFrame>();
            foreach (KeyValuePair<Snapshot, View> kv in views)
            {
                Snapshot v = kv.Key;
                // a realm of the player's with an agent of its own (the lieutenant) is still the player's frame
                realms[v.Watched] = LiveMap.Realm(v, v.Watched, kv.Value, v.WatchedSees, v.HostileToWatched, Get(v.Watched), (Agents.Of(v.Watched) ?? Agents.For(null)).On, v.Watched == s.PlayerFaction);
            }
            if (s.PlayerFaction != null && !realms.ContainsKey(s.PlayerFaction))
            {
                Dictionary<string, Sighting> mine = PlayerSees(s);
                View pv = Views.Build(s, s.PlayerFaction, mine, s.HostileToPlayer, Get(s.PlayerFaction));
                realms[s.PlayerFaction] = LiveMap.Realm(s, s.PlayerFaction, pv, mine, s.HostileToPlayer, Get(s.PlayerFaction), false, true);
            }
            LiveMap.Write(s, realms);
            foreach (KeyValuePair<Snapshot, View> kv in views) LiveMap.WriteView(kv.Key, kv.Value, kv.Key.Watched);
        }

        /// <summary>Notices for realms no longer followed (the watched realm changed): dropped, and said so.</summary>
        private static void DropOrphanNotices(Snapshot s)
        {
            // an agent's realm's notices are its agent's; what is here belongs to the player's realm or to realms no longer followed
            foreach (KeyValuePair<string, Memory> kv in Mem)
            {
                if (kv.Key == s.PlayerFaction || kv.Value.Pending.Count == 0) continue;
                Diag.Event("notice", "dropped", new { faction = kv.Key, ids = kv.Value.Pending.Select(n => n.Id).ToList(), why = "the realm is no longer followed" });
                Diag.Count("notice:dropped", kv.Value.Pending.Count);
                kv.Value.Pending.Clear();
            }
        }

        /// <summary>The game's own flags for what the player's party sees, as sightings.</summary>
        private static Dictionary<string, Sighting> PlayerSees(Snapshot s)
        {
            var sees = new Dictionary<string, Sighting>();
            s.PartyById.TryGetValue(s.PlayerParty ?? "", out PartyRow me);
            foreach (PartyRow r in s.Parties)
            {
                if (!r.SeenByPlayer) continue;
                float d = me != null ? Views.Dist(me.X, me.Y, r.X, r.Y) : 0f;
                sees[r.Id] = new Sighting { Party = r.Id, By = "you", Distance = Text.R1(d) };
            }
            return sees;
        }

        /// <summary>
        /// A realm's hourly look (urgent lane, every hour, 0.12.0): who is in view and close enough to poke for, what it saw for the
        /// last-seen list and the trails. What it finds waits in Memory.Waiting for the realm's next report (TakeTriggers). The
        /// player's own realm (isPlayer) is only recorded, at once.
        /// </summary>
        private static void Observe(Snapshot s, string fid, Dictionary<string, Sighting> sees, HashSet<string> hostile, bool isPlayer)
        {
            Memory m = Get(fid);
            var triggers = new List<Trigger>();
            List<SettlementRow> own = s.Settlements.Where(h => h.Faction == fid).ToList();
            var ownIds = new HashSet<string>(own.Select(h => h.Id));
            bool first = double.IsNaN(m.Started);
            if (first)
            {
                m.Started = s.Hours;
                // what became of the orders in force at the save, when it was loaded from one (0.13.5, CarryOn)
                // 0.25.0 (item 14): and whether the agent's last answer reached the game, its leftovers looked at first
                Channel loadCh = Agents.Of(fid)?.Channel;
                loadCh?.CheckLeftovers();
                triggers.Add(new Trigger { Hours = s.Hours, Kind = "first_look", Text = "First look since the campaign was loaded." + CarryOn.NoteFor(fid) + (loadCh?.LoadAnswerNote() ?? "") });
                CarryOn.LeftTold(fid);
            }

            var close = new HashSet<string>();
            foreach (KeyValuePair<string, Sighting> kv in sees)
            {
                if (!s.PartyById.TryGetValue(kv.Key, out PartyRow r)) continue;
                if (r.Kind != "lord" || r.Attached || !hostile.Contains(r.Faction ?? "")) continue;
                if (r.ArmyMen == 0 && r.Men < SmallestLordParty) continue;
                ViewParty vp = Views.Party(s, r, kv.Value, "enemy", own, fid);
                if (!Close(s, fid, r, vp, own, ownIds))
                {
                    // logged where the old rule would have poked: newly in view, after 12 hours out of sight
                    bool wasNew = !m.SeenLastHour.Contains(r.Id)
                                  && !(m.LastSeen.TryGetValue(r.Id, out ViewParty lastView) && s.Hours - lastView.SeenHours < OutOfSightHours);
                    if (!first && !isPlayer && wasNew)
                    {
                        Diag.Count("sighting:far off");
                        Diag.Event("sighting", "far off", new { party = r.Id, name = vp.Name, distance = vp.HoldingDistance, from = vp.NearestHolding, doing = vp.Doing });
                    }
                    continue;
                }
                close.Add(r.Id);
                if (first || (m.LastClose.TryGetValue(r.Id, out double last) && s.Hours - last < OutOfSightHours)) continue;
                int men = r.ArmyMen > 0 ? r.ArmyMen : r.Men;
                string where = vp.NearestHolding != null ? Roads.Both(vp.HoldingDistance, vp.HoldingRoad) + " from " + vp.NearestHolding : "near " + (vp.Near ?? "nowhere known");
                var sighting = new Trigger
                {
                    Hours = s.Hours, Kind = "enemy_in_view", Party = r.Id,
                    Text = "Enemy " + (r.ArmyMen > 0 ? "army" : "lord") + " in view: " + vp.Name + " (" + vp.FactionName + "), "
                           + Text.N(men) + " men, strength " + Text.N((int)Math.Round(vp.Strength)) + ", " + where + "; " + vp.Doing + "; seen by " + kv.Value.By + ".",
                    Facts = new LineFacts { Strength = Math.Round(vp.Strength), Men = men, Army = r.ArmyMen > 0, Doing = WakeRules.DoingOf(vp.Doing), Realm = r.Faction, Near = vp.NearestHolding, OwnNear = OwnStrengthNear(s, fid, r.X, r.Y) }
                };
                triggers.Add(sighting);
                if (!isPlayer) Sighted(m, s, r, vp);
                // an enemy army coming into view is history; a lord passing by is not
                if (!isPlayer && r.ArmyMen > 0) Chronicle.For(fid).Line(s.Hours, "sighting", sighting.Text, party: r.Id);
            }
            foreach (string id in close) m.LastClose[id] = s.Hours;
            foreach (string id in m.LastClose.Where(x => s.Hours - x.Value > ForgetHours).Select(x => x.Key).ToList()) m.LastClose.Remove(id);
            if (!first) triggers.AddRange(LowFood(s, m, sees, hostile, own));
            // module 0.27.7: strong lords staying in the heartland (a realm an agent serves; the player's own realm has no such call)
            if (!isPlayer) triggers.AddRange(Heartland.Look(s, fid, m));
            // Dec 7: lords left with no order wake a self-waking agent (KNOWN-FAULTS 17); the realm's measured order delay kept for its votes, which the game's thread reads (49)
            if (!isPlayer)
            {
                triggers.AddRange(FreeLords.Look(s, fid, first));
                VoteTiming.NoteLag(fid, Agents.Of(fid)?.Channel);
            }

            m.SeenLastHour = new HashSet<string>(sees.Keys);
            foreach (KeyValuePair<string, Sighting> kv in sees)
            {
                if (!s.PartyById.TryGetValue(kv.Key, out PartyRow r) || r.Attached || r.Faction == fid) continue;
                if (r.Kind != "lord" && r.Kind != "bandit") continue;
                m.LastSeen[r.Id] = Views.Party(s, r, kv.Value, hostile.Contains(r.Faction ?? "") ? "enemy" : "neutral", null, fid);
            }
            foreach (string id in m.LastSeen.Where(x => s.Hours - x.Value.SeenHours > ForgetHours).Select(x => x.Key).ToList())
            {
                Forget(m, id, s.Hours);
                m.LastSeen.Remove(id);
            }
            foreach (string id in m.Forgotten.Where(x => s.Hours - x.Value.Key > ForgottenKeepHours).Select(x => x.Key).ToList()) m.Forgotten.Remove(id);
            NoteHideouts(m, s);
            if (!isPlayer) Trails(m, s, sees, hostile, own);
            if (!isPlayer)
            {
                m.Waiting.AddRange(triggers);
                return;
            }

            // the player's own realm: no report to write, so its record is kept now
            List<Trigger> mine = TakeTriggers(s, m, triggers);
            if (mine.Count == 0) return;
            PokesPlayer++;
            Files.Append(Path.Combine(Dir, "record", "pokes_you.jsonl"),
                Json.Line(new { Type = "poke", Faction = fid, Hours = s.Hours, Date = s.Date, Triggers = mine, Seat = false }));
        }

        /// <summary>The realm's lords' and armies' strength within WakeRules.Reach of a point (0.15: the wake rule's own_near).</summary>
        private static double OwnStrengthNear(Snapshot s, string fid, float x, float y)
        {
            double sum = 0;
            foreach (PartyRow p in s.Parties)
                if (p.Kind == "lord" && p.Faction == fid && !p.Attached && Math.Sqrt((p.X - x) * (p.X - x) + (p.Y - y) * (p.Y - y)) <= WakeRules.Reach)
                    sum += p.ArmyStrength > 0 ? p.ArmyStrength : p.Strength;
            return sum;
        }

        /// <summary>The hunger warnings of this hour (LowFoodDays): one line per own castle or town short of food with an enemy in view near it.</summary>
        internal static List<Trigger> LowFood(Snapshot s, Memory m, Dictionary<string, Sighting> sees, HashSet<string> hostile, List<SettlementRow> own)
        {
            var found = new List<Trigger>();
            foreach (SettlementRow h in own)
            {
                if (h.Food < 0 || h.FoodPerDay <= 0 || h.BesiegedBy != null) continue;
                // stores too full to take another day's food (0.13.21: Caras Galadhon, 800 of 800, eating 284 a day, was warned): nothing to bring
                if (h.FoodCap - h.Food < h.FoodPerDay) continue;
                // with the food its own lords inside carry, which a siege draws on once its store runs out (0.19.5)
                SiegeFoodRules.OwnLordsInside(s, s.Watched, h.Id, out float lordsFood, out float lordsEat);
                double days = SiegeFoodRules.Days(h.Food, h.FoodPerDay, lordsFood, lordsEat);
                if (days >= LowFoodDays)
                {
                    m.HungerTold.Remove(h.Id);
                    continue;
                }
                if (m.HungerTold.TryGetValue(h.Id, out KeyValuePair<double, double> told) && s.Hours - told.Key < LowFoodEvery && days > told.Value - 1) continue;
                // the enemy lords and armies in view near it, nearest first
                var near = new List<KeyValuePair<double, PartyRow>>();
                foreach (string id in sees.Keys)
                {
                    if (!s.PartyById.TryGetValue(id, out PartyRow r) || r.Kind != "lord" || r.Attached || !hostile.Contains(r.Faction ?? "")) continue;
                    double d = Math.Sqrt((r.X - h.X) * (r.X - h.X) + (r.Y - h.Y) * (r.Y - h.Y));
                    if (d <= LowFoodNear) near.Add(new KeyValuePair<double, PartyRow>(d, r));
                }
                if (near.Count == 0) continue;
                near.Sort((a, b) => a.Key.CompareTo(b.Key));
                PartyRow first = near[0].Value;
                double strength = near.Sum(x => x.Value.ArmyStrength > 0 ? x.Value.ArmyStrength : x.Value.Strength);
                m.HungerTold[h.Id] = new KeyValuePair<double, double>(s.Hours, days);
                Diag.Count("notice:hunger warnings");
                found.Add(new Trigger
                {
                    Hours = s.Hours, Kind = "low_food", Place = h.Id, Party = first.Id,
                    Text = "Hunger at " + h.Name + ": its food would last only " + Text.N((int)Math.Floor(days)) + (Math.Floor(days) == 1 ? " day" : " days") + " of siege ("
                           + Text.N((int)Math.Floor(h.Food)) + " of " + Text.N((int)h.FoodCap) + ", it eats " + Text.N((int)Math.Ceiling(h.FoodPerDay)) + " a day), and enemies are near: "
                           + (first.Name ?? first.Id) + (first.ArmyMen > 0 ? "'s army" : "") + ", " + Text.D((float)near[0].Key) + " away"
                           + (near.Count > 1 ? ", and " + (near.Count - 1) + " more" : "") + ", strength " + Text.N((int)Math.Round(strength)) + " in all. The supply order brings it food."
                });
            }
            return found;
        }

        /// <summary>
        /// Everything a realm's next poke is about (0.12.0): what its hourly looks found since its last report (folded hours
        /// included), its ruler's notices, or a quiet day; none when there is nothing. The memory notes the poke.
        /// </summary>
        private static List<Trigger> TakeTriggers(Snapshot s, Memory m, List<Trigger> found = null)
        {
            var triggers = found ?? new List<Trigger>();
            if (found == null)
            {
                triggers.AddRange(m.Waiting);
                m.Waiting.Clear();
            }
            foreach (Notice n in m.Pending) triggers.Add(LineOf(n));
            m.Pending.Clear();

            if (triggers.Count == 0)
            {
                double since = double.IsNaN(m.LastPoke) ? m.Started : m.LastPoke;
                if (s.Hours - since >= 24)
                    triggers.Add(new Trigger { Hours = s.Hours, Kind = "quiet_day", Text = "A full day has passed with nothing new." });
            }
            if (triggers.Count == 0)
            {
                m.PokedHoursRunning = 0;
                return triggers;
            }

            m.LastPoke = s.Hours;
            m.Pokes++;
            m.Recent.AddRange(triggers);
            m.Recent.RemoveAll(t => s.Hours - t.Hours > 24);
            return triggers;
        }

        private static Trigger LineOf(Notice n) => new Trigger
        {
            Hours = n.Hours, Kind = n.Kind, Text = n.Text, Party = n.Party, Place = n.Place, Notice = n.Id, Facts = n.Urgent ? new LineFacts { Urgent = true } : null, News = n.News, Reason = n.Reason
        };

        /// <summary>A poke the war room has not answered holds back the next for at most this many in-game hours (a call that failed never answers).</summary>
        private const double HoldForAnswerHours = 12;

        /// <summary>
        /// The wake rule (0.15, docs/reports/2026-11-06-news-wake-study.md): the news of this hour is sorted into lanes and held. A wake comes when a line of the "now" lane
        /// is in, or a line of the "wait" lane has waited its hours, or a full day has passed; every line of both lanes then goes as the wake's news, and the digest lane rides along
        /// (digest). No wake while the last poke is unanswered, so the report it reads is fresh, as the study walked it: one call at a time. A first look reads everything.
        /// </summary>
        private static List<Trigger> TakeSorted(Snapshot s, Memory m, Channel ch, out List<Trigger> digest, RealmAgent self = null)
        {
            digest = null;
            var fresh = new List<Trigger>(m.Waiting);
            m.Waiting.Clear();
            foreach (Notice n in m.Pending) fresh.Add(LineOf(n));
            m.Pending.Clear();
            string book = Path.Combine(Dir, "wake_" + s.Watched + ".jsonl");
            // an agent that sets its own wakes (0.18): only the locked rules, its watches and the lords they follow wake it
            HashSet<string> followed = self != null ? Watches.Followed(self.Watches) : null;
            foreach (Trigger t in fresh)
            {
                WakeRules.Sort(t);
                if (self != null) WakeRules.SortSelf(t, followed, s.Watched);
                m.Held.Add(t);
                Diag.Count("wake:" + t.Lane);
                Files.Append(book, Json.Line(new { Type = "line", Realm = s.Watched, Run = s.Run, Arm = s.Arm, t.Hours, At = s.Hours, t.Kind, t.Sub, t.Lane, t.Rule, t.Text, t.Party, t.Place, t.Facts, t.Notice }));
            }
            bool first = m.Held.Any(t => t.Kind == "first_look");
            string why = first ? "first look" : m.Held.Any(t => t.Lane == WakeRules.Now) ? "news that wakes at once"
                       : m.Held.Any(t => t.Lane == WakeRules.Wait && s.Hours - t.Hours >= WakeRules.WaitHours - 1e-6) ? "news that waited its hours" : null;
            if (why == null)
            {
                double since = double.IsNaN(m.LastPoke) ? m.Started : m.LastPoke;
                if (s.Hours - since < 24)
                {
                    m.PokedHoursRunning = 0;
                    return new List<Trigger>();
                }
                why = "a quiet day";
                m.Held.Add(new Trigger
                {
                    Hours = s.Hours, Kind = "quiet_day", Sub = "quiet_day", Lane = WakeRules.Now,
                    Text = m.Held.Count == 0 ? "A full day has passed with nothing new." : "A full day has passed with nothing that called for you."
                });
            }
            if (!first && ch.AwaitingAnswer && s.Hours - m.LastPoke < HoldForAnswerHours)
            {
                Diag.Count("wake:held for an answer");
                return new List<Trigger>();
            }
            List<Trigger> wake = first ? m.Held.ToList() : m.Held.Where(t => t.Lane != WakeRules.Digest).ToList();
            digest = first ? new List<Trigger>() : m.Held.Where(t => t.Lane == WakeRules.Digest).ToList();
            m.Held.Clear();
            Diag.Count("wake:wakes");
            Files.Append(book, Json.Line(new { Type = "wake", Realm = s.Watched, Run = s.Run, Arm = s.Arm, Hours = s.Hours, Why = why, Lines = wake.Count, Digest = digest.Count, Waited = wake.Count > 0 ? Math.Round(s.Hours - wake.Min(t => t.Hours), 2) : 0 }));
            m.LastPoke = s.Hours;
            m.Pokes++;
            m.Recent.AddRange(wake);
            m.Recent.AddRange(digest);
            m.Recent.RemoveAll(t => s.Hours - t.Hours > 24);
            return wake;
        }

        /// <summary>
        /// What is left of a wake for the realm I play while it has a lieutenant (reports.none-for-mine): its number, when it came and what it was about go into the records as before, and the
        /// lieutenant hears of the orders in it. No report, no look-ups, no check: what he reads is brought up to date before he is asked (LieutenantPapersNow). Reporting lane.
        /// </summary>
        private static void NewsOfMine(Snapshot s, List<Trigger> triggers, List<Trigger> digest)
        {
            string fid = s.Watched, name = Views.FactionName(s, fid);
            if (fid == s.PlayerFaction)
            {
                PokesPlayer++;
                Files.Append(Path.Combine(Dir, "record", "pokes_you.jsonl"), Json.Line(new { Type = "poke", Faction = fid, Hours = s.Hours, Date = s.Date, Triggers = triggers, Seat = true }));
            }
            PokesWatched++;
            Diag.Count("pokes of:" + fid);
            string record = Path.Combine(Dir, "pokes_" + fid + ".jsonl");
            int number = AgentChannel.For(fid).NextNumber(record);
            Files.Append(record, Json.Line(new { Type = "poke", Number = number, Faction = fid, FactionName = name, Hours = s.Hours, Date = s.Date, Run = s.Run, Arm = s.Arm, Load = s.LoadId, Triggers = triggers, Digest = digest }));
            Episodes.Poke(fid, number, s.Hours, triggers, null, false);
            Lieutenant.Heard(triggers);
            Diag.Count("pokes");
            foreach (string kind in triggers.Select(t => t.Kind).Distinct()) Diag.Count("poke:" + kind);
            Diag.Event("poke", "#" + number, new
            {
                number, faction = fid, triggers = triggers.Select(t => t.Kind).ToList(), digest = digest?.Count ?? 0, notices = triggers.Where(t => t.Notice.HasValue).Select(t => t.Notice.Value).ToList(),
                written_ms_after_the_hour = Math.Round(s.Wall > 0 ? (DateTime.UtcNow.Ticks - s.Wall) / 10000.0 : -1, 1), to_agent = false, sent = false, report = false
            });
            string line = Text.When(s.Hours) + ": " + name + " poked (#" + number + "), no report. " + triggers[0].Text + (triggers.Count > 1 ? " (and " + (triggers.Count - 1) + " more)" : "");
            Log.Line("poke: " + line);
            RecentPokes.Add(line);
            if (RecentPokes.Count > 50) RecentPokes.RemoveAt(0);
        }

        /// <summary>
        /// A watched realm's poke (reporting lane): its report, fog-checked, its look-ups, and the files the agent reads. digest: the news that did not call it, riding this poke (0.15).
        /// Since Dec 7 (KNOWN-FAULTS 25) in steps (InSteps): the report in the first, the look-up pages a few at a time (Facts.PagesAStep), as the fresh book builds them, then the
        /// rest; the pages are built from a copy of the realm's memory taken at the poke, and fog-checked against the same copy (KNOWN-FAULTS 26).
        /// </summary>
        private static IEnumerable PokeSteps(Snapshot s, string fid, Dictionary<string, Sighting> sees, HashSet<string> hostile, Memory m, View v, List<Trigger> triggers,
                                             Dictionary<string, double> ms, FileTally files, List<Trigger> digest = null)
        {
            // the record of the player's own play keeps its pokes when the player's realm has an agent of its own (its lieutenant's: NewsOfMine),
            // which then takes the place of the player's pass above (Oct 22)
            if (fid == s.PlayerFaction)
            {
                PokesPlayer++;
                Files.Append(Path.Combine(Dir, "record", "pokes_you.jsonl"),
                    Json.Line(new { Type = "poke", Faction = fid, Hours = s.Hours, Date = s.Date, Triggers = triggers, Seat = true }));
            }

            PokesWatched++;
            // 0.25.0 (item 37): counted by realm too, so a session's summary says which realm got how many
            Diag.Count("pokes of:" + fid);
            Channel ch = AgentChannel.For(fid);
            int number = ch.NextNumber(Path.Combine(Dir, "pokes_" + fid + ".jsonl"));
            if (digest != null && digest.Count > 0) ch.Digest(number, digest.Select(t => t.Text).ToList());
            Tools.World w = Tools.Runner.WorldFor(s);
            // a news wake's report (0.14, docs/PLAN-news.md): the whole report as before, or the news and what bears on it ("theatre"), or the
            // whole report sent and the theatre's written beside it ("shadow"); the lieutenant is never poked
            string newsMode = ch.On && !ch.IsLieutenant ? ch.NewsMode : "full";
            bool theatreMode = newsMode == "theatre";
            ReportExtras extras = null;
            Timed(ms, "facts", () => extras = new ReportExtras
            {
                Since = ch.On ? ch.SinceLastAnswer(number, v) : null, LastAnswered = ch.LastAnswered,
                InForce = Tools.Runner.InForce(w), Facts = Facts.ForPoke(w, triggers), Lookups = ch.On && !theatreMode,
                Chances = ch.On && !ch.IsLieutenant ? Views.ChanceLines(v, (own, foe) => MarchHours(w, own, foe)) : null
            });
            List<string> known = Known(s, fid, sees, m, w, digest != null ? triggers.Concat(digest).ToList() : triggers).ToList();
            string report = null;
            Timed(ms, "report", () => report = Views.Report(v, triggers, extras));
            Timed(ms, "fog check", () => Audit.CheckReport(v, report, sees, s.InspectedByWatched, "report of poke #" + number, known));
            Theatre theatre = null;
            string news = null;
            List<Views.Area> areas = null;
            if (newsMode != "full")
            {
                try
                {
                    Timed(ms, "theatre", () => { areas = Views.Areas(v); theatre = TheatreOf(s, v, triggers, w, ch); });
                    Timed(ms, "news report", () => news = Views.NewsReport(v, triggers, extras, theatre, areas));
                    Timed(ms, "fog check", () => Audit.CheckReport(v, news, sees, s.InspectedByWatched, "news report of poke #" + number, known));
                }
                catch (Exception e)
                {
                    // the whole report goes instead, so the agent is never left without one
                    Diag.Error("the news report of poke #" + number, e);
                    Diag.Alarm("news_report_failed", v.FactionName + "'s news report for poke #" + number + " could not be written (" + e.Message + "); the whole report went instead.");
                    news = null;
                }
            }
            if ((theatreMode && news != null) || ch.On)
            {
                // the look-up pages, a few at a time, from this hour's copy of what the realm remembers (Dec 7, KNOWN-FAULTS 25, 26)
                var seen = new Dictionary<string, ViewParty>(m.LastSeen);
                var trails = new Dictionary<string, ViewTrail>(m.Trails);
                var pages = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                // module 0.30.0: a question book's enemy pages are their first lines; the war room asks for the rest when the agent looks one up (PageOnRequest)
                HashSet<string> onRequest = theatreMode && news != null ? new HashSet<string>(StringComparer.OrdinalIgnoreCase) : null;
                IEnumerator built = Facts.LookupsSteps(w, seen, trails, pages, onRequest).GetEnumerator();
                bool more = true, ok = true;
                while (more)
                {
                    long t0 = Stopwatch.GetTimestamp();
                    try { more = built.MoveNext(); }
                    catch (Exception e) { more = false; ok = false; Diag.Error("the look-ups of poke #" + number, e); }
                    ms["look-ups"] = (ms.TryGetValue("look-ups", out double lb) ? lb : 0) + Took(t0);
                    if (more) yield return null;
                }
                if (ok && theatreMode && news != null)
                {
                    // the question book replaces the look-up files: the war room answers look_up, list and chronicle from it
                    try
                    {
                        string book = null, bookText = null;
                        Timed(ms, "look-ups", () => { foreach (KeyValuePair<string, string> kv in Facts.EnemyHoldings(w, v)) pages[kv.Key] = kv.Value; pages.Remove("README"); });
                        Timed(ms, "question book", () => { book = Json.Line(Views.Book(v, extras, number, areas, pages, onRequest)); bookText = Views.BookText(v, extras, areas, pages); });
                        List<string> bookKnown = Known(s, fid, sees, m, w, digest != null ? triggers.Concat(digest).ToList() : triggers, seen, trails).ToList();
                        Timed(ms, "fog check", () => Audit.CheckReport(v, bookText, sees, s.InspectedByWatched, "question book of poke #" + number, bookKnown));
                        Timed(ms, "files", () => { ch.WriteBook("poke-" + number, book); ch.Shows(bookText); });
                    }
                    catch (Exception e) { Diag.Error("writing the question book", e); }
                }
                else if (ok)
                {
                    // the look-ups go out before the poke, so they are there when the agent wakes
                    try { Timed(ms, "look-up files", () => files.Add(ch.WriteLookups(pages))); }
                    catch (Exception e) { Diag.Error("writing the look-up files", e); }
                }
                yield return null;
            }
            // a report folded from hours the helper fell behind on says how old it is (0.12.0)
            double behind = Background.PostedHours - s.Hours;
            string stale = !double.IsNaN(behind) && behind >= 2
                ? "This picture is " + Math.Round(behind) + " in-game hours old: the game has moved on since. Your lords' orders still run on the newest hour.\n"
                : null;
            long filesBegan = Stopwatch.GetTimestamp();
            // what the agent reads: the theatre's report in theatre mode, else the whole one (shadow mode keeps the theatre's beside it)
            string sent = theatreMode && news != null ? news : report;
            // an agent that sets its own wakes (0.18): its watches, right after why it is woken
            RealmAgent own = Agents.Of(fid);
            if (own != null && own.Config.WakeSelf && ch.On) sent = Views.AfterSection(sent, "WHY YOU ARE ASKED NOW", Watches.Section(own.Watches, s));
            object theatreRecord = theatre == null ? null : TheatreRecord(theatre, v, newsMode, news, report, theatreMode && news != null ? "book\\poke-" + number + ".json" : null);
            Files.Append(Path.Combine(Dir, "pokes_" + fid + ".jsonl"),
                Json.Line(new { Type = "poke", Number = number, Faction = fid, v.FactionName, Hours = s.Hours, Date = s.Date, Run = s.Run, Arm = s.Arm, Load = s.LoadId, Triggers = triggers, Digest = digest, View = v, Report = report,
                                News = news, NewsMode = newsMode == "full" ? null : newsMode, Theatre = theatreRecord, Sent = theatreMode && news != null ? "news" : null }));
            Episodes.Poke(fid, number, s.Hours, triggers, sent, ch.On && !ch.IsLieutenant);
            Files.Overwrite(Path.Combine(Dir, "reports", fid + "_latest.txt"), sent);
            if (news != null && !theatreMode) Files.Overwrite(Path.Combine(Dir, "reports", fid + "_latest_news.txt"), news);
            // 0.25.0 (item 13, contract (d)): the big quiet news since the realm's previous poke, oldest first; an empty list when none
            List<string> sinceLast = null;
            if (ch.On && !ch.IsLieutenant) { sinceLast = m.SinceLast.ToList(); m.SinceLast.Clear(); }
            if (ch.On && !ch.IsLieutenant)
                ch.OnPoke(number, s.Hours, triggers, sent, stale: stale, view: v, meta: new
                {
                    Number = number, Hours = s.Hours, Date = Text.When(s.Hours), Campaign = s.Campaign, Realm = fid, RealmName = v.FactionName, SinceLast = sinceLast,
                    LoadId = s.LoadId, LoadedAt = double.IsNaN(s.LoadedAt) ? (double?)null : s.LoadedAt,
                    LoadedAtDate = double.IsNaN(s.LoadedAt) ? null : Text.When(s.LoadedAt), ChronicleLines = Chronicle.For(fid).Count,
                    History = History.ForAgent(), Run = s.Run, Arm = s.Arm,
                    // Dec 7 (KNOWN-FAULTS 55): the game's process that wrote the poke, so a war room started after the game has gone does not open on it
                    Pid = GamePid,
                    // what the war room needs to answer it as a news wake (0.14): the mode, the theatre's recipe, and the names in it
                    News = theatreRecord ?? new { Mode = newsMode }
                });
            if (ch.On && !ch.IsLieutenant) BattleReportDesk.Written(fid, number, s.Hours, triggers, sinceLast);
            ms["files"] = (ms.TryGetValue("files", out double filesBefore) ? filesBefore : 0) + Took(filesBegan);

            Dictionary<string, int> sizes = Audit.Sizes(sent, out int tokens);
            Diag.Count("pokes");
            foreach (string kind in triggers.Select(t => t.Kind).Distinct()) Diag.Count("poke:" + kind);
            Diag.Sample("report:tokens", tokens);
            if (v.SeenNotListed > 0) Diag.Count("report:cap hit");
            double lagMs = s.Wall > 0 ? (DateTime.UtcNow.Ticks - s.Wall) / 10000.0 : -1;
            Diag.Event("poke", "#" + number, new
            {
                number, faction = fid, triggers = triggers.Select(t => t.Kind).ToList(), digest = digest?.Count ?? 0, notices = triggers.Where(t => t.Notice.HasValue).Select(t => t.Notice.Value).ToList(),
                tokens, sections = sizes, seen = v.Seen.Count - v.SeenNotListed, not_listed = v.SeenNotListed, last_seen = v.LastSeen.Count,
                written_ms_after_the_hour = Math.Round(lagMs, 1), to_agent = ch.On, sent = ch.On && !ch.IsLieutenant,
                news_mode = newsMode, recipe = theatre?.Recipe, full_tokens = report.Length / 4, news_tokens = news != null ? news.Length / 4 : (int?)null,
                focuses = theatre?.Focuses.Count, lords_shown = theatre?.Lords.Count, others_shown = theatre?.Others.Count
            });
            m.PokedHoursRunning++;
            if (m.PokedHoursRunning == 12)
                Diag.Alarm("poke_storm", v.FactionName + " has been poked every in-game hour for 12 hours running; the agent never gets a quiet hour.");

            string line = Text.When(s.Hours) + ": " + v.FactionName + " poked (#" + number + "). " + triggers[0].Text
                          + (triggers.Count > 1 ? " (and " + (triggers.Count - 1) + " more)" : "");
            Log.Line("poke: " + line);
            RecentPokes.Add(line);
            if (RecentPokes.Count > 50) RecentPokes.RemoveAt(0);
            // since 0.13.7 an agent's poke is not put in the game's message log (Oct 29: on screen only the lieutenant's and the
            // game's own; the dashboard and the logs keep every poke)
        }

        /// <summary>The hours from one of the realm's lords to an enemy in view: by road where the game's table knows the way, at his own pace (0.15, the chances to strike).</summary>
        private static double MarchHours(Tools.World w, ViewParty own, ViewParty foe)
        {
            // 0.21.0: by the march clock, to where the foe stands or was last seen
            double h = w.HoursFor(w.Party(own.Id), foe.Id);
            if (!double.IsNaN(h)) return h;
            // 0.21.6: with the game's own ways there is no estimate to fall back on: no way there over land (or a foe no longer counted) is no chance to strike
            if (Ways.Proven) return double.PositiveInfinity;
            double d = Views.Dist(own.X, own.Y, foe.X, foe.Y) * Theatre.RoadFactor;
            return d / Math.Max(0.3, w.PerHour(w.Party(own.Id)));
        }

        /// <summary>
        /// A poke's theatre (0.14, Theatre): the realm's lords' hours by road where the game's table knows the way (else the straight line
        /// times Theatre.RoadFactor) at their own pace by the game's rules, as READY-MADE FACTS reckons them; a party in view or seen earlier
        /// from where it was seen, at its own pace; the agent's answer time from this session's answers.
        /// </summary>
        internal static Theatre TheatreOf(Snapshot s, View v, List<Trigger> triggers, Tools.World w, Channel ch)
        {
            // 0.21.0: by the march clock (World.MarchTo): in view at its exact pace, the ground and the hour stretch by stretch; seen earlier from where it was seen at its
            // pace then +10%, no slower than speed 2.8 after a day, not counted after three days; to a holding stretched to the game's road length where it is known
            double Hours(Common.ClockParty cp, Focus f)
            {
                Common.MarchTime m = f.Id != null && s.SettlementById.TryGetValue(f.Id, out SettlementRow fh) ? w.MarchTo(cp, fh) : w.MarchTo(cp, f.X, f.Y);
                return m.Basis == Common.PaceBasis.Forgotten ? double.NaN : m.Reached ? m.Hours : double.PositiveInfinity;
            }
            Func<ViewParty, Focus, double> own = (p, f) => w.Party(p.Id) is PartyRow mine ? Hours(w.SeenOf(mine), f) : double.NaN;
            Func<ViewParty, Focus, double> other = (p, f) =>
            {
                PartyRow r = w.InView(p.Id) ? w.Party(p.Id) : null;
                return Hours(r != null ? w.SeenOf(r) : Tools.World.SeenOf(p), f);
            };
            Func<string, Tuple<float, float, string>> place = id => s.SettlementById.TryGetValue(id, out SettlementRow h) ? Tuple.Create(h.X, h.Y, h.Name) : null;
            ch.Lag(out double usualLag, out double lateLag);
            Theatre t = Theatre.Build(v, triggers, own, other, place, usualLag, lateLag);
            // 0.25.0 (item 11): the review answers' delay is said beside the wake answers'
            ch.ReviewLag(out t.ReviewUsualLag, out t.ReviewLateLag);
            t.LagMeasured = ch.LagMeasured;
            t.ReviewLagMeasured = ch.ReviewLagMeasured;
            return t;
        }

        private static double UsualPaceOf(View v) => Theatre.UsualPace(v);

        /// <summary>This game's process id, in poke.json (Dec 7, KNOWN-FAULTS 55).</summary>
        private static readonly int GamePid = SafePid();

        private static int SafePid()
        {
            try { using (Process p = Process.GetCurrentProcess()) return p.Id; }
            catch (Exception e) { Diag.Swallowed("this game's process id", e); return 0; }
        }

        /// <summary>A theatre in a few fields, for the poke's record and its poke.json (the war room filters the notes and the chronicle by its names).</summary>
        internal static object TheatreRecord(Theatre t, View v, string mode, string news, string report, string book)
        {
            return new
            {
                Mode = mode, t.Recipe, Why = t.WhyRecipe, t.Kinds, Book = book, ReportChars = (mode == "theatre" && news != null ? news : report)?.Length,
                NewsChars = news?.Length, FullChars = report?.Length, UsualLag = Math.Round(t.UsualLag, 1), LateLag = Math.Round(t.LateLag, 1),
                Focuses = t.Focuses.Select(f => new { f.Id, f.Name, f.Trigger, DecidedAt = double.IsNaN(f.DecidedAt) ? (double?)null : Math.Round(f.DecidedAt, 2), f.How, Horizon = Math.Round(f.Horizon, 1) }).ToList(),
                Lords = t.Lords.Select(r => new { r.Party.Id, r.Party.Lord, Hours = Math.Round(r.Hours, 1), Focus = r.Focus.Id }).ToList(),
                Others = t.Others.Select(r => new { r.Party.Id, r.Party.Lord, r.Party.Relation, Hours = double.IsNaN(r.Hours) ? (double?)null : Math.Round(r.Hours, 1), Heading = t.HeadingIn.Contains(r.Party.Id) }).ToList(),
                Places = t.Places.OrderBy(x => x, StringComparer.Ordinal).ToList(),
                Names = t.IsTheatre ? t.Names(v, local: true) : new List<string>(), Realms = v.AtWar.Concat(v.Allies).ToList()
            };
        }

        /// <summary>
        /// Each enemy army's trail (version 0.6.4, Oct 16: an army that turns aside to recruit, gather supplies or strike
        /// a weak enemy has not changed its main aim, and the agent should be able to see that). Each hour an enemy army is
        /// in view, a point is added when its course changed (what it is doing, or where it is going), when it has marched
        /// TrailStep map units since the last point, when TrailEvery hours have passed, or when it came back into sight.
        /// Points older than two days go, at most TrailMost are kept, and a trail ends when the army is seen broken up or
        /// is gone. Only what the realm saw: the fog rule holds.
        /// </summary>
        private static void Trails(Memory m, Snapshot s, Dictionary<string, Sighting> sees, HashSet<string> hostile, List<SettlementRow> own)
        {
            var ended = new List<string>();
            foreach (KeyValuePair<string, Sighting> kv in sees)
            {
                if (!s.PartyById.TryGetValue(kv.Key, out PartyRow r) || r.Attached || r.Kind != "lord" || !hostile.Contains(r.Faction ?? "")) continue;
                if (r.ArmyMen <= 0)
                {
                    // seen without its army: the army broke up
                    if (m.Trails.ContainsKey(r.Id)) ended.Add(r.Id);
                    continue;
                }
                ViewParty vp = Views.Party(s, r, kv.Value, "enemy", own);
                if (!m.Trails.TryGetValue(r.Id, out ViewTrail t)) m.Trails[r.Id] = t = new ViewTrail { Id = r.Id };
                t.Lord = r.Leader;
                t.Name = vp.Name;
                t.FactionName = vp.FactionName;
                t.ArmyMen = r.ArmyMen;
                t.ArmyParties = r.ArmyParties;
                t.Strength = vp.Strength;
                TrailPoint last = t.Points.Count > 0 ? t.Points[t.Points.Count - 1] : null;
                double gap = double.IsNaN(t.LastSeenHours) ? 0 : s.Hours - t.LastSeenHours;
                bool back = last != null && gap >= 1.5;
                if (last == null || back || vp.Doing != last.Doing || Views.Dist(last.X, last.Y, r.X, r.Y) >= TrailStep || s.Hours - last.Hours >= TrailEvery - 1e-6)
                    t.Points.Add(new TrailPoint
                    {
                        Hours = s.Hours, X = r.X, Y = r.Y, Near = vp.Near, NearDistance = vp.NearDistance, NearRoad = vp.NearRoad, NearestHolding = vp.NearestHolding,
                        HoldingDistance = vp.HoldingDistance, HoldingRoad = vp.HoldingRoad, Doing = vp.Doing, AfterGap = back ? gap : 0
                    });
                t.LastSeenHours = s.Hours;
            }
            foreach (KeyValuePair<string, ViewTrail> kv in m.Trails)
            {
                ViewTrail t = kv.Value;
                t.InView = sees.ContainsKey(kv.Key);
                t.Points.RemoveAll(p => s.Hours - p.Hours > TrailKeep);
                if (t.Points.Count > TrailMost) t.Points.RemoveRange(0, t.Points.Count - TrailMost);
                if (t.Points.Count == 0 || !s.PartyById.ContainsKey(kv.Key)) ended.Add(kv.Key);
            }
            foreach (string id in ended.Distinct()) m.Trails.Remove(id);
        }

        private static readonly HashSet<string> HeadingIn = new HashSet<string> { "GoToSettlement", "RaidSettlement", "BesiegeSettlement", "AssaultSettlement", "PatrolAroundPoint" };

        /// <summary>
        /// Close enough to poke for: an army; a lord within sighting_distance of one of the realm's holdings; or one
        /// heading for, besieging or raiding one of them, or chasing one of the realm's parties.
        /// </summary>
        private static bool Close(Snapshot s, string fid, PartyRow r, ViewParty vp, List<SettlementRow> own, HashSet<string> ownIds)
        {
            if (r.ArmyMen > 0 || own.Count == 0 || Views.Reach(vp) < Settings.SightingDistance) return true;   // within reach by road, where the game's table knows the way
            if ((r.Besieging != null && ownIds.Contains(r.Besieging)) || (r.Raiding != null && ownIds.Contains(r.Raiding))) return true;
            if (r.TargetSettlement != null && ownIds.Contains(r.TargetSettlement) && HeadingIn.Contains(r.Doing ?? "")) return true;
            return r.Doing == "EngageParty" && r.TargetParty != null && s.PartyById.TryGetValue(r.TargetParty, out PartyRow chased) && chased.Faction == fid;
        }

        /// <summary>
        /// Two things worth knowing about a new sighting: the same enemy setting off pokes again and again at the edge
        /// of sight, and a lord who lost his party and raised a new one, which looks like a stranger.
        /// </summary>
        private static void Sighted(Memory m, Snapshot s, PartyRow r, ViewParty vp)
        {
            if (!m.Sightings.TryGetValue(r.Id, out List<double> times)) m.Sightings[r.Id] = times = new List<double>();
            times.Add(s.Hours);
            times.RemoveAll(t => s.Hours - t > 24);
            if (times.Count == 3)
                Diag.Alarm("edge_flicker", vp.Name + " has set off 3 sightings in a day for " + Views.FactionName(s, s.Watched)
                                           + ", coming in and out of sight at its edge. Each one is a poke.", false, new { party = r.Id });
            if (r.Leader == null) return;
            ViewParty twin = m.LastSeen.Values.FirstOrDefault(x => x.Lord == r.Leader && x.Id != r.Id);
            if (twin != null)
            {
                Diag.Count("sighting:same lord, new party");
                Diag.Event("sighting", "same lord, new party", new { lord = r.Leader, old_party = twin.Id, new_party = r.Id });
                Diag.Alarm("lord_new_party", vp.Name + " was seen with a new party (" + r.Id + ", before " + twin.Id + "), so the sighting counted as a stranger's.");
            }
        }

        /// <summary>For the console: the watched realm's report as of now, without counting as a poke.</summary>
        public static string ReportNow(Snapshot all, string realm = null)
        {
            Latest = all;
            Snapshot s = realm == null ? all : all.SeatViews().FirstOrDefault(x => x.Watched == realm);
            if (s == null) return "No watched realm has the id '" + realm + "'.";
            if (s.Watched == null || s.WatchedSees == null) return "No realm is under watch.";
            View v = Views.Build(s, s.Watched, s.WatchedSees, s.HostileToWatched, Get(s.Watched));
            string report = Views.Report(v, null);
            Audit.CheckReport(v, report, s.WatchedSees, s.InspectedByWatched, "report shown by agents.view");
            string path = Path.Combine(Dir, "reports", s.Watched + "_now.txt");
            Files.Overwrite(path, report);
            string[] lines = report.Replace("\r", "").Split('\n');
            return string.Join("\n", lines.Take(24)) + "\n...\nThe full report (" + lines.Length + " lines, about "
                   + Text.N(report.Length / 4) + " tokens) is in " + path;
        }

        // ---------- your own moves' record (0.13, docs/PLAN-0.13.md C2) ----------

        /// <summary>The hours whose report of your realm is already kept this session (record\reports\(hour).txt.gz).</summary>
        private static readonly HashSet<string> RecordedReports = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>
        /// Your realm's report as of an hour, the same text an agent of your realm would read (its view from what your own party and
        /// the game show you, its orders in force), packed in record\reports\(hour).txt.gz once per hour; its file and fingerprint.
        /// </summary>
        private static string YourReport(Snapshot s, out string hash)
        {
            hash = null;
            if (s?.PlayerFaction == null) return null;
            string key = RecordFiles.HourKey(s.Hours);
            string rel = "reports/" + key + ".txt.gz";
            Snapshot mine = s.SeatViews().FirstOrDefault(x => x.Watched == s.PlayerFaction);
            Dictionary<string, Sighting> sees = mine?.WatchedSees ?? PlayerSees(s);
            Snapshot from = mine ?? s;
            View v = Views.Build(from, s.PlayerFaction, sees, mine != null ? mine.HostileToWatched : s.HostileToPlayer, Get(s.PlayerFaction));
            Tools.World w = mine != null ? Tools.Runner.WorldFor(mine) : new Tools.World(s, s.PlayerFaction, sees, Get(s.PlayerFaction).LastSeen).KnownHideouts(Get(s.PlayerFaction).Hideouts);
            string report = Views.Report(v, null, new ReportExtras { InForce = Tools.Runner.InForce(w) });
            hash = RecordFiles.Hash(report);
            if (RecordedReports.Add(key) && !RecordFiles.WriteGz(Path.Combine(Dir, "record", "reports", key + ".txt.gz"), report))
            {
                RecordedReports.Remove(key);
                return null;
            }
            return rel;
        }

        /// <summary>An hour of your realm in a test run of yours (A, B): its report kept, and its line in record\hours.jsonl.</summary>
        private static void RecordHour(Snapshot s)
        {
            string report = YourReport(s, out string hash);
            if (report == null) return;
            Memory m = Get(s.PlayerFaction);
            Files.Append(Path.Combine(Dir, "record", "hours.jsonl"), Json.Line(new
            {
                Type = "hour", Faction = s.PlayerFaction, Hours = s.Hours, Date = s.Date, Run = s.Run, Arm = s.Arm, Load = s.LoadId, Report = report, ReportHash = hash,
                RecentPokes = m.Recent.Where(t => s.Hours - t.Hours <= 1.01).Select(t => t.Kind).ToList()
            }));
            Diag.Count("record:hours");
        }

        public static void WriteDecision(DecisionRecord d)
        {
            Memory m = Get(d.Faction);
            d.RecentPokes = m.Recent.Where(t => d.Hours - t.Hours <= 24).ToList();
            if (Latest != null && d.Faction != null) d.Realm = Views.Realm(Latest, d.Faction);
            // the report of the hour the move was made in: the input an agent of your realm would have had (C2)
            if (Latest != null && d.Faction != null && d.Faction == Latest.PlayerFaction)
            {
                try { d.Report = YourReport(Latest, out string hash); d.ReportHash = d.Report != null ? hash : null; }
                catch (Exception e) { Diag.Error("your realm's report for the record", e); }
            }
            Files.Append(Path.Combine(Dir, "record", "decisions.jsonl"), Json.Line(d));
            DecisionsWritten++;
            Diag.Count("record:decisions");
            string line = Text.When(d.Hours) + ": " + d.Text;
            RecentDecisions.Add(line);
            if (RecentDecisions.Count > 50) RecentDecisions.RemoveAt(0);
            Log.Line("recorded: " + line);
        }

        public static void WriteRecord(string file, object o)
        {
            if (file == "events.jsonl") Diag.Count("record:events");
            Files.Append(Path.Combine(Dir, "record", file), Json.Line(o));
        }

        public static void WriteOrder(object o) => Files.Append(Path.Combine(Dir, "orders.jsonl"), Json.Line(o));

        /// <summary>A record in the campaign's own folder (handbacks.jsonl, ...).</summary>
        public static void WriteData(string file, object o) => Files.Append(Path.Combine(Dir, file), Json.Line(o));

        /// <summary>Every lord we ever handed back at a save in this campaign, from handbacks.jsonl.</summary>
        public static List<string> ReadHandbackIds(string campaign)
        {
            var ids = new HashSet<string>(StringComparer.Ordinal);
            try
            {
                string path = Path.Combine(Paths.Data(campaign), "handbacks.jsonl");
                if (!File.Exists(path)) return new List<string>();
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var sr = new StreamReader(fs))
                {
                    string line;
                    while ((line = sr.ReadLine()) != null)
                    {
                        if (line.Trim().Length == 0) continue;
                        var lords = Newtonsoft.Json.Linq.JObject.Parse(line)["lords"] as Newtonsoft.Json.Linq.JArray;
                        if (lords == null) continue;
                        foreach (var t in lords) { string id = (string)t; if (!string.IsNullOrEmpty(id)) ids.Add(id); }
                    }
                }
            }
            catch (Exception e) { Diag.Swallowed("reading the hand-back records", e); }
            return ids.ToList();
        }

        public static string ShowDecisions(int n)
        {
            if (RecentDecisions.Count == 0) return "No decisions recorded yet in this session.";
            return string.Join("\n", RecentDecisions.Skip(Math.Max(0, RecentDecisions.Count - n)));
        }

        public static string ShowPokes(int n)
        {
            if (RecentPokes.Count == 0) return "No pokes for the watched realm yet in this session.";
            return string.Join("\n", RecentPokes.Skip(Math.Max(0, RecentPokes.Count - n)));
        }
    }

    /// <summary>On-screen messages. Game's thread only.</summary>
    internal static class Ui
    {
        public static void Say(string text, Color color)
        {
            try { InformationManager.DisplayMessage(new InformationMessage("[Agents] " + text, color)); }
            catch (Exception e) { Diag.Swallowed("on-screen message", e); }
        }
    }
}
