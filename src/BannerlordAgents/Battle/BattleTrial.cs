using System;
using System.Collections.Generic;
using System.Linq;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace BannerlordAgents.Battle
{
    /// <summary>
    /// battle_trial = on: no agent and no battle room, but a fixed list of orders by the battle's clock, and a line in the log for each one that says whether the men did it. For
    /// the first fight with a new build: it shows whether placing, orders, moving men and the way back work in the running game, before an agent leans on them.
    /// </summary>
    internal sealed class BattleTrial
    {
        private sealed class Step { public double At; public string Answer, What; public Func<string> Check; public double CheckAt; public bool Given, Checked; }

        private readonly BattleField _field;
        private readonly BattleHands _hands;
        private readonly List<Step> _steps = new List<Step>();
        private string _foot;
        private double _from = -1;
        private Vec2 _was;

        internal BattleTrial(BattleField field, BattleHands hands) { _field = field; _hands = hands; }

        private Formation Foot => _field.By(_foot);

        /// <summary>The places: its largest formation 25 m further ahead, 80 m wide.</summary>
        internal BattleAnswer Plan(BattleMoment m)
        {
            BattleFormation big = m.Own.OrderByDescending(f => f.Men).FirstOrDefault();
            if (big == null) return new BattleAnswer();
            _foot = big.Name;
            string f0 = Newtonsoft.Json.JsonConvert.ToString(_foot);
            _was = Foot.CurrentPosition;
            Say("the plan: " + _foot + " (" + big.Men + " men) is set down 25 m back, 80 m wide");
            Add(5, "a shield wall", "{\"orders\":[{\"formation\":" + f0 + ",\"do\":\"stop\",\"shape\":\"shield wall\"}]}", 12, () => "shape " + Foot.ArrangementOrder.OrderEnum + ", moved " + Moved() + " m");
            Add(14, "a march 30 m ahead in a line", "{\"orders\":[{\"formation\":" + f0 + ",\"do\":\"go\",\"at\":{\"ahead of\":" + f0 + ",\"by\":30},\"shape\":\"line\"}]}", 30, () => "moved " + Moved() + " m, order " + Foot.GetReadonlyMovementOrderReference().OrderEnum);
            Add(32, "a third of the men into a formation of their own, 40 m to the left", "{\"men\":[{\"from\":" + f0 + ",\"to\":\"left wing\",\"men\":" + Math.Max(1, big.Men / 3) + "}],\"orders\":[{\"formation\":\"left wing\",\"do\":\"go\",\"at\":{\"left of\":" + f0 + ",\"by\":40}}]}", 50,
                () => { Formation w = _field.By("left wing"); return w == null ? "there is no left wing" : "left wing has " + w.CountOfUnits + " men, " + (int)w.CurrentPosition.Distance(Foot.CurrentPosition) + " m from the rest"; });
            Add(52, "an advance", "{\"orders\":[{\"formation\":" + f0 + ",\"do\":\"advance\"}]}", 62, () => "moved " + Moved() + " m, order " + Foot.GetReadonlyMovementOrderReference().OrderEnum);
            Add(64, "the men back into one formation", "{\"men\":[{\"from\":\"left wing\",\"to\":" + f0 + "}]}", 70, () => _foot + " has " + Foot.CountOfUnits + " men, left wing " + (_field.By("left wing") == null ? "is gone" : "still stands"));
            Add(72, "a charge", "{\"orders\":[{\"formation\":" + f0 + ",\"do\":\"charge\"}]}", 80, () => "order " + Foot.GetReadonlyMovementOrderReference().OrderEnum);
            Add(100, null, null, 106, () => "AI switched on again in " + Enumerable.Range(0, 8).Count(s => _field.Of(s).IsAIControlled) + " of 8 places");
            return BattleAnswers.Read("{\"place\":[{\"formation\":" + f0 + ",\"at\":[-25,0],\"face\":\"ahead\",\"width\":80}],\"orders\":[{\"formation\":" + f0 + ",\"do\":\"stop\"}]}");
        }

        private void Add(double at, string what, string answer, double check, Func<string> how) => _steps.Add(new Step { At = at, What = what, Answer = answer, CheckAt = check, Check = how });
        private int Moved() => (int)Foot.CurrentPosition.Distance(_was);

        internal void Look(double t)
        {
            if (_from < 0) { _from = t; Say("the fight begins: " + _foot + " stands " + Moved() + " m from where the game had put it"); }
            foreach (string l in _hands.TakeTold().Concat(_hands.TakeThings())) Say(l);
            double now = t - _from;
            foreach (Step s in _steps)
            {
                if (!s.Given && now >= s.At)
                {
                    s.Given = true;
                    if (Foot != null) _was = Foot.CurrentPosition;
                    if (s.Answer == null) { Say("the army goes back to the game's AI"); _hands.Release(); }
                    else { Say("order: " + s.What); _hands.Take(BattleAnswers.Read(s.Answer), () => _field.Moment(false, true, null), null); }
                }
                if (s.Given && !s.Checked && now >= s.CheckAt)
                {
                    s.Checked = true;
                    Say("after " + (int)(s.CheckAt - s.At) + " s: " + (Foot == null && s.Answer != null ? _foot + " is gone" : s.Check()));
                }
            }
        }

        private static void Say(string text)
        {
            Log.Line("the battle agent's trial: " + text);
            Ui.Say("Trial: " + text, Colors.Yellow);
        }
    }
}
