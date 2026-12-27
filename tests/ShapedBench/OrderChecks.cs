using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Remoting.Messaging;
using System.Runtime.Remoting.Proxies;
using System.Runtime.Serialization;
using BannerlordAgents.Battle;
using HarmonyLib;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using Shape = TaleWorlds.MountAndBlade.ArrangementOrder.ArrangementOrderEnum;

namespace ShapedBench
{
    /// <summary>
    /// The order "shape" for every formation my lieutenant can lead: the eight ordinary places and my bodyguards' (9). It goes the whole way an answer of his goes, from its words through the
    /// book of whose men they are and the module's own hands to the game's formations; only the engine under the game is made up (Engine). The fault this was written for: a list with
    /// eight places, and my guards stand in place 9. Giving them a line ended all of my lieutenant's orders, and nothing had ever tried it.
    /// </summary>
    internal static class OrderChecks
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private static readonly int[] Places = { 0, 1, 2, 3, 4, 5, 6, 7, MadeBattle.Guards };

        internal static void All()
        {
            var t = Stopwatch.StartNew();
            MadeBattle.Ready();
            Alone();
            Together();
            Anew();
            Again();
            Refused();
            Net();
            MadeBattle.Over();
            Console.WriteLine("        the order \"shape\": " + MadeBattle.Fought + " battles in " + t.Elapsed.TotalSeconds.ToString("0.0") + " s");
        }

        private const string Wall = "\"along\": [[60, -40], [60, 40]], \"shape\": \"shield wall\"";

        /// <summary>The ways a line can be said; who: the formation it is for, other: another one of mine (my guards, or for these the archers).</summary>
        private static readonly KeyValuePair<string, Func<string, string, string>>[] Said =
        {
            Way("a shield wall between two points", (who, other) => Wall),
            Way("a line round a corner", (who, other) => "\"along\": [[50, -40], [70, 0], [50, 40]], \"shape\": \"line\""),
            Way("with the spacing left out, cut to a width", (who, other) => "\"along\": [[60, -60], [60, 60]], \"width\": 50"),
            Way("along one place by its name", (who, other) => "\"along\": \"" + MadeBattle.Ridge + "\", \"face\": \"enemy\""),
            Way("from one side of another formation to the other", (who, other) => "\"along\": [{\"left of\": \"" + other + "\", \"by\": 20}, {\"right of\": \"" + other + "\", \"by\": 20}], \"face\": \"ahead\""),
            Way("from before itself to a point, towards a formation of theirs", (who, other) => "\"along\": [{\"ahead of\": \"" + who + "\", \"by\": 40}, [70, 30]], \"face\": \"their infantry\""),
            Way("on foot and without shooting, towards a formation of mine", (who, other) => Wall + ", \"ride\": \"dismount\", \"shoot\": false, \"face\": \"" + other + "\"")
        };
        private static KeyValuePair<string, Func<string, string, string>> Way(string name, Func<string, string, string> order) => new KeyValuePair<string, Func<string, string, string>>(name, order);

        /// <summary>Each formation by itself, each way a line can be said, in a battle of its own.</summary>
        private static void Alone()
        {
            foreach (KeyValuePair<string, Func<string, string, string>> way in Said)
                Each(way.Key, (b, s) =>
                {
                    string who = b.Name(s), other = b.Name(s == MadeBattle.Guards ? 1 : MadeBattle.Guards), order = way.Value(who, other);
                    Shape shape = order.Contains("shield wall") ? Shape.ShieldWall : Shape.Line;
                    MadeBattle.Calls.Clear();
                    BattleLineTold asked = b.Hands.AskLine(BattleAnswers.Read("{\"orders\": [" + MadeBattle.Order(who, order) + "]}").Orders[0]);
                    if (asked == null || asked.Why != null || asked.Men != b.Of(s).CountOfUnits || MadeBattle.Calls.Count > 0) return "only asked about, the line " + (MadeBattle.Calls.Count > 0 ? "moved somebody" : "can't be had: " + (asked?.Why ?? "nothing is told"));
                    if (Given(b.Say(MadeBattle.Order(who, order)), 1) is string no) return no;
                    if (MadeBattle.Calls.FirstOrDefault(c => c.Key != b.Of(s)).Key is Formation f) return "somebody else was ordered too: " + b.Name(f.Index);
                    foreach (string call in new[] { nameof(Formation.SetMovementOrder), nameof(Formation.SetArrangementOrder), nameof(Formation.SetFacingOrder) })
                        if (!MadeBattle.Calls.Any(c => c.Value == call)) return "the game was never given its " + call;
                    if (order.Contains("dismount") && (b.Of(s).RidingOrder.OrderEnum != RidingOrder.RidingOrderEnum.Dismount || b.Of(s).FiringOrder.OrderEnum != FiringOrder.RangedWeaponUsageOrderEnum.HoldYourFire)) return "they weren't told to dismount and to hold their fire";
                    return Lined(b, s, shape) ?? Later(b, s, shape) ?? Arrived(b, s);
                });
        }

