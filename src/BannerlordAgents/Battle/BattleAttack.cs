using System;
using System.Collections.Generic;
using System.Linq;

namespace BannerlordAgents.Battle
{
    /// <summary>What an answer comes to for an army that attacks.</summary>
    internal enum BattleActs { Neither, Marches, Attacks, Retreats }

    /// <summary>One formation, as it stands after an answer.</summary>
    internal sealed class BattleActing { public int Men; public bool Attacks, Marches, Retreats; }

    /// <summary>The numbers of what is asked of an attacker, as the agent is told them (contract battle-attack, section 6). The first four no setting changes.</summary>
    internal sealed class BattleAttackNumbers
    {
        internal const double Share = 0.25, Run = 0.75, Clearly = 20, Again = 60;
        public double EnoughMen = Share * 100, RetreatMen = Run * 100, Nearer = Clearly, AsksAgain = Again;
        /// <summary>Jan 1, 2027: a minute, one wait, a minute; with three times as much and two waits it stood nine minutes before its first real attack.</summary>
        internal const double After = 60, Wait = 60;
        internal const int Waits = 1;
        public double IdleAfter = After, IdleLosses = 2, WaitMost = Wait;
        public int WaitsMost = Waits;
    }

    /// <summary>
    /// As the attacker the enemy's agent attacks or retreats (ontology area battle-attack): who is the attacker, what an attack is, and what an answer comes to. No game types, and
    /// nothing here gives an order.
    /// </summary>
    internal static class BattleAttack
    {
        internal const string You = "You are the attacker: your side came to fight, and the other side needn't come to you. Waiting takes no field.";

        /// <summary>It is the attacker, as far as that is known. kind, side and siege as BattleAbout has them.</summary>
        internal static bool Attacker(string kind, string side, bool siege)
            => BattleText.Same(side, "attacker") && (siege || new[] { BattleKinds.Storm, BattleKinds.Field, BattleKinds.Village, BattleKinds.Camp, BattleKinds.Sally }.Any(k => BattleText.Same(kind, k)));

        /// <summary>An attack is under way in a formation (battle-attack.under-way). order: what it is doing, of a written order the step it is in. along: it takes a ram or a tower along.</summary>
        internal static bool UnderWay(bool contact, string order, bool along)
            => contact || new[] { "charge", "advance", "storm", "strike" }.Any(a => BattleText.Same(order, a)) || (along && BattleText.Same(order, "work"));

        /// <summary>It marches nearer. nearer: so many metres nearer to the closest enemy formation its place lies than it stands now; null: its order has no place, or no enemy is known.</summary>
        internal static bool Marches(string order, double? nearer, double clearly = BattleAttackNumbers.Clearly)
            => nearer >= clearly && new[] { "go", "shape", "shoot from" }.Any(a => BattleText.Same(order, a));

        /// <summary>Enough men take part.</summary>
        internal static bool Enough(int some, int men, double share = BattleAttackNumbers.Share) => men > 0 && some > 0 && some >= share * men;

        /// <summary>What an answer comes to, over all formations that have men.</summary>
        internal static BattleActs Of(IEnumerable<BattleActing> formations, double share = BattleAttackNumbers.Share, double retreat = BattleAttackNumbers.Run)
        {
            List<BattleActing> l = (formations ?? new BattleActing[0]).Where(f => f != null && f.Men > 0).ToList();
            int men = l.Sum(f => f.Men), attack = l.Where(f => f.Attacks).Sum(f => f.Men);
            return Enough(l.Where(f => f.Retreats).Sum(f => f.Men), men, retreat) ? BattleActs.Retreats
                : Enough(attack, men, share) ? BattleActs.Attacks
                : Enough(attack + l.Where(f => f.Marches && !f.Attacks).Sum(f => f.Men), men, share) ? BattleActs.Marches : BattleActs.Neither;
        }
    }

