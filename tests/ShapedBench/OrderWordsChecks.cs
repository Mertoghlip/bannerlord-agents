using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using BannerlordAgents.Battle;
using BannerlordAgents.Common;
using HarmonyLib;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using Shape = TaleWorlds.MountAndBlade.ArrangementOrder.ArrangementOrderEnum;

namespace ShapedBench
{
    /// <summary>
    /// What the words of an order for a line come to (contract battle-shaped, section 7, and "Told to stop" in section 5), in the made-up battle of OrderChecks: being told to stop on the way and
    /// at the line, names the men shall look at, ends where nobody can stand, and words that can't be read. For my lieutenant, for the enemy's agent, and for a question that moves nobody.
    /// </summary>
    internal static class OrderWordsChecks
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private const string Wall = "\"along\": [[60, -40], [60, 40]], \"shape\": \"shield wall\"";
        private static readonly int[] Ordinary = { 0, 1, 2, 3, 4, 5, 6, 7 }, Two = { 0, MadeBattle.Guards }, One = { 0 }, Enemies = { 0, 1, 2 };

        internal static void All()
        {
            MadeBattle.Ready();
            var h = new Harmony("order.words.bench");
            h.Patch(typeof(BattleSiege).GetMethod("PlaceOf", Any), new HarmonyMethod(typeof(OrderWordsChecks).GetMethod(nameof(SidePlace), Any)));
            h.Patch(typeof(BattleSiege).GetMethod("Things", Any), new HarmonyMethod(typeof(OrderWordsChecks).GetMethod(nameof(CastleThings), Any)));
            try { Stops(); Looks(); Ends(); CastleEnds(); Unreadable(); }
            finally { h.UnpatchAll("order.words.bench"); MadeBattle.Over(); }
        }

        private static string Stop(string who, string rest = "") => "{\"formation\": \"" + who + "\", \"do\": \"stop\"" + rest + "}";
        private static string Line(MadeBattle b, int s, string line = Wall) => OrderChecks.Given(b.Say(MadeBattle.Order(b.Name(s), line)), 1);

        // ---------------------------------------------------------------- told to stop