        /// <summary>My guards and another formation, the same line in one answer: side by side, in the order in which their orders stand (battle-shaped.same-line, guards-line).</summary>
        private static void Together()
        {
            foreach (bool first in new[] { true, false })
                Each("the same line in one answer, " + (first ? "my guards named first" : "my guards named last"), (b, s) => Share(b, first ? new[] { MadeBattle.Guards, s } : new[] { s, MadeBattle.Guards }, Wall), Places.Where(s => s != MadeBattle.Guards));
            Each("the same line in one answer for all nine, my guards in the middle", (b, s) => Share(b, new[] { 0, 1, 2, 3, MadeBattle.Guards, 4, 5, 6, 7 }, "\"along\": [[60, -200], [60, 200]], \"shape\": \"line\""), new[] { MadeBattle.Guards });
            Each("the same line for three in one answer: they stand in the order of their orders", (b, s) => Share(b, new[] { MadeBattle.Guards, s, s == 7 ? 6 : s + 1 }, Wall), Places.Where(s => s != MadeBattle.Guards));
        }

        private static string Share(MadeBattle b, int[] who, string line)
        {
            Shape shape = line.Contains("shield wall") ? Shape.ShieldWall : Shape.Line;
            if (Given(b.Say(who.Select(s => MadeBattle.Order(b.Name(s), line)).ToArray()), who.Length) is string no) return no;
            return Beside(b, who) ?? who.Select(s => Lined(b, s, shape) ?? Later(b, s, shape)).FirstOrDefault(x => x != null) ?? Beside(b, who);
        }

        /// <summary>The line is laid anew: for more men, for the one beside them, and because a third one joins it.</summary>
        private static void Anew()
        {
            Each("laid anew, for ten men who come", (b, s) =>
            {
                if (Given(b.Say(MadeBattle.Order(b.Name(s), Wall)), 1) is string no) return no;
                return More(b, s) ?? Lined(b, s, Shape.ShieldWall) ?? Later(b, s, Shape.ShieldWall);
            });
            // the whole answer gives them back at once (battle-lieutenant.ordered-once); by itself the order holds them, and then it must know where the new line stands
            Each("laid anew while the order still holds them: it knows where they stand now", (b, s) =>
            {
                BattleOrder o = BattleAnswers.Read("{\"orders\": [" + MadeBattle.Order(b.Name(s), "\"along\": [[60, -40], [60, 10], [90, 40]], \"shape\": \"line\"") + "]}").Orders[0];
                string no = b.Hands.Give(o, b.Now(), b.Ground);
                if (no != null) return "not given: " + no;
                b.Follow = false;
                if (More(b, s) is string bad) return bad;
                Vec3 at = BattleShaped.On(b.Of(s)).Middle.GetGroundVec3(), knows = b.Hands.Ordered(s)?.At ?? Vec3.Invalid;
                return at.Distance(knows) < 0.01f ? Lined(b, s, Shape.Line) : "the line's middle is at " + at + ", the order says " + knows;
            });
            Each("my guards stand on the line, and the one beside them has ten men more", (b, s) =>
            {
                var both = new[] { MadeBattle.Guards, s };
                if (Given(b.Say(both.Select(x => MadeBattle.Order(b.Name(x), Wall)).ToArray()), 2) is string no) return no;
                return More(b, s) ?? both.Select(x => Lined(b, x, Shape.ShieldWall)).FirstOrDefault(x => x != null) ?? Beside(b, both, false);
            }, Places.Where(s => s != MadeBattle.Guards));
            Each("my guards share the line with one, and a second later another one gets it too", (b, s) =>
            {
                int with = s == 0 ? 1 : 0;
                if (Given(b.Say(MadeBattle.Order(b.Name(MadeBattle.Guards), Wall), MadeBattle.Order(b.Name(with), Wall)), 2) is string no) return no;
                b.Frame(1);
                if (Given(b.Say(MadeBattle.Order(b.Name(s), Wall)), 1) is string later) return later;
                var all = new[] { MadeBattle.Guards, with, s };
                return Beside(b, all) ?? all.Select(x => Lined(b, x, Shape.ShieldWall) ?? Later(b, x, Shape.ShieldWall)).FirstOrDefault(x => x != null);
            }, Places.Where(s => s != MadeBattle.Guards));
        }

        /// <summary>Word for word the same order: it changes nothing. My guards have no order any more by then, so they get it again and stand on the same line.</summary>
        private static void Again()
        {
            foreach (float after in new[] { 1f, 10f })
                Each("the same order again after " + after + " s", (b, s) =>
                {
                    string order = MadeBattle.Order(b.Name(s), Wall);
                    if (Given(b.Say(order), 1) is string no) return no;
                    Vec2 at = BattleShaped.On(b.Of(s)).Middle.AsVec2;
                    b.Frame(after);
                    MadeBattle.Calls.Clear();
                    List<string> told = b.Say(order);
                    if (s == MadeBattle.Guards) { if (Given(told, 1) is string bad) return bad; }
                    else if (told.Count != 1 || !told[0].EndsWith(": as before")) return "the second time: " + string.Join(" | ", told);
                    else if (MadeBattle.Calls.Count > 0) return "it went to the game a second time: " + MadeBattle.Calls[0].Value;
                    return BattleShaped.On(b.Of(s))?.Middle.AsVec2.Distance(at) < 0.01f ? Lined(b, s, Shape.ShieldWall) ?? Later(b, s, Shape.ShieldWall) : "they stand along another line now";
                });
        }

