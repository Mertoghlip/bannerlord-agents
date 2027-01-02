using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using BannerlordAgents.Common;
using HarmonyLib;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using Side = TaleWorlds.MountAndBlade.FormationAI.BehaviorSide;

namespace BannerlordAgents.Battle
{
    /// <summary>
    /// While the agent leads in a siege, this stands where the game's own siege plan stood: it moves nobody and orders nothing. It only gives the word for the ladders, by the
    /// game's own measure, because without it formations that wait with their ladders would wait for ever.
    /// </summary>
    internal sealed class BattleQuietTactic : TacticComponent
    {
        internal BattleQuietTactic(Team team) : base(team) { }

        public override void TickOccasionally()
        {
            try
            {
                base.TickOccasionally();
                if (!(Team.TeamAI is TeamAISiegeAttacker ai) || TeamAISiegeComponent.SiegeLanes == null) return;
                List<SiegeLane> lanes = TeamAISiegeComponent.SiegeLanes.ToList();
                ai.SetAreLaddersReady(lanes.Count(l => l.IsBreach) > 1 || !lanes.Any(l => l.PrimarySiegeWeapons.Any(w => w.HoldLadders)) || lanes.Any(l => l.PrimarySiegeWeapons.Any(w => w.SendLadders)));
            }
            catch (Exception e) { Diag.Swallowed("the battle agent's place for the siege plan", e); }
        }

        protected override float GetTacticWeight() => 1000f;
    }

    /// <summary>A named place in a castle as an order needs it: the point with its own height, the way it looks, its width.</summary>
    internal sealed class BattleStand
    {
        public WorldPosition At;
        public Vec2 Dir;
        public double? Width;
        public string Kind;
        /// <summary>The map's own place for archers.</summary>
        public ArcherPosition Post;
        /// <summary>How many men have ground there in ranks; null where it isn't known.</summary>
        public int? Room;
    }

    /// <summary>
    /// The castle's part of the battle agent (ontology area battle-siege): the names of its gates, walls, ladders, machines and places; the game's ready ways to storm by a side, to
    /// hold one, to take one back and to shoot from a post; machines and their crews; and the aim of its engines. Used only from OnMissionTick.
    ///
    /// On my own side (contract battle-my-sieges) the game's plan and its AI are never touched: no ready way, nobody else's crew is called off, and what an order of my lieutenant's changed
    /// at a machine or an engine goes back with it.
    /// </summary>
    internal sealed class BattleSiege
    {
        internal const bool Built = true;

        // a team AI's list of tactics is private in 1.4.8; read only, to put the game's own ones back
        private static readonly AccessTools.FieldRef<TeamAIComponent, List<TacticComponent>> Options = Reach();

        private readonly Mission _mission;
        private readonly BattleField _field;
        private readonly TeamAISiegeComponent _ai;
        private readonly bool _mayAim;
        private readonly Dictionary<string, object> _named = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<RangedSiegeWeapon, BattleEngineAi> _engines = new Dictionary<RangedSiegeWeapon, BattleEngineAi>();
        private readonly HashSet<string> _happened = new HashSet<string>();
        /// <summary>Machines that one formation works alone, and those nobody shall work: they don't call anybody by themselves.</summary>
        private readonly Dictionary<SiegeWeapon, Formation> _alone = new Dictionary<SiegeWeapon, Formation>();
        private readonly HashSet<SiegeWeapon> _left = new HashSet<SiegeWeapon>();
        private readonly Vec3? _yard;
        private List<TacticComponent> _tactics;
        private bool _quiet;
        private int _inside;
        /// <summary>Pieces of wall to which a machine or ladder leads and for which the map marks no side: they are that machine's side (battle-siege.led-wall-named).</summary>
        private readonly Dictionary<WallSegment, Side> _led = new Dictionary<WallSegment, Side>();
        // what the game's plan had dealt out before one of the ready ways changed it: each formation's side, and who was last sent to a side or a post. The plan deals them out anew
        // only when formations or usable sides change, so without this a formation would stay where the agent had sent it
        private readonly Dictionary<Formation, Side> _sideWas = new Dictionary<Formation, Side>();
        private readonly Dictionary<SiegeLane, Formation> _laneWas = new Dictionary<SiegeLane, Formation>();
        private readonly Dictionary<ArcherPosition, Formation> _postWas = new Dictionary<ArcherPosition, Formation>();

        /// <summary>The agent's army storms; else it holds the castle.</summary>
        internal bool Storms { get; }
        private readonly bool _mine;
        /// <summary>On my side: the formations my lieutenant was given; only their men are called off a machine. Null: all of them.</summary>
        internal Func<Formation, bool> Given;
        /// <summary>The side the outer gate is on. The gate can lie on any of the three.</summary>
        internal string GateSide => Word(_ai?.OuterGate?.DefenseSide ?? Side.Middle) ?? "middle";

        internal BattleSiege(Mission mission, BattleField field, bool mayAim)
        {
            _mission = mission;
            _field = field;
            _mayAim = mayAim;
            _mine = field.Seat.Mine;
            _ai = field.Own.TeamAI as TeamAISiegeComponent;
            Storms = field.Own.Side == BattleSideEnum.Attacker;
            if (_ai == null) return;
            Name("outer gate", _ai.OuterGate);
            if (_ai.InnerGate != _ai.OuterGate) Name("inner gate", _ai.InnerGate);
            foreach (WallSegment w in _ai.WallSegments ?? Enumerable.Empty<WallSegment>())
                if (Word(w.DefenseSide) is string s) Name(s + " wall", w);
            // also those of machines nobody has set up yet: a name must not depend on what the stormers choose
            foreach (IPrimarySiegeWeapon m in _ai.PrimarySiegeWeapons)
                if (m.TargetCastlePosition is WallSegment to && Word(to.DefenseSide) == null && Word(m.WeaponSide) is string own && !_led.ContainsKey(to)) { _led[to] = m.WeaponSide; Name(own + " wall", to); }
            foreach (SiegeLadder l in _ai.Ladders) if (!l.IsDisabled) Name((Word(l.WeaponSide) ?? "far") + " ladder", l);
            foreach (SiegeWeapon w in _ai.SceneSiegeWeapons)
            {
                if (w.IsDisabled) continue;
                if (w is BatteringRam) Name("ram", w);
                else if (w is SiegeTower t) Name((Word(t.WeaponSide) ?? "far") + " tower", w);
            }
            foreach (RangedSiegeWeapon w in mission.ActiveMissionObjects.FindAllWithType<RangedSiegeWeapon>())
                if (!w.IsDisabled) Name((w.Side == field.Own.Side ? "" : "their ") + (w is Trebuchet ? "trebuchet" : w is Ballista ? "ballista" : "catapult"), w);
            IEnumerable<ArcherPosition> posts = _ai is TeamAISiegeDefender d ? d.ArcherPositions : (_ai as TeamAISiegeAttacker)?.ArcherPositions;
            foreach (ArcherPosition p in posts ?? Enumerable.Empty<ArcherPosition>()) if (p.Entity != null) Name("post", p, true);
            if (!Storms) foreach (StonePile p in mission.ActiveMissionObjects.FindAllWithType<StonePile>()) if (!p.IsDisabled) Name("stone pile", p, true);
            GameEntity yard = mission.Scene.FindEntityWithTag("defender_infantry");
            if (yard != null) _yard = yard.GlobalPosition;
        }

        private static AccessTools.FieldRef<TeamAIComponent, List<TacticComponent>> Reach()
        {
            try { return AccessTools.FieldRefAccess<TeamAIComponent, List<TacticComponent>>("_availableTactics"); }
            catch (Exception e) { Diag.Swallowed("the battle agent's reach into the siege plan", e); return null; }
        }

        /// <summary>The game can be commanded here: it is a siege with the usual parts, and its own plan can be put back afterwards.</summary>
        internal bool Usable => _ai != null && Options != null && _ai.OuterGate != null && TeamAISiegeComponent.SiegeLanes != null;

        private void Name(string name, object thing, bool number = false)
        {
            if (thing == null) return;
            if (!number && !_named.ContainsKey(name)) { _named[name] = thing; return; }
            for (int i = number ? 1 : 2; ; i++) if (!_named.ContainsKey(name + " " + i)) { _named[name + " " + i] = thing; return; }
        }

        internal static string Word(Side s) => s == Side.Left ? "left" : s == Side.Middle ? "middle" : s == Side.Right ? "right" : null;
        private Side SideOf(string word) => BattleText.Same(word, "left") ? Side.Left : BattleText.Same(word, "right") ? Side.Right : BattleText.Same(word, "gate") ? _ai.OuterGate.DefenseSide : Side.Middle;
        /// <summary>The side a gate or a piece of wall belongs to: the map's, or that of the machine which leads there.</summary>
        private Side SideOf(ICastleKeyPosition k) => k is WallSegment w && _led.TryGetValue(w, out Side s) ? s : k.DefenseSide;
        private string NameOf(object thing) => _named.FirstOrDefault(n => ReferenceEquals(n.Value, thing)).Key;
        private static SiegeLane Lane(Side s) => TeamAISiegeComponent.SiegeLanes.FirstOrDefault(l => l.LaneSide == s);