        private static void Stops()
        {
            foreach (bool theirs in new[] { false, true })
            {
                string who = theirs ? ", the enemy's agent" : "";
                int[] all = theirs ? Enemies : null;
                OrderChecks.Told("told to stop on the way to a line, they stop where they are and the line is over" + who, (b, s) => Line(b, s) ?? Halted(b, s, "", Shape.ShieldWall), all, theirs);
                OrderChecks.Told("two in three there are too few: the line is over" + who, (b, s) =>
                {
                    if (Line(b, s) is string no) return no;
                    b.Walk(b.Of(s), (int)Math.Ceiling(b.Of(s).CountOfUnits * 0.34));
                    return Halted(b, s, "", Shape.ShieldWall);
                }, all, theirs);
                OrderChecks.Told("told to stop with seven in ten at their places, the line stands and the others still have theirs" + who, (b, s) => Line(b, s) ?? Stays(b, s, "", 1), all, theirs);
                OrderChecks.Told("a width said with it is named and left out" + who, (b, s) => Line(b, s) ?? Stays(b, s, ", \"width\": 20", 2), all, theirs);
                OrderChecks.Told("told to stop in another shape at their places, the line is over" + who, (b, s) =>
                {
                    if (Line(b, s) is string no) return no;
                    b.Walk(b.Of(s));
                    return Halted(b, s, ", \"shape\": \"loose\"", Shape.Loose);
                }, all, theirs);
                OrderChecks.Told("told to stop in the shape they have, it is over too" + who, (b, s) =>
                {
                    if (Line(b, s) is string no) return no;
                    b.Walk(b.Of(s));
                    return Halted(b, s, ", \"shape\": \"shield wall\"", Shape.ShieldWall);
                }, all, theirs);
                OrderChecks.Told("told to stop and to look back at their places, they turn along their line" + who, (b, s) =>
                {
                    if (Line(b, s) is string no) return no;
                    b.Walk(b.Of(s));
                    float was = BattleShaped.On(b.Of(s)).Way.y;
                    if (OrderChecks.Given(b.Say(Stop(b.Name(s), ", \"face\": \"back\"")), 1) is string bad) return bad;
                    b.Frame(0.02f);
                    float now = BattleShaped.On(b.Of(s))?.Way.y ?? 0;
                    return now * was < -0.9f ? OrderChecks.Lined(b, s, Shape.ShieldWall) ?? OrderChecks.Later(b, s, Shape.ShieldWall) : "they looked " + was + " and look " + now;
                }, all, theirs);
                OrderChecks.Told("told to stop and to look back on the way, they stop and look back" + who, (b, s) =>
                {
                    if (Line(b, s) is string no) return no;
                    float was = BattleShaped.On(b.Of(s)).Way.y;
                    return Halted(b, s, ", \"face\": \"back\"", Shape.ShieldWall) ?? (b.Of(s).FacingOrder.GetDirection(b.Of(s)).y * was < -0.9f ? null : "they look " + b.Of(s).FacingOrder.GetDirection(b.Of(s)));
                }, all, theirs);
            }
            OrderChecks.Told("a line I drew stands on when my lieutenant tells them to stop at it, also when it is laid anew", (b, s) =>
            {
                Formation f = b.Of(s);
                var line = new List<double[]> { b.Field.Frame.ToMap(new double[] { 60, -40 }), b.Field.Frame.ToMap(new double[] { 60, 10 }), b.Field.Frame.ToMap(new double[] { 90, 40 }) }.Select(p => new[] { p[0], p[1], 0 }).ToList();
                b.Shaped.Give(b.Shaped.Work(new List<Formation> { f }, line, Shape.Line, new double[] { 0, 1 }, null, null), Shape.Line);
                b.Walk(f);
                if (OrderChecks.Given(b.Say(Stop(b.Name(s))), 1) is string no) return no;
                return OrderChecks.Lined(b, s, Shape.Line) ?? OrderChecks.More(b, s) ?? OrderChecks.Later(b, s, Shape.Line);
            });
        }

        /// <summary>The order to stop is given and ends the line: they stand where they were, in this shape, and nothing else moves them.</summary>
        private static string Halted(MadeBattle b, int s, string rest, Shape shape)
        {
            Formation f = b.Of(s);
            Vec2 at = MadeBattle.Middle(f);
            if (OrderChecks.Given(b.Say(Stop(b.Name(s), rest)), 1) is string no) return no;
            if (BattleShaped.On(f) != null) return "the line stands on";
            if (f.GetReadonlyMovementOrderReference().OrderEnum != MovementOrder.MovementOrderEnum.Move || f.OrderPosition.Distance(at) > 12) return "they are sent " + f.OrderPosition.Distance(at).ToString("0") + " m from where they stand";
            if (f.ArrangementOrder.OrderEnum != shape) return "their shape is " + f.ArrangementOrder.OrderEnum;
            Vec2 to = f.OrderPosition;
            return OrderChecks.Quiet(b) ?? (BattleShaped.On(f) != null || f.OrderPosition.Distance(to) > 0.1f ? "four seconds later they go elsewhere" : b.Hands.Holds(s) == (s != MadeBattle.Guards) ? null : "the order isn't held as it should be");
        }

        /// <summary>Three in ten at most are still on their way: the same line stands, all have their places in it, and nobody was sent anywhere.</summary>
        private static string Stays(MadeBattle b, int s, string rest, int lines)
        {
            Formation f = b.Of(s);
            b.Walk(f, (int)(f.CountOfUnits * 0.3));
            ShapedHeld on = BattleShaped.On(f);
            MadeBattle.Calls.Clear();
            List<string> told = b.Say(Stop(b.Name(s), rest));
            if (told.Count != lines || !told[told.Count - 1].EndsWith(": given") || lines > 1 && !told[0].Contains("left out")) return "told was: " + string.Join(" | ", told);
            if (!ReferenceEquals(BattleShaped.On(f), on)) return "the line is over";
            if (MadeBattle.Calls.Any(c => c.Value == nameof(Formation.SetMovementOrder))) return "they were sent somewhere";
            return OrderChecks.Lined(b, s, Shape.ShieldWall) ?? OrderChecks.Later(b, s, Shape.ShieldWall);
        }

