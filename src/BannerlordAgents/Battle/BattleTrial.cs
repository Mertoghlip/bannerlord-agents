using System;
using System.Collections.Generic;
using System.Linq;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace BannerlordAgents.Battle
{
    /// <summary>
    /// battle_trial = on: no agent and no battle room, but a fixed list of orders by the battle's clock. After each a line on the screen says whether the men did it: "as ordered", or
    /// "NOT as ordered" with what was seen instead. For the first fight with a new build: it shows whether placing, orders, moving men and the way back work in the running game,
    /// before an agent leans on them.
    /// </summary>
    internal sealed partial class BattleTrial
    {
        private sealed class Step
        {
            public double At, CheckAt;
            public string What, Answer;
            /// <summary>An order that is made up only when its turn comes, because its place isn't known earlier. Null: it can't be given here, _leftOut says why.</summary>
            public Func<string> Late;
            /// <summary>What was seen, and whether it is what was ordered.</summary>
            public Func<KeyValuePair<bool, string>> Check;
            public bool Given, Checked;
        }

        private readonly BattleField _field;
        private readonly BattleHands _hands;
        private readonly List<Step> _steps = new List<Step>();
        private string _foot;
        private double _from = -1;
        private int _good, _bad;
        private bool _placed, _over;
        private Vec2 _was;
        private float _depth;

        private readonly BattleSpotScene _spots;
        private readonly BattleGround _ground;

        private readonly BattleSiege _castle;
        private string _leftOut;
        /// <summary>What was asked of the men before the fight, and whether they stand as it was asked.</summary>
        private string _placedAs = "set down 25 m further back";
        private Func<KeyValuePair<bool, string>> _placedWell;

        internal BattleTrial(BattleField field, BattleHands hands, BattleSpotScene spots, BattleGround ground, BattleSiege castle) { _field = field; _hands = hands; _spots = spots; _ground = ground; _castle = castle; }

        private Formation Foot => _field.By(_foot);
        private Formation Wing => _field.By("left wing");

        /// <summary>The places: its largest formation 25 m further back than the game had put it, 80 m wide. placing: men can still be set down.</summary>
        internal BattleAnswer Plan(BattleMoment m, bool placing)
        {
            _placed = placing;
            if (_castle != null) return PlanSiege(m, placing);
            BattleFormation big = m.Own.OrderByDescending(f => f.Men).FirstOrDefault();
            if (big == null) return new BattleAnswer();
            _foot = _bow = big.Name;
            _was = Foot.CurrentPosition;
            double[] at = _field.FromMap(_was);
            string f0 = Newtonsoft.Json.JsonConvert.ToString(_foot);
            int third = Math.Max(1, big.Men / 3);
            Say("the enemy's " + _foot + ", " + big.Men + " men, gets a fixed list of ten orders. After each a line says whether the men did it.");
            Add(6, "stand in a shield wall", "{\"orders\":[{\"formation\":" + f0 + ",\"do\":\"stop\",\"shape\":\"shield wall\"}]}", 14,
                () => Seen(Foot.ArrangementOrder.OrderEnum == ArrangementOrder.ArrangementOrderEnum.ShieldWall && Astray(Foot) < 4 && Apart(Foot) < Closed, "a shield wall " + M(Foot.Width) + " wide and " + M(Foot.Depth) + " deep, " + Apart(Foot).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " m between two men, the men " + M(Astray(Foot)) + " from their places on average"));
            Add(16, "march 30 m ahead, in a line", "{\"orders\":[{\"formation\":" + f0 + ",\"do\":\"go\",\"at\":{\"ahead of\":" + f0 + ",\"by\":30},\"shape\":\"line\"}]}", 38,
                () => Seen(Moved() > 0.7f * (30 + _depth), "it went " + M(Moved()) + ", " + M(30 + _depth) + " were ordered (30 and its own depth)"));
            Add(40, "split " + third + " men off, 40 m to the left", "{\"men\":[{\"from\":" + f0 + ",\"to\":\"left wing\",\"men\":" + third + "}],\"orders\":[{\"formation\":\"left wing\",\"do\":\"go\",\"at\":{\"left of\":" + f0 + ",\"by\":40}}]}", 76,
                () => Wing == null ? Seen(false, "there is no left wing") : Seen(Gap() > 25 && Gap() < 60, "left wing has " + Wing.CountOfUnits + " men, with " + M(Gap()) + " of open ground between the two"));
            Add(123, "advance", "{\"orders\":[{\"formation\":" + f0 + ",\"do\":\"advance\"}]}", 135, () => Seen(Moved() > 8, "it went " + M(Moved()) + (Foot.CachedClosestEnemyFormation == null ? "" : "; " + M((float)Math.Sqrt(Foot.CachedClosestEnemyFormationDistanceSquared)) + " to your nearest")));
            Add(78, "take the left wing back in", "{\"men\":[{\"from\":\"left wing\",\"to\":" + f0 + "}]}", 84, () => Seen(Wing == null || Wing.CountOfUnits == 0, _foot + " has " + Foot.CountOfUnits + " men, " + (Wing == null ? "left wing is gone" : "left wing still has " + Wing.CountOfUnits)));
            Add(86, Asking, (string)null, 90, Spotted);
            Add(91, "go to the best of these spots", "{\"orders\":[{\"formation\":" + f0 + ",\"do\":\"go\",\"at\":\"" + Best + "\"}]}", 121,
                () => _best == null ? Seen(false, "no spot was found") : Seen(ToBest() < 10, "it stands " + M(ToBest()) + " from the spot"));
            Add(137, "charge", "{\"orders\":[{\"formation\":" + f0 + ",\"do\":\"charge\"}]}", 147, () => Seen(Moved() > 10 || (Foot.CachedClosestEnemyFormation != null && Foot.CachedClosestEnemyFormationDistanceSquared < 900), "it went " + M(Moved())));
            Add(160, null, (string)null, 167, Back);
            _steps.Sort((a, b) => a.At.CompareTo(b.At));
            string place = placing ? "\"place\":[{\"formation\":" + f0 + ",\"at\":[" + BattleText.N(at[0] - 25) + "," + BattleText.N(at[1]) + "],\"face\":\"ahead\",\"width\":80}]," : "";
            return BattleAnswers.Read("{" + place + "\"orders\":[{\"formation\":" + f0 + ",\"do\":\"stop\"}]}");
        }

        // ---------------------------------------------------------------- the question for spots, once by itself

        private const string Asking = "look for spots with real sight lines", Best = "spot 1";
        private SpotCheck _check;
        private SpotQuestion _question;
        private SpotRow _best;
        private readonly System.Diagnostics.Stopwatch _sw = new System.Diagnostics.Stopwatch();
        private double _ms, _most;
        private int _frames, _lines, _looked, _can;
        private string _trouble;

        /// <summary>The formation that goes to a spot: in the field the same as the others' orders are for, in a siege its archers.</summary>
        private string _bow;
        private Formation Bow => _field.By(_bow);

        private float ToBest() => _best == null || Bow == null ? 999 : Bow.CurrentPosition.Distance(new Vec2((float)_best.At[0], (float)_best.At[1]));

        /// <summary>
        /// Without a battle room nobody finds places in the map's files, so the trial takes 24 of its own: three rings round where the formation stands, 20, 40 and 60 m away. From each
        /// the nearest formation of mine is looked at, as the agent's question would do it.
        /// </summary>
        private void Ask()
        {
            BattleMoment m = _field.Moment(false, true, null);
            BattleFormation me = m.OwnBy(_bow), near = me?.Middle == null ? null : m.Theirs.Where(f => f.Middle != null).OrderBy(f => Far(f.Middle, me.Middle)).FirstOrDefault();
            if (near == null) { _trouble = "none of your formations is there to be looked at"; return; }
            double wide = Math.Min(40, me.Width ?? 20);
            _question = new SpotQuestion { For = _bow, See = { new SpotAim { Name = near.Name } } };
            for (int ring = 1; ring <= 3; ring++)
                for (int i = 0; i < 8; i++)
                {
                    double turn = i * Math.PI / 4, x = me.Middle[0] + 20 * ring * Math.Cos(turn), y = me.Middle[1] + 20 * ring * Math.Sin(turn), dx = near.Middle[0] - x, dy = near.Middle[1] - y, l = Math.Max(1, Math.Sqrt(dx * dx + dy * dy));
                    if (On(x, y) == null) continue;
                    _question.Try.Add(new SpotTry { At = On(x, y), Face = new[] { dx / l, dy / l }, Width = wide, Stands = new[] { -0.4, 0, 0.4 }.Select(s => On(x + dy / l * s * wide, y - dx / l * s * wide)).Where(p => p != null).ToList() });
                }
            _check = new SpotCheck(_question, _spots, _spots.Eyes(_bow), _spots.NextName);
        }

        private double[] On(double x, double y) => _spots.OnGround(x, y);
        private static double Far(double[] a, double[] b) => (a[0] - b[0]) * (a[0] - b[0]) + (a[1] - b[1]) * (a[1] - b[1]);

        /// <summary>Every frame while a question is open: its share of the frame, as for the agent.</summary>
        internal void Frame(float dt)
        {
            if (_castle != null && !_named && _castle.Found()) { _named = true; _ground.Things = _castle.Things(); }
            if (_check == null) return;
            try
            {
                _sw.Restart();
                bool done = _check.Step(() => _sw.Elapsed.TotalMilliseconds < BattleAsker.Share(dt));
                double ms = _sw.Elapsed.TotalMilliseconds;
                _ms += ms; _most = Math.Max(_most, ms); _frames++;
                if (!done) return;
                _lines += _check.Lines;
                SpotCheck was = _check;
                _check = null;
                if (was.Why != null) { _trouble = was.Why; return; }
                if (_question.Keep) { _best = was.Rows[0].No == null ? was.Rows[0] : null; if (_best != null) _spots.Keep(_best, _ground); else _trouble = was.Rows[0].No; return; }
                _looked = was.Rows.Count;
                List<int> can = Enumerable.Range(0, was.Rows.Count).Where(i => was.Rows[i].No == null).ToList();
                _can = can.Count;
                if (_can == 0) { _trouble = "none of the places can be used: " + was.Rows[0].No; return; }
                int best = can.OrderByDescending(i => was.Rows[i].See[0].Free).First();
                _question = new SpotQuestion { For = _bow, See = _question.See, Try = { _question.Try[best] }, Keep = true };
                _check = new SpotCheck(_question, _spots, _spots.Eyes(_bow), _spots.NextName);
            }
            catch (Exception e) { _check = null; _trouble = e.Message; Diag.Swallowed("the battle agent's trial: the question for spots", e); }
        }

        private KeyValuePair<bool, string> Spotted()
        {
            if (_check != null) { _check = null; return Seen(false, "it wasn't done after four seconds: " + _frames + " pictures, " + Ms(_ms)); }
            if (_best == null) return Seen(false, _trouble ?? "nothing came of it");
            SpotSeen s = _best.See[0];
            Log.Line("the battle agent's trial: the spot in front of it: " + string.Join(" ", _best.Front.Select(p => "[" + string.Join(", ", p.Select(v => v.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture))) + "]")));
            // how long it took is only told: the first use of new code alone can take some milliseconds, and says nothing of the later ones
            return Seen(true, _can + " of " + _looked + " places can be used; " + _lines + " sight lines took " + Ms(_ms) + " in " + _frames + " pictures, at most " + Ms(_most) + " in one; from the best " + s.Free + " of " + s.Lines + " lines are free, "
                + M((float)s.Near) + " to " + M((float)s.Far) + " away, " + s.Above.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " m higher, the way there " + (_best.Way.HasValue ? M((float)_best.Way.Value) : "not known") + "; " + _spots.TakeWays());
        }

        private static string Ms(double ms) => ms.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " ms";

        private void Add(double at, string what, string answer, double check, Func<KeyValuePair<bool, string>> how) => _steps.Add(new Step { At = at, What = what, Answer = answer, CheckAt = check, Check = how });
        private void Add(double at, string what, Func<string> late, double check, Func<KeyValuePair<bool, string>> how) => _steps.Add(new Step { At = at, What = what, Late = late, CheckAt = check, Check = how });
        private static KeyValuePair<bool, string> Seen(bool good, string what) => new KeyValuePair<bool, string>(good, what);
        private static string M(float metres) => (int)Math.Round(metres) + " m";
        private float Moved() => Foot.CurrentPosition.Distance(_was);
        /// <summary>The room between two men side by side, as they really stand. A line that never closed up has more of it than Closed (m).</summary>
        private static float Apart(Formation f) => f.QuerySystem.EstimatedInterval;
        private const float Closed = 0.4f;
        private static float Astray(Formation f) => f.CachedFormationIntegrityData.DeviationOfPositionsExcludeFarAgents;

        /// <summary>The open ground between the two, edge to edge.</summary>
        private float Gap()
        {
            BattleMoment m = _field.Moment(false, true, null);
            BattleFormation a = m.OwnBy(_foot), b = m.OwnBy("left wing");
            return a?.At == null || b?.At == null ? -1 : (float)BattlePlaces.Gap(a, b);
        }

        private string _back;
        private KeyValuePair<bool, string> Back()
        {
            var on = new List<string>();
            bool all = _back == null;
            for (int s = 0; s < 8; s++)
            {
                Formation f = _field.Of(s);
                if (f.CountOfUnits == 0) continue;
                if (!f.IsAIControlled) all = false;
                on.Add(_field.Names.Own(s, BattleField.Kind(f)) + " " + (f.IsAIControlled ? (f.AI.ActiveBehavior?.GetType().Name ?? "nothing").Replace("Behavior", "") : "still without it"));
            }
            return Seen(all, "the game's AI leads again: " + string.Join(", ", on) + (_back == null ? "" : "; an error on the way: " + _back));
        }

        internal void Look(double t)
        {
            if (_over) return;
            if (_from < 0)
            {
                _from = t;
                if (Foot == null) { Say("nobody is left to order about; the list ends, and the army goes back to the game's AI"); _hands.Release(); End(); return; }
                if (_placed) Tell(_placedAs, _placedWell != null ? _placedWell() : Seen(Moved() > 15 && Moved() < 45, "it stands " + M(Moved()) + " from where the game had put it"));
                else Say("you placed no men, so nobody was set down; that step falls away");
            }
            foreach (string l in _hands.TakeTold().Concat(_hands.TakeThings())) Log.Line("the battle agent's trial: " + l);
            double now = t - _from;
            foreach (Step s in _steps)
            {
                if (!s.Given && now >= s.At)
                {
                    s.Given = true;
                    if (Foot != null) { _was = Foot.CurrentPosition; _depth = Foot.Depth; }
                    if (s.What == Asking) { Say(Asking); if (_castle != null && !_castle.Storms) AskCastle(); else Ask(); }
                    else if (s.Late != null)
                    {
                        _leftOut = null;
                        s.Answer = s.Late();
                        if (s.Answer == null) { s.Checked = true; Say(s.What + ": left out, " + (_leftOut ?? "it can't be done here")); }
                        else { Say("order: " + s.What); _hands.Take(BattleAnswers.Read(s.Answer), () => _field.Moment(false, true, null), _ground); }
                    }
                    else if (s.Answer == null)
                    {
                        Say("the army goes back to the game's AI now");
                        _back = _hands.Release()?.Message;
                    }
                    else
                    {
                        Say("order: " + s.What);
                        _hands.Take(BattleAnswers.Read(s.Answer), () => _field.Moment(false, true, null), _ground);
                    }
                }
                if (s.Given && !s.Checked && now >= s.CheckAt)
                {
                    s.Checked = true;
                    if (Foot == null && s.What != null) Say(s.What + ": can't be told, " + _foot + " is gone");
                    else Tell(s.What ?? "the way back", s.Check());
                    if (s.What == null) End();
                }
            }
        }

        /// <summary>The battle is decided before the list was through.</summary>
        internal void Decided()
        {
            if (_over || _from < 0) return;
            int left = _steps.Count(s => !s.Checked);
            Say("the battle was decided before the list was through; " + left + " of its steps are missing, the way back among them" + (_steps.Last().Given ? "" : ". The army is handed back now"));
            End();
        }

        private void End()
        {
            _over = true;
            Say("the list is over: " + _good + " as ordered, " + _bad + " not");
        }

        private void Tell(string what, KeyValuePair<bool, string> seen)
        {
            if (seen.Key) _good++; else _bad++;
            string line = what + ": " + (seen.Key ? "as ordered" : "NOT as ordered") + " (" + seen.Value + ")";
            Log.Line("the battle agent's trial: " + line);
            Ui.Say("Trial: " + line, seen.Key ? Colors.Green : Colors.Red);
        }

        private static void Say(string text)
        {
            Log.Line("the battle agent's trial: " + text);
            Ui.Say("Trial: " + text, Colors.Yellow);
        }
    }
}
