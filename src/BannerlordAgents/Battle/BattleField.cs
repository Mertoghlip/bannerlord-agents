using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.ModuleManager;
using TaleWorlds.MountAndBlade;

namespace BannerlordAgents.Battle
{
    /// <summary>Where an order sends a formation: the point of its front rank's middle, the way it shall look, and how many men have ground there (null: not known).</summary>
    internal sealed class BattleOrdered
    {
        public Vec3 At;
        public Vec2 Dir;
        public int? Room;
    }

    /// <summary>
    /// The field as an agent is shown it from its own side (BattleSeat), read from the game in the safe moment of a frame (OnMissionTick). It only reads. For the enemy's agent
    /// left out on purpose: which formation I am in, my captains and guards, my orders, and before the fight where my men stand.
    /// </summary>
    internal sealed class BattleField
    {
        internal const float ContactGap = 15f;

        private readonly Mission _mission;
        private readonly BattleSeat _seat;
        private readonly Team _own;
        private readonly List<Team> _theirs;
        // of each of its formations: every man it has had, those who fled from it, and how many fell in it. Men are kept as such, because the engine gives a dead man's number to another
        private readonly HashSet<Agent>[] _had = new HashSet<Agent>[BattleSeat.Slots], _fled = new HashSet<Agent>[BattleSeat.Slots];
        private readonly int[] _fell = new int[BattleSeat.Slots];
        private readonly BattleFelled[] _felled = new BattleFelled[BattleSeat.Slots];
        /// <summary>Everybody who is out of the battle. The engine gives a fallen man's number to a newcomer, and what the game says of him from then on is the newcomer's.</summary>
        private readonly HashSet<Agent> _gone = new HashSet<Agent>();
        private int _fallen, _theirFallen, _theirFled, _toEngines, _theirToEngines;
        /// <summary>Men killed or knocked down so far, of its own side and of the other.</summary>
        internal int Fallen => _fallen;
        internal int TheirFallen => _theirFallen;
        /// <summary>How many men of the other side have fallen, or fled off the field, so far.</summary>
        internal int TheirLost => _theirFallen + _theirFled;
        /// <summary>
        /// Of its side, for the losses in a word and the report (battle-word.lost-men): who was killed or knocked down, and who ran off the field with no heart left. Counted by itself
        /// (Lost), so that it goes on when the agent is out of the battle.
        /// </summary>
        internal int SideFell { get; private set; }
        internal int SideRanOff { get; private set; }
        /// <summary>Men hit last by an engine's shot: only as it hits does the game say so.</summary>
        private readonly HashSet<Agent> _byEngine = new HashSet<Agent>();
        /// <summary>Where new men were first seen, the latest ones; and everybody seen in the first look, who was there from the start.</summary>
        private readonly Queue<Vec2> _arrivals = new Queue<Vec2>();
        private bool _seenOnce;
        private readonly Dictionary<string, string> _fates = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly DefaultBattleMissionAgentSpawnLogic _spawner;

        internal readonly BattleNames Names = new BattleNames();
        internal BattleFrameOfReference Frame;
        /// <summary>In a siege: whether a formation stands inside or outside.</summary>
        internal Func<Formation, string> Where;
        /// <summary>In a siege: whether a man at this point stands on a wall.</summary>
        internal Func<Vec3, bool> OnWall;
        /// <summary>The place a formation's order names, and how many have ground there; null when it names none.</summary>
        internal Func<int, BattleOrdered> Ordered;
        /// <summary>One of its own formations couldn't be looked at. True: that was its order's failure and is settled, the look goes on without it. Not set, or false: the look fails.</summary>
        internal Func<Formation, Exception, bool> Unreadable;
        /// <summary>In a siege: the castle's sides are put into each moment.</summary>
        internal Action<BattleMoment> Sides;
        internal BattleSeat Seat => _seat;
        internal Team Own => _own;
        internal IReadOnlyList<Team> Theirs => _theirs;

        internal BattleField(Mission mission, BattleSeat seat)
        {
            _mission = mission;
            _seat = seat;
            _own = seat.Own;
            _theirs = seat.Theirs;
            _spawner = mission.GetMissionBehavior<DefaultBattleMissionAgentSpawnLogic>();
            _behind = BattleNewMen.Way(mission.IsSiegeBattle) != null;
        }

