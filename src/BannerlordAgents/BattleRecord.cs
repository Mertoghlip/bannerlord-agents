using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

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
        public int Version = 1;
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
        /// <summary>Terrain heights on a grid over the edge: the grid's corner (x0, y0), its step and size, heights row by row (y outer), metres.</summary>
        public BattleGround Ground;
    }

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
        public string Captain;
    }

    /// <summary>One team in a frame: the tactic its AI is on.</summary>
    internal sealed class BattleTeamState
    {
        public int Team;
        public string Tactic;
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
        public List<BattleSightRow> Sight;
        /// <summary>The recorder's own time on the game's thread for this frame (ms), and the rays it cast.</summary>
        public double Ms;
        public int Rays;
    }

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
        /// <summary>order, tactic, behavior, contact, rout, deployment_end, end, note.</summary>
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
