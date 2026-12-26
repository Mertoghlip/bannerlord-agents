using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
// ontology:begin recorder-ground
using BannerlordAgents.Common;
// ontology:end recorder-ground

namespace BannerlordAgents
{
    // The battle recorder's records (0.34.0, docs/BATTLE-DISCOVERY.md, protocol/README.md "battle-(time).jsonl"). Plain values only, so the smoke
    // test can make and check them without the game; BattleRecorder (game thread) fills them, BattleLog (the helper) writes them.

    /// <summary>One team of a recorded battle, as the battle starts.</summary>
    internal sealed class BattleTeamRow
    {
        public int Team;
        /// <summary>attacker or defender.</summary>
        public string Side;
        /// <summary>player (my own team), ally (the separate allied team on my side, all run by the game's AI) or enemy.</summary>
        public string Role;
        public string Realm, General;
        /// <summary>The general's Tactics skill (-1 when the team has no general).</summary>
        public int Tactics = -1;
        public int Men;
        /// <summary>The team AI's kind and the tactics it may choose from (their class names).</summary>
        public string Ai;
        public List<string> TacticOptions;
    }

    /// <summary>The first line of a battle's file.</summary>
    internal sealed class BattleHeader
    {
        public string K = "header";
        // ontology:begin recorder-counts
        /// <summary>
        /// 1 (0.34.0): the ground's heights in the header. 2 (0.34.1): the header has none; the whole survey comes as a "ground" record once taken.
        /// 3: a formation's row names whose blows took its men off the field (By). 4: a frame says how many men are still to come (ToCome) and brings the
        /// counts of what each formation's men have (Count); the ground's line keeps the woods and the walking ground.
        /// </summary>
        public int Version = 5;
        // ontology:end recorder-counts
        public string Wall, Date, Kind, Place, Scene, Load, Run;
        public double Hours;
        /// <summary>The ground was made from the campaign map by the generated-battlefields mod (scene scn_generated...).</summary>
        public bool Generated;
        public bool Siege;
        public double Hz;
        public List<BattleTeamRow> Teams = new List<BattleTeamRow>();
        /// <summary>The battle's edge (the game's boundary named in BoundaryName), as x, y pairs in metres.</summary>
        public List<float> Boundary;
        public string BoundaryName;
        /// <summary>Version 1 only: terrain heights on a coarse grid over the edge (since version 2 the "ground" record).</summary>
        public BattleGround Ground;
    }

    /// <summary>
    /// The survey of the battle's ground (0.34.1), taken over the first frames a little at a time and written once whole (a "ground" line): on a grid over
    /// the edge, row by row (y outer), each point's terrain height, the height of anything standing on it (walls, buildings, rocks, trees' trunks; 0 for
    /// none), whether soldiers can walk there (the walking map), the depth of any water, and what the ground is made of; then the places the map's maker
    /// marked for the game's AI (high ground, choke points, cliffs, forests, difficult ground) and the castle's and the siege's objects as they stood.
    /// </summary>
    internal sealed class BattleGroundScan
    {
        public string K = "ground";
        public float X0, Y0, Step;
        public int Nx, Ny;
        public List<float> Heights, Surface, Water;
        /// <summary>One character a point: 1 soldiers can walk there, 0 not.</summary>
        public string Walk;
        /// <summary>The ground's materials by name, and one index into them a point (-1 unknown).</summary>
        public List<string> Materials;
        public List<int> Material;
        /// <summary>How the material grid was checked: the terrain's own node heights against the height read at the same points (mean difference, m).</summary>
        public string MaterialCheck;
        public List<BattlePlace> Places;
        public List<BattleObjectRow> Objects;
        /// <summary>When it was whole (battle time), its cost on the game's thread in all (ms), over how many frames, and its points.</summary>
        public double T, Ms;
        public int Frames, Points;
        // ontology:begin recorder-ground
        public const string FromFiles = "files", FromSurvey = "survey", WoodsListed = "listed", WoodsPainted = "painted", WoodsNotKnown = "none known";

