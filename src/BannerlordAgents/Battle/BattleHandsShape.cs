using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using Spacing = TaleWorlds.MountAndBlade.ArrangementOrder.ArrangementOrderEnum;

namespace BannerlordAgents.Battle
{
    /// <summary>
    /// The agents' order for a shaped formation (contract battle-shaped, section 7): places by name, as spots or in metres become the line I would draw by hand; the men, the shields and the
    /// places are BattleShaped's.
    /// </summary>
    internal sealed partial class BattleHands
    {
        /// <summary>Formations that get the same line within so many seconds share it side by side: they stood in one answer.</summary>
        private const float Together = 3f;
        /// <summary>A gate's walk is looked for so high above its own place (m).</summary>
        private const float GateHigh = 20f;

        /// <summary>A line an order gave.</summary>
        private sealed class Drawn
        {
            /// <summary>The order that gave it, as it was said last.</summary>
            public BattleOrder Order;
            public string Key => LineKey(Order);
            public float Since;
            /// <summary>Orders of one answer can be given in the same moment: which came first.</summary>
            public int No;
            public List<double[]> Line;
            public double[] Look;
            public string Edge;
            public Spacing Shape;
            /// <summary>Worked out and not given yet, the formations that share the line with it.</summary>
            public List<ShapedPart> Parts;
            /// <summary>Given while the castle wasn't looked through yet: it is worked out once more when it is.</summary>
            public bool Blind;
            /// <summary>What was found as its places were looked up, for whoever ordered it: an end that lies elsewhere now, and those on no ground.</summary>
            public readonly List<string> Says = new List<string>(), Bare = new List<string>();
            /// <summary>Its formation has got it once; and it waits for a frame of its own to get it again.</summary>
            public bool Given, Waits;
        }

        internal static string LineKey(BattleOrder o) => LinePlaces(o) + "|" + o.Shape + "|" + o.Width + "|" + o.Face + "|" + o.Edge;
        private static string LinePlaces(BattleOrder o) => string.Join("|", (o.Along ?? new List<BattleSpot>()).Select(s => s.ToString()));

        private const string NoLine = "a line can't be given in this battle";

        /// <summary>An error in the shaped part, met through an agent's order, ends that part for this battle and nothing else: only this order is refused, and all others stand (battle-shaped.fails-alone).</summary>
        private static string Ours(Func<string> part)
        {
            BattleShaped b = BattleShaped.Now;
            try { return part(); }
            catch (Exception e)
            {
                if (b != null) b.Fail("an agent's line", e); else Diag.Swallowed("an agent's line", e);
                return NoLine;
            }
        }

        /// <summary>The line of an order, worked out with whoever shares it. Null, or why it can't be had.</summary>
        /// <remarks>told, old: the line it stands along already and the order that gave it, when the castle has been looked through only since.</remarks>
        private string Shaped(BattleOrder o, Formation f, Held h, ShapedHeld told = null, Drawn old = null) => Ours(() => Worked(o, f, h, told, old));

        private int _ordered;

