using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using BannerlordAgents;
using BannerlordAgents.Battle;
using HarmonyLib;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using Path = System.IO.Path;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// "End only the order it happened in." Our own code fails while my lieutenant has orders running: which of them end, what my men do then, what I read, and when it is too much for one battle
        /// (battle-lieutenant.our-error, .our-error-all, .our-errors-most, .our-error-men, .stop). On the game's own types, with the bench of my formations and my small castle: a call of the game's that our code makes for
        /// one formation or one machine throws. Written from the entries and the contracts alone.
        /// </summary>
        private static void OneOrderEndsUnitTests(string root)
        {
            AppDomain own = AppDomain.CreateDomain("one order ends", null, AppDomain.CurrentDomain.SetupInformation);
            try
            {
                var bench = (MyFormationsUnit)own.CreateInstanceAndUnwrap(typeof(MyFormationsUnit).Assembly.FullName, typeof(MyFormationsUnit).FullName);
                foreach (string line in bench.RunEnds(Path.Combine(root, "one-order-ends"))) Check(line[0] == '+', line.Substring(1));
            }
            finally { AppDomain.Unload(own); }
        }
    }

    internal sealed partial class MyFormationsUnit
    {
        public string[] RunEnds(string dir)
        {
            InstalledGame.Find();
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            GoEnds(dir);
            return _lines.ToArray();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void GoEnds(string dir)
        {
            try { new Field(Check, dir).RunEnds(); }
            catch (Exception e) { Check(false, "contract: errors of ours could be tried on the game's own types (" + (e.InnerException ?? e).ToString().Replace("\r\n", " | ") + ")"); }
        }

        /// <summary>The same thing asked of several formations or battles: one check, which names each that fails it.</summary>
        private sealed class Tally
        {
            private readonly List<string> _rules = new List<string>();
            private readonly Dictionary<string, List<string>> _wrong = new Dictionary<string, List<string>>();
            private readonly Dictionary<string, string> _found = new Dictionary<string, string>();
            public void Must(string rule, bool ok, string found)
            {
                if (!_wrong.ContainsKey(rule)) { _rules.Add(rule); _wrong[rule] = new List<string>(); }
                if (!ok) _wrong[rule].Add(found);
                _found[rule] = found;
            }
            public void Say(Action<bool, string> check)
            {
                foreach (string r in _rules) check(_wrong[r].Count == 0, r + " (" + (_wrong[r].Count == 0 ? _found[r] : _wrong[r].Count + " wrong: " + string.Join(" | ", _wrong[r].Take(4))) + ")");
            }
        }

        private sealed partial class Field
        {
            // ---------- a call of the game's breaks ----------

            private static Func<object, string, bool> _fails;                        // whose call, and which; null: nothing breaks
            private static int _times, _failed;                                      // it will break so many times yet; it has so many times
            private static bool _step, _inFail, _loud;                               // only what our code calls while a frame runs or words of mine come in; _loud: also while my hand gives an order
            private static readonly List<double> FailedAt = new List<double>();
            private int _minute = 600;                                               // frames

            // Something of my own can stand in the place of what is tested, to show that these checks can pass and that they notice what is wrong. Without it these four are nothing.
            partial void Caught(object who, string call, ref bool instead);
            partial void EndsEachFrame();
            partial void Heeds(string json, ref MySideTaken taken);
            partial void Begun();

            private static readonly string[] Setters = { "SetMovementOrder", "SetPositioning", "SetFacingOrder", "SetFormOrder", "SetArrangementOrder", "SetFiringOrder", "SetTargetFormation", "JoinDetachment", "LeaveDetachment" };
            private const string Read = "get_IsAIControlled";                        // our code reads this at every frame of those who have an order, and of nobody else
            private static readonly string[] EngineCalls = { "AimAtThreat", "AimAtRotation", "CanShootAtPoint", "CanShootAtAgent", "CanShootAtThreat", "CanShootAtBox", "CanShootAtTarget", "GetTargetReleaseAngle", "GetEstimatedTargetMovementVector", "Shoot", "AiRequestsShoot", "get_PilotAgent" };

            private static bool Fail(object __instance, MethodBase __originalMethod)
            {
                if (!_step || _quiet && !_loud || _inFail || _times <= 0 || _fails == null || _now == null) return true;
                bool instead = false;
                _inFail = true;
                try
                {
                    if (!_fails(__instance, __originalMethod.Name)) return true;
                    _times--; _failed++;
                    FailedAt.Add(_now._lieutenant.T);
                    foreach (string g in _now._lieutenant.Given ?? new List<string>()) _now._letGo[g] = 2;   // he may still tell them to stand where they are
                    _now.Caught(__instance, __originalMethod.Name, ref instead);
                }
                finally { _inFail = false; }
                if (instead) return false;
                throw new InvalidOperationException("made up by the check: " + __originalMethod.Name + " fails");
            }
            private static void AlsoHears(MyTold __0) { if (__0 != null && !Heard.Contains(__0)) Heard.Add(__0); }
            private static void SaysSo(string __0) { if (__0 != null) Heard.Add(new MyTold { Kind = "said", Text = __0 }); }

            private static bool _prepared;
            private void Prepare()
            {
                if (_prepared) return;
                _prepared = true;
                Set(typeof(Mission), "_current", Bare<Mission>());
                Engine();
                var h = new Harmony("smoketest.one-order-ends");
                h.Patch(AccessTools.Method(typeof(BattleMyMen), "Told"), postfix: new HarmonyMethod(typeof(Field).GetMethod("Hears", All)));
                foreach (var (name, with) in new[] { ("Told", "AlsoHears"), ("Say", "SaysSo") })   // should a line come to me by another way
                    foreach (MethodInfo m in typeof(LieutenantBattle).GetMethods(All | BindingFlags.DeclaredOnly).Where(x => x.Name == name && x.GetParameters().Length == 1))
                        try { h.Patch(m, prefix: new HarmonyMethod(typeof(Field).GetMethod(with, All))); } catch (Exception) { }
                void Breakable(Type t, IEnumerable<string> calls)
                {
                    foreach (MethodInfo m in t.GetMethods(All | BindingFlags.DeclaredOnly).Where(x => calls.Contains(x.Name) && !x.IsAbstract && !x.IsStatic && !x.IsGenericMethodDefinition))
                        h.Patch(m, prefix: new HarmonyMethod(typeof(Field).GetMethod("Fail", All)) { priority = Priority.First });
                }
                Breakable(typeof(Formation), Setters.Concat(new[] { Read, "get_OrderPosition", Seen }));
                foreach (Type t in new[] { typeof(UsableMachine), typeof(SiegeWeapon), typeof(RangedSiegeWeapon), typeof(Ballista), typeof(BatteringRam), typeof(SiegeTower) }) Breakable(t, EngineCalls.Concat(new[] { "SetAI", "SetForcedUse" }));
                Breakable(typeof(Agent), new[] { "set_Formation" });
                NoScripts();
                Listen();
            }

            /// <summary>From now on these calls break for this one, so many times.</summary>
            private static void Breaks(object who, int times, params string[] calls) => BreaksAt(times, (o, call) => ReferenceEquals(o, who) && calls.Contains(call));
            private static void BreaksAt(int times, Func<object, string, bool> which) { _failed = 0; FailedAt.Clear(); _times = times; _fails = which; }
            private static void NothingBreaks() { _times = 0; _fails = null; }
            private const string Seen = "get_CurrentPosition";                       // our code asks this of every formation as it looks at the field, whether an order is for them or not
            /// <summary>What our code looks at for the whole field and for no order: where their archers are.</summary>
            private void BreaksOutside(int times = 1) => Breaks(_theirs.GetFormation(R), times, Seen);
            private void UntilItFails(int most = 150) { for (int i = 0; i < most && _failed == 0; i++) Step(); }
            private static string Came(int want = 1) => _failed == want ? "" : _failed == 0 ? "nothing failed; " : "failed " + _failed + " times; ";

            // ---------- my words, frames, and what I read ----------

            private Exception _intoTheTalk;                                          // what Take has thrown at the talk, which calls it
            private void Step(int n = 1)
            {
                for (; n > 0; n--)
                {
                    _step = true;
                    try { Frames(1); } finally { _step = false; }
                    EndsEachFrame();
                }
            }
            private MySideTaken Word(string json)
            {
                MySideTaken t = null;
                Heeds(json, ref t);
                if (t != null) return t;
                _step = true;
                try { t = Give(json); }
                catch (Exception e) { _intoTheTalk = _intoTheTalk ?? e; t = new MySideTaken { Given = new List<string>(), Refused = new List<string>() }; }
                finally { _step = false; }
                EndsEachFrame();
                return t;
            }
            private void Afresh(Action begins)
            {
                NothingBreaks(); _failed = 0; _loud = false; _step = false;
                begins();
                Heard.Clear(); Calls.Clear();
                _intoTheTalk = null;
                Begun();
            }
            private void EndsInTheOpen(bool fight = true) => Afresh(() =>
            {
                _machines = false; _holds = false;
                NoEngine.Things.Clear(); NoEngine.Men.Clear(); NoEngine.Ground = null;
                Set(typeof(TeamAISiegeComponent), "SiegeLanes", null);
                Army(fight);
            });
            private void EndsAtTheCastle(bool storming = true) => Afresh(() => Siege(storming));

            private static readonly Regex OfOurs = new Regex(@"\bours?\b", RegexOptions.IgnoreCase), AFault = new Regex(@"\b(code|errors?|faults?|fail\w*|mistakes?|bugs?|broke\w*|breaks?)\b", RegexOptions.IgnoreCase);
            /// <summary>It says that the fault is ours, in whatever words.</summary>
            private static bool Blames(string s) => s != null && OfOurs.IsMatch(s) && AFault.IsMatch(s);
            private static bool Names(string s, string n) => s != null && n != null && Regex.IsMatch(s, @"(?<!\w)(?<!their )" + Regex.Escape(n) + @"(?!\w|\s*\d)", RegexOptions.IgnoreCase);
            /// <summary>It says in words that no more orders are given in this battle.</summary>
            private static bool SaysNoMore(string s) => s != null && Regex.IsMatch(s, @"\bbattle\b", RegexOptions.IgnoreCase) && Regex.IsMatch(s, @"\b(no|not|none|nothing|never|nobody)\b|n't\b", RegexOptions.IgnoreCase) && Regex.IsMatch(s, @"\b(orders?|ordered|gives?|given|takes?|taken)\b", RegexOptions.IgnoreCase);
            private List<MyTold> Blamed() => Heard.Where(t => Blames(t.Text)).ToList();
            /// <summary>Lines about none in particular that something of the code has failed. Whose fault it is, the entry asks only of the line about one order.</summary>
            private List<MyTold> ForAll() => Heard.Where(t => t.Formation == null && t.Text != null && AFault.IsMatch(t.Text)).ToList();
            private bool Lone(string n, IEnumerable<string> others) { List<MyTold> b = Blamed(); return b.Count == 1 && Names(b[0].Text, n) && !others.Any(o => Names(b[0].Text, o)); }

            private static FormationClass[] Four => new[] { FormationClass.Infantry, FormationClass.Ranged, FormationClass.Cavalry, FormationClass.HeavyInfantry };
            private static float RowOf(FormationClass k) => k == FormationClass.Infantry ? 0 : k == FormationClass.Ranged ? 60 : k == FormationClass.Cavalry ? 120 : 180;
            /// <summary>The lieutenant has this one.</summary>
            private bool Leads(FormationClass k) => _lieutenant.Given.Contains(N(k));
            private bool Charges(FormationClass k) => Does(F(k)).StartsWith("Charge");
            private string DoesAll() => string.Join(", ", Four.Select(k => N(k) + " " + Does(F(k))));
            private string OnTheMap(float x, float y) { double[] p = _lieutenant.Frame.FromMap(x, y); return "[" + N0(p[0]) + ", " + N0(p[1]) + "]"; }
            private const string ToCharge = "'do': 'charge'";
            private string ToHold(FormationClass k) => "'do': 'rules', 'order': 'hold a place', 'at': " + Here(k);
            private string ThenCharge(FormationClass k) => "'do': 'go', 'at': " + Here(k) + ", 'then': {'do': 'charge'}";
            private void TheirsNear(FormationClass k) { Vec2 at = F(k).CurrentPosition; TheirsTo(at.x + 15, at.y); }
            private void UntilTheyCharge(FormationClass k, int most = 300) { for (int i = 0; i < most && !Charges(k); i++) Step(); }
            private readonly Dictionary<FormationClass, Vec2[]> _stood = new Dictionary<FormationClass, Vec2[]>();
            /// <summary>They were sent to the place where they stand; now they are far from it, and still on their way.</summary>
            private void TheyLeave(FormationClass k)
            {
                Agent[] men = MenOf(F(k)).ToArray();
                _stood[k] = men.Select(a => a.Position.AsVec2).ToArray();
                Quietly(() => { for (int i = 0; i < men.Length; i++) PutAt(men[i], 300 + i, 300); F(k).OnUnitAddedOrRemoved(); });
            }
            /// <summary>How fast the game takes them to be. It reckons that from their middle, and here only when somebody looks after the formation.</summary>
            private float SpeedOf(FormationClass k) { object v = typeof(Formation).GetProperty("CachedCurrentVelocity", All)?.GetValue(F(k)); return v is Vec2 a ? a.Length : v is Vec3 b ? b.Length : -1; }
            /// <summary>They are back where they stood, and come to rest there: a march is over only then (battle-orders.go-ends). Their middle has just leapt hundreds of metres, so the game must reckon their speed anew while they stand.</summary>
            private void TheyArrive(FormationClass k)
            {
                Agent[] men = MenOf(F(k)).ToArray();
                Quietly(() => { for (int i = 0; i < men.Length; i++) PutAt(men[i], _stood[k][i].x, _stood[k][i].y); F(k).OnUnitAddedOrRemoved(); });
                for (int i = 0; i < 3 || i < 30 && SpeedOf(k) > 0.1f; i++) { Step(); Quietly(() => F(k).OnUnitAddedOrRemoved()); }
                if (SpeedOf(k) > 0.1f) Quietly(() => Set(F(k), "CachedCurrentVelocity", Vec2.Zero));
            }
            private string AiHas()
            {
                List<string> on = Calls.Where(AiOn).Concat(Four.Concat(new[] { FormationClass.Bodyguard }).Where(k => F(k).CountOfUnits > 0 && F(k).IsAIControlled).Select(k => N(k) + " are the AI's")).ToList();
                return on.Count == 0 ? null : All0(on);
            }
            private string GotOut() => _out != null ? "into the game: " + _out.GetType().Name + ": " + _out.Message : _intoTheTalk != null ? "out of Take into the talk: " + _intoTheTalk.GetType().Name + ": " + _intoTheTalk.Message : null;
            /// <summary>What must hold after every failure, whatever else it ended.</summary>
            private void Harmless(string where)
            {
                _check(AiHas() == null, "battle-lieutenant.no-ai: " + where + ": the game's AI is switched on for nobody (" + (AiHas() ?? "nobody") + ")");
                _check(_touched.Count == 0, "battle-lieutenant.whose-men: " + where + ": no formation is touched that it doesn't have (" + All0(_touched) + "; " + Has() + ")");
                _check(GotOut() == null, "contract, the parts of a battle: " + where + ": our error stays inside, it gets neither into the game nor into the talk (" + (GotOut() ?? "none") + ")");
            }

            private void Part(Action part)
            {
                try { part(); }
                catch (Exception e) { _check(false, "contract: " + part.Method.Name + " ran to its end without an exception (" + (e.InnerException ?? e).ToString().Replace("\r\n", " | ") + ")"); }
                finally { NothingBreaks(); _step = false; _loud = false; Reach = null; }
            }
            private Action[] EndsParts => new Action[] { TheNextOrderComes, AtEachMoment, StandOrGoOn, StillHears, OutsideAnyOrder, LookedAtWithoutAnOrder, InsideTake, TooOften, EachBattleAnew, OnlyFailuresCount, InOneFrame, AgainAndAgain, WithMyHand, OnceDecided, AsTheFightBegins, SetDownBefore, WhileMenGoOver, TheGuardsOnce, MyOwnStop, AnyBattle,
                TheWallStaysTheirs, FromTheLadder, AtTheMachines, AtTheEngines, InTheEnginesTurn };

            public void RunEnds()
            {
                Prepare();
                foreach (Action part in EndsParts) Part(part);
                _now = null;
            }

            /// <summary>The stage itself, with nothing that fails: whoever is still on the way goes on, and what is to come next comes once they stand at their place and have come to rest. Without this no check about a next order would say anything.</summary>
            private void TheNextOrderComes()
            {
                foreach (FormationClass k in Four)
                {
                    EndsInTheOpen();
                    Word(Orders(Order(k, ThenCharge(k))));
                    TheyLeave(k);
                    Step(100);
                    string far = Does(F(k));
                    bool waits = far == "Move" && Leads(k);
                    _check(waits, "battle-orders.go-ends: nothing fails: " + N(k) + " are to march and then to charge, and are still far from their place: they go on marching (" + far + "; " + Has() + ")");
                    TheyArrive(k);
                    float speed = SpeedOf(k);
                    UntilTheyCharge(k);
                    _check(waits && Charges(k) && Leads(k), "battle-orders.go-ends: nothing fails: " + N(k) + " stand at their place and have come to rest: what was to come next comes (" + Does(F(k)) + ", " + N0(speed) + " m/s; " + Has() + "; since " + All0(_lieutenant.Since()) + ")");
                }
            }

            // ---------- one order, and only that one ----------

            /// <summary>One way for an order to break: which order, which call of the game's, and when.</summary>
            private sealed class Break
            {
                public string When, Call, Men;                  // Men: what they do then. before: as before the order; stand: where they are; else the game's name for it; null: not asked
                public Func<FormationClass, string> Order;
                public int Wait = -1;                           // frames until it is to break; -1: from the start
                public Action<FormationClass> Brings;           // what makes our code call it
            }
            private Break[] Moments() => new[]
            {
                new Break { When = "as an order is given", Order = k => ToCharge, Call = "SetMovementOrder", Men = "before" },
                new Break { When = "in the middle of giving a march with its shape and width", Order = k => "'do': 'go', 'at': " + OnTheMap(-60, RowOf(k)) + ", 'face': 'enemy', 'width': 12, 'shape': 'loose', 'shoot': false", Call = "SetFormOrder" },
                new Break { When = "half a minute after an order was given", Order = k => ToCharge, Call = Read, Wait = 300, Men = "Charge" },
                new Break { When = "as its next order comes", Order = ThenCharge, Call = "SetMovementOrder", Wait = 20, Brings = TheyArrive, Men = "Move" },
                new Break { When = "as a written order goes on to its next step", Order = ToHold, Call = "SetMovementOrder", Wait = 50, Brings = TheirsNear, Men = "stand" },
                new Break { When = "while a written order runs", Order = ToHold, Call = Read, Wait = 50, Men = "stand" },
                new Break { When = "as it only looks at a formation that is under an order", Order = k => ToCharge, Call = Seen, Wait = 50, Men = "Charge" },
                new Break { When = "as it only looks at a formation that is under a written order", Order = ToHold, Call = Seen, Wait = 50, Men = "stand" }
            };

            /// <summary>Four formations have an order each, given with the same words. One order breaks, that of the first, the second, the third or the last of them. The other three: one charges, one marches and is to charge then, one holds its place by a written order.</summary>
            private void AtEachMoment()
            {
                foreach (Break b in Moments())
                {
                    var t = new Tally();
                    foreach (FormationClass k in Four) OneBreaks(b, k, t);
                    t.Say(_check);
                }
            }

            private void OneBreaks(Break b, FormationClass k, Tally t)
            {
                EndsInTheOpen();
                FormationClass[] rest = Four.Where(x => x != k).ToArray();
                FormationClass charges = rest[0], marches = rest[1], holds = rest[2];
                string n = N(k), did = Does(F(k)), error = "battle-lieutenant.our-error: our code fails " + b.When + ": ";
                Vec2 at = F(k).CurrentPosition;
                string words = Orders(Four.Select(x => Order(x, x == k ? b.Order(k) : x == charges ? ToCharge : x == marches ? ThenCharge(x) : ToHold(x))).ToArray());
                if (b.Wait < 0) Breaks(F(k), 1, b.Call);
                Word(words);
                TheyLeave(marches);
                if (b.Men == "Move") TheyLeave(k);
                if (b.Wait >= 0)
                {
                    Step(b.Wait);
                    Breaks(F(k), 1, b.Call);
                    b.Brings?.Invoke(k);
                }
                UntilItFails();
                Step(10);
                bool failed = _failed == 1;
                string came = n + ": " + Came();
                t.Must(error + "that formation is mine again", failed && !Leads(k), came + Has());
                t.Must(error + "the other three keep their orders", failed && rest.All(Leads) && Charges(charges) && Does(F(marches)) == "Move" && Does(F(holds)) == "Move", came + Has() + "; " + DoesAll());
                t.Must(error + "one line names that formation, no other, and says that the fault is ours", failed && Lone(n, rest.Select(N)), came + Lines());
                List<MyTold> line = Blamed();
                t.Must("contract, what I am told: our code fails " + b.When + ": the line is of the kind \"broken\" and belongs to that formation", failed && line.Count == 1 && line[0].Kind == "broken" && line[0].Formation == n, came + string.Join(" / ", line.Select(l => l.Kind + ", " + (l.Formation ?? "about none"))));
                if (b.Men != null)
                {
                    string does = Does(F(k));
                    float off = F(k).OrderPosition.Distance(at);
                    bool right = b.Men == "stand" ? (does == "Move" || does == "Stop") && off < 10 : b.Men == "before" ? does == did : does.StartsWith(b.Men);
                    t.Must("battle-lieutenant.our-error-men: our code fails " + b.When + ": " + (b.Men == "stand" ? "that order goes on by itself, so they stand where they are" : "they keep the last one they were told"), failed && right, came + does + (b.Men == "stand" ? ", " + N0(off) + " m from where they were" : b.Men == "before" ? ", before it " + did : ""));
                }
                string ai = AiHas();
                Calls.Clear();
                Step(_minute);
                t.Must(error + "a minute later the others still have theirs", failed && rest.All(Leads) && Charges(charges), came + Has() + "; " + DoesAll());
                t.Must("battle-lieutenant.whose-men: our code fails " + b.When + ": nothing more is done with that formation", failed && On(k).Count == 0, came + All0(On(k)));
                TheyArrive(marches);
                UntilTheyCharge(marches);
                t.Must(error + "what another was to do next comes when it has arrived", failed && Leads(marches) && Charges(marches), came + N(marches) + " " + Does(F(marches)) + ", " + N0(SpeedOf(marches)) + " m/s; " + Has());
                TheirsNear(holds);
                UntilTheyCharge(holds);
                t.Must(error + "another's written order goes on by itself, and goes at an enemy who comes near", failed && Leads(holds) && Charges(holds), came + N(holds) + " " + Does(F(holds)) + "; " + Has());
                ai = ai ?? AiHas();
                Calls.Clear();
                MySideTaken taken = Word(Orders(Order(k, "'do': 'fall back'"), Order(charges, "'do': 'fall back'")));
                Step(20);
                bool both = new[] { k, charges }.All(x => Leads(x) && On(x).Any(c => c.Contains("SetMovementOrder")) && Does(F(x)) == "FallBack");
                t.Must(error + "it takes my next words, for that formation too", failed && taken.Any && taken.Refused.Count == 0 && both, came + "refused " + All0(taken.Refused) + "; " + DoesAll() + "; " + Has());
                t.Must("battle-lieutenant.no-ai: our code fails " + b.When + ": the game's AI is switched on for nobody", failed && (ai ?? AiHas()) == null, came + (ai ?? AiHas() ?? "nobody"));
                t.Must("battle-lieutenant.whose-men: our code fails " + b.When + ": no formation is touched that it doesn't have", failed && _touched.Count == 0, came + All0(_touched));
                t.Must("contract, the parts of a battle: our code fails " + b.When + ": our error stays inside, it gets neither into the game nor into the talk", failed && GotOut() == null, came + (GotOut() ?? "none"));
            }

            /// <summary>The same failure, in the middle of a charge: one of them charges because I said so, the other because its written order has gone at an enemy who came near.</summary>
            private void StandOrGoOn()
            {
                EndsInTheOpen();
                Vec2 at = F(R).CurrentPosition;
                Word(Orders(Order(R, ToHold(R)), Order(C, ToCharge), Order(I, ToCharge)));
                Step(50);
                TheirsNear(R);
                UntilTheyCharge(R);
                bool both = Charges(R) && Charges(C) && Leads(R) && Leads(C);
                Breaks(F(R), 1, Read);
                UntilItFails(); Step(10);
                string does = Does(F(R)), came = Came();
                float off = F(R).OrderPosition.Distance(at);
                Calls.Clear();
                Step(200);
                _check(both && came == "" && (does == "Move" || does == "Stop") && off < 10 && Does(F(R)) == does && On(R).Count == 0, "battle-lieutenant.our-error-men: a written order has them charge as our code fails: they stop and stand where they are, and it goes on no more (" + (both ? "" : "they didn't charge; ") + came + does + ", " + N0(off) + " m from their place; " + All0(On(R)) + ")");
                Breaks(F(C), 1, Read);
                UntilItFails(); Step(10);
                _check(both && _failed == 1 && Charges(C) && !Leads(C), "battle-lieutenant.our-error-men: I had them charge, and our code fails: they are mine and charge on (" + Came() + Does(F(C)) + "; " + Has() + ")");
                _check(both && Leads(I) && Charges(I), "battle-lieutenant.our-error: two orders have ended so, one after the other: the third goes on (" + Does(F(I)) + "; " + Has() + ")");
                Harmless("a failure in the middle of a charge");
            }

            private void StillHears()
            {
                EndsInTheOpen();
                int Sent() { try { return ((IMySide)_lieutenant).Send(new BattleWake { Kind = "words", Asks = "answer" }); } catch (Exception e) { _out = _out ?? e; return -1; } }
                int first = Sent();
                Word("{'say': 'I will', 'orders': [" + Order(R, ToCharge) + ", " + Order(C, ToCharge) + "], 'take': ['" + N(H) + "'], 'tell': [{'when': 'men(\\\"infantry\\\") <= 17', 'say': 'three of yours have fallen'}]}");
                Step(20);
                _lieutenant.Since();
                Heard.Clear();
                Breaks(F(R), 1, Read);
                UntilItFails(); Step(10);
                int second = Sent();
                List<string> since = _lieutenant.Since();
                List<MyTold> line = Blamed();
                _check(_failed == 1 && first > 0 && second > first && _lieutenant.Level == MyLevel.Orders && _lieutenant.There && _lieutenant.Fight && !_lieutenant.Over && GotOut() == null, "battle-lieutenant.our-error: one order has ended by our fault: my next words still go out to it, and it may still order (" + Came() + "message " + first + ", then " + second + "; level " + _lieutenant.Level + ", over " + _lieutenant.Over + ")");
                _check(_failed == 1 && Leads(H) && Leads(C), "battle-lieutenant.our-error: one order has ended by our fault: a formation I gave it without an order stays with it, like those with one (" + Came() + Has() + ")");
                _check(_failed == 1 && since.Any(l => Names(l, N(R))) && !since.Any(l => Names(l, N(C))), "contract, what became of its orders: it is told itself that this order is over, and of no other (" + Came() + All0(since) + ")");
                _check(_failed == 1 && line.Count == 1 && line[0].Formation == N(R) && line[0].Kind == "broken", "contract, what I am told: the line belongs to that formation, and its kind is that of something I ordered that has broken down (" + Came() + string.Join(" / ", line.Select(l => l.Kind + ", " + (l.Formation ?? "about none") + ": " + l.Text)) + ")");
                foreach (Agent a in MenOf(F(I)).Take(3).ToList()) Dies(a);
                Step(20);
                _check(_failed == 1 && Heard.Count(l => l.Kind == "asked" && l.Text.Contains("three of yours have fallen")) == 1, "battle-lieutenant.our-error: what I wanted to be told of is none of that order: I am still told when it comes true (" + Came() + Lines() + ")");
                Harmless("one order has ended by our fault, and I go on talking to it");
            }

            // ---------- all of them ----------

            private void OutsideAnyOrder()
            {
                EndsInTheOpen();
                Vec2 at = F(R).CurrentPosition;
                Word("{'say': 'yes', 'orders': [" + string.Join(", ", Order(R, ToHold(R)), Order(C, ToCharge), Order(I, ThenCharge(I))) + "], 'tell': [{'when': 'men(\\\"infantry\\\") <= 17', 'say': 'three of yours have fallen'}]}");
                TheyLeave(I);
                Step(50);
                TheirsNear(R);
                UntilTheyCharge(R);
                bool ready = Charges(R) && _lieutenant.Given.Count == 3;
                Heard.Clear();
                BreaksOutside();
                UntilItFails(); Step(5);
                string came = Came();
                ready = ready && came == "";
                _check(ready && _lieutenant.Given.Count == 0, "battle-lieutenant.our-error-all: our code fails as it looks at the field, for no order in particular: all of them end, and the formations are mine (" + came + Has() + ")");
                _check(ready && ForAll().Count == 1, "battle-lieutenant.our-error-all: a line says so, one and not one for each formation (" + came + Lines() + ")");
                string archers = Does(F(R));
                float off = F(R).OrderPosition.Distance(at);
                _check(ready && Charges(C) && Does(F(I)) == "Move", "battle-lieutenant.our-error-men: those under a plain order keep the last one they were told (" + came + DoesAll() + ")");
                _check(ready && (archers == "Move" || archers == "Stop") && off < 10, "battle-lieutenant.our-error-men: those whom a written order had charge stand where they are (" + came + archers + ", " + N0(off) + " m from their place)");
                Calls.Clear();
                TheyArrive(I);
                Step(_minute);
                _check(ready && Calls.Count == 0, "battle-lieutenant.our-error-all: a minute later nothing more of it has come, neither the next order of those who have arrived nor a step of the written one (" + All0(Calls) + "; " + DoesAll() + ")");
                MySideTaken t = Word(Orders(Order(R, "'do': 'fall back'"), Order(C, "'do': 'fall back'")));
                Step(20);
                _check(ready && t.Any && Leads(R) && Leads(C) && Does(F(R)) == "FallBack" && Does(F(C)) == "FallBack", "battle-lieutenant.our-error-all: that was the first failure of this battle: it takes my next words (refused " + All0(t.Refused) + "; " + DoesAll() + "; " + Has() + ")");
                foreach (Agent a in MenOf(F(I)).Take(3).ToList()) Dies(a);
                Step(20);
                _check(ready && !Heard.Any(l => l.Kind == "asked"), "contract, whose men: all orders have ended by our fault: what I wanted to be told of has gone with them (" + Lines() + ")");
                Harmless("a failure outside any one order");
                // it fails at every look from now on
                EndsInTheOpen();
                Word(Orders(Order(R, ToCharge)));
                Step(10);
                Heard.Clear();
                BreaksOutside(int.MaxValue);
                Step(300);
                _check(_failed > 0 && _lieutenant.Given.Count == 0 && ForAll().Count >= 1 && ForAll().Count <= 3 && GotOut() == null, "battle-lieutenant.our-error-all: half a minute long our code fails at every look: all orders are over, no error gets out, and I don't read of it again and again (" + (_failed == 0 ? "nothing failed; " : "") + ForAll().Count + " lines: " + Lines() + "; " + Has() + ")");
            }

            /// <summary>What fails as our code looks at a formation belongs to that formation's order, when it is under one (AtEachMoment). At one that is under none it is outside every order, also when I have only given it to my lieutenant: that is no order that could fail.</summary>
            private void LookedAtWithoutAnOrder()
            {
                foreach (var (whose, k) in new[] { ("a formation it never had", FormationClass.Ranged), ("my bodyguards", FormationClass.Bodyguard), ("a formation my hand has taken back", FormationClass.Ranged), ("a formation whose order has ended by our fault", FormationClass.Ranged), ("a formation I only gave it", FormationClass.Ranged) })
                {
                    EndsInTheOpen();
                    bool hand = whose.EndsWith("back"), fault = whose.EndsWith("fault"), given = whose.EndsWith("gave it");
                    Word(hand || fault ? Orders(Order(R, ToCharge), Order(C, ToCharge), Order(H, ToHold(H))) : Orders(Order(C, ToCharge), Order(H, ToHold(H))));
                    Step(20);
                    if (given) { Word("{'say': 'yours', 'take': ['" + N(k) + "']}"); Step(5); }
                    if (hand) { Hand(OrderType.StandYourGround, R); Step(5); }
                    if (fault) { Breaks(F(R), 1, Read); UntilItFails(); Step(5); }
                    bool ready = Leads(k) == given && Leads(C) && Leads(H);
                    Heard.Clear();
                    Breaks(F(k), 1, Seen);
                    UntilItFails(); Step(5);
                    ready = ready && _failed == 1;
                    string where = "our code fails as it looks at " + whose + ": ", came = (ready ? "" : "it wasn't so; ") + Came() + Has();
                    _check(ready && _lieutenant.Given.Count == 0, "battle-lieutenant.our-error-all: " + where + "that is outside every order, so all of them end (" + came + ")");
                    _check(ready && ForAll().Count == 1, "battle-lieutenant.our-error-all: " + where + "a line says so, one about all of them (" + came + "; " + Lines() + ")");
                    _check(ready && Charges(C) && (Does(F(H)) == "Move" || Does(F(H)) == "Stop"), "battle-lieutenant.our-error-men: " + where + "those under a plain order keep it, those under a written one stand (" + came + "; " + DoesAll() + ")");
                    MySideTaken t = Word(Orders(Order(C, "'do': 'fall back'")));
                    Step(20);
                    _check(ready && t.Any && Leads(C) && Does(F(C)) == "FallBack", "battle-lieutenant.our-errors-most: " + where + "it hasn't been too often yet, my next words are taken (refused " + All0(t.Refused) + "; " + DoesAll() + "; " + Has() + ")");
                    Harmless(where.TrimEnd(' ', ':'));
                    if (!given) continue;
                    EndsInTheOpen();
                    bool two = FailsOnce(R) && FailsOnce(C);      // with the one before these would be three
                    t = Word(Orders(Order(H, ToCharge)));
                    Step(20);
                    _check(ready && two && t.Any && Leads(H) && Charges(H), "battle-lieutenant.our-errors-most: " + where + "the next battle begins anew, and after two failures there it still takes my orders (" + (ready ? "" : "it wasn't so before; ") + (two ? "" : "two didn't fail as they should; ") + "refused " + All0(t.Refused) + "; " + DoesAll() + "; " + Has() + ")");
                }
            }

            /// <summary>As my words come in our code looks at the field, too. What fails there never gets out into the talk, which waits for what has been taken.</summary>
            private void InsideTake()
            {
                foreach (bool under in new[] { true, false })
                {
                    EndsInTheOpen();
                    Word(Orders(Order(R, ToCharge), Order(C, ToCharge)));
                    Step(20);
                    bool ready = Leads(R) && Leads(C);
                    Heard.Clear();
                    if (under) Breaks(F(R), 1, Seen); else BreaksOutside();
                    MySideTaken t = Word(Orders(Order(H, ToCharge)));
                    ready = ready && _failed == 1;
                    string where = "our code fails as my next words come in, at " + (under ? "the archers, who are under an order" : "the enemy's archers") + ": ";
                    NothingBreaks();
                    Step(20);
                    string came = (ready ? "" : "it wasn't so; ") + Came() + "refused " + All0(t.Refused) + "; " + Has() + "; " + Lines();
                    _check(ready && GotOut() == null, "contract, the parts of a battle: " + where + "the talk hears what has been taken, and gets no error (" + came + "; " + (GotOut() ?? "none") + ")");
                    if (under)
                    {
                        _check(ready && !Leads(R) && Leads(C) && Charges(C), "battle-lieutenant.our-error: " + where + "only their order ends, the cavalry's goes on (" + came + ")");
                        _check(ready && (Leads(H) ? t.Any && Charges(H) : t.Refused.Any(l => !string.IsNullOrWhiteSpace(l))), "contract, what is taken: " + where + "these words are carried out, or refused with a line that says why (" + came + "; " + DoesAll() + ")");
                    }
                    else
                    {
                        _check(ready && !Leads(R) && !Leads(C), "battle-lieutenant.our-error-all: " + where + "both orders that ran have ended (" + came + ")");
                        _check(ready && ForAll().Count == 1, "battle-lieutenant.our-error-all: " + where + "a line says so (" + came + ")");
                    }
                    Harmless(where.TrimEnd(' ', ':'));
                }
            }

            private void TooOften()
            {
                foreach (string how in new[] { "of the same formation, ordered anew each time", "of three formations", "two in orders and one outside them", "two outside any order and one in an order" })
                {
                    EndsInTheOpen();
                    string where = "three failures in one battle, " + how + ": ";
                    var steps = new List<string>();
                    bool right = true;
                    for (int i = 1; i <= 3; i++)
                    {
                        FormationClass k = how.StartsWith("of the same") ? R : new[] { R, C, H }[i - 1];
                        bool outside = how.StartsWith("two in") ? i == 3 : how.StartsWith("two outside") && i < 3;
                        Word(Orders(Order(k, ToCharge), Order(I, ToCharge)));
                        Step(10);
                        bool had = Leads(k) && Leads(I);
                        Heard.Clear();
                        if (outside) BreaksOutside(); else Breaks(F(k), 1, Read);
                        UntilItFails(30); Step(5);
                        steps.Add((had ? "" : "not given; ") + Came() + Has());
                        if (i < 3) right &= had && _failed == 1 && !Leads(k) && Leads(I) == !outside; else right &= had && _failed == 1;
                    }
                    _check(right, "battle-lieutenant.our-errors-most: " + where + "after the first and after the second it goes on, and takes new orders (" + string.Join(" | ", steps) + ")");
                    _check(right && _lieutenant.Given.Count == 0, "battle-lieutenant.our-error-all: " + where + "with the third all its orders end, that of the infantry too, which had gone well (" + Has() + ")");
                    _check(right && ForAll().Count > 0, "battle-lieutenant.our-error-all: " + where + "a line says so, one about all of them and not only about the last order (" + string.Join(" / ", Heard.Select(l => l.Kind + ", " + (l.Formation ?? "about none") + ": " + l.Text)) + ")");
                    _check(right && Charges(I), "battle-lieutenant.our-error-men: " + where + "the infantry keeps the last one it was told (" + Does(F(I)) + ")");
                    Calls.Clear();
                    MySideTaken t = Word(Orders(Order(I, "'do': 'fall back'"), Order(H, "'do': 'fall back'"))), all = Word("{'say': 'all', 'take': ['all']}");
                    List<string> named = _lieutenant.Given.ToList();
                    Step(100);
                    _check(right && !t.Any && !all.Any && Calls.Count == 0 && _lieutenant.Given.Count == 0, "battle-lieutenant.our-error-all: " + where + "from then on it gives no order in this battle, whatever I say, and takes no formation (" + All0(Calls) + "; " + Has() + ")");
                    _check(right && named.Count == 0, "battle-lieutenant.our-error-all: " + where + "right after such words, too, it has nobody (" + All0(named) + ")");
                    _check(right && t.Refused.Count > 0 && all.Refused.Count > 0, "contract, what is taken: " + where + "my words are refused, those that order as well as those that only give it formations (" + All0(t.Refused) + " / " + All0(all.Refused) + ")");
                    _check(right && t.Refused.Any(SaysNoMore) && all.Refused.Any(SaysNoMore), "contract, what is taken: " + where + "and I read that no more orders are given in this battle (" + All0(t.Refused) + " / " + All0(all.Refused) + ")");
                    Hand(OrderType.StandYourGround, I);
                    Calls.Clear();
                    Step(50);
                    _check(right && !Charges(I) && Calls.Count == 0, "battle-lieutenant.my-hand: " + where + "my own order menu works as ever (" + Does(F(I)) + "; " + All0(Calls) + ")");
                    Harmless(where.TrimEnd(' ', ':'));
                }
            }

            private bool FailsOnce(FormationClass k)
            {
                Word(Orders(Order(k, ToCharge)));
                Step(10);
                if (!Leads(k)) return false;
                Breaks(F(k), 1, Read);
                UntilItFails(30); Step(5);
                return _failed == 1;
            }

            private void EachBattleAnew()
            {
                EndsInTheOpen();
                bool two = FailsOnce(R) && FailsOnce(C);
                EndsInTheOpen();
                bool more = FailsOnce(R) && FailsOnce(C);
                MySideTaken t = Word(Orders(Order(H, ToCharge)));
                Step(20);
                _check(two && more && t.Any && Leads(H) && Charges(H), "battle-lieutenant.our-errors-most: two failures in one battle and two in the next: each battle counts from the beginning, so it still takes my orders (" + (two ? "" : "the first battle went otherwise; ") + (more ? "" : "the second went otherwise; ") + "refused " + All0(t.Refused) + "; " + Has() + ")");
                bool third = FailsOnce(R);
                t = Word(Orders(Order(H, "'do': 'fall back'")));
                Step(10);
                bool shut = !t.Any && _lieutenant.Given.Count == 0;
                EndsInTheOpen();
                t = Word(Orders(Order(H, ToCharge)));
                Step(20);
                _check(third && shut && t.Any && Leads(H) && Charges(H), "battle-lieutenant.our-error-all: it gave no more orders in that battle; in the next one it does again (" + (third && shut ? "" : "it hadn't stopped after the third; ") + "refused " + All0(t.Refused) + "; " + Has() + ")");
            }

            /// <summary>My stops, my hand, orders that can't be given and another mod are no failures of ours.</summary>
            private void OnlyFailuresCount()
            {
                EndsInTheOpen();
                bool two = FailsOnce(R) && FailsOnce(C);
                for (int i = 0; i < 3; i++)
                {
                    Word(Orders(Order(R, ToCharge), Order(C, ToCharge), Order(I, ToCharge), Order(H, "'do': 'charge', 'target': 'nobody of that name'")));
                    Step(10);
                    Hand(OrderType.StandYourGround, R);
                    Quietly(() => F(C).SetMovementOrder(MovementOrder.MovementOrderRetreat));
                    Step(10);
                    StopNow("a key");
                    Step(5);
                }
                MySideTaken t = Word(Orders(Order(R, ToCharge), Order(H, ToCharge)));
                Step(20);
                _check(two && t.Any && Leads(R) && Leads(H) && Charges(R) && Charges(H), "battle-lieutenant.our-errors-most: two failures, and then three times each my stop, my hand, another mod's order and an order nobody could carry out: none of that is a failure of ours, it still takes my orders (" + (two ? "" : "two didn't fail as they should; ") + "refused " + All0(t.Refused) + "; " + DoesAll() + "; " + Has() + ")");
            }

            // ---------- several at once, and again and again ----------

            private void InOneFrame()
            {
                foreach (int many in new[] { 2, 3 })
                {
                    EndsInTheOpen();
                    Word(Orders(Four.Select(k => Order(k, k == I ? ThenCharge(k) : ToCharge)).ToArray()));
                    TheyLeave(I);
                    Step(20);
                    bool ready = Four.All(Leads);
                    var left = new HashSet<object>(new[] { R, C, H }.Take(many).Select(k => (object)F(k)));
                    BreaksAt(99, (o, call) => call == Read && left.Remove(o));
                    Step(10);
                    ready = ready && _failed == many && FailedAt.Distinct().Count() == 1;
                    string came = (ready ? "" : "they didn't fail together: " + _failed + " at " + string.Join("/", FailedAt.Select(x => N0(x))) + "; ") + Has() + "; " + Lines();
                    if (many == 2)
                    {
                        _check(ready && !Leads(R) && !Leads(C) && Leads(I) && Leads(H), "battle-lieutenant.our-error: two orders fail in the same frame: these two end, the other two go on (" + came + ")");
                        _check(ready && Blamed().Any(l => Names(l.Text, N(R))) && Blamed().Any(l => Names(l.Text, N(C))) && Blamed().Count <= 2 && !Blamed().Any(l => Names(l.Text, N(I)) || Names(l.Text, N(H))), "battle-lieutenant.our-error: two orders fail in the same frame: both formations are named, and no other (" + came + ")");
                        Step(_minute);
                        TheyArrive(I);
                        UntilTheyCharge(I);
                        _check(ready && Charges(I) && Leads(I) && Leads(H) && Charges(H), "battle-lieutenant.our-error: two orders have failed in the same frame: a minute later the others still go on, and what was to come next comes (" + DoesAll() + "; " + Has() + ")");
                    }
                    else
                    {
                        _check(ready && _lieutenant.Given.Count == 0, "battle-lieutenant.our-errors-most: three orders fail in the same frame: that is three failures, so the fourth ends with them (" + came + ")");
                        Calls.Clear();
                        MySideTaken t = Word(Orders(Order(I, "'do': 'fall back'")));
                        Step(20);
                        _check(ready && !t.Any && Calls.Count == 0, "battle-lieutenant.our-error-all: three orders have failed in the same frame: it gives no more orders in this battle (" + All0(Calls) + "; refused " + All0(t.Refused) + ")");
                    }
                    Harmless(many + " orders that fail in the same frame");
                }
            }

            /// <summary>Whatever our code asks of this formation breaks, and goes on breaking: also as it tells them to stand where they are.</summary>
            private void AgainAndAgain()
            {
                foreach (var (what, order, wait) in new (string, Func<FormationClass, string>, int)[]
                {
                    ("as a charge is given", k => ToCharge, -1), ("as a march with its shape and width is given", k => "'do': 'go', 'at': " + OnTheMap(-60, RowOf(k)) + ", 'face': 'enemy', 'width': 12, 'shape': 'loose', 'shoot': false", -1),
                    ("while a charge goes on", k => ToCharge, 50), ("as a written order begins", ToHold, -1), ("while a written order runs", ToHold, 50)
                })
                {
                    EndsInTheOpen();
                    string words = Orders(Order(I, ThenCharge(I)), Order(R, order(R)), Order(C, ToCharge), Order(H, ToHold(H)));
                    string[] calls = Setters.Concat(new[] { Read, "get_OrderPosition" }).ToArray();
                    if (wait < 0) Breaks(F(R), int.MaxValue, calls);
                    Word(words);
                    TheyLeave(I);
                    if (wait >= 0) { Step(wait); Breaks(F(R), int.MaxValue, calls); }
                    UntilItFails(); Step(10);
                    bool failed = _failed > 0;
                    string where = "battle-lieutenant.our-error: every call for the archers fails from now on, " + what + ": ", came = (failed ? "failed " + _failed + " times; " : "nothing failed; ") + Has();
                    _check(failed && !Leads(R) && Leads(I) && Leads(C) && Leads(H), where + "it is one order that has failed: that one ends, the other three go on (" + came + ")");
                    _check(failed && Lone(N(R), new[] { N(I), N(C), N(H) }), where + "one line, not one for each time (" + Lines() + ")");
                    Step(_minute);
                    MySideTaken t = Word(Orders(Order(C, "'do': 'fall back'")));
                    Step(20);
                    _check(failed && Leads(I) && Leads(H) && t.Any && Leads(C) && Does(F(C)) == "FallBack", where + "a minute later the others still have theirs, and new words are taken (failed " + _failed + " times; " + DoesAll() + "; refused " + All0(t.Refused) + "; " + Has() + ")");
                    NothingBreaks();
                    Harmless("every call for one formation fails, " + what);
                }
            }

            // ---------- and my own hand ----------

            private void WithMyHand()
            {
                // I am quicker: the order that would have failed never comes
                EndsInTheOpen();
                Breaks(F(R), 1, "SetMovementOrder");
                Word(Orders(Order(R, ToCharge), Order(C, ToCharge)));
                Hand(OrderType.StandYourGround, R);
                string mine = Does(F(R));
                Calls.Clear();
                Step(50);
                _check(_failed == 0 && Blamed().Count == 0 && !Leads(R) && Does(F(R)) == mine && On(R).Count == 0 && Leads(C) && Charges(C), "battle-lieutenant.my-hand: I order the archers myself before their order, which would fail, is given: it isn't given any more, nothing fails, and the cavalry charges (failed " + _failed + " times; " + DoesAll() + "; " + All0(On(R)) + "; " + Lines() + "; " + Has() + ")");
                // it fails, and I take them in that very moment
                foreach (bool written in new[] { false, true })
                {
                    EndsInTheOpen();
                    Word(Orders(Order(R, written ? ToHold(R) : ToCharge), Order(C, ToCharge)));
                    Step(30);
                    Breaks(F(R), 1, Read);
                    UntilItFails();
                    Hand(OrderType.FallBack, R);
                    mine = Does(F(R));
                    Calls.Clear();
                    Step(100);
                    string of = written ? "a written order" : "a charge";
                    _check(_failed == 1 && !Leads(R) && Does(F(R)) == mine && On(R).Count == 0, "battle-lieutenant.my-hand: " + of + " of the archers fails, and I order them myself in the same moment: my order stands, and no word to stand where they are comes after it (" + Came() + mine + ", then " + Does(F(R)) + "; " + All0(On(R)) + ")");
                    _check(_failed == 1 && Leads(C) && Charges(C), "battle-lieutenant.our-error: " + of + " of the archers fails, and I order them myself in the same moment: the cavalry's order goes on (" + Came() + Does(F(C)) + "; " + Has() + ")");
                    Harmless(of + " fails and I take them in the same moment");
                }
                // it fails while it lets go of them because of my hand
                EndsAtTheCastle(false);
                Quietly(() => { Set(_ladder, "_state", SiegeLadder.LadderState.OnWall); foreach (SiegeLane l in TeamAISiegeComponent.SiegeLanes) l.RefreshLane(); });
                Word(Orders(Order(I, "'do': 'hold side', 'side': 'right'"), Order(H, "'do': 'go', 'at': 'behind the left wall'")));
                Step(20);
                ToTheWall(I, 20, -80);
                Step(60);
                bool there = Helps(I) && Leads(I) && Leads(H);
                Breaks(F(I), 1, "LeaveDetachment");
                _loud = true; _step = true;
                Exception got = null;
                try { Hand(OrderType.StandYourGround, I); } catch (Exception e) { got = e.InnerException ?? e; } finally { _loud = false; _step = false; }
                mine = Does(F(I));
                Step(20);
                _check(there && _failed == 1 && got == null && _out == null, "contract, the parts of a battle: I take the infantry by hand, and our code fails as it calls its men back from the ladder: that error doesn't get into my order menu (" + (there ? "" : "they weren't at the ladder; ") + Came() + (got ?? _out)?.GetType().Name + " " + (got ?? _out)?.Message + ")");
                _check(there && _failed == 1 && !Leads(I) && Does(F(I)) == mine, "battle-lieutenant.my-hand: and what I ordered them stands (" + Came() + mine + ", then " + Does(F(I)) + "; " + Has() + ")");
                _check(there && _failed == 1 && Leads(H), "battle-lieutenant.our-error: and the others' order goes on (" + Came() + Lines() + "; " + Has() + ")");
            }

            /// <summary>I stop it myself: that ends all of them at once, also when one has already ended by our fault.</summary>
            private void MyOwnStop()
            {
                foreach (string when in new[] { "in the same moment as a failure", "some time after a failure" })
                {
                    EndsInTheOpen();
                    Vec2 at = F(H).CurrentPosition;
                    Word(Orders(Order(I, ThenCharge(I)), Order(R, ToCharge), Order(C, ToCharge), Order(H, ToHold(H))));
                    TheyLeave(I);
                    Step(30);
                    TheirsNear(H);
                    UntilTheyCharge(H);
                    Breaks(F(R), 1, Read);
                    UntilItFails();
                    if (when.StartsWith("some")) Step(50);
                    bool ready = _failed == 1 && Leads(C) && Leads(I) && Leads(H) && Charges(H);
                    StopNow("a key");
                    int left = _lieutenant.Given.Count;
                    Step(5);
                    string does = Does(F(H));
                    float off = F(H).OrderPosition.Distance(at);
                    Calls.Clear();
                    TheyArrive(I);
                    Step(_minute);
                    _check(ready && left == 0 && _lieutenant.Given.Count == 0 && Calls.Count == 0, "battle-lieutenant.stop: by my key " + when + " of ours all that were left end at once, and a minute later nothing more has come (" + (ready ? "" : "the others had not gone on; ") + left + " left; " + All0(Calls) + "; " + Has() + ")");
                    _check(ready && Charges(C) && Charges(R) && Does(F(I)) == "Move" && (does == "Move" || does == "Stop") && off < 10, "battle-lieutenant.stop: by my key " + when + ": their men do as after a failure: the plain orders are kept, those whom a written one had charge stand where they are (" + (ready ? "" : "the others had not gone on; ") + DoesAll() + ", " + N0(off) + " m from their place)");
                    MySideTaken t = Word(Orders(Order(R, "'do': 'fall back'"), Order(I, "'do': 'fall back'")));
                    Step(20);
                    _check(t.Any && Leads(R) && Leads(I) && Does(F(R)) == "FallBack", "battle-lieutenant.stop: by my key " + when + ": newer words of mine are taken (refused " + All0(t.Refused) + "; " + Has() + ")");
                    Harmless("my key " + when);
                }
            }

            // ---------- before the fight, after it, and what else it does ----------

            private void OnceDecided()
            {
                foreach (string when in new[] { "right after a failure", "and then everything fails" })
                {
                    EndsInTheOpen();
                    Word(Orders(Order(R, ToCharge), Order(C, ToHold(C)), Order(I, ThenCharge(I))));
                    TheyLeave(I);
                    Step(30);
                    bool first = when.StartsWith("right");
                    if (first) { Breaks(F(R), 1, Read); UntilItFails(); }
                    _lieutenant.OnMissionResultReady(null);
                    Calls.Clear();
                    if (!first) BreaksAt(int.MaxValue, (o, call) => true);
                    TheyArrive(I);
                    TheirsNear(C);
                    Step(200);
                    int times = _failed;
                    bool still = Calls.Count == 0 && _lieutenant.Given.Count == 0;
                    MySideTaken t = Word(Orders(Order(H, ToCharge)));
                    Step(10);
                    NothingBreaks();
                    _check((!first || times == 1) && still && Calls.Count == 0 && _lieutenant.Given.Count == 0 && !t.Any, "battle-lieutenant.decided: the battle is decided " + when + ": no formation is touched, and no order is given (failed " + times + " times; " + All0(Calls) + "; " + Has() + ")");
                    Harmless("the battle is decided " + when);
                }
            }

            /// <summary>My words from before the fight are carried out as it begins.</summary>
            private void AsTheFightBegins()
            {
                foreach (FormationClass k in new[] { I, R, H })
                {
                    EndsInTheOpen(false);
                    FormationClass[] rest = Four.Where(x => x != k).ToArray();
                    Word(Orders(Four.Select(x => Order(x, ToCharge)).ToArray()));
                    Step(5);
                    bool waits = Four.All(x => !Charges(x));
                    Quietly(() => { Set(_m, "_missionMode", MissionMode.Battle); Set(_m, "IsDeploymentFinished", true); });
                    Breaks(F(k), 1, "SetMovementOrder");
                    UntilItFails(); Step(20);
                    _check(waits && _failed == 1 && !Leads(k) && rest.All(x => Leads(x) && Charges(x)), "battle-lieutenant.our-error: four orders have waited for the fight to begin, and that of " + N(k) + " fails: the other three begin (" + (waits ? "" : "they didn't wait; ") + Came() + DoesAll() + "; " + Has() + ")");
                    _check(waits && Lone(N(k), rest.Select(N)), "battle-lieutenant.our-error: that of " + N(k) + " fails as the fight begins: one line names them and says that the fault is ours (" + Came() + Lines() + ")");
                    Harmless("an order that fails as the fight begins, " + N(k));
                }
            }

            /// <summary>While I place my men, three formations are set down with the same words.</summary>
            private void SetDownBefore()
            {
                FormationClass[] three = { I, R, H };
                foreach (FormationClass k in three)
                {
                    EndsInTheOpen(false);
                    Word(Orders(Order(C, ToCharge)));      // waits for the fight to begin
                    Step(5);
                    Breaks(F(k), 1, "SetPositioning");
                    MySideTaken t = Word("{'say': 'there', 'place': [" + string.Join(", ", three.Select(x => "{'formation': '" + N(x) + "', 'at': " + OnTheMap(-30, RowOf(x)) + "}")) + "]}");
                    Step(10);
                    float Off(FormationClass x) => F(x).OrderPosition.Distance(new Vec2(-30, RowOf(x)));
                    FormationClass[] rest = three.Where(x => x != k).ToArray();
                    string lines = All0(t.Refused) + "; told " + Lines();
                    _check(_failed == 1 && !Leads(k) && rest.All(x => Leads(x) == (Off(x) < 15)), "battle-lieutenant.our-error: before the fight three are set down, and our code fails at " + N(k) + ": it has just those of the others who stand where I said (" + Came() + string.Join(", ", rest.Select(x => N(x) + " " + N0(Off(x)) + " m off")) + "; " + Has() + "; " + lines + ")");
                    _check(_failed == 1 && rest.All(x => Off(x) < 15 || t.Refused.Any(l => Names(l, N(x)))), "contract, what is taken: before the fight three are set down, and our code fails at " + N(k) + ": each of the others stands where I said, or is refused by its name (" + Came() + string.Join(", ", rest.Select(x => N(x) + " " + N0(Off(x)) + " m off")) + "; " + lines + ")");
                    _check(_failed == 1 && t.Refused.Concat(Heard.Select(l => l.Text)).Count(l => Blames(l) && Names(l, N(k))) >= 1, "battle-lieutenant.our-error: before the fight three are set down, and our code fails at " + N(k) + ": a line names them and says that the fault is ours (" + Came() + lines + ")");
                    Quietly(() => { Set(_m, "_missionMode", MissionMode.Battle); Set(_m, "IsDeploymentFinished", true); });
                    Step(20);
                    _check(_failed == 1 && Leads(C) && Charges(C), "battle-lieutenant.our-error: before the fight our code fails as " + N(k) + " are set down: an order that already waited for the fight to begin is carried out then (" + Came() + DoesAll() + "; " + Has() + ")");
                    Harmless("setting down that fails, " + N(k));
                }
            }

            private void WhileMenGoOver()
            {
                EndsInTheOpen();
                Word(Orders(Order(C, ToCharge), Order(I, ToHold(I))));
                Step(20);
                Formation from = F(R);
                BreaksAt(1, (o, call) => call == "set_Formation" && o is Agent a && a.Formation == from);
                Word("{'say': 'five over', 'men': [{'from': '" + N(R) + "', 'to': '" + N(H) + "', 'men': 5}]}");
                UntilItFails(); Step(50);
                int archers = F(R).CountOfUnits, others = F(H).CountOfUnits;
                _check(_failed == 1 && Leads(C) && Charges(C) && Leads(I), "battle-lieutenant.our-error: our code fails as five archers go over to another formation: the orders of the cavalry and the infantry go on (" + Came() + DoesAll() + "; " + Has() + ")");
                _check(_failed == 1 && archers + others == 20 && archers >= 7, "battle-lieutenant.our-error: our code fails as five archers go over: nobody is lost, each is still in one of the two formations (" + Came() + archers + " and " + others + ")");
                _check(_failed == 1 && Blamed().Count == 1 && (Names(Blamed()[0].Text, N(R)) || Names(Blamed()[0].Text, N(H))), "battle-lieutenant.our-error: our code fails as five archers go over: one line says so, with one of the two names (" + Came() + Lines() + ")");
                Harmless("men who go over");
            }

            private void TheGuardsOnce()
            {
                EndsInTheOpen();
                _once = N(FormationClass.Bodyguard);
                Breaks(F(FormationClass.Bodyguard), 1, "SetMovementOrder");
                Word("{'say': 'the guards too', 'guards': true, 'orders': [" + Order(FormationClass.Bodyguard, ToCharge) + ", " + Order(C, ToCharge) + ", " + Order(I, ToCharge) + "], 'give_back': ['" + N(I) + "']}");
                _letGo[N(I)] = 5;   // ordered once, too: it may touch them although they are mine
                UntilItFails(); Step(10);
                string g = N(FormationClass.Bodyguard);
                _check(_failed == 1 && !Leads(FormationClass.Bodyguard) && Leads(C) && Charges(C) && Charges(I), "battle-lieutenant.ordered-once: the one order for my guards fails: they are mine as before, the cavalry goes on, and the infantry, which I had back with the same words, gets its one order (" + Came() + DoesAll() + "; " + Has() + ")");
                _check(_failed == 1 && Lone(g, new[] { N(C), N(I) }), "battle-lieutenant.our-error: the one order for my guards fails: a line names them and says that the fault is ours (" + Came() + Lines() + ")");
                Calls.Clear();
                Step(200);
                _check(_failed == 1 && On(FormationClass.Bodyguard).Count == 0, "battle-lieutenant.ordered-once: and it isn't tried again (" + Came() + All0(On(FormationClass.Bodyguard)) + ")");
                Harmless("the one order for my guards");
            }

            /// <summary>A hundred battles made up by chance: orders, my hand, my stops, and failures at any moment. What it has is reckoned here beside it.</summary>
            private void AnyBattle()
            {
                var wrong = new List<string>();
                int orders = 0, failures = 0, shut = 0;
                for (int seed = 1; seed <= 100 && wrong.Count < 5; seed++)
                {
                    var r = new Random(seed);
                    EndsInTheOpen();
                    var has = new HashSet<FormationClass>();
                    int bad = 0;
                    for (int step = 0; step < 25; step++)
                    {
                        string[] dos = { ToCharge, "'do': 'advance', 'target': 'their infantry'", "'do': 'fall back'", "'do': 'go', 'at': [20, 10], 'then': {'do': 'charge'}", "'do': 'rules', 'order': 'hold a place', 'at': [10, 0]" };
                        FormationClass k = Four[r.Next(4)], other = Four.Where(x => x != k).ElementAt(r.Next(3));
                        bool taken = true;
                        int what = r.Next(8);
                        string did;
                        if (what < 3 || what == 6)      // new words; now and then one of the two orders fails as it is given
                        {
                            bool breaks = what == 6;
                            if (breaks) Breaks(F(k), 1, "SetMovementOrder");
                            MySideTaken t = Word(Orders(Order(k, dos[r.Next(dos.Length)]), Order(other, dos[r.Next(dos.Length)])));
                            orders++;
                            taken = t.Any;
                            if (breaks) UntilItFails(5);
                            bool failed = breaks && _failed == 1;
                            NothingBreaks();
                            if (bad < 3) { has.Add(k); has.Add(other); if (taken == false) wrong.Add("battle " + seed + ", step " + step + ": words not taken after " + bad + " failures: " + All0(t.Refused)); }
                            else if (taken || !t.Refused.Any(SaysNoMore)) wrong.Add("battle " + seed + ", step " + step + ": after " + bad + " failures words are " + (taken ? "taken" : "refused with " + All0(t.Refused)));
                            if (failed) { bad++; failures++; has.Remove(k); }
                            did = "words for " + N(k) + " and " + N(other) + (failed ? ", the first fails" : "");
                        }
                        else if (what == 3) { Hand(r.Next(2) == 0 ? OrderType.StandYourGround : OrderType.HoldFire, k); has.Remove(k); did = "my hand on " + N(k); }
                        else if (what == 4 && r.Next(2) == 0) { StopNow("a key"); has.Clear(); did = "my stop"; }
                        else if (has.Count > 0)
                        {
                            k = has.OrderBy(x => (int)x).ElementAt(r.Next(has.Count));
                            Breaks(F(k), 1, Read);
                            UntilItFails(5);
                            if (_failed == 1) { bad++; failures++; has.Remove(k); }
                            did = N(k) + (_failed == 1 ? " fail" : " were to fail and didn't");
                            NothingBreaks();
                        }
                        else did = "nothing";
                        if (bad >= 3) has.Clear();
                        Step(1 + r.Next(10));
                        string at = "battle " + seed + ", step " + step + ", " + did + " (" + bad + " failures): ";
                        if (!new HashSet<string>(has.Select(N)).SetEquals(_lieutenant.Given)) { wrong.Add(at + "it should have " + (has.Count == 0 ? "none" : string.Join(", ", has.Select(N))) + " and " + Has()); break; }
                        if (GotOut() != null || _touched.Count > 0) { wrong.Add(at + (GotOut() ?? "touched " + All0(_touched))); break; }
                        if (AiHas() != null) { wrong.Add(at + "the AI: " + AiHas()); break; }
                    }
                    if (bad >= 3) shut++;
                }
                _check(wrong.Count == 0 && orders > 500 && failures > 150 && shut > 20, "battle-lieutenant.our-error: a hundred battles made up by chance, " + orders + " answers, " + failures + " failures, in " + shut + " battles three of them: at every step it has just the formations whose orders haven't ended, by my hand, my stop, a failure of their own or the third one (" + All0(wrong) + ")");
            }

            // ---------- at a castle ----------

            /// <summary>Some of them stand at the castle's place when the order that goes on by itself ends by our fault.</summary>
            private void TheWallStaysTheirs()
            {
                foreach (var (up, keeps, fights) in new[] { (20, true, false), (6, true, false), (5, true, false), (4, false, false), (8, true, true), (3, false, true) })
                {
                    EndsAtTheCastle();
                    Breached();
                    if (fights) Quietly(() => { int i = 0; foreach (Agent a in _theirs.ActiveAgents.Take(14)) PutAt(a, 104 + i / 7, 77 + i++ % 7); });
                    Word(Orders(Order(I, "'do': 'storm', 'side': 'left'"), Order(C, "'do': 'go', 'at': [10, 0]")));
                    Step(10);
                    ToTheWall(I, up);
                    Step(fights ? 30 : 20);
                    bool ready = Leads(I) && Leads(C) && (!fights || Charges(I));
                    Breaks(F(I), 1, Read);
                    UntilItFails(); Step(20);
                    ready = ready && _failed == 1;
                    double off = From(I, 102, 80);
                    string where = "a storm of the left side fails by our fault, " + up + " of twenty are on the wall" + (fights ? " and fight for it" : "") + ": ", came = (ready ? "" : "it wasn't so; ") + Came() + Does(F(I)) + ", " + N0(off) + " m from the wall; " + Has() + "; " + Lines();
                    _check(ready && (keeps ? off < 3 && Does(F(I)) == "Move" : !Charges(I) && (off > 3 || Does(F(I)) == "Stop")), "battle-lieutenant.our-error-men: " + where + (keeps ? "the formation stays at the wall" : "too few hold it, they stand where they are") + " (" + came + ")");
                    _check(ready && !Leads(I) && Leads(C) && Lone(N(I), new[] { N(C) }), "battle-lieutenant.our-error: " + where + "it is mine, one line says why, and the cavalry's order goes on (" + came + ")");
                    Harmless(where.TrimEnd(' ', ':'));
                }
                EndsAtTheCastle();
                Breached();
                Word(Orders(Order(I, "'do': 'go', 'at': 'left wall'"), Order(C, "'do': 'go', 'at': [10, 0]")));
                Step(10);
                ToTheWall(I, 3);
                Step(10);
                Breaks(F(I), 1, Read);
                UntilItFails(); Step(20);
                _check(_failed == 1 && Does(F(I)) == "Move" && From(I, 102, 80) < 3 && !Leads(I) && Leads(C), "battle-lieutenant.our-error-men: a plain march to the wall fails by our fault, three of twenty are there: that is no order that goes on by itself, so they go on to the wall as they were told (" + Came() + Does(F(I)) + ", " + N0(From(I, 102, 80)) + " m from it; " + Has() + ")");
            }

            /// <summary>The infantry holds the right side; some of them push the ladder off and throw stones, beside riders whom the stones have called themselves.</summary>
            private void FromTheLadder()
            {
                foreach (bool own in new[] { true, false })
                {
                    EndsAtTheCastle(false);
                    Quietly(() => { Set(_ladder, "_state", SiegeLadder.LadderState.OnWall); foreach (SiegeLane l in TeamAISiegeComponent.SiegeLanes) l.RefreshLane(); });
                    Called(C, _stones);
                    Word(Orders(Order(I, "'do': 'hold side', 'side': 'right'"), Order(H, "'do': 'go', 'at': 'behind the left wall'")));
                    Step(20);
                    ToTheWall(I, 20, -80);
                    Step(60);
                    bool there = Helps(I) && Works(_stones, C);
                    string before = Hands();
                    Breaks(F(own ? I : H), 1, Read);
                    UntilItFails(); Step(20);
                    bool ready = there && _failed == 1;
                    string came = (there ? "" : "they never helped; ") + Came() + "before: " + before + "; after: " + Hands() + "; " + Has();
                    if (own)
                    {
                        _check(ready && !Helps(I) && Works(_stones, C), "contract, men and machines: holding the right side fails by our fault: the infantry's men at the ladder and the stones go back into their ranks, the riders whom the game sent stay (" + came + ")");
                        _check(ready && Does(F(I)) == "Move" && From(I, 102, -80) < 3 && !Leads(I), "battle-lieutenant.our-error-men: holding the right side fails by our fault: they stay at the wall, where they stand (" + came + "; " + Does(F(I)) + ", " + N0(From(I, 102, -80)) + " m from it)");
                        _check(ready && Leads(H), "battle-lieutenant.our-error: holding the right side fails by our fault: the others' order goes on (" + came + ")");
                    }
                    else _check(ready && Leads(I) && Helps(I) && !Leads(H), "battle-lieutenant.our-error: another formation's order fails: those who hold the right side go on pushing and throwing (" + came + ")");
                    Harmless(own ? "holding a side that fails" : "another's order that fails while a side is held");
                }
            }

            private void AtTheMachines()
            {
                foreach (string how in new[] { "while they push it", "as they are sent there", "as the ram is told to call nobody else" })
                {
                    EndsAtTheCastle();
                    if (how.StartsWith("as they")) Breaks(F(I), 1, "JoinDetachment"); else if (how.StartsWith("as the ram")) Breaks(_ram, 1, "SetForcedUse");
                    Word(Orders(Order(I, "'do': 'work', 'thing': 'ram', 'alone': true"), Order(H, "'do': 'work', 'thing': 'left tower', 'alone': true"), Order(C, ToCharge)));
                    bool ready = true;
                    if (how.StartsWith("while")) { Step(20); ready = Works(_ram, I) && !_ram.ForcedUse; Breaks(F(I), 1, Read); }
                    UntilItFails(); Step(20);
                    ready = ready && _failed == 1;
                    string came = (ready ? "" : "it wasn't so; ") + Came() + "ram: at it " + Crew(_ram) + ", calls " + _ram.ForcedUse + "; tower: at it " + Crew(_tower) + ", calls " + _tower.ForcedUse + "; " + Has() + "; " + Lines();
                    _check(ready && !Leads(I) && Leads(H) && Leads(C) && Charges(C) && Works(_tower, H), "battle-lieutenant.our-error: work at the ram fails, " + how + ": that at the tower and the cavalry's charge go on (" + came + ")");
                    _check(ready && _ram.ForcedUse && !_tower.ForcedUse, "battle-my-sieges.calling-goes-back: work at the ram fails, " + how + ": the ram calls its crew by itself again, the tower, whose order goes on, still nobody (" + came + ")");
                    _check(ready && Lone(N(I), new[] { N(H), N(C) }), "battle-lieutenant.our-error: work at the ram fails, " + how + ": one line names the infantry and says that the fault is ours (" + came + ")");
                    if (how.StartsWith("while")) _check(ready && Works(_ram, I), "contract, men and machines: work at the ram fails, " + how + ": its men stay there (" + came + ")");
                    Harmless("work at the ram that fails, " + how);
                }
                EndsAtTheCastle();
                Word(Orders(Order(I, "'do': 'work', 'thing': 'ram'"))); Step(10);
                Word(Orders(Order(I, "'do': 'leave', 'thing': 'ram'"), Order(H, "'do': 'work', 'thing': 'left tower', 'alone': true"), Order(C, ToCharge))); Step(20);
                bool silent = !_ram.ForcedUse && !_tower.ForcedUse && Works(_tower, H);
                string Calling() => (silent ? "" : "they had never stopped calling; ") + Came() + "ram calls " + _ram.ForcedUse + ", tower " + _tower.ForcedUse + "; " + Has();
                Breaks(F(C), 1, Read);
                UntilItFails(); Step(20);
                bool one = _failed == 1;
                _check(silent && one && !_ram.ForcedUse && !_tower.ForcedUse, "battle-lieutenant.our-error: nobody shall work the ram, one formation alone the tower, and the cavalry's order fails: both machines still call nobody (" + Calling() + ")");
                BreaksOutside();
                UntilItFails(); Step(20);
                _check(silent && one && _failed == 1 && _lieutenant.Given.Count == 0 && _ram.ForcedUse && _tower.ForcedUse, "battle-lieutenant.our-error-all: then our code fails outside any order: all of them end, and both machines call their crews again (" + Calling() + ")");
                Harmless("machines that call nobody");
            }

            private Ballista _second;
            private void WithTwoEngines() => Afresh(() =>
            {
                _holds = false;
                Army(true, true, () =>
                {
                    Castle(true);
                    _second = Machine<Ballista>(Put(20, -40), 2);
                    Set(_second, "PilotStandingPoint", _second.StandingPoints[0]); Set(_second, "DefaultSide", _mine.Side);
                    foreach (Team team in new[] { _m.Teams.Attacker, _m.Teams.Defender }) ((System.Collections.IList)Of(team.TeamAI.GetType(), "SceneSiegeWeapons").GetValue(team.TeamAI)).Add(_second);
                    object known = _second.Ai;
                    foreach (Ballista b in new[] { _ballista, _second }) { Set(b, "CurrentAmmo", 20); Set(b, "StartingAmmoCount", 20); }
                });
            });
            private BattleThing EngineAt(float y) => _lieutenant.Ground?.Things?.FirstOrDefault(t => t.Kind == "engine" && Math.Abs(t.Y - y) < 3);
            private string EngineName(Ballista b) => EngineAt(b == _second ? -40 : 30)?.Name ?? "no engine";
            private string EngineDoes(Ballista b) => EngineAt(b == _second ? -40 : 30)?.State ?? "not told";
            private bool AimsAsSaid(Ballista b) => EngineDoes(b).Contains("their infantry");
            private string Aim(Ballista b, string rest = "'aim': 'their infantry'") => "{'engine': '" + EngineName(b) + "', " + rest + "}";

            /// <summary>Two ballistas aim as I said, the archers work one of them, and the cavalry charges. An order for an engine is one of its own.</summary>
            private void AtTheEngines()
            {
                foreach (string how in new[] { "as one engine is told where to aim", "as one engine is set free again", "at the order of its crew" })
                {
                    WithTwoEngines();
                    string one = EngineName(_ballista), two = EngineName(_second), game = EngineDoes(_ballista);
                    string words = "{'say': 'yes', 'orders': [" + Order(R, "'do': 'work', 'thing': '" + one + "'") + ", " + Order(C, ToCharge) + "], 'engines': [" + Aim(_ballista) + ", " + Aim(_second) + "]}";
                    if (how.EndsWith("aim")) Breaks(_ballista, 1, "SetAI");
                    MySideTaken t = Word(words);
                    bool ready = one != two && one != "no engine" && two != "no engine" && t.Refused.Count == 0;
                    if (!how.EndsWith("aim"))
                    {
                        Step(20);
                        ready = ready && AimsAsSaid(_ballista) && AimsAsSaid(_second) && Leads(R);
                        if (how.EndsWith("crew")) Breaks(F(R), 1, Read); else { Breaks(_ballista, 1, "SetAI"); Word("{'say': 'yes', 'engines': [" + Aim(_ballista, "'free': true") + "]}"); }
                    }
                    UntilItFails(); Step(20);
                    ready = ready && _failed == 1;
                    string where = "our code fails " + how + ": ", came = (ready ? "" : "it wasn't so, refused " + All0(t.Refused) + "; ") + Came() + one + ": " + EngineDoes(_ballista) + "; " + two + ": " + EngineDoes(_second) + "; at " + one + " " + Crew(_ballista) + "; " + Has() + "; " + Lines();
                    _check(ready && AimsAsSaid(_second), "battle-lieutenant.our-error: " + where + "the other engine goes on as I said (" + came + ")");
                    _check(ready && Leads(C) && Charges(C), "battle-lieutenant.our-error: " + where + "the cavalry's order goes on (" + came + ")");
                    if (how.EndsWith("crew"))
                    {
                        _check(ready && AimsAsSaid(_ballista), "battle-lieutenant.our-error: " + where + "an order for an engine is one of its own: the engine they work still aims as I said (" + came + ")");
                        _check(ready && !Leads(R) && Works(_ballista, R), "contract, men and machines: " + where + "the archers are mine again, and stay at the engine (" + came + ")");
                        _check(ready && Lone(N(R), new[] { N(C), two }), "battle-lieutenant.our-error: " + where + "one line names the archers and says that the fault is ours (" + came + ")");
                    }
                    else
                    {
                        _check(ready && Leads(R) && Works(_ballista, R), "battle-lieutenant.our-error: " + where + "its crew's own order goes on, and they stay at it (" + came + ")");
                        _check(ready && Lone(one, new[] { two, N(R), N(C) }), "battle-lieutenant.our-error: " + where + "one line names that engine and says that the fault is ours (" + came + ")");
                        if (how.EndsWith("aim")) _check(ready && EngineDoes(_ballista) == game, "contract, men and machines: " + where + "the game aims it, as before my words (" + game + "; " + came + ")");
                    }
                    t = Word("{'say': 'yes', 'engines': [" + Aim(_ballista) + "]}");
                    Step(20);
                    _check(ready && t.Any && AimsAsSaid(_ballista), "battle-lieutenant.our-error: " + where + "my next words for that engine are taken (refused " + All0(t.Refused) + "; " + EngineDoes(_ballista) + ")");
                    Harmless(where.TrimEnd(' ', ':'));
                }
                // an engine's failure counts like any other
                WithTwoEngines();
                Word(Orders(Order(I, "'do': 'go', 'at': [10, 0]")));
                Step(10);
                int failures = 0;
                for (int i = 0; i < 3; i++) { Breaks(_ballista, 1, "SetAI"); Word("{'say': 'yes', 'engines': [" + Aim(_ballista, i == 1 ? "'aim': 'their archers'" : "'aim': 'their infantry'") + "]}"); UntilItFails(20); failures += _failed; Step(10); if (i == 1 && !Leads(I)) failures = -9; }
                MySideTaken no = Word("{'say': 'yes', 'orders': [" + Order(C, ToCharge) + "], 'engines': [" + Aim(_second) + "]}");
                Step(20);
                _check(failures == 3 && _lieutenant.Given.Count == 0 && !no.Any && !AimsAsSaid(_second) && !Charges(C), "battle-lieutenant.our-errors-most: three times our code fails at one engine: after two the infantry's order goes on, with the third all are over, and nothing is ordered any more, no engine either (" + (failures == 3 ? "" : failures < 0 ? "all had ended after two; " : "failed " + failures + " times; ") + "refused " + All0(no.Refused) + "; " + EngineDoes(_second) + "; " + Has() + ")");
                _check(failures == 3 && no.Refused.Any(SaysNoMore), "contract, what is taken: three times our code fails at one engine: I read that no more orders are given in this battle (" + (failures == 3 ? "" : "it wasn't so; ") + All0(no.Refused) + ")");
            }

            private static bool FromOurCode() => new System.Diagnostics.StackTrace(2, false).GetFrames().Any(f => f.GetMethod()?.DeclaringType?.Assembly == typeof(BattleMine).Assembly);
            private Exception Turns(int n)
            {
                _step = true;
                try { for (int i = 0; i < n; i++) _ballista.Ai.Tick(null, null, _mine, 0.1f); return null; } catch (Exception e) { return e; } finally { _step = false; }
            }
            /// <summary>An engine takes its turn in the game's own frame, not in my lieutenant's. If our code has a part in that and it fails there, it is that engine's order all the same.</summary>
            private void InTheEnginesTurn()
            {
                WithTwoEngines();
                Reach = p => true;
                Agent pilot = MenOf(F(R)).First();
                Aims(pilot);
                Quietly(() => Marshal.WriteInt32((IntPtr)(long)((UIntPtr)Of(typeof(Agent), "_controllerTypePointer").GetValue(pilot)).ToUInt64(), Convert.ToInt32(Enum.Parse(typeof(AgentControllerType), "AI"))));
                Word("{'say': 'yes', 'orders': [" + Order(C, ToCharge) + ", " + Order(I, "'do': 'go', 'at': [10, 0]") + "], 'engines': [" + Aim(_ballista) + ", " + Aim(_second) + "]}");
                Step(20);
                bool ready = AimsAsSaid(_ballista) && AimsAsSaid(_second) && Leads(C) && Leads(I);
                Exception plain = Turns(20);
                BreaksAt(1, (o, call) => ReferenceEquals(o, _ballista) && EngineCalls.Contains(call) && FromOurCode());
                Exception got = Turns(20);
                int times = _failed;
                NothingBreaks();
                Step(20);
                string came = (ready ? "" : "they didn't aim as said; ") + (plain == null ? "" : "its turn can't be tried here: " + plain.GetType().Name + "; ") + (times == 0 ? "our code asked nothing of the game there, so nothing failed; " : Came()) + "led by " + _ballista.Ai.GetType().Name + "; " + EngineDoes(_ballista) + "; " + EngineDoes(_second) + "; " + Has() + "; " + Lines();
                _check(ready && (got == null || plain != null), "contract, the parts of a battle: an engine takes its turn in the game's own frame: no error of ours gets into the game there (" + got?.GetType().Name + " " + got?.Message + "; " + came + ")");
                _check(ready && AimsAsSaid(_second) && Leads(C) && Leads(I), "battle-lieutenant.our-error: an engine takes its turn, whether our code fails there or not: the other engine and the formations go on (" + came + ")");
                if (times > 0) _check(ready && Lone(EngineName(_ballista), new[] { EngineName(_second), N(C), N(I) }), "battle-lieutenant.our-error: our code fails while an engine takes its turn: one line names it and says that the fault is ours (" + came + ")");
                Harmless("an engine's own turn");
            }
        }
    }
}
