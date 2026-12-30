using System;
using System.Collections.Generic;
using System.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.Election;
using TaleWorlds.CampaignSystem.MapEvents;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.CampaignSystem.Siege;

namespace BannerlordAgents
{
    /// <summary>The bridge's state for the campaign that is running.</summary>
    internal static class Bridge
    {
        /// <summary>The first watched realm (the console's views, the sight check).</summary>
        public static Kingdom Watched;
        /// <summary>
        /// Every watched realm, the first first (since 0.8: each with its own agent and channel). Made on first use, never in a
        /// static initialiser: the smoke test runs the worker without the game's assemblies.
        /// </summary>
        public static List<Kingdom> Seats { get => _seats ?? (_seats = new List<Kingdom>()); set => _seats = value; }
        private static List<Kingdom> _seats;
        /// <summary>The agents of this load, each realm resolved to its kingdom id (Agents.Configured), and what could not be used.</summary>
        public static List<AgentConfig> Configs = new List<AgentConfig>();
        public static readonly List<string> Unusable = new List<string>();
        /// <summary>Agents switched off and set aside for the one switched on for the same realm (0.11.1: as meant, logged only).</summary>
        public static readonly List<string> SetAside = new List<string>();
        /// <summary>Which records are this game's history (History, since 0.9.1): found at the load, noted at every save.</summary>
        public static History History;
        public static bool Running;
        public static string CampaignId = "unknown";
        /// <summary>This load of the campaign (a new one each time a save is loaded), and the in-game hour of the save: the war room tells a reload by them.</summary>
        public static string LoadId = "";
        public static double LoadedAt = double.NaN;

