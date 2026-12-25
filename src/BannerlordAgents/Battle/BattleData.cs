using System;
using System.Collections.Generic;
using System.Linq;

namespace BannerlordAgents.Battle
{
    // What passes between the game's side of the battle agent and everything else (ontology/contracts/battle-talk.md). Plain values only: no game types, so tests run without a
    // battle. Pairs are double[2]: {ahead, beside} in the army's own metres, or {x, y} on the map where a name says so.

    /// <summary>A formation as the agent is shown it. Of mine only the first fields are filled.</summary>
    internal sealed class BattleFormation
    {
        public string Name, Kind, Shape;
        /// <summary>In a siege: inside (the castle, its walls too) or outside.</summary>
        public string Where;
        public int Slot, Men;
        public double[] At, Map, Facing, Heading;
        public double? Width, Depth, Speed;
        /// <summary>In a siege: the height of the ground its men stand on. On a wall and in the yard below it the same metres are two places.</summary>
        public double? Z;
        // only its own
        public int? Had, Fallen, Fled, Running, Arrows, Shields, Spears, Javelins, Mounted, Morale;
        public bool? Shooting;
        /// <summary>Of its men who can shoot and have a target, by the engine's own last look: how many of a hundred have a clear shot, and how many a man of their own side in the way.</summary>
        public int? ClearShot, FriendInWay;
        public string Order, Captain;
        /// <summary>Only on my own side: my bodyguards; and whose order it has, "me" or "you" (my lieutenant).</summary>
        public bool? Guards;
        public string By;
        public List<string> Contact;
        /// <summary>Its men's middle and its facing on the map, for the distance between two blocks. Not written.</summary>
        [Newtonsoft.Json.JsonIgnore] public double[] Middle, MapFacing;
    }

    internal sealed class BattleGeneral
    {
        public string Name;
        public double[] At, Map;
    }

    /// <summary>The field at one moment.</summary>
    internal sealed class BattleMoment
    {
        public double T;
        /// <summary>Men of its side still to come; -1 when not known.</summary>
        public int ToCome = -1;
        public List<BattleFormation> Own = new List<BattleFormation>(), Theirs = new List<BattleFormation>();
        /// <summary>Formations of others who fight on the same side and take no orders from here; null when there are none.</summary>
        public List<BattleFormation> Allies;
        public BattleGeneral General;

        /// <summary>Gone: not there, or no man left. A number that isn't known (-1) is not gone.</summary>
        internal static bool Gone(BattleFormation f) => f == null || f.Men == 0;
        internal BattleFormation OwnBy(string name) => Own?.FirstOrDefault(f => BattleText.Same(f.Name, name));
        internal BattleFormation TheirsBy(string name) => Theirs?.FirstOrDefault(f => BattleText.Same(f.Name, name));
    }

    /// <summary>A thing of the ground with a name: a gate, a ladder, a marked place.</summary>
    internal sealed class BattleThing
    {
        public string Name, Kind, Side, State, Crew;
        /// <summary>On the map, with its height.</summary>
        public double X, Y, Z;
        public double[] Facing;
        public double? Width, Hp;
        /// <summary>Stones or bolts left, of its own engines.</summary>
        public int? Shots;
        /// <summary>Of a place found in the map's files: what lies on its two sides, the room behind a front (m), the most men who can close it in a shield wall, and the men in one rank on a stretch of wall.</summary>
        public string Says;
        public double? Deep;
        public int? PlugMen, Line;
    }

    internal sealed class BattleGround
    {
        /// <summary>Levels: the map's levels in force ("level_2 siege"): a castle's files hold every stage of its walls.</summary>
        public string Scene, Folder, Levels;
        /// <summary>Some x, y with the game's own height there: a map's files are only trusted when they agree with them.</summary>
        public List<double[]> Points;
        /// <summary>Groups of walking ground that are shut in this battle: under a breach's rubble, or over a wall that stands.</summary>
        public List<int> Closed;
        /// <summary>Groups of walking ground over a breach's rubble: open, and joined by the game to the ground beside them, while in the map's files they lie apart.</summary>
        public List<int> Joined;
        /// <summary>x, y pairs on the map, flattened.</summary>
        public double[] Edge, Zone;
        public bool Siege;
        /// <summary>The army's own measure on the map: its origin, and the unit vector of ahead (BattleFrameOfReference).</summary>
        [Newtonsoft.Json.JsonIgnore] public double X, Y, Ax = 1, Ay;
        public List<BattleThing> Things = new List<BattleThing>();
        /// <summary>The spots the agent has asked for, which its orders can name (BattleSpots.cs). Not written: the battle room has told them itself.</summary>
        [Newtonsoft.Json.JsonIgnore] public List<BattleThing> Spots = new List<BattleThing>();

        internal double[] ToMap(double[] p) => new[] { X + p[0] * Ax + p[1] * Ay, Y + p[0] * Ay - p[1] * Ax };
        internal double[] FromMap(double x, double y) { double dx = x - X, dy = y - Y; return new[] { dx * Ax + dy * Ay, dx * Ay - dy * Ax }; }
        internal BattleThing By(string name) => Things?.FirstOrDefault(t => BattleText.Same(t.Name, name)) ?? Spots?.FirstOrDefault(t => BattleText.Same(t.Name, name));
    }

    /// <summary>The army's own measure: the middle of the army as first set down, ahead to the middle of mine.</summary>
    internal sealed class BattleFrameOfReference
    {
        public double X, Y, Ax = 1, Ay;

        internal double[] ToMap(double[] p) => new[] { X + p[0] * Ax + p[1] * Ay, Y + p[0] * Ay - p[1] * Ax };
        internal double[] FromMap(double x, double y) { double dx = x - X, dy = y - Y; return new[] { Math.Round(dx * Ax + dy * Ay, 1), Math.Round(dx * Ay - dy * Ax, 1) }; }
        /// <summary>A direction only: no origin.</summary>
        internal double[] TurnToMap(double[] d) => new[] { d[0] * Ax + d[1] * Ay, d[0] * Ay - d[1] * Ax };
        internal double[] TurnFromMap(double dx, double dy) => new[] { Math.Round(dx * Ax + dy * Ay, 2), Math.Round(dx * Ay - dy * Ax, 2) };
    }

    internal sealed class BattleLord { public string Name; public int Men; }

    /// <summary>What is known when a battle opens.</summary>
    internal sealed class BattleAbout
    {
        public string Kind, Side, Realm, Place, Date, Campaign, Load, PlanFile, Terrain, Walls;
        public bool Siege;
        public double Hours;
        public List<BattleLord> Lords = new List<BattleLord>(), TheirLords = new List<BattleLord>();
        public int OwnMen, TheirMen;
        /// <summary>What the realm's agent had these lords doing, a line each.</summary>
        public List<string> TheirOrders;
        /// <summary>Battles the agent's memory holds that don't stand in the save now played.</summary>
        public List<string> Undone = new List<string>();
    }

    internal class BattleWake
    {
        public int N;
        public string Battle, Kind, Asks;
        public double T;
        public List<string> Why = new List<string>(), Last = new List<string>(), Changes = new List<string>();
        public BattleAbout About;
        public BattleFrameOfReference Frame;
        public BattleGround Ground;
        public BattleMoment Moment;
    }

    internal static class BattleText
    {
        internal static bool Same(string a, string b) => a != null && b != null && string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);
        internal static string N(double v) => Math.Round(v).ToString("0", System.Globalization.CultureInfo.InvariantCulture);
        internal static string At(double[] p) => p == null ? "?" : "[" + N(p[0]) + ", " + N(p[1]) + "]";
    }
}