        // ---------------------------------------------------------------- what they shall look at

        private static string Facing(string name) => "\"along\": [[60, -40], [60, 40]], \"face\": \"" + name + "\"";

        /// <summary>A question for a line as BattleAsker.Along puts it: null when it is answered, else why not.</summary>
        private static string Asked(MadeBattle b, int s, string line, out BattleLineTold told)
        {
            told = null;
            BattleAnswer a = BattleAnswers.Read("{\"orders\": [" + MadeBattle.Order(b.Name(s), line) + "]}");
            if (a.Faults.Count > 0 || a.Orders.Count != 1) return string.Join("; ", a.Faults);
            string no = BattleCheck.Order(a.Orders[0], b.Now(), b.Ground);
            if (no != null) return no;
            // null: ask again with the next frame. Ground near metres on a wall is looked for over several of them
            told = null;
            for (int frame = 0; told == null && frame < 100; frame++) told = b.Hands.AskLine(a.Orders[0]);
            return told == null ? "nothing is told in a hundred frames" : told.Why;
        }

        /// <summary>A name to look at, in a question and then in an order. good: both are answered; else both are refused, and by that name.</summary>
        private static string Named(MadeBattle b, int s, string name, bool good)
        {
            string asked = Asked(b, s, Facing(name), out _), told = string.Join(" | ", b.Say(MadeBattle.Order(b.Name(s), Facing(name))));
            if (good) return asked != null ? "the question for \"" + name + "\": " + asked : told.EndsWith(": given") ? null : told;
            if (asked == null || !asked.Contains(name)) return "the question for \"" + name + "\" gets: " + (asked ?? "an answer");
            return told.Contains(": not given, ") && told.Substring(told.IndexOf(": not given, ")).Contains(name) && BattleShaped.On(b.Of(s)) == null ? null : told;
        }

        private static void Looks()
        {
            OrderChecks.Told("a line may look at a place, at a formation of theirs and at one of mine", (b, s) => Named(b, s, MadeBattle.Ridge, true) ?? Named(b, s, "their infantry", true) ?? Named(b, s, b.Name(s == 1 ? 0 : 1), true), Two);
            OrderChecks.Told("a name nobody has is refused by it, on the field also a side of a castle", (b, s) => Named(b, s, "the old mill", false) ?? Named(b, s, "their elephants", false) ?? Named(b, s, "left", false), Two);
            OrderChecks.Told("while the game hides the enemy from me, his formation is as unknown as one he hasn't", (b, s) =>
            {
                Hide(b);
                if ((Named(b, s, "their infantry", false) ?? Named(b, s, "their elephants", false)) is string no) return no;
                Asked(b, s, Facing("their infantry"), out _);
                string his = Asked(b, s, Facing("their infantry"), out _), none = Asked(b, s, Facing("their elephants"), out _);
                return his.Replace("infantry", "elephants") == none ? null : his + " / " + none;
            }, Two);
            OrderChecks.Told("and nothing said about looking doesn't turn the line towards him", (b, s) =>
            {
                // aslant before them: they look half left when nobody is seen, and half right to an enemy who stands there
                const string aslant = "\"along\": [[40, 0], [100, 60]]";
                foreach (int e in Enemies) b.Shift(b.Mission.PlayerEnemyTeam.GetFormation((TaleWorlds.Core.FormationClass)e), 300, -250);
                if (Asked(b, s, aslant, out BattleLineTold seen) is string no) return no;
                Hide(b);
                if (Asked(b, s, aslant, out BattleLineTold hidden) is string bad) return bad;
                return seen.Face[0] > 0.5 && hidden.Face[0] < -0.5 ? null : "seen they look " + seen.Face[0].ToString("0.0") + ", hidden " + hidden.Face[0].ToString("0.0");
            }, Two);
            OrderChecks.Told("the enemy's agent: before the fight it isn't told where my formation stands, in the fight it is a good name", (b, s) =>
            {
                b.Fight = false;
                string no = Named(b, s, "their infantry", false) ?? Named(b, s, "their elephants", false);
                b.Fight = true;
                return no ?? Named(b, s, "their elephants", false) ?? Named(b, s, "their infantry", true);
            }, Enemies, true);
            OrderChecks.Told("in a siege a line may look at a side, a gate, a place and a tower on its way", (b, s) =>
            {
                Fortify(b);
                foreach (string name in new[] { "left", "gate", "outer gate", "yard steps", "left tower" })
                {
                    if (Asked(b, s, Facing(name), out BattleLineTold t) is string no) return "\"" + name + "\": " + no;
                    double[] at = Lies[name == "left" ? "left wall" : name == "gate" ? "outer gate" : name];
                    if ((at[1] - 60) * t.Face[1] < 0) return "\"" + name + "\" lies at " + at[1] + ", and they look " + t.Face[1].ToString("0.0");
                }
                return Named(b, s, "left", true);
            }, Two);
            OrderChecks.Told("in a siege too a name nobody has is refused by it, and not taken for the middle", (b, s) => { Fortify(b); return Named(b, s, "the old mill", false) ?? Named(b, s, "right", false) ?? Named(b, s, "their elephants", false); }, Two);
        }

