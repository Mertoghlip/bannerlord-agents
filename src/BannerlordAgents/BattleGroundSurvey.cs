using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Text;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace BannerlordAgents
{
    /// <summary>
    /// The battle recorder's survey of the ground (0.34.1, docs/BATTLE-DISCOVERY.md "The ground"): on a grid over the battle's edge, one point every 4 m or
    /// more (about 150 points along the longer side), each point's terrain height, the height of anything standing on it (Scene.GetHeightAtPoint: walls,
    /// buildings, rocks, trunks), whether soldiers can walk there (the walking map, Scene.GetNavMeshFaceIndex), the depth of any water
    /// (Scene.GetWaterLevelAtPosition) and what the ground is made of (the terrain's own physics material grid); then the places the map's maker marked
    /// for the game's AI (TacticalPosition, TacticalRegion) and the castle's and siege's objects. Read only, on the game's thread, a little a frame
    /// (Step with a time budget), so a battle never hitches for it. Game-only: the smoke test never loads it.
    /// </summary>
    internal sealed class BattleGroundSurvey
    {
        private readonly Mission _mission;
        private readonly Scene _scene;
        private readonly BattleGroundScan _g;
        private readonly StringBuilder _walk;
        private readonly int _total;
        private int _next, _frames;
        private long _ticks;

        // the terrain's own grid, for its materials (read node by node, kept)
        private bool _terrain;
        private float _nodeSize;
        private Vec2i _nodes;
        private readonly Dictionary<int, short[]> _nodeMaterial = new Dictionary<int, short[]>();
        private readonly Dictionary<int, int> _nodeVerts = new Dictionary<int, int>();
        private readonly Dictionary<int, float> _nodeQuad = new Dictionary<int, float>();
        private readonly Dictionary<int, int> _materialIndex = new Dictionary<int, int>();
        private double _checkSum;
        private int _checkCount;

        public bool Done { get; private set; }
        public BattleGroundScan Result => Done ? _g : null;

        public BattleGroundSurvey(Mission mission, float minX, float minY, float maxX, float maxY)
        {
            _mission = mission;
            _scene = mission.Scene;
            float span = Math.Max(maxX - minX, maxY - minY);
            float step = Math.Max(4f, span / 150f);
            int nx = (int)Math.Ceiling((maxX - minX) / step) + 1, ny = (int)Math.Ceiling((maxY - minY) / step) + 1;
            _total = nx * ny;
            _g = new BattleGroundScan
            {
                X0 = R1(minX), Y0 = R1(minY), Step = R1(step), Nx = nx, Ny = ny,
                Heights = new List<float>(_total), Surface = new List<float>(_total), Water = new List<float>(_total),
                Materials = new List<string>(), Material = new List<int>(_total)
            };
            _walk = new StringBuilder(_total);
            try
            {
                _scene.GetTerrainData(out _nodes, out _nodeSize, out int layers, out int version);
                _terrain = _nodeSize > 0 && _nodes.X > 0 && _nodes.Y > 0;
            }
            catch (Exception e) { Diag.Swallowed("the battle ground survey's terrain grid", e); _terrain = false; }
        }

        /// <summary>Surveys points until budgetMs is spent; true once the whole grid is done (then Result holds it, places and objects included).</summary>
        public bool Step(double budgetMs)
        {
            if (Done) return true;
            long t0 = Stopwatch.GetTimestamp(), limit = t0 + (long)(budgetMs * Stopwatch.Frequency / 1000.0);
            try
            {
                while (_next < _total)
                {
                    Point(_next++);
                    if ((_next & 7) == 0 && Stopwatch.GetTimestamp() > limit) break;
                }
                if (_next >= _total) Finish();
            }
            catch (Exception e)
            {
                Diag.Error("the battle ground survey", e);
                Done = true;   // a broken survey stops; the recording goes on without it
            }
            _frames++;
            _ticks += Stopwatch.GetTimestamp() - t0;
            return Done;
        }

        private void Point(int i)
        {
            int ix = i % _g.Nx, iy = i / _g.Nx;
            float x = _g.X0 + ix * _g.Step, y = _g.Y0 + iy * _g.Step;
            var p = new Vec2(x, y);
            float h = _scene.GetTerrainHeight(p);
            float top = h, hh = h;
            if (_scene.GetHeightAtPoint(p, BodyFlags.CommonFocusRayCastExcludeFlags, ref hh) && hh > top) top = hh;
            _g.Heights.Add(R1(h));
            _g.Surface.Add(top - h > 0.5f ? R1(top - h) : 0f);
            var rec = PathFaceRecord.NullFaceRecord;
            _scene.GetNavMeshFaceIndex(ref rec, new Vec3(x, y, top + 0.5f), false);
            _walk.Append(rec.IsValid() ? '1' : '0');
            float wl = _scene.GetWaterLevelAtPosition(p, false, true);
            _g.Water.Add(wl > h + 0.2f && wl < h + 50f ? R1(wl - h) : 0f);
            _g.Material.Add(MaterialAt(x, y, h, i));
        }

        /// <summary>The terrain's physics material at a point, from its node's grid (assumes the terrain's corner at the scene's origin; Finish reports the check).</summary>
        private int MaterialAt(float x, float y, float height, int i)
        {
            if (!_terrain || x < 0 || y < 0) return -1;
            int nx = (int)(x / _nodeSize), ny = (int)(y / _nodeSize);
            if (nx >= _nodes.X || ny >= _nodes.Y) return -1;
            int key = ny * _nodes.X + nx;
            if (!_nodeMaterial.TryGetValue(key, out short[] mats))
            {
                _scene.GetTerrainNodeData(nx, ny, out int verts, out float quad, out float min, out float max);
                mats = _scene.GetTerrainPhysicsMaterialIndexData(nx, ny);
                _nodeMaterial[key] = mats;
                _nodeVerts[key] = verts;
                _nodeQuad[key] = quad;
            }
            int vc = _nodeVerts[key];
            float q = _nodeQuad[key];
            if (mats == null || vc <= 0 || q <= 0) return -1;
            int vx = (int)Math.Round((x - nx * _nodeSize) / q), vy = (int)Math.Round((y - ny * _nodeSize) / q);
            vx = Math.Max(0, Math.Min(vc - 1, vx)); vy = Math.Max(0, Math.Min(vc - 1, vy));
            int idx = vy * vc + vx;
            if (idx >= mats.Length) return -1;
            // now and then, the node's own height there against the height read at the point: tells whether the grid is placed right
            if (i % 997 == 0)
            {
                float[] hs = _scene.GetTerrainHeightData(nx, ny);
                if (hs != null && idx < hs.Length) { _checkSum += Math.Abs(hs[idx] - height); _checkCount++; }
            }
            int value = mats[idx];
            if (!_materialIndex.TryGetValue(value, out int m))
            {
                string name;
                try { name = PhysicsMaterial.GetNameAtIndex(value); }
                catch (Exception) { name = "material " + value; }
                m = _g.Materials.Count;
                _g.Materials.Add(string.IsNullOrEmpty(name) ? "material " + value : name);
                _materialIndex[value] = m;
            }
            return m;
        }

        private void Finish()
        {
            _g.Walk = _walk.ToString();
            _g.Points = _total;
            _g.MaterialCheck = !_terrain ? "no terrain grid"
                : _checkCount == 0 ? "not checked"
                : "the terrain's node heights at " + _checkCount + " points differ from the heights read there by " + (_checkSum / _checkCount).ToString("0.00") + " m on average (near 0: the material grid is placed right)";
            if (_g.Water.TrueForAll(w => w == 0)) _g.Water = null;
            _g.Places = Places(_mission);
            _g.Objects = new List<BattleObjectRow>();
            int n = 0;
            foreach (MissionObject o in _mission.MissionObjects)
            {
                BattleObjectRow r = Describe(o, n);
                if (r != null) { _g.Objects.Add(r); n++; }
            }
            _g.T = Math.Round((double)_mission.CurrentTime, 2);
            _g.Ms = Math.Round((_ticks + 0.0) * 1000.0 / Stopwatch.Frequency, 1);
            _g.Frames = _frames + 1;
            Done = true;
        }

        /// <summary>The places the map's maker marked for the game's AI: tactical positions and regions (scene objects).</summary>
        private static List<BattlePlace> Places(Mission mission)
        {
            var list = new List<BattlePlace>();
            foreach (MissionObject o in mission.MissionObjects)
            {
                try
                {
                    if (o is TacticalPosition tp)
                    {
                        Vec2 at = tp.Position.AsVec2, d = tp.Direction;
                        list.Add(new BattlePlace
                        {
                            What = "position", Kind = tp.TacticalPositionType.ToString(), Region = tp.TacticalRegionMembership.ToString(),
                            X = R1(at.x), Y = R1(at.y), Dx = R1(d.x), Dy = R1(d.y), Width = R1(tp.Width), Slope = R1(tp.Slope), Insurmountable = tp.IsInsurmountable
                        });
                    }
                    else if (o is TacticalRegion tr)
                    {
                        Vec2 at = tr.Position.AsVec2;
                        list.Add(new BattlePlace { What = "region", Kind = tr.tacticalRegionType.ToString(), X = R1(at.x), Y = R1(at.y), Radius = R1(tr.radius) });
                    }
                }
                catch (Exception e) { Diag.Swallowed("the battle ground survey's marked places", e); }
            }
            return list;
        }

        private static readonly FieldInfo BreachState = typeof(TacticBreachWalls).GetField("_tacticState", BindingFlags.Instance | BindingFlags.NonPublic);

        /// <summary>The stage of a tactic that keeps one: a siege's DefendCastle (public) and BreachWalls (private, by field); null for others.</summary>
        public static string Stage(TacticComponent t)
        {
            try
            {
                if (t is TacticDefendCastle d) return d.CurrentTacticState.ToString();
                if (t is TacticBreachWalls b && BreachState != null) return BreachState.GetValue(b)?.ToString();
            }
            catch (Exception e) { Diag.Swallowed("the battle recorder's tactic stage", e); }
            return null;
        }

        /// <summary>A castle's or siege's object as it stands now (null for any other object): kind, side, place, state, hit points.</summary>
        public static BattleObjectRow Describe(MissionObject o, int n)
        {
            try
            {
                string kind, side = null, state;
                Vec3 at;
                bool destroyed = false;
                float? hp = null, max = null;
                switch (o)
                {
                    case CastleGate g:
                        kind = "gate"; side = "defender"; state = g.State.ToString(); destroyed = g.IsDestroyed; at = Pos(g); Hp(g, out hp, out max); break;
                    case WallSegment w:
                        kind = "wall"; side = "defender"; state = w.IsBreachedWall ? "breached" : "whole"; at = w.GetPosition(); break;
                    case BatteringRam r:
                        kind = "ram"; state = r.State.ToString(); destroyed = r.IsDestroyed; at = Pos(r); Hp(r, out hp, out max); side = r.Side.ToString().ToLowerInvariant(); break;
                    case SiegeTower t:
                        kind = "tower"; state = t.State.ToString(); destroyed = t.IsDestroyed; at = Pos(t); Hp(t, out hp, out max); side = t.Side.ToString().ToLowerInvariant(); break;
                    case SiegeLadder l:
                        kind = "ladder"; state = l.State.ToString(); destroyed = l.IsDestroyed; at = Pos(l); Hp(l, out hp, out max); side = l.Side.ToString().ToLowerInvariant(); break;
                    case SiegeWeapon s:
                        kind = s.GetType().Name.ToLowerInvariant(); state = s.IsDestroyed ? "destroyed" : s.IsDeactivated ? "inactive" : "ready"; destroyed = s.IsDestroyed; at = Pos(s); Hp(s, out hp, out max); side = s.Side.ToString().ToLowerInvariant(); break;
                    default:
                        return null;
                }
                if (destroyed) state = "destroyed";
                return new BattleObjectRow { Id = kind + n, Kind = kind, Side = side, State = state, X = R1(at.x), Y = R1(at.y), Z = R1(at.z), Hp = hp, MaxHp = max, Destroyed = destroyed };
            }
            catch (Exception e) { Diag.Swallowed("the battle recorder's siege object", e); return null; }
        }

        private static Vec3 Pos(MissionObject o) => o.GameEntity.IsValid ? o.GameEntity.GlobalPosition : Vec3.Zero;

        private static void Hp(UsableMachine m, out float? hp, out float? max)
        {
            hp = max = null;
            DestructableComponent d = m.DestructionComponent;
            if (d == null) return;
            hp = (float)Math.Round(d.HitPoint);
            max = (float)Math.Round(d.MaxHitPoint);
        }

        private static float R1(float v) => (float)Math.Round(v, 1);
    }
}
