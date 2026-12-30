using System;
using System.Collections.Generic;
using System.Linq;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace BannerlordAgents.Battle
{
    /// <summary>What its formations do for an army that attacks (contract battle-attack, sections 1 and 7): read from the orders in force, or from an answer that isn't carried out yet.</summary>
    internal sealed partial class BattleHands
    {
        /// <summary>What the campaign knows of this battle: whether there is a retreat in the open goes by it. Null: there is none there.</summary>
        internal BattleAbout About;
        /// <summary>Called when the last order of an answer has been given, with that answer.</summary>
        internal Action<BattleAnswer> Answered = a => { };

        /// <summary>
        /// Each formation that has men, by the order it has now. answer: to weigh what the last answer came to. Then contact doesn't count for one whose order leads it away.
        /// </summary>
        internal List<BattleActing> Acting(BattleMoment now, bool answer)
        {
            var l = new List<BattleActing>();
            for (int s = 0; s < 8; s++)
            {
                Formation f = _field.Of(s);
                if (f.CountOfUnits == 0) continue;
                Held h = _held[s];
                BattleOrder o = h?.Now ?? (h?.Rules == null ? h?.Order : null);
                bool runs = Runs(s);
                double? nearer = o == null || runs ? null : Nearer(f, h);
                bool along = h?.Entity != null && h.Move == MovementOrder.MovementOrderEnum.FollowEntity;
                bool contact = Contact(now, s) && !(answer && (runs || BattleText.Same(o?.Do, "fall back") || nearer < 0));
                // one that goes on in the way the game had it in has no order of the agent's: what the game has it do counts
                bool attacks = !runs && (o == null && h?.Ready == true ? contact || Storms(f) : BattleAttack.UnderWay(contact, o?.Do, along));
                l.Add(new BattleActing { Men = f.CountOfUnits, Attacks = attacks, Marches = !attacks && BattleAttack.Marches(o?.Do, nearer), Retreats = runs });
            }
            return l;
        }

        /// <summary>
        /// The same for an answer before anything of it is carried out: a formation it leaves alone would hold its ground. The men it moves from one formation to another count where they
        /// would go, also for a formation there isn't yet.
        /// </summary>
        internal List<BattleActing> Would(BattleAnswer a, Func<BattleMoment> now, BattleGround ground)
        {
            var l = new List<BattleActing>();
            BattleMoment m = now();
            var men = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int s = 0; s < 8; s++) if (_field.Of(s).CountOfUnits > 0 && _field.Names.Has(s) is string own) men[own] = _field.Of(s).CountOfUnits;
            foreach (BattleMove x in a.Men)
                try
                {
                    if (!MayForm || x.To == null || BattleCheck.Move(x, m, Free()) != null || !(_field.By(x.From) is Formation from)) continue;
                    int go = Math.Min(men.TryGetValue(x.From, out int had) ? had : 0, Choose(from, x).Count);
                    men[x.From] = had - go;
                    men[x.To] = (men.TryGetValue(x.To, out int there) ? there : 0) + go;
                }
                catch (Exception e) { Diag.Swallowed("weighing men who change formations", e); }
            foreach (KeyValuePair<string, int> had in men)
            {
                if (had.Value <= 0) continue;
                string name = had.Key;
                int s = _field.Names.Slot(name) ?? -1;
                Formation f = s >= 0 && _field.Of(s).CountOfUnits > 0 ? _field.Of(s) : null;   // null: one it makes itself
                BattleOrder o = a.Orders.LastOrDefault(x => BattleText.Same(x.Formation, name)), first = null;
                if (o != null && (f == null || BattleCheck.Order(o, m, ground) == null)) try { first = First(o, now, ground); } catch (Exception e) { Diag.Swallowed("weighing an order", e); }
                bool runs = BattleText.Same(first?.Do, "retreat") && NoRetreat == null, away = runs || BattleText.Same(first?.Do, "fall back") || f != null && first?.At?.Point != null && Nearer(f, _field.ToMap(first.At.Point)) < 0;
                bool along = first?.Thing != null && (first.Thing.IndexOf("ram", StringComparison.OrdinalIgnoreCase) >= 0 || first.Thing.IndexOf("tower", StringComparison.OrdinalIgnoreCase) >= 0);
                l.Add(new BattleActing { Men = had.Value, Attacks = !runs && BattleAttack.UnderWay(f != null && Contact(m, s) && !away, first?.Do, along), Retreats = runs });
            }
            return l;
        }

        private bool Contact(BattleMoment now, int slot) => now?.OwnBy(_field.Names.Has(slot))?.Contact?.Count > 0;

        /// <summary>The game's own way for it goes forward: it charges, advances, or strikes at a gate or a wall.</summary>
        private static bool Storms(Formation f)
        {
            switch (f.GetReadonlyMovementOrderReference().OrderEnum)
            {
                case MovementOrder.MovementOrderEnum.Charge:
                case MovementOrder.MovementOrderEnum.ChargeToTarget:
                case MovementOrder.MovementOrderEnum.Advance:
                case MovementOrder.MovementOrderEnum.AttackEntity:
                case MovementOrder.MovementOrderEnum.FollowEntity: return true;
                default: return false;
            }
        }

        private double? Nearer(Formation f, Held h) => h.Move == MovementOrder.MovementOrderEnum.Move && h.At.IsValid ? Nearer(f, h.At.AsVec2) : null;

        /// <summary>So many metres nearer to the enemy formation closest to it the place lies than its front stands now; null when none of theirs is on the field.</summary>
        private double? Nearer(Formation f, Vec2 place)
        {
            Vec2 at = f.CurrentPosition;
            Formation close = _field.Theirs.SelectMany(t => t.FormationsIncludingSpecialAndEmpty).Where(x => x.CountOfUnits > 0).OrderBy(x => x.CachedAveragePosition.DistanceSquared(at)).FirstOrDefault();
            return close == null ? (double?)null : at.Distance(close.CachedAveragePosition) - place.Distance(close.CachedAveragePosition);
        }
    }
}
