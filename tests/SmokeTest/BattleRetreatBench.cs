using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Remoting.Messaging;
using System.Runtime.Remoting.Proxies;
using System.Runtime.Serialization;
using System.Text.RegularExpressions;
using BannerlordAgents.Battle;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using TaleWorlds.Core;
using TaleWorlds.InputSystem;
using TaleWorlds.MountAndBlade;
using Path = System.IO.Path;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// No battle in the open has a retreat, and what would become of one of its whole army, on the game's own types (ontology/contracts/battle-retreat.md, sections 1, 3 and 4): the refusals in the open; and, where a check allows
        /// one (battle-retreat.lies-still), a full retreat that
        /// goes on by itself, men who come late, the battle that is declared decided meanwhile, the game's own switch for new men, and what is written down of it. On the bench of the enemy's agent (TheirAgentUnit.cs).
        /// Written from the entries and the contract alone.
        /// </summary>
        private static void BattleRetreatBenchTests(string root)
        {
            AppDomain own = AppDomain.CreateDomain("the enemy's retreat", null, AppDomain.CurrentDomain.SetupInformation);
            try
            {
                var bench = (MyFormationsUnit)own.CreateInstanceAndUnwrap(typeof(MyFormationsUnit).Assembly.FullName, typeof(MyFormationsUnit).FullName);
                foreach (string line in bench.RunRetreat(Path.Combine(root, "their-retreat", DateTime.Now.ToString("HHmmssfff", CultureInfo.InvariantCulture)))) Check(line[0] == '+', line.Substring(1));   // a folder of its own each time: an answer left from an earlier run would count as a new one
            }
            finally { AppDomain.Unload(own); }
        }
    }

    internal sealed partial class MyFormationsUnit
    {
        public string[] RunRetreat(string dir)
        {
            InstalledGame.Find();
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            GoRetreat(dir);
            return _lines.ToArray();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void GoRetreat(string dir)
        {
            try { new Field(Check, dir).RunRetreat(); }
            catch (Exception e) { Check(false, "contract: the enemy's retreat could be tried on the game's own types (" + (e.InnerException ?? e).ToString().Replace("\r\n", " | ") + ")"); }
        }

        private sealed partial class Field
        {
            private const string ToTheEnd = "this battle is fought to the end: there is no \"retreat\" here", WithAGarrison = "the men of a besieged place fight on your side, and it falls when your side loses: there is no \"retreat\" here", CampKind = "battle at a siege camp", SallyKind = "sally from a besieged place";
            private const string BothAway = "{'wake': 1, 'orders': [{'formation': 'infantry', 'do': 'retreat', 'why': 'away'}, {'formation': 'archers', 'do': 'retreat', 'why': 'away'}]}";
            private const string OneAway = "{'wake': 1, 'orders': [{'formation': 'infantry', 'do': 'retreat', 'why': 'away'}, {'formation': 'archers', 'do': 'stop', 'why': 'hold'}]}";
            private const string NobodyAway = "{'wake': 1, 'orders': [{'formation': 'infantry', 'do': 'stop', 'why': 'hold'}, {'formation': 'archers', 'do': 'stop', 'why': 'hold'}]}";

            public void RunRetreat()
            {
                TheirsReady();
                RetreatReady();
                foreach (Action part in GroupPieces.Steps(new Action[] { RetreatInTheOpen, RetreatInASally, RetreatWhereItAttacks, RetreatWithItsGuards, RetreatIsFull, RetreatWhenTheLastFall, RetreatOfOneOnly, RetreatStandsAlone, RetreatAndMyHand, RetreatLateComers, RetreatBeforeItIsTold, RetreatIsLedOff, RetreatWithoutAResult, RetreatNobodyAfter, RetreatOfMine }, nameof(RetreatStandsAlone), nameof(RetreatAndMyHand)))
                    try { _kindSaid = null; _mayRetreat = part != RetreatInTheOpen && part != RetreatNobodyAfter && part != RetreatOfMine; part(); }
                    catch (Exception e) { _check(false, "contract: " + part.Method.Name + " ran to its end without an exception (" + (e.InnerException ?? e).ToString().Replace("\r\n", " | ") + ")"); }
                    finally { _kindSaid = null; _mayRetreat = false; _breaksIn = false; RetreatKeys.Down.Clear(); }
            }

            // ---------- the bench ----------

            /// <summary>Nothing is started from here, whatever the code tries when the battle room is gone; keys can be pressed; a fault can be put in; and what our module has patched on the game's spawner is patched here too.</summary>
            private void RetreatReady()
            {
                var h = new Harmony("smoketest.their-retreat");
                h.Patch(AccessTools.Method(typeof(System.Diagnostics.Process), "Start", new Type[0]), prefix: new HarmonyMethod(typeof(Field).GetMethod("StartsNothing", All)));
                foreach (MethodInfo m in typeof(BattleField).GetMethods(All).Where(m => m.Name == "Moment" && m.DeclaringType == typeof(BattleField))) h.Patch(m, prefix: new HarmonyMethod(typeof(Field).GetMethod("BreaksHere", All)));
                foreach (FieldInfo f in typeof(Input).GetFields(All)) if (f.IsStatic && f.FieldType.IsInterface) f.SetValue(null, new RetreatKeys(f.FieldType).GetTransparentProxy());
                Type[] ours;
                try { ours = typeof(BattleAgent).Assembly.GetTypes(); } catch (ReflectionTypeLoadException e) { ours = e.Types.Where(t => t != null).ToArray(); }
                foreach (Type t in ours.Where(t => t.Namespace == "BannerlordAgents.Battle"))
                    try { if (HarmonyMethodExtensions.GetFromType(t).Any(m => m.declaringType != null && (typeof(IMissionAgentSpawnLogic).IsAssignableFrom(m.declaringType) || m.declaringType == typeof(BattleReinforcementsSpawnController)))) h.CreateClassProcessor(t).Patch(); } catch (Exception) { }
            }
            private static bool StartsNothing(ref bool __result) { __result = false; return false; }
            private static bool _breaksIn;
            private static bool BreaksHere() { if (_breaksIn) throw new InvalidOperationException("a fault the check has put in"); return true; }

            /// <summary>A keyboard on which the check presses keys.</summary>
            private sealed class RetreatKeys : RealProxy
            {
                public static readonly HashSet<InputKey> Down = new HashSet<InputKey>();
                public RetreatKeys(Type t) : base(t) { }
                public override IMessage Invoke(IMessage msg)
                {
                    var c = (IMethodCallMessage)msg;
                    Type r = ((MethodInfo)c.MethodBase).ReturnType;
                    object o = r.IsValueType && r != typeof(void) ? Activator.CreateInstance(r) : null;
                    object[] args = c.Args;
                    if (r == typeof(bool) && args.Length > 0 && args[0] is InputKey k && !c.MethodName.Contains("Released")) o = Down.Contains(k);
                    if (r == typeof(bool) && c.MethodName == "IsControlDown") o = Down.Contains(InputKey.LeftControl);
                    return new ReturnMessage(o, args, args.Length, c.LogicalCallContext, c);
                }
            }

            private DefaultBattleMissionAgentSpawnLogic _waves;            // the game's own spawner: one switch for each side
            private readonly List<bool> _wavesOn = new List<bool>();       // after each frame: may new men of the enemy's side come? When everybody else has had his turn, as in the game, where the spawner's is the last
            private float? _allRun;                                        // the battle's time when both its formations were first seen on a retreat
            private bool AreAway() => new[] { I, R }.Select(k => _theirs.GetFormation(k)).All(f => f.CountOfUnits == 0 || Does(f) == "Retreat") && new[] { I, R }.Any(k => _theirs.GetFormation(k).CountOfUnits > 0);

            /// <summary>So many men of each side are still to come, and the game's own part watches over them: it stops a side's new men while every formation of it retreats, and lets them come again once one doesn't.</summary>
            private void RetreatWaves(int defenders, int attackers)
            {
                var s = Bare<DefaultBattleMissionAgentSpawnLogic>();
                List<MissionSpawnPhase> Left(int n) { var p = Bare<MissionSpawnPhase>(); Set(p, "RemainingSpawnNumber", n); return new List<MissionSpawnPhase> { p }; }
                Set(s, "_phases", new[] { Left(defenders), Left(attackers) });
                Type side = Of(s.GetType(), "_battleSideSpawnContexts").FieldType.GetElementType();
                Array sides = Array.CreateInstance(side, 2);
                for (int i = 0; i < 2; i++) { object o = FormatterServices.GetUninitializedObject(side); Set(o, "TroopSpawnActive", true); sides.SetValue(o, i); }
                Set(s, "_battleSideSpawnContexts", sides);
                Set(s, "Mission", _m);
                var watch = new BattleReinforcementsSpawnController();
                Set(watch, "Mission", _m);
                foreach (MissionLogic l in new MissionLogic[] { s, watch }) { ((System.Collections.IList)_m.MissionBehaviors).Add(l); ((System.Collections.IList)_m.MissionLogics).Add(l); }
                watch.OnBehaviorInitialize();
                watch.AfterStart();
                _waves = s; _wavesOn.Clear(); _allRun = null;
                BattleSideEnum theirs = _theirs.Side;
                _afterAgent = () => { watch.OnMissionTick(0.1f); _wavesOn.Add(s.IsSideSpawnEnabled(theirs)); if (_allRun == null && AreAway()) _allRun = _m.CurrentTime; };
            }
            /// <summary>In how many of the last frames new men of the enemy's side might have come.</summary>
            private int OpenSince(int from) => _wavesOn.Skip(from).Count(x => x);

            /// <summary>Its agent comes at my siege camp from outside, where it may retreat; 340 of its men and 120 of mine are still to come. Half a minute without anything wakes it, the least that battle.txt takes.</summary>
            private void RetreatAtTheCamp(string plan, Action more = null)
            {
                LogBegins();
                _kindSaid = CampKind;
                _moreOptions = new[] { "battle_quiet_most = 30" };
                try { Theirs(() => { _nearThem = MiddleOf(MenOf(_theirs.GetFormation(I))).x; more?.Invoke(); RetreatWaves(120, 340); }, true); } finally { _kindSaid = null; _moreOptions = new string[0]; }
                Until(() => Last != null, Long);
                Set(_m, "InputManager", new RetreatKeys(Of(typeof(Mission), "InputManager").FieldType).GetTransparentProxy());
                if (plan != null) Starts(plan);
            }
            private float _nearThem;          // how far along the field its infantry stands: whoever comes, comes near it
            private const int Long = 15000;   // ms: for what is to come, when the computer is busy with something else; it ends as soon as it is there
            /// <summary>So long nothing more is awaited: at least so many ms, and enough frames for an answer to be taken.</summary>
            private void Waits1(int ms) { var since = System.Diagnostics.Stopwatch.StartNew(); for (int i = 0; i < ms / 8 || since.ElapsedMilliseconds < ms; i++) { Alive(); Beats(); System.Threading.Thread.Sleep(5); } }
            /// <summary>Its plan is given, the fight begins, and to that it has nothing to add.</summary>
            private void Starts(string plan)
            {
                int n = (int)Last["n"];
                Answers(plan);
                JObject fight = Next(n, Long);
                if (fight != null) Answers("{'wake': " + fight["n"] + ", 'orders': []}");
                Waits1(700);
            }
            /// <summary>The battle runs on; its program shows that it lives, or doesn't.</summary>
            private void Runs(int frames, bool room = true) { for (int i = 0; i < frames; i++) { if (room && i % 20 == 0) Alive(); Beats(); } }

            private string How(FormationClass k) { Formation f = _theirs.GetFormation(k); return Does(f) + (f.IsAIControlled ? ", the game leads" : ""); }
            private string How() => "infantry " + How(I) + ", archers " + How(R);
            private bool Runs1(FormationClass k) { Formation f = _theirs.GetFormation(k); return Does(f) == "Retreat" && !f.IsAIControlled; }
            private bool AllAway => Runs1(I) && Runs1(R);
            private bool GivenBack1 => _theirs.GetFormation(I).IsAIControlled && _theirs.GetFormation(R).IsAIControlled;
            private string Told1() => string.Join(" | ", Wakes().Select(x => Texts(x["why"]) + " " + Texts(x["last"]) + " " + Texts(x["changes"])));

            /// <summary>A man of theirs is no longer on the field, in the game's order: first his army hears of it, then the battle's parts, and last he leaves his formation. One who has panicked left that before.</summary>
            private void Goes(Agent a, bool fell, bool panicked = false) => Quietly(() =>
            {
                if (panicked) { _agent.OnAgentFleeing(a); a.Formation = null; }
                var blow = default(KillingBlow);
                if (fell) { blow.IsValid = true; blow.IsMissile = true; blow.WeaponClass = (int)WeaponClass.Arrow; blow.OwnerId = _me.Index; }
                AgentState how = fell ? AgentState.Killed : AgentState.Routed;
                StateOf(a, how);
                ((System.Collections.IList)Of(typeof(Team), "_activeAgents").GetValue(a.Team)).Remove(a);
                _agent.OnEarlyAgentRemoved(a, fell ? _me : null, how, blow);
                _agent.OnAgentRemoved(a, fell ? _me : null, how, blow);
                a.Formation = null;
                ((System.Collections.IList)Of(typeof(Mission), "_activeAgents").GetValue(_m)).Remove(a);
            });
            private void SomeGo(FormationClass k, int off, int fell) { Agent[] men = MenOf(_theirs.GetFormation(k)).ToArray(); for (int i = 0; i < off + fell; i++) { Goes(men[i], i >= off); if (i % 3 == 0) Beats(2); } }

            /// <summary>The game declares the battle decided, as it does: no new men for either side, once, and then everybody is told.</summary>
            private void Declared(bool iWin = true)
            {
                if (_waves != null) { _waves.StopSpawner(BattleSideEnum.Attacker); _waves.StopSpawner(BattleSideEnum.Defender); }
                MissionResult r = iWin ? MissionResult.CreateSuccessful(_m) : MissionResult.CreateDefeated(_m);
                Set(_m, "MissionResult", r); Set(_m, "_missionEnded", true);
                _agent.OnMissionResultReady(r);
            }
            /// <summary>I leave the battle; what the agent's room gets of it.</summary>
            private JObject IsOver()
            {
                typeof(BattleAgent).GetMethod("OnEndMission", All).Invoke(_agent, null);
                string over = Path.Combine(_files, "over.json");
                for (int i = 0; i < 300 && !File.Exists(over); i++) System.Threading.Thread.Sleep(10);
                return File.Exists(over) ? JObject.Parse(Whole(over)) : null;
            }
            private static string RetreatOf(JObject over) => over == null ? "no over.json" : over["retreat"] == null || over["retreat"].Type == JTokenType.Null ? null : (string)over["retreat"];

            // ---------- the log ----------

            private readonly Dictionary<string, int> _logWas = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            private IEnumerable<string> LogFiles()
            {
                foreach (string dir in new[] { _dir, Environment.GetEnvironmentVariable("BANNERLORD_AGENTS_ROOT") }.Where(d => !string.IsNullOrEmpty(d) && Directory.Exists(d)).Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase))
                    foreach (string f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Where(f => f.EndsWith("log.txt", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".log", StringComparison.OrdinalIgnoreCase))) yield return f;
            }
            private void LogBegins() { _logWas.Clear(); foreach (string f in LogFiles().Distinct(StringComparer.OrdinalIgnoreCase).ToList()) try { _logWas[f] = ReadShared(f).Count; } catch (IOException) { } }
            private List<List<string>> LogSince() => LogFiles().Distinct(StringComparer.OrdinalIgnoreCase).ToList().Select(f => { try { return ReadShared(f).Skip(_logWas.TryGetValue(f, out int n) ? n : 0).Select(l => l.Trim()).ToList(); } catch (IOException) { return new List<string>(); } }).ToList();
            /// <summary>The lines of the log that say this, since this battle began. The same line in two files counts once.</summary>
            private List<string> Logged(string words) => LogSince().Select(l => l.Where(x => Regex.IsMatch(x, words)).ToList()).OrderByDescending(l => l.Count).FirstOrDefault() ?? new List<string>();
            private List<string> LoggedSoon(string words, int least = 1) { Waits1(150); for (int i = 0; i < 200 && Logged(words).Count < least; i++) { Alive(); System.Threading.Thread.Sleep(20); } return Logged(words); }
            private string LogSays() { List<string> l = LogSince().Select(x => x.Where(y => y.IndexOf("agent", StringComparison.OrdinalIgnoreCase) >= 0).ToList()).OrderByDescending(x => x.Count).FirstOrDefault() ?? new List<string>(); return l.Count == 0 ? "nothing in the log; files " + string.Join(", ", LogFiles().Select(Path.GetFileName).Distinct().Take(6)) : "the log: " + string.Join(" / ", l.Skip(Math.Max(0, l.Count - 4)).Select(x => x.Trim())); }
            private const string FullLine = @"the battle agent: the enemy's whole army retreats \((\d+) s\)", OffLine = @"the battle agent: its retreat was called off \((\d+) s\): new men come again$", OffAfterLine = @"the battle agent: its retreat was called off \((\d+) s\): the battle is decided, so no new men come$",
                                 LedLine = @"the battle agent: the battle is decided during the full retreat \((\d+) s\): it is led to its end", EndLine = @"the battle agent: the full retreat is at its end \((\d+) s\): (\d+) men got off the field, (\d+) fell, (\d+) still on it, (\d+) never came in$",
                                 AgainLine = @"the battle agent: after the result the game wanted to bring new men of the enemy's side in again \((\d+) s\); they were kept out$";
            // ---------- my screen ----------

            private const string OnScreen1 = "The enemy's whole army retreats.", OffScreen1 = "The enemy's army no longer retreats.";
            /// <summary>So often each of the two lines stood on my screen in this battle, and nothing else there spoke of a retreat; null when it is so.</summary>
            private string WrongOnScreen(int on, int off)
            {
                string[] said = Screen.Where(s => s != null && s.IndexOf("retreat", StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
                int a = said.Count(s => s == OnScreen1), b = said.Count(s => s == OffScreen1);
                return a == on && b == off && said.Length == on + off ? null : a + " times that it retreats, " + b + " that it no longer does; " + All0(said);
            }
            private static int Number(string line, string words, int group = 1) { Match m = Regex.Match(line ?? "", words); return m.Success ? int.Parse(m.Groups[group].Value, CultureInfo.InvariantCulture) : -1; }

            // ---------- 1. where it is allowed ----------

            /// <summary>In the open there is none, whatever kind of battle it is and whichever side it is on: not alone, not as a next order and not in a written one. The words are the contract's.</summary>
            private void RetreatInTheOpen() => NoneThere(new (string, string, bool, bool, string)[]
            {
                ("in the open field, where it attacks", "field battle", true, true, ToTheEnd), ("at a village, where it attacks", "battle at a village", true, false, ToTheEnd), ("at my siege camp, from outside", CampKind, true, false, ToTheEnd),
                ("in the open field, where it defends", "field battle", false, true, ToTheEnd), ("at a village, where it defends", "battle at a village", false, false, ToTheEnd), ("a battle nobody has a name for, where it attacks", "something new", true, false, ToTheEnd),
                ("at its siege camp", CampKind, false, false, ToTheEnd), ("in a sally of mine", SallyKind, false, false, ToTheEnd), ("in a sally on its side", SallyKind, true, false, ToTheEnd)
            });
            /// <summary>Also where a check allows a retreat in the open there is none for an army that comes to relieve a place beside its garrison.</summary>
            private void RetreatInASally() => NoneThere(new (string, string, bool, bool, string)[] { ("a check allows a retreat, in a sally on its side", SallyKind, true, true, WithAGarrison), ("a check allows a retreat, and it defends", "field battle", false, false, ToTheEnd) });
            private void NoneThere((string, string, bool, bool, string)[] battles)
            {
                foreach (var (what, kind, attacks, twice, why) in battles)
                {
                    LogBegins();
                    _waves = null;
                    _kindSaid = kind;
                    try { Theirs(null, attacks); } finally { _kindSaid = null; }
                    Until(() => Last != null, Long);
                    string rule = "battle-retreat.where-allowed: " + what + ": ";
                    if (Last == null) { _check(false, rule + "its agent is asked at all (" + All0(Screen) + ")"); continue; }
                    Starts("{'wake': 1, 'write': [{'name': 'away', 'definition': {'name': 'away', 'start': 'a', 'steps': {'a': {'order': {'do': 'go', 'at': [20, 0]}, 'rules': [{'if': 'seconds_in_step > 3', 'go_on': 'b'}]}, 'b': {'order': {'do': 'retreat'}, 'rules': [{'if': 'false', 'end': true}]}}}}], "
                         + "'orders': [{'formation': 'infantry', 'do': 'retreat', 'why': 'away'}, {'formation': 'archers', 'do': 'go', 'at': [20, 10], 'then': {'do': 'go', 'at': [30, 10], 'then': {'do': 'retreat'}}, 'why': 'on, then away'}]}");
                    int had = (int)Last["n"];
                    foreach (Agent a in MenOf(_theirs.GetFormation(I)).Take(12).ToList()) Fell(a, _me);
                    JObject w = Next(had, Long);
                    string told = Told1();
                    _check(Does(_theirs.GetFormation(I)) != "Retreat" && told.Contains(why), rule + "its infantry is to run: refused, with the reason (" + How(I) + "; " + told + ")");
                    _check(!told.Contains("a garrison"), "contract 1, the refusals: " + what + ": and nothing is said of a garrison (" + told + ")");
                    _check(Does(_theirs.GetFormation(R)) == "Move" && !_theirs.GetFormation(R).IsAIControlled && told.Contains("the \"retreat\" that was to follow is left out, " + why), "battle-retreat.none-there: " + what + ": a retreat deep in the chain is left out, and the order before it is given (" + How(R) + "; " + told + ")");
                    _check(told.Contains("its step \"b\" gives \"retreat\", and " + why) && !told.Contains("can be used"), "battle-retreat.none-there: " + what + ": a written order with a retreat is kept for other battles, and it is told that it can't be started here (" + told + ")");
                    if (w == null || !twice) continue;
                    // the written one is given all the same; and the archers' chain once more, whose first part they do already
                    had = (int)w["n"];
                    Answers("{'wake': " + had + ", 'orders': [{'formation': 'infantry', 'do': 'rules', 'order': 'away', 'why': 'away'}, {'formation': 'archers', 'do': 'go', 'at': [20, 10], 'then': {'do': 'Retreat'}, 'why': 'then away'}]}");
                    Waits1(700);
                    Quietly(() => { for (int i = 0; i < 8; i++) Man(_theirs, H, 240 + i, 60).Formation = _theirs.GetFormation(H); });   // others come up: that wakes it
                    w = Next(had, Long);
                    _check(Texts(w?["last"]).Contains("gives \"retreat\"") && Texts(w?["last"]).Contains(why) && Does(_theirs.GetFormation(I)) != "Retreat", "battle-retreat.none-there: " + what + ": and the written one isn't started when it is given all the same (" + How(I) + "; " + Texts(w?["last"]) + ")");
                    _check(Texts(w?["last"]).Contains("the \"retreat\" that was to follow is left out") && Does(_theirs.GetFormation(R)) == "Move", "battle-retreat.none-there: " + what + ": its archers march there already, and now a retreat is to follow: that it is left out is told all the same (" + How(R) + "; " + Texts(w?["last"]) + ")");
                    if (w == null) continue;
                    had = (int)w["n"];
                    Answers("{'wake': " + had + ", 'orders': [{'formation': 'infantry', 'do': 'fall back', 'why': 'back'}]}");
                    Until(() => Does(_theirs.GetFormation(I)) == "FallBack", Long);
                    _check(Does(_theirs.GetFormation(I)) == "FallBack", "battle-retreat.none-there: " + what + ": to fall back is no retreat: that it may as before (" + How(I) + ")");
                    Runs(20);
                    _check(LoggedSoon("whole army retreats", 0).Count == 0, "battle-retreat.full: " + what + ": there is no full retreat, and the log says nothing of one (" + LogSays() + ")");
                    Declared();
                    Runs(5);
                    string none = RetreatOf(IsOver());
                    _check(none == null, "contract 3, over.json: " + what + ": nothing of a retreat (" + none + ")");
                }
            }

            /// <summary>Where a check lets it retreat in the open: at once, as a next order and by a written one; and its whole army's retreat is a full one, with the reserve kept out.</summary>
            private void RetreatWhereItAttacks()
            {
                foreach (var (what, kind) in new[] { ("in the open field, where it attacks", "field battle"), ("at a village, where it attacks", "battle at a village"), ("at my siege camp, from outside", "battle at a siege camp") })
                {
                    LogBegins();
                    _kindSaid = kind;
                    try { Theirs(() => RetreatWaves(120, 340), true); } finally { _kindSaid = null; }
                    Until(() => Last != null, Long);
                    string rule = "battle-retreat.where-allowed: " + what + ": ";
                    if (Last == null) { _check(false, rule + "its agent is asked at all (" + All0(Screen) + ")"); continue; }
                    Starts("{'wake': 1, 'write': [{'name': 'away', 'definition': {'name': 'away', 'start': 'a', 'steps': {'a': {'order': {'do': 'retreat'}, 'rules': [{'if': 'false', 'end': true}]}}}}], "
                         + "'orders': [{'formation': 'infantry', 'do': 'go', 'at': [20, 0], 'then': {'do': 'retreat'}, 'why': 'on, then away'}, {'formation': 'archers', 'do': 'retreat', 'why': 'away'}]}");
                    int had = (int)Last["n"];
                    foreach (Agent a in MenOf(_theirs.GetFormation(I)).Take(12).ToList()) Fell(a, _me);
                    JObject w = Next(had, Long);
                    string told = Told1();
                    _check(Runs1(R), rule + "its archers may retreat (" + How(R) + "; " + told + ")");
                    _check(Does(_theirs.GetFormation(I)) == "Move" && !told.Contains("left out") && !told.Contains("there is no \"retreat\"") && !told.Contains("kept for other battles"), rule + "a retreat may follow a march, and nothing is left out (" + How(I) + "; " + told + ")");
                    if (w == null) { _check(false, rule + "its losses wake it"); continue; }
                    Answers("{'wake': " + w["n"] + ", 'orders': [{'formation': 'infantry', 'do': 'rules', 'order': 'away', 'why': 'away'}]}");
                    Until(() => Runs1(I), Long);
                    Runs(10);
                    _check(AllAway, rule + "and a written order with one can be started (" + How() + ")");
                    _check(LoggedSoon(FullLine).Count == 1 && !_wavesOn.Last(), "battle-retreat.full: " + what + ": its whole army is on a retreat: a full one, and its reserve stays out (" + LogSays() + ")");
                    Declared();
                    Runs(30);
                    _check(AllAway && !_wavesOn.Last(), "battle-retreat.led-off: " + what + ": the battle is declared won for me: they run on, and nobody comes in (" + How() + ")");
                    string of = RetreatOf(IsOver());
                    _check(of != null && of.StartsWith("Your whole army was on a retreat from "), "battle-retreat.told-after: " + what + ": and it is told of it afterwards (" + (of ?? "nothing") + ")");
                }
            }

            /// <summary>At my camp it may: at once, as a next order and by a written one. Its general and his guards, who get no orders from it, don't count.</summary>
            private void RetreatWithItsGuards()
            {
                RetreatAtTheCamp("{'wake': 1, 'write': [{'name': 'away', 'definition': {'name': 'away', 'start': 'a', 'steps': {'a': {'order': {'do': 'retreat'}, 'rules': [{'if': 'false', 'end': true}]}}}}], "
                           + "'orders': [{'formation': 'infantry', 'do': 'go', 'at': [20, 0], 'then': {'do': 'retreat'}, 'why': 'on, then away'}, {'formation': 'archers', 'do': 'retreat', 'why': 'away'}]}", ItsGuards);
                JObject w = Woken();
                string told = Told1();
                _check(Runs1(R), "battle-retreat.where-allowed: it comes at my siege camp: there its archers may retreat (" + How(R) + "; " + told + ")");
                _check(Does(_theirs.GetFormation(I)) == "Move" && !told.Contains("left out") && !told.Contains("there is no \"retreat\""), "battle-retreat.where-allowed: it comes at my siege camp: a retreat may follow a march, and nothing is left out (" + How(I) + "; " + told + ")");
                if (w == null) return;
                Answers("{'wake': " + w["n"] + ", 'orders': [{'formation': 'infantry', 'do': 'rules', 'order': 'away', 'why': 'away'}]}");
                Until(() => Runs1(I), Long);
                _check(Runs1(I), "battle-retreat.where-allowed: it comes at my siege camp: a written order with a retreat can be started there (" + How(I) + "; " + told + ")");
                List<string> full = LoggedSoon(FullLine);
                _check(full.Count == 1, "battle-retreat.full: its archers run on an order, its infantry by a step of a written one: that is a full retreat, too, whatever its general and his guards do, who get no orders from it (guards " + How(G) + "; " + LogSays() + ")");
            }
            /// <summary>Its general and his guards, in the two places behind the ordinary ones.</summary>
            private void ItsGuards()
            {
                Agent general = Man(_theirs, FormationClass.General, _nearThem + 20, 10);
                general.Formation = _theirs.GetFormation(FormationClass.General);
                foreach (string f in new[] { "_generalAgent", "GeneralAgent" }) try { Set(_theirs, f, general); break; } catch (MissingFieldException) { }
                for (int i = 0; i < 4; i++) Man(_theirs, G, _nearThem + 22 + i, 12).Formation = _theirs.GetFormation(G);
            }

            // ---------- 2. a full one, called off, and begun anew ----------

            private void RetreatIsFull()
            {
                RetreatAtTheCamp(BothAway);
                _check(AllAway && _allRun != null, "contract 3: both its formations are sent off the field, and both run (" + How() + "; " + Told1() + ")");
                _check(_wavesOn.Count > 0 && !_wavesOn.Last(), "battle-game.retreat-stops-new-men: on this bench the game's own part stops its new men meanwhile (" + OpenSince(0) + " of " + _wavesOn.Count + " frames open)");
                Runs(100);
                List<string> full = LoggedSoon(FullLine);
                _check(full.Count == 1, "contract 4, the log: that the enemy's whole army retreats stands there, once (" + full.Count + "; " + LogSays() + ")");
                _check(full.Count > 0 && full[0].TrimEnd().EndsWith("; 340 of its men are still to come and stay out", StringComparison.Ordinal) && _allRun != null && Math.Abs(Number(full[0], FullLine) - _allRun.Value) <= 2.5, "contract 4, the log: with the battle's time, " + N0(_allRun ?? -1) + " s, and the 340 who stay out (" + (full.FirstOrDefault() ?? LogSays()) + ")");
                string screen = WrongOnScreen(1, 0);
                _check(screen == null, "battle-retreat.on-my-screen: and so does my screen, in the contract's words, once: nothing of the 340 who are still to come, and not why (" + (screen ?? All0(Screen)) + ")");
                SomeGo(I, 2, 3);
                JObject w = Woken();
                if (w == null) { _check(false, "battle-talk.quiet-most: its army runs, and nothing happens for half a minute: that wakes it still, for it may call the retreat off"); return; }
                Answers("{'wake': " + w["n"] + ", 'orders': [{'formation': 'infantry', 'do': 'stop', 'why': 'stay after all'}]}");
                bool off = Until(() => Does(_theirs.GetFormation(I)) != "Retreat", Long);
                Runs(10);
                float at = _m.CurrentTime;
                _check(off && Runs1(R), "battle-retreat.called-off: its infantry gets another order: it stands, and only the archers run on (" + How() + ")");
                _check(_wavesOn.Last(), "battle-retreat.called-off: and its new men may come again");
                List<string> back = LoggedSoon(OffLine);
                _check(back.Count == 1 && Math.Abs(Number(back[0], OffLine) - at) <= 3, "contract 4, the log: that the retreat was called off stands there, once, with the battle's time, about " + N0(at) + " s (" + back.Count + "; " + LogSays() + ")");
                Runs(60);
                screen = WrongOnScreen(1, 1);
                _check(screen == null, "battle-retreat.on-my-screen: it is called off: one line says that it no longer retreats, once (" + (screen ?? All0(Screen)) + ")");
                int from = _wavesOn.Count;
                _allRun = null;
                w = Woken();
                if (w == null) { _check(false, "battle-talk.quiet-most: another half minute without anything: that wakes it"); return; }
                Answers("{'wake': " + w["n"] + ", 'orders': [{'formation': 'infantry', 'do': 'retreat', 'why': 'away'}]}");
                Until(() => AllAway, Long);
                Runs(10);
                full = LoggedSoon(FullLine, 2);
                _check(AllAway && full.Count == 2 && _allRun != null && Math.Abs(Number(full[1], FullLine) - _allRun.Value) <= 2.5, "contract 3: they are sent off a second time: a new full retreat, with a beginning of its own, about " + N0(_allRun ?? -1) + " s (" + How() + "; " + string.Join(" / ", full) + "; " + LogSays() + ")");
                SomeGo(I, 4, 0); SomeGo(R, 1, 2);
                screen = WrongOnScreen(2, 1);
                _check(screen == null, "battle-retreat.on-my-screen: a new full retreat is said anew (" + (screen ?? All0(Screen)) + ")");
                Declared();
                float declared = _m.CurrentTime;
                Runs(10);
                SomeGo(I, 3, 1);
                Runs(60);
                screen = WrongOnScreen(2, 1);
                _check(screen == null, "battle-retreat.on-my-screen: after the result nothing more is said of it (" + (screen ?? All0(Screen)) + ")");
                JObject over = IsOver();
                Says(over, "they were sent off a second time, after two had left and three had fallen in the first retreat", _allRun, declared, 8, 3, 30 - 5 - 11, 340);
            }

            /// <summary>What stands in over.json of a full retreat, word for word but for a second or two. declared null: I left before.</summary>
            private void Says(JObject over, string what, float? from, float? declared, int off, int fell, int left, int never, string result = "lost")
            {
                string told = RetreatOf(over);
                Match m = Regex.Match(told ?? "", @"^Your whole army was on a retreat from (\d+) s on\. (?:The battle was declared " + result + @" at (\d+) s; your men ran on, and nobody came in any more\.|The battle was left before it was decided\.) (\d+) of them got off the field, (\d+) fell on the way and (\d+) were still on it at the end\.(?: (\d+) never came in\.)?$");
                int G1(int i) => m.Groups[i].Success ? int.Parse(m.Groups[i].Value, CultureInfo.InvariantCulture) : -1;
                _check(m.Success && m.Groups[2].Success == (declared != null) && from != null && Math.Abs(G1(1) - from.Value) <= 2.5 && (declared == null || Math.Abs(G1(2) - declared.Value) <= 2.5), "battle-retreat.told-after: " + what + ": from when on (about " + N0(from ?? -1) + " s) and " + (declared == null ? "that I left before it was decided" : "when it was declared " + result + " (about " + N0(declared.Value) + " s)") + " (" + (told ?? "nothing") + ")");
                _check(m.Success && G1(3) == off && G1(4) == fell && G1(5) == left && G1(6) == never, "battle-retreat.told-after: " + what + ": " + off + " got off the field, " + fell + " fell, " + left + " are still on it, " + never + " never came in (" + (told ?? "nothing") + ")");
            }

            /// <summary>Its infantry runs, its archers hold until the last of them has fallen: now everybody who is left runs, and nobody has given an order for it. The game asks only when an order is given, so one has to be given again.</summary>
            private void RetreatWhenTheLastFall()
            {
                RetreatAtTheCamp(OneAway);
                bool open = _wavesOn.Last();
                int had = (int)Last["n"];
                Calls.Clear();
                foreach (Agent a in MenOf(_theirs.GetFormation(R)).ToList()) Goes(a, true);
                Runs(20);
                int again = Calls.Count(c => c.StartsWith("their Infantry SetMovementOrder Retreat"));
                List<string> full = LoggedSoon(FullLine);
                _check(full.Count == 1, "battle-retreat.full: its infantry runs, and the last of its archers, who held, has fallen: it is a full one now (" + How() + "; " + LogSays() + ")");
                _check(open && !_wavesOn.Last() && Runs1(I), "contract 4: and two seconds later the game keeps its new men out: one of those that run was given the same order again (" + (open ? "" : "they were kept out before; ") + OpenSince(_wavesOn.Count - 5) + " of the last 5 frames open; given again " + again + " times; " + How(I) + ")");
                _check(again == 1, "contract 4: and that once, not at every look (" + again + " times; " + All0(Calls.Where(c => c.StartsWith("their "))) + ")");
                JObject w = Next(had, Long);
                for (int i = 0; i < 3 && w != null && !Texts(w["why"]).Contains("every formation"); i++) { int n = (int)w["n"]; Answers("{'wake': " + n + ", 'orders': []}"); w = Next(n, Long); }   // its losses may have woken it first
                _check(w != null && Texts(w["why"]).Contains("every formation you have left is on a retreat: no new men come until one of them gets another order"), "battle-retreat.last-fallen: that wakes the agent, and it is told that no new men come, and until when (" + (w == null ? "no wake" : Texts(w["why"])) + ")");
                Runs(30);
                _check(WrongOnScreen(1, 0) == null, "battle-retreat.on-my-screen: a retreat that has become a full one without a new order is said as well, and once (" + (WrongOnScreen(1, 0) ?? All0(Screen)) + ")");
                _check(Runs1(I) && !_wavesOn.Last() && Logged(OffLine).Count == 0 && Logged(FullLine).Count == 1, "battle-retreat.last-fallen: and it goes on: nothing is handed back, and it stays the same one (" + How(I) + "; " + LogSays() + ")");
            }

            /// <summary>One formation runs, the other holds: that is no full retreat, and nothing of all this holds.</summary>
            private void RetreatOfOneOnly()
            {
                RetreatAtTheCamp(OneAway);
                Runs(30);
                _check(Runs1(I) && !Runs1(R) && _wavesOn.Last(), "battle-retreat.full: its infantry runs, its archers hold: its new men go on coming (" + How() + ")");
                _check(LoggedSoon("whole army retreats", 0).Count == 0, "battle-retreat.full: and the log says nothing of a full one (" + LogSays() + ")");
                _check(WrongOnScreen(0, 0) == null, "battle-retreat.on-my-screen: nor does my screen (" + (WrongOnScreen(0, 0) ?? "not a word") + ")");
                Declared();
                Runs(30);
                _check(GivenBack1, "battle-orders.battle-over: the battle is declared decided then: the agent no longer leads, and the game may do with both what it likes (" + How() + ")");
                string told = RetreatOf(IsOver());
                _check(told == null, "contract 3, over.json: and nothing of a full retreat stands there (" + told + ")");
            }

            // ---------- 3. it goes on by itself ----------

            private void RetreatStandsAlone()
            {
                foreach (var (what, before, goes) in new (string, string, Action)[]
                {
                    ("a wake stays unanswered for over a minute", "battle-talk.silent", () => { Woken(); Runs(700); }),
                    ("its program is gone", "battle-safety.gone-in-a-fight", ProgramIsGone),
                    ("no further answer can come, the plan is used up", "battle-safety.last-answer", () => { Stops(_files, "plan"); Until(() => Screen.Any(s => s.Contains(HasStopped)), Long); Waits1(400); }),
                    ("two answers in a row are lost", "battle-safety.lost-answers", () => { Woken(); Refuses(); Waits1(500); Woken(); Refuses(); Waits1(700); }),
                    ("our own code fails, until the agent is out", "battle-safety.error", () => { _breaksIn = true; try { Runs(400); Waits1(700); } finally { _breaksIn = false; } Runs(20); })
                })
                    foreach (bool whole in new[] { false, true })
                    {
                        _noProgram = Path.Combine(_dir, "nowhere", "none.exe");
                        try { RetreatAtTheCamp(whole ? BothAway : OneAway); } finally { _noProgram = null; }
                        bool began = Runs1(I) && !_theirs.GetFormation(R).IsAIControlled;
                        Screen.Clear();
                        goes();
                        if (!whole) { _check(began && GivenBack1, before + ": only its infantry runs, and " + what + ": its army goes back to the game's AI as before (" + (began ? "" : "it never led; ") + How() + ")"); continue; }
                        _check(began && AllAway, "battle-retreat.stands-alone: its whole army runs, and " + what + ": nothing is handed back, both run on, and their AI stays off (" + (began ? "" : "it never led; ") + How() + "; " + LogSays() + ")");
                        if (what.StartsWith("no further")) _check(Screen.Count(s => s.Contains(HasStopped) && s.Contains("90 percent") && s.Contains("Its whole army goes on with its retreat.") && s.Contains("usage_most")) == 1 && !Screen.Any(s => s.IndexOf("The game's AI leads", StringComparison.OrdinalIgnoreCase) >= 0), "contract 4, my screen: that it has stopped, why, that its whole army goes on with its retreat, and what I can do; not that the game's AI leads them, for it doesn't (" + Shows() + ")");
                        SomeGo(I, 3, 1);
                        int from = _wavesOn.Count;
                        Declared();
                        float declared = _m.CurrentTime;
                        Runs(40);
                        _check(AllAway && OpenSince(from) == 0, "battle-retreat.led-off: " + what + ", and then the battle is declared decided: they run on all the same, and nobody comes in (" + How() + "; " + OpenSince(from) + " frames open)");
                        SomeGo(R, 2, 0);
                        Says(IsOver(), what, _allRun, declared, 5, 1, 24, 340);
                    }
                // one of them runs by a step of a written order: that ends with everything else when it falls silent, and the men run on
                RetreatAtTheCamp("{'wake': 1, 'write': [{'name': 'away', 'definition': {'name': 'away', 'start': 'a', 'steps': {'a': {'order': {'do': 'retreat'}, 'rules': [{'if': 'false', 'end': true}]}}}}], 'orders': [{'formation': 'archers', 'do': 'retreat', 'why': 'away'}, {'formation': 'infantry', 'do': 'stop', 'why': 'hold'}]}");
                Woken();
                Answers("{'wake': " + Last["n"] + ", 'orders': [{'formation': 'infantry', 'do': 'rules', 'order': 'away', 'why': 'away'}]}");
                bool written = Until(() => AllAway, Long);
                Waits1(300);
                Woken();
                Runs(700);
                _check(written && AllAway, "battle-retreat.stands-alone: its infantry runs by a written order, its archers by an order, and it falls silent for over a minute: both run on (" + (written ? "" : "they never both ran; ") + How() + "; " + LogSays() + ")");
                Declared();
                Runs(40);
                _check(written && AllAway, "battle-retreat.led-off: and so they do after the result (" + How() + ")");
                // an answer that comes after the silence may still call it off: nothing is declared yet
                RetreatAtTheCamp(BothAway);
                Woken();
                Runs(700);
                Answers("{'wake': " + Last["n"] + ", 'orders': [{'formation': 'archers', 'do': 'stop', 'why': 'stay'}]}");
                Until(() => Does(_theirs.GetFormation(R)) != "Retreat", Long);
                Runs(10);
                _check(Runs1(I) && Does(_theirs.GetFormation(R)) != "Retreat" && !_theirs.GetFormation(R).IsAIControlled && _wavesOn.Last(), "battle-retreat.called-off: it was silent for over a minute, and its answer comes after all: its archers stay, and new men come again (" + How() + ")");
            }
            /// <summary>Nothing happens until it is woken for that. The message it has to answer then; null when none comes.</summary>
            private JObject Woken()
            {
                int n = (int)Last["n"];
                if (!File.Exists(Path.Combine(_files, "answer-" + n.ToString("000", CultureInfo.InvariantCulture) + ".json"))) return Last;   // it is awake already
                JObject w = Next(n, 2 * Long);
                if (w == null) _check(false, "battle-talk.quiet-most: half a minute without anything: that wakes it (" + Texts(Last["why"]) + ")");
                return w;
            }
            /// <summary>To the newest message no answer comes, and it is said so.</summary>
            private void Refuses()
            {
                int n = (int)Last["n"];
                string to = Path.Combine(_files, "answer-" + n.ToString("000", CultureInfo.InvariantCulture) + ".json");
                if (File.Exists(to)) return;
                File.WriteAllText(to + ".tmp", "{\"n\": " + n + ", \"ok\": false, \"why\": \"the call brought nothing\"}");
                File.Move(to + ".tmp", to);
            }
            /// <summary>Its last sign of life lies an hour back. Nothing is started here in its place.</summary>
            private void ProgramIsGone()
            {
                string room = Path.Combine(_room, "room.json");
                DateTime past = DateTime.Now.AddHours(-1);
                File.WriteAllText(room, "{\"at\": \"" + past.ToString("yyyy-MM-ddTHH:mm:ss.fffzzz", CultureInfo.InvariantCulture) + "\", \"version\": \"0.39.0\", \"busy\": false}");
                File.SetLastWriteTime(room, past);
                for (int i = 0; i < 120; i++) { Beats(2); System.Threading.Thread.Sleep(10); }
            }

            /// <summary>With my key, or by changing sides, I hand its army back to the game at any time, also after the result.</summary>
            private void RetreatAndMyHand()
            {
                foreach (var (what, rule, hand) in new (string, string, Action)[]
                {
                    ("I press Ctrl and Delete", "battle-safety.my-key", () => { RetreatKeys.Down.Add(InputKey.LeftControl); RetreatKeys.Down.Add(InputKey.Delete); Beats(2); RetreatKeys.Down.Clear(); }),
                    ("I change sides", "contract 4", () => { foreach (var (o, name, team) in new (object, string, Team)[] { (_m.Teams, "_playerTeam", _theirs), (_m.Teams, "PlayerEnemy", _mine) }) Set(o, name, team); })
                })
                {
                    foreach (string when in new[] { "only its infantry runs", "its whole army runs", "its whole army runs, the battle has been declared decided" })
                    {
                        RetreatAtTheCamp(when.StartsWith("only") ? OneAway : BothAway);
                        bool led = !_theirs.GetFormation(I).IsAIControlled && !_theirs.GetFormation(R).IsAIControlled, after = when.EndsWith("decided");
                        if (after) { Declared(); Runs(20); led = AllAway; }
                        int from = _wavesOn.Count;
                        hand();
                        float at = _m.CurrentTime;
                        Runs(30);
                        _check(led && GivenBack1, (when.StartsWith("only") ? rule : "battle-retreat.stands-alone") + ": " + when + ", and " + what + ": its army is the game's again, and stays so (" + (led ? "" : "it didn't lead before; ") + How() + ")");
                        if (after)
                        {
                            Quietly(() => _theirs.GetFormation(I).SetMovementOrder(MovementOrder.MovementOrderCharge));
                            Runs(20);
                            _check(OpenSince(from) == 0, "battle-retreat.nobody-after: " + when + ", " + what + ", and the game turns them round: nobody comes in all the same (" + OpenSince(from) + " of " + (_wavesOn.Count - from) + " frames open)");
                            List<string> off = LoggedSoon(OffAfterLine);
                            _check(off.Count == 1 && Math.Abs(Number(off[0], OffAfterLine) - at) <= 2.5 && Logged(OffLine).Count == 0, "contract 4, the log: " + what + " after the result: its retreat was called off, about " + N0(at) + " s, and no new men come (" + off.Count + "; " + LogSays() + ")");
                        }
                        bool whole = !when.StartsWith("only");
                        string screen = WrongOnScreen(whole ? 1 : 0, whole && !after ? 1 : 0);
                        _check(screen == null, "battle-retreat.on-my-screen: " + when + ", and " + what + ": " + (!whole ? "nothing is said of a retreat" : after ? "that it ends after the result isn't said" : "my screen says that it no longer retreats, once") + " (" + (screen ?? All0(Screen)) + ")");
                        string told = RetreatOf(IsOver());
                        _check(told == null, "contract 3, over.json: " + when + ", and " + what + ": over for good, nothing of a full retreat stands there (" + told + ")");
                    }
                }
            }

            // ---------- 4. who comes late ----------

            private void RetreatLateComers()
            {
                const string rule = "battle-retreat.late-comers: ";
                RetreatAtTheCamp(BothAway);
                Formation c = _theirs.GetFormation(C);
                SixCome();
                Beats(10);
                _check(Does(c) == "Retreat" && !c.IsAIControlled, rule + "six riders come into an empty formation: a second later they run after the others (" + How(C) + ")");
                string name = Now1At(C);
                Woken();
                Until(() => Told1().Contains("empty formation"), Long);
                string told = Told1();
                _check(name != null && told.Contains("men came into an empty formation: " + name + ", 6 so far; your whole army retreats, and they go with it"), "contract 4: and the agent is told so, word for word (" + name + "; " + told + ")");
                Runs(30);
                _check(AllAway && !_wavesOn.Last() && LoggedSoon(OffLine, 0).Count == 0 && Logged(FullLine).Count == 1, rule + "the retreat stays a full one, and the same one: no new men, and in the log neither an end nor a second beginning (" + How() + "; riders " + How(C) + "; " + LogSays() + ")");
                // everybody has left the field, and then men come into one of these
                foreach (FormationClass k in new[] { I, R, C }) SomeGo(k, _theirs.GetFormation(k).CountOfUnits, 0);
                Runs(20);
                Quietly(() => { for (int i = 0; i < 5; i++) Man(_theirs, R, _nearThem - 20 - i, 20).Formation = _theirs.GetFormation(R); });
                Beats(10);
                _check(Runs1(R) && Logged(OffLine).Count == 0, "battle-retreat.full: it stands on when the last of its men has left the field: five come after that, and they run too (" + How(R) + "; " + LogSays() + ")");
                // and after the result
                Declared();
                Beats(10);
                Quietly(() => { for (int i = 0; i < 4; i++) Man(_theirs, I, _nearThem - 20 - i, 0).Formation = _theirs.GetFormation(I); });
                Runs(50);
                _check(Runs1(I) && Runs1(R), "battle-retreat.led-off: the battle is declared decided, and four more come into an empty formation: they run as well (" + How() + ")");
                _check(WrongOnScreen(1, 0) == null, "battle-retreat.on-my-screen: whoever comes late and runs too: my screen has said it once, and nothing after the result (" + (WrongOnScreen(1, 0) ?? All0(Screen)) + ")");
            }
            private void SixCome() => Quietly(() => { for (int i = 0; i < 6; i++) Man(_theirs, C, _nearThem - 20 - i, 40).Formation = _theirs.GetFormation(C); });

            /// <summary>They come while it gives the orders for it: after the wake it answers, and it doesn't know of them yet. Or they come at another time, it is told, and gives them nothing.</summary>
            private void RetreatBeforeItIsTold()
            {
                const string rule = "battle-retreat.late-comers: ";
                // Known, and left: men who come after the plan is asked for and before its orders are given hold their ground in the open while all others are sent off, so that isn't a full retreat (seen on Jan 2, 2027; the same in 0.45.0).
                // Until then this was only tried in a storm. No battle comes to it any more (battle-retreat.lies-still).
                RetreatAtTheCamp(NobodyAway);
                int had = (int)Last["n"];
                SixCome();
                JObject told = Next(had, Long);
                if (told == null) { _check(false, "battle-orders.filled-again: men come into an empty formation: that wakes it"); return; }
                Answers(BothAway.Replace("'wake': 1", "'wake': " + told["n"]));
                Until(() => AllAway, Long);
                Runs(30);
                _check(AllAway && Does(_theirs.GetFormation(C)) != "Retreat" && !_theirs.GetFormation(C).IsAIControlled && LoggedSoon(FullLine, 0).Count == 0 && _wavesOn.Last(), rule + "it was told of them, and sends only the others off: they stay, and so it is no full retreat (" + How() + ", riders " + How(C) + "; " + LogSays() + ")");
                // it has looked at the field itself while it wrote its answer: so it knew of them
                RetreatAtTheCamp(null);
                SixCome();
                Beats(5);
                File.WriteAllText(Path.Combine(_files, "look-a1.tmp"), "{\"id\": \"a1\", \"what\": \"field\"}");
                File.Move(Path.Combine(_files, "look-a1.tmp"), Path.Combine(_files, "look-a1.json"));
                bool seen = Until(() => File.Exists(Path.Combine(_files, "look-a1.out.json")), Long);
                Answers(BothAway);
                Until(() => AllAway, Long);
                Runs(20);
                _check(seen && AllAway && Does(_theirs.GetFormation(C)) != "Retreat" && LoggedSoon(FullLine, 0).Count == 0, "contract 4: it had seen the six by a look of its own before it sent the others off: they stay, and so it is no full retreat (" + (seen ? "" : "its look wasn't answered; ") + How() + ", riders " + How(C) + "; " + LogSays() + ")");
                RetreatAtTheCamp(null);
                Answers(OneAway);
                SixCome();
                Until(() => Runs1(I), Long);
                Runs(30);
                _check(Runs1(I) && Does(_theirs.GetFormation(C)) != "Retreat" && LoggedSoon(FullLine, 0).Count == 0, rule + "only its infantry is sent off, its archers hold, and six riders come meanwhile: these hold their ground, too (" + How() + ", riders " + How(C) + ")");
            }
            private string Now1At(FormationClass k) => FieldOf().Moment(true, true, null).Own.FirstOrDefault(f => f.Slot == (int)k)?.Name;

            // ---------- 5. declared decided during it ----------

            private void RetreatIsLedOff()
            {
                const string rule = "battle-retreat.led-off: ";
                RetreatAtTheCamp(NobodyAway);
                int had = (int)Last["n"];
                foreach (Agent a in MenOf(_theirs.GetFormation(I)).Take(12).ToList()) Goes(a, true);   // these fall before anybody runs
                JObject w = Next(had, Long);
                if (w == null) { _check(false, "contract, woken: twelve of its twenty men have fallen"); return; }
                Answers(BothAway.Replace("'wake': 1", "'wake': " + w["n"]));
                Until(() => AllAway, Long);
                Runs(20);
                SomeGo(R, 4, 1);
                SomeGo(I, 2, 0);
                w = Woken();                                             // it is asked, and the result comes before its answer
                Declared();
                float declared = _m.CurrentTime;
                int from = _wavesOn.Count;
                Runs(50);
                _check(AllAway, rule + "the battle is declared decided while its whole army runs: both run on, and their AI stays off (" + How() + ")");
                Calls.Clear();
                if (w != null) Answers("{'wake': " + w["n"] + ", 'orders': [{'formation': 'infantry', 'do': 'charge', 'why': 'turn round'}, {'formation': 'archers', 'do': 'stop', 'why': 'stay'}]}");
                Waits1(900);
                _check(w != null && AllAway && !Calls.Any(c => c.StartsWith("their ") && c.Contains("SetMovementOrder") && !c.Contains("SetMovementOrder Retreat")), rule + "its answer to an earlier question comes after that: nothing of it is given, and nothing calls the retreat off any more (" + How() + "; " + All0(Calls.Where(c => c.StartsWith("their "))) + ")");
                // the game's AI, or another mod, lays hands on them
                foreach (var (what, hand) in new (string, Action<Formation>)[]
                {
                    ("their AI is switched on again", f => f.SetControlledByAI(true)), ("they get another order", f => f.SetMovementOrder(MovementOrder.MovementOrderCharge)), ("both at once", f => { f.SetControlledByAI(true); f.SetMovementOrder(MovementOrder.MovementOrderCharge); })
                })
                {
                    Runs(5);
                    Quietly(() => { hand(_theirs.GetFormation(I)); });
                    int frames = 0;
                    while (frames < 50 && !AllAway) { Beats(); frames++; }
                    Runs(5);
                    _check(AllAway, "contract 4: after the result " + what + ": within five seconds their AI is off again and they run (" + (AllAway ? "after " + frames + " frames" : How()) + ")");
                }
                _check(OpenSince(from) == 0, "battle-retreat.nobody-after: in none of these frames might new men of the enemy's side have come, also when one of its formations had got another order (" + OpenSince(from) + " of " + (_wavesOn.Count - from) + " frames open)");
                had = (int)Last["n"];
                SomeGo(I, 1, 3);
                Runs(700);
                _check(Next(had, 1500) == null, rule + "half its infantry falls, and a minute goes by: the agent isn't woken again (" + Texts(Last["why"]) + ")");
                JObject over = IsOver();
                Says(over, "the battle was declared decided on the way", _allRun, declared, 4 + 2 + 1, 1 + 3, 30 - 12 - 11, 340);
                List<string> led = LoggedSoon(LedLine), end = LoggedSoon(EndLine);
                _check(led.Count == 1 && Math.Abs(Number(led[0], LedLine) - declared) <= 2.5 && led[0].TrimEnd().EndsWith("it is led to its end, and 340 men still to come stay out", StringComparison.Ordinal), "contract 4, the log: that the battle is decided during the full retreat stands there, once, with the time (about " + N0(declared) + " s) and the 340 (" + led.Count + "; " + LogSays() + ")");
                _check(end.Count == 1 && Number(end[0], EndLine, 2) == 7 && Number(end[0], EndLine, 3) == 4 && Number(end[0], EndLine, 4) == 7 && Number(end[0], EndLine, 5) == 340, "battle-retreat.told-after: and that it is at its end, once, with the same numbers: 7 off, 4 fell, 7 still on it, 340 never came in (" + end.Count + "; " + LogSays() + ")");
                // some of them lose heart on the way: such a man leaves his formation before he leaves the field
                RetreatAtTheCamp(BothAway);
                Runs(10);
                foreach (Agent a in MenOf(_theirs.GetFormation(I)).Take(3).ToList()) Goes(a, false, true);
                foreach (Agent a in MenOf(_theirs.GetFormation(I)).Take(2).ToList()) Goes(a, true, true);
                Declared();
                declared = _m.CurrentTime;
                Runs(20);
                foreach (FormationClass k in new[] { I, R }) SomeGo(k, _theirs.GetFormation(k).CountOfUnits, 0);
                Runs(30);
                Says(IsOver(), "five panicked on the way, two of them fell, and everybody else got away", _allRun, declared, 28, 2, 0, 340);
            }

            /// <summary>I leave the battle while they run and nothing is declared yet.</summary>
            private void RetreatWithoutAResult()
            {
                RetreatAtTheCamp(BothAway);
                Runs(20);
                SomeGo(I, 5, 2); SomeGo(R, 0, 1);
                Runs(5);
                Says(IsOver(), "I left before it was decided", _allRun, null, 5, 3, 22, 340);
                RetreatAtTheCamp(BothAway);
                Runs(20);
                Declared(false);
                float won = _m.CurrentTime;
                Runs(10);
                SomeGo(I, 2, 0);
                Says(IsOver(), "my own army broke at the same time, and it has won", _allRun, won, 2, 0, 28, 340, "won");
                // called off before the end: then none stands
                RetreatAtTheCamp(BothAway);
                Woken();
                Answers("{'wake': " + Last["n"] + ", 'orders': [{'formation': 'infantry', 'do': 'stop', 'why': 'stay'}]}");
                Until(() => Does(_theirs.GetFormation(I)) != "Retreat", Long);
                Runs(20);
                Declared();
                Runs(20);
                _check(GivenBack1, "battle-orders.battle-over: its retreat was called off, and then the battle is decided: the agent no longer leads, as before (" + How() + ")");
                string told = RetreatOf(IsOver());
                _check(told == null, "contract 3, over.json: a retreat that was called off isn't told of (" + told + ")");
            }

            // ---------- 6. nobody comes after the result ----------

            /// <summary>In any battle, whoever leads and whoever has won: once it is declared decided the enemy's new men stay out. Mine are the game's business.</summary>
            private void RetreatNobodyAfter()
            {
                foreach (var (what, plan, iWin) in new (string, string, bool)[] { ("it leads, and I win", NobodyAway, true), ("it has never answered, and I win", null, true), ("it leads, and I am beaten", NobodyAway, false) })
                {
                    string rule = "battle-retreat.nobody-after: in the open, " + what + ": ";
                    LogBegins();
                    _kindSaid = "field battle";
                    try { Theirs(() => RetreatWaves(700, 300)); } finally { _kindSaid = null; }
                    Until(() => Last != null, Long);
                    if (plan != null) Starts(plan);
                    BattleSideEnum theirs = _theirs.Side, mine = _mine.Side;
                    Quietly(() => _waves.StopSpawner(theirs)); Beats(2); Quietly(() => _waves.StartSpawner(theirs)); Runs(10);
                    _check(_wavesOn.Last(), rule + "before the result nobody keeps them out: the game stops them and lets them come again, and they come");
                    void All2(MovementOrder o) => Quietly(() => { foreach (FormationClass k in new[] { I, R }) _theirs.GetFormation(k).SetMovementOrder(o); });
                    if (plan == null) { All2(MovementOrder.MovementOrderRetreat); Runs(3); }   // the game's AI has them all run, and the game's own part stops the new men
                    Declared(iWin);
                    Runs(20);
                    int from = _wavesOn.Count;
                    if (plan == null)
                    {
                        All2(MovementOrder.MovementOrderCharge);
                        Runs(6);
                        _check(OpenSince(from) == 0, rule + "its AI had them all run, and after the result it turns them round: the game's own part would let new men come again then, but it no longer knows that it had stopped them (" + OpenSince(from) + " of " + (_wavesOn.Count - from) + " frames open)");
                        from = _wavesOn.Count;
                    }
                    float again = _m.CurrentTime;
                    for (int i = 0; i < 2; i++) { _waves.StartSpawner(theirs); Runs(4); }
                    _check(_wavesOn.Count - from == 8 && OpenSince(from) == 0, rule + "the game's switch for them is turned on again, twice: each time it is off again with the next frame (" + OpenSince(from) + " of " + (_wavesOn.Count - from) + " frames open)");
                    _waves.StartSpawner(mine);
                    Runs(5);
                    _check(_waves.IsSideSpawnEnabled(mine), "contract 4: in the open, " + what + ": my own new men are left to the game");
                    JObject over = IsOver();
                    _check(RetreatOf(over) == null, "contract 3, over.json: in the open, " + what + ": nothing of a full retreat of the agent's (" + RetreatOf(over) + ")");
                    List<string> kept = LoggedSoon(AgainLine);
                    _check(kept.Count == 1 && Math.Abs(Number(kept[0], AgainLine) - again) <= 2, "contract 4, the log: in the open, " + what + ": that the game wanted to bring them in again stands there, for the first time only, at about " + N0(again) + " s (" + kept.Count + "; " + LogSays() + ")");
                }
            }

            // ---------- 7. my lieutenant ----------

            /// <summary>Nothing of this is for my own army: my men retreat on my word in every kind of battle, and nobody is sent after them.</summary>
            private void RetreatOfMine()
            {
                foreach (var (what, begins) in new (string, Action)[] { ("in the open field", () => { _machines = false; Army(); }), ("where I storm a castle", () => Siege(true)), ("where I hold one", () => Siege(false)) })
                {
                    LogBegins();
                    _waves = null;
                    begins();
                    FormationClass[] all = { I, R, C, H };
                    MySideTaken t = Give(Orders(all.Select(k => Order(k, "'do': 'retreat'")).ToArray()));
                    Frames(20);
                    _check(t.Any && t.Refused.Count == 0 && all.All(k => Does(F(k)) == "Retreat" && !F(k).IsAIControlled), "battle-retreat.every-battle: nothing of it holds for my lieutenant: " + what + " all four of my formations retreat on my word (" + string.Join(", ", all.Select(k => N(k) + " " + Does(F(k)))) + "; refused " + All0(t.Refused) + ")");
                    begins();
                    t = Give(Orders(Order(I, "'do': 'go', 'at': [20, 0], 'then': {'do': 'retreat'}")));
                    Frames(20);
                    string said = All0(t.Refused.Concat(_lieutenant.Since()));
                    _check(t.Any && !said.Contains("left out") && !said.Contains("fought to the end"), "contract 1: " + what + " a retreat may follow an order to my men, and nothing is left out (" + said + ")");
                    // men who come into an empty formation of mine while all the others run: nobody touches them
                    begins();
                    Give(Orders(all.Select(k => Order(k, "'do': 'retreat'")).ToArray()));
                    Frames(20);
                    Calls.Clear();
                    Formation late = F(FormationClass.HorseArcher);
                    Quietly(() => { late.SetControlledByAI(false); for (int i = 0; i < 6; i++) Man(_mine, FormationClass.HorseArcher, i, 90).Formation = late; });
                    Frames(30);
                    said = All0(t.Refused.Concat(_lieutenant.Since()));
                    _check(On(FormationClass.HorseArcher).Count == 0 && !said.Contains("your whole army retreats"), "battle-retreat.late-comers: that is the enemy's agent's: " + what + " all my men run, others come in, and these get nothing (" + All0(On(FormationClass.HorseArcher)) + "; " + said + ")");
                    _check(LoggedSoon("whole army retreats|retreat was called off", 0).Count == 0, "contract 4, the log: " + what + " it says nothing of a full retreat of mine (" + LogSays() + ")");
                }
                _now = null;
            }
        }
    }
}