        /// <summary>I place my men as the attacker: until the fight begins the game hides the defenders from me.</summary>
        private static void Hide(MadeBattle b)
        {
            b.Mission.MissionBehaviors.Add((MissionBehavior)FormatterServices.GetUninitializedObject(typeof(BattleDeploymentMissionController)));
            MadeBattle.Set(b.Mission, "IsDeploymentFinished", false);
        }

        // ---------------------------------------------------------------- ends where nobody can stand

        private static void Ends()
        {
            // the ground right or left of the middle, by 20 m: a cliff or a lake
            OrderChecks.Told("the end of a line on no ground: only that stretch is left out, and they are told how much", (b, s) => { MadeBattle.Here = (x, y) => y < 40 || Side(b, x, y) < 20; return Gap(b, s, Wall, "[60, 40]", 80, p => p < 20.5); });
            OrderChecks.Told("its beginning on no ground", (b, s) => { MadeBattle.Here = (x, y) => y < 40 || Side(b, x, y) > -20; return Gap(b, s, Wall, "[60, -40]", 80, p => p > -20.5); });
            OrderChecks.Told("the same up a slope and over a hill: the ground is found again where it begins", (b, s) =>
            {
                MadeBattle.High = (x, y) => y < 20 ? 0 : 0.2 * Side(b, x, y) + 5 * Math.Sin(Side(b, x, y) / 15);
                MadeBattle.Here = (x, y) => y < 40 || Side(b, x, y) > -20;
                return Gap(b, s, Wall, "[60, -40]", 80, p => p > -20.5);
            });
            OrderChecks.Told("a bend on no ground", (b, s) => { MadeBattle.Here = (x, y) => Side(b, x, y) < -10 || Side(b, x, y) > 10 || y < 40; return Gap(b, s, "\"along\": [[60, -40], [60, 0], [60, 40]], \"shape\": \"shield wall\"", "[60, 0]", 80, p => Math.Abs(p) > 9.5); }, Two);
            OrderChecks.Told("both ends on no ground", (b, s) =>
            {
                MadeBattle.Here = (x, y) => y < 40 || Math.Abs(Side(b, x, y)) < 20.2;
                List<string> told = b.Say(MadeBattle.Order(b.Name(s), Wall));
                return told.Count == 2 && told[1].EndsWith(": given") && told[0].Contains("40 of the line's 80 m") ? OrderChecks.Lined(b, s, Shape.ShieldWall) : string.Join(" | ", told);
            }, Two);
            OrderChecks.Told("all of it on no ground is refused, in the order and in the question", (b, s) =>
            {
                MadeBattle.Here = (x, y) => y < 40;
                string asked = Asked(b, s, Wall, out _);
                List<string> told = b.Say(MadeBattle.Order(b.Name(s), Wall));
                return asked != null && told.Count == 1 && told[0].Contains(": not given, nobody can stand along") && BattleShaped.On(b.Of(s)) == null ? null : (asked ?? "the question is answered") + " / " + string.Join(" | ", told);
            }, Two);
            OrderChecks.Told("an end beside a formation that lies off the field is refused", (b, s) =>
            {
                List<string> told = b.Say(MadeBattle.Order(b.Name(s), "\"along\": [[60, 0], {\"ahead of\": \"" + b.Name(s) + "\", \"by\": 3000}]"));
                return told.Count == 1 && told[0].Contains(": not given, ") && told[0].Contains("outside the field") ? null : string.Join(" | ", told);
            }, Two);
        }