        public static void Start()
        {
            int game = Background.NewGame();   // first of all: what still waits for the clock belongs to the game that was left (Dec 23)
            Running = true;
            Live.CampaignRunning = true;
            CampaignId = Campaign.Current?.UniqueGameId ?? "unknown";
            LoadId = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", Text.Inv);
            LoadedAt = CampaignTime.Now.ToHours;
            Diag.Count("campaign loads");
            Watchdog.NewCampaign();
            Orders.Reset();
            Purse.Reset();
            Lieutenant.Reset();
            Notices.Reset();
            Recorder.Reset();
            PacReader.Reset();
            LordTours.Reset();
            Votes.Reset();
            Diplomacy.Reset();
            FallenJoin.Reset();
            SallyGate.Reset();
            Vision.Reset();
            LordWatch.Reset();
            BattleEnds.Reset();
            Battle.BattleRetreatMap.Reset();
            Battle.BattleReportMap.Reset();
            Forecast.ResetMarks();   // 0.27.0: a battle's measured hours belong to the load they were kept in
            Names.Clear();
            Perf.ResetCapture();
            Recruitment.Reset();
            Calendar.Capture();
            Autopilot.OnLoad();
            long t = Perf.Now();
            int warmed = Names.WarmUp();
            double warmMs = Perf.Ms(t);
            // the agents of this load: each folder's agent.txt (or the settings of 0.8), each realm resolved; none is special
            var configs = new List<AgentConfig>();
            var seats = new List<Kingdom>();
            Unusable.Clear();
            SetAside.Clear();
            var resolved = new List<KeyValuePair<AgentConfig, Kingdom>>();
            foreach (AgentConfig c in Agents.Configured())
            {
                Kingdom k = c.Problem == null ? Resolve(c.Realm) : null;
                if (k == null) { Unusable.Add(c.Problem ?? "no realm matches '" + c.Realm + "'" + (c.Workspace != null ? " (" + c.Workspace + ")" : "")); continue; }
                resolved.Add(new KeyValuePair<AgentConfig, Kingdom>(c, k));
            }
            // two agents for one realm: the one switched on plays it, else the first (0.11: the test runs keep every agent listed
            // and switch them on and off, so your kingdom's own agent and the lieutenant can both name it)
            foreach (KeyValuePair<AgentConfig, Kingdom> kv in resolved)
            {
                AgentConfig c = kv.Key;
                Kingdom k = kv.Value;
                AgentConfig first = resolved.Where(x => x.Value == k).Select(x => x.Key).OrderBy(x => x.On ? 0 : 1).First();
                if (first != c)
                {
                    // an agent switched off, set aside for the one switched on or beside another switched off (C0), is as meant
                    // (the test runs' arms): a note, not a problem; only two switched on is
                    string how = !c.On ? (first.On ? "the one switched on plays it" : "both are switched off, so neither plays it") : "both are switched on, so the first plays it";
                    string why = Names.Faction(k) + " has two agents; " + how + " (" + c.Workspace + " set aside)";
                    if (!c.On) SetAside.Add(why);
                    else Unusable.Add(why);
                    continue;
                }
                c.Realm = k.StringId;
                configs.Add(c);
                seats.Add(k);
            }
            Configs = configs;
            Seats = seats;
            Watched = Seats.FirstOrDefault();
            // where each realm's own tools are kept (0.13, docs/PLAN-0.13.md A6): its own agent's folder, switched on or not, else the
            // lieutenant's, so your kingdom keeps one library whichever of the two plays it
            var homes = new Dictionary<string, string>();
            foreach (KeyValuePair<AgentConfig, Kingdom> kv in resolved.OrderBy(x => x.Key.IsLieutenant ? 1 : 0))
                if (!homes.ContainsKey(kv.Value.StringId)) homes[kv.Value.StringId] = kv.Key.ChannelDir;
            Tools.OwnLibrary.SetHomes(homes);
            // whose the record is, now the agents are known (0.13: only yours while you rule your realm yourself)
            Recorder.Refresh();
            // the game's road distances, copied at load (a loading screen) rather than in the first hour's copy
            Capture.ResetRoads();
            long tr = Perf.Now();
            RoadBook roads = Capture.RoadsFor(Seats.Cast<IFaction>().ToList(), Clan.PlayerClan?.MapFaction);
            Log.Line("roads: the game's road distances copied: " + (roads?.Rows.Count ?? 0) + " holdings, " + (roads?.Pairs ?? 0) + " pairs, in " + Perf.Ms(tr).ToString("0", Text.Inv) + " ms");
            string id = CampaignId;
            // the game's own history of the watched realm starts its chronicle (only for the time before our own lines)
            long th = Perf.Now();
            var histories = new Dictionary<string, List<ChronicleEntry>>();
            foreach (Kingdom k in Seats)
            {
                List<ChronicleEntry> fromGame = GameHistory.Collect(k, out int scanned, out int unread);
                histories[k.StringId] = fromGame;
                Diag.Event("chronicle", "game history read", new { realm = k.StringId, entries = scanned, about_the_realm = fromGame.Count, unread, ms = Math.Round(Perf.Ms(th), 1) });
            }
            List<string> realms = Seats.Select(k => k.StringId).ToList();
            double loadedAt = LoadedAt;
            Background.Start();
            // which records are this game's history: its save's note in the campaign's saves.jsonl, found by name and hour (History)
            string save = null;
            try { save = TaleWorlds.Core.MBSaveLoad.ActiveSaveSlotName; }
            catch (Exception e) { Diag.Swallowed("reading the save's name", e); }
            History history = History.Of(LoadId, loadedAt, save, Paths.Data(id), save == null);
            History = history;
            // the lieutenant's conversation of this save, and its own Party AI Controls orders (0.11.1)
            try { Lieutenant.Restore(history); }
            catch (Exception e) { Diag.Error("the lieutenant's conversation at the load", e); }
            // a letter to your realm from an ally's agent goes into the lieutenant's window (0.13, B5)
            Allies.ToLieutenant = (letter, plan) => Background.ToUi.Enqueue(() => Lieutenant.Letter(letter, plan));
            try { PacLink.Reset(history); }
            catch (Exception e) { Diag.Error("the lieutenant's Party AI Controls record at the load", e); }
            // a test run (0.11, docs/RUNS.md): the run's save readies one; one of a running run's own saves carries it on
            try { Run.OnLoad(save, loadedAt, LoadId); }
            catch (Exception e) { Diag.Error("the test run at the load", e); }
            SiegeDrillGame.Reset();   // 0.20.0: what the siege drill remembered belongs to the old campaign
            // the realms' chronicles are read in pieces from here on, most of it still on the loading screen (Dec 28, KNOWN-FAULTS 85)
            Chronicle.Aside = true;
            Background.Writer = Background.Writer ?? Chronicle.NextStep;   // at the first load the war rooms' writes go on waiting for the first hour, as ever
            Background.PostNewGame(game, () => Brain.Reset(id, loadedAt, configs, histories, history));
            // the lords whose game AI is off in the save as loaded, before any order of ours is carried on (0.13.10: after it, the sweep counted
            // the carried-on lords as caught by the save, and the past hand-backs' check raised load_frozen for 99 of them, Oct 29)
            string frozenAtLoad = Orders.FrozenAtLoad();
            // an intervention by hand left for this load (0.17.4): which of our tools' carried runs take the library's version, before they are carried on
            try { Intervention.AtLoad(Paths.Data(id), save); }
            catch (Exception e) { Diag.Error("the intervention left for this load", e); }
            // the orders written down at this save carried on (0.13.5, CarryOn; after the reset, which clears the tools in force)
            try { CarryOn.AtLoad(save, loadedAt); }
            catch (Exception e) { Diag.Error("carrying on the orders written at the save", e); }
            // the lieutenant's garrison plans written down at this save taken back (0.32.0, Garrisons)
            try { Garrisons.GarrisonKeeper.AtLoad(save, loadedAt); }
            catch (Exception e) { Diag.Error("taking back the garrison plans at the load", e); }
            // every agent switched on has its war room (0.13.5), started now when it was not running
            try { WarRooms.Check(configs); }
            catch (Exception e) { Diag.Error("checking the war rooms", e); }
            AgentChannel.Start();
            GameHooks.Apply();
            MapExport.Start();
            LordWatch.Refresh();
            Log.Line("session started: campaign " + id + ", " + Kingdom.All.Count + " kingdoms, " + MobileParty.All.Count + " parties, "
                     + Settlement.All.Count + " settlements; " + warmed + " names prepared in " + warmMs.ToString("0", Text.Inv) + " ms");
            Log.Line("watching: " + WatchedSummary());
            Log.Line("history: " + history);
            Log.Line("at load: " + frozenAtLoad);
            Log.Line("files for this campaign: " + Paths.Data(id));
            for (int i = 0; i < configs.Count; i++)
                Log.Line("agent for " + Names.Faction(Seats[i]) + ": " + AgentChannel.ModeText(configs[i].Mode, configs[i].Lords) + " Folder: " + (configs[i].Workspace ?? configs[i].ChannelDir));
            foreach (string u in Unusable) Log.Line("agent not used: " + u);
            foreach (string u in SetAside) Log.Line("agent switched off, set aside: " + u);
            Diag.Event("session", "campaign started", new { campaign = id, watched = Watched?.StringId, agents = configs.Select(c => new { c.Realm, c.Mode, c.Workspace }).ToList(), unusable = Unusable.ToList(), detail = Settings.Detail });
            SelfCheck.Run();
        }