        /// <summary>
        /// Which of the two the walking ground is from: the map's own files (then WalkRuns), or this survey (then Walk), and why the files, or a part of them,
        /// were not used; null when all of them were.
        /// </summary>
        public string Source = FromSurvey, Fault;
        /// <summary>The walking ground from the files (FieldMap.Walk, packed by Runs) on a grid of its own.</summary>
        public double? WalkX0, WalkY0, WalkStep;
        public int? WalkNx, WalkNy;
        public string WalkRuns;
        /// <summary>
        /// What is known of the woods. Listed: every tree by its place. Painted: areas, and how thickly they stand, with the trees that are listed besides. None
        /// known: that isn't the same as no trees.
        /// </summary>
        public string Woods = WoodsNotKnown;
        /// <summary>x, y of each listed tree within the field's edge, flattened, one decimal; null when the map lists none.</summary>
        public List<float> Trees;
        /// <summary>The painted woods from WalkX0, WalkY0: 0 (none) to 15 a point, packed by Runs.</summary>
        public double? WoodStep;
        public int? WoodNx, WoodNy;
        public string WoodRuns;

        /// <summary>
        /// Takes over what the map's files hold. map: null when none could be trusted. fault: why not. edge: the field's edge as x, y pairs (the header's
        /// Boundary); null keeps every tree of the rectangle.
        /// </summary>
        internal void Keep(FieldMap map, string fault, IList<float> edge)
        {
            Fault = fault;
            if (map == null) return;
            Fault = map.Fault;
            if (map.Walk != null && map.Walk.Length > 0)
            {
                WalkRuns = Runs.Pack(map.Walk);
                WalkNx = map.Nx; WalkNy = map.Ny; WalkStep = map.Step;
                Source = FromFiles;
            }
            if (WalkRuns != null || map.Wood != null) { WalkX0 = map.X0; WalkY0 = map.Y0; }
            if (map.TreesListed)
            {
                Trees = new List<float>();
                foreach (double[] t in map.Trees)
                    if (Inside(edge, t[0], t[1])) { Trees.Add((float)Math.Round(t[0], 1)); Trees.Add((float)Math.Round(t[1], 1)); }
            }
            bool some = false;
            if (map.Wood != null)
            {
                var thick = new byte[map.Wood.Length];
                for (int i = 0; i < thick.Length; i++) { thick[i] = (byte)Math.Round(map.Wood[i] / 17.0); some |= thick[i] > 0; }
                WoodRuns = Runs.Pack(thick);
                WoodStep = map.WoodStep; WoodNx = map.WoodNx; WoodNy = map.WoodNy;
            }
            Woods = some ? WoodsPainted : map.TreesListed ? WoodsListed : map.Wood != null ? WoodsPainted : WoodsNotKnown;
        }

        /// <summary>Whether a place lies within the edge, by how often a line from it crosses it.</summary>
        private static bool Inside(IList<float> edge, double x, double y)
        {
            if (edge == null || edge.Count < 6) return true;
            bool inside = false;
            for (int i = 0, j = edge.Count - 2; i + 1 < edge.Count; j = i, i += 2)
            {
                double xi = edge[i], yi = edge[i + 1], xj = edge[j], yj = edge[j + 1];
                if (yi > y != yj > y && x < (xj - xi) * (y - yi) / (yj - yi) + xi) inside = !inside;
            }
            return inside;
        }
        // ontology:end recorder-ground
    }

    /// <summary>A place the map's maker marked for the game's AI: a tactical position (Regional, HighGround, ChokePoint, Cliff, SpecialMissionPosition) or region (Forest, DifficultTerrain, Opening).</summary>
    internal sealed class BattlePlace
    {
        /// <summary>position or region.</summary>
        public string What;
        public string Kind, Region;
        public float X, Y;
        public float? Dx, Dy, Width, Radius, Slope;
        public bool Insurmountable;
    }

    /// <summary>A castle's or a siege's object: gate, wall section, ram, tower, ladder, catapult, ballista.</summary>
    internal sealed class BattleObjectRow
    {
        public string Id, Kind, Side, State;
        public float X, Y, Z;
        public float? Hp, MaxHp;
        public bool Destroyed;
    }

    // ontology:begin recorder-ground
    internal static class BattleObjects
    {
        private const double OneSection = 1.0;

        /// <summary>
        /// What the survey may write down. One row for each wall section: rows of kind "wall" closer than 1 m to each other are one section, breached if one of
        /// them is. Rows whose machine takes no part (idle) are left out. Outside a siege walls and gates become obstacles.
        /// </summary>
        internal static List<BattleObjectRow> Tidy(IEnumerable<KeyValuePair<BattleObjectRow, bool>> rowsAndIdle, bool siege) => Tidy(rowsAndIdle, siege, null);

