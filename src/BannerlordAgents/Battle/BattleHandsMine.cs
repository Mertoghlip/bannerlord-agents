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
            foreach (KeyValuePair<string, string> w in p.Write) Keep(w.Key, w.Value);
            foreach (BattleMove m in p.Men)
            {
                BattleMove move = m;
                if (_field.By(m.To) == null) Making.Add(m.To.Trim());
                Queue(m, now, () => Void(p, move.From) ?? Void(p, move.To));
                _todo.Enqueue(_ => { Making.Remove(move.To.Trim()); return true; });
            }
            foreach (BattleOrder o in p.Orders)
            {
                BattleOrder order = o;
                _todo.Enqueue(_ =>
                {
                    string no = Void(p, order.Formation) ?? Give(order, now(), ground);
                    Tell(order.Said + ": " + (no == null ? "given" : no.Length == 0 ? "as before" : "not given, " + no));
                    if (p.Once.Contains(order.Formation.Trim())) { if (string.IsNullOrEmpty(no)) Once(order); Book.Done(order.Formation, p.Tickets.TryGetValue(order.Formation.Trim(), out int t) ? t : 0); }
                    return true;
                });
            }
        }

        private string Void(MyPart p, string name) => p.Tickets.TryGetValue(name.Trim(), out int t) && Book.Stands(name, t) ? null : "it has been ordered otherwise since, or your word came between";

        /// <summary>Ordered once: nothing is held afterwards. A shield wall that would close up a few seconds later does so at once.</summary>
        private void Once(BattleOrder o)
        {
            Formation f = _field.By(o.Formation);
            if (f == null || _held[f.Index] == null) return;
            if (_held[f.Index].CloseAt > 0) f.SetArrangementOrder(ArrangementOrder.ArrangementOrderShieldWall);
            _held[f.Index] = null;
        }

        /// <summary>
        /// The formations it has are looked over: an order that has ended goes on to its next one, rules are read. One whose order somebody else has changed, or whose AI somebody
        /// switched on, is mine again as it stands: nothing is given a second time.
        /// </summary>
        internal void WatchMine(Func<BattleMoment> now, BattleGround ground, bool look)
        {
            if (Busy) return;
            BattleMoment plain = null, men = null;
            Func<BattleMoment> read = now, full = Full;
            now = () => men ?? plain ?? (plain = read());
            Func<BattleMoment> withMen = full == null ? now : () => men ?? (men = full());
            foreach (int s in _field.Seat.Places)
            {
                Formation f = _field.Of(s);
                Held h = _held[s];
                if (f.CountOfUnits == 0)
                {
                    if (h == null) continue;
                    _held[s] = null;
                    string was = h.Order?.Formation ?? _field.Names.Has(s);
                    if (was != null) Book.Tell("broken", was + " is gone" + _field.Fate(was), was);
                    continue;
                }
                if (h == null)
                {
                    Formation to = _wentTo[s];
                    if (to != null && to.CountOfUnits > 0) Return(f, to, _sent[s]);
                    continue;
                }
                string name = _field.Name(f);
                if (!Book.Has(name)) { Let(s, true); continue; }
                bool other = f.IsAIControlled || f.GetReadonlyMovementOrderReference().OrderEnum != h.Took || (h.Move == MovementOrder.MovementOrderEnum.Move && f.OrderPosition.Distance(h.Ordered) > 3f);
                if (other && Over(f, h) == null)
                {
                    _held[s] = null;
                    Book.Changed(name, _mission.CurrentTime);
                    continue;
                }
                Turn(f, h, now, withMen, ground, look);
            }
        }

        /// <summary>
        /// This formation is no longer the lieutenant's. It keeps what it was told last; only under a written order, which nobody follows any more, its men stand where they are (stand).
        /// After an order of my own nothing is touched at all.
        /// </summary>
        internal void Let(int slot, bool stand)
        {
            Held h = _held[slot];
            _held[slot] = null;
            // men who were moved from here or to here are sent after the others no more: whoever puts them back means it
            Formation gone = _field.Of(slot);
            _wentTo[slot] = null;
            _sent[slot] = null;
            for (int i = 0; i < _wentTo.Length; i++) if (_wentTo[i] == gone) _wentTo[i] = null;
            if (!stand || h?.Rules == null) return;
            Formation f = _field.Of(slot);
            if (f.CountOfUnits > 0 && !f.IsAIControlled) f.SetMovementOrder(MovementOrder.MovementOrderMove(Here(f)));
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
            foreach (int s in _field.Seat.Places) { int slot = s; Alone(() => Let(slot, stand), ref first); }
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
                f.SetControlledByAI(false);
                if (h != null) Apply(f, h);
                else f.SetMovementOrder(MovementOrder.MovementOrderMove(Here(f)));   // given by a word alone, without an order: it stands where it is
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