        public static void Stop()
        {
            Running = false;
            Live.CampaignRunning = false;
            Watched = null;
            Seats = new List<Kingdom>();
            Configs = new List<AgentConfig>();
            History = null;
            // the test run's state as it stands, its last hour included (0.13.5), before the flush
            try { Run.OnStop(); }
            catch (Exception e) { Diag.Error("writing the test run at the campaign's end", e); }
            Diag.Event("session", "campaign ended");
            Background.Post("flush", Files.FlushAll);
            Background.Post("summary", () => Diag.Summary(false));
        }

        public static Kingdom Resolve(string watch)
        {
            if (string.IsNullOrWhiteSpace(watch) || Campaign.Current == null) return null;
            // the lieutenant's realm (0.10): whichever realm the player's clan is in at this load
            if (string.Equals(watch.Trim(), "player", StringComparison.OrdinalIgnoreCase)) return Clan.PlayerClan?.Kingdom is Kingdom pk && !pk.IsEliminated ? pk : null;
            List<Kingdom> all = Kingdom.All.Where(k => k != null && !k.IsEliminated).ToList();
            Kingdom k1 = all.FirstOrDefault(k => string.Equals(k.StringId, watch, StringComparison.OrdinalIgnoreCase));
            if (k1 != null) return k1;
            string q = Text.Plain(watch);
            return all.FirstOrDefault(k => Text.Plain(Names.Faction(k)) == q) ?? all.FirstOrDefault(k => Text.Plain(Names.Faction(k)).Contains(q));
        }

        /// <summary>Is this one of the watched realms?</summary>
        public static bool IsSeat(IFaction f) => f != null && Seats.Contains(f as Kingdom);
        public static bool IsSeat(string id) => id != null && Seats.Any(k => k.StringId == id);
        /// <summary>The watched realm with this id (null: none).</summary>
        public static Kingdom SeatOf(string id) => id == null ? null : Seats.FirstOrDefault(k => k.StringId == id);

        public static string WatchedSummary()
        {
            if (Seats.Count == 0) return Summary(null);
            return string.Join("; and ", Seats.Select(Summary));
        }

        private static string Summary(Kingdom k)
        {
            if (k == null) return "nothing: no realm matches '" + Settings.Watch + "'. Realms: " + string.Join(", ", Kingdom.All.Where(x => !x.IsEliminated).Select(x => Names.Faction(x) + " (" + x.StringId + ")"));
            int lords = MobileParty.AllLordParties.Count(p => p != null && p.IsActive && p.MapFaction == k);
            int parties = MobileParty.All.Count(p => p != null && p.IsActive && p.MapFaction == k);
            int forts = k.Settlements.Count(s => s.IsFortification);
            int villages = k.Settlements.Count(s => s.IsVillage);
            List<string> wars = Kingdom.All.Where(o => o != k && !o.IsEliminated && k.IsAtWarWith(o)).Select(Names.Faction).ToList();
            return Names.Faction(k) + " (" + k.StringId + "), ruled by " + Names.Hero(k.Leader) + ": " + lords + " lords leading parties, "
                   + parties + " parties in all, " + forts + " castles and towns, " + villages + " villages; at war with "
                   + (wars.Count > 0 ? string.Join(", ", wars) : "no one");
        }
    }

    /// <summary>
    /// Wires the bridge into the campaign: the hourly copy, the per-tick recorder poll and lord watch, the save
    /// hand-back, and every event the notices and the recorder listen to. Each handler is timed by name and marked
    /// as running (so a freeze can say whether our code was on the game's thread), and every error is counted.
    /// </summary>
    public class BridgeBehavior : CampaignBehaviorBase
    {
        private DateTime _lastDayAt = DateTime.Now;
        private int _pokesAtDayStart, _decisionsAtDayStart;
        private double _lastSightCheck = -1;
        private int _hoursThisSession;
        // Dec 7 (KNOWN-FAULTS 28): the hourly copy's alarm is for spikes (over 150 ms); its usual cost, about 34 ms an hour in the frozen runs, sat on the old 33 ms
        // limit and raised some 2,000 alarms a run. The day's typical cost is weighed once a day instead (HourlyCopyDay).
        private static readonly Diag.HookStat HourlyHook = Diag.Hook("hourly copy", HourlyCopyRules.SpikeMs);
        private static readonly Diag.HookStat TickHook = Diag.Hook("per-tick work");

