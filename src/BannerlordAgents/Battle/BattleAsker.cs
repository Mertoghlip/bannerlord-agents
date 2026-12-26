using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;

namespace BannerlordAgents.Battle
{
    /// <summary>
    /// Answers what an agent asks while it writes: the field as it is now, one of its formations man by man, or what can be seen from some spots (contracts battle-talk, battle-spots).
    /// For whichever side: what may be seen is the field's business. Used only from OnMissionTick.
    /// </summary>
    internal sealed class BattleAsker
    {
        /// <summary>The share of a frame that sight lines may take while the battle is seen, and under the loading picture (ms).</summary>
        internal const double SightMs = 1.0, SightMsLoading = 5.0;
        /// <summary>Where the game runs slower than 40 pictures a second a millisecond in each would take too long: then a twenty-fifth of the picture's time, up to what the loading allows.</summary>
        internal static double Share(float dt) => Math.Min(SightMsLoading, Math.Max(SightMs, 40.0 * dt));

        /// <summary>Everyone with a question under way. That share is for all of them together, so two at once get half each.</summary>
        private static readonly HashSet<BattleAsker> _busy = new HashSet<BattleAsker>();
        /// <summary>Another battle: whoever was in the middle of a question then asks no more.</summary>
        internal static void Forget() => _busy.Clear();

        private readonly BattleChannel _channel;
        private readonly BattleField _field;
        private readonly BattleSpotScene _spots;
        private readonly BattleGround _ground;
        private readonly BattleSiege _castle;
        private readonly string _who;
        private readonly Stopwatch _time = new Stopwatch();
        private SpotQuestion _question;
        private SpotCheck _check;
        private BattleSpotsTold _told;
        private DateTime _at;
        /// <summary>A question for a line that isn't answered yet.</summary>
        private BattleAsk _line;
        private bool _lineChecked;

        /// <summary>The field as the one who asks may see it now, with arrows, shields and morale.</summary>
        internal Func<BattleMoment> Moment;
        /// <summary>The battle can be seen, so the sight lines must not make it stutter.</summary>
        internal Func<bool> Seen = () => true;
        /// <summary>A question has come.</summary>
        internal Action Asked = () => { };
        /// <summary>Some places were looked at, with what was found: for my marks.</summary>
        internal Action<SpotQuestion, List<SpotRow>> Looked = (q, r) => { };
        /// <summary>The places along a line, worked out without moving anybody; null: not ready yet, asked again with the next frame. None: lines can't be looked at.</summary>
        internal Func<BattleOrder, BattleLineTold> Line;
        /// <summary>A line was looked at: my marks give it its name.</summary>
        internal Action<BattleOrder, BattleLineTold> Lined = (o, t) => { };
        /// <summary>A question for spots was answered: what it cost, in words.</summary>
        internal Action<string> Record = s => { };

        internal BattleAsker(BattleSeat seat, BattleChannel channel, BattleField field, BattleSpotScene spots, BattleGround ground, BattleSiege castle)
        {
            _who = seat.Who;
            _channel = channel; _field = field; _spots = spots; _ground = ground; _castle = castle;
        }

        /// <summary>The battle room waits six seconds at most for an answer.</summary>
        private static bool Late(DateTime at) => (DateTime.UtcNow - at).TotalSeconds > 6;

        /// <summary>One frame: the open question goes on, or the next one is taken up. dt: by the clock on the wall.</summary>
        internal void Frame(float dt)
        {
            if (_check != null)
            {
                if (!Late(_at)) { Check(dt); return; }
                Drop();   // the game stood still meanwhile, and nobody waits for it any more
                _told = null;
            }
            if (_line != null) { if (!Late(_line.At)) { Along(); return; } _line = null; }
            BattleAsk a;
            do if (!_channel.Take(out a)) return; while (Late(a.At));
            Asked();
            if (a.What == "line") { _line = a; _lineChecked = false; Along(); return; }
            if (a.Spots != null)
            {
                try { Question(a); }
                catch (Exception e) { Drop(); Trouble(e); Told(); }
                return;
            }
            BattleMoment m = Moment();
            _channel.Send(a, m, a.What == "formation" ? _field.ManByMan(_field.By(a.Name)) : null);
        }