        private string Worked(BattleOrder o, Formation f, Held h, ShapedHeld told, Drawn old)
        {
            BattleShaped b = BattleShaped.Now;
            if (b == null || !b.Lines) return NoLine;
            Listens(b);
            var d = new Drawn { Order = o, Since = old?.Since ?? _mission.CurrentTime, No = old?.No ?? ++_ordered, Blind = b.Reading };
            string no = Lay(o, f, b.Stations, d);
            if (no != null) return no;
            // in the order in which their orders stand: whoever has it already comes first
            var with = new List<Formation>();
            foreach (int s in _field.Seat.Places)          // my guards too, when my words named them (battle-shaped.guards-line)
                if (s != f.Index && _drawn[s] is Drawn x && x.Key == d.Key && Math.Abs(d.Since - x.Since) <= Together && BattleShaped.On(_field.Of(s)) != null) with.Add(_field.Of(s));
            with.Add(f);
            with = with.OrderBy(g => g == f ? d.No : _drawn[g.Index].No).ToList();
            // a line that stands already keeps its side: the nearest enemy may be another one by now, and the men along it don't turn about for that
            Drawn has = with.Find(g => g != f) is Formation first ? _drawn[first.Index] : old;
            if (has?.Look != null) { d.Look = has.Look; d.Edge = has.Edge ?? d.Edge; }
            d.Parts = b.Work(with, d.Line, d.Shape, d.Look, null, d.Edge, onFoot: o.Ride == "dismount" ? f : null);
            // along the same places as before, wider, closer or shared otherwise: whoever has a shooting place there keeps it
            foreach (ShapedPart p in d.Parts) p.Same = BattleShaped.On(p.F) != null && _drawn[p.F.Index] is Drawn x && LinePlaces(x.Order) == LinePlaces(o);
            ShapedPart mine = d.Parts.FirstOrDefault(p => p.F == f);
            if (NoPlace(mine) is string none) return "nobody can stand along that line: " + none;
            if (!Way(f, b.At(mine.Plan.Places[0]))) return "there is no way to that line for it as things stand";
            h.Drawn = d;
            h.At = b.At(Middle(mine.Plan));
            h.Dir = Vec2.Zero;
            if (told != null) return null;   // the castle is looked through only now: all this has been told
            foreach (string s in d.Says) Tell(s);
            double left = Math.Round(d.Parts.Sum(p => p.Plan.LeftOut)), all = Math.Round(d.Parts.Sum(p => p.Plan.Length));
            if (d.Bare.Count > 0 && left > 0) Tell(o.Said + ": nobody can stand at " + string.Join(" and ", d.Bare) + "; " + BattleText.N(left) + " of the line's " + BattleText.N(all) + " m have no ground and are left out");
            return null;
        }

        private void Listens(BattleShaped b) { if (!ReferenceEquals(_relays, b)) { _relays = b; b.Relaid += Relaid; b.Sighted += Sighted; } }

        /// <summary>
        /// Told to stop. Along a line at which most of its places are taken it stands on, and the others still walk up; on the way there all stop where they are and the line is over, and a
        /// shape said with it ends it in any case (battle-shaped.ends, stop-on-the-way). Whose hand gave the line doesn't matter.
        /// </summary>
        private void Halt(BattleOrder o, Formation f, Held h)
        {
            ShapedHeld on = BattleShaped.On(f);
            if (on == null) { Rest(f, h, _held[f.Index]); return; }
            Ours(() => { h.Lined = o.Shape == null && on.Stands(false) && BattleShaped.Reached(on); return null; });   // an error of ours there ends the line, and they stop all the same
            if (!h.Lined) { Still(f, h); return; }
            Listens(BattleShaped.Now);
            h.Post = Stays(f, _held[f.Index]) is Held line && line.Drawn != null ? line : null;
            h.At = on.Middle;
            h.Dir = on.Way;
            if (o.Width.HasValue || o.Fit) Tell(o.Said + ": it stays along its line as that is, so the width said with it is left out");
        }

        /// <summary>Why nobody of it gets a place along the line; null when somebody does. Where all would only wait, others hold the whole of it, and they are named (battle-shaped.taken-line).</summary>
        private string NoPlace(ShapedPart p)
        {
            if (p == null) return "it has no men";
            if (p.Plan.Why != null ? p.Plan.Why != ShapedLine.AllHeld : !p.Plan.Places.TrueForAll(q => q.Waits)) return p.Plan.Why;
            List<string> who = ShapedDoors.All.Where(h => h.F != p.F && h.F.Team == Own && !h.Over && h.Plan.Places.Exists(q => !q.Waits && BattleShaped.Beside(p, q))).Select(h => _field.Name(h.F)).ToList();
            return who.Count == 0 ? ShapedLine.AllHeld : "all its places are held already, by " + string.Join(" and ", who);
        }

        private static ShapedPlace Middle(ShapedResult r)
        {
            List<ShapedPlace> front = r.Places.Where(p => p.Row == 0).OrderBy(p => p.Along).ToList();
            return front[front.Count / 2];
        }