        public override void RegisterEvents()
        {
            CampaignEvents.OnSessionLaunchedEvent.AddNonSerializedListener(this, OnSessionLaunched);
            // 0.24.5: the realms' lists of enemies rebuilt once the load has finished (WarLists): a stale one left an army storming at the save with no target
            CampaignEvents.OnGameLoadFinishedEvent.AddNonSerializedListener(this, () => Guard("enemy lists at load", WarLists.AtLoad));
            CampaignEvents.OnGameLoadFinishedEvent.AddNonSerializedListener(this, () => Guard("fallen realms' houses at load", FallenJoin.AtLoad));
            CampaignEvents.HourlyTickEvent.AddNonSerializedListener(this, OnHourlyTick);
            // 0.26.1: your realm's lords and those our orders hold take every volunteer they can reach and pay for where they stand (RecruitTour.Standing)
            CampaignEvents.HourlyTickPartyEvent.AddNonSerializedListener(this, RecruitTour.StandingHourly);
            CampaignEvents.DailyTickEvent.AddNonSerializedListener(this, OnDailyTick);
            CampaignEvents.DailyTickClanEvent.AddNonSerializedListener(this, OnDailyClan);
            CampaignEvents.TickEvent.AddNonSerializedListener(this, OnTick);
            CampaignEvents.OnBeforeSaveEvent.AddNonSerializedListener(this, OnBeforeSave);
            CampaignEvents.OnSaveOverEvent.AddNonSerializedListener(this, OnSaveOver);

            CampaignEvents.WarDeclared.AddNonSerializedListener(this, OnWarDeclared);
            CampaignEvents.MakePeace.AddNonSerializedListener(this, OnPeace);
            CampaignEvents.OnAllianceStartedEvent.AddNonSerializedListener(this, OnAllianceStarted);
            CampaignEvents.OnAllianceEndedEvent.AddNonSerializedListener(this, OnAllianceEnded);
            CampaignEvents.OnCallToWarAgreementStartedEvent.AddNonSerializedListener(this, OnCallToWarStarted);
            CampaignEvents.OnCallToWarAgreementEndedEvent.AddNonSerializedListener(this, OnCallToWarEnded);
            CampaignEvents.OnSiegeEventStartedEvent.AddNonSerializedListener(this, OnSiegeStarted);
            CampaignEvents.OnSiegeEventEndedEvent.AddNonSerializedListener(this, OnSiegeEnded);
            CampaignEvents.HeroKilledEvent.AddNonSerializedListener(this, OnHeroKilled);
            CampaignEvents.HeroPrisonerReleased.AddNonSerializedListener(this, OnPrisonerReleased);
            CampaignEvents.VillageBeingRaided.AddNonSerializedListener(this, OnVillageRaided);
            CampaignEvents.VillageLooted.AddNonSerializedListener(this, OnVillageLooted);
            CampaignEvents.OnSettlementOwnerChangedEvent.AddNonSerializedListener(this, OnOwnerChanged);
            CampaignEvents.ArmyCreated.AddNonSerializedListener(this, OnArmyCreated);
            CampaignEvents.ArmyDispersed.AddNonSerializedListener(this, OnArmyDispersed);
            CampaignEvents.OnPartyJoinedArmyEvent.AddNonSerializedListener(this, OnPartyJoinedArmy);
            CampaignEvents.MobilePartyDestroyed.AddNonSerializedListener(this, OnPartyDestroyed);
            CampaignEvents.MapEventStarted.AddNonSerializedListener(this, OnBattleStarted);
            CampaignEvents.OnClanChangedKingdomEvent.AddNonSerializedListener(this, OnClanChangedKingdom);
            CampaignEvents.MapEventEnded.AddNonSerializedListener(this, OnBattleEnded);
            // Dec 16 (module 0.31.2): the player switch mod swaps the player into a lord of his clan; that lord's order waits, the one he left goes on
            CampaignEvents.OnPlayerCharacterChangedEvent.AddNonSerializedListener(this, (Hero oldPlayer, Hero newPlayer, MobileParty newMain, bool changed) =>
                Guard("orders at a player switch", () => Orders.PlayerSwitched(oldPlayer, newPlayer)));
            CampaignEvents.HeroPrisonerTaken.AddNonSerializedListener(this, OnPrisonerTaken);
            CampaignEvents.KingdomDecisionAdded.AddNonSerializedListener(this, OnDecisionAdded);
            CampaignEvents.KingdomDecisionConcluded.AddNonSerializedListener(this, OnDecisionConcluded);
            CampaignEvents.OnPeaceOfferedToPlayerEvent.AddNonSerializedListener(this, OnPeaceOffered);
            CampaignEvents.SettlementEntered.AddNonSerializedListener(this, OnSettlementEntered);
            CampaignEvents.OnSettlementLeftEvent.AddNonSerializedListener(this, OnSettlementLeft);
            CampaignEvents.ConversationEnded.AddNonSerializedListener(this, OnConversationEnded);
            CampaignEvents.OnTroopRecruitedEvent.AddNonSerializedListener(this, OnTroopRecruited);
            // your own moves in towns, castles and on the map (0.13, the training record, Recorder)
            CampaignEvents.OnUnitRecruitedEvent.AddNonSerializedListener(this, OnUnitRecruited);
            CampaignEvents.PlayerInventoryExchangeEvent.AddNonSerializedListener(this, OnInventoryExchange);
            CampaignEvents.OnPrisonerSoldEvent.AddNonSerializedListener(this, OnPrisonerSold);
            CampaignEvents.OnPrisonerDonatedToSettlementEvent.AddNonSerializedListener(this, OnPrisonerDonated);
            CampaignEvents.OnTroopGivenToSettlementEvent.AddNonSerializedListener(this, OnTroopGiven);
            CampaignEvents.PartyRemovedFromArmyEvent.AddNonSerializedListener(this, OnPartyRemovedFromArmy);
            CampaignEvents.PlayerDesertedBattleEvent.AddNonSerializedListener(this, OnPlayerDeserted);
            CampaignEvents.GameMenuOpened.AddNonSerializedListener(this, OnMenuOpened);
        }

        /// <summary>Nothing of ours goes into the save.</summary>
        public override void SyncData(IDataStore dataStore) { }

        /// <summary>Runs one of our handlers: marked as running, timed by name, and any error counted with its trace.</summary>
        private static void Guard(string what, Action a)
        {
            long t = Perf.Now();
            string before = Watchdog.Doing;
            Watchdog.Doing = what;
            try { a(); }
            catch (Exception e) { Diag.Error(what, e); }
            finally
            {
                Watchdog.Doing = before;
                Perf.Add(t);
                Diag.Took(Diag.Hook(what), t, what != "session start");   // the load's one-off warm-up is not a stutter
            }
        }

