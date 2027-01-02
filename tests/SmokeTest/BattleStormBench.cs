using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using BannerlordAgents.Battle;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using TaleWorlds.Core;
using TaleWorlds.InputSystem;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using Path = System.IO.Path;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// Every battle of the enemy's agent is fought to the death (battle-retreat.every-battle), on the game's own types: its army can't be sent off the field, by no kind of order and by no detour, while the game's own plans stand
        /// beside it and would lead it off, in a storm and in the open. Written from the entries and contracts alone; each check begins with the id of the entry it tests, or with "contract" and its section.
        /// </summary>
        private static void BattleStormBenchTests(string root)
        {
            AppDomain own = AppDomain.CreateDomain("the enemy storms", null, AppDomain.CurrentDomain.SetupInformation);
            try
            {
                var bench = (MyFormationsUnit)own.CreateInstanceAndUnwrap(typeof(MyFormationsUnit).Assembly.FullName, typeof(MyFormationsUnit).FullName);
                foreach (string line in bench.RunStorm(Path.Combine(root, "their-storm", DateTime.Now.ToString("HHmmssfff", CultureInfo.InvariantCulture)))) Check(line[0] == '+', line.Substring(1));
            }
            finally { AppDomain.Unload(own); }
        }
    }

    internal sealed partial class MyFormationsUnit
    {
        public string[] RunStorm(string dir)
        {
            InstalledGame.Find();
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            GoStorm(dir);
            return _lines.ToArray();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void GoStorm(string dir)
        {
            try { new Field(Check, dir).RunStorm(); }
            catch (Exception e) { Check(false, "contract: a storm of the enemy's agent could be tried on the game's own types (" + (e.InnerException ?? e).ToString().Replace("\r\n", " | ") + ")"); }
        }

        private sealed partial class Field
        {
            private const string StormKind = "storm of a castle or town", StormRule = "battle-retreat.none-there: in a storm: ", GivesUp = "battle-siege.nobody-gives-up: ";
            private const string OnlyA = " s there was no attack: attack", OnlyB = "your wait is over (\"the new men\"): attack", OnlyC = "still no attack: if this answer brings none, the game's own AI takes your army over",
                                 OnlyLeads = "the game's own AI leads your army, because you didn't attack; an answer that attacks makes you lead again", OnlyTold = "you are the attacker, and this was no attack.";
            private const string InAStorm = "a storm of a castle or town is fought to the end: there is no \"retreat\" here";

            public void RunStorm()
            {
                TheirsReady();
                RetreatReady();
                StormReady();
                foreach (Action part in GroupPieces.Steps(new Action[] { StormPlanOfTheGame, StormPlanHeld, StormEndWaits, StormRefuses, StormChangedOrders, StormToEverybody, StormDetours, StormMyHand, StormIdle, StormIdleAsksNoRetreat, StormPanics, StormNobodyStands, FallsBack, FallsBackElsewhere, StormNobodyServes, OpenPlanOfTheGame, OpenDetours, OpenMyHand, SaidAsItServes }, nameof(StormIdle), nameof(FallsBack), nameof(FallsBackElsewhere)))
                    try { _kindSaid = null; part(); }
                    catch (Exception e) { _check(false, "contract: " + part.Method.Name + " ran to its end without an exception (" + (e.InnerException ?? e).ToString().Replace("\r\n", " | ") + ")"); }
                    finally { _kindSaid = null; _mayRetreat = false; _asksAttack = null; _moreOptions = new string[0]; _breaksIn = false; _powerLeft = null; _edge = null; RetreatKeys.Down.Clear(); }
            }

            // ---------- the bench ----------

            private static float? _powerLeft;      // what is left of its army's strength against mine, 1 at first; null: the game asks itself
            private static bool PowerLeft(ref float __result) { if (_powerLeft == null) return true; __result = _powerLeft.Value; return false; }
            private static bool PowerAtFirst(ref float __result) { if (_powerLeft == null) return true; __result = 1; return false; }
            private static bool ManyMen(ref int __result) { if (_powerLeft == null) return true; __result = 2000; return false; }

            /// <summary>What our module has patched on the game's plans, behaviours and orders is patched here too, and the strength of both armies can be said.</summary>
            private void StormReady()
            {
                var h = new Harmony("smoketest.their-storm");
                foreach (var (name, with) in new[] { ("RemainingPowerRatio", "PowerLeft"), ("TotalPowerRatio", "PowerAtFirst"), ("AllyUnitCount", "ManyMen"), ("EnemyUnitCount", "ManyMen") })
                    h.Patch(AccessTools.PropertyGetter(typeof(TeamQuerySystem), name), prefix: new HarmonyMethod(typeof(Field).GetMethod(with, All)));
                foreach (Type t in Stormers)   // how each of them would go about it is the game's business; here only what the plan wishes counts
                    foreach (string aside in new[] { "OnValidBehaviorSideChanged", "ResetBehavior" })
                        for (Type b = t; b != null && b != typeof(object); b = b.BaseType) { MethodInfo m = b.GetMethod(aside, All | BindingFlags.DeclaredOnly); if (m == null || m.IsAbstract) continue; h.Patch(m, prefix: new HarmonyMethod(typeof(Field).GetMethod(aside == "ResetBehavior" ? "NoWish" : "Skip", All))); break; }
                Type[] ours;
                try { ours = typeof(BattleAgent).Assembly.GetTypes(); } catch (ReflectionTypeLoadException e) { ours = e.Types.Where(t => t != null).ToArray(); }
                bool Counts(Type t) => t != null && (typeof(TacticComponent).IsAssignableFrom(t) || typeof(TeamAIComponent).IsAssignableFrom(t) || typeof(BehaviorComponent).IsAssignableFrom(t) || t == typeof(FormationAI));
                h.Patch(AccessTools.Method(typeof(Mission), "IsPositionInsideBoundaries"), prefix: new HarmonyMethod(typeof(Field).GetMethod("InsideTheEdge", All)));
                h.Patch(AccessTools.Method(typeof(TacticCoordinatedRetreat), "TickOccasionally"), prefix: new HarmonyMethod(typeof(Field).GetMethod("Skip", All)));   // which plan is chosen counts here, not how it would go about it
                h.Patch(AccessTools.Method(typeof(TeamAIComponent), "CheckIsDefenseApplicable"), prefix: new HarmonyMethod(typeof(Field).GetMethod("Skip", All)));
                h.Patch(AccessTools.Method(typeof(TacticComponent), "StopUsingAllMachines"), prefix: new HarmonyMethod(typeof(Field).GetMethod("CrewsCalledOff", All)));
                GroupPieces.SetUp(_check, BattleStormPlan.Install() && BattleStormPlan.Fault == "", "contract 6: our hand on the game's siege plan is laid, and it finds the plan it knows (" + (BattleStormPlan.Fault ?? "null") + ")");
                GroupPieces.SetUp(_check, BattleOpenPlan.Install() && BattleOpenPlan.Fault == "" && BattleOpenPlan.Never < 0, "contract 6: and that on the plan that leads an army off in the open (" + (BattleOpenPlan.Fault ?? "null") + ")");
                GroupPieces.SetUp(_check, BattleNextMen.Install() && BattleNextMen.Fault == "", "contract 6: and that on the game's look whether anybody stands (" + (BattleNextMen.Fault ?? "null") + ")");
                foreach (Type t in ours.Where(t => t.Namespace == "BannerlordAgents.Battle" && t != typeof(BattleStormPlan) && t != typeof(BattleNextMen) && t != typeof(BattleOpenPlan)))
                    try { if (Targets(t).Any(Counts)) { h.CreateClassProcessor(t).Patch(); _ourPatches++; } } catch (Exception) { }
            }
            private int _ourPatches;
            private static bool NoWish(BehaviorComponent __instance) { __instance.WeightFactor = 0; return false; }
            private static int _calledOff;                // how often the plan called all crews off their machines
            private static void CrewsCalledOff() => _calledOff++;
            private static Func<Vec2, bool> _edge;        // what lies within the field; null: everything
            private static bool InsideTheEdge(Vec2 position, ref bool __result) { if (_edge == null) return true; __result = _edge(position); return false; }
            private static IEnumerable<Type> Targets(Type t)
            {
                foreach (HarmonyMethod m in HarmonyMethodExtensions.GetFromType(t)) if (m.declaringType != null) yield return m.declaringType;
                foreach (MethodInfo m in t.GetMethods(All).Where(m => m.IsStatic && m.GetParameters().Length == 0 && (m.Name == "TargetMethod" || m.Name == "TargetMethods")))
                {
                    object o = null;
                    try { o = m.Invoke(null, null); } catch (Exception) { }
                    if (o is MethodBase one) yield return one.DeclaringType;
                    else if (o is IEnumerable<MethodBase> many) foreach (MethodBase x in many) yield return x?.DeclaringType;
                }
            }

            private TacticBreachWalls _plan;        // the game's own plan for a storm
            private int _ranFrames;                 // frames in which a formation of its army was on a retreat
            private string _ranFirst;

            /// <summary>Beside the agent the game's own siege plan stands, as in the game: every second it looks at its army, and by its own rule it gives the storm up when too little is left of it. Then it wishes all its formations
            /// off the field, and those that the game leads go.</summary>
            private void PlanOfTheGame(Team team)
            {
                _plan = new TacticBreachWalls(team);
                TeamAIComponent ai = team.TeamAI;
                Set(ai, "_currentTactic", _plan);
                Set(_m, "AllowAiTicking", true);
                try { Set(team, "HasBots", true); } catch (MissingFieldException) { }
                foreach (Formation f in team.FormationsIncludingSpecialAndEmpty) if (f.AI != null) Behaves(f);
                _powerLeft = 1;
                int n = 0;
                Action was = _afterAgent;
                _afterAgent = () =>
                {
                    was?.Invoke();
                    Clock();
                    if (++n % 10 == 0) Quietly(ai.TickOccasionally);
                    foreach (Formation f in team.FormationsIncludingSpecialAndEmpty.Where(f => f.CountOfUnits > 0))
                    {
                        if (f.IsAIControlled && Wishes(f) && Does(f) != "Retreat") Quietly(() => f.SetMovementOrder(MovementOrder.MovementOrderRetreat));
                        if (Does(f) != "Retreat") continue;
                        _ranFrames++; _ranFirst = _ranFirst ?? N0(_m.CurrentTime) + " s: " + f.FormationIndex + (f.IsAIControlled ? ", led by the game" : ", led by the agent");
                    }
                };
                _ranFrames = 0; _ranFirst = null;
            }
            private static readonly Type[] Stormers = { typeof(BehaviorCharge), typeof(BehaviorPullBack), typeof(BehaviorRegroup), typeof(BehaviorReserve), typeof(BehaviorRetreat), typeof(BehaviorStop), typeof(BehaviorTacticalCharge), typeof(BehaviorAssaultWalls), typeof(BehaviorShootFromSiegeTower), typeof(BehaviorUseSiegeMachines), typeof(BehaviorWaitForLadders), typeof(BehaviorSparseSkirmish), typeof(BehaviorSkirmish), typeof(BehaviorRetreatToKeep) };
            /// <summary>The game counts some of its seconds by a clock of their own.</summary>
            private void Clock() => Set(Of(typeof(Mission), "MissionTimeTracker").GetValue(_m), "NumberOfTicks", (long)(_m.CurrentTime * 1e7));
            private static void Behaves(Formation f)
            {
                var all = (System.Collections.IList)Of(typeof(FormationAI), "_behaviors").GetValue(f.AI);
                if (all == null) { Set(f.AI, "_behaviors", new List<BehaviorComponent>()); all = (System.Collections.IList)Of(typeof(FormationAI), "_behaviors").GetValue(f.AI); }
                foreach (Type t in Stormers)   // those the game gives a stormer
                {
                    if (all.Cast<object>().Any(b => b.GetType() == t)) continue;
                    var b1 = (BehaviorComponent)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(t);
                    Fill(b1);
                    Set(b1, "Formation", f);
                    all.Add(b1);
                }
            }
            private static bool Wishes(Formation f) => ((System.Collections.IEnumerable)Of(typeof(FormationAI), "_behaviors").GetValue(f.AI)).OfType<BehaviorComponent>().Any(b => (b is BehaviorRetreatToKeep || b is BehaviorRetreat) && b.WeightFactor > 0);
            private string PlanSays() => _plan == null ? "no plan" : Of(typeof(TacticBreachWalls), "_tacticState").GetValue(_plan).ToString();
            private string Ran() => _ranFrames == 0 ? "nobody ever ran; its plan: " + PlanSays() : _ranFrames + " times a formation was on a retreat, first at " + _ranFirst + "; its plan: " + PlanSays();

            /// <summary>Its agent storms my castle, and the game's own plan stands beside it; 340 of its men and 120 of mine are still to come.</summary>
            private void Storms(string plan, Action more = null)
            {
                LogBegins();
                Screen.Clear();
                _kindSaid = StormKind;
                try { Theirs(() => { Castle(false); _nearThem = MiddleOf(MenOf(_theirs.GetFormation(I))).x; more?.Invoke(); RetreatWaves(120, 340); PlanOfTheGame(_theirs); }, true); } finally { _kindSaid = null; }
                Until(() => Last != null, Long);
                Set(_m, "InputManager", new RetreatKeys(Of(typeof(Mission), "InputManager").FieldType).GetTransparentProxy());
                if (plan != null) Starts(plan);
            }
            /// <summary>My gate falls, or the second one: that wakes it.</summary>
            private void WokenByTheGate(bool second = false)
            {
                int had = (int)Last["n"];
                GateFalls(second ? _inner : _outer);
                if (Next(had, Long) == null) _check(false, "contract, a castle: a gate falls: that wakes it (" + Texts(Last["why"]) + ")");
            }
            private bool NobodyRuns => _theirs.FormationsIncludingSpecialAndEmpty.All(f => f.CountOfUnits == 0 || Does(f) != "Retreat");

            // ---------- does the bench bite? ----------

            /// <summary>Without our module's hand the game's plan gives such a storm up: else nothing below would say anything.</summary>
            private void StormPlanOfTheGame()
            {
                Siege(true);                                   // I storm: nobody's agent leads here, and my formations are the game's
                Quietly(() => { foreach (Formation f in _mine.FormationsIncludingSpecialAndEmpty) f.SetControlledByAI(true); });
                PlanOfTheGame(_mine);
                Action game = _afterAgent;
                void Goes1(int n) { for (; n > 0; n--) { Set(_m, "_cachedMissionTime", _m.CurrentTime + 0.1f); game(); } }
                Goes1(60);
                bool calm = _ranFrames == 0;
                string early = PlanSays();
                _powerLeft = 0.05f;
                Goes1(60);
                _check(calm && PlanSays() == "Retreating" && _ranFrames > 0, "battle-siege.who-gives-up: on this bench the game's own plan storms while its army is whole, and gives the storm up when a twentieth is left: that is my own storm, which stays the game's (" + early + ", then " + Ran() + ")");
                _afterAgent = null;
            }

            // ---------- the game's own plan, by itself ----------

            private void GameRuns(int frames) { Action game = _afterAgent; for (; frames > 0; frames--) { Set(_m, "_cachedMissionTime", _m.CurrentTime + 0.1f); game(); } }
            /// <summary>Their army storms my castle and nobody but the game leads it; its plan has seen it whole.</summary>
            private void TheirStorm()
            {
                _holds = true;
                try { Fresh(); Quietly(() => Soldiers(true)); Quietly(() => Castle(false)); } finally { _holds = false; }
                _agent = null;
                Quietly(() => { foreach (Formation f in _theirs.FormationsIncludingSpecialAndEmpty) f.SetControlledByAI(true); });
                _afterAgent = null;
                PlanOfTheGame(_theirs);
                GameRuns(60);
            }
            private bool AnyWish => _theirs.FormationsIncludingSpecialAndEmpty.Any(f => f.CountOfUnits > 0 && Wishes(f));

            private void StormPlanHeld()
            {
                Func<Team, bool> served = BattleStormPlan.Served; Action wished = BattleStormPlan.Wished;
                try
                {
                    foreach (float left in new[] { 0.5f, 0.2f, 0.05f, 0.001f, 0f })
                    {
                        int wishes = 0;
                        var asked = new HashSet<Team>();
                        BattleStormPlan.Served = t => { asked.Add(t); return t == _theirs; }; BattleStormPlan.Wished = () => wishes++;
                        TheirStorm();
                        string before = PlanSays(); int none = wishes; _calledOff = 0;
                        _powerLeft = left;
                        GameRuns(200);
                        Quietly(() => { Set(_leftWall, "IsBreachedWall", true); foreach (SiegeLane l in TeamAISiegeComponent.SiegeLanes) l.RefreshLane(); });
                        GameRuns(100);
                        _check(_ranFrames == 0 && !AnyWish && PlanSays() != "Retreating" && PlanSays() != "Unset", GivesUp + "the agent serves, and " + (left * 100).ToString("0.#", CultureInfo.InvariantCulture) + " percent of its strength is left: the game's plan goes on storming (" + before + ", then " + Ran() + ")");
                        _check(_calledOff == 0, GivesUp + "and its machines go on calling crews (" + _calledOff + " times all were called off)");
                        _check(none == 0 && wishes == (left < 0.3f ? 1 : wishes) && wishes <= 1, "contract 6: that the plan would have given up now is told once in a battle, and not before (" + none + ", then " + wishes + ")");
                        _check(asked.Contains(_theirs) && !asked.Contains(_mine), "contract 6: it is asked about the plan's own side (" + asked.Count + ")");
                    }
                    // it has given up already, and then the agent serves
                    BattleStormPlan.Served = t => false; int w2 = 0; BattleStormPlan.Wished = () => w2++;
                    TheirStorm();
                    _powerLeft = 0.05f;
                    GameRuns(60);
                    bool gone = PlanSays() == "Retreating" && AnyWish;
                    _check(gone && w2 == 0, "battle-siege.who-gives-up: the agent doesn't serve: the plan gives the storm up as ever, and nothing is told of it (" + Ran() + "; " + w2 + ")");
                    BattleStormPlan.Served = t => t == _theirs;
                    Quietly(_theirs.TeamAI.TickOccasionally);
                    _check(gone && PlanSays() != "Retreating" && PlanSays() != "Unset" && !AnyWish, "contract 6: it is in that state already when the agent serves: it leaves it at its next look, and plans an assault in the same one (" + PlanSays() + (AnyWish ? ", and still wishes them away" : "") + ")");
                    // my key: from then on it may
                    _ranFrames = 0; _ranFirst = null;
                    Quietly(() => { foreach (Formation f in _theirs.FormationsIncludingSpecialAndEmpty) if (f.CountOfUnits > 0) f.SetMovementOrder(MovementOrder.MovementOrderCharge); });
                    GameRuns(60);
                    bool held = _ranFrames == 0;
                    BattleStormPlan.Served = t => false;
                    GameRuns(60);
                    _check(held && PlanSays() == "Retreating" && _ranFrames > 0, "contract 6: the agent serves no longer, and a twentieth is left: the plan has the strength it began with again, and gives the storm up as the game has it (" + (held ? "" : "it ran before; ") + Ran() + ")");
                    // the same with an army that is nearly whole
                    BattleStormPlan.Served = t => t == _theirs;
                    TheirStorm();
                    _powerLeft = 0.05f; GameRuns(60); _powerLeft = 0.98f; GameRuns(30);
                    BattleStormPlan.Served = t => false;
                    GameRuns(60);
                    _check(_ranFrames == 0 && PlanSays() != "Retreating", "contract 6: and with an army that is nearly whole by then it storms on (" + Ran() + ")");
                    // nobody listens
                    BattleStormPlan.Served = t => t == _theirs; BattleStormPlan.Wished = null;
                    TheirStorm();
                    _powerLeft = 0.05f; GameRuns(60);
                    _check(_ranFrames == 0 && PlanSays() != "Retreating", GivesUp + "also when nobody wants to be told of it (" + Ran() + ")");
                }
                finally { BattleStormPlan.Served = served; BattleStormPlan.Wished = wished; _afterAgent = null; }
            }

            // ---------- the game's own look whether anybody stands ----------

            /// <summary>The game's own spawner, as far as its look asks it.</summary>
            private sealed class Spawner1 : System.Runtime.Remoting.Proxies.RealProxy
            {
                public float Interval = 5; public Func<BattleSideEnum, bool> Depleted = s => false;
                public Spawner1() : base(typeof(IMissionAgentSpawnLogic)) { }
                public override System.Runtime.Remoting.Messaging.IMessage Invoke(System.Runtime.Remoting.Messaging.IMessage msg)
                {
                    var c = (System.Runtime.Remoting.Messaging.IMethodCallMessage)msg;
                    Type r = ((MethodInfo)c.MethodBase).ReturnType;
                    object o = r.IsValueType && r != typeof(void) ? Activator.CreateInstance(r) : null;
                    if (c.MethodName == "GetReinforcementInterval") o = Interval;
                    if (c.MethodName == "IsSideDepleted") o = Depleted((BattleSideEnum)c.Args[0]);
                    return new System.Runtime.Remoting.Messaging.ReturnMessage(o, null, 0, c.LogicalCallContext, c);
                }
            }
            private BattleEndLogic _end; private Spawner1 _spawner;
            private void EndOfTheGame()
            {
                _end = Bare<BattleEndLogic>(); _spawner = new Spawner1();
                Set(_end, "Mission", _m); Set(_end, "_missionAgentSpawnLogic", _spawner.GetTransparentProxy());
                Set(_end, "_canCheckForEndCondition", true); Set(_end, "_canCheckForEndConditionSiege", true);
                Clock();
                foreach (string since in new[] { "_enemySideNotYetRetreatingTime", "_playerSideNotYetRetreatingTime" }) Set(_end, since, MissionTime.Now);
            }
            private void LooksWhoStands() => Quietly(() => typeof(BattleEndLogic).GetMethod("CheckIsEnemySideRetreatingOrOneSideDepleted", All).Invoke(_end, null));
            private static void Runs2(Team t, bool away) { foreach (Agent a in t.ActiveAgents) Set(a, "IsRunningAway", away); }

            /// <summary>A battle that lasts so long, one look each second. Gives the second from which on the game counts their side (or mine) as running; -1: never.</summary>
            private double CountsAsRunning(int seconds, Func<int, bool> stands, Func<bool> counts = null, bool begin = true, Action<int> each = null)
            {
                _holds = true;
                try { Fresh(); Quietly(() => Soldiers(true)); } finally { _holds = false; }
                _agent = null; _afterAgent = null;
                Set(_m, "_cachedMissionTime", 0f);
                if (begin) BattleNextMen.Begin();
                EndOfTheGame();
                for (int t = 1; t <= seconds; t++)
                {
                    Set(_m, "_cachedMissionTime", (float)t); Clock();
                    Runs2(_theirs, !stands(t));
                    each?.Invoke(t);
                    LooksWhoStands();
                    if (counts?.Invoke() ?? _end.IsEnemySideRetreating) return t;
                }
                return -1;
            }

            private void StormEndWaits()
            {
                const string rule = "battle-retreat.next-men-go-on: ";
                Func<int> still = BattleNextMen.StillToCome; Action<bool, int> waits = BattleNextMen.Waits;
                var told = new List<string>();
                try
                {
                    _check(BattleNextMen.Longest == 60f, "contract 6: sixty seconds at most (" + BattleNextMen.Longest + ")");
                    BattleNextMen.Waits = (on, n) => told.Add((on ? "waits for " : "has waited long enough for ") + n);
                    // the game's own measure on this bench: eight seconds without anybody who stands
                    BattleNextMen.StillToCome = null;
                    double plain = CountsAsRunning(200, t => t <= 20);
                    _check(plain >= 28 && plain <= 30, "battle-retreat.nobody-stands: on this bench the game ends the battle some eight seconds after the last of them who stood (" + plain + " s, the last stood at 20)");
                    BattleNextMen.StillToCome = () => 0;
                    double none = CountsAsRunning(200, t => t <= 20);
                    _check(none == plain && told.Count == 0, rule + "nobody is still to come, or no agent serves: it ends as the game has it (" + none + " s, without us " + plain + "; " + string.Join(", ", told) + ")");
                    BattleNextMen.StillToCome = () => 120;
                    double waited = CountsAsRunning(300, t => t <= 20);
                    _check(waited >= 80 && waited <= 80 + 8 + 3, rule + "a hundred and twenty of its men are still to come, and nobody stands: the battle isn't ended for sixty seconds, and then it is (" + waited + " s, the last stood at 20)");
                    _check(told.FirstOrDefault() == "waits for 120" && told.LastOrDefault() == "has waited long enough for 120" && told.Count == 2, "contract 6: that it waits is told, and that it has waited long enough, each once (" + string.Join(", ", told.Take(6)) + (told.Count > 6 ? " ... " + told.Count : "") + ")");
                    told.Clear();
                    double again = CountsAsRunning(300, t => t <= 20 || t >= 50 && t <= 55);
                    _check(again >= 115 && again <= 115 + 8 + 3, rule + "the next come in after thirty seconds and fall: the sixty seconds begin anew with the last who stood (" + again + " s, the last stood at 55)");
                    void Leaves(Team t1) => Quietly(() => { Agent a = t1.ActiveAgents.First(); ((System.Collections.IList)Of(typeof(Team), "_activeAgents").GetValue(t1)).Remove(a); a.Formation = null; });
                    void Comes(Team t1) => Quietly(() => Set(Man(t1, I, 200, 5), "IsRunningAway", true));
                    double runs = CountsAsRunning(500, t => t <= 20, each: t => { if (t > 20 && t <= 200 && t % 30 == 0) Leaves(_theirs); });
                    _check(runs >= 240 && runs <= 240 + 8 + 3, rule + "all of them run, and every half minute one gets off the field, the last at 180: new men find room only so, and the sixty seconds begin anew with each (" + runs + " s)");
                    double comes = CountsAsRunning(500, t => t <= 20, each: t => { if (t == 70 || t == 120) Comes(_theirs); });
                    _check(comes >= 180 && comes <= 180 + 8 + 3, rule + "one comes at 70 and one at 120, and both run at once: the sixty seconds begin anew with each (" + comes + " s)");
                    double ours = CountsAsRunning(500, t => t <= 20, each: t => { if (t > 20 && t <= 200 && t % 30 == 0) { Leaves(_mine); Comes(_mine); } });
                    _check(ours >= 80 && ours <= 80 + 8 + 3, rule + "men of mine who come and go count for nothing (" + ours + " s)");
                    told.Clear();
                    int left = 120;
                    BattleNextMen.StillToCome = () => left;
                    double came = CountsAsRunning(300, t => t <= 20, each: t => left = t < 40 ? 120 : 0);
                    _check(came >= 40 && came <= 40 + 8 + 2, rule + "nobody stands, and from the fortieth second on nobody is still to come either: it ends as the game has it (" + came + " s)");
                    BattleNextMen.StillToCome = () => 120;
                    double gone = CountsAsRunning(300, t => true, each: t => { if (t == 21) Quietly(() => { foreach (Agent a in _theirs.ActiveAgents.ToList()) { ((System.Collections.IList)Of(typeof(Team), "_activeAgents").GetValue(_theirs)).Remove(a); a.Formation = null; } }); });
                    _check(gone >= 80 && gone <= 80 + 8 + 3, rule + "the same when all of them have fallen or left (" + gone + " s)");
                    double dead = CountsAsRunning(100, t => t <= 20, () => (bool)Of(typeof(BattleEndLogic), "_isEnemySideDepleted").GetValue(_end), each: t => _spawner.Depleted = s => t >= 30 && s == _theirs.Side);
                    _check(dead == 30, "contract 6: when nobody is left at all and the game says so, the battle is over at once as ever (" + dead + " s)");
                    double mine = CountsAsRunning(200, t => true, () => (bool)Of(typeof(BattleEndLogic), "_isPlayerSideRetreating").GetValue(_end), each: t => Runs2(_mine, t > 20));
                    _check(mine >= 28 && mine <= 30, "contract 6: my own side is left to the game: all my men run, and men of theirs are still to come (" + mine + " s)");
                    // a new battle begins with sixty seconds of its own
                    CountsAsRunning(75, t => t <= 20);
                    double next = CountsAsRunning(300, t => t <= 5);
                    _check(next >= 65 && next <= 65 + 8 + 3, "contract 6: the next battle has sixty seconds of its own (" + next + " s, the last stood at 5)");
                }
                finally { BattleNextMen.StillToCome = still; BattleNextMen.Waits = waits; }
            }

            // ---------- no order does it ----------

            private const string AwayWritten = "{'name': 'away', 'definition': {'name': 'away', 'start': 'a', 'steps': {'a': {'order': {'do': 'go', 'at': [20, 0]}, 'rules': [{'if': 'seconds_in_step > 3', 'go_on': 'b'}]}, 'b': {'order': {'do': 'retreat'}, 'rules': [{'if': 'false', 'end': true}]}}}}";

            private void StormRefuses()
            {
                Storms("{'wake': 1, 'write': [" + AwayWritten + "], 'orders': [{'formation': 'infantry', 'do': 'retreat', 'why': 'away'}, {'formation': 'archers', 'do': 'go', 'at': [20, 10], 'then': {'do': 'go', 'at': [30, 10], 'then': {'do': 'retreat'}}, 'why': 'on, then away'}]}");
                int had = (int)Last["n"];
                GateFalls(_outer);
                JObject w = Next(had, Long);
                string told = Told1(), why = InAStorm;
                _check(Does(_theirs.GetFormation(I)) != "Retreat" && told.Contains(why), StormRule + "its infantry is to run: refused, with the reason (" + How(I) + "; " + told + ")");
                _check(Does(_theirs.GetFormation(R)) == "Move" && !_theirs.GetFormation(R).IsAIControlled && told.Contains("the \"retreat\" that was to follow is left out, " + why), StormRule + "a retreat deep in the chain is left out, and the order before it is given (" + How(R) + "; " + told + ")");
                _check(told.Contains("its step \"b\" gives \"retreat\", and " + why) && !told.Contains("can be used"), StormRule + "a written order with a retreat is kept for other battles, and it is told that it can't be started here (" + told + ")");
                if (w == null) { _check(false, "contract, a castle: a gate falls: that wakes it"); return; }
                // the written one is given all the same; and the archers' chain once more, whose first part they do already
                had = (int)w["n"];
                Answers("{'wake': " + had + ", 'orders': [{'formation': 'infantry', 'do': 'rules', 'order': 'away', 'why': 'away'}, {'formation': 'archers', 'do': 'go', 'at': [20, 10], 'then': {'do': ' Retreat'}, 'why': 'then away'}]}");
                Waits1(700);
                GateFalls(_inner);
                w = Next(had, Long);
                _check(Texts(w?["last"]).Contains("gives \"retreat\"") && Texts(w?["last"]).Contains(why) && Does(_theirs.GetFormation(I)) != "Retreat", StormRule + "and the written one isn't started when it is given all the same (" + How(I) + "; " + Texts(w?["last"]) + ")");
                _check(Texts(w?["last"]).Contains("the \"retreat\" that was to follow is left out") && Does(_theirs.GetFormation(R)) == "Move", StormRule + "its archers march there already, and now a retreat is to follow: that it is left out is told all the same (" + How(R) + "; " + Texts(w?["last"]) + ")");
                if (w == null) return;
                had = (int)w["n"];
                Answers("{'wake': " + had + ", 'orders': [{'formation': 'infantry', 'do': 'fall back', 'why': 'back'}]}");
                Until(() => Does(_theirs.GetFormation(I)) == "FallBack", Long);
                _check(Does(_theirs.GetFormation(I)) == "FallBack", "battle-retreat.none-there: to fall back is no retreat: that it may in a storm as before (" + How(I) + ")");
                Runs(20);
                _check(_ranFrames == 0, StormRule + "and in none of these frames was one of its formations on a retreat (" + Ran() + ")");
                _check(LoggedSoon("whole army retreats", 0).Count == 0, "battle-retreat.full: a storm: there is no full retreat, and the log says nothing of one (" + LogSays() + ")");
                Declared();
                Runs(5);
                string none = RetreatOf(IsOver());
                _check(none == null, "contract 3, over.json: a storm: nothing of a retreat (" + none + ")");
            }

            /// <summary>A written order that is in force is written anew, now with a retreat in the step to come; and one calls nothing by another name.</summary>
            private void StormChangedOrders()
            {
                const string calm = "{'name': 'hold', 'definition': {'name': 'hold', 'start': 'a', 'steps': {'a': {'order': {'do': 'go', 'at': [20, 0]}, 'rules': [{'if': 'seconds_in_step > 12', 'go_on': 'b'}]}, 'b': {'order': {'do': 'stop'}, 'rules': [{'if': 'false', 'end': true}]}}}}";
                Storms("{'wake': 1, 'write': [" + calm + "], 'orders': [{'formation': 'infantry', 'do': 'rules', 'order': 'hold', 'why': 'on'}, {'formation': 'archers', 'do': 'stop', 'why': 'hold'}]}");
                bool began = Does(_theirs.GetFormation(I)) == "Move";
                int had = (int)Last["n"];
                GateFalls(_outer);
                JObject w = Next(had, Long);
                if (w == null) { _check(false, "contract, a castle: a gate falls: that wakes it"); return; }
                Answers("{'wake': " + w["n"] + ", 'write': [" + calm.Replace("'do': 'stop'", "'do': 'retreat'") + "]}");
                Waits1(900);
                Runs(250);
                _check(began && _ranFrames == 0 && NobodyRuns, StormRule + "its infantry goes by a written order, and meanwhile the agent writes that one anew with a retreat in the step to come: nobody runs (" + (began ? "" : "the order never began; ") + How(I) + "; " + Ran() + "; " + Told1() + ")");
            }

            /// <summary>To all of its army at once, and to one part after the other until nobody is left without such an order.</summary>
            private void StormToEverybody()
            {
                Storms(BothAway, ItsGuards);
                Runs(60);
                _check(_ranFrames == 0 && NobodyRuns && LoggedSoon("whole army retreats", 0).Count == 0, StormRule + "its plan sends every formation off: none of them runs, and there is no full retreat (" + How() + "; " + Ran() + "; " + LogSays() + ")");
                _check(_wavesOn.Last(), StormRule + "and its new men go on coming (" + OpenSince(0) + " of " + _wavesOn.Count + " frames open)");
                Storms(NobodyAway);
                foreach (string who in new[] { "infantry", "archers", "infantry" })
                {
                    WokenByTheGate(who == "archers");
                    Answers("{'wake': " + Last["n"] + ", 'orders': [{'formation': '" + who + "', 'do': 'retreat', 'why': 'away'}]}");
                    Waits1(700);
                    if (who == "archers") break;
                }
                _check(_ranFrames == 0 && !_theirs.GetFormation(I).IsAIControlled && !_theirs.GetFormation(R).IsAIControlled, StormRule + "in the fight it sends one part off and then the other: each is refused, and it leads on (" + How() + "; " + Ran() + ")");
                _check(Told1().Contains("infantry: retreat: not given, " + InAStorm) || Told1().Contains(InAStorm), StormRule + "and it is told why (" + Told1() + ")");
            }

            // ---------- nor does a detour ----------

            /// <summary>Whoever leads its army in the end: the game's plan doesn't give up a storm that the agent serves in.</summary>
            private void StormDetours()
            {
                foreach (var (what, plan, goes) in new (string, string, Action)[]
                {
                    ("it has never answered", null, () => Runs(100)),
                    ("a wake stays unanswered for over a minute", NobodyAway, () => { WokenByTheGate(); Runs(700); }),
                    ("its program is gone", NobodyAway, ProgramIsGone),
                    ("no further answer can come, the plan is used up", NobodyAway, () => { Stops(_files, "plan"); Until(() => Screen.Any(s => s.Contains(HasStopped)), Long); Waits1(400); }),
                    ("two answers in a row are lost", NobodyAway, () => { WokenByTheGate(); Refuses(); Waits1(500); WokenByTheGate(true); Refuses(); Waits1(700); }),
                    ("our own code fails, until the agent is out", NobodyAway, () => { _breaksIn = true; try { GateFalls(_outer); Waits1(700); } finally { _breaksIn = false; } Runs(20); })
                })
                {
                    _noProgram = Path.Combine(_dir, "nowhere", "none.exe");
                    try { Storms(plan); } finally { _noProgram = null; }
                    bool led = plan == null || !_theirs.GetFormation(I).IsAIControlled;
                    string asks = BattleStormPlan.Served == null ? "nobody says whether the agent serves" : "the agent serves: " + BattleStormPlan.Served(_theirs) + ", for my side: " + BattleStormPlan.Served(_mine);
                    Runs(60);                                 // its plan, where it runs, has seen the army whole
                    goes();
                    bool back = GivenBack1;
                    string rule = "battle-siege.nobody-gives-up: " + what + ": ";
                    _check(led && back, "battle-orders.given-back: a storm, and " + what + ": its army is the game's (" + (led ? "" : "it never led; ") + How() + ")");
                    foreach (float left in new[] { 0.5f, 0.2f, 0.05f, 0.01f }) { _powerLeft = left; Runs(30, room: !what.StartsWith("its program")); }
                    GateFalls(_outer); Runs(30, room: !what.StartsWith("its program"));      // the plan has to think anew
                    _check(_ranFrames == 0 && NobodyRuns, rule + "a hundredth of its strength is left, and the game's own plan would give the storm up: nobody is sent off, they fight on (" + Ran() + "; " + asks + "; " + LogSays() + ")");
                    List<string> would = LoggedSoon(@"the battle agent: the game's own siege plan would give the storm up now \(\d+ s\); it goes on, a storm is fought to the end");
                    _check(would.Count == 1, "contract 6, the log: " + what + ": that the plan would have given the storm up now stands there, once (" + would.Count + "; " + LogSays() + ")");
                }
            }

            /// <summary>With my key, or by changing sides, its army is the game's for good: then its plan may give up as ever.</summary>
            private void StormMyHand()
            {
                Storms(NobodyAway);
                _breaksIn = true; try { GateFalls(_outer); Waits1(700); } finally { _breaksIn = false; }
                Runs(20);
                _powerLeft = 0.05f;
                Runs(60);
                bool held = GivenBack1 && _ranFrames == 0 && PlanSays() != "Retreating";
                RetreatKeys.Down.Add(InputKey.LeftControl); RetreatKeys.Down.Add(InputKey.Delete); Beats(2); RetreatKeys.Down.Clear();
                Runs(60);
                _check(held && PlanSays() == "Retreating" && _ranFrames > 0, "contract 6: our code has failed until the agent is out for good, and the storm goes on; then I press Ctrl and Delete: from then on the game's own plan may give it up (" + (held ? "" : "it ran before; ") + How() + "; " + Ran() + ")");
                foreach (var (what, hand) in new (string, Action)[]
                {
                    ("I press Ctrl and Delete", () => { RetreatKeys.Down.Add(InputKey.LeftControl); RetreatKeys.Down.Add(InputKey.Delete); Beats(2); RetreatKeys.Down.Clear(); }),
                    ("I change sides", () => { foreach (var (o, name, team) in new (object, string, Team)[] { (_m.Teams, "_playerTeam", _theirs), (_m.Teams, "PlayerEnemy", _mine) }) Set(o, name, team); })
                })
                {
                    Storms(NobodyAway);
                    Runs(60);
                    hand();
                    Runs(30);
                    bool back = GivenBack1, calm = _ranFrames == 0;
                    _powerLeft = 0.05f;
                    Runs(60);
                    _check(back && calm && PlanSays() == "Retreating" && _ranFrames > 0, "battle-siege.nobody-gives-up: a storm, and " + what + ": from then on the game's own plan may give it up as ever (" + How() + "; " + Ran() + ")");
                }
            }

            // ---------- an attacker that stands idle ----------

            private bool StormIdles()
            {
                _asksAttack = new JObject { ["idle_after"] = 60, ["idle_losses"] = 2, ["enough_men"] = 25, ["retreat_men"] = 75, ["nearer"] = 20, ["wait_most"] = 30, ["waits_most"] = 1, ["asks_again"] = 60 };
                _moreOptions = new[] { "battle_attack = on", "battle_attack_idle = 60", "battle_attack_wait = 30", "battle_attack_waits = 1" };
                try { Storms("{'wake': 1, " + Stand + "}"); } finally { _asksAttack = null; _moreOptions = new string[0]; }
                return Last != null;
            }
            private string AllWakes(int after = 0) => string.Join(" ", Wakes().Where(x => (int)x["n"] > after).Select(x => x.ToString(Newtonsoft.Json.Formatting.None).Replace("\\\"", "\"")));

            private void StormIdle()
            {
                if (!StormIdles()) { _check(false, "battle-attack.asked: a storm: its agent is asked at all"); return; }
                JObject w = Wakes1(OnlyA, 0);
                _check(w != null && !AllWakes().Contains("or retreat"), "battle-attack.asked: it storms my castle, and all its men stand: it is asked for an attack alone (" + Whys() + ")");
                if (w == null) return;
                // it answers with a retreat of its whole army: that isn't one, and it isn't an attack
                int n = (int)w["n"];
                Answers(BothAway.Replace("'wake': 1", "'wake': " + n));
                w = Wakes1(OnlyC, n);
                string told = AllWakes(n);
                _check(w != null && told.Contains(OnlyTold) && told.Contains(InAStorm), "battle-attack.told-again: it answers with a retreat of its whole army: refused, it was no attack, and it is asked a last time, for an attack alone (" + string.Join(" / ", Wakes().Where(x => (int)x["n"] > n).Select(x => Texts(x["last"]) + "; " + Texts(x["why"]))) + ")");
                if (w == null) return;
                n = (int)w["n"];
                Answers(BothAway.Replace("'wake': 1", "'wake': " + n));
                bool over = Until(() => GivenBack1, Long);
                _check(over && Screen.Any(s => s.Contains("it didn't attack")) && !Screen.Any(s => s.Contains("nor retreated")), "battle-attack.handed-over: another retreat for an answer: the game's own AI has the army now, and my screen says why (" + How() + "; " + All0(Screen) + ")");
                _powerLeft = 0.01f;
                Runs(60);
                _check(over && _ranFrames == 0 && NobodyRuns, "battle-siege.nobody-gives-up: handed over for standing idle, and next to nothing is left of it: nobody is sent off (" + Ran() + ")");
                JObject later = Next(n, 40000);
                _check(later != null && AllWakes(n).Contains(OnlyLeads), "contract battle-attack 7: the next wake says that the game's AI leads, and that only an attack makes the agent lead again (" + (later == null ? "no wake" : Texts(later["why"]) + "; " + Texts(later["last"])) + ")");
                if (later == null) return;
                n = (int)later["n"];
                Answers(BothAway.Replace("'wake': 1", "'wake': " + n));
                Waits1(900);
                _check(GivenBack1 && NobodyRuns && _ranFrames == 0, "battle-attack.leads-again: a retreat of its whole army doesn't make it lead again, and nobody runs (" + How() + "; " + Ran() + ")");
                later = Next(n, 40000);
                _check(later != null && !AllWakes(n).Contains("or retreat") && !AllWakes(n).Contains("nor retreat") && AllWakes(n).Contains("the game's own AI leads your army until an answer attacks; this one didn't, and nothing of it was carried out"), "battle-attack.leads-again: and what it is told of that speaks of an attack alone (" + (later == null ? "no wake" : Texts(later["last"]) + "; " + Texts(later["why"])) + ")");
                if (later == null) return;
                Answers("{'wake': " + later["n"] + ", 'orders': [{'formation': 'infantry', 'do': 'charge', 'why': 'at them'}]}");
                _check(Until(() => !_theirs.GetFormation(I).IsAIControlled && Does(_theirs.GetFormation(I)).StartsWith("Charge"), Long), "battle-attack.leads-again: a charge does (" + How() + ")");
            }

            /// <summary>The same with a wait: what comes when it is over asks for an attack alone.</summary>
            private void StormIdleAsksNoRetreat()
            {
                if (!StormIdles()) return;
                JObject w = Wakes1(OnlyA, 0);
                if (w == null) { _check(false, "battle-attack.asked: it storms, stands idle and is asked (" + Whys() + ")"); return; }
                int n = (int)w["n"];
                Answers("{'wake': " + n + ", 'waits': {'for': 'the new men', 'seconds': 10}}");
                w = Wakes1(OnlyB, n);
                _check(w != null && !AllWakes().Contains("or retreat"), "battle-attack.may-wait: in a storm it may wait as before, and when the time is up it is asked for an attack alone (" + Whys() + ")");
            }

            // ---------- who panics ----------

            /// <summary>A man who has lost heart runs by himself: nobody holds him, and he is no retreat.</summary>
            private void StormPanics()
            {
                Storms(NobodyAway);
                Calls.Clear();
                Agent[] men = MenOf(_theirs.GetFormation(I)).Take(6).ToArray();
                Quietly(() => { foreach (Agent a in men) { StateOf(a, AgentState.Active); _agent.OnAgentFleeing(a); a.Formation = null; } });
                Runs(30);
                _check(men.All(a => a.Formation == null) && !Calls.Any(c => c.StartsWith("their ") && c.Contains("SetMovementOrder")), "battle-retreat.none-there: six of its men lose heart in a storm: nobody brings them back into their formation, and no order goes out for it (" + men.Count(a => a.Formation != null) + " back; " + All0(Calls.Where(c => c.StartsWith("their "))) + ")");
                int? fled = Now1("infantry")?.Fled;
                _check(fled == 6, "contract, a formation: they count as fled (" + fled + ")");
                foreach (Agent a in men) Goes(a, false, true);
                foreach (FormationClass k in new[] { I, R }) foreach (Agent a in MenOf(_theirs.GetFormation(k)).ToList()) Goes(a, false, true);
                Declared();
                Runs(20);
                string told = RetreatOf(IsOver());
                _check(told == null, "contract 3, over.json: its whole army panics and runs: that is no retreat of the agent's (" + told + ")");
            }

            // ---------- nobody stands, and men are still to come ----------

            /// <summary>The same in a battle of the agent's: the storm waits for its next men, a battle in the open doesn't.</summary>
            private void StormNobodyStands()
            {
                foreach (var (what, begins, waits1) in new (string, Action, bool)[]
                {
                    ("a storm of the agent's", () => Storms(NobodyAway), true), ("it attacks in the open", () => Open1("field battle", true), true), ("it defends in the open", () => Open1("field battle", false), true), ("it comes at my siege camp", () => Open1(CampKind, true), true),
                    ("it comes out of a besieged place", () => Open1(SallyKind, true), true), ("its own walls are stormed", () => Open1(StormKind, false, () => Castle(true)), true), ("a check lets it retreat in the open", () => { _mayRetreat = true; try { Open1("field battle", true); } finally { _mayRetreat = false; } }, false)
                })
                {
                    begins();
                    EndOfTheGame();
                    LooksWhoStands();
                    Quietly(() => Runs2(_theirs, true));
                    Screen.Clear();
                    float from = _m.CurrentTime, at = -1, said = -1;
                    for (int i = 0; i < 1000 && at < 0; i++) { Beats(); Clock(); if (i % 20 == 0) Alive(); if (i % 10 == 0) { LooksWhoStands(); if (_end.IsEnemySideRetreating) at = _m.CurrentTime - from; } if (said < 0 && Screen.Any(s => s.Contains(MoreOnTheirWay))) said = _m.CurrentTime - from; }
                    if (waits1) _check(said >= 1 && said <= 4 && Screen.Count(s => s.Contains(MoreOnTheirWay)) == 1, "contract 6: " + what + ": when it has waited some two seconds I read on the screen that more of them are on their way, once (after " + N0(said) + " s; " + All0(Screen) + ")");
                    else _check(said < 0, "contract 6: " + what + ": nothing of it is on the screen (" + All0(Screen) + ")");
                    if (waits1) _check(at >= 59 && at <= 60 + 8 + 4, "battle-retreat.next-men-go-on: " + what + ": nobody of it stands, and men are still to come: the battle waits for them for sixty seconds, not for ever (" + N0(at) + " s)");
                    else _check(at >= 7 && at <= 12, "contract 6: " + what + ": it ends as the game has it (" + N0(at) + " s)");
                }
                // the battle is decided while it waits
                Storms(NobodyAway);
                EndOfTheGame();
                LooksWhoStands();
                Quietly(() => Runs2(_theirs, true));
                for (int i = 0; i < 200; i++) { Beats(); Clock(); if (i % 20 == 0) Alive(); if (i % 10 == 0) LooksWhoStands(); }
                bool waits = !_end.IsEnemySideRetreating;
                Declared();
                float decided = _m.CurrentTime, over = -1;
                for (int i = 0; i < 300 && over < 0; i++) { Beats(); Clock(); if (i % 20 == 0) Alive(); if (i % 10 == 0) { LooksWhoStands(); if (_end.IsEnemySideRetreating) over = _m.CurrentTime - decided; } }
                _check(waits && over >= 0 && over <= 12, "battle-retreat.next-men-go-on: it waits, and after twenty seconds the battle is decided: from then on nothing is changed (" + (waits ? "" : "it didn't wait; ") + "over " + N0(over) + " s later)");
            }
            private const string MoreOnTheirWay = "More of the enemy's men are still on their way: the battle isn't over yet.";

            /// <summary>Another battle of the agent's, in which it leads and everybody stands; men of both sides are still to come.</summary>
            private void Open1(string kind, bool attacks, Action more = null, string plan = NobodyAway)
            {
                LogBegins();
                Screen.Clear();
                _kindSaid = kind;
                try { Theirs(() => { more?.Invoke(); RetreatWaves(attacks ? 120 : 340, attacks ? 340 : 120); }, attacks); } finally { _kindSaid = null; }
                Until(() => Last != null, Long);
                Set(_m, "InputManager", new RetreatKeys(Of(typeof(Mission), "InputManager").FieldType).GetTransparentProxy());
                if (plan != null) Starts(plan);
            }

            // ---------- falling back at the field's edge ----------

            private const string AtTheEdge = "it has come to the field's edge, and there is no \"retreat\" in this battle; it holds its ground", RightBehind = "the field's edge is right behind it, and there is no \"retreat\" in this battle";
            private const string Back = "{'formation': 'infantry', 'do': 'fall back', 'target': 'their infantry', 'why': 'back'}";
            private static Vec2 MiddleOf(IEnumerable<Agent> men) { Vec2 s = Vec2.Zero; int n = 0; foreach (Agent a in men) { s += a.Position.AsVec2; n++; } return n == 0 ? s : s * (1f / n); }
            /// <summary>The field ends so many metres behind the middle of its infantry, seen from my infantry. Or only a strip is outside.</summary>
            private void EdgeBehind(float from, float to = 1e6f)
            {
                Vec2 mid = MiddleOf(MenOf(_theirs.GetFormation(I))), mine = MiddleOf(MenOf(_mine.GetFormation(I))), away = mid - mine;
                away *= 1f / away.Length;
                _edge = p => { float d = (p.x - mid.x) * away.x + (p.y - mid.y) * away.y; return d < from || d > to; };
            }
            private bool BacksI => Does(_theirs.GetFormation(I)) == "FallBack";
            private string LastTold(int after) => string.Join(" | ", Wakes().Where(x => (int)x["n"] > after).Select(x => Texts(x["why"]) + " " + Texts(x["last"]) + " " + Texts(x["changes"])));

            private void FallsBack()
            {
                const string rule = "battle-retreat.stops-at-the-edge: ";
                string[] quiet = { "battle_quiet_most = 30" };
                foreach (var (what, from, to, begins) in new (string, float, float, Action)[]
                {
                    ("a storm, 14 m behind its middle the field ends", 14f, 1e6f, () => Storms(NobodyAway)), ("a storm, 5 m behind it", 5f, 1e6f, () => Storms(NobodyAway)), ("a storm, only a strip from 5 to 10 m behind it lies outside", 5f, 10f, () => Storms(NobodyAway)),
                    ("it attacks in the open, 14 m behind it", 14f, 1e6f, () => Open1("field battle", true)), ("it defends in the open, 5 m behind it", 5f, 1e6f, () => Open1("field battle", false)), ("at my siege camp, 5 m behind it", 5f, 1e6f, () => Open1(CampKind, true)),
                    ("it comes out of a besieged place, 5 m behind it", 5f, 1e6f, () => Open1(SallyKind, true)), ("its own walls are stormed, 5 m behind it", 5f, 1e6f, () => Open1(StormKind, false, () => Castle(true)))
                })
                {
                    _moreOptions = quiet;
                    try { begins(); } finally { _moreOptions = new string[0]; }
                    EdgeBehind(60);
                    Woken();
                    Answers("{'wake': " + Last["n"] + ", 'orders': [" + Back + "]}");
                    bool began = Until(() => BacksI, Long);
                    Runs(40);
                    bool on = BacksI;
                    EdgeBehind(16.5f);
                    Runs(40);
                    bool still = BacksI;
                    int had = (int)Last["n"];
                    EdgeBehind(from, to);
                    Beats();
                    _check(!BacksI, "contract 6: " + what + ": it is halted in the very frame in which that is so (" + How(I) + ")");
                    Runs(30);
                    _check(began && on && still, rule + "the field ends 60 m behind it, and then 16.5 m: it goes on falling back (" + began + ", " + on + ", " + still + "; " + How(I) + ")");
                    _check(!BacksI && Does(_theirs.GetFormation(I)) != "Retreat" && !_theirs.GetFormation(I).IsAIControlled, rule + what + ": it stops, and stays under the agent's orders (" + How(I) + ")");
                    if ((int)Last["n"] == had) Woken();
                    string told = LastTold(had);
                    _check(told.Contains(" ended: " + AtTheEdge), "contract 6: " + what + ": and it is told why, word for word (" + told + ")");
                    had = (int)Last["n"];
                    Answers("{'wake': " + had + ", 'orders': [" + Back + "]}");
                    Waits1(700);
                    Woken();
                    told = LastTold(had);
                    _check(!BacksI && told.Contains(RightBehind), rule + what + ": told to fall back there, it is refused, with the reason (" + How(I) + "; " + told + ")");
                }
                // while the other orders of the same answer are still being given
                Storms(NobodyAway, () => { foreach (FormationClass k in new[] { C, H }) for (int i = 0; i < 6; i++) Man(_theirs, k, _nearThem - 40 - i, k == C ? 60 : -60).Formation = _theirs.GetFormation(k); });
                EdgeBehind(60);
                string[] names = FieldOf().Moment(true, true, null).Own.Select(x => x.Name).ToArray();
                WokenByTheGate();
                int first = -1, halted = -1, frame = 0;
                Action before = _afterAgent;
                _afterAgent = () => { before?.Invoke(); frame++; if (BacksI && first < 0) { first = frame; EdgeBehind(5); } else if (first >= 0 && halted < 0 && !BacksI) halted = frame; };
                Answers("{'wake': " + Last["n"] + ", 'orders': [" + Back + ", " + string.Join(", ", names.Where(x => x != "infantry").Select(x => "{'formation': '" + x + "', 'do': 'stop', 'why': 'hold'}")) + "]}");
                Until(() => halted >= 0, Long);
                _afterAgent = before;
                _check(first >= 0 && halted == first + 1, "contract 6: the field's edge is there as soon as it begins to fall back, and the same answer has orders for " + (names.Length - 1) + " other formations: it is halted with the next frame, however many of them are still to be given (began in frame " + first + ", halted in " + halted + ")");
                // what was to follow comes
                Storms(NobodyAway);
                EdgeBehind(60);
                WokenByTheGate();
                Answers("{'wake': " + Last["n"] + ", 'orders': [{'formation': 'infantry', 'do': 'fall back', 'target': 'their infantry', 'then': {'do': 'charge'}, 'why': 'back, then at them'}]}");
                bool backs = Until(() => BacksI, Long);
                EdgeBehind(14);
                Runs(30);
                _check(backs && Does(_theirs.GetFormation(I)).StartsWith("Charge"), rule + "a charge was to follow: at the edge it comes (" + (backs ? "" : "it never fell back; ") + How(I) + ")");
                // as a step of a written order
                Storms("{'wake': 1, 'write': [{'name': 'back', 'definition': {'name': 'back', 'start': 'a', 'steps': {'a': {'order': {'do': 'fall back'}, 'rules': [{'if': 'seconds_in_step > 30', 'go_on': 'b'}]}, 'b': {'order': {'do': 'charge'}, 'rules': [{'if': 'false', 'end': true}]}}}}], "
                     + "'orders': [{'formation': 'infantry', 'do': 'rules', 'order': 'back', 'why': 'back'}, {'formation': 'archers', 'do': 'stop', 'why': 'hold'}]}", () => EdgeBehind(60));
                backs = Until(() => BacksI, Long);
                int n = (int)Last["n"];
                EdgeBehind(5);
                Runs(40);
                bool stands = !BacksI && Does(_theirs.GetFormation(I)) != "Retreat" && !Does(_theirs.GetFormation(I)).StartsWith("Charge");
                string stood = How(I);
                _check(backs && stands && !LastTold(n).Contains("field's edge"), rule + "a step of a written order: at the edge it stands there, without a word (" + (backs ? "" : "it never fell back; ") + stood + "; " + LastTold(n) + ")");
                _check(Until(() => Does(_theirs.GetFormation(I)).StartsWith("Charge"), Long), "contract 6: and its rules are read on: when the time of that step is up, the next one comes (" + How(I) + ")");
                // what can't be told counts as inside
                Storms(NobodyAway);
                EdgeBehind(60);
                WokenByTheGate();
                Answers("{'wake': " + Last["n"] + ", 'orders': [" + Back + "]}");
                backs = Until(() => BacksI, Long);
                _edge = p => throw new InvalidOperationException("the field's edge isn't known");
                try { Runs(40); } finally { _edge = null; }
                _check(backs && BacksI && !_theirs.GetFormation(I).IsAIControlled, "contract 6: whether that place is outside can't be told: it counts as inside (" + How(I) + ")");
            }

            /// <summary>It is given this as soon as something wakes it: twelve of its archers fall.</summary>
            private void Woken2(string order)
            {
                int had = (int)Last["n"];
                foreach (Agent a in MenOf(_theirs.GetFormation(R)).Take(9).ToList()) Fell(a, _me);
                if (Next(had, Long) == null) { _check(false, "contract, woken: nine of its ten archers have fallen"); return; }
                Answers("{'wake': " + Last["n"] + ", 'orders': [" + order + "]}");
                Waits1(700);
            }
            /// <summary>For my own men falling back stays as it was, and where a check allows a retreat.</summary>
            private void FallsBackElsewhere()
            {
                // where a check allows a retreat falling back stays what the game makes of it
                _mayRetreat = true;
                try { _edge = null; Open1("field battle", true); } finally { _mayRetreat = false; }
                EdgeBehind(5);
                Woken2(Back);
                Runs(40);
                _check(BacksI && !Told1().Contains("field's edge"), "contract 6: a check lets it retreat in the open: right at the edge it is told to fall back, and does, as the game has it (" + How(I) + "; " + Told1() + ")");
                foreach (bool storming in new[] { true, false })
                {
                    Siege(storming);
                    Vec2 mid = MiddleOf(MenOf(F(I)));
                    _edge = p => (p - mid).Length < 4;
                    MySideTaken t = Give(Orders(Order(I, "'do': 'fall back'")));
                    Frames(30);
                    string said = All0(t.Refused.Concat(_lieutenant.Since()));
                    _check(Does(F(I)) == "FallBack" && !said.Contains("field's edge"), "contract 6: my lieutenant, where I " + (storming ? "storm" : "hold") + " a castle: nothing of it is for my men (" + Does(F(I)) + "; " + said + ")");
                }
                _now = null;
            }

            // ---------- the game's own plan in the open ----------

            /// <summary>Any other plan: it suits an army a little, always.</summary>
            private sealed class SomePlan : TacticComponent
            {
                public SomePlan(Team t) : base(t) { }
                protected override float GetTacticWeight() => 0.01f;
                protected override void ManageFormationCounts() { }
                public override void TickOccasionally() { }
            }
            private TacticCoordinatedRetreat _open; private TeamAIGeneral _chooser;
            /// <summary>In the open the game's AI chooses among its plans every five seconds. Here it has two: some other one, and the one that leads its army off, which suits it better the weaker it is.</summary>
            private void PlansInTheOpen(Team team)
            {
                _open = new TacticCoordinatedRetreat(team);
                _chooser = Bare<TeamAIGeneral>();
                Fill(_chooser);
                Set(_chooser, "Mission", _m); Set(_chooser, "Team", team);
                Set(_chooser, "_availableTactics", new List<TacticComponent> { new SomePlan(team), _open });
                _powerLeft = 1;
            }
            private static float Weight(TacticComponent plan) => (float)typeof(TacticComponent).GetMethod("GetTacticWeight", All).Invoke(plan, null);
            /// <summary>The game's own choice, twice, as it stands now: is it the plan that leads the army off?</summary>
            private bool LeadsOff { get { Quietly(() => { for (int i = 0; i < 2; i++) typeof(TeamAIComponent).GetMethod("MakeDecision", All).Invoke(_chooser, null); }); return Of(typeof(TeamAIComponent), "_currentTactic").GetValue(_chooser) is TacticCoordinatedRetreat; } }
            private string Weighs() => "leading off weighs " + Weight(_open).ToString("0.00", CultureInfo.InvariantCulture) + ", and the game's choice is " + (Of(typeof(TeamAIComponent), "_currentTactic").GetValue(_chooser)?.GetType().Name ?? "none");

            private void OpenPlanOfTheGame()
            {
                Func<Team, bool> served = BattleOpenPlan.Served;
                try
                {
                    BattleOpenPlan.Served = null;
                    Fresh(); Quietly(() => Soldiers(true)); _agent = null; _afterAgent = null;
                    PlansInTheOpen(_theirs);
                    float whole = Weight(_open); _powerLeft = 0.25f; float weak = Weight(_open); bool off = LeadsOff; string plain = Weighs();
                    _check(off && weak > 0, "battle-retreat.open-plan: on this bench the game's AI would lead an army off of which a quarter is left (whole " + whole.ToString("0.00", CultureInfo.InvariantCulture) + "; then " + plain + ")");
                    var asked = new List<Team>();
                    BattleOpenPlan.Served = t => { asked.Add(t); return t == _theirs; };
                    foreach (float left in new[] { 1f, 0.5f, 0.25f, 0.05f, 0.001f })
                    {
                        _powerLeft = left;
                        PlansInTheOpen(_theirs); _powerLeft = left;
                        float w = Weight(_open);
                        _check(w == BattleOpenPlan.Never && w < 0 && !LeadsOff, "battle-retreat.nobody-leads-off: the agent serves, and " + (left * 100).ToString("0.#", CultureInfo.InvariantCulture) + " percent of its strength is left: that plan weighs less than any other (" + Weighs() + ")");
                    }
                    _check(asked.Count > 0 && asked.All(t => t == _theirs), "contract 6: it is asked about the plan's own side");
                    // it is that plan already, and then the agent serves
                    BattleOpenPlan.Served = t => false; PlansInTheOpen(_theirs); _powerLeft = 0.25f; bool had1 = LeadsOff;
                    BattleOpenPlan.Served = t => t == _theirs; bool still1 = LeadsOff;
                    _check(had1 && !still1, "battle-retreat.nobody-leads-off: the game has chosen that plan already when the agent serves: at its next choice it takes another (" + Weighs() + ")");
                    PlansInTheOpen(_mine); _powerLeft = 0.25f;
                    _check(LeadsOff, "contract 6: my own army's plan is left alone meanwhile (" + Weighs() + ")");
                    PlansInTheOpen(_theirs); _powerLeft = 0.25f;
                    BattleOpenPlan.Served = t => false;
                    _check(Math.Abs(Weight(_open) - weak) < 1e-4, "contract 6: the agent serves no longer: the plan has its own weight again (" + Weighs() + ")");
                }
                finally { BattleOpenPlan.Served = served; }
            }

            private void OpenDetours()
            {
                foreach (var (battle, kind, attacks) in new[] { ("it attacks in the open", "field battle", true), ("at my siege camp, from outside", CampKind, true), ("it defends in the open", "field battle", false), ("it comes out of a besieged place", SallyKind, true) })
                    foreach (var (what, plan, goes) in new (string, string, Action)[]
                    {
                        ("it has never answered", null, () => Runs(60)), ("it leads", NobodyAway, () => Runs(5)),
                        ("a wake stays unanswered for over a minute", NobodyAway, () => { Woken(); Runs(700); }),
                        ("its program is gone", NobodyAway, ProgramIsGone),
                        ("no further answer can come, the plan is used up", NobodyAway, () => { Stops(_files, "plan"); Until(() => Screen.Any(s => s.Contains(HasStopped)), Long); Waits1(400); }),
                        ("two answers in a row are lost", NobodyAway, () => { Woken(); Refuses(); Waits1(500); Woken(); Refuses(); Waits1(700); }),
                        ("our own code fails, until the agent is out", NobodyAway, () => { _breaksIn = true; try { Runs(400); Waits1(700); } finally { _breaksIn = false; } Runs(20); })
                    }.Where(x => battle == "it attacks in the open" || x.Item1 == "it has never answered" || x.Item1.StartsWith("a wake")))
                    {
                        _noProgram = Path.Combine(_dir, "nowhere", "none.exe"); _moreOptions = new[] { "battle_quiet_most = 30" };
                        try { Open1(kind, attacks, null, plan); } finally { _noProgram = null; _moreOptions = new string[0]; }
                        goes();
                        bool led = what == "it leads";
                        PlansInTheOpen(_theirs);
                        _powerLeft = 0.25f;
                        string rule = "battle-retreat.nobody-leads-off: " + battle + ", and " + what + ": ";
                        _check(GivenBack1 == !led, "battle-orders.given-back: " + battle + ", and " + what + ": its army is " + (led ? "its own" : "the game's") + " (" + How() + ")");
                        _check(!LeadsOff && Weight(_open) < 0, rule + "a quarter of its strength is left, and the game's AI would lead it off: that plan can't be chosen (" + Weighs() + ")");
                        PlansInTheOpen(_mine); _powerLeft = 0.25f;
                        _check(LeadsOff, "contract 6: " + battle + ", and " + what + ": for my own army it can (" + Weighs() + ")");
                    }
                // the same where a check allows a retreat: nothing is installed for that battle
                _mayRetreat = true;
                try { Open1("field battle", true); } finally { _mayRetreat = false; }
                PlansInTheOpen(_theirs); _powerLeft = 0.25f;
                _check(LeadsOff, "contract 6: where a check allows a retreat the game's AI has all its plans (" + Weighs() + ")");
            }

            private void OpenMyHand()
            {
                foreach (var (what, hand) in new (string, Action)[]
                {
                    ("I press Ctrl and Delete", () => { RetreatKeys.Down.Add(InputKey.LeftControl); RetreatKeys.Down.Add(InputKey.Delete); Beats(2); RetreatKeys.Down.Clear(); }),
                    ("I change sides", () => { foreach (var (o, name, team) in new (object, string, Team)[] { (_m.Teams, "_playerTeam", _theirs), (_m.Teams, "PlayerEnemy", _mine) }) Set(o, name, team); })
                })
                    foreach (bool out1 in new[] { false, true })
                    {
                        Open1("field battle", true);
                        if (out1) { _breaksIn = true; try { foreach (Agent a in MenOf(_theirs.GetFormation(R)).Take(9).ToList()) Fell(a, _me); Runs(400); Waits1(700); } finally { _breaksIn = false; } Runs(20); }
                        PlansInTheOpen(_theirs); _powerLeft = 0.25f;
                        bool held = !LeadsOff;
                        hand();
                        Runs(20);
                        bool leads1 = LeadsOff;
                        string weighs = Weighs();
                        PlansInTheOpen(_mine); _powerLeft = 0.25f;
                        _check(LeadsOff, "contract 6: " + what + ": nor is the army held that was mine before (" + Weighs() + ")");
                        _check(held && GivenBack1 && leads1, "contract 6: in the open, " + (out1 ? "the agent is out for good after errors of ours, and then " : "") + what + ": from then on the game's AI may lead its army off as ever (" + (held ? "" : "it could before; ") + How() + "; " + weighs + ")");
                    }
            }

            /// <summary>The log says it as the agent is attached.</summary>
            private void SaidAsItServes()
            {
                const string line = "the battle agent: this battle is fought to the end, there is no retreat in it, and the game's own AI doesn't lead its army off either";
                foreach (var (what, begins, says) in new (string, Action, bool)[]
                {
                    ("a storm", () => Storms(null), true), ("it attacks in the open", () => Open1("field battle", true, null, null), true), ("it defends in the open", () => Open1("field battle", false, null, null), true), ("its own walls are stormed", () => Open1(StormKind, false, () => Castle(true), null), true),
                    ("a check lets it retreat", () => { _mayRetreat = true; try { Open1("field battle", true, null, null); } finally { _mayRetreat = false; } }, false)
                })
                {
                    begins();
                    int n = LoggedSoon("this battle is fought to the end", says ? 1 : 0).Count, whole = Logged(System.Text.RegularExpressions.Regex.Escape(line)).Count;
                    _check(says ? n == 1 && whole == 1 : n == 0, "contract 6, the log: " + what + ": " + (says ? "as the agent is attached it says that there is no retreat, and that the game's AI doesn't lead its army off either, once" : "nothing of it") + " (" + n + ", " + whole + "; " + LogSays() + ")");
                }
            }

            // ---------- a storm without an agent ----------

            /// <summary>The same storm, and no agent of ours is in the battle: the game's plan does what it always did.</summary>
            private void StormNobodyServes()
            {
                _holds = true;
                try { Fresh(); Quietly(() => Soldiers(true)); Quietly(() => Castle(false)); } finally { _holds = false; }
                _afterAgent = null;
                _agent = null;
                Quietly(() => { foreach (Formation f in _theirs.FormationsIncludingSpecialAndEmpty) f.SetControlledByAI(true); });
                PlanOfTheGame(_theirs);
                Action game = _afterAgent;
                void Goes1(int n) { for (; n > 0; n--) { Set(_m, "_cachedMissionTime", _m.CurrentTime + 0.1f); game(); } }
                Goes1(60);
                _powerLeft = 0.05f;
                Goes1(60);
                _check(PlanSays() == "Retreating" && _ranFrames > 0, "battle-siege.nobody-gives-up: a storm of theirs in which no agent serves stays the game's: it is given up as ever (" + Ran() + ")");
                _afterAgent = null;
            }
        }
    }
}