        /// <summary>The order goes to the men. Given anew, after somebody else had them meanwhile, only its own part of the line.</summary>
        /// <remarks>An error leaves the order without its line (Drawn): then it counts as not given (Back).</remarks>
        private void Give(Formation f, Held h)
        {
            BattleOrder o = h.Now ?? h.Order;
            Look(f, null, o.Ride, o.Shoot, null, null);
            Drawn d = h.Drawn;
            if (d.Given && Placed && !_all)
            {
                // the game's AI had several of them at once, as the fight begins or when I fall: one after the other gets its line again
                if (d.Waits) return;
                d.Waits = true;
                BattleShaped.Now.Next("a line given again", () => { d.Waits = false; if (_held[f.Index] == h && h.Drawn == d) Give(f, h); }, f);
                return;
            }
            if (Ours(() => { Put(f, h); return null; }) != null) h.Drawn = null;
        }

        private void Put(Formation f, Held h)
        {
            Drawn d = h.Drawn;
            BattleShaped b = BattleShaped.Now;
            List<ShapedPart> parts = d.Parts;
            if (b == null || parts == null) { f.SetMovementOrder(MovementOrder.MovementOrderMove(h.At)); return; }
            // it gets its places now. Those who share the line with it draw closer together in the frames that follow, one formation in each
            b.Give(_all ? parts : parts.Where(p => p.F == f).ToList(), d.Shape);
            d.Given = true;
            foreach (ShapedPart p in parts)
            {
                ShapedPart part = p;
                if (p.F == f) Laid(part, d, h);
                else if (_all) Laid(part, _drawn[p.F.Index], _held[p.F.Index]);
                else if (p.Plan.Why == null) b.Later(part, d.Shape, () => Laid(part, _drawn[part.F.Index], _held[part.F.Index]));
            }
        }

        /// <summary>A formation stands along its share of a line now. Given again later it takes that and not the whole line.</summary>
        private void Laid(ShapedPart p, Drawn its, Held of)
        {
            ShapedHeld on = BattleShaped.On(p.F);
            if (on == null || !ReferenceEquals(on.Ask.Line, p.Ask.Line)) return;
            on.WaitAt = Waiting(on);
            if (its != null) { its.Parts = new List<ShapedPart> { p }; _drawn[p.F.Index] = its; }
            if (of?.Drawn != null) Stands(p.F, of, on);
        }

        private BattleShaped _relays;
        /// <summary>The line each formation was given last, also when nothing is held for it afterwards.</summary>
        private readonly Drawn[] _drawn = new Drawn[BattleSeat.Slots];

        /// <summary>Its line failed while it was given: it goes on with what it did before, and without an order it stands where it is.</summary>
        private string Back(Formation f, Held was)
        {
            _held[f.Index] = was;
            if (was != null) { if (!was.Ready && !was.NowReady) Apply(f, was); }
            else if (Book == null) Hold(f);
            else f.SetMovementOrder(MovementOrder.MovementOrderMove(Here(f)));
            return NoLine;
        }

        /// <summary>The line this formation stands along, when an order gave it: one that is held, one its men were told to stop along, or one that was given once. Null: none, or I have drawn another since.</summary>
        private Drawn Line(Formation f, Held h)
        {
            Drawn d = h == null ? _drawn[f.Index] : h.Drawn ?? h.Post?.Drawn;
            return d?.Parts != null && BattleShaped.On(f) is ShapedHeld on && d.Parts.Exists(p => p.F == f && ReferenceEquals(p.Ask.Line, on.Ask.Line)) ? d : null;
        }