        // ---------------------------------------------------------------- places found in the map's files

        /// <summary>At most so many places, and so many seconds of work beside the game (CastlePlaces).</summary>
        private const int PlacesMost = 40;
        private const double SearchSeconds = 6;
        private volatile List<CastlePlace> _found;

        /// <summary>The groups of walking ground that are shut in this battle, by which walls are breached.</summary>
        internal List<int> Closed(ICollection<int> joined) => BattleGroundSurvey.ShutGround(_ai.WallSegments, joined).ToList();

        /// <summary>Passages, stairs, stretches of wall, worked out from the map's files on a thread of its own; the names come when they are ready (Found).</summary>
        internal void Search(string folder, string levels, ICollection<int> closed)
        {
            if (folder == null) { _found = new List<CastlePlace>(); return; }
            var known = new List<KeyValuePair<string, double[]>>();
            var sides = new List<string>();
            foreach (KeyValuePair<string, object> n in _named)
            {
                if (!(n.Value is ICastleKeyPosition k)) continue;
                Vec3 p = k.GetPosition();
                known.Add(new KeyValuePair<string, double[]>(n.Key, new double[] { p.x, p.y, p.z }));
                sides.Add(Word(SideOf(k)));
            }
            new Thread(() =>
            {
                List<CastlePlace> l = null;
                string fault = null;
                try { l = CastlePlaces.Find(folder, levels, closed, known, sides, PlacesMost, SearchSeconds, out fault); }
                catch (Exception e) { fault = e.Message; }
                if (fault != null) Log.Line("the battle agent: places in this castle: " + fault);
                _found = l ?? new List<CastlePlace>();
            }) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "castle places" }.Start();
        }

        /// <summary>The search is over; its places have their names from now on.</summary>
        internal bool Found()
        {
            List<CastlePlace> l = _found;
            if (l == null) return false;
            if (_placed) return true;
            _placed = true;
            foreach (CastlePlace p in l)
            {
                if (string.IsNullOrWhiteSpace(p.Name)) continue;
                // at a gate or breach the game's own mark stands some metres behind; the narrow line itself is a place of its own, for those who shall close it
                string name = !_named.ContainsKey(p.Name) ? p.Name : p.Kind == "gate" ? "passage of the " + p.Name : p.Kind == "breach" ? "opening in the " + p.Name : null;
                if (name != null && !_named.ContainsKey(name)) _named[name] = p;
                if (p.Kind == "wall stretch" && p.Ends?.Length == 4) _walks.Add(p);
            }
            Walls = OnWall;
            return true;
        }

        private readonly List<CastlePlace> _walks = new List<CastlePlace>();
        /// <summary>For the recorder: whether a point lies on a wall of the castle this battle is about; null while nobody has looked its walls up.</summary>
        internal static Func<Vec3, bool> Walls;

        /// <summary>He stands on a wall: near a stretch of the walk along its top, at its height.</summary>
        internal bool OnWall(Vec3 at)
        {
            foreach (CastlePlace w in _walks)
            {
                if (Math.Abs(at.z - w.Z) > 2) continue;
                double dx = w.Ends[2] - w.Ends[0], dy = w.Ends[3] - w.Ends[1], l = dx * dx + dy * dy, t = l < 1e-6 ? 0 : Math.Max(0, Math.Min(1, ((at.x - w.Ends[0]) * dx + (at.y - w.Ends[1]) * dy) / l));
                double ex = at.x - w.Ends[0] - dx * t, ey = at.y - w.Ends[1] - dy * t, far = w.Deep / 2 + 2;
                if (ex * ex + ey * ey <= far * far) return true;
            }
            return false;
        }

        private bool _placed;

        // ---------------------------------------------------------------- the game's own plan, aside and back

        internal void TakeOver()
        {
            if (_quiet || _mine || !Usable) return;
            Team team = _field.Own;
            _tactics = Options(team.TeamAI).ToList();
            team.ClearTacticOptions();
            team.AddTacticOption(new BattleQuietTactic(team));
            _quiet = true;
            team.TeamAI.ResetTactic(false);
            // the game's plan may just have given the storm up and told every machine to call nobody
            foreach (object o in _named.Values) if (o is SiegeWeapon w && Calls(w)) w.SetForcedUse(true);
        }

        /// <summary>A machine of its own that works and that the agent hasn't told to call nobody.</summary>
        private bool Calls(SiegeWeapon w) => w.Side == _field.Own.Side && !w.IsDisabled && !w.IsDestroyed && !(w is SiegeLadder) && !_alone.ContainsKey(w) && !_left.Contains(w);

        /// <summary>The game had just sent these men into flight, or out through their own gates: that is no way to go on in while the agent commands.</summary>
        internal static bool Leaving(Formation f) => f.AI?.ActiveBehavior is BehaviorRetreatToKeep || f.AI?.ActiveBehavior is BehaviorRetreat || f.AI?.ActiveBehavior is BehaviorSallyOut;

        /// <summary>Something of the castle is as the agent made it, and not as the game would have it.</summary>
        internal bool Touched => _quiet || _alone.Count > 0 || _left.Count > 0 || _sideWas.Count > 0 || _laneWas.Count > 0 || _postWas.Count > 0 || _engines.Values.Any(e => e.Aim != null);

        /// <summary>Why this engine gave its order up; told once, null when it didn't.</summary>
        internal string TakeGaveUp(string engine) => engine != null && _named.TryGetValue(engine, out object o) && o is RangedSiegeWeapon w && _engines.TryGetValue(w, out BattleEngineAi ai) ? ai.TakeGaveUp() : null;

        /// <summary>How often this engine has shot at what it was told, since the order.</summary>
        internal int Fired(string engine) => engine != null && _named.TryGetValue(engine, out object o) && o is RangedSiegeWeapon w && _engines.TryGetValue(w, out BattleEngineAi ai) ? ai.Shots : 0;

        /// <summary>
        /// Stormers whose side is open now go on by that side, and so do those who are in: sent back to the one they had at first, they would turn round in the yard towards their old
        /// tower. The plan deals sides out anew only when formations or usable sides change. But who is in while his old side is open and the new one shut goes back to the old: by the
        /// game's way, men whose side is a shut gate hack at it also from inside, and those who came over a wall go and open it.
        /// </summary>
        private bool GoesOn(Formation f, Side was) => Storms && f.CountOfUnits > 0 && (Lane(f.AI.Side)?.IsOpen == true || Inside(f) && Lane(was)?.IsOpen != true);

        private void Assign(SiegeLane lane, Formation f)
        {
            if (!_laneWas.ContainsKey(lane)) _laneWas[lane] = lane.GetLastAssignedFormation(_field.Own.TeamIndex);
            lane.SetLastAssignedFormation(_field.Own.TeamIndex, f);
        }

        /// <summary>The game's own plan first, since it is what commands the army from here on; then crews and engines, each by itself. Gives the first thing that failed.</summary>
        internal Exception GiveBack()
        {
            Exception first = null;
            void Alone(Action a) { try { a(); } catch (Exception e) { first = first ?? e; } }
            Team team = _field.Own;
            var stay = new HashSet<Formation>();
            foreach (KeyValuePair<Formation, Side> f in _sideWas) Alone(() => { if (GoesOn(f.Key, f.Value)) stay.Add(f.Key); });
            foreach (KeyValuePair<Formation, Side> f in _sideWas) Alone(() => { if (!stay.Contains(f.Key) && f.Key.AI.Side != f.Value) f.Key.AI.Side = f.Value; });
            // a side stays with the formation that goes on there, and only there: one that the agent sent on to another side still stands in the first one's name. Else the side gets back
            // whom it had at first, unless that formation goes on elsewhere
            foreach (KeyValuePair<SiegeLane, Formation> l in _laneWas)
                Alone(() =>
                {
                    Formation now = l.Key.GetLastAssignedFormation(team.TeamIndex);
                    if (now != null && stay.Contains(now) && now.AI.Side == l.Key.LaneSide) return;
                    l.Key.SetLastAssignedFormation(team.TeamIndex, l.Value != null && stay.Contains(l.Value) && l.Value.AI.Side != l.Key.LaneSide ? null : l.Value);
                });
            // its old side still names it as the one last sent there, and the plan goes by that when it deals anew: that name goes
            foreach (Formation f in stay)
                foreach (SiegeLane l in TeamAISiegeComponent.SiegeLanes)
                    Alone(() => { if (l.LaneSide != f.AI.Side && l.GetLastAssignedFormation(team.TeamIndex) == f) l.SetLastAssignedFormation(team.TeamIndex, null); });
            foreach (KeyValuePair<ArcherPosition, Formation> p in _postWas) Alone(() => p.Key.SetLastAssignedFormation(team.TeamIndex, p.Value));
            _sideWas.Clear(); _laneWas.Clear(); _postWas.Clear();
            if (_quiet)
            {
                Alone(team.ClearTacticOptions);
                foreach (TacticComponent t in _tactics) Alone(() => team.AddTacticOption(t));
                _quiet = false;   // even if the next line fails: the game picks its plan again by itself every few seconds
                Alone(() => Undealt(team));
                Alone(() => team.TeamAI.ResetTactic(false));
            }
            foreach (SiegeWeapon w in _alone.Keys.Concat(_left).ToList()) Alone(() => { if (!w.IsDisabled) w.SetForcedUse(true); });
            _alone.Clear();
            _left.Clear();
            foreach (KeyValuePair<RangedSiegeWeapon, BattleEngineAi> e in _engines) Alone(() => e.Value.Order(null));
            return first;
        }

