using System;
using System.Collections.Generic;
using System.Linq;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;

namespace BannerlordAgents.Battle
{
    /// <summary>
    /// The same orders on my own side of a battle, for my lieutenant (contract battle-lieutenant, section 9). My men are never taken over: only what comes out of the book of whose men
    /// they are (BattleMyMen) is carried out, only on formations that are given, and it is asked again when an order's turn comes. Whoever changes such a formation's order - I, the
    /// game, another mod - has it from then on, and nothing here gives an order twice. The game's AI is never switched on, and what the men were told last stays.
    /// </summary>
    internal sealed partial class BattleHands
    {
        /// <summary>Whose men they are; null for the agent of the army I fight, whose formations are all its own.</summary>
        internal BattleMyMen Book;
        /// <summary>Formations that a move of men still under way is making: the field doesn't show them yet.</summary>
        internal readonly HashSet<string> Making = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>What an answer may do goes into the queue: written orders and moves of men first, then the orders, in the answer's own order.</summary>
        internal void TakeMine(MyPart p, Func<BattleMoment> now, BattleGround ground)
        {
            now = Field(now);
            foreach (KeyValuePair<string, string> w in p.Write) Keep(w.Key, w.Value);
            foreach (BattleMove m in p.Men)
            {
                BattleMove move = m;
                if (_field.By(m.To) == null) Making.Add(m.To.Trim());
                Queue(m, now, () => Void(p, move.From) ?? Void(p, move.To));
                _todo.Enqueue(_ => { Making.Remove(move.To.Trim()); return true; });
            }
            foreach (BattleEngineOrder e in p.Engines)
            {
                BattleEngineOrder engine = e;
                _todo.Enqueue(_ =>
                {
                    One(null, engine.Engine.Trim(), engine.Said, () => { string no = BattleCheck.Engine(engine, now(), ground) ?? (Castle == null ? "this is no siege" : Castle.Aim(engine)); Tell(engine.Said + ": " + (no == null ? "given" : no.Length == 0 ? "as before" : "not given, " + no)); });
                    return true;
                });
            }
            foreach (BattleOrder o in p.Orders)
            {
                BattleOrder order = o;
                Seek(order, now, ground);
                _todo.Enqueue(_ =>
                {
                    One(order.Formation, order.Formation.Trim(), order.Said, () =>
                    {
                        string no = Void(p, order.Formation) ?? Give(order, now(), ground);
                        Tell(order.Said + ": " + (no == null ? "given" : no.Length == 0 ? "as before" : "not given, " + no));
                        // it was to set them down, and came too late for that: I asked for something else than what they do now
                        if (string.IsNullOrEmpty(no) && p.Late.Contains(order)) Book.Tell("instead", order.Formation.Trim() + ": the fight had begun, so they march there instead of being set down", order.Formation.Trim());
                        // nothing I or my lieutenant wrote into an order goes without a word (battle-lieutenant.nothing-dropped)
                        if (string.IsNullOrEmpty(no) && BattleUnused.Words(order, Written) is string unused) Book.Tell("refused", order.Formation.Trim() + ": " + unused, order.Formation.Trim());
                        if (p.Once.Contains(order.Formation.Trim())) { if (string.IsNullOrEmpty(no)) Once(order); Book.Done(order.Formation, p.Tickets.TryGetValue(order.Formation.Trim(), out int t) ? t : 0); }
                    });
                    return true;
                });
            }
        }

        /// <summary>The written order of this name, kept or ours.</summary>
        private BattleWritten Written(string name) => name == null ? null : Shelf.TryGetValue(name.Trim(), out BattleWritten w) ? w : BattleWritten.Ours(name);

        private string Void(MyPart p, string name) => p.Tickets.TryGetValue(name.Trim(), out int t) && Book.Stands(name, t) ? null : "it has been ordered otherwise since, or your word came between";

        // ---------------------------------------------------------------- a siege on my side: what is told of men sent to a place, and what goes back

        /// <summary>What becomes of men who were sent to a place (contract battle-my-sieges, section 6); null in the field.</summary>
        internal BattleArrivals Arrivals;

        /// <summary>An order replaces another one: what our own steps had sent men to is called back, and a machine that was kept from calling its crew for it calls again.</summary>
        private void Over(Formation f, Held was, Held now, string name = null)
        {
            if (Castle == null) return;
            if (was != null) BattleSiege.CallBack(f, was.Joined);
            if (Book == null) return;
            Leaves(f, was?.Machine, now?.Machine);
            _cut[f.Index] = null;
            // nothing more is told of the place the old order sent it to; a new one that names a place is watched from its own beginning (Going)
            Arrivals?.Over(name ?? _field.Name(f));
        }