        /// <summary>What can't be is refused in words, and nothing ends.</summary>
        private static void Refused()
        {
            Each("a line that leads off the field is refused in words", (b, s) => No(b.Say(MadeBattle.Order(b.Name(s), "\"along\": [[60, 0], [5000, 0]]")), "outside the field") ?? (BattleShaped.On(b.Of(s)) == null ? null : "they stand along it all the same"));
            var guards = new[] { MadeBattle.Guards };
            Each("my guards get no line when my words don't name them", (b, s) => { b.Named = false; return No(b.Say(MadeBattle.Order(b.Name(s), Wall)), "only ordered when your words name them"); }, guards);
            Each("my guards get the line and not the order after it", (b, s) =>
            {
                List<string> told = b.Say(MadeBattle.Order(b.Name(s), Wall + ", \"then\": {\"do\": \"charge\"}"));
                return told.Count == 2 && told[0].Contains("the order after it is left out") && told[1].EndsWith(": given") ? Lined(b, s, Shape.ShieldWall) ?? Later(b, s, Shape.ShieldWall) : string.Join(" | ", told);
            }, guards);
        }

        // ---------------------------------------------------------------- the net below

        /// <summary>Lists of eight and nine that go by something else than a formation's place, or are the places themselves.</summary>
        private static readonly HashSet<string> OtherLists = new HashSet<string> { "BattleSeat.Ordinary", "BattleSeat.WithGuards", "BattleAnswers.Shapes", "BattleMine._keys" };

