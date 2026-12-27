using System;
using System.Collections.Generic;
using HarmonyLib;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using Shape = TaleWorlds.MountAndBlade.ArrangementOrder.ArrangementOrderEnum;

namespace BannerlordAgents.Battle
{
    /// <summary>
    /// One formation along the line I drew, or scattered over the walls: its places as the game's files and ranks ask for them. The game asks from several threads at once, so what they
    /// read here is never changed once it is made, only put in the place of what was there.
    /// </summary>
    internal sealed class ShapedHeld
    {
        internal readonly Formation F;
        internal readonly ShapedAsk Ask;
        internal readonly ShapedResult Plan;
        internal readonly Shape Shape;
        /// <summary>A scatter: our stations come on top of the game's own places, and its order stays what it is.</summary>
        internal readonly bool Scatter;
        /// <summary>Its places are shooting places on a castle's walls: each man has his own (ShapedSeats). Else a man's place goes by his file and rank.</summary>
        internal readonly bool ByMan;
        internal readonly WorldPosition Middle;
        /// <summary>Which way the formation as a whole looks: the mean of its front. In a ring that is nearly closed it is the way its middle man looks.</summary>
        internal readonly Vec2 Way;
        /// <summary>How many places the front has.</summary>
        internal readonly int Front;

        /// <summary>Where those wait who have no place along it, by name, as an agent's order found it.</summary>
        internal string WaitAt;
        /// <summary>For how many the line has room in this spacing; worked out when somebody asks for the first time.</summary>
        internal int? Room;

        private readonly WorldPosition[] _at;
        private readonly Vec2[] _face;
        private volatile ShapedFiles _files;
        private volatile HashSet<int> _shooters = new HashSet<int>();
        private volatile bool _ended;

        internal ShapedHeld(Formation f, ShapedAsk ask, ShapedResult plan, Shape shape, bool scatter, Func<ShapedPlace, WorldPosition> of)
        {
            F = f; Ask = ask; Plan = plan; Shape = shape; Scatter = scatter;
            ByMan = scatter || plan.Places.Exists(p => p.Station >= 0);
            _at = new WorldPosition[plan.Places.Count];
            _face = new Vec2[_at.Length];
            double x = 0, y = 0;
            for (int i = 0; i < _at.Length; i++)
            {
                ShapedPlace p = plan.Places[i];
                _at[i] = of(p);
                _face[i] = new Vec2((float)p.Fx, (float)p.Fy);
                long key = Key(p.X, p.Y);
                if (!_squares.TryGetValue(key, out List<ShapedPlace> square)) _squares[key] = square = new List<ShapedPlace>();
                square.Add(p);
                if (p.Row != 0) continue;
                Front++;
                x += p.Fx; y += p.Fy;
            }
            int mid = Mid(plan.Places, Front);
            Middle = _at[mid];
            double l = Math.Sqrt(x * x + y * y);
            Way = l < 0.2 * Front ? _face[mid] : new Vec2((float)(x / l), (float)(y / l));
        }

        /// <summary>The front's man who stands halfway along it.</summary>
        private static int Mid(List<ShapedPlace> places, int front)
        {
            var row = new List<int>();
            for (int i = 0; i < places.Count; i++) if (places[i].Row == 0) row.Add(i);
            row.Sort((a, b) => places[a].Along.CompareTo(places[b].Along));
            return row[row.Count / 2];
        }

        // ---------------------------------------------------------------- does it still stand

        /// <summary>Another order has come: from this moment on the game's own places count.</summary>
        internal void End() => _ended = true;
        /// <summary>An order to march was given. The game itself gives the same one anew, for instance when I choose a captain: where it leads decides.</summary>
        internal void Marched() => _marched = true;
        /// <summary>That march led to the same place. Only the battle's own turn says so: a march is announced before the formation has it, and whoever asks in between still sees the old one.</summary>
        internal void SameMarch() => _marched = false;
        private volatile bool _marched;
        internal bool Over => _ended;
        /// <summary>Its men were told to stop: whether they have reached their places, and it stands on, is looked at in the battle's own turn.</summary>
        internal bool Halted { get => _halted; set => _halted = value; }
        private volatile bool _halted;

        /// <summary>The formation is still under the order this belongs to. Asked from the game's own turn, whenever it fills its table of places.</summary>
        /// <remarks>facing: false while an order of facing may be on its way to us. It turns a line and doesn't end it (battle-shaped.face-line).</remarks>
        internal bool Stands(bool facing = true)
        {
            if (_ended) return false;
            if (F.ArrangementOrder.OrderEnum != Shape) return false;
            if (Scatter || _halted) return true;
            if (F.GetReadonlyMovementOrderReference().OrderEnum != MovementOrder.MovementOrderEnum.Move) return false;
            if (_marched && F.GetReadonlyMovementOrderReference().GetPosition(F).Distance(Middle.AsVec2) > 0.5f) return false;
            return !facing || LooksTo(Way);
        }