        /// <summary>On my side: what it worked is no longer its order's. Men at a ladder, a stone pile or a gate go back into their ranks; crews of a ram, a tower or an engine stay (crew-when-mine).</summary>
        private void Leaves(Formation f, UsableMachine was, UsableMachine now)
        {
            if (Book == null || Castle == null) return;
            if ((was is SiegeLadder || was is StonePile || was is CastleGate) && !ReferenceEquals(was, now)) BattleSiege.CallBack(f, new List<UsableMachine> { was });
            Castle.LetMine(f, now);
        }

        /// <summary>What goes back when my own hand takes a formation: done in the battle's own turn, because that hand's word comes in the middle of the game's giving the order.</summary>
        private readonly List<CallBack> _back = new List<CallBack>();
        private sealed class CallBack { public string Name, Said; public Action Do; }
        internal void GoBack()
        {
            if (_back.Count == 0) return;
            var now = new Queue<CallBack>(_back);
            _back.Clear();
            while (now.Count > 0)
            {
                CallBack b = now.Dequeue();
                try { b.Do(); }
                catch (Exception e)
                {
                    // only this calling back is over (battle-lieutenant.our-error); if all is to end, the others are still called back with the rest
                    if (b.Name != null && Broke != null && Broke(b.Name, b.Said, Broken.Order, e)) continue;
                    _back.AddRange(now);
                    throw;
                }
            }
        }

        /// <summary>I have sent men to this machine myself. The game then only lets them go along and waits for the machine to call them: what kept it from calling anybody is over.</summary>
        internal void Click(UsableMachine at) { if (Castle != null && at is SiegeWeapon w) _back.Add(new CallBack { Do = () => Castle.CallsAgain(w) }); }

        /// <summary>A storm or the taking back of a side: it has arrived only when that side's place is won, whatever its steps are.</summary>
        private static bool ForSide(BattleOrder o) => o?.Do == "rules" && o.Side != null && (BattleText.Same(o.Rules, "storm by a side") || BattleText.Same(o.Rules, "take a side back"));

        /// <summary>Men are sent to a place: from now on it is watched whether they get there. A storm, or a side taken back, goes to that side's place whatever its steps are.</summary>
        private void Going(Formation f, Held h, BattleOrder step, BattleMoment now)
        {
            if (Arrivals == null) return;
            string name = _field.Name(f), place, key = h.Key;
            BattleOrdered to;
            if (ForSide(h.Order))
            {
                if (!ReferenceEquals(step, h.Order)) return;   // its own steps are no orders of their own
                place = Castle.PlaceOf(h.Order.Side);
                to = place == null ? null : Castle.Where(place);
            }
            else
            {
                // a step that leads to no place: whoever gets anywhere now wasn't sent there any more
                if (step.Do != "go" && step.Do != "shoot from" && step.Do != "hold side" && step.Do != "shape") { if (h.Rules != null) Arrivals.Rests(name); else Arrivals.Over(name); return; }
                // "30 m ahead" of itself is given by where it stood, and it goes on from there itself
                bool itself = step.At?.Of != null && BattleText.Same(step.At.Of, name);
                place = step.Do == "shape" ? BattleLines.Along(step.Along, null) : step.Do == "hold side" ? Castle.PlaceOf(step.Side) : itself ? BattleArrivals.Metres : BattleArrivals.Called(step.At);
                to = new BattleOrdered { At = h.At.GetGroundVec3(), Room = h.Room };
                // holding a side goes to and fro between its place and the one behind it: that is one order, told once. A reserve is told of anew for each side it goes to
                if (!(h.Order.Do == "rules" && h.Order.Side != null && BattleSiegeOrders.Ours(h.Order.Rules)?.Needs.Contains("side") == true)) key += "|" + place;
                // two steps of a written order can both lead to metres, and these have no name to tell them apart
                if (h.Rules != null && step.At != null && step.At.Name == null) key += "|" + h.Rules.Step;
            }
            if (place == null || to == null) { Arrivals.Over(name); return; }
            Arrivals.Sent(name, key, place, _field.FromMap(to.At.AsVec2), now, step.Do == "go" && !BattleText.Same(step.At?.Of ?? "", name) ? step.At?.Of : null);
        }