        /// <summary>
        /// Every list by formations has a place for my guards, also those no order above comes by. First on the objects themselves, then in the code of every Battle class: none makes a list of
        /// eight or nine as it is made.
        /// </summary>
        private static void Net()
        {
            var b = new MadeBattle();
            var small = new List<string>();
            int lists = 0;
            foreach (object o in new object[] { b.Hands, b.Field, b.Field.Seat, b.Shaped, b.Book, new BattleMine(new BattleOptions(), MyLevel.Orders, null, null), new BattleArrivals(), new BattleWatch(), new BattleLines() })
                foreach (FieldInfo f in o.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                    if (f.FieldType.IsArray && !OtherLists.Contains(o.GetType().Name + "." + f.Name) && f.GetValue(o) is Array a)
                    {
                        lists++;
                        if (a.Length < BattleSeat.Slots) small.Add(o.GetType().Name + "." + f.Name + " has " + a.Length + " places");
                    }
            Check.That("every list by formations in the lieutenant's objects has " + BattleSeat.Slots + " places, my guards' (9) among them", small.Count == 0 && lists > 0, lists + " lists" + string.Concat(small.Select(x => "; " + x)));

            small.Clear();
            int classes = 0;
            foreach (Type t in typeof(BattleHands).Assembly.GetTypes().Where(t => t.Namespace == typeof(BattleHands).Namespace && !t.IsInterface && !t.Name.Contains("<")))
            {
                classes++;
                foreach (ConstructorInfo c in t.GetConstructors(Any | BindingFlags.DeclaredOnly))
                {
                    int number = -1, list = -1;
                    foreach (KeyValuePair<System.Reflection.Emit.OpCode, object> i in PatchProcessor.ReadMethodBody(c))
                    {
                        string code = i.Key.Name;
                        if (code == "newarr") list = number;
                        if ((code == "stfld" || code == "stsfld") && i.Value is FieldInfo f)
                        {
                            if (f.FieldType.IsArray && (list == 8 || list == 9) && !OtherLists.Contains(t.Name + "." + f.Name)) small.Add(t.Name + "." + f.Name + " has " + list + " places");
                            list = -1;
                        }
                        number = code == "ldc.i4.8" ? 8 : code.StartsWith("ldc.i4") && i.Value != null ? Convert.ToInt32(i.Value) : -1;
                    }
                }
            }
            Check.That("no Battle class makes a list of eight or nine but those that go by something else", small.Count == 0 && classes > 0, classes + " classes" + string.Concat(small.Select(x => "; " + x)));
        }

        // ---------------------------------------------------------------- what is looked at

        /// <summary>One line of the bench for all nine: whoever fails is named with what was wrong. check: null when all is well; s: the formation's place.</summary>
        private static void Each(string what, Func<MadeBattle, int, string> check, IEnumerable<int> places = null) => Told("the order \"shape\", " + what, check, places);

        /// <summary>theirs: the enemy's agent gives the orders, to its own formations.</summary>
        internal static void Told(string what, Func<MadeBattle, int, string> check, IEnumerable<int> places = null, bool theirs = false)
        {
            var bad = new SortedDictionary<string, List<string>>();
            int n = 0, wrong = 0;
            Exception first = null;
            foreach (int s in places ?? Places)
            {
                n++;
                string no;
                try { var b = new MadeBattle(theirs); no = check(b, s) ?? b.Broken(); }
                catch (Exception e) { first = first ?? e; no = Told(e) + ". In a battle this ends all of my lieutenant's orders"; }
                if (no == null) continue;
                wrong++;
                if (!bad.TryGetValue(no, out List<string> who)) bad[no] = who = new List<string>();
                who.Add(s == MadeBattle.Guards ? "my guards (place 9)" : "place " + s);
            }
            Check.That(what, wrong == 0, (n - wrong) + " of " + n + string.Concat(bad.Select(x => "; " + string.Join(", ", x.Value) + ": " + x.Key)));
            if (first != null && Shown.Add(Told(first))) Console.WriteLine("        " + string.Join(" <- ", first.StackTrace.Split('\n').Take(6).Select(l => System.Text.RegularExpressions.Regex.Match(l, @"at ([\w.`<>]+)").Groups[1].Value)));
        }
        /// <summary>Of each error the way it came is shown once.</summary>
        private static readonly HashSet<string> Shown = new HashSet<string>();

        /// <summary>An error in a word, with where in my own code it came from.</summary>
        internal static string Told(Exception e)
        {
            StackFrame at = new StackTrace(e, true).GetFrames()?.FirstOrDefault(f => f.GetMethod()?.DeclaringType?.FullName.StartsWith("BannerlordAgents") == true);
            return e.GetType().Name + " (" + e.Message + ")" + (at == null ? " " + e.StackTrace : " in " + at.GetMethod().DeclaringType.Name + "." + at.GetMethod().Name + ", " + System.IO.Path.GetFileName(at.GetFileName()) + ":" + at.GetFileLineNumber());
        }

        internal static string Given(List<string> told, int orders) => told.Count == orders && told.All(l => l.EndsWith(": given")) ? null : "not given: " + (told.Count == 0 ? "nothing was told" : string.Join(" | ", told));
        private static string No(List<string> told, string words) => told.Count == 1 && told[0].Contains(": not given, ") && told[0].Contains(words) ? null : "told was: " + string.Join(" | ", told);

        /// <summary>The formation stands along its line: the game holds the order, and every man has a place of his own.</summary>
        internal static string Lined(MadeBattle b, int s, Shape shape)
        {
            Formation f = b.Of(s);
            ShapedHeld on = BattleShaped.On(f);
            if (on == null) return "it stands along no line";
            if (!on.Stands()) return "the game holds another order than its line's";
            if (f.ArrangementOrder.OrderEnum != shape) return "its spacing is " + f.ArrangementOrder.OrderEnum;
            if (f.GetReadonlyMovementOrderReference().OrderEnum != MovementOrder.MovementOrderEnum.Move || f.OrderPosition.Distance(on.Middle.AsVec2) > 0.5f) return "its march doesn't lead to the line";
            if (f.IsAIControlled) return "the game's AI leads it";
            int[] at = f.GetUnitsWithoutDetachedOnes().Select(on.At).ToArray();
            if (at.Length != f.CountOfUnits || at.Any(i => i < 0) || at.Distinct().Count() != at.Length) return at.Count(i => i < 0) + " of its " + f.CountOfUnits + " men have no place, " + (at.Length - at.Distinct().Count()) + " share one";
            return b.Hands.Holds(s) == (s != MadeBattle.Guards) || !b.Follow ? null : s == MadeBattle.Guards ? "my guards aren't mine again after their one order" : "the order isn't held for it";
        }

        /// <summary>Four seconds on it is still so, and nobody was told that somebody else had changed the order.</summary>
        internal static string Later(MadeBattle b, int s, Shape shape) => Quiet(b) ?? (Lined(b, s, shape) is string no ? "four seconds later: " + no : null);

        /// <summary>Four seconds go by, and nobody is told that an order ended or was changed.</summary>
        internal static string Quiet(MadeBattle b)
        {
            for (int i = 0; i < 8; i++) b.Frame(0.5f);
            string told = b.Book.Told().FirstOrDefault(t => t.Kind != "line")?.Text ?? b.Hands.TakeThings().FirstOrDefault();
            return told == null ? null : "told: " + told;
        }

        /// <summary>The men walk to their places: then the field counts all of them there.</summary>
        private static string Arrived(MadeBattle b, int s)
        {
            b.Walk(b.Of(s));
            b.Frame(0.5f);
            BattleFormation row = b.Now().OwnBy(b.Name(s));
            return row.Arrived == true && row.There == row.Men && row.Places >= row.Men ? null : "all have gone to their places, and the field counts " + row.There + " of " + row.Men + " there, " + row.Places + " places";
        }

        /// <summary>Ten men more: within three seconds the line has a place for each.</summary>
        internal static string More(MadeBattle b, int s)
        {
            Formation f = b.Of(s);
            ShapedHeld was = BattleShaped.On(f);
            while (f.CountOfUnits <= was.Plan.Places.Count || f.CountOfUnits < was.Ask.Men + 10) b.Join(f, new Vec3(f.CurrentPosition.x, -30), new Vec3(0, 1), false, false, false);
            for (int i = 0; i < 6; i++) b.Frame(0.5f);
            ShapedHeld on = BattleShaped.On(f);
            return on == null ? "it stands along no line any more" : ReferenceEquals(on, was) ? "the line wasn't laid anew" : null;
        }

        /// <summary>No two of them on one piece of the line; ordered: from its beginning to its end they stand as their orders did.</summary>
        private static string Beside(MadeBattle b, int[] who, bool ordered = true)
        {
            // my line runs from left to right as I see it, which is the map's x here
            var ends = who.Select(s => BattleShaped.On(b.Of(s))?.Plan.Places.Where(p => p.Row == 0).Select(p => p.X).ToList()).ToList();
            for (int i = 0; i < who.Length; i++) if (ends[i] == null || ends[i].Count == 0) return b.Name(who[i]) + " stands along no line";
            for (int i = 0; i < who.Length; i++)
                for (int k = i + 1; k < who.Length; k++)
                {
                    if (ends[i].Max() < ends[k].Min()) continue;
                    if (ordered || ends[k].Max() >= ends[i].Min()) return b.Name(who[i]) + " stands from " + ends[i].Min().ToString("0") + " to " + ends[i].Max().ToString("0") + " and " + b.Name(who[k]) + " from " + ends[k].Min().ToString("0") + " to " + ends[k].Max().ToString("0");
                }
            return null;
        }
    }

