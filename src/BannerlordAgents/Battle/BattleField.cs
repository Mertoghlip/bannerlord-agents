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
    /// The field as the agent is shown it, read from the game in the safe moment of a frame (OnMissionTick). It only reads. Left out on purpose: which formation I am in, my
    /// captains and guards, my orders, and before the fight where my men stand.
    /// </summary>
    internal sealed class BattleField
    {
        internal const float ContactGap = 15f;

        private readonly Mission _mission;
        private readonly Team _own;
        private readonly List<Team> _theirs = new List<Team>();
        // of each of its formations: every man it has had, by his number in the battle, and how many of them fell in it
        private readonly HashSet<int>[] _had = new HashSet<int>[8];
        private readonly int[] _fell = new int[8], _movedOut = new int[8];
        private readonly DefaultBattleMissionAgentSpawnLogic _spawner;

        internal readonly BattleNames Names = new BattleNames();
        internal BattleFrameOfReference Frame;
        /// <summary>In a siege: whether a formation stands inside or outside.</summary>
        internal Func<Formation, string> Where;
        internal Team Own => _own;
        internal IReadOnlyList<Team> Theirs => _theirs;

        internal BattleField(Mission mission)
        {
            _mission = mission;
            _own = mission.PlayerEnemyTeam;
            if (mission.PlayerTeam != null) _theirs.Add(mission.PlayerTeam);
            if (mission.PlayerAllyTeam != null) _theirs.Add(mission.PlayerAllyTeam);
            _spawner = mission.GetMissionBehavior<DefaultBattleMissionAgentSpawnLogic>();
        }

        /// <summary>Both armies stand on the field.</summary>
        internal bool BothThere => _own != null && _own.ActiveAgents.Count > 0 && _theirs.Any(t => t.ActiveAgents.Count > 0);

        /// <summary>Its ordinary formations, the places 0 to 7; the general's own and his guard are not the agent's.</summary>
        internal Formation Of(int slot) => _own.GetFormation((FormationClass)slot);
        internal Formation By(string name) { int? s = Names.Slot(name); return s.HasValue ? Of(s.Value) : null; }

        internal Formation TheirsBy(string name)
        {
            foreach (Team t in _theirs)
                for (int s = 0; s < 8; s++)
                {
                    Formation f = t.GetFormation((FormationClass)s);
                    if (Shown(f) && BattleText.Same(Names.Theirs(t.TeamIndex, s, Kind(f)), name)) return f;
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

        /// <summary>Before anything else touches the men of a look: who stands in its formations now is noted among those they have had.</summary>
        private void Note(int slot, Formation f)
        {
            HashSet<int> had = _had[slot] ?? (_had[slot] = new HashSet<int>());
            f.ApplyActionOnEachUnit(a => had.Add(a.Index));
        }

        /// <summary>A man is out of the battle; he still stands in his formation when the game says so.</summary>
        internal void Removed(Agent a, AgentState state)
        {
            Formation f = a?.Formation;
            if (f == null || f.Team != _own || f.Index > 7 || !a.IsHuman) return;
            (_had[f.Index] ?? (_had[f.Index] = new HashSet<int>())).Add(a.Index);
            if (state == AgentState.Killed || state == AgentState.Unconscious) _fell[f.Index]++;
        }

        /// <summary>The agent moves this man from one formation to another: he neither fell nor fled.</summary>
        internal void Moved(Agent a, Formation from, Formation to)
        {
            if (from != null && from.Index < 8) { (_had[from.Index] ?? (_had[from.Index] = new HashSet<int>())).Add(a.Index); _movedOut[from.Index]++; }
            if (to != null && to.Index < 8 && !(_had[to.Index] ?? (_had[to.Index] = new HashSet<int>())).Add(a.Index) && _movedOut[to.Index] > 0) _movedOut[to.Index]--;
        }

        /// <summary>A formation is gone: its name is not used again, and the next men in its place are a new one.</summary>
        internal void Gone(int slot) { Names.Gone(slot); _had[slot] = null; _fell[slot] = 0; _movedOut[slot] = 0; }

        /// <summary>withMen: arrows, shields and morale too, which takes a look at every man. seen: the fight has begun, so the places of mine are shown.</summary>
        internal BattleMoment Moment(bool withMen, bool seen, Func<int, string> order)
        {
            var m = new BattleMoment { T = Math.Round(_mission.CurrentTime, 1) };
            for (int s = 0; s < 8; s++)
            {
                Formation f = Of(s);
                if (f.CountOfUnits == 0) continue;
                Note(s, f);
                BattleFormation b = Block(f, Names.Own(s, Kind(f)), true);
                b.Had = _had[s].Count;
                b.Fallen = _fell[s];
                b.Fled = Math.Max(0, _had[s].Count - f.CountOfUnits - _fell[s] - _movedOut[s]);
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
                    if (Shown(f)) m.Theirs.Add(Block(f, Names.Theirs(t.TeamIndex, s, Kind(f)), seen));
                }
            if (seen)
                foreach (BattleFormation o in m.Own)
                    foreach (BattleFormation x in m.Theirs)
                        if (BattleDesk.Between(o.Middle, o.MapFacing, o.Width ?? 1, o.Depth ?? 1, x.Middle, x.MapFacing, x.Width ?? 1, x.Depth ?? 1) <= ContactGap) (o.Contact ?? (o.Contact = new List<string>())).Add(x.Name);
            Agent g = _own.GeneralAgent;
            if (g != null && g.IsActive() && !g.IsRunningAway) m.General = new BattleGeneral { Name = g.Name, At = FromMap(g.Position.AsVec2), Map = Pair(g.Position.AsVec2) };
            if (_spawner != null) m.ToCome = _own.Side == BattleSideEnum.Attacker ? _spawner.NumberOfRemainingAttackerTroops : _spawner.NumberOfRemainingDefenderTroops;
            return m;
        }

        /// <summary>A formation of mine that the agent may see: not one in which I stand alone, since that would tell where I am.</summary>
        private bool Shown(Formation f) => f.CountOfUnits > 1 || (f.CountOfUnits == 1 && !f.HasUnitsWithCondition(a => a == _mission.MainAgent));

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
