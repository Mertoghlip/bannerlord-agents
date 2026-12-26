using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.MapEvents;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace BannerlordAgents
{
    /// <summary>
    /// The battle recorder (0.34.0, docs/BATTLE-DISCOVERY.md): a read-only record of a battle the player fights in a scene, for the discovery of
    /// in-battle command. Attached by SubModule.OnMissionBehaviorInitialize only when settings.txt has battle_record = on, in a campaign battle the
    /// player is in. It never gives an order, never changes the AI and never touches the campaign: it reads formations, the team AI's tactic and the
    /// formations' behaviours in the safe moment of each frame (OnMissionTick, when the soldiers' parallel update is not running), listens to the
    /// order events the game raises, and hands plain records to the helper, which writes battle-(time).jsonl into the campaign's data folder.
    /// Started in EarlyStart (in 1.4.8 a behaviour added in OnMissionBehaviorInitialize never gets OnBehaviorInitialize).
    /// </summary>
    internal sealed class BattleRecorder : MissionLogic
    {
        // the team AI's current tactic and its options are private in 1.4.8 (TeamAIComponent._currentTactic, _availableTactics): read by field, never patched
        private static readonly AccessTools.FieldRef<TeamAIComponent, TacticComponent> CurrentTacticRef = TryRef<TacticComponent>("_currentTactic");
        private static readonly AccessTools.FieldRef<TeamAIComponent, List<TacticComponent>> OptionsRef = TryRef<List<TacticComponent>>("_availableTactics");

        /// <summary>The recorder's budget on the game's thread: a frame written, and any game frame between (ms). Over it: an alarm and a count.</summary>
        public const double FrameBudgetMs = 2.0, TickBudgetMs = 0.5;
        /// <summary>Most soldiers in a frame's sample, rays a frame, and the distance under which an enemy formation counts as seen without a ray (m).</summary>
        private const int AgentSample = 300, RayBudget = 48;
        private const float SeenNear = 40f, EyeHeight = 1.7f, BodyHeight = 1.2f, ContactGap = 15f, ContactRearm = 40f;

        private readonly int _mainThread = Thread.CurrentThread.ManagedThreadId;
        private readonly Stopwatch _sw = new Stopwatch();
        private readonly ConcurrentQueue<BattleEvent> _events = new ConcurrentQueue<BattleEvent>();
        private readonly List<Team> _teams = new List<Team>();
        private readonly Dictionary<Team, int> _teamIndex = new Dictionary<Team, int>();
        private readonly Dictionary<Team, TacticComponent> _lastTactic = new Dictionary<Team, TacticComponent>();
        private readonly Dictionary<Formation, BehaviorComponent> _lastBehavior = new Dictionary<Formation, BehaviorComponent>();
        private readonly Dictionary<string, int[]> _losses = new Dictionary<string, int[]>();
        private readonly Dictionary<Formation, float[]> _men = new Dictionary<Formation, float[]>();
        private readonly HashSet<string> _routing = new HashSet<string>();
        private readonly HashSet<string> _contact = new HashSet<string>();
        private readonly List<double> _frameMs = new List<double>();
        private readonly List<Formation> _live = new List<Formation>();
        private bool _started, _finished, _subscribed;
        private double _nextFrame, _tickMax;
        // 0.34.1: the ground's survey (a little a frame), the castle's and siege's objects as last seen, each team's tactic stage, the game's announced result
        private BattleGroundSurvey _survey;
        private int _ways;
        private double _longestWay;
        private readonly List<MissionObject> _objects = new List<MissionObject>();
        private readonly Dictionary<MissionObject, BattleObjectRow> _objectWas = new Dictionary<MissionObject, BattleObjectRow>();
        private readonly Dictionary<Team, string> _stageWas = new Dictionary<Team, string>();
        private string _result;
        /// <summary>The survey's time a game frame (ms): kept apart from the recorder's own budget, and reported in the ground record.</summary>
        public const double SurveyBudgetMs = 0.3;
        private int _frames, _eventsWritten, _orders, _tacticChanges, _behaviorChanges, _overBudget, _rays;
        // ontology:begin recorder-strikers
        // the losses by striker since the last frame; the men whose last hit from another was a siege engine's shot; the soldiers I fell as (my shots may still
        // land); the time spent hearing of hits and losses since the last tick (Stopwatch ticks), and the battle time of the last loss
        private readonly BattleStrikerCount _by = new BattleStrikerCount();
        private readonly HashSet<Agent> _engineHit = new HashSet<Agent>();
        private readonly HashSet<Agent> _fellAsMe = new HashSet<Agent>();
        private long _heard;
        private double _fellAt;
        // ontology:end recorder-strikers
        // ontology:begin recorder-counts
        /// <summary>How long after the start of one count the next is due (seconds of battle time), and the counting's time in each game frame used for it (ms).</summary>
        public const double CountEverySeconds = 5.0, CountBudgetMs = 0.3;
        // the count; the men it looks through (its own copy is made from this list), each formation's id, whether both armies have stood on the field, and when
        // this frame's time for counting is used up (Stopwatch ticks); the game's own keeper of the men still to come
        private readonly BattleKitCount<Agent> _count = new BattleKitCount<Agent>(CountEverySeconds);
        private readonly List<Agent> _onField = new List<Agent>();
        private readonly Dictionary<Formation, string> _ids = new Dictionary<Formation, string>();
        private bool _bothStood;
        private long _countUntil;
        private IBattleMissionAgentSpawnLogic _spawn;
        // what the count asks with, made once and not in every game frame
        private readonly Func<IReadOnlyList<Agent>> _askField;
        private readonly Func<Agent, KeyValuePair<string, BattleKit>?> _askMan;
        private readonly Func<bool> _askTime;

        internal BattleRecorder()
        {
            _askField = OnField;
            _askMan = Kit;
            _askTime = () => Stopwatch.GetTimestamp() < _countUntil;
        }
        // ontology:end recorder-counts
        // ontology:begin recorder-ground
        // a castle is fought over (a siege, or a sally out of one); the garrison comes out or a relief strikes the camp; what is needed to read the map's files; the
        // ground's record, surveyed and waiting to be written; the castle's and siege's objects that take part, once that is settled: their rows for that record,
        // and for each object the row it stands under (a wall section's pieces share one)
        private bool _castle, _sallyOut, _settled;
        private BattleGroundSurvey.MapAsk _mapAsk;
        private BattleGroundScan _ground;
        private List<BattleObjectRow> _objectRows;
        private readonly Dictionary<MissionObject, BattleObjectRow> _standsUnder = new Dictionary<MissionObject, BattleObjectRow>();
        // ontology:end recorder-ground

        /// <summary>From SubModule.OnMissionBehaviorInitialize: a recorder for a campaign battle the player is in, when battle_record is on.</summary>
        public static void Attach(Mission mission)
        {
            try
            {
                if (!Settings.BattleRecord || mission == null || Campaign.Current == null || MapEvent.PlayerMapEvent == null) return;
                if (mission.CombatType != Mission.MissionCombatType.Combat) return;
                mission.AddMissionBehavior(new BattleRecorder());
                Diag.Event("battle", "recorder attached", new { scene = mission.SceneName });
            }
            catch (Exception e) { Diag.Error("attaching the battle recorder", e); }
        }

        public override void EarlyStart()
        {
            try
            {
                // teams exist (MissionCombatantsLogic.OnBehaviorInitialize) and have their team AI (its EarlyStart ran before ours); soldiers come later
                foreach (Team t in Mission.Teams)
                {
                    if (t.Side == BattleSideEnum.None) continue;
                    _teamIndex[t] = _teams.Count;
                    _teams.Add(t);
                    t.OnOrderIssued += OnOrderIssued;
                }
                _subscribed = true;
            }
            catch (Exception e) { Diag.Error("starting the battle recorder", e); }
        }

        public override void OnMissionTick(float dt)
        {
            if (_finished) return;
            long t0 = Stopwatch.GetTimestamp();
            try
            {
                if (!_started)
                {
                    if (!AnySoldiers()) return;
                    Start();
                }
                // ontology:begin recorder-ground
                if (_survey != null || _ground != null)
                {
                    if (_survey != null && _survey.Step(SurveyBudgetMs)) { _ground = _survey.Result; _ways = _survey.Ways; _longestWay = _survey.LongestWay; _survey = null; }
                    if (_ground != null && Settled()) WriteGround();
                    t0 = Stopwatch.GetTimestamp();   // the survey's time is its own (SurveyBudgetMs), not the recorder's budget
                }
                // ontology:end recorder-ground
                // ontology:begin recorder-strikers
                t0 -= _heard;   // what hearing of hits and losses took since the last tick counts towards this one's time
                _heard = 0;
                // ontology:end recorder-strikers
                PollChanges();
                if (Mission.CurrentTime >= _nextFrame)
                {
                    _nextFrame = Mission.CurrentTime + 1.0 / Settings.BattleRecordHz;
                    // ontology:begin recorder-strikers
                    FrameTook(WriteFrame(t0));
                    // ontology:end recorder-strikers
                }
                else
                {
                    // ontology:begin recorder-counts
                    Count(t0);
                    // ontology:end recorder-counts
                    double ms = Ms(t0);
                    if (ms > _tickMax) _tickMax = ms;
                    if (ms > TickBudgetMs)
                    {
                        _overBudget++;
                        Diag.Alarm("battle_recorder_slow", "The battle recorder took " + ms.ToString("0.00") + " ms on the game's thread between frames (budget " + TickBudgetMs + " ms).", false, new { ms });
                    }
                }
                FlushEvents();
            }
            catch (Exception e) { Diag.Error("the battle recorder", e); }
        }

        public override void OnDeploymentFinished()
        {
            Queue(new BattleEvent { What = "deployment_end", Text = "the player's deployment ended; the AI is ticking" });
        }

        public override void OnAgentRemoved(Agent affected, Agent affector, AgentState state, KillingBlow blow)
        {
            // ontology:begin recorder-strikers
            long t0 = Stopwatch.GetTimestamp();
            bool engine = affected != null && _engineHit.Remove(affected);   // first of all: whoever is gone is not kept
            // ontology:end recorder-strikers
            try
            {
                if (affected == null || !affected.IsHuman || affected.Team == null || !_teamIndex.TryGetValue(affected.Team, out int team)) return;
                string id = affected.Formation != null ? Id(team, affected.Formation) : "t" + team + "fx";
                if (!_losses.TryGetValue(id, out int[] l)) _losses[id] = l = new int[3];
                // ontology:begin recorder-strikers
                _fellAt = Tm();
                if (state == AgentState.Killed || state == AgentState.Unconscious) _by.Fell(id, Striker(affected, affector, engine));
                // ontology:end recorder-strikers
                if (state == AgentState.Killed) l[0]++;
                else if (state == AgentState.Unconscious) l[1]++;
                else l[2]++;
            }
            catch (Exception e) { Diag.Swallowed("the battle recorder's losses", e); }
            // ontology:begin recorder-strikers
            finally { _heard += Stopwatch.GetTimestamp() - t0; }
            // ontology:end recorder-strikers
        }

        // ontology:begin recorder-strikers
        /// <summary>
        /// The game's first word of a loss, before any behaviour hears OnAgentRemoved: there a camera mod may already have made another soldier the player's.
        /// Only a soldier I fall as is remembered; one I left alive fights on by himself, and the men he strikes down are his formation's.
        /// </summary>
        public override void OnEarlyAgentRemoved(Agent affectedAgent, Agent affectorAgent, AgentState agentState, KillingBlow blow)
        {
            if (affectedAgent != null && affectedAgent == Mission.MainAgent) _fellAsMe.Add(affectedAgent);
        }

        /// <summary>
        /// Every hit, as the game announces it just before it takes a man off: only here does it say whether a siege engine's shot dealt it. A man's last hit
        /// from another counts, as in the game's own rule for a man who then dies of a fall; a horse with no rider is nobody there.
        /// </summary>
        public override void OnScoreHit(Agent affectedAgent, Agent affectorAgent, WeaponComponentData attackerWeapon, bool isBlocked, bool isSiegeEngineHit, in Blow blow, in AttackCollisionData collisionData, float damagedHp, float hitDistance, float shotDifficulty)
        {
            long t0 = Stopwatch.GetTimestamp();
            if (!isBlocked && affectedAgent != null && affectorAgent != null && affectorAgent != affectedAgent)
            {
                if (isSiegeEngineHit) { if (affectedAgent.IsHuman) _engineHit.Add(affectedAgent); }
                else if (_engineHit.Contains(affectedAgent) && Person(affectorAgent) != null) _engineHit.Remove(affectedAgent);
            }
            _heard += Stopwatch.GetTimestamp() - t0;
        }

        /// <summary>The man behind a blow: a horse stands for its rider, and is nobody when it has none.</summary>
        private static Agent Person(Agent affector) => affector.IsHuman ? affector : affector.IsMount ? affector.RiderAgent : null;

        /// <summary>Who struck this man down, by the recording's names. A man the game names as his own striker (a fall) has none.</summary>
        private string Striker(Agent affected, Agent affector, bool engine)
        {
            try
            {
                Agent by = affector == null ? null : Person(affector);
                int team = -1;
                bool known = by != null && by != affected && by.Team != null && _teamIndex.TryGetValue(by.Team, out team);
                bool me = known && (by == Mission.MainAgent || _fellAsMe.Contains(by));
                return BattleStrikers.Name(known, me, engine, !known ? null : by.Team.Side == BattleSideEnum.Attacker ? "attacker" : "defender",
                    !known ? null : by.Formation != null ? Id(team, by.Formation) : "t" + team + "fx");
            }
            catch (Exception e) { Diag.Swallowed("the battle recorder's striker", e); return BattleStrikers.Unknown; }
        }
        // ontology:end recorder-strikers

        /// <summary>The game announces the battle's result (0.34.1: the result is taken here, not from what the mission holds when it ends).</summary>
        public override void OnMissionResultReady(MissionResult missionResult)
        {
            try
            {
                _result = Describe(missionResult);
                if (_result != null) Queue(new BattleEvent { What = "result", Text = _result });
            }
            catch (Exception e) { Diag.Swallowed("the battle recorder's result", e); }
        }

        private static string Describe(MissionResult r)
            => r == null ? null : r.PlayerVictory ? "player won" : r.PlayerDefeated ? "player lost" : r.EnemyRetreated ? "enemy retreated" : r.BattleState.ToString();

        protected override void OnEndMission() => Finish("battle ended");
        public override void OnMissionStateFinalized() => Finish("battle closed");
        public override void OnRemoveBehavior() { Finish("recorder removed"); base.OnRemoveBehavior(); }

        // ---------------------------------------------------------------- start

        private bool AnySoldiers()
        {
            foreach (Team t in _teams) if (t.ActiveAgents.Count > 0) return true;
            return false;
        }

        private void Start()
        {
            _started = true;
            MapEvent me = MapEvent.PlayerMapEvent;
            var h = new BattleHeader
            {
                Wall = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss.fffzzz"),
                Hours = CampaignTime.Now.ToHours,
                Date = Text.When(CampaignTime.Now.ToHours),
                Scene = Mission.SceneName,
                Generated = Mission.SceneName != null && Mission.SceneName.StartsWith("scn_generated", StringComparison.OrdinalIgnoreCase),
                Siege = Mission.IsSiegeBattle,
                Hz = Settings.BattleRecordHz,
                Load = Bridge.History?.Label,
                Run = Run.Current?.Id
            };
            if (me != null)
            {
                h.Kind = me.IsSiegeAssault ? "storm" : me.IsSallyOut ? "sally" : me.IsRaid ? "raid" : me.IsSiegeOutside ? "siege outside" : me.IsHideoutBattle ? "hideout" : "field";
                h.Place = me.MapEventSettlement != null ? Names.Settlement(me.MapEventSettlement) : null;
            }
            foreach (Team t in _teams)
            {
                var row = new BattleTeamRow
                {
                    Team = _teamIndex[t],
                    Side = t.Side == BattleSideEnum.Attacker ? "attacker" : "defender",
                    Role = t == Mission.PlayerTeam ? "player" : t == Mission.PlayerAllyTeam ? "ally" : "enemy",
                    Men = t.ActiveAgents.Count,
                    Ai = t.TeamAI?.GetType().Name
                };
                try
                {
                    var side = me?.GetMapEventSide(t.Side);
                    row.Realm = side?.LeaderParty?.MapFaction?.Name?.ToString();
                }
                catch (Exception e) { Diag.Swallowed("the battle recorder's realm of a side", e); }
                Agent g = t.GeneralAgent;
                if (g != null)
                {
                    row.General = g.Name;
                    row.Tactics = g.Character?.GetSkillValue(DefaultSkills.Tactics) ?? -1;
                }
                if (t.TeamAI != null && OptionsRef != null)
                {
                    List<TacticComponent> options = OptionsRef(t.TeamAI);
                    if (options != null)
                    {
                        row.TacticOptions = new List<string>();
                        foreach (TacticComponent o in options) row.TacticOptions.Add(o.GetType().Name);
                    }
                }
                h.Teams.Add(row);
            }
            Edge(h, out float minX, out float minY, out float maxX, out float maxY);
            if (Settings.BattleGround && h.Boundary != null && Mission.Scene != null) _survey = new BattleGroundSurvey(Mission, minX, minY, maxX, maxY);
            foreach (MissionObject o in Mission.MissionObjects)
                if (o is CastleGate || o is WallSegment || o is SiegeWeapon) _objects.Add(o);
            // ontology:begin recorder-ground
            _castle = Mission.IsSiegeBattle || Mission.IsSallyOutBattle;
            _sallyOut = Mission.GetMissionBehavior<SallyOutMissionController>() != null;   // a relief's battle has one too, and counts as a siege
            if (_survey != null) _mapAsk = AskForMap(h, minX, minY, maxX, maxY);
            // ontology:end recorder-ground
            string dir = Paths.Data(Bridge.CampaignId);
            DateTime wall = DateTime.Now;
            Background.Post("the battle recorder's start", () =>
            {
                string path = BattleLog.Start(dir, h, wall);
                Diag.Event("battle", "recording", new { file = System.IO.Path.GetFileName(path), scene = h.Scene, kind = h.Kind, generated = h.Generated });
            });
            // ontology:begin recorder-ground
            // the map's files are read right away, beside the survey, so that this is over as early in the battle as can be; no game frame waits for them
            BattleGroundSurvey.MapAsk ask = _mapAsk;
            if (ask != null) Background.Post("the battle recorder's map files", () => BattleGroundSurvey.ReadFiles(ask));
            // ontology:end recorder-ground
        }

        /// <summary>The battle's edge (the game's boundary), and its corners for the ground's survey.</summary>
        private void Edge(BattleHeader h, out float minX, out float minY, out float maxX, out float maxY)
        {
            minX = minY = float.MaxValue; maxX = maxY = float.MinValue;
            try
            {
                foreach (KeyValuePair<string, ICollection<Vec2>> b in Mission.Boundaries)
                {
                    if (b.Value == null || b.Value.Count < 3) continue;
                    h.BoundaryName = b.Key;
                    h.Boundary = new List<float>();
                    foreach (Vec2 p in b.Value)
                    {
                        h.Boundary.Add(R1(p.x)); h.Boundary.Add(R1(p.y));
                        minX = Math.Min(minX, p.x); minY = Math.Min(minY, p.y); maxX = Math.Max(maxX, p.x); maxY = Math.Max(maxY, p.y);
                    }
                    break;
                }
            }
            catch (Exception e) { h.Boundary = null; Diag.Swallowed("the battle recorder's edge", e); }
        }

        // ontology:begin recorder-ground
        // ---------------------------------------------------------------- the ground and what stands on it

        /// <summary>
        /// What the helper needs to read the map's files: names and folders the game holds in its managed lists, the corners the survey uses, the game's height at
        /// a few places to check them by, and the ground that is shut. Which walls are breached was settled before the first frame (SiegeMissionPreparationHandler).
        /// </summary>
        private BattleGroundSurvey.MapAsk AskForMap(BattleHeader h, float minX, float minY, float maxX, float maxY)
        {
            var ask = new BattleGroundSurvey.MapAsk
            {
                Scene = h.Scene, Edge = h.Boundary, Castle = _castle,
                MinX = Math.Round((double)minX, 1), MinY = Math.Round((double)minY, 1), MaxX = Math.Round((double)maxX, 1), MaxY = Math.Round((double)maxY, 1)
            };
            try
            {
                ask.Levels = Mission.SceneLevels;
                ask.AllMods = BasePath.Name + "Modules/";
                foreach (TaleWorlds.ModuleManager.ModuleInfo m in TaleWorlds.ModuleManager.ModuleHelper.GetActiveModules()) ask.Mods.Add(m.FolderPath);
            }
            catch (Exception e) { Diag.Swallowed("the battle recorder's search for the map", e); }
            BattleGroundSurvey.AskHeights(Mission.Scene, ask);
            if (_castle) ask.Shut = BattleGroundSurvey.ShutGround(_objects, ask.Joined = new HashSet<int>());
            return ask;
        }

        /// <summary>
        /// The ground's line, written by the helper once the survey is whole and it is known which machines take part. The helper has read the map's files by then,
        /// since it does its work in turn. As the battle closes this is called as well, for a ground that was still waiting for the machines: then it goes without
        /// them.
        /// </summary>
        private void WriteGround()
        {
            BattleGroundScan g = _ground;
            List<BattleObjectRow> rows = _objectRows;
            BattleGroundSurvey.MapAsk ask = _mapAsk;
            _ground = null;
            int ways = _ways;
            double longest = _longestWay;
            Background.Post("the battle recorder's ground", () =>
            {
                g.Objects = rows;
                try { g.Keep(ask.Map, ask.Why, ask.Edge); }
                catch (Exception e) { Diag.Swallowed("the battle recorder's map", e); g.Fault = "keeping what the map's files hold failed: " + e.GetType().Name; }   // the survey still goes out
                ask.Map = null;
                BattleLog.Add(g);
                Diag.Event("battle", "ground surveyed", new { points = g.Points, ms = g.Ms, frames = g.Frames, places = g.Places?.Count ?? 0, objects = g.Objects?.Count ?? 0, source = g.Source, woods = g.Woods, trees = (g.Trees?.Count ?? 0) / 2, files_ms = ask.TookMs, ways, longest_way_ms = longest, fault = g.Fault });
            });
        }

        /// <summary>
        /// Who takes part among the castle's and siege's objects, found out once: in a battle for a castle when the placing is over, since until then ladders and
        /// towers, and engines, are still chosen; elsewhere at once. True when it is settled.
        /// </summary>
        private bool Settled()
        {
            if (_settled) return true;
            if (_castle && Mission.Mode == MissionMode.Deployment) return false;
            _settled = true;
            var rows = new List<KeyValuePair<BattleObjectRow, bool>>();
            for (int k = 0; k < _objects.Count; k++)
            {
                BattleObjectRow r = BattleGroundSurvey.Describe(_objects[k], k);
                if (r == null) continue;
                Vec3? section = BattleGroundSurvey.SectionPlace(_objects[k]);
                if (section != null) { r.X = R1(section.Value.x); r.Y = R1(section.Value.y); r.Z = R1(section.Value.z); }
                rows.Add(new KeyValuePair<BattleObjectRow, bool>(r, BattleGroundSurvey.Idle(_objects[k], _sallyOut)));
                _objectWas[_objects[k]] = r;
            }
            var stands = new Dictionary<BattleObjectRow, BattleObjectRow>();
            _objectRows = BattleObjects.Tidy(rows, _castle, stands);
            foreach (MissionObject o in _objects)
                if (_objectWas.TryGetValue(o, out BattleObjectRow r) && stands.TryGetValue(r, out BattleObjectRow under)) _standsUnder[o] = under;
            return true;
        }
        // ontology:end recorder-ground

        // ---------------------------------------------------------------- every frame: what changed

        /// <summary>The team AI's tactic and each formation's behaviour, every frame (cheap: a field and a property each); a change is an event.</summary>
        private void PollChanges()
        {
            foreach (Team t in _teams)
            {
                int ti = _teamIndex[t];
                if (t.TeamAI != null && CurrentTacticRef != null)
                {
                    TacticComponent now = CurrentTacticRef(t.TeamAI);
                    _lastTactic.TryGetValue(t, out TacticComponent was);
                    if (!ReferenceEquals(now, was))
                    {
                        _lastTactic[t] = now;
                        _tacticChanges++;
                        var e = new BattleEvent { What = "tactic", Team = ti, From = was?.GetType().Name, To = now?.GetType().Name };
                        try
                        {
                            // what the team AI weighs (its own cached figures, read only if still fresh)
                            e.Text = "remaining power ratio " + t.QuerySystem.RemainingPowerRatio.ToString("0.00") + ", total power ratio " + t.QuerySystem.TotalPowerRatio.ToString("0.00");
                        }
                        catch (Exception x) { Diag.Swallowed("the battle recorder's tactic context", x); }
                        Queue(e);
                    }
                }
                foreach (Formation f in t.FormationsIncludingSpecialAndEmpty)
                {
                    if (f.CountOfUnits == 0) continue;
                    BehaviorComponent now = f.AI?.ActiveBehavior;
                    _lastBehavior.TryGetValue(f, out BehaviorComponent was);
                    if (ReferenceEquals(now, was)) continue;
                    _lastBehavior[f] = now;
                    _behaviorChanges++;
                    Queue(new BattleEvent
                    {
                        What = "behavior", Team = ti, Formations = new List<string> { Id(ti, f) },
                        From = was?.GetType().Name, To = now?.GetType().Name, Weights = Weights(f), Text = f.IsAIControlled ? "ai" : "player"
                    });
                }
            }
        }

        // ---------------------------------------------------------------- a frame

        private double WriteFrame(long t0)
        {
            var fr = new BattleFrame { N = ++_frames, T = Tm() };
            int tidied = GC.CollectionCount(0);
            Func<Vec3, bool> wall = _castle ? Battle.BattleSiege.Walls : null;
            // ontology:begin recorder-counts
            fr.ToCome = ToCome();
            fr.Count = _count.Take();
            // ontology:end recorder-counts
            // one pass over the soldiers: morale and runners by formation, and a thin sample of positions
            _men.Clear();
            var agents = Mission.Agents;
            int humans = 0;
            foreach (Agent a in agents) if (a.IsHuman) humans++;
            int every = Math.Max(1, humans / AgentSample), k = 0;
            fr.A = new List<float>(Math.Min(humans, AgentSample + 8) * 3);
            fr.Az = new List<float>(Math.Min(humans, AgentSample + 8));
            foreach (Agent a in agents)
            {
                if (!a.IsHuman || a.Team == null || !_teamIndex.TryGetValue(a.Team, out int ti)) continue;
                Formation f = a.Formation;
                if (f != null)
                {
                    if (!_men.TryGetValue(f, out float[] m)) _men[f] = m = new float[4];
                    m[0] += a.GetMorale(); m[1]++;
                    if (wall != null && wall(a.Position)) m[3]++;
                    if (a.IsRunningAway) m[2]++;
                }
                if (k++ % every == 0)
                {
                    Vec3 p = a.Position;
                    fr.A.Add(R1(p.x)); fr.A.Add(R1(p.y)); fr.A.Add(ti);
                    fr.Az.Add(R1(p.z));
                }
            }
            _live.Clear();
            foreach (Team t in _teams)
            {
                int ti = _teamIndex[t];
                _lastTactic.TryGetValue(t, out TacticComponent tac);
                string stage = tac == null ? null : BattleGroundSurvey.Stage(tac);
                fr.Teams.Add(new BattleTeamState { Team = ti, Tactic = tac?.GetType().Name, Stage = stage, Men = t.ActiveAgents.Count });
                _stageWas.TryGetValue(t, out string stageWas);
                if (stage != stageWas)
                {
                    _stageWas[t] = stage;
                    if (stage != null) Queue(new BattleEvent { What = "stage", Team = ti, From = stageWas, To = stage, Text = tac.GetType().Name });
                }
                foreach (Formation f in t.FormationsIncludingSpecialAndEmpty)
                {
                    if (f.CountOfUnits == 0) continue;
                    _live.Add(f);
                    fr.F.Add(Row(ti, f));
                }
            }
            // ontology:begin recorder-strikers
            LossesLeft(fr);   // losses of formations now empty still go out, under their id
            // ontology:end recorder-strikers
            Contacts(fr);
            Objects();
            fr.Sight = Sight(fr, out int rays);
            fr.Rays = rays;
            _rays += rays;
            double ms = Ms(t0);
            fr.Ms = R2(ms);
            _tidied = GC.CollectionCount(0) != tidied;
            if (_tidied) fr.Gc = true;
            Background.Post("the battle recorder's frame", () => BattleLog.Add(fr));
            return ms;
        }

        // ontology:begin recorder-strikers
        /// <summary>The losses no row has taken yet (a formation now empty, men in no formation), each under its id with slot -1.</summary>
        private void LossesLeft(BattleFrame fr)
        {
            foreach (KeyValuePair<string, int[]> l in _losses)
                fr.F.Add(new BattleFormationRow { Id = l.Key, Team = TeamOf(l.Key), Slot = -1, Killed = l.Value[0], Wounded = l.Value[1], Fled = l.Value[2], By = _by.Take(l.Key) });
            _losses.Clear();
        }

        /// <summary>
        /// As the battle closes: the men lost after the last frame, and a count no frame has taken, in one last frame that holds nothing else. From the recorder's
        /// own numbers; the game is asked nothing (its behaviours hear of the end before it clears the soldiers away, and it announces none of the survivors as
        /// removed).
        /// </summary>
        private void WriteLastLosses()
        {
            // ontology:begin recorder-counts
            // a count still running is dropped, and one no frame has taken yet comes along, or makes a last frame of its own
            _count.End(Tm());
            BattleCountRow count = _count.Take();
            if (_losses.Count == 0 && count == null) return;
            // ontology:end recorder-counts
            long t0 = Stopwatch.GetTimestamp() - _heard;
            _heard = 0;
            // ontology:begin recorder-counts
            var fr = new BattleFrame { N = ++_frames, T = _losses.Count > 0 ? _fellAt : count.To, Count = count };   // the men still to come stay not known
            // ontology:end recorder-counts
            LossesLeft(fr);
            double ms = Ms(t0);
            fr.Ms = R2(ms);
            Background.Post("the battle recorder's last losses", () => BattleLog.Add(fr));
            FrameTook(ms);
        }

        private bool _tidied;

        /// <summary>A written frame's time on the game's thread: kept for the end's figures, and an alarm when over the limit.</summary>
        private void FrameTook(double ms)
        {
            _frameMs.Add(ms);
            Diag.Sample("battle recorder frame ms", ms);
            bool tidied = _tidied;
            _tidied = false;
            if (!BattleBudget.Over(ms, FrameBudgetMs, tidied)) return;
            _overBudget++;
            Diag.Alarm("battle_recorder_slow", "The battle recorder took " + ms.ToString("0.00") + " ms on the game's thread for one frame (budget " + FrameBudgetMs + " ms).", false, new { ms });
        }
        // ontology:end recorder-strikers

        // ontology:begin recorder-counts
        // ---------------------------------------------------------------- what the men have, and the men still to come

        /// <summary>
        /// The count's turn in a game frame without a snapshot: at most CountBudgetMs, and it ends a little before the recorder's whole time in this frame
        /// (TickBudgetMs) is used up. t0: when that time began.
        /// </summary>
        private void Count(long t0)
        {
            try
            {
                if (!_bothStood && !(_bothStood = BothStand())) return;
                _countUntil = Math.Min(Stopwatch.GetTimestamp() + Ticks(CountBudgetMs), t0 + Ticks(TickBudgetMs * 0.9));
                _count.Tick(Tm(), _askField, _askMan, _askTime);
                _onField.Clear();   // the count holds its own copy
            }
            catch (Exception e) { Diag.Swallowed("the battle recorder's count", e); }
        }

        private bool BothStand()
        {
            bool attacker = false, defender = false;
            foreach (Team t in _teams)
            {
                if (t.ActiveAgents.Count == 0) continue;
                if (t.Side == BattleSideEnum.Attacker) attacker = true; else defender = true;
            }
            return attacker && defender;
        }

        /// <summary>All men on the field now, asked as a count begins.</summary>
        private IReadOnlyList<Agent> OnField()
        {
            _onField.Clear();
            try { foreach (Agent a in Mission.Agents) if (a.IsHuman) _onField.Add(a); }
            catch (Exception e) { Diag.Swallowed("the battle recorder's men to count", e); throw; }   // the count is then marked as not known
            return _onField;
        }

        /// <summary>
        /// A man's formation and what he has, from the game's own managed records alone. He may have fallen since the count began, and the engine's part of him
        /// may be gone: he is asked nothing that reads the engine's memory (his state, his flags, his place). The game takes a man who falls or flees out of his
        /// formation at once, so one without a formation is left out.
        /// </summary>
        private KeyValuePair<string, BattleKit>? Kit(Agent a)
        {
            try { return KitOf(a); }
            catch (Exception e) { Diag.Swallowed("the battle recorder's look at a man", e); throw; }   // the count leaves him out
        }

        private KeyValuePair<string, BattleKit>? KitOf(Agent a)
        {
            Formation f = a.Formation;
            if (f == null) return null;
            if (!_ids.TryGetValue(f, out string id))
            {
                if (f.Team == null || !_teamIndex.TryGetValue(f.Team, out int ti)) return null;
                _ids[f] = id = Id(ti, f);
            }
            var kit = new BattleKit { Mounted = a.MountAgent != null, Step = a.Character?.GetBattleTier() ?? BattleKitRow.NotKnown };
            MissionEquipment has = a.Equipment;
            for (EquipmentIndex i = EquipmentIndex.WeaponItemBeginSlot; i < EquipmentIndex.NumAllWeaponSlots; i++)
            {
                MissionWeapon w = has[i];
                if (w.Item == null) continue;
                switch (w.Item.ItemType)
                {
                    case ItemObject.ItemTypeEnum.Arrows:
                    case ItemObject.ItemTypeEnum.Bolts: kit.Arrows += w.Amount; break;
                    case ItemObject.ItemTypeEnum.Bow:
                    case ItemObject.ItemTypeEnum.Crossbow: kit.Bow = true; kit.Arrows += w.Ammo; break;   // the one already on the string or in the crossbow
                    case ItemObject.ItemTypeEnum.Shield: kit.Shield = true; break;
                    case ItemObject.ItemTypeEnum.Polearm: kit.Spear = true; break;
                    case ItemObject.ItemTypeEnum.Thrown: kit.Javelins += w.Amount; break;
                }
            }
            if (kit.Bow && kit.Arrows > 0 && a.IsActive() && a.IsAIControlled) kit.Sight = (int)a.GetLastTargetVisibilityState();
            return new KeyValuePair<string, BattleKit>(id, kit);
        }

        /// <summary>
        /// By side, the men not on the field yet whom the game would still send in: the game's own number, and those of its first men who don't stand there yet.
        /// Not known where the battle has no such keeper (a keep's hall, a hideout). Plain managed numbers; the engine is asked nothing.
        /// </summary>
        private Dictionary<string, int> ToCome()
        {
            int attacker = BattleKitRow.NotKnown, defender = BattleKitRow.NotKnown;
            try
            {
                if (_spawn == null) _spawn = Mission?.GetMissionBehavior<IBattleMissionAgentSpawnLogic>();
                if (_spawn != null) { attacker = Left(_spawn.AttackerActivePhase); defender = Left(_spawn.DefenderActivePhase); }
            }
            catch (Exception e) { Diag.Swallowed("the battle recorder's men still to come", e); }
            return new Dictionary<string, int> { ["attacker"] = attacker, ["defender"] = defender };
        }

        private static int Left(MissionSpawnPhase p) => p == null ? BattleKitRow.NotKnown : Math.Max(0, p.InitialSpawnNumber + p.RemainingSpawnNumber);
        // ontology:end recorder-counts

        private BattleFormationRow Row(int ti, Formation f)
        {
            string id = Id(ti, f);
            Vec2 pos = f.CachedAveragePosition, dir = f.Direction;
            ref readonly MovementOrder mo = ref f.GetReadonlyMovementOrderReference();
            var r = new BattleFormationRow
            {
                Id = id, Team = ti, Slot = (int)f.FormationIndex, Class = f.RepresentativeClass.ToString(), Men = f.CountOfUnits,
                X = R1(pos.x), Y = R1(pos.y), Dx = R2(dir.x), Dy = R2(dir.y), W = R1(f.Width), D = R1(f.Depth),
                Arrangement = f.ArrangementOrder.OrderEnum.ToString(), Move = mo.OrderEnum.ToString(), Facing = f.FacingOrder.OrderEnum.ToString(),
                Firing = f.FiringOrder.OrderEnum.ToString(), Form = f.FormOrder.OrderEnum.ToString(), Ai = f.IsAIControlled,
                Captain = f.Captain?.Name
            };
            if (mo.OrderEnum == MovementOrder.MovementOrderEnum.Move)
            {
                Vec2 o = f.OrderPosition;
                r.Tx = R1(o.x); r.Ty = R1(o.y);
            }
            Formation target = mo.TargetFormation ?? f.TargetFormation;
            if (target != null && target.Team != null && _teamIndex.TryGetValue(target.Team, out int tt)) r.Target = Id(tt, target);
            BehaviorComponent b = f.AI?.ActiveBehavior;
            if (b != null) { r.Behavior = b.GetType().Name; r.BehaviorWeight = R2(b.WeightFactor); }
            r.Weights = Weights(f);
            if (_men.TryGetValue(f, out float[] m) && m[1] > 0) { r.Morale = R1(m[0] / m[1]); r.Routing = (int)m[2]; if (_castle && Battle.BattleSiege.Walls != null) r.Up = (int)m[3]; }
            float z = f.CachedMedianPosition.GetNavMeshZ();
            if (!float.IsNaN(z) && !float.IsInfinity(z)) r.Z = Math.Round(z, 1);
            // ontology:begin recorder-strikers
            if (_losses.TryGetValue(id, out int[] l)) { r.Killed = l[0]; r.Wounded = l[1]; r.Fled = l[2]; r.By = _by.Take(id); _losses.Remove(id); }
            // ontology:end recorder-strikers
            // a formation routing: a quarter of its men running away (once, until it rallies under a tenth)
            if (r.Men > 0)
            {
                float share = r.Routing / (float)r.Men;
                if (share >= 0.25f && _routing.Add(id))
                {
                    // 0.34.1: men running on an order (a Retreat order, or the retreat behaviour of a tactic's run for the border) are a retreat, not a rout
                    bool ordered = mo.OrderEnum == MovementOrder.MovementOrderEnum.Retreat || b is BehaviorRetreat;
                    Queue(new BattleEvent { What = ordered ? "retreat" : "rout", Team = ti, Formations = new List<string> { id }, Count = r.Routing, Text = (share * 100).ToString("0") + "% of its men running" + (ordered ? ", on an order" : "") + ", morale " + r.Morale.ToString("0") });
                }
                else if (share < 0.1f) _routing.Remove(id);
            }
            return r;
        }

        /// <summary>The tactic's dials on this formation's behaviours (WeightFactor above zero), as the game set them; nothing is asked of the AI.</summary>
        private static Dictionary<string, float> Weights(Formation f)
        {
            FormationAI ai = f.AI;
            if (ai == null) return null;
            Dictionary<string, float> w = null;
            for (int i = 0; i < ai.BehaviorCount; i++)
            {
                BehaviorComponent b = ai.GetBehaviorAtIndex(i);
                if (b == null || !(b.WeightFactor > 1e-7f)) continue;
                (w ?? (w = new Dictionary<string, float>()))[b.GetType().Name] = R2(b.WeightFactor);
            }
            return w;
        }

        /// <summary>Two enemy formations meeting: their centres closer than their half-depths and ContactGap (once, until ContactRearm apart again).</summary>
        private void Contacts(BattleFrame fr)
        {
            for (int i = 0; i < _live.Count; i++)
                for (int j = i + 1; j < _live.Count; j++)
                {
                    Formation a = _live[i], b = _live[j];
                    if (!a.Team.IsEnemyOf(b.Team)) continue;
                    float d = a.CachedAveragePosition.Distance(b.CachedAveragePosition) - (a.Depth + b.Depth) / 2f;
                    string key = Id(_teamIndex[a.Team], a) + "|" + Id(_teamIndex[b.Team], b);
                    if (d < ContactGap && _contact.Add(key))
                        Queue(new BattleEvent { What = "contact", Formations = new List<string> { Id(_teamIndex[a.Team], a), Id(_teamIndex[b.Team], b) }, X = R1((a.CachedAveragePosition.x + b.CachedAveragePosition.x) / 2), Y = R1((a.CachedAveragePosition.y + b.CachedAveragePosition.y) / 2) });
                    else if (d > ContactRearm) _contact.Remove(key);
                }
        }

        /// <summary>
        /// The sight stand-in (docs/BATTLE-DISCOVERY.md "Sight"): the game's battle AI sees everything, so this is the recorder's own: an enemy formation is
        /// seen by a team when one of its formations is within SeenNear of it, else when a ray from the nearest of its formations (eye height over the ground)
        /// to the enemy's centre (body height) meets no terrain or object first. At most RayBudget rays a frame; pairs past it are left out (neither list).
        /// </summary>
        private List<BattleSightRow> Sight(BattleFrame fr, out int rays)
        {
            rays = 0;
            var rows = new List<BattleSightRow>();
            Scene scene = Mission.Scene;
            foreach (Team t in _teams)
            {
                var row = new BattleSightRow { Team = _teamIndex[t], Seen = new List<string>(), Hidden = new List<string>() };
                foreach (Formation e in _live)
                {
                    if (!e.Team.IsEnemyOf(t)) continue;
                    Formation near = null; float best = float.MaxValue;
                    foreach (Formation f in _live)
                    {
                        if (f.Team != t) continue;
                        float d = f.CachedAveragePosition.Distance(e.CachedAveragePosition);
                        if (d < best) { best = d; near = f; }
                    }
                    if (near == null) continue;
                    string id = Id(_teamIndex[e.Team], e);
                    if (best <= SeenNear) { row.Seen.Add(id); continue; }
                    if (scene == null || rays >= RayBudget) continue;
                    Vec2 a2 = near.CachedAveragePosition, b2 = e.CachedAveragePosition;
                    var from = new Vec3(a2.x, a2.y, scene.GetTerrainHeight(a2) + EyeHeight);
                    var to = new Vec3(b2.x, b2.y, scene.GetTerrainHeight(b2) + BodyHeight);
                    rays++;
                    bool hit = scene.RayCastForClosestEntityOrTerrain(from, to, out float dist, 0.01f, BodyFlags.CommonFocusRayCastExcludeFlags);
                    if (!hit || dist >= from.Distance(to) - 3f) row.Seen.Add(id); else row.Hidden.Add(id);
                }
                rows.Add(row);
            }
            return rows;
        }

        /// <summary>The castle's and siege's objects (0.34.1): a change of state, a destruction or a tenth of hit points lost is an event.</summary>
        private void Objects()
        {
            // ontology:begin recorder-ground
            // only those that take part, each under the name of the row it stands under in the ground's record
            if (!Settled()) return;
            for (int k = 0; k < _objects.Count; k++)
            {
                MissionObject o = _objects[k];
                if (!_standsUnder.TryGetValue(o, out BattleObjectRow under)) continue;
                BattleObjectRow now = BattleGroundSurvey.Describe(o, k);
                if (now == null) continue;
                now.Id = under.Id; now.Kind = under.Kind; now.Side = under.Side;
                // ontology:end recorder-ground
                _objectWas.TryGetValue(o, out BattleObjectRow was);
                int tenth(BattleObjectRow r) => r?.Hp == null || r.MaxHp == null || r.MaxHp <= 0 ? -1 : (int)(r.Hp.Value * 10 / r.MaxHp.Value);
                if (was != null && was.State == now.State && was.Destroyed == now.Destroyed && tenth(was) == tenth(now)) continue;
                _objectWas[o] = now;
                if (was == null) continue;   // the first look is the survey's
                Queue(new BattleEvent
                {
                    What = "object", Target = now.Id, From = was.State, To = now.State, X = now.X, Y = now.Y,
                    Text = now.Kind + (now.Side != null ? " (" + now.Side + ")" : "") + (now.Hp != null ? ", hit points " + now.Hp + " of " + now.MaxHp : "")
                });
            }
        }

        // ---------------------------------------------------------------- orders (the game's own event; any thread)

        /// <summary>
        /// Team.OnOrderIssued: every order given through a team's order controllers, after the formations already hold it (OrderController.FireOnOrderIssued).
        /// The player's orders come on the game's thread; the AI's unit transfers may come inside the soldiers' parallel update, so this only builds a record
        /// and queues it. The formation list is the controller's live selection: copied here.
        /// </summary>
        private void OnOrderIssued(OrderType orderType, MBReadOnlyList<Formation> formations, OrderController controller, params object[] p)
        {
            try
            {
                Team team = null;
                var ids = new List<string>();
                if (formations != null)
                    foreach (Formation f in formations)
                    {
                        if (f?.Team == null || !_teamIndex.TryGetValue(f.Team, out int ti)) continue;
                        team = f.Team;
                        ids.Add(Id(ti, f));
                    }
                var e = new BattleEvent { What = "order", Order = orderType.ToString(), Formations = ids };
                if (team != null) e.Team = _teamIndex[team];
                e.Path = team == null ? "unknown"
                    : controller == team.PlayerOrderController ? (controller.Owner != null ? "player" : "player controller (no owner)")
                    : controller == team.MasterOrderController ? "master (the game's own)" : "other controller";
                int positions = 0;
                if (p != null)
                    foreach (object o in p)
                    {
                        switch (o)
                        {
                            case WorldPosition wp:
                                Vec2 v = wp.AsVec2;
                                if (positions++ == 0) { e.X = R1(v.x); e.Y = R1(v.y); } else { e.X2 = R1(v.x); e.Y2 = R1(v.y); }
                                break;
                            case Vec2 d: e.Dx = R2(d.x); e.Dy = R2(d.y); break;
                            case float w: e.Width = R1(w); break;
                            case int n: e.Count = n; break;
                            case Formation tf:
                                if (tf.Team != null && _teamIndex.TryGetValue(tf.Team, out int tti)) e.Target = Id(tti, tf);
                                break;
                            case Agent ag: e.Target = "agent " + ag.Name; break;
                            case null: break;
                            default: e.Target = e.Target ?? o.GetType().Name; break;
                        }
                    }
                Interlocked.Increment(ref _orders);
                Queue(e);
            }
            catch (Exception x) { Diag.Swallowed("the battle recorder's order", x); }
        }

        // ---------------------------------------------------------------- events and the end

        private void Queue(BattleEvent e)
        {
            if (_finished) return;
            e.T = Tm();
            e.N = _frames;
            _events.Enqueue(e);
        }

        /// <summary>The queued events to the helper (game thread, once the header is out, so they land after it).</summary>
        private void FlushEvents()
        {
            if (!_started || Thread.CurrentThread.ManagedThreadId != _mainThread) return;
            while (_events.TryDequeue(out BattleEvent e))
            {
                _eventsWritten++;
                Background.Post("the battle recorder's event", () => BattleLog.Add(e));
            }
        }

        private void Finish(string why)
        {
            if (_finished) return;
            try
            {
                if (_subscribed) foreach (Team t in _teams) t.OnOrderIssued -= OnOrderIssued;
                if (!_started) { _finished = true; return; }
                FlushEvents();
                // ontology:begin recorder-ground
                if (_ground != null) WriteGround();
                // ontology:end recorder-ground
                // ontology:begin recorder-strikers
                WriteLastLosses();
                // ontology:end recorder-strikers
                _finished = true;
                BattleLog.Spread(_frameMs, out double med, out double p95, out double max);
                MissionResult res = Mission?.MissionResult;
                var end = new BattleRecordEnd
                {
                    T = Tm(), Frames = _frames, Events = _eventsWritten, Orders = _orders, TacticChanges = _tacticChanges, BehaviorChanges = _behaviorChanges,
                    Result = _result ?? Describe(res) ?? why,
                    FrameMsMedian = R2(med), FrameMsP95 = R2(p95), FrameMsMax = R2(max), TickMsMax = R2(_tickMax), OverBudget = _overBudget, Rays = _rays,
                    Wall = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss.fffzzz")
                };
                Background.Post("the battle recorder's end", () =>
                {
                    string file = BattleLog.File;
                    BattleLog.Finish(end);
                    Diag.Event("battle", "recorded", new { file = file == null ? null : System.IO.Path.GetFileName(file), frames = end.Frames, orders = end.Orders, tactic_changes = end.TacticChanges, frame_ms_p95 = end.FrameMsP95, over_budget = end.OverBudget });
                });
            }
            catch (Exception e) { _finished = true; Diag.Error("finishing the battle recorder", e); }
        }

        // ---------------------------------------------------------------- small helpers

        private static string Id(int team, Formation f) => "t" + team + "f" + (int)f.FormationIndex;

        private static int TeamOf(string id)
        {
            int f = id.IndexOf('f');
            return f > 1 && int.TryParse(id.Substring(1, f - 1), out int t) ? t : -1;
        }

        /// <summary>Battle time to the hundredth, without a float's noise (0.34.1).</summary>
        private double Tm() => Math.Round((double)(Mission?.CurrentTime ?? 0f), 2);

        // ontology:begin recorder-counts
        private static long Ticks(double ms) => (long)(ms * Stopwatch.Frequency / 1000.0);
        // ontology:end recorder-counts
        private static double Ms(long t0) => (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
        private static float R1(float v) => (float)Math.Round(v, 1);
        private static float R2(float v) => (float)Math.Round(v, 2);
        private static double R2(double v) => Math.Round(v, 2);

        private static AccessTools.FieldRef<TeamAIComponent, T> TryRef<T>(string field)
        {
            try { return AccessTools.FieldRefAccess<TeamAIComponent, T>(field); }
            catch (Exception e) { Diag.Swallowed("the battle recorder's reach into the team AI (" + field + ")", e); return null; }
        }
    }
}