        /// <summary>Both armies stand on the field.</summary>
        internal bool BothThere => _own != null && _own.ActiveAgents.Count > 0 && _theirs.Any(t => t.ActiveAgents.Count > 0);

        /// <summary>Its ordinary formations, the places 0 to 7; the general's own and his guard are not the agent's.</summary>
        internal Formation Of(int slot) => _own.GetFormation((FormationClass)slot);
        /// <summary>The name one of its formations has; a new one is named by what its men are, my bodyguards by that.</summary>
        internal string Name(Formation f) => Names.Own(f.Index, _seat.Mine && _seat.Guards(f) ? "guards" : Kind(f));
        internal Formation By(string name) { int? s = Names.Slot(name); return s.HasValue ? Of(s.Value) : null; }

        internal Formation TheirsBy(string name)
        {
            foreach (Team t in _theirs)
                for (int s = 0; s < 8; s++)
                {
                    Formation f = t.GetFormation((FormationClass)s);
                    if (_seat.Sees(f) && BattleText.Same(Names.Theirs(t.TeamIndex, s, Kind(f)), name)) return f;
                }
            return null;
        }

        // ---------------------------------------------------------------- the frame

        /// <summary>The army's own measure, fixed once: from the middle of its men ahead to the middle of mine; in a siege from the stormers to the castle for either side.</summary>
        internal void SetFrame(bool siege)
        {
            Vec2 own = Middle(new[] { _own }), theirs = Middle(_theirs);
            bool ownStorms = _own.Side == BattleSideEnum.Attacker;
            Vec2 from = siege && !ownStorms ? theirs : own, to = siege && !ownStorms ? own : theirs, d = to - from;
            if (d.Length < 1f) d = new Vec2(1f, 0f);
            d.Normalize();
            Frame = new BattleFrameOfReference { X = Math.Round(from.x, 1), Y = Math.Round(from.y, 1), Ax = d.x, Ay = d.y };
        }

        private static Vec2 Middle(IEnumerable<Team> teams)
        {
            double x = 0, y = 0; int n = 0;
            foreach (Team t in teams)
                for (int s = 0; s < 8; s++)
                    t.GetFormation((FormationClass)s).ApplyActionOnEachUnit(a => { Vec3 p = a.Position; x += p.x; y += p.y; n++; });
            // nobody but a leader and his guards: then they are the army
            if (n == 0) foreach (Team t in teams) foreach (Agent a in t.ActiveAgents) if (a.IsHuman) { Vec3 p = a.Position; x += p.x; y += p.y; n++; }
            return n == 0 ? Vec2.Zero : new Vec2((float)(x / n), (float)(y / n));
        }

        internal Vec2 ToMap(double[] p) { double[] m = Frame.ToMap(p); return new Vec2((float)m[0], (float)m[1]); }
        internal double[] FromMap(Vec2 v) => Frame.FromMap(v.x, v.y);
        internal Vec2 TurnToMap(double[] d) { double[] m = Frame.TurnToMap(d); var v = new Vec2((float)m[0], (float)m[1]); v.Normalize(); return v; }

        // ---------------------------------------------------------------- the ground

        internal BattleGround Ground()
        {
            var g = new BattleGround { Scene = _mission.SceneName, Siege = _mission.IsSiegeBattle || _mission.IsSallyOutBattle, X = Frame.X, Y = Frame.Y, Ax = Frame.Ax, Ay = Frame.Ay };
            foreach (KeyValuePair<string, ICollection<Vec2>> b in _mission.Boundaries)
                if (b.Value != null && b.Value.Count >= 3) { g.Edge = Flat(b.Value); break; }
            try
            {
                if (_mission.DeploymentPlan != null && _mission.DeploymentPlan.HasDeploymentBoundaries(_own))
                    foreach ((string id, MBList<Vec2> points) z in _mission.DeploymentPlan.GetDeploymentBoundaries(_own))
                        if (z.points != null && z.points.Count >= 3) { g.Zone = Flat(z.points); break; }
            }
            catch (Exception e) { Diag.Swallowed("the battle agent's own zone", e); }
            try
            {
                g.Levels = _mission.SceneLevels;
                g.Points = Heights(g.Edge);
            }
            catch (Exception e) { Diag.Swallowed("the battle agent's heights", e); }
            try { g.Folder = SceneFolder(g.Scene); }
            catch (Exception e) { Diag.Swallowed("the battle agent's scene folder", e); }
            return g;
        }