        private void OnSessionLaunched(CampaignGameStarter starter)
        {
            _lastDayAt = DateTime.Now;
            _lastSightCheck = -1;
            _hoursThisSession = 0;
            Guard("session start", Bridge.Start);
        }

        private void OnHourlyTick()
        {
            // the autopilot's hour (0.23.0): incidents held back, the stand-in's town, the run's own save; whatever the bridge's switch
            try { Autopilot.Hourly(); }
            catch (Exception e) { Diag.Error("the autopilot's hour", e); }
            if (!Bridge.Running || !Settings.Bridge) return;
            long t = Perf.Now();
            Watchdog.Doing = "hourly copy";
            try
            {
                double hours = CampaignTime.Now.ToHours;
                Watchdog.HourlyBeat(hours);
                // what falls due of the grain under way, before the copy, which shows where it is now (Dec 30)
                try { GrainGifts.Hour(hours); }
                catch (Exception e) { Diag.Error("the gifts of grain", e); }
                Snapshot snap = Capture.Take(Bridge.Seats, true);
                if (_lastSightCheck < 0 || hours - _lastSightCheck >= 3)
                {
                    _lastSightCheck = hours;
                    snap.Sight = Vision.Audit();
                }
                Orders.Hourly();
                Wages.Hourly();
                SelfCheck.FirstHour();
                try { Votes.Hourly(); }
                catch (Exception e) { Diag.Error("the realms' votes", e); }
                // the agents' held votes and offers whose time is up, settled as the game would (0.13)
                try { Diplomacy.Hourly(); }
                catch (Exception e) { Diag.Error("the agents' diplomacy", e); }
                LordWatch.Refresh();
                Recorder.Hourly();
                Recorder.PollVassalOrders();
                // the hour's order rules go first; its reports follow on the reporting lane, newest hour only (0.12.0)
                Background.Publisher = Brain.NextStep;
                Background.Writer = Writes.Next;
                Background.PostHour(snap.Hours, () => Brain.Decide(snap));
                try { Run.OnHour(snap); }
                catch (Exception e) { Diag.Error("the test run's hour", e); }
                if (++_hoursThisSession == 6 && Reasons.Active && Diag.CountOf("ai:thoughts") == 0 && LordWatch.Count > 0)
                    Diag.Alarm("ai_reasons_silent", "The AI-reasons hook is attached but recorded nothing in 6 in-game hours, although the watched realm has lords. "
                                                     + "Another mod may have replaced the game's decision step for them.");
            }
            catch (Exception e) { Diag.Error("hourly copy", e); }
            finally
            {
                Watchdog.Doing = null;
                Perf.Capture(t);
                Diag.Took(HourlyHook, t);
                HourlyCopyRules.Note(Perf.CaptureLastMs);
            }
            // the garrison keeper (0.32.0): whether the lieutenant is live, and every few hours the garrison facts it reads; outside the hourly copy's time
            Guard("garrison keeper's hour", Garrisons.GarrisonKeeper.Hourly);
        }

        private void OnTick(float dt)
        {
            if (Bridge.Running) Watchdog.CampaignBeat(CampaignTime.Now.ToHours);
            Autopilot.CampaignTick();
            Perf.OnTick();
            long t = Perf.Now();
            Watchdog.Doing = "per-tick work";
            try
            {
                // before what waits for the clock: an order that waited through a pause would else come before the ruler's call or order in it is seen
                if (Orders.KeepDue && Bridge.Running && Settings.Bridge) Guard("our lords after the game's events", Orders.KeepOurs);
                Background.DrainToMain();
                // 0.29.3: a fallen evil realm's houses join on the frame after the game ended it (a rule of the game, so whatever the bridge's switch)
                if (FallenJoin.Due) Guard("fallen realms' houses", FallenJoin.Drain);
                if (!Bridge.Running || !Settings.Bridge) return;
                if (Orders.SwitchDue) Guard("orders after a player switch", Orders.ResumeSwitched);
                Notices.Flush();
                Recorder.Poll();
                LordWatch.Tick();
            }
            catch (Exception e) { Diag.Error("per-tick work", e); }
            finally
            {
                Watchdog.Doing = null;
                Perf.Add(t);
                Diag.Took(TickHook, t);
            }
        }

        private void OnDailyTick()
        {
            Guard("enemy lists", WarLists.Daily);
            Guard("fallen realms' houses", FallenJoin.Daily);
            Guard("daily line", () =>
            {
                DateTime now = DateTime.Now;
                double seconds = (now - _lastDayAt).TotalSeconds;
                _lastDayAt = now;
                double avg = Perf.Captures > 0 ? Perf.CaptureSumMs / Perf.Captures : 0;
                int pokes = Brain.PokesWatched, decisions = Brain.DecisionsWritten;
                Log.Line(Text.When(CampaignTime.Now.ToHours) + ": " + seconds.ToString("0.0", Text.Inv) + " s since the previous day (speed " + Watchdog.Speed + "); hourly copy "
                         + avg.ToString("0.00", Text.Inv) + " ms on average (max " + Perf.CaptureMaxMs.ToString("0.00", Text.Inv) + "); "
                         + (pokes - _pokesAtDayStart) + " pokes for the watched realm and " + (decisions - _decisionsAtDayStart)
                         + " of your decisions recorded today; worker jobs " + Background.Ran + ", dropped " + Background.Dropped);
                Diag.Event("day", Text.When(CampaignTime.Now.ToHours), new { real_seconds = Math.Round(seconds, 1), speed = Watchdog.Speed, pokes = pokes - _pokesAtDayStart,
                                                                             decisions = decisions - _decisionsAtDayStart, hourly_ms_avg = Math.Round(avg, 3) });
                _pokesAtDayStart = pokes;
                _decisionsAtDayStart = decisions;
            });
            Guard("hourly copy's day", HourlyCopyDay);
            if (Bridge.Running) Guard("daily sweep", Orders.DailySweep);
            if (Bridge.Running && Settings.Bridge) Guard("recruitment check", () => Recruitment.Daily());
            if (Bridge.Running) Guard("garrison keeper", Garrisons.GarrisonKeeper.Daily);
        }