        /// <summary>
        /// The game's storm plan deals out sides only when the number of formations has changed. One the agent made new would have nothing to do then: it gets the ways to storm by its
        /// side, or the plain ones every formation has.
        /// </summary>
        private void Undealt(Team team)
        {
            for (int s = 0; s < 8; s++)
            {
                Formation f = team.GetFormation((FormationClass)s);
                if (f.CountOfUnits == 0 || Enumerable.Range(0, f.AI.BehaviorCount).Any(i => f.AI.GetBehaviorAtIndex(i)?.WeightFactor > 1e-6f)) continue;
                Side side = f.AI.Side;
                TacticComponent.SetDefaultBehaviorWeights(f);
                if (Storms && side != Side.BehaviorSideNotSet && Stormable(side)) Assault(f.AI);
            }
        }

        private static void Assault(FormationAI ai)
        {
            ai.SetBehaviorWeight<BehaviorAssaultWalls>(1f);
            ai.SetBehaviorWeight<BehaviorUseSiegeMachines>(1f);
            ai.SetBehaviorWeight<BehaviorWaitForLadders>(1f);
        }

        // ---------------------------------------------------------------- what stands there

        /// <summary>
        /// The thing takes part in this battle. The names are given while the game still keeps every machine there could be, most of them hidden; what isn't chosen is switched off
        /// when the placing ends, and must not be shown as a tower on its way.
        /// </summary>
        private static bool There(object o) => !(o is SiegeWeapon w) || w.IsDestroyed || (!w.IsDisabled && w.GameEntity.IsVisibleIncludeParents());

        internal List<BattleThing> Things()
        {
            var l = new List<BattleThing>();
            if (_ai == null) return l;
            foreach (KeyValuePair<string, object> n in _named)
            {
                if (!There(n.Value)) continue;
                BattleThing t = Thing(n.Key, n.Value);
                if (t != null) l.Add(t);
                // where men wait behind a gate or a wall is a place of its own, when the map marks one; else the game would give the gate or wall itself, which at a breach is the open gap
                if (n.Value is ICastleKeyPosition k && Waits(k))
                {
                    var b = new BattleThing { Name = "behind the " + n.Key, Kind = "place", Side = Word(SideOf(k)) };
                    Put(b, k.WaitPosition, k.DefenseWaitFrame, k.GetPosition());
                    l.Add(b);
                }
            }
            if (_yard.HasValue) l.Add(new BattleThing { Name = "yard", Kind = "place", X = R(_yard.Value.x), Y = R(_yard.Value.y), Z = R(_yard.Value.z) });
            return l;
        }

        /// <summary>How far a waiting place must lie from the gate or wall itself to be one of its own (battle-siege.wait-apart, m).</summary>
        private const float WaitApart = 3f;

        private static bool Waits(ICastleKeyPosition k)
        {
            if (k.WaitPosition == null && !k.DefenseWaitFrame.Origin.IsValid) return false;
            Vec3 waits = (k.WaitPosition != null ? k.WaitPosition.Position : k.DefenseWaitFrame.Origin).GetGroundVec3();
            Vec3 own = k.MiddlePosition != null ? k.MiddlePosition.Position.GetGroundVec3() : k.MiddleFrame.Origin.IsValid ? k.MiddleFrame.Origin.GetGroundVec3() : k.GetPosition();
            return waits.Distance(own) >= WaitApart;
        }

        private BattleThing Thing(string name, object o)
        {
            var t = new BattleThing { Name = name };
            switch (o)
            {
                case CastleGate g:
                    t.Kind = "gate"; t.Side = Word(g.DefenseSide) ?? GateSide;
                    t.State = g.IsDestroyed ? "destroyed" : g.IsGateOpen ? "open" : "shut";
                    Hp(t, g.DestructionComponent);
                    Put(t, g.MiddlePosition, g.MiddleFrame, g.GetPosition());
                    t.LedBy = LedBy(g, new Vec2((float)t.X, (float)t.Y));
                    return t;
                case WallSegment w:
                    t.Kind = "wall"; t.Side = Word(SideOf(w)); t.State = w.IsBreachedWall ? "breached" : "whole";
                    Put(t, w.MiddlePosition, w.MiddleFrame, w.GetPosition());
                    t.LedBy = LedBy(w, new Vec2((float)t.X, (float)t.Y));
                    return t;
                case SiegeLadder s:
                    t.Kind = "ladder"; t.Side = Word(s.WeaponSide);
                    t.State = s.IsDestroyed ? "destroyed" : s.State == SiegeLadder.LadderState.OnWall ? "standing" : s.State == SiegeLadder.LadderState.OnLand ? "on the ground" : "on the move";
                    At(t, s.GameEntity.GlobalPosition); Crew(t, s);
                    return t;
                case SiegeTower s:
                    t.Kind = "tower"; t.Side = Word(s.WeaponSide);
                    t.State = s.IsDestroyed ? "destroyed" : s.State == SiegeTower.GateState.Open ? "ramp down" : s.HasArrivedAtTarget ? "at the wall" : "on its way";
                    Hp(t, s.DestructionComponent); At(t, s.GameEntity.GlobalPosition); Crew(t, s);
                    return t;
                case BatteringRam s:
                    t.Kind = "ram"; t.Side = Word(s.WeaponSide) ?? GateSide; t.State = s.IsDestroyed ? "destroyed" : s.HasArrivedAtTarget ? "at the gate" : "on its way";
                    Hp(t, s.DestructionComponent); At(t, s.GameEntity.GlobalPosition); Crew(t, s);
                    return t;
                case RangedSiegeWeapon s:
                    t.Kind = "engine"; t.State = s.IsDestroyed ? "destroyed" : s.IsDeactivated ? "out of use" : null;
                    Hp(t, s.DestructionComponent); At(t, s.GameEntity.GlobalPosition); Crew(t, s);
                    if (s.Side == _field.Own.Side)
                    {
                        t.Shots = s.AmmoCount;
                        if (_engines.TryGetValue(s, out BattleEngineAi ai) && ai.Aim != null) t.State = (t.State == null ? "" : t.State + ", ") + ai.Aim.Said + (ai.Why.Length > 0 && ai.Aim.Aims ? " (" + ai.Why + ")" : ai.Aim.Wait?.Empty == true ? " (waits: nobody is there)" : "");
                        else if (t.State == null) t.State = "the game chooses";
                    }
                    return t;
                case StonePile s:
                    t.Kind = "stones"; t.State = s.IsDestroyed || s.IsDeactivated ? "out of use" : null; At(t, s.GameEntity.GlobalPosition); Crew(t, s);
                    return t;
                case CastlePlace p:
                    t.Kind = "place"; t.Side = p.Side; t.Says = p.Says; t.Facing = p.Facing == null || !Storms ? p.Facing : new[] { -p.Facing[0], -p.Facing[1] }; t.Width = R(p.Opening > 0 ? p.Opening : p.Width); t.X = R(p.X); t.Y = R(p.Y); t.Z = R(p.Z);
                    if (p.Deep > 0) t.Deep = R(p.Deep);
                    if (p.PlugMen > 0) t.PlugMen = p.PlugMen;
                    if (p.Line > 0) t.Line = p.Line;
                    if (p.Room > 0) t.Room = p.Room;
                    return t;
                case ArcherPosition p:
                    t.Kind = "post"; t.Side = Word(p.GetArcherPositionClosestSide());
                    if (p.TacticalArcherPosition != null) Put(t, p.TacticalArcherPosition, WorldFrame.Invalid, p.Entity.GlobalPosition); else At(t, p.Entity.GlobalPosition);
                    return t;
            }
            return null;
        }

        private static double R(double v) => Math.Round(v, 1);
        private static void At(BattleThing t, Vec3 p) { t.X = R(p.x); t.Y = R(p.y); t.Z = R(p.z); }
        private static void Hp(BattleThing t, DestructableComponent d) { if (d != null && d.MaxHitPoint > 0) t.Hp = Math.Round(d.HitPoint / d.MaxHitPoint, 2); }

        private void Crew(BattleThing t, UsableMachine m)
        {
            if (m.UserFormations == null) return;
            foreach (Formation f in m.UserFormations)
                if (f.Team == _field.Own && _field.Seat.Has(f.Index) && f.CountOfUnits > 0) { t.Crew = _field.Name(f); return; }
        }

