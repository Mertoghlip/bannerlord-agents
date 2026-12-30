using System;
using System.Collections.Generic;
using System.Linq;

namespace BannerlordAgents
{
    /// <summary>
    /// When a task looks at its front: danger at once, all else together, and never more answers in an hour than I allow (lieutenant.task-when, task-used-up, task-no-answer; unit
    /// front-wakes). It reads no clock of its own: hours are the game's, real is the clock on the wall. One look at a time: while one is out, whatever comes waits for its answer. On the
    /// game's thread.
    /// </summary>
    internal sealed class FrontClock
    {
        /// <summary>The settings lieutenant.task-answers-an-hour (5 to 200) and lieutenant.task-kept-for-danger (0 to 100).</summary>
        internal static int AnswersAnHour = 30, KeptForDanger = 10;
        /// <summary>The settings lieutenant.task-gathers-news (1 to 48) and lieutenant.task-quiet (6 to 240), in hours of the game.</summary>
        internal static double GathersHours = 6, QuietHours = 24;
        /// <summary>The setting lieutenant.task-waits (20 to 600), in seconds of real time.</summary>
        internal static double WaitsSeconds = 180;

        /// <summary>Why it looks (Due), in the words front\chat.json uses.</summary>
        internal const string ForDanger = "danger", ForNews = "news", ForQuiet = "quiet", Again = "again";

        // all news no answer has come to, as it came; of it: what stands in the look that is out, what a look that failed twice had (it goes with the next one and wakes nothing), and what Take gave last
        private readonly List<FrontNews> _all = new List<FrontNews>(), _look = new List<FrontNews>(), _left = new List<FrontNews>();
        private List<FrontNews> _given;
        // when each answer of the last hour was asked for
        private readonly List<DateTime> _asked = new List<DateTime>();
        private double _lastLook = double.NaN, _began = double.NaN, _now;
        private bool _out, _again, _quiet;
        private int _tries;
        private DateTime _outSince = DateTime.MinValue, _toldAt = DateTime.MinValue;
        private bool _told, _gaveUp;

        /// <summary>The danger that came last, by a number that is new for each (FrontPace).</summary>
        public int Danger { get; private set; }
        // counted on from one task to the next: the game's speed remembers the danger I sped it up for (FrontPace)
        private static int _dangers;

        // ---------- the real clock ----------

        private DateTime _real = DateTime.MinValue;

        /// <summary>
        /// The real time as it is given. When it has gone back by more than a minute (the laptop's clock set anew, another time zone), what was counted by it is counted anew: else the answers of the
        /// hour, and the wait for one, would sleep until that time comes round again.
        /// </summary>
        private void Now(DateTime real)
        {
            if (_real - real > TimeSpan.FromMinutes(1))
            {
                _asked.Clear();
                _told = false;
                if (_out) _outSince = real;
            }
            _real = real;
        }

        public void Add(FrontNews n)
        {
            if (n == null) return;
            if (n.Danger) Danger = ++_dangers;
            _all.Add(n);
        }

        /// <summary>Why it looks now: "danger", "news", "quiet", or "again" for a look nobody answered; null when it doesn't.</summary>
        public string Due(double hours, DateTime real)
        {
            Now(real);
            _now = hours;
            if (double.IsNaN(_began) || hours < _began) _began = hours;
            if (hours < _lastLook) _lastLook = hours;   // an earlier save was loaded
            if (_out) return null;
            List<FrontNews> fresh = _all.Where(n => !_left.Contains(n)).ToList();
            bool danger = fresh.Any(n => n.Danger);
            int left = Left(real);
            if (left <= (danger ? 0 : KeptForDanger)) return null;
            _quiet = false;
            if (_again) return Again;
            if (danger) return ForDanger;
            if (fresh.Count > 0) return double.IsNaN(_lastLook) || hours - _lastLook >= GathersHours - 1e-6 ? ForNews : null;
            _quiet = hours - (double.IsNaN(_lastLook) ? _began : _lastLook) >= QuietHours - 1e-6;
            return _quiet ? ForQuiet : null;
        }