        /// <summary>The formation has the order to face this direction, and not the enemy.</summary>
        private bool LooksTo(Vec2 way) => way.IsValid && F.FacingOrder.OrderEnum == FacingOrder.FacingOrderEnum.LookAtDirection && Looks(F).DotProduct(way) > 0.999f;

        /// <summary>The direction a formation was ordered to face.</summary>
        internal static Vec2 Looks(Formation f) { FacingOrder facing = f.FacingOrder; return LookedAt(ref facing); }

        // ---------------------------------------------------------------- what its men were told to face

        /// <summary>The last word about it, by an order of its own: by it the menu's key says what comes next.</summary>
        internal ShapedTold Told;
        /// <summary>Of a scatter: its men faced the enemy before they got these places, as the game has everybody do of itself.</summary>
        internal bool Enemy;
        /// <summary>The direction they were told to face here, if it was one; and of a scatter whether the game has sent one along with a march of theirs.</summary>
        internal Vec2 Faces = Vec2.Invalid;
        internal bool Sent;
        /// <summary>The direction they have now was meant for these places, or came with a click: whoever faced the enemy before does so again once he leaves them (battle-shaped.usual-facing).</summary>
        internal bool Borrowed => Scatter && Enemy && (LooksTo(Faces) || Sent && F.FacingOrder.OrderEnum == FacingOrder.FacingOrderEnum.LookAtDirection);

        /// <summary>The direction a facing order holds, without the game's working it out anew for riders.</summary>
        private static readonly AccessTools.StructFieldRef<FacingOrder, Vec2> LookedAt = AccessTools.StructFieldRefAccess<FacingOrder, Vec2>("_lookAtDirection");
        /// <summary>Asked before the first battle: this game still has it.</summary>
        internal static bool Reach() => LookedAt != null;

        // ---------------------------------------------------------------- the game's table

        private ShapedFiles Files(int files)
        {
            ShapedFiles l = _files;
            if (l == null || l.Files != files) _files = l = ShapedFiles.Lay(Plan.Places, files);
            return l;
        }

        /// <summary>The number of the place of this file and rank, as the game's table has them now; -1: none of ours.</summary>
        internal int At(int file, int rank) => _files?.At(file, rank) ?? -1;
        internal int At(Agent a)
        {
            if (ByMan) return _seats.TryGetValue(a, out int i) ? i : -1;
            IFormationUnit u = a;
            return At(u.FormationFileIndex, u.FormationRankIndex);
        }

        private volatile Dictionary<Agent, int> _seats = new Dictionary<Agent, int>();
        /// <summary>Whose place is which from now on; never changed once it is here.</summary>
        internal void Seats(Dictionary<Agent, int> now) => _seats = now;
        internal Dictionary<Agent, int> Seated => _seats;
        /// <summary>Given before the castle, or the inner edge beside the line, was looked through, so without its shooting places: it is laid once more when that is done.</summary>
        internal bool Blind;

        /// <summary>The whole table is ours: 2 is a place, 1 none, as the game marks them.</summary>
        internal void Fill(MBList2D<int> open, MBList2D<WorldPosition> at, int files, int ranks)
        {
            ShapedFiles l = Files(files);
            for (int f = 0; f < files; f++)
                for (int r = 0; r < ranks; r++)
                {
                    int i = l.At(f, r);
                    open[f, r] = i < 0 ? 1 : 2;
                    at[f, r] = i < 0 ? Middle : _at[i];
                }
        }

        /// <summary>The game's own places stay for whoever has none of ours, but for those on which somebody of ours stands.</summary>
        internal void Clear(MBList2D<int> open, MBList2D<WorldPosition> at, int files, int ranks)
        {
            for (int f = 0; f < files; f++)
                for (int r = 0; r < ranks; r++)
                    if (open[f, r] == 2 && Taken(at[f, r])) open[f, r] = 1;
        }

        private bool Taken(WorldPosition w) => Near(w.X, w.Y, 0.6);

        // the places by squares: whether one is near is asked for every man, and for every place of the game's table
        private const double Square = 3;
        private readonly Dictionary<long, List<ShapedPlace>> _squares = new Dictionary<long, List<ShapedPlace>>();
        private static long Key(double x, double y) => ((long)Math.Floor(x / Square) << 32) ^ (uint)(int)Math.Floor(y / Square);

        /// <summary>A place of ours lies within so many metres, three at most, on this height's floor; without a height on any.</summary>
        internal bool Near(double x, double y, double within, double z = double.NaN)
        {
            for (int u = -1; u <= 1; u++)
                for (int v = -1; v <= 1; v++)
                    if (_squares.TryGetValue(Key(x + u * Square, y + v * Square), out List<ShapedPlace> l))
                        foreach (ShapedPlace p in l)
                            if ((p.X - x) * (p.X - x) + (p.Y - y) * (p.Y - y) < within * within && !(Math.Abs(p.Z - z) >= ShapedOrder.Apart)) return true;
            return false;
        }