        /// <summary>The marks look outwards, for those who hold them; stormers who get there look the other way, as the game's own do.</summary>
        private void Put(BattleThing t, TacticalPosition p, WorldFrame f, Vec3 else_)
        {
            if (p != null)
            {
                At(t, p.Position.GetGroundVec3());
                t.Width = R(p.Width);
                Vec2 looks = Storms ? -p.Direction : p.Direction;
                t.Facing = new double[] { Math.Round(looks.x, 2), Math.Round(looks.y, 2) };
            }
            else if (f.Origin.IsValid) { At(t, f.Origin.GetGroundVec3()); Vec2 d = f.Rotation.f.AsVec2; if (d.Length > 0.01f) { d.Normalize(); if (Storms) d = -d; t.Facing = new double[] { Math.Round(d.x, 2), Math.Round(d.y, 2) }; } }
            else At(t, else_);
        }

        /// <summary>The spots the agent has asked for, by name.</summary>
        internal Func<string, BattleStand> Spots;

        /// <summary>A named place to stand at; null when the name is none.</summary>
        internal BattleStand Stand(string name)
        {
            if (name == null) return null;
            name = name.Trim();
            bool behind = name.StartsWith("behind the ", StringComparison.OrdinalIgnoreCase);
            if (behind) name = name.Substring(11);
            if (BattleText.Same(name, "yard") && _yard.HasValue && !behind) return new BattleStand { Kind = "yard", At = Of(_yard.Value) };
            if (!_named.TryGetValue(name, out object o)) return behind ? null : Spots?.Invoke(name);
            switch (o)
            {
                case ICastleKeyPosition k when behind && !Waits(k): return null;
                case ICastleKeyPosition k:
                    TacticalPosition p = behind ? k.WaitPosition : k.MiddlePosition;
                    WorldFrame f = behind ? k.DefenseWaitFrame : k.MiddleFrame;
                    if (p != null) return new BattleStand { Kind = "wall", At = p.Position, Dir = Storms ? -p.Direction : p.Direction, Width = p.Width };
                    if (f.Origin.IsValid) return new BattleStand { Kind = "wall", At = f.Origin, Dir = Storms ? -f.Rotation.f.AsVec2.Normalized() : f.Rotation.f.AsVec2.Normalized() };
                    return null;
                case ArcherPosition a when !behind:
                    TacticalPosition t = a.TacticalArcherPosition;
                    return t != null ? new BattleStand { Kind = "post", At = t.Position, Dir = t.Direction, Width = t.Width, Post = a } : new BattleStand { Kind = "post", At = Of(a.Entity.GlobalPosition), Post = a };
                case CastlePlace c when !behind:
                    var d = c.Facing != null && c.Facing.Length == 2 ? new Vec2((float)c.Facing[0], (float)c.Facing[1]) : Vec2.Zero;
                    return new BattleStand { Kind = "place", At = Of(new Vec3((float)c.X, (float)c.Y, (float)c.Z)), Dir = Storms ? -d : d, Width = c.Width, Room = c.Room > 0 ? c.Room : (int?)null };
                default: return null;
            }
        }

        /// <summary>The name of the place nearest to a point on its own floor; null when none lies within so many metres.</summary>
        internal string Near(Vec3 at, float within)
        {
            string best = null;
            foreach (string name in new[] { "yard" }.Concat(_named.Where(n => n.Value is ICastleKeyPosition || n.Value is CastlePlace).Select(n => n.Key)))
            {
                BattleStand s = Stand(name);
                if (s == null) continue;
                Vec3 p = s.At.GetGroundVec3();
                if (!(Math.Abs(p.z - at.z) < 3f)) continue;
                float d = p.AsVec2.Distance(at.AsVec2);
                if (d < within) { within = d; best = name; }
            }
            return best;
        }

        /// <summary>For a formation on a wall that holds its ground: the nearest named place within some metres, at its own height. Null when there is none.</summary>
        internal BattleStand Nearest(Formation f, float within)
        {
            Vec3 at = f.CachedMedianPosition.GetNavMeshVec3();
            BattleStand best = null;
            float least = within;
            foreach (KeyValuePair<string, object> n in _named)
            {
                if (!(n.Value is ICastleKeyPosition || n.Value is ArcherPosition || n.Value is CastlePlace)) continue;
                BattleStand s = Stand(n.Key);
                if (s == null || !_mission.IsOrderPositionAvailable(in s.At, _field.Own)) continue;
                float d = s.At.GetGroundVec3().Distance(at);
                if (d < least) { least = d; best = s; }
            }
            return best;
        }

        /// <summary>A named place as the field counts who stands there; null when the name is none.</summary>
        internal BattleOrdered Where(string name) => Stand(name) is BattleStand s ? new BattleOrdered { At = s.At.GetGroundVec3(), Dir = s.Dir, Room = s.Room } : null;

        private WorldPosition Of(Vec3 p) => new WorldPosition(_mission.Scene, UIntPtr.Zero, p, false);

        /// <summary>A bare point is only for the open ground outside: inside, the same metres can mean the wall, the yard or a tower's floor.</summary>
        internal bool InsideCastle(WorldPosition p)
        {
            _mission.Scene.GetNavigationMeshForPosition(p.GetGroundVec3(), out int group, 1.5f, false);
            return group % 10 == TeamAISiegeComponent.InsideCastleNavMeshID;
        }

        /// <summary>
        /// Metres inside a castle mean the ground there, the yard and its lanes, never the top of a wall (battle-siege.metres-inside): the point on the level of the yard, or else on that of
        /// the formation or of the bare ground, where men can stand. False when only a wall or nothing at all is there.
        /// </summary>
        internal bool OnTheGround(Formation f, Vec2 v, out WorldPosition p)
        {
            foreach (WorldPosition from in new[] { _yard.HasValue ? Of(_yard.Value) : f.CachedMedianPosition, f.CachedMedianPosition, Of(new Vec3(v.x, v.y, _mission.Scene.GetTerrainHeight(v))) })
            {
                p = from;
                p.SetVec2(v);
                if (_mission.IsOrderPositionAvailable(in p, _field.Own) && !OnWall(p.GetGroundVec3())) return true;
            }
            p = f.CachedMedianPosition;
            return false;
        }

        internal bool CanGetTo(Formation f, WorldPosition p) => _mission.Scene.DoesPathExistBetweenPositions(p, f.CachedMedianPosition);

        // ---------------------------------------------------------------- the ready ways

        /// <summary>storm, hold side, take back, shoot from a post: "" when given, else why not. Null: the order is none of these.</summary>
        internal string Ready(BattleOrder o, Formation f)
        {
            if (_mine) return null;   // each of them switches the formation's AI on: on my side they are steps of our own (BattleSiegeOrders)
            try { return Try(o, f); }
            catch (Exception e)
            {
                Diag.Swallowed("the battle agent: the game's way to " + o.Do, e);
                return "the game refuses that here (" + e.Message + ")";
            }
        }

        private string Try(BattleOrder o, Formation f)
        {
            Side side = SideOf(o.Side);
            SiegeLane lane = o.Side == null ? null : Lane(side);
            switch (o.Do)
            {
                case "storm":
                    if (!Storms) return "your army holds the castle; \"storm\" is for the stormers";
                    if (lane == null || !Stormable(side) || (!lane.HasGate && lane.CalculateIsLaneUnusable())) return "there is no way in by the " + o.Side + ": no breach, no gate, no ladder or machine that still works";
                    Way(f, side, Assault);
                    Assign(lane, f);
                    return "";
                case "hold side":
                case "take back":
                    if (Storms) return "your army storms; \"" + o.Do + "\" is for those who hold the castle";
                    if (lane == null || lane.DefensePoints.Count == 0) return "the castle has no place to hold on the " + o.Side;
                    // with nothing there that threatens the side the game's way would leave them standing where they are: then they simply go there
                    if (o.Do == "hold side" && !Threatened(side)) return null;
                    if (o.Do == "hold side") Way(f, side, ai => ai.SetBehaviorWeight<BehaviorDefendCastleKeyPosition>(1f));
                    else Way(f, side, ai => ai.SetBehaviorWeight<BehaviorRetakeCastleKeyPosition>(1f));
                    Assign(lane, f);
                    return "";
                case "shoot from":
                    BattleStand s = Stand(o.At?.Name);
                    if (s == null) return "there is no place called \"" + o.At + "\" to stand at";
                    if (s.Post == null || !Shooters(f)) return null;   // an ordinary place, or men with nothing to shoot: a march there
                    Side near = s.Post.GetArcherPositionClosestSide();
                    bool may = near != Side.BehaviorSideNotSet && (Storms ? Stormable(near) : (Lane(near)?.DefensePoints.Count ?? 0) > 0);
                    Way(f, may ? near : f.AI.Side, ai =>
                    {
                        if (Storms) ai.SetBehaviorWeight<BehaviorSparseSkirmish>(1f).ArcherPosition = s.Post.Entity;
                        else ai.SetBehaviorWeight<BehaviorShootFromCastleWalls>(1f).ArcherPosition = s.Post.Entity;
                    });
                    if (!_postWas.ContainsKey(s.Post)) _postWas[s.Post] = s.Post.GetLastAssignedFormation(_field.Own.TeamIndex);
                    s.Post.SetLastAssignedFormation(_field.Own.TeamIndex, f);
                    return "";
                default: return null;
            }
        }