        /// <summary>Metres to the right as the army measures them, whose way ahead lies a little aslant on the map.</summary>
        private static double Side(MadeBattle b, double x, double y) => b.Ground.FromMap(x, y)[1];

        /// <summary>The question tells the gap; the order is given and says it; everybody stands on ground, on that side of it (good), and the formation's row holds the number.</summary>
        private static string Gap(MadeBattle b, int s, string line, string where, double length, Func<double, bool> good)
        {
            if (Asked(b, s, line, out BattleLineTold asked) is string no) return "the question: " + no;
            if (Math.Abs(asked.LeftOut.Value - 20) > 1 || Math.Abs(asked.Length.Value - length) > 2) return "the question tells " + asked.LeftOut + " m left out of " + asked.Length;
            List<string> told = b.Say(MadeBattle.Order(b.Name(s), line));
            if (told.Count != 2 || !told[1].EndsWith(": given") || !told[0].Contains("nobody can stand at " + where) || !told[0].Contains("left out")) return "told was: " + string.Join(" | ", told);
            ShapedHeld on = BattleShaped.On(b.Of(s));
            if (on == null) return "it stands along no line";
            if (on.Plan.Places.Any(p => !p.Waits && !good(Side(b, p.X, p.Y)) || !MadeBattle.Here(p.X, p.Y) || Math.Abs(p.Z - MadeBattle.High(p.X, p.Y)) > 0.3)) return "places lie where nobody can stand";
            double? row = b.Now().OwnBy(b.Name(s)).LeftOut;
            return row.HasValue && Math.Abs(row.Value - 20) <= 1 ? OrderChecks.Lined(b, s, Shape.ShieldWall) ?? OrderChecks.Later(b, s, Shape.ShieldWall) : "its row says " + row + " m left out";
        }

        // ---------------------------------------------------------------- a castle

        /// <summary>Where the castle's things lie on the map: the line of the checks runs along y = 60 or so, some lie before it and some behind.</summary>
        private static readonly Dictionary<string, double[]> Lies = new Dictionary<string, double[]> { ["left wall"] = new double[] { -60, 130 }, ["outer gate"] = new double[] { 0, 10 }, ["yard steps"] = new double[] { 0, 150 }, ["left tower"] = new double[] { -60, 5 } };

        private static bool SidePlace(string __0, ref string __result) { __result = BattleText.Same(__0, "left") ? "left wall" : BattleText.Same(__0, "right") ? null : "outer gate"; return false; }
        private static bool CastleThings(ref List<BattleThing> __result) { __result = Lies.Select(l => Thing(l.Key)).ToList(); return false; }
        private static BattleThing Thing(string name) => new BattleThing { Name = name, Kind = name == "outer gate" ? "gate" : name == "left wall" ? "wall" : name == "left tower" ? "tower" : "place", Side = name.StartsWith("left") ? "left" : "middle", X = Lies[name][0], Y = Lies[name][1] };