        /// <summary>
        /// The line it stands along already, with another word to shooting, riding, facing or what comes after it: its men keep their places, and only for another facing or edge they turn
        /// (battle-shaped.other-words). True: the order is answered; no: why it can't be given.
        /// </summary>
        private bool Again(BattleOrder o, Formation f, Held was, string key, BattleMoment now, out string no)
        {
            no = null;
            Drawn d = Line(f, was);
            if (d == null || LinePlaces(d.Order) != LinePlaces(o) || d.Order.Width != o.Width || d.Shape != Close(o, f)) return false;
            string cant = null;
            if (LineLooks(d.Order) != LineLooks(o))
            {
                no = Ours(() =>
                {
                    var n = new Drawn();
                    string bad = Lay(o, f, BattleShaped.Now.Stations, n);
                    if (bad != null) return bad;
                    cant = BattleShaped.Now.Turn(BattleShaped.On(f), n.Look, null, n.Edge, o.Face == null ? ShapedTold.Nothing : BattleText.Same(o.Face.Word, "enemy") ? ShapedTold.Enemy : ShapedTold.Way);
                    if (cant == null) { d.Look = n.Look; d.Edge = n.Edge; }
                    return null;
                });
                if (no != null) return true;
            }
            if (f.IsAIControlled) f.SetControlledByAI(false);
            Look(f, null, o.Ride, o.Shoot, null, null);
            if (cant != null) Tell(o.Said + ": to turn it that way can't be done, " + cant + "; it stands and looks as before");
            d.Order = o;
            // whoever gets the same line in this answer shares it, in the order of their orders
            d.Since = _mission.CurrentTime;
            d.No = ++_ordered;
            var h = new Held { Order = o, Key = key, Move = MovementOrder.MovementOrderEnum.Move, Drawn = d };
            Stands(f, h, BattleShaped.On(f));
            Over(f, was, h);
            _held[f.Index] = h;
            Going(f, h, o, now);
            return true;
        }

        private static string LineLooks(BattleOrder o) => o.Face + "|" + o.Edge;

        private static Spacing Close(BattleOrder o, Formation f) => o.Shape == "shield wall" || o.Shape == null && f.ArrangementOrder.OrderEnum == Spacing.ShieldWall ? Spacing.ShieldWall : Spacing.Line;

        private static void Stands(Formation f, Held h, ShapedHeld on) { h.At = on.Middle; h.Dir = on.Way; h.Ordered = f.OrderPosition; h.Took = f.GetReadonlyMovementOrderReference().OrderEnum; }

        /// <summary>A line was laid anew for the men who are there now: that is nobody else's order.</summary>
        private void Relaid(Formation f)
        {
            if (f.Team != Own || !_field.Seat.Has(f.Index)) return;
            Held h = _held[f.Index];
            Drawn d = Line(f, h);
            ShapedHeld on = BattleShaped.On(f);
            if (d != null) d.Parts = new List<ShapedPart> { new ShapedPart { F = f, Ask = on.Ask, Plan = on.Plan, Same = true, Blind = on.Blind, Told = on.Told } };
            // told to stop it still stands along its line, also along one I drew
            if (h == null || on == null || d == null && !h.Lined) return;
            Stands(f, h, on);
            if (h.Drawn == null && h.Post?.Drawn != null) Stands(f, h.Post, on);
        }

        /// <summary>
        /// The castle is looked through now: a line given before is worked out once more, with its walls and shooting places (battle-shaped.castle-later). One that was given once is nobody's
        /// order any more, but it was named by places, and only here is it known by which. What its men were told to face meanwhile stands.
        /// </summary>
        /// <remarks>later: what it needs to know of the ground is still being looked for, and it is asked for again in the next frame.</remarks>
        private void Sighted(Formation f, Action later)
        {
            if (f.Team != Own || !_field.Seat.Has(f.Index)) return;
            Held h = _held[f.Index];
            Drawn d = Line(f, h);
            if (d?.Blind != true) return;
            Stopwatch took = Stopwatch.StartNew();
            if (!Known(d.Order, () => took.Elapsed.TotalMilliseconds < OrderMs)) { later(); return; }
            d.Blind = false;
            ShapedHeld told = BattleShaped.On(f);
            var n = new Held { Order = d.Order, Move = MovementOrder.MovementOrderEnum.Move };
            if (Shaped(d.Order, f, n, told, d) != null) return;
            // those who share it with this one are worked out with it: it isn't done once more for each
            foreach (ShapedPart p in n.Drawn.Parts) if (p.F != f && p.Plan.Why == null) _drawn[p.F.Index].Blind = false;
            if (Ours(() => { Put(f, n); return null; }) != null) return;
            BattleShaped.Now.Retold(told);
            if (h == null) return;
            if (h.Drawn != null) h.Drawn = n.Drawn; else h.Post.Drawn = n.Drawn;
            Relaid(f);
        }