        /// <summary>Twenty points spread over the field, on a grid turned a little so that they don't all lie on the map's own lines.</summary>
        private List<double[]> Heights(double[] edge)
        {
            if (edge == null) return null;
            double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
            for (int i = 0; i + 1 < edge.Length; i += 2) { minX = Math.Min(minX, edge[i]); maxX = Math.Max(maxX, edge[i]); minY = Math.Min(minY, edge[i + 1]); maxY = Math.Max(maxY, edge[i + 1]); }
            var l = new List<double[]>();
            for (int i = 0; i < 400 && l.Count < 20; i++)
            {
                double x = minX + (maxX - minX) * (i * 0.6180339887 % 1), y = minY + (maxY - minY) * (i * 0.7548776662 % 1);
                if (!BattleCheck.Inside(edge, x, y)) continue;
                l.Add(new[] { Math.Round(x, 1), Math.Round(y, 1), Math.Round(_mission.Scene.GetTerrainHeight(new Vec2((float)Math.Round(x, 1), (float)Math.Round(y, 1))), 2) });
            }
            return l;
        }

        private static double[] Flat(IEnumerable<Vec2> points) => points.SelectMany(p => new[] { Math.Round(p.x, 1), Math.Round(p.y, 1) }).ToArray();

        /// <summary>Another program reads what is written here, from a folder of its own: only a full path means the same file to both. The game gives its modules' folders as seen from its own.</summary>
        internal static string Full(string path) => string.IsNullOrWhiteSpace(path) ? null : Path.GetFullPath(path);

        /// <summary>The folder with this field's files: in the module that brings it, the last one in load order if several do.</summary>
        internal static string SceneFolder(string scene)
        {
            if (string.IsNullOrEmpty(scene)) return null;
            string found = null;
            foreach (ModuleInfo m in ModuleHelper.GetActiveModules())
            {
                string dir = Path.Combine(m.FolderPath, "SceneObj", scene);
                if (Directory.Exists(dir)) found = dir;
            }
            return Full(found);
        }

        // ---------------------------------------------------------------- a moment

        /// <summary>The game's own averages are brought up to date: just after the men were set down they can still be those from before.</summary>
        internal void Refresh()
        {
            foreach (int s in _seat.Places) { Formation f = Of(s); if (f.CountOfUnits > 0) f.ForceCalculateCaches(); }
        }

        /// <summary>Who stands in a formation now is noted among those it has had; whoever fled and is back in its ranks no longer counts as fled.</summary>
        private void Note(int slot, Formation f)
        {
            HashSet<Agent> had = Had(slot), fled = _fled[slot];
            bool first = !_seenOnce;
            f.ApplyActionOnEachUnit(a =>
            {
                if (had.Add(a) && !first && !_mission.IsTeleportingAgents && _known.Add(a)) { _arrivals.Enqueue(a.Position.AsVec2); if (_arrivals.Count > 30) _arrivals.Dequeue(); }
                else if (first) _known.Add(a);
                if (fled != null && fled.Count > 0) fled.Remove(a);
            });
        }

        /// <summary>Every man of its army who has been seen in any formation: only one who was in none before is new on the field.</summary>
        private readonly HashSet<Agent> _known = new HashSet<Agent>();

        /// <summary>He is still the man we noted, and up. Asked of the game alone, a fallen man can seem to live: his number is a newcomer's then.</summary>
        internal bool Lives(Agent a) => a != null && !_gone.Contains(a) && a.IsActive();

        private HashSet<Agent> Had(int slot) => _had[slot] ?? (_had[slot] = new HashSet<Agent>());
        private HashSet<Agent> Fled(int slot) => _fled[slot] ?? (_fled[slot] = new HashSet<Agent>());

        private bool Ours(Agent a, out int slot)
        {
            Formation f = a?.Formation;
            slot = f?.Index ?? -1;
            return f != null && f.Team == _own && _seat.Has(slot) && a.IsHuman;
        }

        /// <summary>A hit, before anybody is taken off by it: an engine's shot is known as such only here. A later hit by a man counts instead.</summary>
        internal void Hit(Agent a, bool engine)
        {
            if (a == null || !a.IsHuman) return;
            if (engine) _byEngine.Add(a); else if (_byEngine.Count > 0) _byEngine.Remove(a);
        }