        /// <summary>The battle becomes a siege: the castle's part is the module's own, with a few places; a tower on its way is none at which one can stand. There is no right side.</summary>
        private static void Fortify(MadeBattle b)
        {
            var castle = new BattleSiege(b.Mission, b.Field, true);
            var named = (Dictionary<string, object>)typeof(BattleSiege).GetField("_named", Any).GetValue(castle);
            foreach (KeyValuePair<string, double[]> l in Lies) if (l.Key != "left tower") named[l.Key] = new CastlePlace { Name = l.Key, Kind = "passage", X = l.Value[0], Y = l.Value[1], Width = 5 };
            b.Hands.Castle = castle;
            b.Ground.Siege = true;
            b.Ground.GateSide = "middle";
            b.Ground.Things = Lies.Keys.Select(Thing).ToList();
        }

        private static void CastleEnds()
        {
            OrderChecks.Told("in a castle an end in metres on a wall goes to the nearest ground, and they are told where", (b, s) =>
            {
                Fortify(b);
                // a wall 15 m thick stands across the line's end
                MadeBattle.Inside = (x, y) => y > 30;
                MadeBattle.Here = (x, y) => y < 40 || Side(b, x, y) < 30 || Side(b, x, y) > 45;
                if (Asked(b, s, Wall, out _) is string no) return "the question: " + no;
                List<string> told = b.Say(MadeBattle.Order(b.Name(s), Wall));
                if (told.Count != 2 || !told[1].EndsWith(": given") || !told[0].Contains("can't stand on the ground at [60, 40]") || !told[0].Contains("is taken instead")) return string.Join(" | ", told);
                List<double[]> l = BattleShaped.On(b.Of(s)).Ask.Line;
                double end = Side(b, l[l.Count - 1][0], l[l.Count - 1][1]);
                return end > 24 && end < 30.1 || end > 45 && end < 56 ? OrderChecks.Lined(b, s, Shape.ShieldWall) ?? OrderChecks.Later(b, s, Shape.ShieldWall) : "the line ends " + end.ToString("0") + " m to the right";
            }, Two);
            OrderChecks.Told("with no ground near it only that stretch is left out", (b, s) =>
            {
                Fortify(b);
                MadeBattle.Inside = (x, y) => y > 30;
                MadeBattle.Here = (x, y) => y < 40 || Side(b, x, y) < 20;
                return Gap(b, s, Wall, "[60, 40]", 80, p => p < 20.5);
            }, Two);
        }

        // ---------------------------------------------------------------- words that can't be read

        private static void Unreadable()
        {
            const string along = "\"along\": [[60, -40], [60, 40]]";
            foreach (KeyValuePair<string, string> x in new Dictionary<string, string> { ["\"shape\": [\"line\"]"] = "shape", ["\"shape\": {\"is\": \"line\"}"] = "shape", ["\"face\": 5"] = "facing", ["\"face\": [\"enemy\"]"] = "facing", ["\"face\": true"] = "facing" })
            {
                OrderChecks.Told("{" + x.Key + "} is refused in words, and the rest of the order is carried out", (b, s) =>
                {
                    if (!(Asked(b, s, along + ", " + x.Key, out _) is string no) || !no.Contains(x.Value)) return "the question is answered without a word";
                    List<string> told = b.Say(MadeBattle.Order(b.Name(s), along + ", " + x.Key));
                    if (told.Count != 2 || !told[0].StartsWith("not understood: ") || !told[0].Contains(b.Name(s)) || !told[0].Contains(x.Value) || !told[1].EndsWith(": given")) return string.Join(" | ", told);
                    return OrderChecks.Lined(b, s, Shape.Line);
                }, One);
            }
            BattleAnswer a = BattleAnswers.Read("{\"orders\": [{\"formation\": \"archers\", \"do\": \"go\", \"at\": [10, 0], \"shape\": [\"loose\"]}], \"place\": [{\"formation\": \"infantry\", \"at\": [0, 0], \"shape\": [\"line\"]}]}");
            Check.That("a shape that is a list is named in a march and in a placing too", a.Faults.Count == 2 && a.Orders.Count == 1 && a.Place.Count == 1, string.Join("; ", a.Faults));
            OrderChecks.Told("\"face\": \"5\" is a name, and refused by it", (b, s) => Named(b, s, "5", false), One);
        }
    }
}