        /// <summary>The same, and in stands for each given row the one it now stands under: its own, or its section's. Rows left out aren't in it.</summary>
        internal static List<BattleObjectRow> Tidy(IEnumerable<KeyValuePair<BattleObjectRow, bool>> rowsAndIdle, bool siege, IDictionary<BattleObjectRow, BattleObjectRow> stands)
        {
            var given = new List<BattleObjectRow>();
            if (rowsAndIdle != null) foreach (KeyValuePair<BattleObjectRow, bool> r in rowsAndIdle) if (r.Key != null && !r.Value) given.Add(r.Key);
            // each row's section by its first row's number; a chain of near rows is one section whatever their order
            var first = new int[given.Count];
            for (int i = 0; i < first.Length; i++)
            {
                first[i] = i;
                if (given[i].Kind != "wall") continue;
                for (int j = 0; j < i; j++)
                {
                    if (given[j].Kind != "wall" || first[j] == first[i] || !Near(given[i], given[j])) continue;
                    int low = Math.Min(first[i], first[j]), high = Math.Max(first[i], first[j]);
                    for (int k = 0; k <= i; k++) if (first[k] == high) first[k] = low;
                }
            }
            var tidy = new List<BattleObjectRow>();
            var stays = new BattleObjectRow[given.Count];
            for (int i = 0; i < given.Count; i++)
            {
                BattleObjectRow r = given[i];
                if (first[i] == i)
                {
                    bool scenery = !siege && (r.Kind == "wall" || r.Kind == "gate");
                    tidy.Add(stays[i] = new BattleObjectRow
                    {
                        Id = r.Id, Kind = scenery ? "obstacle" : r.Kind, Side = scenery ? null : r.Side, State = r.State, X = r.X, Y = r.Y, Z = r.Z,
                        Hp = r.Hp, MaxHp = r.MaxHp, Destroyed = r.Destroyed
                    });
                }
                else if (r.State == "breached") stays[first[i]].State = r.State;
                if (stands != null) stands[r] = stays[first[i]];
            }
            return tidy;
        }

        /// <summary>Closer than 1 m, heights included. The places are kept in tenths, which a float holds only nearly: a hair under 1 m is 1 m.</summary>
        private static bool Near(BattleObjectRow a, BattleObjectRow b)
        {
            double x = (double)a.X - b.X, y = (double)a.Y - b.Y, z = (double)a.Z - b.Z;
            return Math.Sqrt(x * x + y * y + z * z) < OneSection - 1e-4;
        }
    }
    // ontology:end recorder-ground

    internal sealed class BattleGround
    {
        public float X0, Y0, Step;
        public int Nx, Ny;
        public List<float> Heights;
    }

    /// <summary>One formation in a frame.</summary>
    internal sealed class BattleFormationRow
    {
        /// <summary>Team and slot: "t1f0".</summary>
        public string Id;
        public int Team, Slot;
        /// <summary>The formation's class (Infantry, Ranged, Cavalry, HorseArcher, Skirmisher, HeavyInfantry, LightCavalry, HeavyCavalry, General, Bodyguard).</summary>
        public string Class;
        public int Men;
        /// <summary>Average position (x, y), the facing it holds (dx, dy), width and depth, metres.</summary>
        public float X, Y, Dx, Dy, W, D;
        /// <summary>The height at which its men stand in the middle; and in a siege how many of them stand on a wall, where that is known.</summary>
        public double? Z;
        public int? Up;
        public string Arrangement, Move, Facing, Firing, Form;
        /// <summary>Where the movement order points, when it has a place; the formation it targets.</summary>
        public float? Tx, Ty;
        public string Target;
        /// <summary>Its orders come from the game's AI (false: from the player).</summary>
        public bool Ai;
        /// <summary>The formation AI's active behaviour and its weight, and the other behaviours' weights the tactic set (class name, weight).</summary>
        public string Behavior;
        public float? BehaviorWeight;
        public Dictionary<string, float> Weights;
        /// <summary>Average morale of its men (0-100), the men running away, and its losses since the frame before (killed, knocked out, fled).</summary>
        public float Morale;
        public int Routing, Killed, Wounded, Fled;
        // ontology:begin recorder-strikers
        /// <summary>Its killed and knocked out since the frame before by striker (BattleStrikers.Name), adding up to Killed and Wounded; null for none.</summary>
        public Dictionary<string, int> By;
        // ontology:end recorder-strikers
        public string Captain;
    }

    // ontology:begin recorder-strikers
    /// <summary>The names the recording gives to whoever struck a man down.</summary>
    internal static class BattleStrikers
    {
        public const string Me = "me", Unknown = "unknown", Engines = "engines:";