        /// <summary>
        /// Where a man stands and looks. Whoever has no place along a line has a point beside it (Apart), and until that is found he stays where he is: the game would send him to the point of the
        /// order, which is the middle of the front (battle-shaped.no-place-yet). False: what the game has for him counts, for my own character, and in a scatter for whoever has none of our places.
        /// </summary>
        internal bool Frame(Agent a, out WorldPosition at, out Vec2 way)
        {
            int i = At(a);
            if (i >= 0) { at = _at[i]; way = _face[i]; return true; }
            at = WorldPosition.Invalid;
            way = Vec2.Invalid;
            if (Scatter || a.IsPlayerUnit) return false;
            at = _apart.TryGetValue(a, out WorldPosition own) ? own : a.GetWorldPosition();
            way = Way;
            return true;
        }

        private volatile Dictionary<Agent, WorldPosition> _apart = new Dictionary<Agent, WorldPosition>();
        /// <summary>Those without a place along the line, each with the point that was found for him once. It is no place of the line and counts nowhere as one. Never changed once it is here.</summary>
        internal Dictionary<Agent, WorldPosition> Apart { get => _apart; set => _apart = value; }

        /// <summary>The last rank: behind it whoever joins later waits until the line is laid anew. Those behind whom there was no more ground aren't asked again.</summary>
        internal List<ShapedPlace> Last => _last ?? (_last = Plan.Places.FindAll(p => p.Row == Plan.Places[Plan.Places.Count - 1].Row));
        private List<ShapedPlace> _last;
        internal readonly HashSet<ShapedPlace> Shut = new HashSet<ShapedPlace>();
        /// <summary>From then on they are asked for once more: some ground may be free again (seconds of the battle).</summary>
        internal float ShutTill;

        /// <summary>
        /// The ground between the men of its front, a spot in each metre: few men stand evenly from one end of a line to the other, and all of it is theirs, so that nobody of another formation goes in between
        /// them (battle-shaped.taken-line). None beside a shooting place: free ones between archers on a wall may be taken.
        /// </summary>
        internal List<ShapedPlace> Between => _between ?? (_between = Gaps());
        private List<ShapedPlace> _between;

        private List<ShapedPlace> Gaps()
        {
            var l = new List<ShapedPlace>();
            List<ShapedPlace> front = Plan.Places.FindAll(p => p.Row == 0 && !p.Waits);
            if (Scatter || front.Count < 2) return l;
            front.Sort((a, b) => a.Along.CompareTo(b.Along));
            double most = 0;
            for (int i = 0; i + 1 < front.Count; i++) most = Math.Max(most, Gap(front[i], front[i + 1], l));
            // in a ring the last man is the first one's neighbour
            ShapedPlace first = front[0], last = front[front.Count - 1];
            if (front.Count > 2 && Metres(last, first) < 1.5 * most) Gap(last, first, l);
            return l;
        }

        private static double Metres(ShapedPlace a, ShapedPlace b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

        /// <summary>From one man of the front to the next along the line, round its bends. Gives how far apart they stand.</summary>
        private double Gap(ShapedPlace a, ShapedPlace b, List<ShapedPlace> into)
        {
            double way = Metres(a, b), from = 0, along = 0;
            if (way < 1.2 || a.Station >= 0 || b.Station >= 0) return way;
            if (Ask.Line?.Count > 1)
            {
                from = ShapedFiles.Metres(Ask.Line, a.X, a.Y, out double _);
                along = ShapedFiles.Metres(Ask.Line, b.X, b.Y, out double _) - from;
            }
            bool bends = Math.Abs(along) > way - 1 && Math.Abs(along) < 2 * way + 1;      // else the line is another one there: they stand far behind it, or a ring closes between them
            int n = (int)Math.Ceiling(bends ? Math.Max(way, Math.Abs(along)) : way);
            for (int k = 1; k < n; k++)
            {
                double t = k / (double)n;
                double[] on = bends ? ShapedFiles.Point(Ask.Line, from + along * t) : new[] { a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t };
                into.Add(new ShapedPlace { X = on[0], Y = on[1], Z = a.Z + (b.Z - a.Z) * t, Fx = a.Fx, Fy = a.Fy, Floor = a.Floor });
            }
            return way;
        }

        /// <summary>The numbers of the places whose ground is gone since they were given: nobody is sent there any more.</summary>
        internal readonly HashSet<int> Gone = new HashSet<int>();

        // ---------------------------------------------------------------- who shoots

        internal bool Shoots(Agent a) => _shooters.Contains(a.Index);

        /// <summary>Who has a bow or crossbow and something left to shoot, looked up anew now and then: without arrows a man counts as infantry (battle-shaped.archer-by-man).</summary>
        internal void Shooters(HashSet<int> now) => _shooters = now;
        internal int ShootersNow => _shooters.Count;

        /// <summary>The width at which the game gives this formation as many files as the front has places.</summary>
        internal float Width() => (Front - 1) * (F.Interval + F.UnitDiameter) + F.UnitDiameter + 0.02f;
    }
}
