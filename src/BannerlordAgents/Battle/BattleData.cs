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
        /// <summary>Of either side: how many of its men have fallen or fled off the field so far, for written orders (battle-written.lost-of-theirs).</summary>
        public int? Losses;
        public int? Had, Fallen, Fled, Running, Arrows, Shields, Spears, Javelins, Mounted, Morale;
        public bool? Shooting;
        public string Order, Captain;
        /// <summary>
        /// The ground its men really stand on (battle-words.block): its middle {ahead, beside}, and its width and depth, turned the way it faces. Width and Depth are those of the ranks the
        /// game has planned, which reach far back where men find no ground.
        /// </summary>
        public double[] Centre, Block;
        /// <summary>The nearest formation of the other side, and the ground between the two blocks (m).</summary>
        public string Nearest;
        public double? Gap;
        /// <summary>Its men who stand at the place its order names, and how many have ground there; null when it names none, or when that isn't known.</summary>
        public int? There, Room;
        public bool? Arrived;
        /// <summary>Too few stand there to have arrived, and nobody more comes.</summary>
        public bool? NoMore;
        /// <summary>In a siege: its men who stand on a wall.</summary>
        public int? OnWall;
        /// <summary>
        /// Of a line it stands along (contract battle-shaped, section 7): the places it has, those from which a man with something to shoot can shoot out, who waits and where, who stands on
        /// other floors of a tower the line passes, and in the fight how many have a free shot at this moment. There counts the places taken. Null without such an order.
        /// </summary>
        public int? Places, CanShoot, Waiting, OtherFloors, FreeShots;
        /// <summary>Of that line: its men for whom there is no ground at all, not even to wait. They stay where they stand, and don't count among those who wait.</summary>
        public int? NoRoom;
        public string WaitAt;
        /// <summary>Of that line, in metres: its length, how much of it the enemy holds, and how much offers no ground. Thin: its men stand far apart.</summary>
        public double? Length, HeldBy, LeftOut;
        public bool? Thin;
        /// <summary>Men it has had who are in other formations now.</summary>
        public int? MovedOn;
        /// <summary>Its order is a retreat.</summary>
        public bool? Retreats;
        /// <summary>What brought its men down so far.</summary>
        public BattleFelled Felled;
        /// <summary>Only on my own side: my bodyguards; and whose order it has, "me" or "you" (my lieutenant).</summary>
        public bool? Guards;
        /// <summary>Only on my own side: the number under which I know it, the order menu's: its place in the army, counted from one. Null behind the eight places, where my guards mostly are.</summary>
        public int? Group;
        public string By;
        public List<string> Contact;
        /// <summary>Its men's middle on the map. Not written.</summary>
        [Newtonsoft.Json.JsonIgnore] public double[] Middle;
    }

    /// <summary>What brought men down: arrows and all that is thrown, engines, weapons in the hand, anything else (a fall, a fire).</summary>
    internal sealed class BattleFelled
    {
        public int Arrows, Engines, Hand, Other;
        internal BattleFelled Copy() => new BattleFelled { Arrows = Arrows, Engines = Engines, Hand = Hand, Other = Other };
        /// <summary>In words what came on top since an earlier count; "" when nothing did.</summary>
        internal string Since(BattleFelled was)
        {
            var l = new List<string>();
            void Say(string what, int now, int then) { if (now > then) l.Add(what + " " + (now - then)); }
            Say("arrows and javelins", Arrows, was?.Arrows ?? 0);
            Say("engines", Engines, was?.Engines ?? 0);
            Say("weapons in the hand", Hand, was?.Hand ?? 0);
            Say("something else", Other, was?.Other ?? 0);
            return string.Join(", ", l);
        }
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
        /// <summary>Of both armies the men fallen since the battle began, of the other one those still to come, and of the fallen those an engine brought down; -1 when not known.</summary>
        public int Fallen = -1, TheirFallen = -1, TheirToCome = -1, ToEngines = -1, TheirToEngines = -1;
        /// <summary>Where its new men arrive, {ahead, beside}; null until the first have come.</summary>
        public double[] NewMenAt;
        public List<BattleFormation> Own = new List<BattleFormation>(), Theirs = new List<BattleFormation>();
        /// <summary>Formations of others who fight on the same side and take no orders from here; null when there are none.</summary>
        public List<BattleFormation> Allies;
        public BattleGeneral General;
        /// <summary>In a siege: the castle's sides, and of each machine, gate and engine whether it still works (contract battle-my-sieges). Not written: they are read anew at each look.</summary>
        [Newtonsoft.Json.JsonIgnore] public List<BattleCastleSide> Sides;
        [Newtonsoft.Json.JsonIgnore] public Dictionary<string, bool> Works;

        /// <summary>Formations of its own that couldn't be looked at just now, by name; null when there are none. They are neither there nor gone.</summary>
        [Newtonsoft.Json.JsonIgnore] public HashSet<string> Unread;
        internal bool NotRead(object name) => Unread != null && name is string s && Unread.Contains(s.Trim());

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
        /// <summary>How many men have ground there in ranks, on a stretch of wall; null where it isn't known.</summary>
        public int? Room;
        /// <summary>Of an engine of its own: what of the other side it could hit now.</summary>
        public List<string> CanHit;
        /// <summary>Of a piece of wall: what leads there, its side's tower or its ladders, whether they are set up or not. A storm has only one of the two.</summary>
        public string LedBy;
    }

    /// <summary>
    /// An engine told to shoot at a place shoots only while somebody of the other side is near it (battle-siege.empty-spot): whether it waits now, and the two times on which whoever
    /// commands it is told, the first wait and the first going on after one (battle-siege.empty-told). No game types.
    /// </summary>
    internal sealed class BattleSpotWait
    {
        /// <summary>So near to the place somebody must be, height included (battle-siege.spot-near, m).</summary>
        internal const double Near = 10;
        // until the first look nobody knows whether anybody is there
        private volatile bool _waits = true;
        private bool _looked, _toldWait, _toldOn;
        /// <summary>It holds its shots now; read beside the game's thread.</summary>
        internal bool Waits => _waits;
        /// <summary>For its line in the table: it has been looked at, and nobody is there.</summary>
        internal bool Empty => _looked && _waits;

        internal static bool IsNear(double dx, double dy, double dz) => dx * dx + dy * dy + dz * dz <= Near * Near;

        /// <summary>somebody: a man of theirs who isn't running away is near the place now. True: it began to wait, false: it goes on, each told once; null: nothing is to be told.</summary>
        internal bool? Look(bool somebody)
        {
            bool was = _waits;
            _looked = true;
            _waits = !somebody;
            if (_waits) { if (_toldWait) return null; _toldWait = true; return true; }
            if (!was || !_toldWait || _toldOn) return null;
            _toldOn = true;
            return false;
        }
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
        /// <summary>The side the outer gate is on: left, middle or right. "gate" as a side means that one.</summary>
        public string GateSide;
        /// <summary>The spots the agent has asked for, which its orders can name (BattleSpots.cs). Not written: the battle room has told them itself.</summary>
        [Newtonsoft.Json.JsonIgnore] public List<BattleThing> Spots = new List<BattleThing>();

        internal double[] ToMap(double[] p) => new[] { X + p[0] * Ax + p[1] * Ay, Y + p[0] * Ay - p[1] * Ax };
        internal double[] FromMap(double x, double y) { double dx = x - X, dy = y - Y; return new[] { dx * Ax + dy * Ay, dx * Ay - dy * Ax }; }
        /// <summary>A side as it is called here: "gate" becomes the one the gate is on.</summary>
        internal string SideOf(string word) => BattleText.Same(word, "gate") ? GateSide ?? "middle" : word?.Trim().ToLowerInvariant();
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
        public string Kind, Side, Realm, Place, Date, Campaign, Load, Terrain, Walls;
        /// <summary>The memory folder of the realm's agent for this campaign, its full path: the battle room reads the plan there (BattlePlan). Null without such an agent.</summary>
        public string PlanFolder;
        /// <summary>The lord who leads its side, null when a garrison does; and the castle, town or village the battle is at, null in the open.</summary>
        public string Leader, LeaderId, PlaceId;
        /// <summary>True when the realm of the lord who leads has an agent that is switched on; else null, and then left out.</summary>
        public bool? RealmAgent;
        /// <summary>Id to name, for what the realm's agent has written: every castle, town, village and living lord, and the spots around the battle. Null on my own side.</summary>
        public Dictionary<string, string> Names;
        public bool Siege;
        public double Hours;
        public List<BattleLord> Lords = new List<BattleLord>(), TheirLords = new List<BattleLord>();
        public int OwnMen, TheirMen;
        /// <summary>What the realm's agent had these lords doing, a line each.</summary>
        public List<string> TheirOrders;
        /// <summary>An army that attacks me in the open may retreat, and what is left of it stays on the map. Nothing in the game sets it: every battle is to the death (battle-retreat.every-battle).</summary>
        public bool OpenRetreat;
        /// <summary>How new men come (BattleNewMen.Way): "behind" their formation, or null for the old way.</summary>
        public string NewMen;
        /// <summary>What is asked of it as the attacker, in numbers; null when nothing is.</summary>
        public BattleAttackNumbers Attack;
        /// <summary>Battles the agent's memory holds that don't stand in the save now played.</summary>
        public List<string> Undone = new List<string>();
    }

    internal class BattleWake
    {
        public int N;
        public string Battle, Kind, Asks;
        public double T;
        public List<string> Why = new List<string>(), Last = new List<string>(), Changes = new List<string>();
        /// <summary>The word of the realm's agent, a line each: with the first wake, and again only when it changed. Null: nothing of it in this wake.</summary>
        public List<string> Word;
        /// <summary>Once the losses in the word are reached, for the wakes after the one that said so; else null.</summary>
        public string WordPassed;
        /// <summary>False in the wake that shows the field when no place can be carried out in this battle; else null (battle-placing.none-told).</summary>
        public bool? SetsDown;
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