        /// <summary>The name of the place where the others wait; "behind" when it is right behind the line; null when nobody waits.</summary>
        private string Waiting(ShapedHeld on) => on.Plan.Waiting == 0 ? null : WaitName(on.Plan);
        private string WaitName(ShapedResult r)
        {
            ShapedPlace p = r.Places.FirstOrDefault(q => q.Waits);
            if (p == null) return null;
            ShapedPlace m = Middle(r);
            if (Castle == null || Math.Abs(p.Z - m.Z) < 2) return "behind";
            return Castle.Near(new Vec3((float)p.X, (float)p.Y, (float)p.Z), 25f) ?? "the ground below";
        }

        /// <summary>What a line would give a formation, without moving anybody (contract battle-lines, section 4). Null: the castle isn't looked through yet.</summary>
        internal BattleLineTold AskLine(BattleOrder o)
        {
            BattleLineTold t = null;
            string no = Ours(() => { t = Asked(o); return null; });
            return no == null ? t : new BattleLineTold { Why = no };
        }

        private BattleLineTold Asked(BattleOrder o)
        {
            BattleShaped b = BattleShaped.Now;
            if (b == null || !b.Lines) return new BattleLineTold { Why = "lines can't be looked at in this battle" };
            if (b.Reading) return null;
            Formation f = _field.By(o.Formation);
            if (f == null || f.CountOfUnits == 0) return new BattleLineTold { Why = "there is no formation called \"" + o.Formation + "\" with men in it" };
            Stopwatch took = Stopwatch.StartNew();
            if (!Known(o, () => took.Elapsed.TotalMilliseconds < 2 * OrderMs)) return null;   // asked once more in the next frame
            var d = new Drawn();
            string no = Lay(o, f, b.Stations, d);
            if (no != null) return new BattleLineTold { Why = no };
            if (!b.Beside(d.Line)) return null;   // asked once more in the next frame
            ShapedPart p = b.Work(new List<Formation> { f }, d.Line, d.Shape, d.Look, null, d.Edge).FirstOrDefault();
            if (NoPlace(p) is string none) return new BattleLineTold { Why = none };
            ShapedPlace m = Middle(p.Plan);
            return new BattleLineTold
            {
                Formation = o.Formation, Men = p.Ask.Men, Places = b.Room(p), CanShoot = p.Plan.CanShoot, Waiting = p.Plan.Waiting, NoRoom = p.Plan.NoRoom, OtherFloors = p.Plan.OtherFloors, Arrows = p.Ask.Shooters,
                WaitAt = WaitName(p.Plan), Length = Math.Round(p.Plan.Length), HeldBy = BattleShaped.Placing ? (double?)null : Math.Round(p.Plan.Held), LeftOut = Math.Round(p.Plan.LeftOut), Thin = BattleShaped.Thin(p),
                Stands = p.Plan.Places.Take(p.Ask.Men).Select(q => new[] { q.X, q.Y, q.Z }).ToList(), At = new[] { m.X, m.Y, m.Z }, Face = new[] { m.Fx, m.Fy }
            };
        }

        // ---------------------------------------------------------------- from names to a line

        /// <summary>Bare: nobody can stand there. Its height isn't the ground's then, and the line finds its own on the way to it.</summary>
        private sealed class Point { public double[] At; public BattleStand Stand; public bool Bare; }

        /// <summary>The line itself, which way the men look and how close they stand. Null, or why it can't be had.</summary>
        private string Lay(BattleOrder o, Formation f, ShapedCastle castle, Drawn d)
        {
            d.Shape = Close(o, f);
            var by = new List<Point>();
            foreach (BattleSpot s in o.Along)
            {
                string no = Put(s, f, castle, d, out Point p);
                if (no != null) return no;
                by.Add(p);
            }
            List<double[]> line = by.Count == 1 ? One(o, f, castle, by[0]) : Through(by, castle);
            if (line == null || line.Count < 2) return "no line can be laid there";
            line = ShapedLine.Laid(line, o.Edge, castle);       // whoever says which edge wants his men at it, and not behind it (battle-shaped.edge-said)
            if (o.Width.HasValue) line = ShapedFiles.Trim(line, o.Width.Value, by.Count == 1 ? by[0].At : null);
            d.Line = line;
            double[] mid = line[line.Count / 2];
            if (o.Face?.At != null)
            {
                Vec2? there = Seen(o.Face.At);
                if (there == null) return "there is nothing called \"" + o.Face.At + "\" here to look at";
                d.Look = new double[] { there.Value.x - mid[0], there.Value.y - mid[1] };
            }
            else if (o.Face != null && !BattleText.Same(o.Face.Word, "enemy")) { Vec2 v = Direction(o.Face); d.Look = new double[] { v.x, v.y }; }
            else d.Look = Enemy(mid) ?? new double[] { f.Direction.x, f.Direction.y };
            // on a wall the outer edge, unless the order says which one, or what the men shall look at
            d.Edge = castle == null ? null : o.Edge ?? (o.Face != null ? BattleShaped.Now?.Edge(line, d.Look) : null) ?? "outer";
            return null;
        }

