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
    internal sealed class BattleTrial
    {
        private sealed class Step
        {
            public double At, CheckAt;
            public string What, Answer;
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

        internal BattleTrial(BattleField field, BattleHands hands) { _field = field; _hands = hands; }

        private Formation Foot => _field.By(_foot);
        private Formation Wing => _field.By("left wing");

        /// <summary>The places: its largest formation 25 m further back than the game had put it, 80 m wide. placing: men can still be set down.</summary>
        internal BattleAnswer Plan(BattleMoment m, bool placing)
        {
            BattleFormation big = m.Own.OrderByDescending(f => f.Men).FirstOrDefault();
            if (big == null) return new BattleAnswer();
            _foot = big.Name;
            _placed = placing;
            _was = Foot.CurrentPosition;
            double[] at = _field.FromMap(_was);
            string f0 = Newtonsoft.Json.JsonConvert.ToString(_foot);
            int third = Math.Max(1, big.Men / 3);
            Say("the enemy's " + _foot + ", " + big.Men + " men, gets a fixed list of eight orders. After each a line says whether the men did it.");
            Add(6, "stand in a shield wall", "{\"orders\":[{\"formation\":" + f0 + ",\"do\":\"stop\",\"shape\":\"shield wall\"}]}", 14,
                () => Seen(Foot.ArrangementOrder.OrderEnum == ArrangementOrder.ArrangementOrderEnum.ShieldWall && Astray(Foot) < 4 && Apart(Foot) < Closed, "a shield wall " + M(Foot.Width) + " wide and " + M(Foot.Depth) + " deep, " + Apart(Foot).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " m between two men, the men " + M(Astray(Foot)) + " from their places on average"));
            Add(16, "march 30 m ahead, in a line", "{\"orders\":[{\"formation\":" + f0 + ",\"do\":\"go\",\"at\":{\"ahead of\":" + f0 + ",\"by\":30},\"shape\":\"line\"}]}", 38,
                () => Seen(Moved() > 0.7f * (30 + _depth), "it went " + M(Moved()) + ", " + M(30 + _depth) + " were ordered (30 and its own depth)"));
            Add(40, "split " + third + " men off, 40 m to the left", "{\"men\":[{\"from\":" + f0 + ",\"to\":\"left wing\",\"men\":" + third + "}],\"orders\":[{\"formation\":\"left wing\",\"do\":\"go\",\"at\":{\"left of\":" + f0 + ",\"by\":40}}]}", 76,
                () => Wing == null ? Seen(false, "there is no left wing") : Seen(Gap() > 25 && Gap() < 60, "left wing has " + Wing.CountOfUnits + " men, with " + M(Gap()) + " of open ground between the two"));
            Add(78, "advance", "{\"orders\":[{\"formation\":" + f0 + ",\"do\":\"advance\"}]}", 90, () => Seen(Moved() > 8, "it went " + M(Moved()) + (Foot.CachedClosestEnemyFormation == null ? "" : "; " + M((float)Math.Sqrt(Foot.CachedClosestEnemyFormationDistanceSquared)) + " to your nearest")));
            Add(92, "take the left wing back in", "{\"men\":[{\"from\":\"left wing\",\"to\":" + f0 + "}]}", 98, () => Seen(Wing == null || Wing.CountOfUnits == 0, _foot + " has " + Foot.CountOfUnits + " men, " + (Wing == null ? "left wing is gone" : "left wing still has " + Wing.CountOfUnits)));
            Add(100, "charge", "{\"orders\":[{\"formation\":" + f0 + ",\"do\":\"charge\"}]}", 110, () => Seen(Moved() > 10 || (Foot.CachedClosestEnemyFormation != null && Foot.CachedClosestEnemyFormationDistanceSquared < 900), "it went " + M(Moved())));
            Add(125, null, null, 132, Back);
            string place = placing ? "\"place\":[{\"formation\":" + f0 + ",\"at\":[" + BattleText.N(at[0] - 25) + "," + BattleText.N(at[1]) + "],\"face\":\"ahead\",\"width\":80}]," : "";
            return BattleAnswers.Read("{" + place + "\"orders\":[{\"formation\":" + f0 + ",\"do\":\"stop\"}]}");
        }

        private void Add(double at, string what, string answer, double check, Func<KeyValuePair<bool, string>> how) => _steps.Add(new Step { At = at, What = what, Answer = answer, CheckAt = check, Check = how });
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
                if (Foot == null) { Say("nobody is left to order about; the list ends"); End(); return; }
                if (_placed) Tell("set down 25 m further back", Seen(Moved() > 15 && Moved() < 45, "it stands " + M(Moved()) + " from where the game had put it"));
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
                    if (s.Answer == null)
                    {
                        Say("the army goes back to the game's AI now");
                        _back = _hands.Release()?.Message;
                    }
                    else
                    {
                        Say("order: " + s.What);
                        _hands.Take(BattleAnswers.Read(s.Answer), () => _field.Moment(false, true, null), null);
                    }
                }
                if (s.Given && !s.Checked && now >= s.CheckAt)
                {
                    s.Checked = true;
                    if (Foot == null && s.Answer != null) Say(s.What + ": can't be told, " + _foot + " is gone");
                    else Tell(s.What ?? "the way back", s.Check());
                    if (s.Answer == null) End();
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