        /// <summary>A man is out of the battle; he still stands in his formation when the game says so. missile: an arrow, bolt or something thrown; weapon: he was struck with one at all.</summary>
        internal void Removed(Agent a, AgentState state, bool missile = false, bool weapon = true)
        {
            if (a == null) return;
            _gone.Add(a);
            bool engine = _byEngine.Remove(a), fell = state == AgentState.Killed || state == AgentState.Unconscious;
            if (!a.IsHuman) return;
            if (fell && a.Team != null)
            {
                if (a.Team == _own || _seat.Allies.Contains(a.Team)) { _fallen++; if (engine) _toEngines++; }
                else if (_theirs.Contains(a.Team)) { _theirFallen++; if (engine) _theirToEngines++; }
            }
            else if (a.Team != null && _theirs.Contains(a.Team)) _theirFled++;
            if (a.Team != null && _theirs.Contains(a.Team)) LostOfTheirs(a);
            // whoever has panicked is in no formation any more when he is struck down: he counts for the one he ran from
            if (!Ours(a, out int s) && (!fell || (s = Array.FindIndex(_fled, x => x != null && x.Contains(a))) < 0)) return;
            Had(s).Add(a);
            if (!fell) { Fled(s).Add(a); return; }
            _fell[s]++;
            _fled[s]?.Remove(a);   // he was running and was struck down: he fell, and got away no more
            BattleFelled by = _felled[s] ?? (_felled[s] = new BattleFelled());
            if (engine) by.Engines++; else if (missile) by.Arrows++; else if (weapon) by.Hand++; else by.Other++;
        }

        /// <summary>
        /// The same man, for the count of who is lost to its side. By the game's own test whoever leaves the field with no heart left is struck from his party for good, and whoever has some
        /// left stays in it (battle-retreat.broke-lost; BattleAgentLogic.OnAgentRemoved).
        /// </summary>
        internal void Lost(Agent a, AgentState state)
        {
            if (a == null || !a.IsHuman || a.Team == null || a.Team != _own && !_seat.Allies.Contains(a.Team)) return;
            if (state == AgentState.Killed || state == AgentState.Unconscious) SideFell++;
            else if (a.GetMorale() < 0.01f) SideRanOff++;
        }

        /// <summary>All men of its side: those on the field, and those still to come; -1 when the latter aren't known.</summary>
        internal int SideAll()
        {
            int come = ToCome();
            return come < 0 || _own == null ? -1 : come + new[] { _own }.Concat(_seat.Allies).Sum(t => t.ActiveAgents.Count(a => a.IsHuman));
        }

        /// <summary>A man panics and leaves his formation; the game says so while he still has it. Men whom somebody moves to another formation neither fell nor fled.</summary>
        internal void Flees(Agent a)
        {
            if (a?.Formation != null && a.Team != null && _theirs.Contains(a.Team)) _ranFrom[a] = Key(a.Formation);
            if (!Ours(a, out int s)) return;
            Had(s).Add(a);
            Fled(s).Add(a);
        }

        /// <summary>New men come behind their formations in this battle.</summary>
        private readonly bool _behind;

        // of the other side only this much is kept of each formation: how many men it has lost, by the formation they stood in last (battle-written.lost-of-theirs)
        private readonly Dictionary<int, int> _lostOfTheirs = new Dictionary<int, int>();
        private readonly Dictionary<Agent, int> _ranFrom = new Dictionary<Agent, int>();
        private static int Key(Formation f) => Key(f.Team.TeamIndex, f.Index);
        private static int Key(int team, int slot) => team * 100 + slot;

        private void LostOfTheirs(Agent a)
        {
            int key = a.Formation != null ? Key(a.Formation) : _ranFrom.TryGetValue(a, out int k) ? k : -1;
            _ranFrom.Remove(a);
            if (key >= 0) _lostOfTheirs[key] = (_lostOfTheirs.TryGetValue(key, out int had) ? had : 0) + 1;
        }

        /// <summary>The agent moves this man from one formation to another.</summary>
        internal void Moved(Agent a, Formation from, Formation to)
        {
            if (from != null && from.Index < 8) Had(from.Index).Add(a);
            if (to != null && to.Index < 8) Had(to.Index).Add(a);
        }