        /// <summary>Where that lies which the men shall look at: a place, a side of the castle, a formation, or a thing of the castle's. Whether whoever orders it may know of it BattleCheck has asked.</summary>
        private Vec2? Seen(string name)
        {
            BattleStand to = StandAt(name) ?? (Castle != null && BattleCheck.IsSide(name) && Castle.PlaceOf(name) is string place ? Castle.Stand(place) : null);
            if (to != null) return to.At.AsVec2;
            if ((Theirs(name) ?? _field.By(name)) is Formation f && f.CountOfUnits > 0) return f.CurrentPosition;
            return Castle?.Things().FirstOrDefault(t => BattleText.Same(t.Name, name)) is BattleThing thing ? new Vec2((float)thing.X, (float)thing.Y) : (Vec2?)null;
        }

        /// <summary>
        /// A formation of theirs by its name, as long as whoever orders or asks may know where it stands. Else null, as if nobody had that name: an answer would tell that it is there
        /// (battle-shaped.face-known). The enemy's agent knows nothing of mine before the fight, and I nothing of theirs while the game hides them from me.
        /// </summary>
        private Formation Theirs(string name)
        {
            Formation f = _field.TheirsBy(name);
            return f == null || !_field.Seat.Sees(f) || Book == null && BattleSeat.Placed(_mission) ? null : f;
        }

        /// <summary>From here to the nearest enemy formation that is seen from this side; null while there is none.</summary>
        private double[] Enemy(double[] from)
        {
            double least = double.MaxValue;
            double[] way = null;
            foreach (Team t in _mission.Teams)
            {
                if (t == null || !t.IsEnemyOf(Own)) continue;
                foreach (Formation x in t.FormationsIncludingEmpty)
                {
                    if (x.CountOfUnits == 0 || !_field.Seat.Sees(x)) continue;
                    double dx = x.CurrentPosition.x - from[0], dy = x.CurrentPosition.y - from[1], far = dx * dx + dy * dy;
                    if (far < least) { least = far; way = new[] { dx, dy }; }
                }
            }
            return way;
        }

        /// <summary>
        /// One place of the line, on its own floor. A gate's is the walk above it, for a line leads along walls and not through gates. Where nobody can stand the line only has a gap, and the
        /// order is given (battle-shaped.end-without-ground); metres inside a castle go to the nearest ground first.
        /// </summary>
        private string Put(BattleSpot s, Formation f, ShapedCastle castle, Drawn d, out Point p)
        {
            p = null;
            WorldPosition w;
            Vec2 v;
            BattleStand stand = null;
            bool good = true;
            if (s.Name != null)
            {
                stand = StandAt(s.Name);
                if (stand == null) return "there is no place called \"" + s.Name + "\" here";
                w = stand.At;
                v = w.AsVec2;
            }
            else
            {
                if (s.Of != null && _field.By(s.Of) == null && Theirs(s.Of) == null) return "there is no formation called \"" + s.Of + "\" to stand beside";
                v = s.Point != null ? _field.ToMap(s.Point) : Beside(s, f);
                if (!_mission.IsPositionInsideBoundaries(v)) return s + " lies outside the field";
                good = Good(s.Of != null ? _field.By(s.Of) ?? _field.TheirsBy(s.Of) ?? f : f, v, out w);
                // metres of its own inside the castle: the ground there, never a wall
                if (Inside(s, v, w) && !(good = Castle.OnTheGround(f, v, out w)) && NearGround(s, f, v, out w) is string taken) { d.Says.Add(taken); good = true; }
            }
            Vec3 g = good ? w.GetGroundVec3() : Vec3.Invalid;
            good &= !float.IsNaN(g.z);
            if (!good) { g = new Vec3(v.x, v.y, _mission.Scene.GetTerrainHeight(v)); d.Bare.Add(s.ToString()); }
            p = new Point { At = new double[] { g.x, g.y, g.z }, Stand = stand, Bare = !good };
            if (good && castle != null && stand?.Kind == "wall" && castle.Floor(g.x, g.y, g.z) == 0) p.At = Above(castle, p.At) ?? p.At;
            return null;
        }