    internal enum BattleStanding { Fights, Moves, Stands, Idle }

    /// <summary>
    /// Whether an attacker stands idle (battle-attack.idle). An attack with enough men sets its clock back to nothing, a march nearer or a retreat only stops it, and my losses show that it
    /// fights although nobody of its men goes forward. Times are the battle's own.
    /// </summary>
    internal sealed class BattleIdle
    {
        private struct At { public double T; public int Lost; }
        private readonly double _after, _losses, _share, _retreat;
        private readonly Queue<At> _seen = new Queue<At>();
        private double _was = double.NaN;

        /// <summary>after: seconds. losses: the share of all my men. share, retreat: those of its own men on the field that must attack, or be on a retreat.</summary>
        internal BattleIdle(double after = BattleAttackNumbers.After, double losses = 0.02, double share = BattleAttackNumbers.Share, double retreat = BattleAttackNumbers.Run)
        {
            _after = after; _losses = losses; _share = share; _retreat = retreat;
        }

        internal BattleStanding Stand { get; private set; } = BattleStanding.Stands;
        /// <summary>The clock (s): for so long no attack with enough men was under way, the time in which it moved left out.</summary>
        internal double For { get; private set; }

        /// <summary>At each look. mine: all my men in this battle, those still to come included; lost: how many of them have fallen or fled so far. -1: not known.</summary>
        internal BattleStanding Look(double t, int men, int attacking, int marching, int retreating, int mine, int lost)
        {
            double since = double.IsNaN(_was) ? 0 : Math.Max(0, t - _was);
            _was = t;
            bool bled = Bled(t, mine, lost);
            if (men <= 0) { For = 0; return Stand = BattleStanding.Stands; }
            if (BattleAttack.Enough(attacking, men, _share)) { For = 0; return Stand = BattleStanding.Fights; }
            bool moves = BattleAttack.Enough(attacking + marching, men, _share) || BattleAttack.Enough(retreating, men, _retreat);
            if (!moves) For += since;
            return Stand = bled ? BattleStanding.Fights : moves ? BattleStanding.Moves : For >= _after ? BattleStanding.Idle : BattleStanding.Stands;
        }

        /// <summary>I have lost the set share of my men within the set time.</summary>
        private bool Bled(double t, int mine, int lost)
        {
            if (mine <= 0 || lost < 0) return false;
            _seen.Enqueue(new At { T = t, Lost = lost });
            // counted from the last look that is as old as the set time, or older
            while (_seen.Count > 1 && _seen.ElementAt(1).T <= t - _after) _seen.Dequeue();
            int fell = lost - _seen.Peek().Lost;
            return fell > 0 && fell >= _losses * mine;
        }
    }

    /// <summary>What an answer says of a wait: what for, and how long.</summary>
    internal sealed class BattleWaits
    {
        public string For;
        public double Seconds;
        internal bool Whole => !string.IsNullOrWhiteSpace(For) && Seconds > 0 && !double.IsInfinity(Seconds);
    }

    internal enum BattleAsked { NotAsked, Acts, Marches, Waits, ToldAgain, HandOver }

    /// <summary>
    /// What becomes of an attacker who stands idle (battle-attack.asked to leads-again): it is asked for an attack or a retreat, may wait a few times, is asked once more, and then the
    /// game's AI takes over. This only says so: waking the agent and giving the army back is for the battle agent. Nothing here throws.
    /// </summary>
    internal sealed class BattleAsking
    {
        /// <summary>Asked, Last: the cause went out and its answer is weighed; with Last it is the last one. Waits, Again: at _due it is asked again.</summary>
        private enum Open { Nothing, Asked, Waits, Again, Last }
        private readonly bool _retreat;
        private readonly double _most, _again;
        private readonly int _waits;
        private Open _open;
        private double _due;
        private string _for, _cause;
        private bool _unheard;