        /// <summary>
        /// The news of this look, the danger first, the rest as it came. A look after a quiet time has one line that says so. A message that goes out while another waits for its answer takes that
        /// one's place in chat.json, so it brings its news too: all that no answer has come to yet.
        /// </summary>
        public List<FrontNews> Take()
        {
            if (_all.Count == 0 && _quiet && !_out)
                _all.Add(new FrontNews { Hours = _now, Kind = ForQuiet, Text = "Nothing new has come for " + QuietHours + " hours. This is a look by itself." });
            _given = _all.ToList();
            return Sorted(_given);
        }

        private static List<FrontNews> Sorted(IEnumerable<FrontNews> news) => news.OrderBy(n => n.Danger ? 0 : 1).ToList();

        /// <summary>The news no look has taken yet, that of a look given up included: for what a save keeps, and for what has changed since a message was written (FrontTalk).</summary>
        public IEnumerable<FrontNews> Waiting => _all.Where(n => !_look.Contains(n));

        /// <summary>A look is out: from now on it waits for its answer, which counts among those of the hour whether it comes or not.</summary>
        public void Looked(double hours, DateTime real)
        {
            Now(real);
            _look.Clear();
            _look.AddRange(_given ?? _all);
            _given = null;
            _asked.Add(real);
            _lastLook = _began = hours;
            _outSince = real;
            _tries = _again ? 2 : 1;
            _out = true;
            _again = _quiet = false;
        }

        /// <summary>Its answer is there.</summary>
        public void Answered()
        {
            _all.RemoveAll(_look.Contains);
            _left.RemoveAll(_look.Contains);
            _look.Clear();
            _given = null;
            _out = _again = false;
            _tries = 0;
        }

        /// <summary>
        /// This news has been answered, whichever look it stood in: by a late answer to an older message, or to one that was asked twice and given up. It is told no more, and the look that is out goes on
        /// waiting for its own answer.
        /// </summary>
        public void Settled(IEnumerable<FrontNews> had)
        {
            var told = new HashSet<FrontNews>(had);
            _all.RemoveAll(told.Contains);
            _look.RemoveAll(told.Contains);
            _left.RemoveAll(told.Contains);
        }

        /// <summary>
        /// No answer came in time, or none that can be read. The first time it asks once more, with the same news and what came since. The second time it gives up: that news waits for the next
        /// that comes. Who asked calls it, when the answer says that there is none and when it is Overdue.
        /// </summary>
        public void Failed(DateTime real)
        {
            if (!_out) return;
            _again = _tries < 2;
            _gaveUp = !_again;
            if (!_again) _left.AddRange(_look.Where(n => !_left.Contains(n)));
            _look.Clear();
            _given = null;
            _out = false;
            _tries = 0;
        }

        /// <summary>The answer to the look that is out has taken longer than a task waits for one (lieutenant.task-waits).</summary>
        public bool Overdue(DateTime real)
        {
            Now(real);
            return _out && (real - _outSince).TotalSeconds >= WaitsSeconds;
        }

        /// <summary>A look was asked twice and no answer came: true once for each, for the one line that tells me.</summary>
        public bool GaveUp()
        {
            bool up = _gaveUp;
            _gaveUp = false;
            return up;
        }

        /// <summary>How many answers are left in the hour that ends now.</summary>
        public int Left(DateTime real)
        {
            Now(real);
            _asked.RemoveAll(t => real - t >= TimeSpan.FromHours(1));
            return Math.Max(0, AnswersAnHour - _asked.Count);
        }

        /// <summary>None is left, those kept for danger included: true once for each time they run out, so that I am told once and not again for every single one that comes back.</summary>
        public bool UsedUp(DateTime real)
        {
            int left = Left(real);
            if (_told && (left > KeptForDanger || real - _toldAt >= TimeSpan.FromHours(1))) _told = false;
            if (left > 0 || _told) return false;
            _told = true;
            _toldAt = real;
            return true;
        }

        /// <summary>A danger waits for its answer now, or for its look (FrontPace): not one whose look was given up, nor one for which no answer is left.</summary>
        public bool DangerWaits(DateTime real)
            => (_out && _look.Any(n => n.Danger)) || (_all.Any(n => n.Danger && !_look.Contains(n) && !_left.Contains(n)) && Left(real) > 0);
    }
}