    /// <summary>
    /// A battle on flat ground: my team with a formation in each of its places, me beside them, and an enemy 200 m ahead. Mission, teams, formations, orders and men are the game's own;
    /// nobody moves, because nothing of the engine runs.
    /// </summary>
    internal sealed class MadeBattle
    {
        internal const int Guards = 9, General = 8;
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        internal readonly Mission Mission;
        internal readonly BattleField Field;
        internal readonly BattleMyMen Book = new BattleMyMen(MyLevel.Orders);
        internal readonly BattleHands Hands;
        internal readonly BattleShaped Shaped;
        internal readonly BattleGround Ground;
        /// <summary>The one place with a name on this field, with a width of its own.</summary>
        internal const string Ridge = "the ridge";
        /// <summary>Whether my words named my guards; and whether my lieutenant's part looks over its formations in each frame.</summary>
        internal bool Named = true, Follow = true;
        /// <summary>The enemy's agent commands, in the army I fight; and whether the fight has begun for it, for before that it isn't told where mine stand.</summary>
        internal readonly bool Theirs;
        internal bool Fight = true;
        /// <summary>The ground of the battle at hand: where one can stand, how high it is, and what of it lies inside a castle.</summary>
        internal static Func<double, double, bool> Here, Inside;
        internal static Func<double, double, double> High;
        private static void Plainly() { Here = (x, y) => true; Inside = (x, y) => false; High = (x, y) => 0; }
        internal static int Fought;
        /// <summary>What the game was told, formation by formation, in the order in which it came.</summary>
        internal static readonly List<KeyValuePair<Formation, string>> Calls = new List<KeyValuePair<Formation, string>>();

        private static readonly Dictionary<ulong, Man> Men = new Dictionary<ulong, Man>();
        private static ulong _last;

        /// <summary>A man as the engine keeps him: the game reads his place and state straight from its memory.</summary>
        private sealed class Man
        {
            internal IntPtr At;
            internal Vec3 Looks;
            internal Vec3 Stands { get { return (Vec3)Marshal.PtrToStructure(At, typeof(Vec3)); } set { Marshal.StructureToPtr(value, At, false); } }
        }

        private static readonly Scene Flat = MadeScene();
        private static Scene MadeScene()
        {
            Engine.Install();
            var s = (Scene)FormatterServices.GetUninitializedObject(typeof(Scene));
            GC.SuppressFinalize(s);
            Set(s, "Pointer", new UIntPtr(7));
            return s;
        }

        private static bool _ready;
        /// <summary>Once: the engine's answers, how wide a man is, and an ear at each of the game's orders.</summary>
        internal static void Ready()
        {
            if (_ready) return;
            _ready = true;
            Engine.Install();
            ManagedParameters.SetParameter(ManagedParametersEnum.BipedalRadius, 0.38f);
            ManagedParameters.SetParameter(ManagedParametersEnum.QuadrupedalRadius, 0.75f);
            Answers();
        }
        /// <summary>Only with a battle there: the game's orders ask for its time as soon as anybody touches them.</summary>
        private static void Listen()
        {
            if (_hears) return;
            _hears = true;
            var h = new Harmony("order.bench");
            foreach (string order in new[] { nameof(Formation.SetMovementOrder), nameof(Formation.SetArrangementOrder), nameof(Formation.SetFacingOrder), nameof(Formation.SetFormOrder), nameof(Formation.SetRidingOrder), nameof(Formation.SetFiringOrder) })
                h.Patch(typeof(Formation).GetMethod(order), new HarmonyMethod(typeof(MadeBattle).GetMethod(nameof(Heard), Any)));
            h.Patch(typeof(BattleShaped).GetMethod(nameof(BattleShaped.Fail), Any), new HarmonyMethod(typeof(MadeBattle).GetMethod(nameof(Failing), Any)));
            if (!ShapedDoors.Install()) throw new InvalidOperationException("the game's questions about a man's place aren't found: " + ShapedDoors.Fault);
        }
        private static bool _hears;
        private static void Heard(Formation __instance, MethodBase __originalMethod) => Calls.Add(new KeyValuePair<Formation, string>(__instance, __originalMethod.Name));

