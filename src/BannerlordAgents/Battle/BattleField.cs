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
        private readonly Dictionary<string, string> _fates = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly DefaultBattleMissionAgentSpawnLogic _spawner;

        internal readonly BattleNames Names = new BattleNames();
        internal BattleFrameOfReference Frame;
        /// <summary>In a siege: whether a formation stands inside or outside.</summary>
        internal Func<Formation, string> Where;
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
            return found;
        }

        // ---------------------------------------------------------------- a moment

        /// <summary>The game's own averages are brought up to date: just after the men were set down they can still be those from before.</summary>
        internal void Refresh()
        {
            for (int s = 0; s < 8; s++) { Formation f = Of(s); if (f.CountOfUnits > 0) f.ForceCalculateCaches(); }
        }

        /// <summary>Who stands in a formation now is noted among those it has had; whoever fled and is back in its ranks no longer counts as fled.</summary>
        private void Note(int slot, Formation f)
        {
            HashSet<Agent> had = Had(slot), fled = _fled[slot];
            f.ApplyActionOnEachUnit(a => { had.Add(a); if (fled != null && fled.Count > 0) fled.Remove(a); });
        }

        private HashSet<Agent> Had(int slot) => _had[slot] ?? (_had[slot] = new HashSet<Agent>());
        private HashSet<Agent> Fled(int slot) => _fled[slot] ?? (_fled[slot] = new HashSet<Agent>());

        private bool Ours(Agent a, out int slot)
        {
            Formation f = a?.Formation;
            slot = f?.Index ?? -1;
            return f != null && f.Team == _own && _seat.Has(slot) && a.IsHuman;
        }

        /// <summary>A man is out of the battle; he still stands in his formation when the game says so.</summary>
        internal void Removed(Agent a, AgentState state)
        {
            if (!Ours(a, out int s)) return;
            Had(s).Add(a);
            if (state == AgentState.Killed || state == AgentState.Unconscious) _fell[s]++;
            else Fled(s).Add(a);
        }

        /// <summary>A man panics and leaves his formation; the game says so while he still has it. Men whom somebody moves to another formation neither fell nor fled.</summary>
        internal void Flees(Agent a)
        {
            if (!Ours(a, out int s)) return;
            Had(s).Add(a);
            Fled(s).Add(a);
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
            if (name != null && _had[slot] != null) _fates[name] = ": of the " + _had[slot].Count + " men it has had " + _fell[slot] + " fell and " + (_fled[slot]?.Count ?? 0) + " fled";
            Names.Gone(slot);
            _had[slot] = null; _fled[slot] = null; _fell[slot] = 0;
        }

        /// <summary>What became of the men of a formation that is gone; "" when it isn't known.</summary>
        internal string Fate(string name) => _fates.TryGetValue(name, out string f) ? f : "";

        /// <summary>withMen: arrows, shields and morale too, which takes a look at every man. seen: the places of the other side are shown; to the enemy's agent only once the fight has begun.</summary>
        internal BattleMoment Moment(bool withMen, bool seen, Func<int, string> order)
        {
            var m = new BattleMoment { T = Math.Round(_mission.CurrentTime, 1) };
            foreach (int s in _seat.Places)
            {
                Formation f = Of(s);
                if (f.CountOfUnits == 0) { if (Names.Has(s) != null) Gone(s); continue; }
                Note(s, f);
                BattleFormation b = Block(f, Name(f), true);
                if (_seat.Mine && _seat.Guards(f)) b.Guards = true;
                b.Had = _had[s].Count;
                b.Fallen = _fell[s];
                b.Fled = _fled[s]?.Count ?? 0;
                b.Order = order?.Invoke(s);
                b.Captain = f.Captain?.Name;
                b.Shooting = f.FiringOrder.OrderEnum != FiringOrder.RangedWeaponUsageOrderEnum.HoldYourFire;
                if (withMen) Men(f, b);
                m.Own.Add(b);
            }
            foreach (Team t in _theirs)
                for (int s = 0; s < 8; s++)
                {
                    Formation f = t.GetFormation((FormationClass)s);
                    if (f.CountOfUnits == 0) { Names.GoneTheirs(t.TeamIndex, s); continue; }
                    if (_seat.Sees(f)) m.Theirs.Add(Block(f, Names.Theirs(t.TeamIndex, s, Kind(f)), seen));
                }
            if (seen)
                foreach (BattleFormation o in m.Own)
                    foreach (BattleFormation x in m.Theirs)
                        if (BattleDesk.Between(o.Middle, o.MapFacing, o.Width ?? 1, o.Depth ?? 1, x.Middle, x.MapFacing, x.Width ?? 1, x.Depth ?? 1) <= ContactGap) (o.Contact ?? (o.Contact = new List<string>())).Add(x.Name);
            foreach (Team t in _seat.Allies)
                for (int s = 0; s < 8; s++)
                {
                    Formation f = t.GetFormation((FormationClass)s);
                    if (f.CountOfUnits > 0) (m.Allies ?? (m.Allies = new List<BattleFormation>())).Add(Block(f, "allied " + Kind(f) + " " + (s + 1), true));
                }
            Agent g = _seat.General;
            if (g != null && g.IsActive() && !g.IsRunningAway) m.General = new BattleGeneral { Name = g.Name, At = FromMap(g.Position.AsVec2), Map = Pair(g.Position.AsVec2) };
            if (_spawner != null) m.ToCome = _own.Side == BattleSideEnum.Attacker ? _spawner.NumberOfRemainingAttackerTroops : _spawner.NumberOfRemainingDefenderTroops;
            return m;
        }

        private BattleFormation Block(Formation f, string name, bool places)
        {
            var b = new BattleFormation { Name = name, Slot = f.Index, Kind = Kind(f), Men = f.CountOfUnits };
            if (!places) return b;
            Vec2 at = f.CurrentPosition, dir = f.Direction, v = f.CachedCurrentVelocity, mid = f.CachedAveragePosition;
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
            b.MapFacing = new double[] { dir.x, dir.y };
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
            int arrows = 0, shields = 0, spears = 0, javelins = 0, mounted = 0, running = 0, n = 0, aiming = 0, clear = 0, friend = 0;
            double morale = 0;
            f.ApplyActionOnEachUnit(a =>
            {
                Kit k = Has(a);
                arrows += k.Arrows; javelins += k.Javelins;
                if (k.Shield) shields++;
                if (k.Spear) spears++;
                if (a.HasMount) mounted++;
                if (a.IsRunningAway) running++;
                if (k.Bow && k.Arrows > 0 && a.IsActive() && a.IsAIControlled)
                {
                    AITargetVisibilityState v = a.GetLastTargetVisibilityState();
                    if (v == AITargetVisibilityState.TargetIsClear) { aiming++; clear++; }
                    else if (v == AITargetVisibilityState.FriendInWay) { aiming++; friend++; }
                    else if (v == AITargetVisibilityState.CantShootInThatDir) aiming++;
                }
                morale += a.GetMorale(); n++;
            });
            b.Arrows = arrows; b.Shields = shields; b.Spears = spears; b.Javelins = javelins; b.Mounted = mounted; b.Running = running;
            if (aiming > 0) { b.ClearShot = 100 * clear / aiming; b.FriendInWay = 100 * friend / aiming; }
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