        /// <summary>An order ended by itself. A storm won or a side taken back is told as arrived, one without a way left as stuck: gives those words, null when there is nothing of that to tell.</summary>
        private MyTold Ended(Formation f, Held h, string why, Func<BattleMoment> now)
        {
            if (Castle == null) return null;
            BattleSiege.CallBack(f, h.Joined);
            if (Book == null) return null;
            string name = _field.Name(f);
            // a march that ends because they are there is told as such before the list forgets it; read anew, for another formation's order may have changed in this very frame
            if (Arrivals != null && why == "it has arrived") Arriving(_field.Moment(false, true, null));
            bool ours = Arrivals != null && h.Order.Do == "rules" && BattleSiegeOrders.Ours(h.Order.Rules) != null;
            MyTold t = !ours ? null : BattleSiegeOrders.NoWay(why) ? ForSide(h.Order) ? Arrivals.NoWay(name, why, now()) : null : BattleSiegeOrders.Won(why) ? Arrivals.Won(name, now()) : null;
            if (Arrivals != null && why == "it has arrived") t = Arrivals.Reached(name, _field.Moment(false, true, null));
            // whoever can't get there any more is watched on: some may be up there already (battle-my-sieges.after-all)
            if (ours && BattleSiegeOrders.NoWay(why) && ForSide(h.Order)) _cut[f.Index] = h.Order.Side;
            else Arrivals?.Over(name);
            return t;
        }

        /// <summary>With each look: who has arrived, and who doesn't get on.</summary>
        internal void Arriving(BattleMoment now)
        {
            if (Arrivals == null) return;
            Held Of(string n) { Formation f = _field.By(n); return f == null ? null : _held[f.Index]; }
            Dictionary<string, BattleFormation> once = SentOnce(now);
            foreach (MyTold t in Arrivals.Look(now, n => Of(n) is Held h && ((h.Now ?? h.Order)?.Do == "strike" || (h.Now ?? h.Order)?.Do == "work"), n => ForSide(Of(n)?.Order), n => once.TryGetValue(n, out BattleFormation f) ? f : null, Up)) Book.Tell(t.Kind, t.Text, t.Formation);
        }

        /// <summary>The side that a formation stormed or took back until no way was left, until it is ordered anew.</summary>
        private readonly string[] _cut = new string[BattleSeat.Slots];

        /// <summary>How many of a formation's men stand at the place of the side it storms or takes back, or did until no way was left; null for one that does neither.</summary>
        private int? Up(string name)
        {
            Formation f = _field.By(name);
            if (f == null || Castle == null) return null;
            string side = _held[f.Index]?.Order is BattleOrder o && ForSide(o) ? o.Side : _cut[f.Index];
            return side == null ? (int?)null : Castle.Up(f, side);
        }

        /// <summary>My guards and a formation given back have been sent somewhere once and are mine again. Nothing is held of that order; it is only watched whether they get there, until somebody orders them anew.</summary>
        private sealed class Errand { public Held Order; public BattleOrdered To; public readonly BattleGathering Comes = new BattleGathering(); }
        private readonly Errand[] _once = new Errand[BattleSeat.Slots];

        /// <summary>Their rows with who stands at that place, which the field counts only for an order that is held.</summary>
        private Dictionary<string, BattleFormation> SentOnce(BattleMoment now)
        {
            var rows = new Dictionary<string, BattleFormation>(StringComparer.OrdinalIgnoreCase);
            for (int s = 0; s < _once.Length; s++)
            {
                Errand w = _once[s];
                if (w?.To == null) continue;
                Formation f = _field.Of(s);
                string name = _field.Name(f);
                BattleFormation b = now.OwnBy(name);
                // a line may be shared out or laid anew after the order: whoever still stands along one is still on it, for my own drawing or any order of mine ends this errand (Let)
                ShapedHeld line = w.Order.Order?.Do == "shape" ? BattleShaped.On(f) : null;
                if (line != null) w.To.At = line.Middle.GetGroundVec3();
                if (_held[s] != null || BattleMoment.Gone(b) || line == null && (f.IsAIControlled || f.GetReadonlyMovementOrderReference().OrderEnum != w.Order.Took || f.OrderPosition.Distance(w.Order.Ordered) > 3f))
                {
                    _once[s] = null;
                    if (_held[s] == null) Arrivals.Over(name);   // else the new order has said already where they go
                    continue;
                }
                // along a line places are counted, as for one that is held
                if (b.Places.HasValue)
                {
                    b.NoMore = w.Comes.NoMore(new double[] { w.To.At.x, w.To.At.y }, b.There ?? 0, BattleLines.Wanted(b), null, now.T);
                    rows[name] = b;
                    continue;
                }
                int there = _field.There(f, w.To);
                rows[name] = new BattleFormation
                {
                    Name = b.Name, Men = b.Men, At = b.At, Fallen = b.Fallen, Contact = b.Contact, There = there, Room = w.To.Room, Arrived = BattleBlocks.Arrived(there, b.Men, w.To.Room),
                    NoMore = w.Comes.NoMore(new double[] { w.To.At.x, w.To.At.y }, there, b.Men, w.To.Room, now.T)
                };
            }
            return rows;
        }