        /// <summary>A formation is gone: its name is not used again, and the next men in its place are a new one.</summary>
        internal void Gone(int slot)
        {
            string name = Names.Has(slot);
            if (name != null && _had[slot] != null)
            {
                int fled = _fled[slot]?.Count ?? 0, on = Math.Max(0, _had[slot].Count - _fell[slot] - fled);
                _fates[name] = ": of the " + _had[slot].Count + " men it has had " + _fell[slot] + " fell" + (on > 0 ? ", " : " and ") + fled + " fled" + (on > 0 ? " and " + on + " had gone to other formations" : "");
            }
            Names.Gone(slot);
            _had[slot] = null; _fled[slot] = null; _fell[slot] = 0; _felled[slot] = null;
        }

        /// <summary>What became of the men of a formation that is gone; "" when it isn't known.</summary>
        /// <summary>All men of its army, those still to come included.</summary>
        internal int Army => _own.ActiveAgents.Count + (_spawner == null ? 0 : _own.Side == BattleSideEnum.Attacker ? _spawner.NumberOfRemainingAttackerTroops : _spawner.NumberOfRemainingDefenderTroops);

        internal string Fate(string name) => _fates.TryGetValue(name, out string f) ? f : "";

        /// <summary>withMen: arrows, shields and morale too, which takes a look at every man. seen: the places of the other side are shown; to the enemy's agent only once the fight has begun.</summary>
        internal BattleMoment Moment(bool withMen, bool seen, Func<int, string> order)
        {
            var m = new BattleMoment { T = Math.Round(_mission.CurrentTime, 1) };
            foreach (int s in _seat.Places)
            {
                Formation f = Of(s);
                try { Row(m, s, f, withMen, order); }
                catch (Exception e)
                {
                    if (Unreadable?.Invoke(f, e) != true) throw;
                    if (Names.Has(s) is string n) (m.Unread = m.Unread ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase)).Add(n);
                }
            }
            Others(m, seen);
            return m;
        }

        private void Row(BattleMoment m, int s, Formation f, bool withMen, Func<int, string> order)
        {
            {
                if (f.CountOfUnits == 0) { if (Names.Has(s) != null) Gone(s); return; }
                Note(s, f);
                BattleFormation b = Block(f, Name(f), true);
                if (_seat.Mine && _seat.Guards(f)) b.Guards = true;
                if (_seat.Mine && s < 8) b.Group = s + 1;
                b.Had = _had[s].Count;
                b.Fallen = _fell[s];
                b.Fled = _fled[s]?.Count ?? 0;
                b.Losses = b.Fallen + b.Fled;
                b.MovedOn = Math.Max(0, b.Had.Value - b.Men - b.Fallen.Value - b.Fled.Value);
                b.Felled = _felled[s]?.Copy() ?? new BattleFelled();
                b.Retreats = f.GetReadonlyMovementOrderReference().OrderEnum == MovementOrder.MovementOrderEnum.Retreat;
                BattleOrdered to = Ordered?.Invoke(s);
                Places(f, b, to, withMen);
                bool settled = (_gathering[s] ?? (_gathering[s] = new BattleGathering())).NoMore(to == null ? null : new double[] { to.At.x, to.At.y }, b.There ?? 0, b.Men, b.Room, _mission.CurrentTime);
                if (b.There.HasValue) b.NoMore = settled;
                b.Order = order?.Invoke(s);
                b.Captain = f.Captain?.Name;
                b.Shooting = f.FiringOrder.OrderEnum != FiringOrder.RangedWeaponUsageOrderEnum.HoldYourFire;
                if (withMen) Men(f, b);
                m.Own.Add(b);
            }
        }