        /// <summary>A breach on that side, or a machine or ladder that still works.</summary>
        private bool Threatened(Side side)
        {
            if (Lane(side)?.DefensePoints.Any(p => p is WallSegment w && w.IsBreachedWall) == true) return true;
            return _ai.PrimarySiegeWeapons.Any(w => w.WeaponSide == side && w is SiegeWeapon s && !s.IsDestroyed && !s.IsDisabled && !(s.IsDeactivated && !w.HasCompletedAction()));
        }

        /// <summary>Anybody in it with a bow or crossbow and something left to shoot.</summary>
        internal static bool Shooters(Formation f) => f.HasUnitsWithCondition(a => { BattleField.Kit k = BattleField.Has(a); return k.Bow && k.Arrows > 0; });

        /// <summary>
        /// Where the storm of that side gets in (battle-siege.side-place): the gate on the gate's side, else a breach there, else the wall its tower or ladders lead to, as the game's own
        /// ready ways choose it. It changes when the stormers set another machine up.
        /// </summary>
        internal string PlaceOf(string side)
        {
            Side s = SideOf(side);
            // the gate's side is held at the gate, another one where its wall is open
            if (_ai.OuterGate.DefenseSide == s && NameOf(_ai.OuterGate) is string gate) return gate;
            foreach (KeyValuePair<string, object> n in _named) if (n.Value is WallSegment w && w.DefenseSide == s && w.IsBreachedWall) return n.Key;
            if (LedTo(s) is WallSegment to && NameOf(to) is string led) return led;
            foreach (KeyValuePair<string, object> n in _named) if (n.Value is ICastleKeyPosition k && SideOf(k) == s && Marked(k)) return n.Key;
            return null;
        }

        /// <summary>What leads to this piece of wall, in words; null for a wall nothing leads to.</summary>
        private string LedBy(object there, Vec2 mark)
        {
            var l = new List<string>();
            var seen = new HashSet<string>();
            foreach (IPrimarySiegeWeapon m in _ai.PrimarySiegeWeapons)
            {
                // what the stormers didn't choose, and what a breach makes needless, the game switches off for good
                if (!ReferenceEquals(m.TargetCastlePosition, there) || !(m is SiegeWeapon x) || (x.IsDisabled && !x.IsDestroyed)) continue;
                string side = Word(m.WeaponSide), what = m is BatteringRam ? "the ram" : side == null ? null : m is SiegeTower ? "the " + side + " tower" : m is SiegeLadder ? "the " + side + " ladders" : null;
                if (what == null || !seen.Add(what)) continue;
                if (m is BatteringRam || !Lands(m, out Vec2 at) || at.Distance(mark) <= FarOff) { l.Add(what); continue; }
                l.Add(what + ", which " + (m is SiegeTower ? "lands " : "stand ") + BattleText.N(at.Distance(mark)) + " m from this mark, at " + BattleText.At(_field.FromMap(at)));
            }
            return l.Count > 0 ? string.Join(" or ", l) : null;
        }

        /// <summary>From so far on the wall's line says how far from its mark a tower or ladder lands (battle-siege.far-off, m): in some castles the marks lie elsewhere.</summary>
        private const float FarOff = 30f;
        private readonly Dictionary<IPrimarySiegeWeapon, Vec2> _lands = new Dictionary<IPrimarySiegeWeapon, Vec2>();

        /// <summary>Where a ladder stands, and where a tower's way ends. False when that can't be had.</summary>
        private bool Lands(IPrimarySiegeWeapon m, out Vec2 at)
        {
            if (_lands.TryGetValue(m, out at)) return at.IsValid;
            at = Vec2.Invalid;
            try
            {
                if (m is SiegeLadder l) at = l.GameEntity.GlobalPosition.AsVec2;
                else if (m is SiegeTower t && !string.IsNullOrEmpty(t.PathEntity) && _mission.Scene.GetPathWithName(t.PathEntity) is TaleWorlds.Engine.Path path)
                {
                    var way = new PathTracker(path, Vec3.One);
                    way.Advance(way.GetPathLength());
                    at = way.CurrentFrame.origin.AsVec2;
                }
            }
            catch (Exception e) { Diag.Swallowed("the battle agent: where a machine lands", e); }
            _lands[m] = at;
            return at.IsValid;
        }

        private static bool Marked(ICastleKeyPosition k) => k.MiddlePosition != null || k.MiddleFrame.Origin.IsValid;

        /// <summary>
        /// The wall to which that side's tower or ladders lead: of those that work or have done their work the one the game ranks highest, else that of a destroyed one, for its side has no
        /// other place. A tower that isn't set up counts for nothing, and neither do the ladders a tower has taken the place of: neither can be seen, which the game calls out of use.
        /// </summary>
        private WallSegment LedTo(Side side)
        {
            WallSegment best = null;
            float most = float.MinValue;
            foreach (IPrimarySiegeWeapon m in _ai.PrimarySiegeWeapons)
            {
                if (m.WeaponSide != side || !(m is SiegeWeapon w) || !(m.TargetCastlePosition is WallSegment to) || !Marked(to)) continue;
                bool works = m.HasCompletedAction() || (!w.IsDestroyed && !w.IsDeactivated);
                if (!works && !w.IsDestroyed) continue;
                float rank = m.SiegeWeaponPriority - (works ? 0f : 1000f);
                if (rank > most) { most = rank; best = to; }
            }
            return best;
        }

        /// <summary>A side the stormers had won is the garrison's again.</summary>
        internal bool Retaken(string side) => Lane(SideOf(side))?.LaneState != SiegeLane.LaneStateEnum.Conceited;

        private void Way(Formation f, Side side, Action<FormationAI> weights)
        {
            if (!_sideWas.ContainsKey(f)) _sideWas[f] = f.AI.Side;
            if (f.AI.Side != side) f.AI.Side = side;
            f.AI.ResetBehaviorWeights();
            TacticComponent.SetDefaultBehaviorWeights(f);
            weights(f.AI);
            if (!f.IsAIControlled) f.SetControlledByAI(true);
        }

        /// <summary>The game's way to storm by a side needs something there to go by; asked for a side with nothing it fails (BehaviorAssaultWalls).</summary>
        private bool Stormable(Side side)
        {
            if (_ai.OuterGate.DefenseSide == side) return true;
            if (Lane(side)?.DefensePoints.Any(p => p is WallSegment w && w.IsBreachedWall) == true) return true;
            // of the side's machines the game goes by the one it ranks highest: that one must lead to a wall
            IPrimarySiegeWeapon first = _ai.PrimarySiegeWeapons.Where(w => w.WeaponSide == side && w is SiegeWeapon s && !(s.IsDeactivated && !s.IsDestroyed && !w.HasCompletedAction())).OrderByDescending(w => w.SiegeWeaponPriority).FirstOrDefault();
            return first?.TargetCastlePosition is WallSegment;
        }

        /// <summary>
        /// Defenders on a charge open their own gates when no formation of theirs counts as inside and no way out is open. Then the charge isn't given, and one that runs ends. The game
        /// does that only with a formation that is inside itself: men on a sally can charge.
        /// </summary>
        internal bool ChargeOpensGates(Formation own)
        {
            if (Storms || !Inside(own) || _ai.CalculateIsAnyLaneOpenToGoOutside()) return false;
            foreach (Team t in _field.Theirs)
                for (int s = 0; s < 8; s++)
                {
                    Formation f = t.GetFormation((FormationClass)s);
                    if (f.CountOfUnits > 0 && TeamAISiegeComponent.IsFormationInsideCastle(f, false)) return false;
                }
            return true;
        }

        internal bool Inside(Formation f) => TeamAISiegeComponent.IsFormationInsideCastle(f, false);
        /// <summary>At least one of its men is inside: enough to work a gate, for the game asks each man by himself.</summary>
        private static bool OneInside(Formation f) => f.QuerySystem.InsideCastleUnitCountIncludingUnpositioned > 0;

        // ---------------------------------------------------------------- things to strike, machines to work

        /// <summary>The thing itself for "strike": what can be destroyed and belongs to the other side.</summary>
        internal GameEntity ToStrike(string name, out string no)
        {
            no = null;
            if (!_named.TryGetValue(name.Trim(), out object o) || !(o is UsableMachine m)) { no = "\"" + name + "\" is nothing that can be struck"; return null; }
            if (!There(o)) { no = "there is no " + name + " in this battle"; return null; }
            if (m.DestructionComponent == null || o is SiegeLadder) { no = name + " can't be destroyed"; return null; }
            if (m.IsDestroyed) { no = name + " is destroyed already"; return null; }
            bool own = o is CastleGate ? !Storms : o is SiegeWeapon w && w.Side == _field.Own.Side;
            if (own) { no = name + " is your own"; return null; }
            return GameEntity.CreateFromWeakEntity(m.GameEntity);
        }