        internal BattleAsking(bool mayRetreat, double waitMost = BattleAttackNumbers.Wait, int waitsMost = BattleAttackNumbers.Waits, double again = BattleAttackNumbers.Again) { _retreat = mayRetreat; _most = waitMost; _waits = waitsMost; _again = again; }

        /// <summary>What the agent is told of its last answer because of this; null: nothing.</summary>
        internal string Told { get; private set; }
        /// <summary>Waits since the last look at which it fought.</summary>
        internal int Waited { get; private set; }
        /// <summary>The last question, or the wait it brought, still stands.</summary>
        internal bool Stands => _open != Open.Nothing;

        private void Close() { _open = Open.Nothing; _unheard = false; }
        private string Ask(Open now, string cause) { _open = now; return _cause = cause; }
        private string Do => _retreat ? ": attack, or retreat" : ": attack";

        /// <summary>At each look, after BattleIdle's. quiet: nothing may be asked now (battle-attack.no-asking). Gives the cause of a wake, each once; null: none.</summary>
        internal string Look(double t, BattleStanding stand, bool quiet, double idleFor)
        {
            if (stand == BattleStanding.Fights) Waited = 0;
            if (quiet || stand == BattleStanding.Fights || stand == BattleStanding.Stands) { Close(); return null; }
            if (stand == BattleStanding.Moves) return null;   // what is due comes when it stands again
            if (_unheard) { _unheard = false; return _cause; }
            switch (_open)
            {
                case Open.Nothing: return Ask(Open.Asked, "you are the attacker, and for " + BattleText.N(idleFor) + " s there was no attack" + Do);
                case Open.Waits: return t < _due ? null : Ask(Open.Asked, "your wait is over (\"" + _for + "\")" + Do);
                case Open.Again:
                    return t < _due ? null : Ask(Open.Last, _retreat ? "still no attack and no retreat: if this answer brings neither, the game's own AI takes your army over"
                        : "still no attack: if this answer brings none, the game's own AI takes your army over");
                default: return null;
            }
        }

        /// <summary>The answer to a wake that asked never came: the next look gives the same cause once more.</summary>
        internal void Unheard() => _unheard = _open == Open.Asked || _open == Open.Last;

        /// <summary>An answer to a wake has been carried out. asked: that wake carried a cause of Look's.</summary>
        internal BattleAsked Answered(double t, BattleActs acts, BattleWaits waits, bool asked)
        {
            Told = null;
            if (acts == BattleActs.Attacks || acts == BattleActs.Retreats) { Close(); return BattleAsked.Acts; }
            if (!asked || (_open != Open.Asked && _open != Open.Last)) return BattleAsked.NotAsked;
            if (_open == Open.Last) { Close(); return BattleAsked.HandOver; }
            bool left = Waited < _waits, march = acts == BattleActs.Marches, whole = waits?.Whole == true;
            if (left && whole)
            {
                Waited++;
                _for = waits.For.Trim();
                _due = t + Math.Min(waits.Seconds, _most);
                _open = Open.Waits;
                if (waits.Seconds > _most) Told = "you may wait " + BattleText.N(_most) + " s at most: you are asked again then";
                return BattleAsked.Waits;
            }
            if (left && march) { Waited++; Close(); return BattleAsked.Marches; }
            string no = !left && (whole || march) ? "you have waited " + Waited + (Waited == 1 ? " time" : " times") + " since your last attack, and that is all there is; "
                : waits != null && !whole ? "a wait needs \"for\" and \"seconds\"; " : null;
            _open = Open.Again;
            _due = t + _again;
            string then = "In " + BattleText.N(_again) + " s you are asked again; if that answer brings ";
            Told = no + (_retreat ? "you are the attacker, and this was neither an attack nor a retreat. " + then + "neither" : "you are the attacker, and this was no attack. " + then + "none") + ", the game's own AI takes your army over";
            return BattleAsked.ToldAgain;
        }
    }
}