        private void Others(BattleMoment m, bool seen)
        {
            foreach (Team t in _theirs)
                for (int s = 0; s < 8; s++)
                {
                    Formation f = t.GetFormation((FormationClass)s);
                    if (f.CountOfUnits == 0) { Names.GoneTheirs(t.TeamIndex, s); _lostOfTheirs.Remove(Key(t.TeamIndex, s)); continue; }
                    if (!_seat.Sees(f)) continue;
                    BattleFormation b = Block(f, Names.Theirs(t.TeamIndex, s, Kind(f)), seen);
                    b.Losses = _lostOfTheirs.TryGetValue(Key(t.TeamIndex, s), out int lost) ? lost : 0;
                    m.Theirs.Add(b);
                }
            // whoever stands on the field at the first look was there from the start, in whichever formation: the general's guard is put among the others later
            if (!_seenOnce) foreach (Agent a in _own.ActiveAgents) if (a.IsHuman) _known.Add(a);
            _seenOnce = true;
            // one measure for all: contact, the nearest and what a rule asks for (BattlePlaces.Gap)
            if (seen)
                foreach (BattleFormation o in m.Own)
                    foreach (BattleFormation x in m.Theirs)
                    {
                        double gap = Math.Round(BattlePlaces.Gap(o, x), 1);
                        if (gap <= ContactGap) (o.Contact ?? (o.Contact = new List<string>())).Add(x.Name);
                        if (!(o.Gap <= gap)) { o.Gap = gap; o.Nearest = x.Name; }
                        if (!(x.Gap <= gap)) { x.Gap = gap; x.Nearest = o.Name; }
                    }
            // the guards of the one who leads them too, and himself
            foreach (Team t in _seat.Allies)
                for (int s = 0; s < BattleSeat.Slots; s++)
                {
                    Formation f = t.GetFormation((FormationClass)s);
                    if (f.CountOfUnits > 0) (m.Allies ?? (m.Allies = new List<BattleFormation>())).Add(Block(f, "allied " + Kind(f) + " " + (s + 1), true));
                }
            Agent g = _seat.General;
            if (Lives(g) && !g.IsRunningAway) m.General = new BattleGeneral { Name = g.Name, At = FromMap(g.Position.AsVec2), Map = Pair(g.Position.AsVec2) };
            if (_spawner != null)
            {
                int attackers = _spawner.NumberOfRemainingAttackerTroops, defenders = _spawner.NumberOfRemainingDefenderTroops;
                m.ToCome = _own.Side == BattleSideEnum.Attacker ? attackers : defenders;
                m.TheirToCome = _own.Side == BattleSideEnum.Attacker ? defenders : attackers;
            }
            m.Fallen = _fallen; m.TheirFallen = _theirFallen; m.ToEngines = _toEngines; m.TheirToEngines = _theirToEngines;
            // in the new way there is no one place at which they arrive, but for those who storm: theirs is the siege camp (battle-talk.where-new-men)
            if (_arrivals.Count >= 3 && (!_behind || _mission.IsSiegeBattle && _own.Side == BattleSideEnum.Attacker)) m.NewMenAt = FromMap(Usual(_arrivals));
            Sides?.Invoke(m);
        }

        /// <summary>Men of its side still to come; -1 when not known.</summary>
        internal int ToCome() => _spawner == null ? -1 : _own.Side == BattleSideEnum.Attacker ? _spawner.NumberOfRemainingAttackerTroops : _spawner.NumberOfRemainingDefenderTroops;

        /// <summary>Its formations' men who are still on the field, those included who panicked and stand in none. Not the general and his guard.</summary>
        internal int Left() => _own == null ? 0 : _own.ActiveAgents.Count(a => a.IsHuman && Counts(a));
        /// <summary>He is one of the men the agent commands, or was until he panicked.</summary>
        internal bool Counts(Agent a) => a.Team == _own && (a.Formation == null ? a != _seat.General : _seat.Has(a.Formation.Index));

        /// <summary>The middle one of these points, each way for itself: one who came some other way doesn't move it.</summary>
        private static Vec2 Usual(IEnumerable<Vec2> points)
        {
            List<float> x = points.Select(p => p.x).OrderBy(v => v).ToList(), y = points.Select(p => p.y).OrderBy(v => v).ToList();
            return new Vec2(x[x.Count / 2], y[y.Count / 2]);
        }

        private readonly List<double> _xy = new List<double>(), _xyz = new List<double>();
        private readonly List<Vec2> _speeds = new List<Vec2>();

        /// <summary>A formation's ground and speed, taken from every one of its men.</summary>
        private struct Measured { public int Men; public double[] Block; public Vec2 Speed; }
        private readonly Dictionary<Formation, Measured> _measured = new Dictionary<Formation, Measured>();
        private bool _frames;

        /// <summary>The next of the game's frames: what was measured in the last one holds no more. The field is read several times in one look, and the men don't move meanwhile.</summary>
        internal void NewFrame() { _frames = true; _measured.Clear(); }