        private static void Answers()
        {
            Man Of(object p) => Men[((UIntPtr)p).ToUInt64()];
            Engine.On("IMBMission.CreateMission", a => new UIntPtr(1));
            int teams = 0;
            Engine.On("IMBMission.AddTeam", a => teams++ % 2);
            Engine.On("IMBTeam.IsEnemy", a => (int)a[1] != (int)a[2]);
            Engine.On("IMBMission.IsPositionInsideBoundaries", a => ((Vec2)a[1]).Length < 1000);
            Engine.On("IMBMission.IsFormationUnitPositionAvailable", a => true);
            Engine.On("IMBMission.GetClosestBoundaryPosition", a => a[1]);
            Engine.On("IMBMission.BatchFormationUnitPositions", a =>
            {
                var order = (Vec2i[])a[1];
                var local = (Vec2[])a[2];
                var open = (int[])a[3];
                var at = (WorldPosition[])a[4];
                var from = (WorldPosition)a[5];
                var way = (Vec2)a[6];
                int files = (int)a[7], ranks = (int)a[8];
                for (int i = 0; i < files * ranks; i++)
                {
                    int cell = order[i].Item1 * ranks + order[i].Item2;
                    WorldPosition w = from;
                    w.SetVec2(from.AsVec2 + way.TransformToParentUnitF(local[i]));
                    if (cell < open.Length) { open[cell] = 2; at[cell] = w; }
                }
                return null;
            });
            Engine.On("IMBAgent.GetWorldPosition", a => new WorldPosition(Flat, UIntPtr.Zero, Of(a[0]).Stands, false));
            Engine.On("IMBAgent.GetLookDirection", a => Of(a[0]).Looks);
            Engine.On("IScene.WorldPositionValidateZ", a => { var w = (WorldPosition)a[0]; w.SetVec3(new UIntPtr(Here(w.X, w.Y) ? 5u : 0u), new Vec3(w.AsVec2, (float)High(w.X, w.Y)), true); a[0] = w; return null; });
            Engine.On("IScene.GetTerrainHeight", a => (float)High(((Vec2)a[1]).x, ((Vec2)a[1]).y));
            Engine.On("IScene.GetNavigationMeshForPosition", a => { a[2] = Inside(((Vec3)a[1]).x, ((Vec3)a[1]).y) ? 1 : 2; return new UIntPtr(5); });
            Engine.On("IScene.GetNavMeshFaceIndex3", a => { a[1] = new PathFaceRecord(3, 1, 1); return null; });
            Engine.On("IMBWorld.GetGlobalTime", a => Mission.Current.CurrentTime);
            Engine.On("IScene.DoesPathExistBetweenPositions", a => true);
        }

        internal MadeBattle(bool theirs = false)
        {
            Theirs = theirs;
            Plainly();
            Mission = new Mission(new MissionInitializerRecord("a made field"), null, false);
            GC.SuppressFinalize(Mission);
            typeof(Mission).GetField("_current", Any).SetValue(null, Mission);
            Listen();
            Set(Mission, "Scene", Flat);
            Set(Mission, "_missionMode", MissionMode.Battle);
            Set(Mission, "IsDeploymentFinished", true);
            Set(Mission, "_cachedMissionTime", 100f);
            Team mine = Mission.Teams.Add(BattleSideEnum.Attacker), enemy = Mission.Teams.Add(BattleSideEnum.Defender);
            Mission.PlayerTeam = mine;
            var ahead = new Vec3(0, 1);
            Agent me = Join(mine.GetFormation((FormationClass)General), new Vec3(0, -20), ahead, false, false, true);
            Set(me, "_name", Activator.CreateInstance(typeof(Agent).GetField("_name", Any).FieldType, "Me", null));
            Mission.MainAgent = me;
            // infantry, archers, cavalry, horse archers, a small one, archers, one man alone, one that needs two ranks on a short line; and my guards
            int[] men = { 16, 16, 12, 12, 7, 20, 1, 30, 0, 10 };
            for (int s = 0; s < men.Length; s++)
                for (int i = 0; i < men[s]; i++) Join(mine.GetFormation((FormationClass)s), new Vec3(s * 25 - 112 + i % 10, -(i / 10) * 1.5f), ahead, s == 1 || s == 3 || s == 5, s == 2 || s == 3, i % 2 == 0);
            for (int s = 0; s < 3; s++)
                for (int i = 0; i < 8; i++) Join(enemy.GetFormation((FormationClass)s), new Vec3(s * 40 - 40 + i % 8, 200 + i / 8), -ahead, s == 1, false, true);
            mine.BodyGuardFormation = mine.GetFormation((FormationClass)Guards);
            mine.GeneralAgent = me;
            foreach (Formation f in mine.FormationsIncludingSpecialAndEmpty) f.PlayerOwner = me;

            Field = new BattleField(Mission, Theirs ? BattleSeat.Enemy(Mission) : BattleSeat.My(Mission));
            Field.SetFrame(false);
            Field.Refresh();
            Ground = new BattleGround { Scene = "a made field", X = Field.Frame.X, Y = Field.Frame.Y, Ax = Field.Frame.Ax, Ay = Field.Frame.Ay };
            ShapedDoors.Clear();
            Shaped = (BattleShaped)Activator.CreateInstance(typeof(BattleShaped), Any, null, new object[] { new BattleOptions() }, null);
            Mission.AddMissionBehavior(Shaped);
            typeof(BattleShaped).GetProperty(nameof(BattleShaped.Now), Any).SetValue(null, Shaped);
            Ground.Things.Add(new BattleThing { Name = Ridge, Kind = "place", X = 0, Y = 70, Width = 40 });
            Hands = new BattleHands(Mission, Field) { Book = Theirs ? null : Book, Spots = n => BattleText.Same(n, Ridge) ? new BattleStand { Kind = "place", At = new WorldPosition(Flat, UIntPtr.Zero, new Vec3(0, 70), false), Dir = new Vec2(0, 1), Width = 40 } : null };
            _failed = null;
            Fought++;
            if (Theirs) Hands.TakeOver();
            Frame(0.02f);
        }