        private static double[] Above(ShapedCastle castle, double[] at)
        {
            for (double up = 2.5; up <= GateHigh; up += 1)
                foreach (double r in new[] { 0.0, 1.5, 3.0 })
                    for (int k = 0; k < (r == 0 ? 1 : 8); k++)
                    {
                        double x = at[0] + r * Math.Cos(k * Math.PI / 4), y = at[1] + r * Math.Sin(k * Math.PI / 4);
                        if (castle.Floor(x, y, at[2] + up) != 0) return new[] { x, y, at[2] + up };
                    }
            return null;
        }

        /// <summary>One place with a length of its own: on a wall or a tower the outer edge of its floor, elsewhere straight across the way it looks, as wide as it is, or as the formation.</summary>
        private List<double[]> One(BattleOrder o, Formation f, ShapedCastle castle, Point p)
        {
            ShapedCastle.Outline along = Edge(p, castle);
            along?.Work(() => true);
            List<double[]> edge = along?.Way?.Select(q => (double[])q.Clone()).ToList();
            if (edge?.Count > 1)
                return p.Stand?.Kind == "place" && p.Stand.Width > 2 && !o.Width.HasValue ? ShapedFiles.Trim(edge, p.Stand.Width.Value, p.At) : edge;
            Vec2 way = p.Stand != null && p.Stand.Dir.Length > 0.5f ? p.Stand.Dir : Enemy(p.At) is double[] e ? new Vec2((float)e[0], (float)e[1]).Normalized() : f.Direction;
            double wide = o.Width ?? (p.Stand?.Width > 2 ? p.Stand.Width.Value : f.Width);
            var l = new List<double[]>();
            for (int i = -10; i <= 10; i++) l.Add(new[] { p.At[0] + way.y * i / 20.0 * wide, p.At[1] - way.x * i / 20.0 * wide, p.At[2] });
            return l;
        }

        /// <summary>The ways along the walls that were looked for in this battle, from one place to another, and the outer edges of walls and towers named alone.</summary>
        private readonly Dictionary<string, ShapedCastle.Route> _routes = new Dictionary<string, ShapedCastle.Route>();
        private readonly Dictionary<string, ShapedCastle.Outline> _edges = new Dictionary<string, ShapedCastle.Outline>();
        private ShapedCastle _routesOf;

        /// <summary>What was looked for on another castle's ground doesn't count.</summary>
        private void On(ShapedCastle castle)
        {
            if (ReferenceEquals(_routesOf, castle)) return;
            _routes.Clear();
            _edges.Clear();
            _routesOf = castle;
        }

        /// <summary>The outer edge of the wall or the tower on which this place lies, found or still looked for; null where it lies on none.</summary>
        private ShapedCastle.Outline Edge(Point p, ShapedCastle castle)
        {
            if (castle == null || castle.Floor(p.At[0], p.At[1], p.At[2]) == 0) return null;
            On(castle);
            string key = string.Join(" ", p.At.Select(v => Math.Round(v, 2)));
            if (!_edges.TryGetValue(key, out ShapedCastle.Outline e)) _edges[key] = e = castle.OutlineAt(p.At[0], p.At[1], p.At[2]);
            return e;
        }

