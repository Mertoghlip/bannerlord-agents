using System.Collections.Generic;
using System.Linq;

namespace BannerlordAgents.Battle
{
    /// <summary>
    /// Two files tell that a battle room has stopped and what its last call brought, and they can't be read in one moment. So from the first sign of a stop the answers are kept back until
    /// both are there, and are handed on together (contract battle-stops, section 2). Without a sign of a stop every answer goes on at once. No game types.
    /// </summary>
    internal sealed class BattleStopHold
    {
        /// <summary>So long at most (s). A room answers or refuses what is open within half a second.</summary>
        internal const double Most = 2.5;
        private static readonly List<BattleReply> None = new List<BattleReply>();
        private readonly List<BattleReply> _held = new List<BattleReply>();
        private double _since = -1;
        private bool _done;

        /// <summary>
        /// One turn of the channel. there: the stop's file lies there; read: what it says, null when it can't be read now; open: questions still without an answer; t: seconds.
        /// Gives the answers to hand on now. stop, once: it has stopped, and with it come the answers that lay there until then.
        /// </summary>
        internal List<BattleReply> Turn(List<BattleReply> came, bool there, BattleStop read, bool open, double t, out BattleStop stop, out List<BattleReply> with)
        {
            stop = null;
            with = null;
            if (_done) return came;
            _held.AddRange(came);
            BattleReply last = _held.LastOrDefault(r => !r.Ok && r.Last);
            if (!there && last == null) { _since = -1; return Give(); }
            if (_since < 0) _since = t;
            bool over = t - _since >= Most;
            if (read != null && (!open || over)) stop = read;
            else if (over && last != null) stop = BattleStop.Of(last.Why);   // its own file never came or can't be read: the answer says why as well
            if (stop != null) { _done = true; with = Give(); return None; }
            return over ? Give() : None;   // a file that nobody can read keeps nothing back for longer; it is still looked at
        }

        private List<BattleReply> Give() { var l = new List<BattleReply>(_held); _held.Clear(); return l; }
    }
}