        internal Formation Of(int slot) => Field.Of(slot);
        internal string Name(int slot) => Field.Name(Of(slot));
        internal static string Order(string formation, string rest) => "{\"formation\": \"" + formation + "\", \"do\": \"shape\", " + rest + "}";

        /// <summary>One frame of the battle for both of my parts in it, as BattleShaped and BattleMine have it.</summary>
        internal void Frame(float dt)
        {
            Set(Mission, "_cachedMissionTime", Mission.CurrentTime + dt);
            Field.NewFrame();
            Shaped.OnMissionTick(dt);
            if (Theirs) { Hands.Work(false); Hands.Watch(Now, Ground, true); return; }
            Whose();
            Hands.GoBack();
            Hands.Work(false);
            if (!Follow) return;
            Hands.Lines(Now());
            Hands.WatchMine(Now, Ground, true);
        }

        /// <summary>What ended the shaped formation in this battle: it catches its own errors and goes on without lines. Null while it stands.</summary>
        internal string Broken() => _failed != null ? "the shaped formation ended itself: " + _failed : !ReferenceEquals(BattleShaped.Now, Shaped) ? "the shaped formation is gone" : null;
        private static string _failed;
        private static void Failing(Exception __1) => _failed = OrderChecks.Told(__1);

        /// <summary>Every man of it stands where his place is.</summary>
        internal void Walk(Formation f, int but = 0)
        {
            foreach (Agent a in f.GetUnitsWithoutDetachedOnes().Skip(but).ToList())
                if (BattleShaped.On(f).Frame(a, out WorldPosition at, out Vec2 _)) Men[(ulong)a.Index].Stands = at.GetGroundVec3();
            f.ForceCalculateCaches();
        }

        /// <summary>A whole formation is somewhere else at once.</summary>
        internal void Shift(Formation f, float x, float y)
        {
            foreach (Agent a in f.GetUnitsWithoutDetachedOnes().ToList()) Men[(ulong)a.Index].Stands += new Vec3(x, y);
            f.ForceCalculateCaches();
        }

        /// <summary>The middle of its men.</summary>
        internal static Vec2 Middle(Formation f) => f.GetAveragePositionOfUnits(false, false);

        /// <summary>The last battle is over: the checks after these begin with none.</summary>
        internal static void Over()
        {
            Plainly();
            ShapedDoors.Clear();
            typeof(BattleShaped).GetProperty(nameof(BattleShaped.Now), Any).SetValue(null, null);
            new Harmony("order.bench").UnpatchAll("order.bench");
            _hears = false;
        }

        internal BattleMoment Now() => Field.Moment(false, !Theirs || Fight, null);

        /// <summary>The formations I command go into the book (BattleMine.WhoseMen).</summary>
        private void Whose()
        {
            Book.Fight = true;
            Book.Field(Field.Seat.Places.Where(s => Of(s).CountOfUnits > 0).Select(Name), Of(Guards).CountOfUnits > 0 ? Name(Guards) : null);
        }

        /// <summary>An answer of my lieutenant's with these orders, after words of mine that named my guards. Gives what became of each.</summary>
        internal List<string> Say(params string[] orders)
        {
            if (Theirs) { Hands.Take(BattleAnswers.Read("{\"orders\": [" + string.Join(", ", orders) + "]}"), Now, Ground); Hands.Work(true); return Hands.TakeTold(); }
            BattleAnswer a = BattleAnswers.Read("{\"guards\": " + (Named ? "true" : "false") + ", \"orders\": [" + string.Join(", ", orders) + "]}", true);
            MyPart p = Book.Take(a, Mission.CurrentTime, Now());
            var told = new List<string>(p.Refused);
            Hands.TakeMine(p, Now, Ground);
            Hands.Work(true);
            told.AddRange(Hands.TakeTold());
            return told;
        }

        // ---------------------------------------------------------------- the men

        private static readonly Type Created = typeof(Mission).GetNestedType("AgentCreationResult", Any);
        private static readonly ConstructorInfo Make = typeof(Agent).GetConstructors(Any).Single(c => c.GetParameters().Length == 5);
        private static readonly ItemObject Bow = Item(ItemObject.ItemTypeEnum.Bow, WeaponClass.Bow, WeaponFlags.RangedWeapon | WeaponFlags.NotUsableWithOneHand, WeaponClass.Arrow),
            Arrows = Item(ItemObject.ItemTypeEnum.Arrows, WeaponClass.Arrow, WeaponFlags.Consumable, WeaponClass.Undefined), Shield = Item(ItemObject.ItemTypeEnum.Shield, WeaponClass.LargeShield, WeaponFlags.HasHitPoints, WeaponClass.Undefined);

        private static readonly BasicCharacterObject Soldier = new BasicCharacterObject { Level = 20 };

        private static ItemObject Item(ItemObject.ItemTypeEnum type, WeaponClass c, WeaponFlags flags, WeaponClass ammo)
        {
            var i = new ItemObject(type.ToString()) { Type = type };
            var d = new WeaponComponentData(i, c, flags);
            Set(d, "AmmoClass", ammo);
            Set(d, "MaxDataValue", (short)30);
            var w = new WeaponComponent(i);
            w.AddWeapon(d, null);
            Set(i, "ItemComponent", w);
            return i;
        }