        private Measured Measure(Formation f, Vec2 dir)
        {
            if (_frames && _measured.TryGetValue(f, out Measured had) && had.Men == f.CountOfUnits) return had;
            _xy.Clear();
            _speeds.Clear();
            int every = Math.Max(1, f.CountOfUnits / 12), k = 0;
            f.ApplyActionOnEachUnit(a =>
            {
                Vec3 p = a.Position;
                _xy.Add(p.x); _xy.Add(p.y);
                if (k++ % every == 0) _speeds.Add(a.AverageVelocity.AsVec2);
            });
            var m = new Measured { Men = f.CountOfUnits, Block = BattleBlocks.Of(_xy, new double[] { dir.x, dir.y }), Speed = _speeds.Count == 0 ? Vec2.Zero : Usual(_speeds) };
            if (_frames) _measured[f] = m;
            return m;
        }

        private readonly BattleGathering[] _gathering = new BattleGathering[BattleSeat.Slots];

        /// <summary>Whether it has arrived where its order sends it.</summary>
        internal bool Arrived(Formation f, BattleOrdered to)
        {
            if (to == null) return false;
            var b = new BattleFormation { Men = f.CountOfUnits };
            Places(f, b, to, false);
            return b.Arrived == true;
        }

        /// <summary>How many of its men stand there.</summary>
        internal int There(Formation f, BattleOrdered to)
        {
            if (to == null) return 0;
            var b = new BattleFormation { Men = f.CountOfUnits };
            Places(f, b, to, false);
            return b.There ?? 0;
        }

        /// <summary>How many of its men stand where its order sends them, and how many on a wall.</summary>
        /// <remarks>onWalls: also who stands on a wall, which only a message asks for: every man against every stretch.</remarks>
        private void Places(Formation f, BattleFormation b, BattleOrdered to, bool onWalls)
        {
            // along a line, an agent's or one I drew, its own places are counted
            if (BattleShaped.On(f) is ShapedHeld line) { BattleShaped.Row(line, b, onWalls); to = null; }
            bool siege = OnWall != null, walls = siege && onWalls;
            if (to == null && !walls) return;
            _xyz.Clear();
            int up = 0;
            f.ApplyActionOnEachUnit(a =>
            {
                Vec3 p = a.Position;
                if (walls && OnWall(p)) up++;
                if (to == null) return;
                _xyz.Add(p.x); _xyz.Add(p.y); _xyz.Add(p.z);
            });
            if (walls) b.OnWall = up;
            if (to == null) return;
            // as many ranks as its men make at this width, not as many as the game has planned over ground that isn't there
            double file = Math.Max(0.5, f.UnitDiameter + f.Interval), rank = Math.Max(0.5, f.UnitDiameter + f.Distance);
            double files = Math.Max(1, Math.Floor((f.Width - f.UnitDiameter) / file) + 1), depth = Math.Ceiling(b.Men / files) * rank;
            Vec2 d = to.Dir.Length > 0.5f ? to.Dir : f.Direction;
            b.There = BattleBlocks.There(_xyz, new double[] { to.At.x, to.At.y, to.At.z }, new double[] { d.x, d.y }, f.Width, depth, siege);
            b.Room = to.Room;
            b.Arrived = BattleBlocks.Arrived(b.There.Value, b.Men, to.Room);
        }

        private BattleFormation Block(Formation f, string name, bool places)
        {
            var b = new BattleFormation { Name = name, Slot = f.Index, Kind = Kind(f), Men = f.CountOfUnits };
            if (!places) return b;
            Vec2 at = f.CurrentPosition, dir = f.Direction;
            // the ground its men stand on, and how fast they go themselves: the game's own numbers are those of the ranks it has planned, and of a middle that jumps when men join or fall
            Measured men = Measure(f, dir);
            double[] block = men.Block;
            Vec2 v = men.Speed, mid = block == null ? f.CachedAveragePosition : new Vec2((float)block[0], (float)block[1]);
            b.At = FromMap(at);
            b.Map = Pair(at);
            b.Facing = Frame.TurnFromMap(dir.x, dir.y);
            b.Width = Math.Round(f.Width, 1);
            b.Depth = Math.Round(f.Depth, 1);
            b.Where = Where?.Invoke(f);
            if (Where != null) { float z = f.CachedMedianPosition.GetGroundZ(); if (!float.IsNaN(z) && !float.IsInfinity(z)) b.Z = Math.Round(z, 1); }
            b.Shape = Shape(f.ArrangementOrder.OrderEnum);
            b.Speed = Math.Round(v.Length, 1);
            if (b.Speed >= 0.3) { Vec2 h = v; h.Normalize(); b.Heading = Frame.TurnFromMap(h.x, h.y); }
            b.Middle = new double[] { mid.x, mid.y };
            b.Centre = FromMap(mid);
            if (block != null) b.Block = new[] { Math.Round(block[2], 1), Math.Round(block[3], 1) };
            return b;
        }