        /// <summary>
        /// work and leave. Null: it can be; else why not. follow: what the formation goes along with, for a ram or a tower whose work isn't done. go: what is done at the machine
        /// itself, once the formation has its movement: the end of a charge takes its men off gates and ladders, and would undo it.
        /// </summary>
        internal string Work(BattleOrder o, Formation f, out GameEntity follow, out UsableMachine machine, out Action go)
        {
            follow = null;
            machine = null;
            go = null;
            if (!_named.TryGetValue(o.Thing.Trim(), out object x) || !(x is UsableMachine m)) return "\"" + o.Thing + "\" is nothing to work at";
            if (!There(x)) return "there is no " + o.Thing + " in this battle";
            machine = m;
            if (m is SiegeWeapon w && w.Side != _field.Own.Side) return o.Thing + " is not yours";
            if (m is CastleGate g)
            {
                if (g.IsDestroyed) return o.Thing + " is destroyed";
                if (Storms && !OneInside(f)) return "a gate can only be worked from inside";
            }
            else if (m.IsDestroyed || m.IsDeactivated) return o.Thing + " is destroyed or out of use";
            bool leave = o.Do == "leave", alone = o.Alone;
            // both keep the machine from calling anybody's men, not only mine
            if ((leave || alone) && m is SiegeWeapon own && !(m is SiegeLadder) && NotMine(own, o.Thing, true) is string not) return not;
            go = () => At(m, f, leave, alone);
            // it goes along with a ram or a tower until the work is done, as in the game's own way: also when it is only sent there after the machine has arrived
            if (!leave && (m is BatteringRam || m is SiegeTower) && Done(m) == null) follow = m.WaitEntity;
            return null;
        }

        private void At(UsableMachine m, Formation f, bool leave, bool alone)
        {
            if (leave)
            {
                if (m is SiegeWeapon s && !(m is SiegeLadder)) { s.SetForcedUse(false); _alone.Remove(s); _left.Add(s); }
                foreach (Formation u in m.UserFormations.ToList()) if (Mine(u)) u.StopUsingMachine(m, true);
                return;
            }
            if (alone && m is SiegeWeapon a && !(m is SiegeLadder))
            {
                a.SetForcedUse(false);
                _alone[a] = f;
                _left.Remove(a);
                foreach (Formation u in m.UserFormations.ToList()) if (u != f && Mine(u)) u.StopUsingMachine(m, true);
            }
            else if (m is SiegeWeapon c && !(m is SiegeLadder)) { if (_alone.Remove(c) | _left.Remove(c) || Guest?.Invoke() != true) c.SetForcedUse(true); }
            if (!m.IsUsedByFormation(f)) f.StartUsingMachine(m, true);
        }

        /// <summary>The machine has done what it is there for: the ladder stands, the tower's ramp is down, the ram's gate is broken. Null while it hasn't.</summary>
        internal static string Done(UsableMachine m)
            => m is IPrimarySiegeWeapon p && !m.IsDestroyed && p.HasCompletedAction() ? m is SiegeLadder ? "stands on the wall" : "has done its work" : null;

        /// <summary>On my side: a formation I command; and whether I fight in another lord's army. Null for the agent of the army I fight: everything of its army is its own.</summary>
        internal Func<Formation, bool> Commands;
        internal Func<bool> Guest;

        /// <summary>
        /// Why this engine or machine isn't mine to give orders for; null when it is. What other lords' or allied men work is theirs, and in another lord's army only what my own men
        /// work is mine. crew: everybody who works it counts, not only who aims it.
        /// </summary>
        internal string NotMine(SiegeWeapon w, string name, bool crew)
        {
            if (Commands == null || w.PilotAgent != null && w.PilotAgent == _mission.MainAgent) return null;
            var at = !crew && w.PilotAgent?.Formation is Formation gunner ? new List<Formation> { gunner } : w.UserFormations.Where(u => u != null && u.CountOfUnits > 0).ToList();
            if (at.Any(u => u.Team != _field.Own || !Commands(u))) return "men who aren't yours work " + name;
            return at.Count == 0 && Guest?.Invoke() == true ? "none of your men work " + name + ", and in another lord's army only what they work is yours" : null;
        }

        /// <summary>The same for an engine by its name.</summary>
        internal string NotMine(string engine) => _named.TryGetValue(engine.Trim(), out object x) && x is RangedSiegeWeapon w && w.Side == _field.Own.Side ? NotMine(w, engine.Trim(), false) : null;

        /// <summary>Engines that aim as I had it said and that others' men work by now: they choose for themselves again. A line for each.</summary>
        internal List<string> OthersNow()
        {
            var l = new List<string>();
            if (Commands == null) return l;
            foreach (KeyValuePair<RangedSiegeWeapon, BattleEngineAi> e in _engines)
            {
                if (e.Value.Aim == null || e.Key.IsDestroyed || e.Key.PilotAgent?.Formation == null) continue;
                string name = _named.FirstOrDefault(n => ReferenceEquals(n.Value, e.Key)).Key;
                if (!(NotMine(e.Key, name, false) is string no)) continue;
                e.Value.Order(null);
                l.Add(name + " chooses for itself again: " + no + " now");
            }
            return l;
        }

        /// <summary>This machine calls its crew by itself again, whoever kept it from that.</summary>
        internal void CallsAgain(SiegeWeapon w) { if ((_alone.Remove(w) | _left.Remove(w)) && !w.IsDisabled && !w.IsDestroyed) w.SetForcedUse(true); }

        /// <summary>A formation whose men it may call off a machine.</summary>
        private bool Mine(Formation f) => f.Team == _field.Own && (Given == null || Given(f));

        // ---------------------------------------------------------------- my own side

        /// <summary>
        /// While a step of our own holds a side, its men do what the game lets only formations under its AI do: shut an open gate, push ladders off, throw stones. Gives what the formation
        /// was sent to and didn't work at before, so that it can be called back from just that.
        /// </summary>
        /// <remarks>place: where the step sends it, by whose name the side is known; without one, the side it stands nearest to.</remarks>
        internal List<UsableMachine> Helps(Formation f, string place)
        {
            var joined = new List<UsableMachine>();
            void Join(UsableMachine m) { if (m.IsUsedByFormation(f)) return; f.StartUsingMachine(m, true); joined.Add(m); }
            // in some castles two sides have the same place: whoever stands there helps on both. The side counts even where the map marks no wall for it: its ladders lead somewhere all the same
            List<SiegeLane> lanes = TeamAISiegeComponent.SiegeLanes?.Where(l => Word(l.LaneSide) is string s && BattleText.Same(PlaceOf(s), place)).ToList() ?? new List<SiegeLane>();
            if (lanes.Count == 0 && Nearest(f) is SiegeLane near) lanes.Add(near);
            if (lanes.Count == 0) return joined;
            foreach (SiegeLane lane in lanes)
            {
                if (_ai.OuterGate.DefenseSide == lane.LaneSide)
                    foreach (CastleGate g in new[] { _ai.OuterGate, _ai.InnerGate }) if (g != null && g.IsGateOpen && !g.IsDestroyed) { Join(g); break; }
                foreach (SiegeLadder l in _ai.Ladders) if (l.WeaponSide == lane.LaneSide && !l.IsDisabled && !l.IsDestroyed && !l.IsDisabledForBattleSide(BattleSideEnum.Defender)) Join(l);
            }
            Vec3 at = Stand(PlaceOf(Word(lanes[0].LaneSide)))?.At.GetGroundVec3() ?? f.CachedMedianPosition.GetNavMeshVec3();
            foreach (KeyValuePair<string, object> n in _named)
                if (n.Value is StonePile s && !s.IsDestroyed && !s.IsDeactivated && !s.IsDisabled && s.GameEntity.GlobalPosition.Distance(at) < 25f) Join(s);
            return joined;
        }

        /// <summary>The side at whose place it stands nearest.</summary>
        private SiegeLane Nearest(Formation f)
        {
            Vec3 at = f.CachedMedianPosition.GetNavMeshVec3();
            return TeamAISiegeComponent.SiegeLanes?.Where(l => l.DefensePoints.Count > 0).OrderBy(l => l.DefensePoints.Min(p => p.GetPosition().Distance(at))).FirstOrDefault();
        }

        /// <summary>Called back from what our own step had sent them to; crews at rams, towers and engines stay (contract battle-my-sieges, section 4).</summary>
        internal static void CallBack(Formation f, List<UsableMachine> joined)
        {
            if (joined == null) return;
            foreach (UsableMachine m in joined) if (m.IsUsedByFormation(f)) f.StopUsingMachine(m, true);
            joined.Clear();
        }