        /// <summary>
        /// The hourly copy's day (Dec 7, KNOWN-FAULTS 28): its median and slowest over the in-game day, in the log; an alarm only when the day's median passes
        /// HourlyCopyRules.DayMedianMs, which says the copy itself has grown dearer, not that one hour was slow.
        /// </summary>
        private static void HourlyCopyDay()
        {
            if (!HourlyCopyRules.Day(out double median, out double slowest, out int hours, out bool alarm)) return;
            Diag.Event("hourly copy", "day", new { hours, median_ms = Math.Round(median, 1), slowest_ms = Math.Round(slowest, 1) });
            if (alarm)
                Diag.Alarm("hourly_copy_dear", "The hourly copy of the world took " + median.ToString("0.0", Text.Inv) + " ms on the game's thread in a typical hour of the last in-game day (the slowest "
                                               + slowest.ToString("0", Text.Inv) + " ms), above the " + HourlyCopyRules.DayMedianMs.ToString("0", Text.Inv) + " ms mark: the copy has grown dearer.", false,
                           new { median_ms = Math.Round(median, 1), slowest_ms = Math.Round(slowest, 1), hours });
        }

        /// <summary>Every clan's day (called BEFORE the game's own daily tick for it, which sets its wage caps: the game calls listeners newest first; WageCapPatch puts
        /// our caps back after that): a watched realm's clan's forecast, and our caps put back. Many a day, so no Guard.</summary>
        private void OnDailyClan(Clan clan)
        {
            if (!Bridge.Running) return;
            try { Purse.OnDailyClan(clan); }
            catch (Exception e) { Diag.Error("a clan's day", e); }
        }

        /// <summary>Every recruit in the world: a hot path, so no Guard (it would allocate); the watched realm's are counted.</summary>
        private void OnTroopRecruited(Hero recruiter, Settlement where, Hero source, CharacterObject troop, int amount)
        {
            if (!Bridge.Running) return;
            try
            {
                Recruitment.OnTroopRecruited(recruiter, where, source, troop, amount);
                Run.OnRecruited(recruiter, amount);
            }
            catch (Exception e) { Diag.Error("recruit count", e); }
        }

        // your own moves (0.13, Recorder): each handler looks first whether the move is yours, so the game's other lords' cost nothing
        private void OnUnitRecruited(CharacterObject troop, int amount) => Guard("your recruits", () => Recorder.OnUnitRecruited(troop, amount));
        private void OnInventoryExchange(List<(TaleWorlds.Core.ItemRosterElement, int)> bought, List<(TaleWorlds.Core.ItemRosterElement, int)> sold, bool trading) => Guard("your trade", () => Recorder.OnInventoryExchange(bought, sold, trading));

        private void OnPrisonerSold(PartyBase seller, PartyBase buyer, TaleWorlds.CampaignSystem.Roster.TroopRoster prisoners)
        {
            if (!Bridge.Running || seller == null || seller != MobileParty.MainParty?.Party) return;
            Guard("your prisoners sold", () => Recorder.OnPrisonerSold(seller, buyer, prisoners));
        }

        private void OnPrisonerDonated(MobileParty party, TaleWorlds.CampaignSystem.Roster.FlattenedTroopRoster prisoners, Settlement s)
        {
            if (!Bridge.Running || party == null || party != MobileParty.MainParty) return;
            Guard("your prisoners given", () => Recorder.OnPrisonerDonated(party, prisoners, s));
        }

        private void OnTroopGiven(Hero giver, Settlement s, TaleWorlds.CampaignSystem.Roster.TroopRoster roster)
        {
            if (!Bridge.Running || giver == null || giver != Hero.MainHero) return;
            Guard("your garrison", () => Recorder.OnTroopGiven(giver, s, roster));
        }

        private void OnPartyRemovedFromArmy(MobileParty p) { Orders.LeftArmy(p); Guard("army", () => Recorder.OnPartyRemovedFromArmy(p)); }
        private void OnPlayerDeserted(int sacrificed) => Guard("your escape", () => Recorder.OnPlayerDeserted(sacrificed));
        private void OnMenuOpened(TaleWorlds.CampaignSystem.GameMenus.MenuCallbackArgs args)
        {
            string id = args?.MenuContext?.GameMenu?.StringId;
            if (id == "encounter") Guard("your encounter", () => Recorder.OnMenuOpened(id));
        }

        // what the files beside the save now being made need of the campaign (SaveMoment): that save's alone, and gone with this campaign's behaviour
        private SaveMoment _save;

        private void OnBeforeSave()
        {
            _save = null;   // a save the game gave up on without a word leaves nothing for this one
            Guard("save's hour and orders", () => _save = SaveMoment.Take());
            Guard("save begins", Autopilot.SaveBegins);
            Guard("save hand-back", Orders.HandBackForSave);
            Guard("save hand-back, wages", Wages.HandBackForSave);
        }