        /// <summary>
        /// The striker's name. known: the game named someone; me: he is the player in person; engine: the blow was a siege engine's shot, which goes
        /// before me, so an engine I work myself counts as the engines; side: "attacker" or "defender", the striker's; formation: his formation's id.
        /// Never null or empty: "unknown" when nobody was named, or when what was named leads to no one.
        /// </summary>
        internal static string Name(bool known, bool me, bool engine, string side, string formation)
        {
            if (!known) return Unknown;
            if (engine) return string.IsNullOrEmpty(side) ? Unknown : Engines + side;
            if (me) return Me;
            return string.IsNullOrEmpty(formation) ? Unknown : formation;
        }
    }

    /// <summary>One battle's losses by striker, between one frame and the next. Game thread only.</summary>
    internal sealed class BattleStrikerCount
    {
        private readonly Dictionary<string, Dictionary<string, int>> _fell = new Dictionary<string, Dictionary<string, int>>();

        /// <summary>One man of this formation killed or knocked out.</summary>
        internal void Fell(string formation, string striker)
        {
            if (!_fell.TryGetValue(formation, out Dictionary<string, int> by)) _fell[formation] = by = new Dictionary<string, int>();
            by.TryGetValue(striker, out int men);
            by[striker] = men + 1;
        }

        /// <summary>This formation's losses by striker since the last Take, then forgotten; null for none.</summary>
        internal Dictionary<string, int> Take(string formation)
        {
            if (!_fell.TryGetValue(formation, out Dictionary<string, int> by)) return null;
            _fell.Remove(formation);
            return by;
        }
    }
    // ontology:end recorder-strikers

    /// <summary>One team in a frame: the tactic its AI is on.</summary>
    internal sealed class BattleTeamState
    {
        public int Team;
        public string Tactic;
        /// <summary>The tactic's own stage where the game keeps one (0.34.1: a siege's DefendCastle and BreachWalls).</summary>
        public string Stage;
        public int Men;
    }

    /// <summary>What one team could see of another's formations in a frame, by the recorder's stand-in (docs/BATTLE-DISCOVERY.md "Sight").</summary>
    internal sealed class BattleSightRow
    {
        public int Team;
        /// <summary>Enemy formations seen (ids), and those tested and found hidden.</summary>
        public List<string> Seen, Hidden;
    }

    /// <summary>A frame: battle time in seconds and every formation with men.</summary>
    internal sealed class BattleFrame
    {
        public string K = "frame";
        public int N;
        public double T;
        public List<BattleTeamState> Teams = new List<BattleTeamState>();
        public List<BattleFormationRow> F = new List<BattleFormationRow>();
        /// <summary>A thin sample of soldiers: x, y, team for each, flattened (every soldier when few, else an even share).</summary>
        public List<float> A;
        /// <summary>The height of each soldier of the sample, in the same order.</summary>
        public List<float> Az;
        public List<BattleSightRow> Sight;
        // ontology:begin recorder-counts
        /// <summary>By side, the men the game would still send in; BattleKitRow.NotKnown, as a new frame starts, until it is had.</summary>
        public Dictionary<string, int> ToCome = new Dictionary<string, int> { ["attacker"] = BattleKitRow.NotKnown, ["defender"] = BattleKitRow.NotKnown };
        /// <summary>The count that ended since the frame before, finished or dropped; null (left out) when none did.</summary>
        public BattleCountRow Count;
        // ontology:end recorder-counts
        /// <summary>The recorder's own time on the game's thread for this frame (ms), and the rays it cast.</summary>
        public double Ms;
        public int Rays;
        /// <summary>The game tidied its memory during this frame, so its time says nothing of the recorder; null when it didn't.</summary>
        public bool? Gc;
    }

    /// <summary>Whether the recorder took too long. A frame in which the game tidied its memory isn't the recorder's fault.</summary>
    internal static class BattleBudget
    {
        internal static bool Over(double ms, double most, bool gc) => !gc && ms > most;
    }

    // ontology:begin recorder-counts
    /// <summary>One man as the count finds him.</summary>
    internal struct BattleKit
    {
        /// <summary>Bow: he has a bow or a crossbow, whether or not anything is left to shoot. Spear: a weapon the game sorts as a pole weapon.</summary>
        public bool Bow, Shield, Spear, Mounted;
        /// <summary>What he has left: arrows and bolts; javelins and all else the game sorts as thrown.</summary>
        public int Arrows, Javelins;
        /// <summary>His step of training, 0 to 7. Any other number: not known, and he stands on none of them.</summary>
        public int Step;
        /// <summary>The game's own last answer about his target, 0 to 4 as the game numbers it; null for a man without a bow or with nothing left to shoot. What the numbers mean isn't certain.</summary>
        public int? Sight;
    }

