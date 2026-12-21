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
    /// buildings, rocks, trunks), whether soldiers can walk there (the walking map, Scene.GetNavMeshFaceIndex) and the depth of any water
    /// (Scene.GetWaterLevelAtPosition), each with the arguments the game's own battle code uses (0.34.2; not the ground's material, whose calls are the
    /// editor's and aborted the game in 0.34.1); then the places the map's maker marked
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
                Heights = new List<float>(_total), Surface = new List<float>(_total), Water = new List<float>(_total)
            };
            _walk = new StringBuilder(_total);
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
            // 0.34.2: only calls the game's own battle code makes, with its arguments (BoundaryWallView, AlarmedBehaviorGroup, MissionAgentHandler)
            if (_scene.GetHeightAtPoint(p, BodyFlags.CommonCollisionExcludeFlagsForCombat, ref hh) && hh > top) top = hh;
            _g.Heights.Add(R1(h));
            _g.Surface.Add(top - h > 0.5f ? R1(top - h) : 0f);
            var rec = PathFaceRecord.NullFaceRecord;
            _scene.GetNavMeshFaceIndex(ref rec, new Vec3(x, y, top + 0.5f), false);
            _walk.Append(rec.IsValid() ? '1' : '0');
            float wl = _scene.GetWaterLevelAtPosition(p, true, true);
            _g.Water.Add(wl > h + 0.2f && wl < h + 50f ? R1(wl - h) : 0f);
        }

        private void Finish()
        {
            _g.Walk = _walk.ToString();
            _g.Points = _total;
            // 0.34.2: the ground's material is not read: the terrain grid's calls (GetTerrainNodeData, GetTerrainPhysicsMaterialIndexData) are the editor's,
            // never made by the game in a battle, and 0.34.1's use of them aborted the game as a siege loaded (Dec 21, 20:51)
            _g.MaterialCheck = "not read (the terrain grid's calls are the editor's; module 0.34.1's use of them aborted the game)";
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