        /// <summary>
        /// After every save. Dec 23 (KNOWN-FAULTS 78): at "save and exit" the map screen hears of it first, since the game calls the newest listener first, and ends the campaign inside its
        /// own call (MapScreen.OnSaveOver, MBGameManager.EndGame). When our turn comes there is no campaign, no clock, and the bridge has stopped. Until then all of this ran under one
        /// guard and read the clock now, so the first step threw and the save was left without its orders file, wage caps, garrison plans, run record and history note. Now each step has
        /// its own guard, the files are made from what was taken down as the save began, and only taking the lords and their caps back needs the campaign.
        /// </summary>
        private void OnSaveOver(bool saved, string name)
        {
            SaveMoment at = _save;
            _save = null;
            bool gone = Campaign.Current == null;
            Guard("save take-back", () => Orders.TakeBackAfterSave(saved, name, gone, at?.Hours));
            Guard("save over", () => Autopilot.SaveOver(saved, name));
            if (!gone) Guard("save take-back, wages", Wages.TakeBackAfterSave);
            if (saved)
            {
                Guard("save's run record", () => Run.OnSaved(name));
                if (at != null)
                {
                    // the orders in force written down for this save, so a load of it carries them on (0.13.5, CarryOn)
                    Guard("save's orders file", () => CarryOn.OnSaved(name, at));
                    // the lieutenant's garrison plans written down beside it too (0.32.0)
                    Guard("save's garrison plans", () => Garrisons.GarrisonKeeper.OnSaved(name, at.Hours));
                    // the save's history note (History): which records its world has lived through, so loading it later finds exactly those
                    Guard("save's history note", () => NoteHistory(name, at));
                }
            }
            // the campaign is left and the game may close in a second: it goes on once the files are written, a few seconds at most
            if (gone) CarryOn.HoldForWrites(name);
        }

        private static void NoteHistory(string name, SaveMoment at)
        {
            if (at.History == null || string.IsNullOrEmpty(name)) return;
            object note = at.History.NoteFor(name, at.Hours, at.GrainSum);
            string file = History.NotesFile(Paths.Data(at.Campaign));
            // 0.27.8: on the urgent lane and counted, so the autopilot's save is done and its quit goes ahead only once it is written (CarryOn.SaveWritesPending)
            CarryOn.PostSaveWrite("save history note", () => { Files.Append(file, Json.Line(note)); Files.FlushAll(); });
            Diag.Event("history", "save noted", new { save = name, load = at.History.Label });
        }

        private void OnWarDeclared(IFaction a, IFaction b, DeclareWarAction.DeclareWarDetail d) => Guard("war notice", () => { Notices.OnWarDeclared(a, b, d); Run.OnStance(a, b, true); });
        private void OnPeace(IFaction a, IFaction b, MakePeaceAction.MakePeaceDetail d) => Guard("peace notice", () => { Notices.OnPeace(a, b, d); Run.OnStance(a, b, false); Recorder.OnAccepted("peace", a, b); });
        private void OnAllianceStarted(Kingdom a, Kingdom b) => Guard("alliance notice", () => { Notices.OnAllianceStarted(a, b); Recorder.OnAccepted("alliance", a, b); });
        private void OnAllianceEnded(Kingdom a, Kingdom b) => Guard("alliance notice", () => Notices.OnAllianceEnded(a, b));
        private void OnCallToWarStarted(Kingdom a, Kingdom b, Kingdom c) => Guard("call-to-war notice", () => { Notices.OnCallToWarStarted(a, b, c); Recorder.OnAccepted("call", a, b); });
        private void OnCallToWarEnded(Kingdom a, Kingdom b, Kingdom c) => Guard("call-to-war notice", () => Notices.OnCallToWarEnded(a, b, c));

        private void OnSiegeStarted(SiegeEvent se) => Guard("siege", () => { Notices.OnSiegeStarted(se); Recorder.OnSiegeStarted(se); Run.OnSiege(se, true); });
        private void OnSiegeEnded(SiegeEvent se) => Guard("siege notice", () => { Notices.OnSiegeEnded(se); Run.OnSiege(se, false); });
        private void OnHeroKilled(Hero victim, Hero killer, KillCharacterAction.KillCharacterActionDetail d, bool notify) => Guard("death notice", () => { Notices.OnHeroKilled(victim, killer, d, notify); Run.OnLordKilled(victim, killer, d); });
        private void OnPrisonerReleased(Hero h, PartyBase party, IFaction capturers, EndCaptivityDetail d, bool notify) => Guard("release notice", () => { Notices.OnPrisonerReleased(h, party, capturers, d, notify); Run.OnLordFreed(h, d); });
        private void OnVillageRaided(Village v) => Guard("raid", () => { Notices.OnVillageRaided(v); Recorder.OnVillageRaided(v); });
        private void OnVillageLooted(Village v) => Guard("looting notice", () => { Notices.OnVillageLooted(v); Run.OnVillageLooted(v); });

        private void OnOwnerChanged(Settlement s, bool open, Hero newOwner, Hero oldOwner, Hero capturer, ChangeOwnerOfSettlementAction.ChangeOwnerOfSettlementDetail d)
            => Guard("holding notice", () =>
            {
                Orders.Stirred();
                Notices.OnOwnerChanged(s, open, newOwner, oldOwner, capturer, d);
                Run.OnOwnerChanged(s, newOwner, oldOwner, d);
                Recorder.OnOwnerChanged(s, newOwner, oldOwner, d);
                Garrisons.GarrisonKeeper.OnOwnerChanged(s);
                // the orders' outcomes (0.13): holdings won and lost at their places
                string id = s?.StringId, from = oldOwner?.MapFaction?.StringId, to = newOwner?.MapFaction?.StringId;
                if (id != null && from != to) Background.Post("outcomes: holding", () => Outcomes.OnHolding(id, from, to));
            });