        // ---------------------------------------------------------------- a line my lieutenant gave (contract battle-lines)

        private readonly BattleLines _lines = new BattleLines();

        /// <summary>With each look, in the field too: how many men have a place in it, as soon as that is known.</summary>
        internal void Lines(BattleMoment now)
        {
            if (Book == null) return;
            foreach (MyTold t in _lines.Look(now, n =>
            {
                Formation f = _field.By(n);
                Held h = f == null ? null : _held[f.Index] ?? _once[f.Index]?.Order;
                BattleOrder o = h?.Now ?? h?.Order;
                return o?.Do != "shape" ? null : new BattleLine { Key = h.Key + "|" + h.Rules?.Step, Along = o.Along };
            })) Book.Tell(t.Kind, t.Text, t.Formation);
        }

        /// <summary>Ordered once: nothing is held afterwards. A shield wall that would close up a few seconds later does so at once.</summary>
        private void Once(BattleOrder o)
        {
            Formation f = _field.By(o.Formation);
            if (f == null || _held[f.Index] == null) return;
            if (_held[f.Index].CloseAt > 0) f.SetArrangementOrder(ArrangementOrder.ArrangementOrderShieldWall);
            Held sent = _held[f.Index];
            BattleOrdered to = Arrivals == null ? null : Ordered(f.Index, sent);
            _held[f.Index] = null;
            _once[f.Index] = to == null && o.Do != "shape" ? null : new Errand { Order = sent, To = to };
            if (to == null) Arrivals?.Over(_field.Name(f));
        }

        /// <summary>Some written order that runs asks about arrows, shields or morale.</summary>
        internal bool LooksAtMen => Array.Exists(_held, h => h?.Rules?.LooksAtMen == true);

        /// <summary>
        /// The formations it has are looked over: an order that has ended goes on to its next one, rules are read. One whose order somebody else has changed, or whose AI somebody
        /// switched on, is mine again as it stands: nothing is given a second time.
        /// </summary>
        internal void WatchMine(Func<BattleMoment> now, BattleGround ground, bool look)
        {
            if (Busy) return;
            BattleMoment plain = null, men = null;
            Func<BattleMoment> read = Field(now), full = Full == null ? null : Field(Full);
            now = () => men ?? plain ?? (plain = read());
            Func<BattleMoment> withMen = full == null ? now : () => men ?? (men = full());
            foreach (int s in _field.Seat.Places)
            {
                Formation f = _field.Of(s);
                Held h = _held[s];
                if (h != null) { One(h.Order?.Formation, (h.Order?.Formation ?? _field.Name(f)).Trim(), h.Order?.Said ?? "its order", () => WatchOne(s, f, h, now, withMen, ground, look), s); continue; }
                Formation to = f.CountOfUnits == 0 ? null : _wentTo[s];
                if (to != null && to.CountOfUnits > 0) Return(f, to, _sent[s]);
            }
        }

        private void WatchOne(int s, Formation f, Held h, Func<BattleMoment> now, Func<BattleMoment> withMen, BattleGround ground, bool look)
        {
            if (f.CountOfUnits == 0)
            {
                _held[s] = null;
                string was = h.Order?.Formation ?? _field.Names.Has(s);
                // what it had at a machine, a gate or a ladder ends with it, and a machine it worked alone calls its crew again
                Over(f, h, null, was ?? "");
                if (was != null) Book.Tell("broken", was + " is gone" + _field.Fate(was), was);
                return;
            }
            string name = _field.Name(f);
            if (!Book.Has(name)) { Let(s, true); return; }
            bool other = f.IsAIControlled || f.GetReadonlyMovementOrderReference().OrderEnum != h.Took || (h.Move == MovementOrder.MovementOrderEnum.Move && f.OrderPosition.Distance(h.Ordered) > 3f);
            // the game itself changes only orders that go by a machine or a gate, or that have no enemy left; a march it never touches, whether it has arrived or not
            if (other && ((h.Now ?? h.Order)?.Do == "go" || Over(f, h) == null))
            {
                _held[s] = null;
                Over(f, h, null);
                Book.Changed(name, _mission.CurrentTime);
                return;
            }
            Turn(f, h, now, withMen, ground, look);
        }

