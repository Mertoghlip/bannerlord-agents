using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BannerlordAgents.Battle;
using Part = ShapedBench.RetreatChecks.Part;

namespace ShapedBench
{
    /// <summary>
    /// Places an answer names: crossings and their ends in orders and as marks (contract battle-crossings, section 4), and what becomes of a place where nobody is set down (contract battle-loading).
    /// </summary>
    internal static class PlaceChecks
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        internal static void All()
        {
            Marks();
            MadeBattle.Ready();
            try { Named(); NotSetDown(); }
            finally { MadeBattle.Over(); }
        }

        private static BattleCrossing Crossing(int n) => new BattleCrossing
        {
            Name = "crossing " + n, Near = new double[] { 500, 540, 1 }, Far = new double[] { 500, 570, 1 }, Middle = new double[] { 500, 555, 2 }, Ahead = new double[] { 0, 1 }, Width = 9.2, Lines = new List<string> { "30 m long, 9 m wide at its narrowest", "6 men abreast in a line, 12 in a shield wall" }
        };

        private static void Marks()
        {
            var book = new BattleMarkBook();
            book.Keep(BattleMarkBook.Of(Crossing(1)).Concat(BattleMarkBook.Of(Crossing(2))));
            Check.That("a crossing isn't marked by itself", book.Shown.Count == 0);
            List<string> no = book.Show(new[] { "Crossing 1, far end", "crossing 2" });
            Check.That("it is when it is named, and so is an end of it", no.Count == 0 && book.Shown.Select(m => m.Name).SequenceEqual(new[] { "crossing 1, far end", "crossing 2" }) && book.Shown[0].At[1] == 570 && book.Shown[1].Width == 9.2 && book.Shown[0].Width == null && book.Shown[1].Lines.Count == 2);
            no = book.Show(new[] { "crossing 9", "the mill" });
            Check.That("names nobody knows come back, and the marks stay", no.SequenceEqual(new[] { "crossing 9", "the mill" }) && book.Shown.Count == 2, string.Join(", ", no));
            no = book.Show(new[] { "crossing 1", "the mill" });
            Check.That("of known and unknown ones the known are shown", no.SequenceEqual(new[] { "the mill" }) && book.Shown.Single().Name == "crossing 1");
            Check.That("no name takes all marks away", book.Show(new List<string>()).Count == 0 && book.Shown.Count == 0);
        }

        /// <summary>The three places a crossing gives can stand in an order from then on.</summary>
        private static void Named()
        {
            var p = new Part(false);
            var spots = new BattleSpotScene(p.B.Mission, p.B.Field, () => true);
            spots.Keep(Crossing(1), p.B.Ground);
            string[] names = { "crossing 1", "crossing 1, near end", "crossing 1, far end" };
            Check.That("a crossing and its two ends are places", names.All(n => spots.Stand(n) != null && p.B.Ground.By(n)?.Kind == "place") && spots.Stand("crossing 2") == null);
            Check.That("only the crossing has a width of its own, and the men look along it", spots.Stand(names[0]).Width == 9.2 && spots.Stand(names[1]).Width == null && names.All(n => Math.Abs(spots.Stand(n).Dir.y - 1) < 1e-4));
            BattleAnswer a = BattleAnswers.Read("{\"orders\": [" + p.Go(0, "\"do\": \"go\", \"at\": \"crossing 1, near end\"") + "]}");
            Check.That("an order can name it", a.Faults.Count == 0 && BattleCheck.Order(a.Orders[0], p.B.Now(), p.B.Ground) == null, string.Join(", ", a.Faults) + BattleCheck.Order(a.Orders[0], p.B.Now(), p.B.Ground));
            a = BattleAnswers.Read("{\"orders\": [" + p.Go(0, "\"do\": \"go\", \"at\": \"crossing 4\"") + "]}");
            Check.That("one nobody knows is refused", BattleCheck.Order(a.Orders[0], p.B.Now(), p.B.Ground)?.Contains("there is no place called \"crossing 4\"") == true);
        }

        /// <summary>Each place that sets nobody down is named to the agent, and what becomes of it.</summary>
        private static void NotSetDown()
        {
            List<string> Told(bool place, bool could, out BattleAnswer a)
            {
                var p = new Part(false);
                MadeBattle.Set(p.Agent, "_opt", new BattleOptions { Place = place });
                MadeBattle.Set(p.Agent, "_setsDown", could);
                string one = p.B.Name(0), two = p.B.Name(1);
                a = BattleAnswers.Read("{\"place\": [{\"formation\": \"" + one + "\", \"at\": [42, -300]}, {\"formation\": \"" + two + "\", \"at\": \"spot 3\", \"width\": 30}], \"orders\": [" + p.Go(0, "\"do\": \"charge\"") + "]}");
                typeof(BattleAgent).GetMethod("Marches", Any).Invoke(p.Agent, new object[] { a });
                return p.B.Hands.TakeTold().Select(l => l.Replace(one, "ONE").Replace(two, "TWO")).ToList();
            }
            List<string> told = Told(true, false, out BattleAnswer b);
            Check.That("with an order its order counts, without one it marches there, and both are told", told.SequenceEqual(new[] { "ONE: not set down at [42, -300], nobody is set down in this battle; its order counts", "TWO: not set down at spot 3, nobody is set down in this battle; it marches there instead" })
                && b.Orders.Count == 2 && b.Orders[1].Do == "go" && b.Orders[1].At.Name == "spot 3" && b.Orders[1].Width == 30 && b.Place.Count == 0, string.Join(" / ", told));
            told = Told(true, true, out b);
            Check.That("one that came too late is told so", told.Count == 2 && told.All(l => l.Contains(", the fight had begun; ")), string.Join(" / ", told));
            told = Told(false, false, out b);
            Check.That("with placing switched off nobody marches there either", told.SequenceEqual(new[] { "ONE: not set down at [42, -300], placing is switched off", "TWO: not set down at spot 3, placing is switched off" }) && b.Orders.Count == 1, string.Join(" / ", told));
        }
    }
}