        /// <summary>One more man for a formation, on foot or on a horse of his own.</summary>
        internal Agent Join(Formation f, Vec3 at, Vec3 looks, bool bow, bool rides, bool shield)
        {
            Agent a = Body(at, looks, AgentFlag.IsHumanoid, f.Index == General);
            var has = new MissionEquipment();
            for (EquipmentIndex i = EquipmentIndex.WeaponItemBeginSlot; i < EquipmentIndex.NumAllWeaponSlots; i++) has[i] = MissionWeapon.Invalid;
            if (bow) { has[EquipmentIndex.Weapon0] = new MissionWeapon(Bow, null, null); has[EquipmentIndex.Weapon1] = new MissionWeapon(Arrows, null, null); }
            else if (shield) has[EquipmentIndex.Weapon0] = new MissionWeapon(Shield, null, null);
            a.InitializeMissionEquipment(has, null);
            Set(a, "_character", Soldier);
            a.AddComponent(new HumanAIComponent(a));
            if (rides) Set(a, "_cachedMountAgent", Body(at, looks, AgentFlag.Mountable, false));
            a.SetTeam(f.Team, false);
            a.Formation = f;
            return a;
        }

        private Agent Body(Vec3 at, Vec3 looks, AgentFlag flags, bool me)
        {
            // his piece of the engine's memory: his place, then the numbers the game reads, four bytes each. Never given back: the game may look at it as long as the bench runs
            IntPtr m = Marshal.AllocHGlobal(64);
            for (int i = 0; i < 64; i += 4) Marshal.WriteInt32(m, i, 0);
            ulong no = ++_last;
            Men[no] = new Man { At = m, Looks = looks, Stands = at };
            object made = Activator.CreateInstance(Created);
            void Put(string field, object v) => Created.GetField(field, Any).SetValue(made, v);
            int next = 16;
            void Number(string field, int v) { Marshal.WriteInt32(m, next, v); Put(field, new UIntPtr((ulong)(m.ToInt64() + next))); next += 4; }
            Put("Index", (int)no);
            Put("AgentPtr", new UIntPtr(no));
            Put("PositionPtr", new UIntPtr((ulong)m.ToInt64()));
            Number("IndexPtr", (int)no);
            Number("FlagsPtr", (int)flags);
            Number("StatePtr", (int)AgentState.Active);
            Number("MovementModePointer", 0);
            Number("ControllerPointer", (int)(me ? AgentControllerType.Player : AgentControllerType.AI));
            Number("MovementDirectionPointer", 0);
            Number("PrimaryWieldedItemIndexPointer", (int)EquipmentIndex.None);
            Number("OffHandWieldedItemIndexPointer", (int)EquipmentIndex.None);
            Number("Channel0CurrentActionPointer", 0);
            Number("Channel1CurrentActionPointer", 0);
            Number("MaximumForwardUnlimitedSpeed", BitConverter.ToInt32(BitConverter.GetBytes(3f), 0));
            return (Agent)Make.Invoke(new[] { Mission, made, Enum.ToObject(Make.GetParameters()[2].ParameterType, 1), new Monster(), (int)no });
        }

        internal static void Set(object o, string name, object value)
        {
            for (Type t = o.GetType(); t != null; t = t.BaseType)
            {
                FieldInfo f = t.GetField(name, Any) ?? t.GetField("<" + name + ">k__BackingField", Any);
                if (f != null) { f.SetValue(o, value); return; }
            }
            throw new MissingFieldException(o.GetType().Name, name);
        }
    }

    /// <summary>
    /// The engine under the game: the game asks it through tables of interfaces, one for each part (Mission, Agent, Scene and so on), and each of these answers here. What the checks need
    /// is said by name (On); everything else gets nothing, null or zero.
    /// </summary>
    internal sealed class Engine : RealProxy
    {
        private static readonly Dictionary<string, Func<object[], object>> Known = new Dictionary<string, Func<object[], object>>();
        private readonly string _part;

        private Engine(Type part) : base(part) { _part = part.Name; }

        /// <summary>a: what it is asked with; what it writes there goes back to whoever asked by reference.</summary>
        internal static void On(string question, Func<object[], object> answer) => Known[question] = answer;

        private static bool _there;
        internal static void Install()
        {
            if (_there) return;
            _there = true;
            foreach (string table in new[] { "TaleWorlds.DotNet.LibraryApplicationInterface, TaleWorlds.DotNet", "TaleWorlds.Engine.EngineApplicationInterface, TaleWorlds.Engine", "TaleWorlds.MountAndBlade.MBAPI, TaleWorlds.MountAndBlade" })
                foreach (FieldInfo f in Type.GetType(table, true).GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
                    if (f.FieldType.IsInterface && f.GetValue(null) == null) f.SetValue(null, new Engine(f.FieldType).GetTransparentProxy());
        }

        public override IMessage Invoke(IMessage msg)
        {
            var call = (IMethodCallMessage)msg;
            object[] a = call.Args;
            Type gives = ((MethodInfo)call.MethodBase).ReturnType;
            string name = _part + "." + call.MethodName;
            try
            {
                object back = null;
                if (Known.TryGetValue(name, out Func<object[], object> answer)) back = answer(a);
                if (back == null && gives.IsValueType && gives != typeof(void)) back = Activator.CreateInstance(gives);
                return new ReturnMessage(back, a, a.Length, call.LogicalCallContext, call);
            }
            catch (Exception e) { return new ReturnMessage(e, call); }
        }
    }
}
