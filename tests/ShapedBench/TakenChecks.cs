using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BannerlordAgents.Battle;
using TaleWorlds.MountAndBlade;
using Shape = TaleWorlds.MountAndBlade.ArrangementOrder.ArrangementOrderEnum;

namespace ShapedBench
{
    /// <summary>
    /// A line on which another formation of mine stands already (battle-shaped.taken-line): all of it is theirs from one end to the other, however few they are. An agent's order for it is refused, and they
    /// are named; by my own hand my men wait behind them. In the made-up battle of OrderChecks.
    /// </summary>
    internal static class TakenChecks
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private const string Straight = "\"along\": [[60, -40], [60, 40]]", Bent = "\"along\": [[50, -40], [75, 0], [50, 40]]", Half = "\"along\": [[60, -40], [60, 0]]";

        internal static void All()
        {
            MadeBattle.Ready();
            try
            {
                // sixteen men on eighty metres stand five metres apart
                foreach (string line in new[] { Straight, Bent })
                    Say("one answer, the same line " + (line == Bent ? "round a corner " : "") + "for the infantry and as a shield wall for the archers: the archers' order is refused, and it is said who stands there", b =>
                    {
                        List<string> told = b.Say(MadeBattle.Order(b.Name(0), line + ", \"shape\": \"line\""), MadeBattle.Order(b.Name(1), line + ", \"shape\": \"shield wall\""));
                        bool right = told.Count == 2 && told[0].EndsWith(": given") && told[1].Contains(": not given, ") && told[1].Contains("held already, by " + b.Name(0)) && BattleShaped.On(b.Of(0)) != null && BattleShaped.On(b.Of(1)) == null;
                        return right ? null : string.Join(" | ", told);
                    });
                Say("a question about that line gets the same answer", b =>
                {
                    b.Say(MadeBattle.Order(b.Name(0), Straight + ", \"shape\": \"line\""));
                    BattleLineTold asked = b.Hands.AskLine(BattleAnswers.Read("{\"orders\": [" + MadeBattle.Order(b.Name(1), Straight + ", \"shape\": \"shield wall\"") + "]}").Orders[0]);
                    return asked?.Why != null && asked.Why.Contains("by " + b.Name(0)) ? null : asked?.Why ?? asked?.Places + " places";
                });
                Say("the first stands along half of it: the other half is left, and only for that many there is room", b =>
                {
                    List<string> told = b.Say(MadeBattle.Order(b.Name(0), Half + ", \"shape\": \"line\""), MadeBattle.Order(b.Name(1), Straight + ", \"shape\": \"shield wall\""));
                    ShapedHeld first = BattleShaped.On(b.Of(0)), second = BattleShaped.On(b.Of(1));
                    if (first == null || second == null) return string.Join(" | ", told);
                    b.Frame(0.5f);
                    int? room = b.Now().OwnBy(b.Name(1)).Places;
                    double[] mine = second.Plan.Places.Select(p => p.X).ToArray(), theirs = first.Plan.Places.Select(p => p.X).ToArray();
                    // forty metres are left, a man on each 76 cm
                    return room >= 40 && room <= 54 && (mine.Min() > theirs.Max() || mine.Max() < theirs.Min()) ? null : "room for " + room + ", they stand from " + mine.Min().ToString("0") + " to " + mine.Max().ToString("0") + ", the first from " + theirs.Min().ToString("0") + " to " + theirs.Max().ToString("0");
                });
                Say("by my own hand: mine wait behind those who stand there", b =>
                {
                    b.Say(MadeBattle.Order(b.Name(0), Straight + ", \"shape\": \"line\""));
                    ShapedHeld first = BattleShaped.On(b.Of(0));
                    Draw(b, b.Of(1), first.Ask.Line);
                    ShapedHeld second = BattleShaped.On(b.Of(1));
                    // the field's own axis points at the enemy, so the line lies aslant on the map: how far before it somebody stands goes by the look of the man of it who is nearest
                    double Before(ShapedPlace p) { ShapedPlace f = first.Plan.Places.OrderBy(q => (q.X - p.X) * (q.X - p.X) + (q.Y - p.Y) * (q.Y - p.Y)).First(); return (p.X - f.X) * f.Fx + (p.Y - f.Y) * f.Fy; }
                    return second != null && second.Plan.Places.Count == b.Of(1).CountOfUnits && second.Plan.Places.All(p => p.Waits && Before(p) < -0.6) ? null : second == null ? "they stand along no line" : second.Plan.Places.Count(p => !p.Waits) + " stand between them, " + second.Plan.Places.Count(p => p.Waits) + " wait, the foremost " + second.Plan.Places.Max(Before).ToString("0.0") + " m before the line";
                });
                Say("a line the enemy has given his men doesn't take mine away", b =>
                {
                    var line = new List<double[]> { new double[] { -40, 60, 0 }, new double[] { 40, 60, 0 } };
                    Formation theirs = b.Mission.DefenderTeam.GetFormation(TaleWorlds.Core.FormationClass.Infantry);
                    Draw(b, theirs, line);
                    if (BattleShaped.On(theirs) == null) return "his formation has no line";
                    Draw(b, b.Of(1), line);
                    ShapedHeld mine = BattleShaped.On(b.Of(1));
                    return mine != null && mine.Plan.Places.All(p => !p.Waits) ? null : mine == null ? "mine have no line" : mine.Plan.Places.Count(p => p.Waits) + " of mine wait";
                });
            }
            finally { MadeBattle.Over(); }
        }

        /// <summary>A battle of its own; null: all is well.</summary>
        private static void Say(string what, Func<MadeBattle, string> check)
        {
            string no;
            try { var b = new MadeBattle(); no = check(b) ?? b.Broken(); }
            catch (Exception e) { no = OrderChecks.Told(e is TargetInvocationException && e.InnerException != null ? e.InnerException : e); }
            Check.That(what, no == null, no);
        }

        /// <summary>As I draw it.</summary>
        private static void Draw(MadeBattle b, Formation f, List<double[]> line)
        {
            MethodInfo work = typeof(BattleShaped).GetMethod("Work", Any), give = typeof(BattleShaped).GetMethod("Give", Any);
            object[] p = work.GetParameters().Select(x => x.HasDefaultValue ? x.DefaultValue : null).ToArray();
            p[0] = new List<Formation> { f }; p[1] = line; p[2] = Shape.ShieldWall; p[3] = new double[] { 0, 1 };
            give.Invoke(b.Shaped, new[] { work.Invoke(b.Shaped, p), Shape.ShieldWall });
        }
    }
}