        private void OnArmyCreated(Army a) => Guard("army", () => { Recorder.OnArmyCreated(a); Notices.OnArmyCreated(a); Run.OnArmy(a, true); });
        private void OnArmyDispersed(Army a, Army.ArmyDispersionReason r, bool mine) => Guard("army notice", () => { Notices.OnArmyDispersed(a, r, mine); Run.OnArmy(a, false, r.ToString()); Recorder.OnArmyDispersed(a, r); });
        private void OnPartyJoinedArmy(MobileParty p) { Guard("a lord in an army", () => Orders.JoinedArmy(p)); Guard("army", () => Recorder.OnPartyJoinedArmy(p)); }
        private void OnPartyDestroyed(MobileParty p, PartyBase by) { Orders.Stirred(); Guard("party notice", () => Notices.OnPartyDestroyed(p, by)); }

        private void OnBattleStarted(MapEvent me, PartyBase attacker, PartyBase defender) => Guard("battle", () => { Notices.OnBattleStarted(me, attacker, defender); Recorder.OnBattleStarted(me, attacker, defender); Run.OnBattleStarted(me); PlayerBattles.OnStarted(me); });
        private void OnBattleEnded(MapEvent me) => Guard("battle notice", () => { Notices.OnBattleEnded(me); Run.OnBattleEnded(me); BattleForOutcomes(me); PlayerBattles.OnEnded(me); BattleEnds.OnEnded(me); });
        private void OnClanChangedKingdom(Clan clan, Kingdom from, Kingdom to, TaleWorlds.CampaignSystem.Actions.ChangeKingdomAction.ChangeKingdomActionDetail detail, bool notify)
            => Guard("clan moved", () => { Run.OnClanChangedKingdom(clan, from, to); Recorder.OnClanChangedKingdom(clan, from, to, detail); FallenJoin.OnClanChangedKingdom(clan, from, to, detail); Diplomacy.OnClanChangedKingdom(clan, from, to); Garrisons.GarrisonKeeper.OnClanMoved(); });
        private void OnPrisonerTaken(PartyBase capturer, Hero h) => Guard("prisoner notice", () =>
        {
            Notices.OnPrisonerTaken(capturer, h);
            Run.OnLordTaken(capturer, h);
            if (h == null || !h.IsLord) return;
            string hero = h.StringId, faction = h.MapFaction?.StringId, by = capturer?.MobileParty?.StringId;
            Background.Post("outcomes: capture", () => Outcomes.OnCapture(hero, faction, by));
        });

        /// <summary>A battle with a watched realm's party in it, for its orders' outcomes (0.13): each party's side and losses, the winner.</summary>
        private static void BattleForOutcomes(MapEvent me)
        {
            if (me?.AttackerSide == null || me.DefenderSide == null || (!Bridge.IsSeat(me.AttackerSide.MapFaction) && !Bridge.IsSeat(me.DefenderSide.MapFaction))) return;
            var b = new BattleEnd
            {
                Hours = CampaignTime.Now.ToHours, Place = me.MapEventSettlement?.StringId,
                Kind = me.IsSiegeAssault ? "storm" : me.IsSallyOut ? "sally" : me.IsRaid ? "raid" : me.IsSiegeOutside ? "siege outside" : "field",
                Winner = !me.HasWinner ? "none" : me.WinningSide == TaleWorlds.Core.BattleSideEnum.Attacker ? "attacker" : "defender"
            };
            foreach (MapEventSide side in new[] { me.AttackerSide, me.DefenderSide })
                foreach (MapEventParty mp in side.Parties)
                {
                    if (mp?.Party?.MobileParty == null) continue;
                    b.Parties.Add(new BattleParty
                    {
                        Party = mp.Party.MobileParty.StringId, Faction = mp.Party.MapFaction?.StringId, Side = side == me.AttackerSide ? "attacker" : "defender",
                        Men = mp.Party.NumberOfHealthyMembers, Lost = mp.DiedInBattle.TotalManCount + mp.WoundedInBattle.TotalManCount
                    });
                }
            Background.Post("outcomes: battle", () => Outcomes.OnBattle(b));
        }

        private void OnDecisionAdded(KingdomDecision d, bool involved) => Guard("realm vote", () => { Notices.OnDecisionAdded(d, involved); Recorder.OnDecisionAdded(d, involved); });
        private void OnDecisionConcluded(KingdomDecision d, DecisionOutcome o, bool involved) => Guard("realm vote", () => { Notices.OnDecisionConcluded(d, o, involved); Recorder.OnDecisionConcluded(d, o, involved); Diplomacy.OnConcluded(d, o); });
        private void OnPeaceOffered(IFaction f, int amount, int days) => Guard("peace offer", () => { Notices.OnPeaceOfferedToPlayer(f, amount, days); Recorder.OnPeaceOffered(f, amount, days); });

        private void OnSettlementEntered(MobileParty p, Settlement s, Hero h) => Guard("settlement", () => { Recorder.OnSettlementEntered(p, s, h); Garrisons.GarrisonKeeper.OnEntered(p, s); });
        private void OnSettlementLeft(MobileParty p, Settlement s) => Guard("settlement", () => Recorder.OnSettlementLeft(p, s));
        private void OnConversationEnded(IEnumerable<CharacterObject> chars)
        {
            Guard("conversation", () => Recorder.OnConversationEnded(chars));
            Guard("the ruler's own orders after a talk", Orders.AfterTalk);
        }
    }
}
