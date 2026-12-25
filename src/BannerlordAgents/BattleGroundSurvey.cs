using System;
using System.Collections.Generic;
using System.Diagnostics;
// ontology:begin recorder-ground
using System.IO;
// ontology:end recorder-ground
using System.Reflection;
using System.Text;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
// ontology:begin recorder-ground
using BannerlordAgents.Common;
using Path = System.IO.Path;   // the engine has one of its own
// ontology:end recorder-ground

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

        // ontology:begin recorder-ground
        /// <summary>At how many points a map's files are held against the game's heights, and how far apart the walking ground is kept (m).</summary>
        public const int CheckPoints = 20;
        public const double GroundStep = 1.0;
        // ontology:end recorder-ground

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
            // ontology:begin recorder-ground
            // passable when men can walk at the ground itself, whatever stands above (a gate passage, a roof), or on top of what stands there, and when a way leads there
            _walk.Append(Walked(x, y, h) || top - h > 0.5f && Walked(x, y, top) ? '1' : '0');
            // ontology:end recorder-ground
            float wl = _scene.GetWaterLevelAtPosition(p, true, true);
            _g.Water.Add(wl > h + 0.2f && wl < h + 50f ? R1(wl - h) : 0f);
        }

        // ontology:begin recorder-ground
        private bool Walked(float x, float y, float z)
        {
            var rec = PathFaceRecord.NullFaceRecord;
            var p = new Vec3(x, y, z + 0.5f);
            _scene.GetNavMeshFaceIndex(ref rec, p, false);
            return rec.IsValid() && (!Settings.BattleGroundWays || Reached(rec.FaceIslandIndex, p));
        }

        /// <summary>How many pieces of ground were asked for a way, and how long the longest search took (ms): one call each, which can't be spread over frames.</summary>
        internal int Ways;
        internal double LongestWay;

        /// <summary>Pieces of walking ground, by the engine's own number, and whether men can get to them.</summary>
        private Dictionary<int, bool> _reached;
        private readonly List<WorldPosition> _men = new List<WorldPosition>();

        /// <summary>
        /// The map's makers let the ground run on where nobody can get to: behind a wall without a gate, under a building without a door. So each piece is asked once whether a way
        /// leads there from where the men stand, from one man of each side, because shut gates lie between them. The piece a man stands on counts without asking.
        /// </summary>
        private bool Reached(int piece, Vec3 p)
        {
            if (_reached == null)
            {
                _reached = new Dictionary<int, bool>();
                foreach (Team t in _mission.Teams)
                {
                    Agent man = null;
                    foreach (Agent a in t.ActiveAgents) if (a.IsHuman && a.IsActive()) { man = a; break; }
                    if (man == null) continue;
                    var rec = PathFaceRecord.NullFaceRecord;
                    _scene.GetNavMeshFaceIndex(ref rec, man.Position, false);
                    if (!rec.IsValid()) continue;
                    _reached[rec.FaceIslandIndex] = true;
                    _men.Add(new WorldPosition(_scene, UIntPtr.Zero, man.Position, false));
                }
            }
            if (_men.Count == 0) return true;   // nobody to ask from: the ground counts as it is drawn
            if (_reached.TryGetValue(piece, out bool there)) return there;
            var time = Stopwatch.StartNew();
            var to = new WorldPosition(_scene, UIntPtr.Zero, p, false);
            foreach (WorldPosition m in _men) if (_scene.DoesPathExistBetweenPositions(m, to)) { there = true; break; }
            Ways++;
            LongestWay = Math.Max(LongestWay, Math.Round(time.Elapsed.TotalMilliseconds, 2));
            return _reached[piece] = there;
        }
        // ontology:end recorder-ground

        private void Finish()
        {
            _g.Walk = _walk.ToString();
            _g.Points = _total;
            // 0.34.2: the ground's material is not read: the terrain grid's calls (GetTerrainNodeData, GetTerrainPhysicsMaterialIndexData) are the editor's,
            // never made by the game in a battle, and 0.34.1's use of them aborted the game as a siege loaded (Dec 21, 20:51)
            _g.MaterialCheck = "not read (the terrain grid's calls are the editor's; module 0.34.1's use of them aborted the game)";
            if (_g.Water.TrueForAll(w => w == 0)) _g.Water = null;
            _g.Places = Places(_mission);
            // ontology:begin recorder-ground
            // the castle's and the siege's objects are the recorder's to add: which machines take part is settled only when the placing is over
            // ontology:end recorder-ground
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
                    // ontology:begin recorder-ground
                    case SiegeWeapon s:
                        // inactive: a spare place, nothing stands there. unmanned: it stands there, but the game lets nobody work it (the besiegers' engines in a sally out)
                        kind = s.GetType().Name.ToLowerInvariant(); state = s.IsDestroyed ? "destroyed" : !s.IsDeactivated ? "ready" : Hidden(s) ? "inactive" : "unmanned";
                        destroyed = s.IsDestroyed; at = Pos(s); Hp(s, out hp, out max); side = s.Side.ToString().ToLowerInvariant(); break;
                    // ontology:end recorder-ground
                    default:
                        return null;
                }
                if (destroyed) state = "destroyed";
                return new BattleObjectRow { Id = kind + n, Kind = kind, Side = side, State = state, X = R1(at.x), Y = R1(at.y), Z = R1(at.z), Hp = hp, MaxHp = max, Destroyed = destroyed };
            }
            catch (Exception e) { Diag.Swallowed("the battle recorder's siege object", e); return null; }
        }

        // ontology:begin recorder-ground
        /// <summary>
        /// Whether a castle's or siege's object takes no part in the battle: the form of a wall section that isn't used, a ladder, tower, ram or engine that is
        /// switched off or hidden. One destroyed took part. sallyOut: the garrison comes out, or a relief strikes the camp. There the game switches every machine off
        /// as the placing ends, so that nobody works them, but they still stand there and are what is fought over: only one that is hidden takes no part.
        /// </summary>
        public static bool Idle(MissionObject o, bool sallyOut)
        {
            try { return o.IsDisabled || o is SiegeWeapon s && !s.IsDestroyed && (sallyOut ? Hidden(s) : s.IsDeactivated); }
            catch (Exception e) { Diag.Swallowed("the battle recorder's idle machine", e); return false; }
        }

        private static bool Hidden(SiegeWeapon s) => s.IsDisabled || !s.GameEntity.IsValid || !s.GameEntity.IsVisibleIncludeParents();

        /// <summary>
        /// The game keeps a wall section's whole form and its breached one as pieces under the section, each a wall of its own, and the breached one can lie metres
        /// off. Only the section itself knows whether it is breached. For such a piece: its section's place; null for any other object.
        /// </summary>
        public static Vec3? SectionPlace(MissionObject o)
        {
            try
            {
                if (!(o is WallSegment w) || !w.GameEntity.IsValid || !w.GameEntity.HasTag("solid_child") && !w.GameEntity.HasTag("broken_child")) return null;
                WeakGameEntity section = w.GameEntity.Parent;
                return section.IsValid ? section.GetFirstScriptOfType<WallSegment>()?.GetPosition() : null;
            }
            catch (Exception e) { Diag.Swallowed("the battle recorder's wall section", e); return null; }
        }

        private static readonly FieldInfo[] UnderRubble = WallGround("_underDebrisOutsideNavmeshID", "_underDebrisInsideNavmeshID", "_underDebrisGenericNavmeshID");
        private static readonly FieldInfo[] OverRubble = WallGround("_overDebrisOutsideNavmeshID", "_overDebrisInsideNavmeshID", "_overDebrisGenericNavmeshID");
        private static readonly FieldInfo[] OnSolidWall = WallGround("_onSolidWallGenericNavmeshID");

        private static FieldInfo[] WallGround(params string[] names) => Array.ConvertAll(names, n => typeof(WallSegment).GetField(n, BindingFlags.Instance | BindingFlags.NonPublic));

        private static int[] Groups(WallSegment w, FieldInfo[] fields) => Array.ConvertAll(fields, f => f != null && f.GetValue(w) is int group ? group : -1);

        /// <summary>
        /// The groups of walking ground that are shut in this battle, by what the game did with each section of the wall that has a breached form
        /// (SiegeMissionPreparationHandler, WallSegment.OnChooseUsedWallSegment): the right one first, then the left. Some maps give both the same numbers.
        /// </summary>
        public static HashSet<int> ShutGround(IEnumerable<MissionObject> objects) => ShutGround(objects, null);

        /// <summary>joined: also the groups over the rubble of each breach, which the game joins to the ground beside them; in the map's files they lie apart.</summary>
        public static HashSet<int> ShutGround(IEnumerable<MissionObject> objects, ICollection<int> joined)
        {
            var shut = new HashSet<int>();
            try
            {
                var sections = new List<WallSegment>();
                foreach (MissionObject o in objects)
                    if (o is WallSegment w && !w.IsDisabled && w.DefenseSide != FormationAI.BehaviorSide.BehaviorSideNotSet && HasBreachedForm(w)) sections.Add(w);
                sections.Sort((a, b) => ((int)b.DefenseSide).CompareTo((int)a.DefenseSide));
                foreach (WallSegment w in sections)
                {
                    ShutOrOpen(shut, w.IsBreachedWall, Groups(w, UnderRubble), Groups(w, OverRubble), Groups(w, OnSolidWall));
                    if (joined != null && w.IsBreachedWall) foreach (int g in Groups(w, OverRubble)) if (g > 0) joined.Add(g);
                }
            }
            catch (Exception e) { Diag.Swallowed("the battle recorder's shut ground", e); }
            return shut;
        }

        /// <summary>
        /// What the game does to one section's ground, in its order, so that its last word on a number holds. Breached: under the rubble shut, over it open, on the
        /// solid wall shut. Whole: over the rubble shut. TAOM's castles use one number for the ground under and over the rubble: in a breach that ground is open.
        /// </summary>
        internal static void ShutOrOpen(HashSet<int> shut, bool breached, int[] under, int[] over, int[] solid)
        {
            if (breached)
            {
                foreach (int g in under) if (g > 0) shut.Add(g);
                foreach (int g in over) shut.Remove(g);
                foreach (int g in solid) if (g > 0) shut.Add(g);
            }
            else foreach (int g in over) if (g > 0) shut.Add(g);
        }

        private static bool HasBreachedForm(WallSegment w)
        {
            if (!w.GameEntity.IsValid) return false;
            foreach (WeakGameEntity piece in w.GameEntity.GetChildren()) if (piece.HasTag("broken_child")) return true;
            return false;
        }

        /// <summary>What the helper needs to find and read a map's files, taken down on the game's thread as the battle starts.</summary>
        internal sealed class MapAsk
        {
            public string Scene, Levels;
            /// <summary>The switched-on mods' folders, in the order they load, and the folder all mods lie in.</summary>
            public List<string> Mods = new List<string>();
            public string AllMods;
            /// <summary>The field's edge (x, y pairs) and its corners.</summary>
            public List<float> Edge;
            public double MinX, MinY, MaxX, MaxY;
            /// <summary>A castle is fought over: its ground has two levels.</summary>
            public bool Castle;
            public HashSet<int> Shut, Joined;
            /// <summary>The heights the files are held against, from the game: x, y, height.</summary>
            public List<double[]> Checks = new List<double[]>();

            // the answer, written and read on the helper alone: the map when it can be trusted, else null and why not; how long the reading took (ms)
            public FieldMap Map;
            public string Why = "the map's files were not read";
            public double TookMs;
        }

        /// <summary>
        /// The game's height at CheckPoints places spread over the whole field, asked for at once as the battle starts, with the call the survey makes at each of
        /// its points. One coordinate goes up in even steps, the other by the golden ratio, so the places never lie in one line.
        /// </summary>
        internal static void AskHeights(Scene scene, MapAsk ask)
        {
            try
            {
                for (int i = 0; i < CheckPoints; i++)
                {
                    double along = (i + 0.5) / CheckPoints, across = (i + 0.5) * 0.6180339887498949 % 1.0;
                    var p = new Vec2((float)(ask.MinX + along * (ask.MaxX - ask.MinX)), (float)(ask.MinY + across * (ask.MaxY - ask.MinY)));
                    ask.Checks.Add(new double[] { p.x, p.y, scene.GetTerrainHeight(p) });
                }
            }
            catch (Exception e) { Diag.Swallowed("the battle recorder's heights to check the map by", e); }
        }

        /// <summary>
        /// On the helper: reads the map's files and keeps them when their heights agree with the game's, or why they can't be used. Of several mods with a map of
        /// this name the one loaded last comes first. Never throws.
        /// </summary>
        internal static void ReadFiles(MapAsk ask)
        {
            ask.Why = "no folder of this map was found";
            var time = Stopwatch.StartNew();
            try
            {
                foreach (string folder in Folders(ask))
                {
                    FieldMap map = MapFiles.Read(folder, ask.MinX, ask.MinY, ask.MaxX, ask.MaxY, GroundStep, ask.Castle, ask.Levels, ask.Shut, ask.Joined);
                    if (MapFiles.Agrees(map, ask.Checks))
                    {
                        map.Heights = null; map.Faces = null;   // megabytes that nobody needs any more, while the map waits for the survey and the machines
                        ask.Map = map;
                        ask.Why = null;
                        break;
                    }
                    ask.Why = map.Fault ?? "the heights in the map's files don't agree with the game's";
                }
            }
            catch (Exception e) { Diag.Swallowed("the battle recorder's map files", e); ask.Map = null; ask.Why = "reading the map's files failed: " + e.GetType().Name; }
            ask.TookMs = Math.Round(time.Elapsed.TotalMilliseconds, 1);
        }

        private static IEnumerable<string> Folders(MapAsk ask)
        {
            if (string.IsNullOrEmpty(ask.Scene)) yield break;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var mods = new List<string>(ask.Mods);
            mods.Reverse();
            if (ask.AllMods != null && Directory.Exists(ask.AllMods)) mods.AddRange(Directory.GetDirectories(ask.AllMods));
            foreach (string mod in mods)
            {
                string folder = Path.GetFullPath(Path.Combine(mod, "SceneObj", ask.Scene));
                if (seen.Add(folder) && File.Exists(Path.Combine(folder, "scene.xscene"))) yield return folder;
            }
        }
        // ontology:end recorder-ground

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