        /// <summary>The way from one place of a line to the next along the walls, found or still looked for; null where one of them doesn't lie on them.</summary>
        private ShapedCastle.Route Route(Point a, Point b, ShapedCastle castle)
        {
            if (castle == null || a.Bare || b.Bare || castle.Floor(a.At[0], a.At[1], a.At[2]) == 0 || castle.Floor(b.At[0], b.At[1], b.At[2]) == 0) return null;
            On(castle);
            string key = string.Join(" ", a.At.Concat(b.At).Select(v => Math.Round(v, 2)));
            if (!_routes.TryGetValue(key, out ShapedCastle.Route r)) _routes[key] = r = castle.Between(a.At, b.At);
            return r;
        }

        /// <summary>
        /// Before a line's own turn: the ways along the walls between its places, or the outer edge of the one it names alone, a part in each frame. True: they are known, or there is nothing to look for.
        /// An error isn't told here: the order itself runs into it when its turn comes.
        /// </summary>
        private bool Paved(BattleOrder o, Func<bool> time)
        {
            try
            {
                ShapedCastle castle = BattleShaped.Now?.Stations;
                Formation f = castle == null || o.Along == null || o.Along.Count == 0 ? null : _field.By(o.Formation);
                if (f == null || f.CountOfUnits == 0) return true;
                var d = new Drawn();
                Point was = null;
                foreach (BattleSpot s in o.Along)
                {
                    if (Put(s, f, castle, d, out Point p) != null) return true;
                    if (was != null && Route(was, p, castle)?.Work(time) == false) return false;
                    was = p;
                }
                if (o.Along.Count == 1 && Edge(was, castle)?.Work(time) == false) return false;
            }
            catch (Exception e) { Diag.Swallowed("the way along the walls between two places", e); }
            return true;
        }

        /// <summary>From place to place: along the front edge of the walls where both lie on them, else straight.</summary>
        private List<double[]> Through(List<Point> by, ShapedCastle castle)
        {
            var l = new List<double[]>();
            for (int i = 0; i + 1 < by.Count; i++)
            {
                double[] a = by[i].At, b = by[i + 1].At;
                bool bare = by[i].Bare || by[i + 1].Bare;
                ShapedCastle.Route along = Route(by[i], by[i + 1], castle);
                along?.Work(() => true);
                List<double[]> way = along?.Way?.Select(p => (double[])p.Clone()).ToList();
                if (bare)
                {
                    // from the end that has ground: the way back to it begins on the height of the ground, wherever that begins
                    way = by[i].Bare ? Stepped(b, a) : Stepped(a, b);
                    if (by[i].Bare) way.Reverse();
                }
                if (way == null || way.Count < 2)
                {
                    // the height between two points far apart is found step by step, and not by one leap
                    double far = Math.Sqrt((a[0] - b[0]) * (a[0] - b[0]) + (a[1] - b[1]) * (a[1] - b[1]));
                    int steps = Math.Max(1, (int)(far / 3));
                    way = new List<double[]>();
                    for (int k = 0; k <= steps; k++) way.Add(new[] { a[0] + (b[0] - a[0]) * k / steps, a[1] + (b[1] - a[1]) * k / steps, a[2] + (b[2] - a[2]) * k / steps });
                }
                l.AddRange(l.Count == 0 ? way : way.Skip(1));
            }
            return l;
        }

        /// <summary>Straight to a place on no ground, in steps of about 3 m: each on the ground there, and where there is none as high as the one before.</summary>
        private List<double[]> Stepped(double[] from, double[] to)
        {
            double dx = to[0] - from[0], dy = to[1] - from[1], z = from[2];
            int steps = Math.Max(1, (int)(Math.Sqrt(dx * dx + dy * dy) / 3));
            var l = new List<double[]>();
            for (int k = 0; k <= steps; k++)
            {
                double x = from[0] + dx * k / steps, y = from[1] + dy * k / steps;
                var p = new WorldPosition(_mission.Scene, UIntPtr.Zero, new Vec3((float)x, (float)y, (float)z), false);
                if (_mission.IsOrderPositionAvailable(in p, Own) && p.GetNavMeshZ() is float h && !float.IsNaN(h)) z = h;
                l.Add(new[] { x, y, z });
            }
            return l;
        }
    }
}