    /// <summary>What one formation's men have, added up by a count.</summary>
    internal sealed class BattleKitRow
    {
        /// <summary>A number that couldn't be had.</summary>
        public const int NotKnown = -1;
        /// <summary>The game's steps of training.</summary>
        public const int StepCount = 8;

        /// <summary>Arrows and bolts left; men with a bow or crossbow; those of them with nothing left to shoot.</summary>
        public int Arrows, Archers, Dry;
        /// <summary>Men with a shield, men with a spear; thrown weapons left, men who have any; men mounted.</summary>
        public int Shields, Spears, Javelins, Throwers, Mounted;
        /// <summary>Men on each step of training, step 0 first.</summary>
        public int[] Steps = new int[StepCount];
        /// <summary>Of the men with something to shoot, how many had each of the game's answers about their target.</summary>
        public int[] Sight = new int[5];

        internal void Add(BattleKit man)
        {
            if (man.Sight.HasValue && man.Sight.Value >= 0 && man.Sight.Value < Sight.Length) Sight[man.Sight.Value]++;
            Arrows += man.Arrows;
            if (man.Bow) { Archers++; if (man.Arrows <= 0) Dry++; }
            if (man.Shield) Shields++;
            if (man.Spear) Spears++;
            Javelins += man.Javelins;
            if (man.Javelins > 0) Throwers++;
            if (man.Mounted) Mounted++;
            if (man.Step >= 0 && man.Step < StepCount) Steps[man.Step]++;
        }
    }

    /// <summary>A count that ended: the battle time it began and ended at, and each formation's row by its id; not known (F null) when it was dropped.</summary>
    internal sealed class BattleCountRow
    {
        public double From, To;
        public bool Known;
        public Dictionary<string, BattleKitRow> F;
    }

    /// <summary>
    /// The counting of what the men have, spread over the game's frames: one pass through the men on the field, each looked at once, in the formation he is in
    /// when his turn comes. A count that isn't finished when the next is due, or when the battle ends, is dropped whole. T is a man; the count asks nothing of
    /// him itself. Game thread only.
    /// </summary>
    internal sealed class BattleKitCount<T>
    {
        private readonly double _every;
        private readonly List<T> _men = new List<T>();
        private Dictionary<string, BattleKitRow> _rows;
        private int _next, _failed;
        private double _from;
        private bool _begun, _running, _over;
        private BattleCountRow _ended;

        internal BattleKitCount(double everySeconds) { _every = everySeconds; }

        /// <summary>
        /// Once in every game frame in which no snapshot is written. t: battle time. men: all men on the field now, asked once, when a count begins. read: a
        /// man's formation id and what he has; null when he is gone or in no formation, and he is then left out. timeLeft: false once this frame's time is
        /// used up; asked after every man, so at least one man is counted in a frame.
        /// </summary>
        internal void Tick(double t, Func<IReadOnlyList<T>> men, Func<T, KeyValuePair<string, BattleKit>?> read, Func<bool> timeLeft)
        {
            if (_over) return;
            if (!_begun || t - _from > _every - 1e-9)   // battle time comes in hundredths, which a double holds only nearly
            {
                if (_running) Drop(t);
                if (!Begin(t, men)) return;
            }
            if (!_running) return;
            for (bool more = true; more && _next < _men.Count; more = timeLeft()) Look(_men[_next++], read);
            if (_next < _men.Count) return;
            if (_failed > 0 && _failed == _men.Count) Drop(t);   // nobody could be asked: that isn't the same as nobody having anything
            else Stop(new BattleCountRow { From = _from, To = t, Known = true, F = _rows });
        }

        /// <summary>The count that ended last, finished or dropped, and not yet taken; else null. Taking forgets it.</summary>
        internal BattleCountRow Take()
        {
            BattleCountRow r = _ended;
            _ended = null;
            return r;
        }

        /// <summary>The battle ends at t: a count still running is dropped (then Take gives it), and no other begins.</summary>
        internal void End(double t)
        {
            if (_running) Drop(t);
            _over = true;
        }