        /// <summary>
        /// The order that kept a machine from calling its crew is over: it calls again. f: only what this formation worked alone; null: everything, the engines' orders too. but: the
        /// machine its next order is for. A machine that nobody shall work is no formation's: it calls nobody until it is named again.
        /// </summary>
        internal Exception LetMine(Formation f, UsableMachine but = null)
        {
            Exception first = null;
            void Alone(Action a) { try { a(); } catch (Exception e) { first = first ?? e; } }
            foreach (SiegeWeapon w in (f == null ? _alone.Keys.Concat(_left) : _alone.Where(a => a.Value == f).Select(a => a.Key)).ToList())
                Alone(() => { if (ReferenceEquals(w, but)) return; _alone.Remove(w); _left.Remove(w); if (!w.IsDisabled && !w.IsDestroyed) w.SetForcedUse(true); });
            if (f == null) foreach (KeyValuePair<RangedSiegeWeapon, BattleEngineAi> e in _engines) Alone(() => e.Value.Order(null));
            return first;
        }

        // ---------------------------------------------------------------- the sides, for rules that ask about them

        /// <summary>The castle's sides and what still works, as they are now (contract battle-my-sieges, section 1).</summary>
        internal void Tell(BattleMoment m)
        {
            if (!Usable) return;
            m.Works = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, object> n in _named) if (n.Value is UsableMachine u && There(u)) m.Works[n.Key] = !u.IsDestroyed && !u.IsDeactivated && !u.IsDisabled;
            m.Sides = new List<BattleCastleSide>();
            var at = new List<Vec3>();
            var outwards = new List<Vec2>();
            // the gates still shut on each side: the held place can lie a few metres behind one, and stormers who hack at it from outside have not reached the place
            var before = new List<List<CastleGate>>();
            foreach (Side s in new[] { Side.Left, Side.Middle, Side.Right })
            {
                SiegeLane lane = Lane(s);
                if (lane == null || lane.DefensePoints.Count == 0) continue;
                string place = PlaceOf(Word(s));
                object where = place == null ? null : _named[place];
                var b = new BattleCastleSide
                {
                    Name = Word(s), HasGate = _ai.OuterGate.DefenseSide == s, Breach = lane.DefensePoints.Any(p => p is WallSegment w && w.IsBreachedWall), Place = place,
                    Behind = where is ICastleKeyPosition k && Waits(k) ? "behind the " + place : null, Width = (where as ICastleKeyPosition)?.MiddlePosition?.Width
                };
                // the game passes over a gate to which the map gives no side, as the inner one of some castles: on the gate's side every gate counts, whatever side it names
                bool shut = false;
                if (b.HasGate)
                    foreach (CastleGate g in new[] { _ai.OuterGate, _ai.InnerGate })
                    {
                        if (g == null || g.IsDestroyed || g.IsGateOpen) continue;
                        shut = true;
                        b.Gate = b.Gate ?? _named.FirstOrDefault(n => ReferenceEquals(n.Value, g)).Key;
                    }
                b.Open = b.HasGate ? b.Breach || !shut : lane.IsOpen;
                b.Threatened = b.Open || lane.PrimarySiegeWeapons.Any(w => w is SiegeLadder l ? l.IsUsed || l.State == SiegeLadder.LadderState.OnWall
                    : w is SiegeWeapon x && !x.IsDestroyed && x.GetComponent<SiegeWeaponMovementComponent>()?.HasApproachedTarget == true);
                foreach (KeyValuePair<string, object> n in _named)
                {
                    if (!There(n.Value) || !(n.Value is IPrimarySiegeWeapon w) || w.WeaponSide != s || !(n.Value is SiegeWeapon x) || x.IsDestroyed || x.IsDisabled) continue;
                    if (x is SiegeLadder ladder)
                    {
                        if (b.Ladder != null) continue;
                        b.Ladder = n.Key;
                        // the ladder's other mark, the "initial" one, lies 38 m off: from there nobody raises it (20 m)
                        Vec3 foot = ladder.HasWaitFrame ? ladder.WaitFrame.origin : ladder.GameEntity.GlobalPosition;
                        b.Foot = _field.FromMap(foot.AsVec2);
                    }
                    else
                    {
                        // it has arrived also when its work is done and it counts as a machine to go along with no more
                        if (x is SiegeTower t ? t.HasArrivedAtTarget : x is BatteringRam r && r.HasArrivedAtTarget) b.Arrived = true;
                        if (b.Machine == null && !x.IsDeactivated && !w.HasCompletedAction()) b.Machine = n.Key;
                    }
                }
                m.Sides.Add(b);
                before.Add(b.HasGate ? Shut(s) : null);
                BattleStand stand = place == null ? null : Stand(place);
                at.Add(stand?.At.GetGroundVec3() ?? new Vec3(float.NaN, 0, 0));
                outwards.Add(stand == null || stand.Dir.LengthSquared < 0.01f ? Vec2.Zero : (Storms ? -stand.Dir : stand.Dir).Normalized());   // a stormer's own place looks inwards
            }
            if (_field.Seat.Hidden) return;
            for (int i = 0; i < m.Sides.Count; i++) if (!float.IsNaN(at[i].x)) m.Sides[i].Defenders = m.Sides[i].Stormers = m.Sides[i].StormersIn = 0;
            foreach (Team t in _mission.Teams)
            {
                if (t == null || !t.IsValid || t.Side == BattleSideEnum.None) continue;
                foreach (Agent a in t.ActiveAgents)
                {
                    if (!a.IsHuman || a.IsRunningAway) continue;
                    Vec3 p = a.Position;
                    for (int i = 0; i < m.Sides.Count; i++)
                    {
                        if (float.IsNaN(at[i].x) || !By(p, at[i])) continue;
                        if (t.Side != BattleSideEnum.Attacker) { m.Sides[i].Defenders++; continue; }
                        if (before[i]?.Any(g => Outside(g, p, at[i])) == true) continue;
                        m.Sides[i].Stormers++;
                        // in front of an open breach or gate, on ground that isn't the castle's: he hasn't come in yet
                        if (outwards[i] == Vec2.Zero || (p.AsVec2 - at[i].AsVec2).DotProduct(outwards[i]) <= BattleCastleSide.Before || a.GetCurrentNavigationFaceId() % 10 == TeamAISiegeComponent.InsideCastleNavMeshID) m.Sides[i].StormersIn++;
                    }
                }
            }
        }

        /// <summary>A man at p counts as standing at the place.</summary>
        private static bool By(Vec3 p, Vec3 place) => Math.Abs(p.z - place.z) <= BattleCastleSide.High && (p.AsVec2 - place.AsVec2).LengthSquared <= BattleCastleSide.Near * BattleCastleSide.Near;

        /// <summary>The gates of this side that are shut; none on a side without a gate.</summary>
        private List<CastleGate> Shut(Side s) => _ai.OuterGate.DefenseSide != s ? new List<CastleGate>() : new[] { _ai.OuterGate, _ai.InnerGate }.Where(g => g != null && !g.IsDestroyed && !g.IsGateOpen).ToList();

        /// <summary>How many men of this formation are at that side's place, counted as for the side itself.</summary>
        internal int Up(Formation f, string side)
        {
            if (!(Stand(PlaceOf(side)) is BattleStand s)) return 0;
            Vec3 at = s.At.GetGroundVec3();
            List<CastleGate> shut = Storms ? Shut(SideOf(side)) : new List<CastleGate>();
            int n = 0;
            f.ApplyActionOnEachUnit(a => { Vec3 p = a.Position; if (By(p, at) && !shut.Any(g => Outside(g, p, at))) n++; });
            return n;
        }

        /// <summary>This gate stands between a man at p and the place: he is on its outer side, and the place is not.</summary>
        private static bool Outside(CastleGate g, Vec3 p, Vec3 place)
        {
            // the marks at a gate look outwards
            Vec2 gate = g.GameEntity.GlobalPosition.AsVec2, outwards = g.MiddlePosition?.Direction ?? (g.MiddleFrame.Origin.IsValid ? g.MiddleFrame.Rotation.f.AsVec2 : Vec2.Zero);
            return outwards.LengthSquared > 0.01f && (place.AsVec2 - gate).DotProduct(outwards) <= 0 && (p.AsVec2 - gate).DotProduct(outwards) > 0;
        }

        // ---------------------------------------------------------------- engines

        /// <summary>What of the other side each of its engines could hit at this moment, put beside the engine (battle-talk.engines-told). Only for a message: each look costs the game some sight lines.</summary>
        internal void Hits(List<BattleThing> things, BattleMoment now)
        {
            foreach (BattleThing t in things)
            {
                if (t.Kind != "engine" || !_named.TryGetValue(t.Name, out object o) || !(o is RangedSiegeWeapon w) || w.Side != _field.Own.Side || w.IsDestroyed || w.IsDeactivated || w.IsDisabled) continue;
                // the game asks its gunner whom he fights: without one nothing can be told, and it would break
                if (w.PilotAgent == null) continue;
                try
                {
                    var can = new List<string>();
                    foreach (BattleFormation f in now.Theirs)
                        if (f.Men > 0 && _field.TheirsBy(f.Name) is Formation men && men.GetMedianAgent(false, false, men.CachedAveragePosition) is Agent man && man.IsActive() && Hits(w, man.CollisionCapsuleCenter) && w.CanShootAtAgent(man)) can.Add(f.Name);
                    foreach (KeyValuePair<string, object> n in _named)
                    {
                        if (!(n.Value is ITargetable x) || !(n.Value is UsableMachine m) || ReferenceEquals(m, w) || !There(m) || m.IsDestroyed || m.IsDeactivated || x.GetSide() == _field.Own.Side) continue;
                        var threat = new Threat { TargetableObject = x };
                        if (Hits(w, w.GetEstimatedTargetGlobalPoint(threat)) && w.CanShootAtThreat(threat)) can.Add(n.Key);
                    }
                    t.CanHit = can;
                }
                catch (Exception e) { Diag.Swallowed("the battle agent: what " + t.Name + " could hit", e); }
            }
        }

        /// <summary>In its reach and its arc, by the same questions as when it is aimed (BattleEngineAi).</summary>
        private static bool Hits(RangedSiegeWeapon w, Vec3 at) => w.GetTargetReleaseAngle(at) <= (float)Math.PI / 2f && w.CanShootAtPoint(at);

        /// <summary>Null: given. "": it does just that already. Else why not, in words for the agent.</summary>
        internal string Aim(BattleEngineOrder o)
        {
            if (!_mayAim) return "aiming is switched off";
            if (!_named.TryGetValue(o.Engine.Trim(), out object x) || !(x is RangedSiegeWeapon w) || w.Side != _field.Own.Side) return "there is no engine of yours called \"" + o.Engine + "\"";
            if (w.IsDestroyed || w.IsDeactivated) return o.Engine + " is destroyed or out of use";
            if (_mine && w.PilotAgent != null && w.PilotAgent == _mission.MainAgent) return "you work " + o.Engine + " yourself";
            if (NotMine(w, o.Engine, false) is string not) return not;
            BattleAim aim = null;
            if (o.Free) { }
            else if (o.At == null) { if (!o.Hold) return "it names nothing to aim at"; aim = new BattleAim { Hold = true, Said = "holds its fire" }; }
            else
            {
                aim = new BattleAim { Hold = o.Hold, Said = (o.Hold ? "aims at, without shooting, " : "aims at ") + o.At };
                Formation men = o.At.Name != null ? _field.TheirsBy(o.At.Name) : null;
                if (men != null) aim.Men = men;
                else if (o.At.Name != null && _named.TryGetValue(o.At.Name.Trim(), out object target) && target is ITargetable thing)
                {
                    if (thing.GetSide() == _field.Own.Side) return o.At + " is your own; name one of their formations, or a place";
                    if (!There(target)) return "there is no " + o.At + " in this battle";
                    aim.Thing = thing;
                }
                else if (o.At.Name != null && Stand(o.At.Name) is BattleStand s) aim.Spot = s.At.GetGroundVec3() + new Vec3(0, 0, Breast);
                else if (o.At.Point != null)
                {
                    Vec2 v = _field.ToMap(o.At.Point);
                    aim.Spot = new Vec3(v.x, v.y, _mission.Scene.GetTerrainHeight(v) + Breast);
                }
                else return "there is nothing called \"" + o.At + "\" to aim at";
                if (aim.Spot.HasValue && !aim.Hold) aim.Wait = new BattleSpotWait();
            }
            // the same again: it goes on, with its count of shots and with what was already told
            if (aim != null && _engines.TryGetValue(w, out BattleEngineAi has) && aim.Same(has.Aim)) return "";
            if (!_engines.TryGetValue(w, out BattleEngineAi ai) || aim == null)
            {
                if (ai == null && aim == null) return null;
                // a fresh one, also to end an order: the old one may still hold a target from before
                if (w.Ai is RangedSiegeWeaponAi old) w.OnReloadDone -= old.FindNextTarget;
                w.SetAI(ai = new BattleEngineAi(w));
                _engines[w] = ai;
            }
            if (aim != null) ai.Order(aim);
            return null;
        }

        /// <summary>An engine aims so far above the ground of a place (m).</summary>
        private const float Breast = 1f;

        /// <summary>
        /// The engines that aim at a place are looked over: who has nobody of theirs near it waits, and goes on when somebody is there. A line for each that has just begun to wait for the
        /// first time under its order, and in goes_on for each that shoots again for the first time.
        /// </summary>
        internal List<string> Waits(out List<string> goesOn)
        {
            var waits = new List<string>();
            goesOn = new List<string>();
            List<KeyValuePair<RangedSiegeWeapon, BattleEngineAi>> at = _engines.Where(e => e.Value.Aim?.Wait != null && !e.Key.IsDestroyed).ToList();
            if (at.Count == 0) return waits;
            var aims = at.Select(e => e.Value.Aim).ToArray();
            var near = new bool[aims.Length];
            foreach (Team t in _field.Theirs)
                foreach (Agent a in t.ActiveAgents)
                {
                    if (!a.IsHuman || a.IsRunningAway) continue;
                    Vec3 p = a.Position;
                    for (int i = 0; i < aims.Length; i++) if (!near[i]) { Vec3 s = aims[i].Spot.Value; near[i] = BattleSpotWait.IsNear(p.x - s.x, p.y - s.y, p.z + Breast - s.z); }
                }
            for (int i = 0; i < aims.Length; i++)
            {
                bool? told = aims[i].Wait.Look(near[i]);
                if (told == null) continue;
                string name = NameOf(at[i].Key), men = _mine ? "nobody of the enemy's" : "nobody of theirs";
                if (told.Value) waits.Add(name + " " + aims[i].Said + " and waits with its shots: " + men + " is within " + BattleText.N(BattleSpotWait.Near) + " m of it. It goes on by itself when somebody is");
                else goesOn.Add(name + " " + aims[i].Said + " and shoots now: some of " + (_mine ? "the enemy's men" : "theirs") + " are there");
            }
            return waits;
        }

        // ---------------------------------------------------------------- what happens

        /// <summary>Engines that shoot again after a wait, for the next message: nobody is woken for that.</summary>
        internal List<string> TakeGoesOn() { var l = new List<string>(_goesOn); _goesOn.Clear(); return l; }
        private readonly List<string> _goesOn = new List<string>();

        /// <summary>What the agent is woken for in a siege, each thing once: a ladder standing, a tower or the ram arrived, a gate fallen, the first stormers inside and the last of them gone.</summary>
        internal List<string> Causes()
        {
            List<string> l = NobodyAlone();
            foreach (KeyValuePair<string, object> n in _named)
            {
                if (!There(n.Value)) continue;
                string what = n.Value is SiegeLadder ladder && ladder.State == SiegeLadder.LadderState.OnWall ? "a ladder stands on the " + (Word(ladder.WeaponSide) ?? "wall")
                    : n.Value is SiegeTower t && t.HasArrivedAtTarget ? "the " + n.Key + " is at the wall"
                    : n.Value is BatteringRam r && r.HasArrivedAtTarget ? "the ram is at the gate"
                    : n.Value is CastleGate g && g.IsDestroyed ? "the " + n.Key + " has fallen"
                    : n.Value is SiegeWeapon w && !(w is SiegeLadder) && w.IsDestroyed ? n.Key + " is destroyed" : null;
                if (what != null && _happened.Add(what)) l.Add(what);
            }
            int inside = 0;
            foreach (Team t in Storms ? new[] { _field.Own } : _field.Theirs.ToArray())
                foreach (Formation f in t.FormationsIncludingSpecialAndEmpty) if (f.CountOfUnits > 0) inside += f.QuerySystem.InsideCastleUnitCountIncludingUnpositioned;
            if (inside > 0 && _inside == 0) l.Add("the first stormers stand on the wall or inside (" + inside + ")");
            else if (inside == 0 && _inside > 0) l.Add("no stormer is left on the wall or inside");
            _inside = inside;
            l.AddRange(GaveUp());
            l.AddRange(Waits(out List<string> goesOn));
            _goesOn.AddRange(goesOn);
            return l;
        }

        /// <summary>Machines that were to be worked by one formation alone and that nobody works any more: they call their crews again. A line for each.</summary>
        internal List<string> NobodyAlone()
        {
            var l = new List<string>();
            foreach (KeyValuePair<SiegeWeapon, Formation> a in _alone.ToList())
            {
                if (a.Value.CountOfUnits > 0 && a.Key.IsUsedByFormation(a.Value) && !a.Key.IsDestroyed) continue;
                _alone.Remove(a.Key);
                if (a.Key.IsDestroyed || a.Key.IsDisabled) continue;
                a.Key.SetForcedUse(true);
                l.Add("nobody works the " + _named.FirstOrDefault(n => ReferenceEquals(n.Value, a.Key)).Key + " alone any more: it calls its crew by itself again");
            }
            return l;
        }

        /// <summary>Engines that gave their orders up and choose for themselves again, each told once.</summary>
        internal List<string> GaveUp()
        {
            var l = new List<string>();
            foreach (KeyValuePair<RangedSiegeWeapon, BattleEngineAi> e in _engines)
                if (e.Value.TakeGaveUp() is string gave) l.Add(_named.FirstOrDefault(n => ReferenceEquals(n.Value, e.Key)).Key + " gave its order up and chooses for itself (" + gave + ")");
            return l;
        }
    }
}
