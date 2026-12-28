namespace BannerlordAgents.Battle
{
    /// <summary>
    /// Who leads the enemy's army, and whether the loading picture still waits (ontology/contracts/battle-loading.md). The one rule: the battle goes on whatever happens. The game's
    /// AI leads until an answer of the agent has been carried out, and takes the army back when the agent falls silent, its program is gone, our code fails, I press my key or the
    /// battle is decided. No game types, nothing here throws.
    /// </summary>
    internal sealed class BattleLead
    {
        private readonly double _longest, _most, _forMen;
        private readonly int _errorsMost, _lostMost;
        private int _errors, _lost;

        /// <summary>longestWait: for the plan, once both armies stand there. mostInAll: since the battle opened. forMen: for the armies to come onto the field. All in seconds by the clock on the wall.</summary>
        internal BattleLead(double longestWait, double mostInAll, double forMen, int errorsMost, int lostMost = 2)
        {
            _lostMost = lostMost;
            _longest = longestWait; _most = mostInAll; _forMen = forMen; _errorsMost = errorsMost;
        }

        /// <summary>The agent leads.</summary>
        internal bool Leads { get; private set; }
        /// <summary>It is out for the rest of this battle.</summary>
        internal bool Out { get; private set; }
        internal bool Decided { get; private set; }
        /// <summary>Why the army went back last; null when it never did.</summary>
        internal string Why { get; private set; }
        /// <summary>Why the loading stopped waiting; null while it still may.</summary>
        internal string WaitOver { get; private set; }

        /// <summary>An answer came: may it be carried out? Not once the agent is out or the battle is decided.</summary>
        internal bool Takes => !Out && !Decided;

        /// <summary>At least one order, place or move of men of an answer was carried out: from now on the agent leads.</summary>
        internal void Carried() { if (Takes) Leads = true; }

        // each gives true when the army has to be handed back now, that is, when the agent led
        /// <summary>An answer never came, or nothing in it could be read. One changes nothing; so many in a row, and nobody is there who could command.</summary>
        internal bool Lost(string why) => ++_lost >= _lostMost && Back("no answer came through, " + _lost + " times in a row (" + why + ")", false);
        /// <summary>An answer that could be read came: the count of lost ones begins anew.</summary>
        internal void Heard() => _lost = 0;
        internal bool Silent() => Back("the agent doesn't answer", false);
        internal bool RoomGone() => Back("the agent's program is gone", false);
        internal bool Error(string what)
        {
            WaitOver = WaitOver ?? "an error: " + what;
            return Back("an error: " + what, ++_errors >= _errorsMost);
        }
        internal bool MyKey() => Back("my key", true);
        /// <summary>fullRetreat: its whole army retreats. That it leads to the end, and nothing is handed back (battle-retreat.led-off).</summary>
        internal bool Decide(bool fullRetreat = false) { Decided = true; return !fullRetreat && Back("the battle is decided", false); }

        internal bool Back(string why, bool forGood)
        {
            bool led = Leads;
            Leads = false;
            Why = why;
            if (forGood) Out = true;
            return led;
        }

        /// <summary>
        /// May the loading picture stay? menThere: both armies stand on the field; waited: seconds since then (before: since the picture first asked); inAll: seconds since the
        /// battle opened; ready: the plan is there and the men are set down. Once it said no, it says no for the rest of the battle.
        /// </summary>
        internal bool KeepLoading(bool menThere, double waited, double inAll, bool ready, bool roomGone, bool endedByMe)
        {
            if (WaitOver != null) return false;
            WaitOver = Out ? "the agent is out of this battle"
                : Decided ? "the battle is decided"
                : ready ? "the plan is there"
                : endedByMe ? "I ended the wait"
                : roomGone ? "the agent's program is gone"
                : !(inAll < _most) ? "it has waited long enough in all"
                : !menThere ? (waited < _forMen ? null : "the armies didn't come onto the field")
                : waited < _longest ? null : "the longest wait is over";
            return WaitOver == null;
        }
    }
}