        /// <summary>The question for a line: how many would have a place there (contract battle-lines, section 4).</summary>
        private void Along()
        {
            BattleAsk a = _line;
            BattleLineTold t;
            try
            {
                string no = _lineChecked ? null : a.LineFault ?? (Line == null ? "lines can't be looked at in this battle" : BattleCheck.Order(a.Line, Moment(), _ground));
                _lineChecked = true;
                t = no != null ? new BattleLineTold { Why = no } : Line(a.Line);
                if (t == null) return;
                t.Formation = t.Formation ?? a.Line?.Formation;
                if (t.Why == null) Lined(a.Line, t);
            }
            catch (Exception e)
            {
                Diag.Swallowed(_who + ": a question for a line", e);
                t = new BattleLineTold { Why = "the game could not look at it (" + e.Message + ")" };
            }
            _line = null;
            t.Id = a.Id;
            _channel.Send(t);
            string line = "a question for a line: " + (t.Why ?? BattleLines.Words(t.Formation, BattleLines.Along(a.Line.Along, t.Length), t));
            Log.Line(_who + ": " + line);
            Record(line);
        }

        private void Drop() { _check = null; _busy.Remove(this); }

        private void Trouble(Exception e)
        {
            Diag.Swallowed(_who + ": a question for spots", e);
            _told.Spots = null;
            _told.Why = "the game could not look at it (" + e.Message + ")";
        }

        /// <summary>The formations are told as they are now; the places named with the question are looked at in the next frames (Check).</summary>
        private void Question(BattleAsk a)
        {
            _spots.TakeWays();   // what a dropped question had counted
            _told = new BattleSpotsTold { Id = a.Id };
            _at = a.At;
            _told.Moment = Moment();
            double eye = 0;
            if (a.Spots.For != null)
            {
                _told.For = _spots.Whom(a.Spots.For);
                if (_told.For == null) { _told.Why = "there is no formation called \"" + a.Spots.For + "\" with men in it"; Told(); return; }
                eye = _told.For.Eye;
            }
            else if (a.Spots.From != null) _told.From = _spots.Whom(a.Spots.From);
            _question = a.Spots;
            _check = new SpotCheck(a.Spots, _spots, eye, _spots.NextName);
            _busy.Add(this);
        }

        /// <summary>A frame's share of the open question. An error in it is the question's alone.</summary>
        private void Check(float dt)
        {
            try
            {
                _busy.RemoveWhere(b => Late(b._at));   // one whose agent was sent away in the middle of a question doesn't count for ever
                double most = (Seen() ? Share(dt) : SightMsLoading) / Math.Max(1, _busy.Count);
                _time.Restart();
                bool done = _check.Step(() => _time.Elapsed.TotalMilliseconds < most);
                _told.Ms += _time.Elapsed.TotalMilliseconds;
                _told.Frames++;
                if (!done) return;
                foreach (SpotRow r in _check.Rows) { if (_castle != null && r.No == null && r.At != null) r.Inside = _castle.InsideCastle(_spots.Of(r.At)); _spots.Keep(r, _ground); }
                _told.Spots = _check.Rows; _told.Reach = _check.Reach; _told.Lines = _check.Lines; _told.Why = _check.Why;
                Looked(_question, _check.Rows);
            }
            catch (Exception e) { Trouble(e); }
            Drop();
            Told();
        }

        private void Told()
        {
            BattleSpotsTold t = _told;
            _told = null;
            t.Ms = Math.Round(t.Ms, 2);
            _channel.Send(t);
            if (t.Spots == null || t.Spots.Count == 0) return;
            string line = t.Spots.Count + " places looked at with " + t.Lines + " sight lines, " + t.Ms.ToString(CultureInfo.InvariantCulture) + " ms in " + t.Frames + " frames; " + _spots.TakeWays();
            Log.Line(_who + ": a question for spots: " + line);
            Record(line);
        }
    }
}