        private static double[] Pair(Vec2 v) => new[] { Math.Round(v.x, 1), Math.Round(v.y, 1) };

        /// <summary>What the men are right now: on horseback or not, with something to shoot or not.</summary>
        internal static string Kind(Formation f)
        {
            switch (f.PhysicalClass)
            {
                case FormationClass.Ranged: return "archers";
                case FormationClass.Cavalry: return "cavalry";
                case FormationClass.HorseArcher: return "horse archers";
                default: return "infantry";
            }
        }

        internal static string Shape(ArrangementOrder.ArrangementOrderEnum a)
        {
            switch (a)
            {
                case ArrangementOrder.ArrangementOrderEnum.ShieldWall: return "shield wall";
                case ArrangementOrder.ArrangementOrderEnum.Loose: return "loose";
                case ArrangementOrder.ArrangementOrderEnum.Circle: return "circle";
                case ArrangementOrder.ArrangementOrderEnum.Square: return "square";
                case ArrangementOrder.ArrangementOrderEnum.Skein: return "wedge";
                case ArrangementOrder.ArrangementOrderEnum.Column: return "column";
                case ArrangementOrder.ArrangementOrderEnum.Scatter: return "scattered";
                default: return "line";
            }
        }

        private static void Men(Formation f, BattleFormation b)
        {
            int arrows = 0, shields = 0, spears = 0, javelins = 0, mounted = 0, running = 0, n = 0;
            double morale = 0;
            f.ApplyActionOnEachUnit(a =>
            {
                Kit k = Has(a);
                arrows += k.Arrows; javelins += k.Javelins;
                if (k.Shield) shields++;
                if (k.Spear) spears++;
                if (a.HasMount) mounted++;
                if (a.IsRunningAway) running++;
                morale += a.GetMorale(); n++;
            });
            b.Arrows = arrows; b.Shields = shields; b.Spears = spears; b.Javelins = javelins; b.Mounted = mounted; b.Running = running;
            b.Morale = n == 0 ? -1 : (int)Math.Round(morale / n);
        }

        internal struct Kit { public bool Bow, Shield, Spear; public int Arrows, Javelins; }

        /// <summary>What a man has on him: a bow or crossbow, the arrows and bolts left, a whole shield, a pole weapon, things to throw.</summary>
        internal static Kit Has(Agent a)
        {
            var k = new Kit();
            MissionEquipment e = a.Equipment;
            if (e == null) return k;
            for (EquipmentIndex i = EquipmentIndex.WeaponItemBeginSlot; i < EquipmentIndex.NumAllWeaponSlots; i++)
            {
                MissionWeapon w = e[i];
                if (w.IsEmpty || w.Item == null) continue;
                switch (w.Item.ItemType)
                {
                    case ItemObject.ItemTypeEnum.Bow:
                    case ItemObject.ItemTypeEnum.Crossbow: k.Bow = true; break;
                    case ItemObject.ItemTypeEnum.Arrows:
                    case ItemObject.ItemTypeEnum.Bolts: k.Arrows += w.Amount; break;
                    case ItemObject.ItemTypeEnum.Thrown: k.Javelins += w.Amount; break;
                    case ItemObject.ItemTypeEnum.Shield: if (w.HitPoints > 0) k.Shield = true; break;
                    case ItemObject.ItemTypeEnum.Polearm: k.Spear = true; break;
                }
            }
            return k;
        }

        /// <summary>One formation man by man, for the close picture: x, y on the map, the way he faces (radians from the map's x), 1 when mounted.</summary>
        internal List<double[]> ManByMan(Formation f)
        {
            var l = new List<double[]>();
            f?.ApplyActionOnEachUnit(a =>
            {
                Vec3 p = a.Position; Vec2 d = a.GetMovementDirection();
                l.Add(new[] { Math.Round(p.x, 1), Math.Round(p.y, 1), Math.Round(Math.Atan2(d.y, d.x), 2), a.HasMount ? 1.0 : 0.0 });
            });
            return l;
        }
    }
}