        // ---------------------------------------------------------------- when our own code fails at one order

        /// <summary>Our code failed at one order: whose, what was ordered, what kind of order it was, and the error. True: only that order ends (battle-lieutenant.our-error). False, or not set: all of them.</summary>
        internal Func<string, string, Broken, Exception, bool> Broke;

        /// <summary>The field couldn't be read: that is no fault of the order that wanted to look at it.</summary>
        private sealed class NotReadable : Exception { internal NotReadable(Exception e) : base("the field couldn't be read", e) { } }

        private static Func<BattleMoment> Field(Func<BattleMoment> read) => () =>
        {
            try { return read(); }
            catch (Exception e) when (!(e is NotReadable)) { throw new NotReadable(e); }
        };

        /// <summary>How many men of the move at hand have gone over so far.</summary>
        private int _went;
        internal int Went => _went;

        /// <summary>
        /// A move of men from one formation to another is one of my lieutenant's orders, too: when it fails only the move is over, and both formations keep what they had. Whoever has gone over by then stays
        /// there, and the game is told of it (changed).
        /// </summary>
        private bool Moves(BattleMove m, Func<Func<bool>, bool> go, Func<bool> time, Action changed)
        {
            try { return go(time); }
            catch (Exception e) when (!(e is NotReadable))
            {
                if (Book == null || Broke == null || !Broke(m.From.Trim(), m.Said, Broken.Move, e)) throw;
                Exception more = null;
                Alone(changed, ref more);
                if (more != null) Diag.Error("my lieutenant in this battle: ending the move that failed", more);
                return true;
            }
        }

        /// <summary>A formation couldn't even be looked at. Under an order of my lieutenant's that is that order's failure, and only it ends; else it is nobody's, and this says no.</summary>
        internal bool Blame(Formation f, Exception e)
        {
            BattleOrder o = f != null && _field.Seat.Has(f.Index) ? _held[f.Index]?.Order : null;
            if (o == null || Broke == null || !Broke(o.Formation.Trim(), o.Said, Broken.Order, e)) return false;
            Exception more = null;
            Alone(() => Let(f.Index, true), ref more);
            if (more != null) Diag.Error("my lieutenant in this battle: ending the order that failed", more);
            return true;
        }

        /// <summary>
        /// One order and nothing else. When it fails, it is over, its men keep the last thing they were told, or stand where they are under an order that goes on by itself, and all
        /// others go on. An engine goes back to targets of its own. formation: null for an engine.
        /// </summary>
        internal void One(string formation, string name, string said, Action a, int slot = -1)
        {
            try { a(); }
            catch (Exception e) when (!(e is NotReadable))
            {
                bool engine = formation == null && slot < 0;
                if (Broke == null || !Broke(name, said, engine ? Broken.Engine : Broken.Order, e)) throw;
                Exception more = null;
                Alone(() =>
                {
                    if (engine) { if (Book?.Fight != false) Castle?.Aim(new BattleEngineOrder { Engine = name, Free = true }); return; }   // before the siege begins it was only set somewhere, and aims at nothing
                    int s = slot >= 0 ? slot : _field.By(formation)?.Index ?? -1;
                    if (s >= 0) Let(s, true);
                }, ref more);
                if (more != null) Diag.Error("my lieutenant in this battle: ending the order that failed", more);
            }
        }