        /// <summary>A new count, if there is anyone to count; the first waits for the first men. Men who can't be had make a count that isn't known.</summary>
        private bool Begin(double t, Func<IReadOnlyList<T>> men)
        {
            _men.Clear();
            bool had = false;
            try
            {
                IReadOnlyList<T> now = men();
                if (now != null) for (int i = 0; i < now.Count; i++) _men.Add(now[i]);
                had = true;
            }
            catch (Exception) { _men.Clear(); }
            if (had && _men.Count == 0 && !_begun) return false;
            _begun = _running = true;
            _from = t;
            _next = _failed = 0;
            _rows = new Dictionary<string, BattleKitRow>();
            if (!had) Drop(t);
            return had;
        }

        private void Look(T man, Func<T, KeyValuePair<string, BattleKit>?> read)
        {
            KeyValuePair<string, BattleKit>? r;
            try { r = read(man); }
            catch (Exception) { _failed++; return; }   // left out, like a man who is gone
            if (r == null || r.Value.Key == null) return;
            if (!_rows.TryGetValue(r.Value.Key, out BattleKitRow row)) _rows[r.Value.Key] = row = new BattleKitRow();
            row.Add(r.Value.Value);
        }

        private void Drop(double t) => Stop(new BattleCountRow { From = _from, To = t, Known = false });

        private void Stop(BattleCountRow ended)
        {
            _ended = ended;
            _running = false;
            _rows = null;
            _men.Clear();   // nobody is held on to between counts
        }
    }
    // ontology:end recorder-counts

    /// <summary>
    /// Something that happened between frames: an order (what, whom, where, through which path), the team AI's tactic changing, a formation's behaviour
    /// changing, two formations meeting, a formation routing, the deployment's end, the battle's end.
    /// </summary>
    internal sealed class BattleEvent
    {
        public string K = "event";
        public double T;
        /// <summary>The frame it came after.</summary>
        public int N;
        /// <summary>order, tactic, stage (0.34.1), behavior, contact, rout, retreat (0.34.1: men running on an order, not in panic), object (0.34.1: a gate, wall or siege engine changed), deployment_end, result (0.34.1), note.</summary>
        public string What;
        public int? Team;
        public List<string> Formations;
        public string Order, Path, From, To, Target, Text;
        public float? X, Y, X2, Y2, Dx, Dy, Width;
        public int? Count;
        public Dictionary<string, float> Weights;
    }

    /// <summary>The last line: totals and the recorder's own cost.</summary>
    internal sealed class BattleRecordEnd
    {
        public string K = "end";
        public double T;
        public int Frames, Events, Orders, TacticChanges, BehaviorChanges;
        public string Result;
        /// <summary>Recorder time on the game's thread: per frame written (median, 95th, worst) and per game frame between them (worst), ms; frames over budget.</summary>
        public double FrameMsMedian, FrameMsP95, FrameMsMax, TickMsMax;
        public int OverBudget, Rays;
        public string Wall;
    }

    /// <summary>The helper's half of the battle recorder: one file per battle, appended a line at a time (never on the game's thread).</summary>
    internal static class BattleLog
    {
        private static string _file;

        public static string File => _file;

        /// <summary>A new battle's file in the campaign's data folder: battle-(yyyyMMdd-HHmmss).jsonl, its header first.</summary>
        public static string Start(string dataDir, BattleHeader header, DateTime wall)
        {
            Directory.CreateDirectory(dataDir);
            string name = "battle-" + wall.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            string path = Path.Combine(dataDir, name + ".jsonl");
            for (int i = 2; System.IO.File.Exists(path); i++) path = Path.Combine(dataDir, name + "-" + i + ".jsonl");
            _file = path;
            Files.Append(path, Json.Line(header));
            return path;
        }

        public static void Add(object record)
        {
            if (_file != null) Files.Append(_file, Json.Line(record));
        }

        public static void Finish(BattleRecordEnd end)
        {
            if (_file == null) return;
            Files.Append(_file, Json.Line(end));
            Files.Close(_file);
            _file = null;
        }

        /// <summary>Median, 95th and worst of a list of timings (ms).</summary>
        public static void Spread(List<double> ms, out double median, out double p95, out double max)
        {
            median = p95 = max = 0;
            if (ms == null || ms.Count == 0) return;
            var s = new List<double>(ms);
            s.Sort();
            median = s[s.Count / 2];
            p95 = s[Math.Min(s.Count - 1, (int)Math.Ceiling(s.Count * 0.95) - 1)];
            max = s[s.Count - 1];
        }
    }
}