        /// <summary>
        /// This formation is no longer the lieutenant's. It keeps what it was told last; only under a written order, which nobody follows any more, its men stand where they are (stand),
        /// or at the castle's place where some of them already are.
        /// After an order of my own nothing is touched at all.
        /// </summary>
        /// <remarks>at: the machine or gate my own hand has just sent it to, or called it off: there nothing is undone.</remarks>
        internal void Let(int slot, bool stand, UsableMachine at = null)
        {
            Held h = _held[slot];
            _held[slot] = null;
            if (h != null && at != null)
            {
                h.Joined?.RemoveAll(m => ReferenceEquals(m, at));
                if (ReferenceEquals(h.Machine, at)) h.Machine = null;
            }
            if (h != null && Castle != null) { Formation of = _field.Of(slot); if (stand) Over(of, h, null); else _back.Add(new CallBack { Name = h.Order?.Formation?.Trim(), Said = h.Order?.Said, Do = () => Over(of, _held[slot] == null ? h : new Held { Joined = h.Joined }, _held[slot]) }); }
            // men who were moved from here or to here are sent after the others no more: whoever puts them back means it
            Formation gone = _field.Of(slot);
            _wentTo[slot] = null;
            _sent[slot] = null;
            _once[slot] = null;
            if (h == null) Arrivals?.Over(_field.Name(gone));
            for (int i = 0; i < _wentTo.Length; i++) if (_wentTo[i] == gone) _wentTo[i] = null;
            if (!stand || h?.Rules == null) return;
            Formation f = _field.Of(slot);
            if (f.CountOfUnits == 0 || f.IsAIControlled) return;
            Held stays = null;
            try { stays = Stays(f, h); }
            catch (Exception e) { Diag.Swallowed("my lieutenant in this battle: the place a formation stays at", e); }   // this also ends its orders after an error of ours
            if (stays == null) f.SetMovementOrder(MovementOrder.MovementOrderMove(Here(f)));
            else if (stays.Anew) Apply(f, stays);
        }

        /// <summary>Set down before the fight: how the game holds it now is how it was left, so that a change by somebody else shows. Only on my side; the enemy's agent gives each order anew as the fight begins.</summary>
        private void SetDownHere(Formation f)
        {
            if (Book == null) return;
            _held[f.Index].Ordered = f.OrderPosition;
            _held[f.Index].Took = f.GetReadonlyMovementOrderReference().OrderEnum;
        }

        internal void Let(string name, bool stand) { Formation f = _field.By(name); if (f != null) Let(f.Index, stand); }

        /// <summary>All of them, and whatever still waits for its turn. Each step stands alone, so that one that fails doesn't keep the others from being done. Gives what failed.</summary>
        internal Exception LetAll(bool stand)
        {
            Exception first = null;
            _todo.Clear();
            Making.Clear();
            Array.Clear(_wentTo, 0, _wentTo.Length);
            Array.Clear(_sent, 0, _sent.Length);
            Array.Clear(_once, 0, _once.Length);
            Array.Clear(_cut, 0, _cut.Length);
            _lines.Clear();
            foreach (int s in _field.Seat.Places) { int slot = s; Alone(() => Let(slot, stand), ref first); }
            Alone(GoBack, ref first);
            Arrivals?.Clear();
            if (Castle != null) { Exception castle = null; Alone(() => castle = Castle.LetMine(null), ref first); first = first ?? castle; }
            return first;
        }

        /// <summary>I have fallen, and the game has switched its AI on for all my formations: those the lieutenant has are taken back from it, with the order they had.</summary>
        internal void TakeBack(IEnumerable<string> names)
        {
            foreach (string n in names)
            {
                Formation f = _field.By(n);
                if (f == null || f.CountOfUnits == 0 || !f.IsAIControlled) continue;
                Held h = _held[f.Index];
                // one after the other, each by itself: a failure at one must not leave the others with the game's AI
                One(n, n.Trim(), h?.Order?.Said ?? "keep your formation after your fall", () =>
                {
                    f.SetControlledByAI(false);
                    if (h != null) { Apply(f, h); Join(f, h); }   // the game's AI may have had them on a charge, whose end takes them off gates and ladders
                    else f.SetMovementOrder(MovementOrder.MovementOrderMove(Here(f)));   // given by a word alone, without an order: it stands where it is
                }, f.Index);
            }
        }

        /// <summary>What still holds from the lieutenant's orders once I have a formation again, in words; "" when nothing does that I could miss.</summary>
        internal string Stays(string name)
        {
            Formation f = _field.By(name);
            if (f == null || f.CountOfUnits == 0) return "";
            string s = f.FiringOrder.OrderEnum == FiringOrder.RangedWeaponUsageOrderEnum.HoldYourFire ? " It holds its fire." : "";
            return f.RidingOrder.OrderEnum == RidingOrder.RidingOrderEnum.Dismount ? s + " It is told to stay dismounted." : s;
        }

        /// <summary>A written order of this name is there, mine or one it has made.</summary>
        internal bool Knows(string name) => Shelf.ContainsKey(name.Trim()) || BattleWritten.Ours(name) != null;

        internal static bool Failed(string line) => line.Contains(": not given") || line.Contains(": not done") || line.Contains("\" was refused") || line.Contains(" can't be done, ");
    }
}
