using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Serialization;
using BannerlordAgents;
using BannerlordAgents.Battle;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using Path = System.IO.Path;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// The enemy's agent on the game's own types, from the first message to the end: what stands in the files it writes for the battle room, while men fall, a castle changes and the battle is decided. My first battle against
        /// it showed 39 faults, and most of them stood in these files. Written from the entries and the contracts battle-talk and battle-first-battle alone.
        /// </summary>
        private static void TheirAgentUnitTests(string root)
        {
            AppDomain own = AppDomain.CreateDomain("the enemy's agent", null, AppDomain.CurrentDomain.SetupInformation);
            try
            {
                var bench = (MyFormationsUnit)own.CreateInstanceAndUnwrap(typeof(MyFormationsUnit).Assembly.FullName, typeof(MyFormationsUnit).FullName);
                foreach (string line in bench.RunTheirs(Path.Combine(root, "their-agent"))) Check(line[0] == '+', line.Substring(1));
            }
            finally { AppDomain.Unload(own); }
        }
    }

    internal sealed partial class MyFormationsUnit
    {
        public string[] RunTheirs(string dir)
        {
            InstalledGame.Find();
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            GoTheirs(dir);
            return _lines.ToArray();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void GoTheirs(string dir)
        {
            try { new Field(Check, dir).RunTheirs(); }
            catch (Exception e) { Check(false, "contract: the enemy's agent could be tried on the game's own types (" + (e.InnerException ?? e).ToString().Replace("\r\n", " | ") + ")"); }
        }

        private sealed partial class Field
        {
            private BattleAgent _agent;
            private string _room, _files;                // the battle room's folder, and in it the battle's
            private DateTime _alive;
            /// <summary>The battle room is there: it says so every second.</summary>
            private void Alive()
            {
                if ((DateTime.Now - _alive).TotalSeconds < 0.5 && File.Exists(Path.Combine(_room, "room.json"))) return;
                _alive = DateTime.Now;
                try { File.WriteAllText(Path.Combine(_room, "room.json"), "{\"at\": \"" + DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss.fffzzz", CultureInfo.InvariantCulture) + "\", \"version\": \"0.39.0\", \"busy\": false}"); } catch (IOException) { }
            }
            private static readonly List<string> Screen = new List<string>();
            private static bool SomeDay(ref string __result) { __result = "Autumn 13, 1089, 18:00"; return false; }
            private static bool Shown(string text) { Screen.Add(text); return false; }

            public void RunTheirs()
            {
                TheirsReady();
                foreach (Action part in new Action[] { FirstMessage, ItsPlan, ItsLosses, ItsGeneral, ItArrives, OnlySomeArrive, BySiegeEngines, WhoFled, TheNextWave, NewMen, StillToCome, OnAWall, TheLoadingWaits, TheLoadingWaitsAtACastle, NearestOfBoth, ItsCastle, ItsEngine, BesideInTheCastle, ToTheDeath, ItsEngineWaits, NobodyWorksItAlone, TheEndOfIt, MapUnreadable, Recorded, StopInTheFight, StopWithAnAnswer, StopWhileLoading, StopUnderThePicture, MyLieutenantStops, BothStop, MyNumbersForThem })
                    try { part(); }
                    catch (Exception e) { _check(false, "contract: " + part.Method.Name + " ran to its end without an exception (" + (e.InnerException ?? e).ToString().Replace("\r\n", " | ") + ")"); }
            }

            /// <summary>What the bench needs before the first battle with the enemy's agent.</summary>
            private void TheirsReady()
            {
                Set(typeof(Mission), "_current", Bare<Mission>());
                Engine();
                NoScripts();
                new Harmony("smoketest.their-agent").Patch(AccessTools.Method(typeof(BattleAgent).Assembly.GetType("BannerlordAgents.Ui"), "Say"), prefix: new HarmonyMethod(typeof(Field).GetMethod("Shown", All)));
                foreach (MethodBase none in new MethodBase[] { AccessTools.PropertyGetter(typeof(TaleWorlds.CampaignSystem.MapEvents.MapEvent), "PlayerMapEvent"), AccessTools.PropertyGetter(typeof(TaleWorlds.CampaignSystem.Party.MobileParty), "MainParty") })
                    new Harmony("smoketest.their-agent").Patch(none, prefix: new HarmonyMethod(typeof(Field).GetMethod("Nothing", All)));   // no campaign around this battle
                var h = new Harmony("smoketest.their-agent");
                h.Patch(AccessTools.PropertyGetter(typeof(TaleWorlds.CampaignSystem.CampaignTime), "Now"), prefix: new HarmonyMethod(typeof(Field).GetMethod("Skip", All)));
                h.Patch(AccessTools.PropertyGetter(typeof(TaleWorlds.CampaignSystem.CampaignTime), "ToHours"), prefix: new HarmonyMethod(typeof(Field).GetMethod("Skip", All)));
                foreach (MethodInfo when in typeof(BattleAgent).Assembly.GetType("BannerlordAgents.Text").GetMethods(All).Where(m => m.Name == "When" && m.ReturnType == typeof(string))) h.Patch(when, prefix: new HarmonyMethod(typeof(Field).GetMethod("SomeDay", All)));
                ISee(true);
                Listen();
            }

            /// <summary>A battle in which the enemy has an agent: both armies stand there, the first message has gone out.</summary>
            private void Theirs(Action castle = null, bool holds = false)
            {
                _afterAgent = null;
                _now = null; _lieutenant = null;
                Screen.Clear();
                _holds = holds;
                try { Fresh(); Quietly(() => Soldiers(true)); if (castle != null) Quietly(castle); } finally { _holds = false; }
                Quietly(() => { foreach (Formation f in _theirs.FormationsIncludingSpecialAndEmpty) f.SetControlledByAI(true); });
                Set(_m, "_missionMode", MissionMode.Battle);
                Set(_m, "IsDeploymentFinished", true);
                _opens?.Invoke();
                _room = Path.Combine(_dir, "t" + _no);
                _files = Path.Combine(_room, "20261225-150000");
                Directory.CreateDirectory(_files);
                Alive();
                BattleOptions o = BattleOptions.Read(new[] { "battle_agent = on", "battle_sieges = on", "battle_any_enemy = on", "battle_wait = 0", "battle_least_gap = 1" }.Concat(_moreOptions).ToArray());
                Type early = typeof(BattleAgent).GetNestedType("Early", All);
                object e = Activator.CreateInstance(early, true);
                Set(e, "Options", o);
                Set(e, "Channel", new BattleChannel("20261225-150000", "", 15, _room, ""));
                if (_noProgram != null) o.Room = _noProgram;
                bool storm = _kindSaid == null ? castle != null : _kindSaid.StartsWith("storm", StringComparison.Ordinal);
                var about = new BattleAbout { Kind = _kindSaid ?? (storm ? "siege" : "field battle"), Siege = storm, Side = _theirs.Side == BattleSideEnum.Attacker ? "attacker" : "defender", Realm = "Mordor" };
                if (_mayRetreat) Set(about, "OpenRetreat", true);   // in the game nothing sets it (battle-retreat.every-battle); a check may, for what lies still
                if (_asksAttack != null) { Type of = typeof(BattleAbout).GetField("Attack", All)?.FieldType ?? typeof(BattleAbout).GetProperty("Attack", All).PropertyType; Set(about, "Attack", of.IsAssignableFrom(typeof(JObject)) ? _asksAttack.DeepClone() : Filled(of, _asksAttack)); }
                Set(e, "About", about);
                _agent = (BattleAgent)Activator.CreateInstance(typeof(BattleAgent), All, null, new[] { e }, null);
                Set(_agent, "Mission", _m);
                BattleAgent.Serves(_agent);   // as it is attached to a battle
                if (_least != null) { o.WaitLeast = _least.Value; Set(_agent, "_hold", true); if (!_placesNobody) { Set(_m, "_missionMode", MissionMode.Deployment); Set(_m, "IsDeploymentFinished", false); } }
                Calls.Clear();
                Until(() => Wakes().Any());
            }

            /// <summary>What a check of its own needs of the game as the battle opens.</summary>
            private Action _opens;
            private string _kindSaid;                     // what kind of battle the agent is told it is; null: a storm where there is a castle, else a field battle
            /// <summary>An object of this kind with these numbers, each in the field of its name.</summary>
            private static object Filled(Type of, JObject numbers)
            {
                object o = Activator.CreateInstance(of, true);
                foreach (JProperty p in numbers.Properties())
                {
                    FieldInfo f = of.GetFields(All).FirstOrDefault(x => string.Equals(x.Name.Trim('_'), p.Name.Replace("_", ""), StringComparison.OrdinalIgnoreCase)) ?? throw new MissingFieldException(of.Name, p.Name);
                    f.SetValue(o, Convert.ChangeType((double)p.Value, f.FieldType, CultureInfo.InvariantCulture));
                }
                return o;
            }
            private string[] _moreOptions = new string[0]; // more lines of battle.txt
            private JObject _asksAttack;                  // the numbers by which it is asked for an attack or a retreat when it stands idle as the attacker; null: it isn't asked
            private bool _mayRetreat;                     // this battle allows a retreat: only for the checks on what lies still (battle-retreat.lies-still)
            private string _noProgram;                    // where the battle room's program would lie
            private Action _afterAgent;                   // the game's own parts that run after the agent in the same frame
            private void Beats(int n = 1)
            {
                for (; n > 0; n--)
                {
                    Set(_m, "_cachedMissionTime", _m.CurrentTime + 0.1f);
                    _agent.OnPreMissionTick(0.1f); _agent.OnPreDisplayMissionTick(0.1f); _agent.OnMissionTick(0.1f);
                    _afterAgent?.Invoke();
                    BattleStopLines.Look();   // a frame of the game itself
                }
            }
            /// <summary>The battle goes on until this is so, ten seconds of ours at most.</summary>
            private bool Until(Func<bool> so, int ms = 4000)
            {
                // that long, and no fewer frames than a computer with nothing else to do makes in half of it: what the battle has time for doesn't depend on how busy this one is
                var since = System.Diagnostics.Stopwatch.StartNew();
                for (int i = 0; since.ElapsedMilliseconds < ms || i < ms / 12; i++) { Alive(); Beats(); if (so()) return true; System.Threading.Thread.Sleep(5); }
                return so();
            }
            private List<JObject> Wakes() => Directory.GetFiles(_files, "wake-*.json").OrderBy(f => f, StringComparer.Ordinal).Select(f => JObject.Parse(Whole(f))).ToList();
            /// <summary>A file that somebody else may be moving into its place just now.</summary>
            private static string Whole(string file)
            {
                for (int i = 0; ; i++) try { using (var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var r = new StreamReader(s)) return r.ReadToEnd(); } catch (IOException) when (i < 50) { System.Threading.Thread.Sleep(10); }
            }
            private JObject Last => Wakes().LastOrDefault();
            private static string Texts(JToken t) => t == null ? "none" : t is JArray a ? string.Join(" / ", a.Select(x => x.ToString())) : t.ToString(Newtonsoft.Json.Formatting.None);
            private JObject Own1(JObject wake, string name) => (wake?["moment"]?["own"] as JArray)?.OfType<JObject>().FirstOrDefault(f => (string)f["name"] == name);
            private JObject ThingOf(JObject wake, string name) => (wake?["ground"]?["things"] as JArray)?.OfType<JObject>().FirstOrDefault(f => (string)f["name"] == name);

            /// <summary>The battle room answers the newest message.</summary>
            private void Answers(string answer)
            {
                int n = (int)Last["n"];
                string to = Path.Combine(_files, "answer-" + n.ToString("000", CultureInfo.InvariantCulture) + ".json");
                if (File.Exists(to)) return;   // that one has its answer
                File.WriteAllText(to + ".tmp", "{\"n\": " + n + ", \"ok\": true, \"seconds\": 2.0, \"answer\": " + answer.Replace('\'', '"') + "}");
                File.Move(to + ".tmp", to);
            }
            /// <summary>Its plan is given, the fight begins, and to that it has nothing to add. From here on only what happens wakes it.</summary>
            private void Begins(string plan)
            {
                int n = (int)Last["n"];
                Answers(plan);
                JObject fight = Next(n);
                if (fight != null) Answers("{'wake': " + fight["n"] + ", 'orders': []}");
                Until(() => false, 700);
            }
            /// <summary>The next message after this one; null when none comes.</summary>
            private JObject Next(int after, int ms = 4000) { Until(() => Wakes().Any(w => (int)w["n"] > after), ms); return Wakes().FirstOrDefault(w => (int)w["n"] > after); }

            private void Fell(Agent a, Agent by = null, bool arrow = true) => Quietly(() =>
            {
                var blow = default(KillingBlow);
                blow.IsValid = true; blow.IsMissile = arrow; blow.WeaponClass = (int)(arrow ? WeaponClass.Arrow : WeaponClass.OneHandedSword); blow.OwnerId = by?.Index ?? -1;
                StateOf(a, AgentState.Killed);
                _agent.OnAgentRemoved(a, by, AgentState.Killed, blow);
                foreach (var (o, list) in new (object, string)[] { (_m, "_activeAgents"), (a.Team, "_activeAgents") }) ((System.Collections.IList)Of(o.GetType(), list).GetValue(o)).Remove(a);
                a.Formation = null;
            });

            private void FirstMessage()
            {
                Theirs();
                JObject w = Last;
                _check(w != null && (string)w["kind"] == "field" && (string)w["asks"] == "plan" && w["ground"] is JObject && w["frame"] is JObject, "contract, a wake: both armies stand on the field: the agent is shown it and asked for its plan (" + (w == null ? "no message; " + Texts(new JArray(Screen)) : (string)w["kind"] + ", " + w["asks"]) + ")");
                JObject inf = Own1(w, "infantry"), arc = Own1(w, "archers");
                _check(inf != null && (int)inf["men"] == 20 && arc != null && (int)arc["men"] == 10 && ((JArray)w["moment"]["theirs"]).Count >= 4, "contract, a moment: its own twenty and ten, and mine beside them (" + Texts(new JArray((w?["moment"]?["own"] as JArray ?? new JArray()).Select(f => f["name"] + " " + f["men"]))) + ")");
                _check(!w.ToString().Contains("\"group\""), "contract, my numbers: no such number in the messages of the enemy's agent");
                _check(inf?["clear_shot"] == null && arc?["clear_shot"] == null && arc?["friend_in_way"] == null, "battle-talk.sure-numbers: no word of clear shots");
                _check(inf?["centre"] != null && inf["block"] != null, "contract, a formation: its middle and its block (" + Texts(inf?["centre"]) + ", " + Texts(inf?["block"]) + ")");
                JToken mine = (w?["moment"]?["theirs"] as JArray)?.FirstOrDefault();
                _check(mine != null && mine["at"] == null && mine["centre"] == null && mine["gap"] == null && inf?["nearest"] == null && inf?["gap"] == null, "contract, a moment: before the fight it isn't told where mine stand, and so not how near they are (" + Texts(mine) + ")");
            }

            private void ItsPlan()
            {
                Theirs();
                Answers("{'wake': 1, 'orders': [{'formation': 'infantry', 'do': 'go', 'at': [30, 0], 'why': 'forward'}, {'formation': 'archers', 'do': 'advance', 'target': 'their infantry', 'why': 'shoot'}]}");
                Formation inf = _theirs.GetFormation(I);
                bool led = Until(() => !inf.IsAIControlled && Calls.Any(c => c.StartsWith("their Infantry SetMovementOrder")));
                _check(led && Does(inf) == "Move", "contract, an answer: its plan is carried out: the infantry marches, led by it and not by the game (" + (inf.IsAIControlled ? "the game leads" : "it leads") + ", " + Does(inf) + "; on my screen " + Texts(new JArray(Screen)) + ")");
                _check(!Calls.Any(c => !c.StartsWith("their ") && c.Contains("Set")), "battle-lieutenant.whose-men: not one order went to a formation of mine (" + All0(Calls.Where(c => !c.StartsWith("their ") && c.Contains("Set"))) + ")");
            }

            /// <summary>Twelve of twenty fall in one go: it is woken for that, once, with what brought them down.</summary>
            private void ItsLosses()
            {
                Theirs();
                Begins("{'wake': 1, 'orders': [{'formation': 'infantry', 'do': 'stop', 'why': 'hold'}, {'formation': 'archers', 'do': 'stop', 'why': 'hold'}]}");
                int had = (int)Last["n"];
                Agent me = _mine.ActiveAgents.First();
                Agent[] men = MenOf(_theirs.GetFormation(I)).ToArray();
                for (int i = 0; i < 12; i++) Fell(men[i], me, i < 9);
                JObject w = Next(had);
                _check(w != null && Texts(w["why"]).Contains("infantry has lost 12 of its 20 men since the last wake"), "contract, woken: twelve of its twenty men have fallen: it is woken for that (" + Texts(w?["why"]) + ")");
                if (w == null) return;
                JObject inf = Own1(w, "infantry");
                _check((int?)inf?["fallen"] == 12 && (int?)inf["men"] == 8 && (int?)inf["felled"]?["arrows"] == 9 && (int?)inf["felled"]["hand"] == 3, "battle-talk.what-felled-them: nine by arrows, three by weapons in the hand (" + Texts(inf?["felled"]) + ", fallen " + inf?["fallen"] + ")");
                _check((int?)w["moment"]["fallen"] == 12 && (int?)w["moment"]["their_fallen"] == 0, "battle-talk.the-score: twelve of its men so far, none of mine (" + w["moment"]["fallen"] + ", " + w["moment"]["their_fallen"] + ")");
                _check(Texts(w["changes"]).Contains("arrows and javelins 9") && Texts(w["changes"]).Contains("weapons in the hand 3"), "contract, changes: the line about it says what brought them down (" + Texts(w["changes"]) + ")");
                had = (int)w["n"];
                Answers("{'wake': " + had + ", 'orders': []}");
                w = Next(had, 1500);
                _check(w == null || !Texts(w["why"]).Contains("infantry has lost"), "contract, woken: and once: the same twelve don't wake it again (" + Texts(w?["why"]) + ")");
            }

            private void ItsGeneral()
            {
                Agent general = null;
                Theirs(() =>
                {
                    general = Man(_theirs, FormationClass.General, 230, 10);
                    general.Formation = _theirs.GetFormation(FormationClass.General);
                    foreach (string f in new[] { "_generalAgent", "GeneralAgent" }) try { Set(_theirs, f, general); break; } catch (MissingFieldException) { }
                });
                bool there = Last?["moment"]?["general"] is JObject;
                Begins("{'wake': 1, 'orders': [{'formation': 'infantry', 'do': 'stop', 'why': 'hold'}]}");
                int had = (int)Last["n"];
                Fell(general, _me);
                Quietly(() => { StateOf(general, AgentState.Active); PutAt(general, 400, 400); });   // a newcomer gets his number
                foreach (Agent a in MenOf(_theirs.GetFormation(I)).Take(12).ToList()) Fell(a, _me);
                JObject w = Next(had);
                _check(there && w != null && (w["moment"]["general"] == null || w["moment"]["general"].Type == JTokenType.Null), "battle-safety.really-lives: its general has fallen, and a newcomer has his number: no message says he is on the field (" + (there ? "" : "never told at all; ") + Texts(w?["moment"]?["general"]) + "; " + Texts(w?["changes"]) + ")");
            }

            private void ItArrives()
            {
                Theirs();
                JObject arc = Own1(Last, "archers");
                string at = arc == null ? "[0, 0]" : arc["at"].ToString(Newtonsoft.Json.Formatting.None);
                Begins("{'wake': 1, 'orders': [{'formation': 'archers', 'do': 'go', 'at': " + at + ", 'why': 'here'}, {'formation': 'infantry', 'do': 'stop', 'why': 'hold'}]}");
                int had = (int)Last["n"];
                JObject w = null;
                var all = new List<string>();
                foreach (Agent a in MenOf(_theirs.GetFormation(I)).Take(12).ToList()) Fell(a, _me);
                w = Next(had);
                foreach (JObject x in Wakes().Where(x => (int)x["n"] > 1)) all.Add(Texts(x["changes"]) + " " + Texts(x["last"]));
                arc = Own1(w, "archers");
                _check(arc?["there"] != null, "battle-talk.arrived: how many of its archers stand at the place it named is told (" + Texts(arc?["there"]) + " there, " + Texts(arc?["arrived"]) + "; " + string.Join(" | ", all) + ")");
            }

            /// <summary>Seven of thirty stand at the place, the others found no way: after ten seconds it is told so, as such.</summary>
            private void OnlySomeArrive()
            {
                Theirs();
                double[] at = Own1(Last, "infantry")["at"].Select(v => (double)v).ToArray();
                at = new[] { at[0] + 60, at[1] };
                double[] map = FieldOf().Frame.ToMap(at);
                Begins("{'wake': 1, 'orders': [{'formation': 'infantry', 'do': 'go', 'at': [" + N0(at[0]) + ", " + N0(at[1]) + "], 'why': 'there'}]}");
                Agent[] men = MenOf(_theirs.GetFormation(I)).ToArray();
                Beats(150);   // all on their way
                Quietly(() => { for (int i = 0; i < 7; i++) PutAt(men[i], (float)map[0] + 0.3f * i, (float)map[1]); _theirs.GetFormation(I).OnUnitAddedOrRemoved(); });                     // seven have found a way
                Beats(40);
                BattleFormation early = Now1("infantry");
                Beats(120);
                BattleFormation late = Now1("infantry");
                _check(early != null && early.There == 7 && early.Arrived == false && early.NoMore != true && late.There == 7 && late.NoMore == true && late.Arrived == false, "contract, a formation: seven of its twenty stand at their place: not arrived; after ten seconds nobody more has come (after 4 s " + early?.There + ", " + early?.Arrived + ", " + early?.NoMore + "; after 16 s " + late?.There + ", " + late?.Arrived + ", " + late?.NoMore + ")");
                // pushed off, and on their way back
                Quietly(() => { for (int i = 0; i < 20; i++) PutAt(men[i], (float)map[0], (float)map[1] + 0.5f * (i - 10)); _theirs.GetFormation(I).OnUnitAddedOrRemoved(); });
                Beats(150);
                int? full = Now1("infantry")?.There;
                Quietly(() => { for (int i = 0; i < 20; i++) PutAt(men[i], (float)map[0] + 80, (float)map[1] + 60); _theirs.GetFormation(I).OnUnitAddedOrRemoved(); });
                Beats(150);
                Quietly(() => { for (int i = 0; i < 7; i++) PutAt(men[i], (float)map[0], (float)map[1] + 0.5f * i); _theirs.GetFormation(I).OnUnitAddedOrRemoved(); });
                Beats(30);
                BattleFormation back = Now1("infantry");
                _check(full >= 14 && back?.There == 7 && back.NoMore != true, "contract, a formation: they were pushed off their place, and three seconds ago the first seven came back: more have come, so nobody says that nobody more comes (" + full + " there, then " + back?.There + ", " + back?.NoMore + ")");
            }
            /// <summary>What the agent would be told of this formation now.</summary>
            private BattleFormation Now1(string name) => FieldOf().Moment(true, true, OrderOf()).Own.FirstOrDefault(x => x.Name == name);
            private BattleField FieldOf() => (BattleField)typeof(BattleAgent).GetFields(All).First(x => x.FieldType == typeof(BattleField)).GetValue(_agent);
            private Func<int, string> OrderOf() { var hands = (BattleHands)typeof(BattleAgent).GetFields(All).First(x => x.FieldType == typeof(BattleHands)).GetValue(_agent); return hands == null ? (Func<int, string>)null : s => "an order"; }

            private void Struck(Agent a, Agent by, bool engine) => Quietly(() =>
            {
                var blow = default(Blow); var hit = default(AttackCollisionData);
                _agent.OnScoreHit(a, by, null, false, engine, in blow, in hit, 10, 0, 0);
            });

            /// <summary>Stones and bolts of siege engines are told apart from arrows.</summary>
            private void BySiegeEngines()
            {
                Theirs();
                Begins("{'wake': 1, 'orders': [{'formation': 'infantry', 'do': 'stop', 'why': 'hold'}]}");
                Agent me = _mine.ActiveAgents.First();
                Agent[] men = MenOf(_theirs.GetFormation(I)).ToArray();
                for (int i = 0; i < 4; i++) { Struck(men[i], me, true); Fell(men[i], me, true); }     // stones
                for (int i = 4; i < 6; i++) { Struck(men[i], me, false); Fell(men[i], me, true); }    // arrows
                Struck(men[6], me, true); Struck(men[6], me, false); Fell(men[6], me, false);        // a stone hurt him, a sword killed him
                Agent hisOwn = _theirs.ActiveAgents.Last(a => a.Formation != null);
                Struck(_mine.ActiveAgents.Last(), hisOwn, true);
                Fell(_mine.ActiveAgents.Last(), hisOwn, true);
                BattleMoment m = FieldOf().Moment(true, true, null);
                BattleFelled f = m.Own.First(x => x.Name == "infantry").Felled;
                _check(f != null && f.Engines == 4 && f.Arrows == 2 && f.Hand == 1 && f.Other == 0, "battle-talk.what-felled-them: four by engines, two by arrows, and one whom a stone had only hurt, by a sword (" + (f == null ? "nothing" : f.Engines + ", " + f.Arrows + ", " + f.Hand + ", " + f.Other) + ")");
                _check(m.Fallen == 7 && m.ToEngines == 4 && m.TheirFallen == 1 && m.TheirToEngines == 1, "battle-talk.the-score: seven of its own, four of them to engines; one of mine, to an engine (" + m.Fallen + ", " + m.ToEngines + ", " + m.TheirFallen + ", " + m.TheirToEngines + ")");
            }

            private void WhoFled()
            {
                Theirs();
                Begins("{'wake': 1, 'orders': [{'formation': 'infantry', 'do': 'stop', 'why': 'hold'}]}");
                Agent me = _mine.ActiveAgents.First();
                Agent[] men = MenOf(_theirs.GetFormation(I)).ToArray();
                Quietly(() => { for (int i = 0; i < 3; i++) { _agent.OnAgentFleeing(men[i]); men[i].Formation = null; } });   // the game takes a man who runs out of his formation
                BattleFormation f = Now1("infantry");
                int? fled = f.Fled;
                Fell(men[0], me);
                f = Now1("infantry");
                _check(fled == 3 && f.Fled == 2 && f.Fallen == 1, "contract, a formation: three run away, and one of them is struck down on the way: two fled and one fell, nobody counts twice (" + fled + "; then " + f.Fled + ", " + f.Fallen + ")");
                Agent horse = null;
                Quietly(() => { horse = Man(_theirs, FormationClass.Cavalry, 210, 5); Beasts.Add(horse); });
                int before = FieldOf().Moment(true, true, null).Fallen;
                Fell(horse, me);
                _check(FieldOf().Moment(true, true, null).Fallen == before, "battle-talk.the-score: a horse that falls is no man (" + before + ", then " + FieldOf().Moment(true, true, null).Fallen + ")");
                _kindSaid = "field battle"; _mayRetreat = true;
                try { Theirs(null, true); } finally { _kindSaid = null; _mayRetreat = false; }
                Begins("{'wake': 1, 'orders': [{'formation': 'infantry', 'do': 'retreat', 'why': 'away'}, {'formation': 'archers', 'do': 'stop', 'why': 'hold'}]}");
                _check(Now1("infantry").Retreats == true && Now1("archers").Retreats != true, "contract, a formation: where a check lets it retreat, its order is one: that is known, and of the other one it isn't so (" + Now1("infantry").Retreats + ", " + Now1("archers").Retreats + ")");
            }

            /// <summary>A formation dies out and the next wave fills it: that is a new one, nothing of the old one's losses is told of it.</summary>
            private void TheNextWave()
            {
                Theirs();
                Begins("{'wake': 1, 'orders': [{'formation': 'infantry', 'do': 'stop', 'why': 'hold'}]}");
                foreach (Agent a in MenOf(_theirs.GetFormation(R)).ToList()) Fell(a, _me);
                Beats(20);
                Quietly(() => { for (int i = 0; i < 8; i++) Man(_theirs, FormationClass.Ranged, 260 + i, 40).Formation = _theirs.GetFormation(R); });
                Beats(20);
                BattleMoment m = FieldOf().Moment(true, true, null);
                BattleFormation f = m.Own.FirstOrDefault(x => x.Slot == (int)R);
                _check(f != null && f.Men == 8 && f.Had == 8 && f.Fallen == 0 && (f.Felled == null || f.Felled.Arrows == 0) && m.Fallen == 10, "contract, a formation: ten archers have died out and eight come with the next wave: a formation that has had eight and lost none; the army has lost ten (" + (f == null ? "none" : f.Name + ": " + f.Men + " of " + f.Had + ", fallen " + f.Fallen) + "; the army " + m.Fallen + ")");
            }

            private void NewMen()
            {
                Theirs();
                Begins("{'wake': 1, 'orders': [{'formation': 'infantry', 'do': 'stop', 'why': 'hold'}]}");
                Beats(10);
                bool none = FieldOf().Moment(true, true, null).NewMenAt == null;
                Quietly(() => { foreach (Agent a in MenOf(_theirs.GetFormation(I)).Take(6).ToList()) a.Formation = _theirs.GetFormation(R); });
                Beats(20);
                bool moved = FieldOf().Moment(true, true, null).NewMenAt == null;
                Quietly(() => { for (int i = 0; i < 6; i++) Man(_theirs, FormationClass.Infantry, 300 + i % 3, 70 + i / 3).Formation = _theirs.GetFormation(I); });
                Beats(20);
                double[] at = FieldOf().Moment(true, true, null).NewMenAt, map = at == null ? null : FieldOf().Frame.ToMap(at);
                _check(none && moved && map != null && Math.Abs(map[0] - 301) < 4 && Math.Abs(map[1] - 70.5) < 4, "contract, a moment: where its new men arrive is known once the first have come, at 301/70 on the map; not before, and men who only change their formation are no new ones (" + (none ? "" : "told at once; ") + (moved ? "" : "told of men who only changed; ") + (map == null ? "none" : N0(map[0]) + "/" + N0(map[1])) + ")");
            }

            /// <summary>How many stand on a wall, and for how many there is ground where they were sent.</summary>
            private void OnAWall()
            {
                Theirs(() => Castle(true));
                BattleField field = FieldOf();
                field.OnWall = p => p.z > 10;
                Agent[] men = MenOf(_theirs.GetFormation(I)).ToArray();
                Quietly(() => { for (int i = 0; i < 6; i++) PutAt(men[i], 102, 78 + i, 12); });
                Beats(5);
                field.OnWall = p => p.z > 10;
                BattleFormation inf = Now1("infantry"), arc = Now1("archers");
                _check(inf?.OnWall == 6 && arc?.OnWall == 0, "contract, a formation: six of its infantry stand on a wall, none of its archers (" + inf?.OnWall + ", " + arc?.OnWall + ")");
                field.Ordered = s => s == 0 ? new BattleOrdered { At = new Vec3(102, 80, 12), Dir = new Vec2(-1, 0), Room = 8 } : null;
                inf = Now1("infantry");
                _check(inf?.Room == 8 && inf.There == 6 && inf.Arrived == true, "contract, a formation: there is ground for eight at its place and six of its twenty stand there: that is told, and it has arrived (room " + inf?.Room + ", " + inf?.There + " there, " + inf?.Arrived + ")");
            }

            /// <summary>The loading waits for the plan of a large army; a small one is asked all the same, and nothing waits.</summary>
            private void TheLoadingWaits()
            {
                foreach (int least in new[] { 0, 30, 31 })
                {
                    _least = least;
                    try { Theirs(); } finally { _least = null; }
                    bool waits = _agent.HoldsPicture(out string say);
                    JObject w = Last;
                    _check(waits == (least <= 30) && w != null && (string)w["asks"] == "plan", "battle-placing.small-fights: its army has 30 men and the loading waits from " + least + " on: it " + (least <= 30 ? "waits" : "doesn't wait") + ", and the agent is asked either way (" + waits + ", " + say + "; " + (w == null ? "no message" : (string)w["asks"]) + ")");
                }
            }
            private static bool _slow;
            private static int _search;
            private static bool NotYet(ref bool __result) { if (_search <= 0) return true; _search--; __result = false; return false; }
            /// <summary>At a castle the question waits for the castle's places, which are found a little later. The plan is asked for all the same while the loading waits, and once it is there nothing waits any more.</summary>
            private void TheLoadingWaitsAtACastle()
            {
                if (!_slow) { _slow = true; new Harmony("smoketest.their-agent").Patch(AccessTools.Method(typeof(BattleSiege), "Found"), prefix: new HarmonyMethod(typeof(Field).GetMethod("NotYet", All))); }
                _search = 40;   // so many looks later the places are found
                _least = 0;
                try { Theirs(() => Castle(true)); } finally { _least = null; }
                bool asked = Until(() => Last != null && (string)Last["asks"] == "plan");
                bool waits = _agent.HoldsPicture(out string say);
                _check(asked && waits && !_m.IsDeploymentFinished, "battle-placing.waits: at a castle the plan is asked for while the loading still waits, not only when the fight begins (" + (Last == null ? "no message" : (string)Last["asks"]) + "; waits " + waits + ", " + say + "; looks left " + _search + ")");
                _search = 0;
                if (!asked) return;
                Answers("{'wake': 1, 'orders': [{'formation': 'infantry', 'do': 'hold side', 'side': 'left', 'why': 'the tower comes there'}]}");
                bool over = Until(() => !_agent.HoldsPicture(out _), 6000);
                _check(over, "battle-placing.waits: its plan is there: the loading goes on (" + say + "; " + string.Join(" / ", Screen) + ")");
            }
            private int? _least;                          // from how many men on the loading waits; null: it is over already

            /// <summary>Who still has how many men to come: mine attack with 300 left, its own side defends with 700.</summary>
            private void StillToCome()
            {
                _seen.Clear();
                foreach (bool mineAttack in new[] { true, false })
                {
                    Theirs(() =>
                    {
                        var s = Bare<DefaultBattleMissionAgentSpawnLogic>();
                        List<MissionSpawnPhase> Left(int n) { var p = Bare<MissionSpawnPhase>(); Set(p, "RemainingSpawnNumber", n); return new List<MissionSpawnPhase> { p }; }
                        Set(s, "_phases", new[] { Left(700), Left(300) });   // the defenders', the attackers'
                        ((System.Collections.IList)_m.MissionBehaviors).Add(s);
                    }, !mineAttack);
                    JToken m = Last?["moment"];
                    int own = mineAttack ? 700 : 300, theirs = mineAttack ? 300 : 700;
                    _check((int?)m?["to_come"] == own && (int?)m["their_to_come"] == theirs, "battle-talk.the-score: " + (mineAttack ? "I attack" : "I defend") + ": it still has " + own + " to come, and I have " + theirs + " (" + Texts(m?["to_come"]) + ", " + Texts(m?["their_to_come"]) + (m == null ? "; no message: " + string.Join(" / ", Screen) + " " + string.Join(" || ", _seen.Where(x => !x.StartsWith("MissingField")).Take(6)) : "") + ")");
                }
            }

            /// <summary>Two of mine and two of its own, each at its own distance: the nearest one is told for either side.</summary>
            private void NearestOfBoth()
            {
                Theirs();
                Quietly(() =>
                {
                    foreach (Agent a in _mine.ActiveAgents.ToList()) if (a != _me && a.Formation != F(I) && a.Formation != F(R)) { a.Formation = null; ((System.Collections.IList)Of(typeof(Team), "_activeAgents").GetValue(_mine)).Remove(a); }
                    int i = 0;
                    foreach (Agent a in MenOf(_theirs.GetFormation(I))) PutAt(a, 200, i++);                  // its infantry at 200, beside 0 to 19
                    i = 0; foreach (Agent a in MenOf(_theirs.GetFormation(R))) PutAt(a, 260, i++);           // its archers 60 m behind
                    i = 0; foreach (Agent a in MenOf(F(I))) PutAt(a, 160, i++);                              // my infantry 40 m before its infantry
                    i = 0; foreach (Agent a in MenOf(F(R))) PutAt(a, 100, i++);                              // my archers 60 m behind mine
                    foreach (Formation x in new[] { F(I), F(R), _theirs.GetFormation(I), _theirs.GetFormation(R) }) x.OnUnitAddedOrRemoved();
                });
                Beats(20);
                BattleMoment m = FieldOf().Moment(true, true, null);
                BattleFormation inf = m.Own.First(x => x.Slot == 0), arc = m.Own.First(x => x.Slot == 1), mine = m.Theirs.First(x => x.Slot == 0), bows = m.Theirs.First(x => x.Slot == 1);
                bool Gap(BattleFormation x, string who, double gap) => x.Nearest == who && x.Gap != null && x.Gap.Value > gap - 7 && x.Gap.Value <= gap;   // a rank is a metre or two deep, and one that looks aslant stands on more
                _check(Gap(inf, mine.Name, 40) && Gap(arc, mine.Name, 100) && Gap(mine, inf.Name, 40) && Gap(bows, inf.Name, 100), "contract, a formation: who is nearest and how far, for either side: 40 m between the infantries, 100 from the archers behind (" + string.Join("; ", new[] { inf, arc, mine, bows }.Select(x => x.Name + ": " + x.Nearest + " " + x.Gap)) + ")");
                _check((inf.Contact == null || inf.Contact.Count == 0), "battle-words.contact: at 40 m nobody is in contact");
                Quietly(() => { int i = 0; foreach (Agent a in MenOf(F(I))) PutAt(a, 186, i++); F(I).OnUnitAddedOrRemoved(); });
                Beats(20);
                m = FieldOf().Moment(true, true, null);
                inf = m.Own.First(x => x.Slot == 0); arc = m.Own.First(x => x.Slot == 1);
                _check(inf.Contact != null && inf.Contact.Count == 1 && (arc.Contact == null || arc.Contact.Count == 0), "battle-words.contact: at 14 m its infantry is in contact with mine, its archers aren't (" + Texts(new JArray((inf.Contact ?? new List<string>()).ToArray())) + "; gap " + inf.Gap + ")");
            }

            /// <summary>As at Ashúrz: I storm, its agent holds the castle.</summary>
            private void ItsCastle()
            {
                Theirs(() => Castle(true));
                JObject w = Last;
                _check(w != null && (string)w["kind"] == "field" && (string)w["ground"]?["gate_side"] == "middle" && ThingOf(w, "outer gate") != null && (string)ThingOf(w, "outer gate")["state"] == "shut", "contract, a castle: the first message names its things and on which side the gate is (" + (w == null ? "no message; " + Texts(new JArray(Screen)) : w["ground"]?["gate_side"] + "; " + Texts(new JArray((w["ground"]?["things"] as JArray ?? new JArray()).Select(t => t["name"] + " " + t["state"])))) + ")");
                if (w == null) return;
                List<BattleCastleSide> sides = FieldOf().Moment(true, true, null).Sides;
                _check(sides != null && sides.Count == 3 && sides.All(s => !s.Open), "contract, the sides: its written orders can ask about the castle too: three sides, all shut (" + (sides == null ? "none" : string.Join(", ", sides.Select(s => s.Name + " " + s.Open))) + ")");
                Begins("{'wake': 1, 'orders': [{'formation': 'infantry', 'do': 'hold side', 'side': 'left', 'why': 'the tower comes there'}]}");
                int had = (int)Last["n"];
                Quietly(() => { Set(_leftWall, "IsBreachedWall", true); Set(_outer.DestructionComponent, "_hitPoint", 0f); foreach (SiegeLane l in TeamAISiegeComponent.SiegeLanes) l.RefreshLane(); });
                w = Next(had);
                _check(w != null && Texts(w["why"]).Length > 4, "contract, a castle: a wall is breached and the gate is beaten in: that wakes it (" + Texts(w?["why"]) + ")");
                _check((string)ThingOf(w, "left wall")?["state"] == "breached" && (string)ThingOf(w, "outer gate")?["state"] == "destroyed", "contract, a castle: and the message shows them as they are now (left wall " + ThingOf(w, "left wall")?["state"] + ", outer gate " + ThingOf(w, "outer gate")?["state"] + ")");
            }

            /// <summary>Its ballista: what it could hit now, and whom it aims at.</summary>
            private void ItsEngine()
            {
                Reach = p => p.x < 60 && p.y < 40;     // it reaches my infantry at 0 to 19 and 0, not my archers at 60 beside
                _seen.Clear();
                try
                {
                    Theirs(() => { Castle(true); Set(_ballista, "DefaultSide", BattleSideEnum.Defender); Set(_ballista, "CurrentAmmo", 20); Set(_ballista, "StartingAmmoCount", 20); });
                    JObject b = ThingOf(Last, "ballista");
                    Begins("{'wake': 1, 'orders': [{'formation': 'infantry', 'do': 'stop', 'why': 'hold'}]}");
                    int had = (int)Last["n"];
                    Quietly(() => { Set(_outer.DestructionComponent, "_hitPoint", 0f); foreach (SiegeLane l in TeamAISiegeComponent.SiegeLanes) l.RefreshLane(); });
                    JObject w = Next(had);
                    if (w == null) { _check(false, "contract, a castle: the outer gate falls: that wakes it"); return; }
                    b = ThingOf(w, "ballista");
                    string[] can = (b?["can_hit"] as JArray)?.Select(x => (string)x).ToArray() ?? new string[0];
                    _check(b?["can_hit"] == null, "contract, an engine: nobody works its ballista: it could hit nobody now, so nothing is told (" + Texts(b?["can_hit"]) + ")");
                    had = (int)w["n"];
                    Answers("{'wake': " + had + ", 'orders': []}");
                    Until(() => false, 700);
                    Quietly(() => { Agent gunner = MenOf(_theirs.GetFormation(R)).First(); Set(_ballista, "PilotStandingPoint", _ballista.StandingPoints[0]); Set(_ballista.StandingPoints[0], "_userAgent", gunner); Set(_ram.DestructionComponent, "_hitPoint", 0f); });
                    w = Next(had);
                    if (w == null) { _check(false, "contract, a castle: my ram is destroyed: that wakes it"); return; }
                    b = ThingOf(w, "ballista");
                    can = (b?["can_hit"] as JArray)?.Select(x => (string)x).ToArray() ?? new string[0];
                    _check((string)b?["state"] == "the game chooses" && can.Contains("their infantry") && !can.Contains("their archers"), "contract, an engine: its ballista could hit my infantry and not my archers, and the game chooses for it (" + Texts(b) + "; seen " + string.Join(" || ", _seen.Where(x => !x.StartsWith("MissingField")).Take(8)) + ")");
                    had = (int)w["n"];
                    Answers("{'wake': " + had + ", 'orders': [], 'engines': [{'engine': 'ballista', 'aim': 'their infantry'}]}");
                    Until(() => false, 700);
                    Quietly(() => { Set(_inner.DestructionComponent, "_hitPoint", 0f); foreach (SiegeLane l in TeamAISiegeComponent.SiegeLanes) l.RefreshLane(); });
                    w = Next(had);
                    b = ThingOf(w, "ballista");
                    _check(b != null && Texts(b["state"]).Contains("their infantry"), "contract, an engine: on its word it aims at my infantry, and the next message says so (" + Texts(b) + "; " + Texts(w?["last"]) + ")");
                }
                finally { Reach = null; }
            }

            /// <summary>Inside a castle a place beside a formation is a place; bare metres mean the ground there.</summary>
            private void BesideInTheCastle()
            {
                Theirs(() => Castle(true));
                Begins("{'wake': 1, 'orders': [{'formation': 'infantry', 'do': 'stop', 'why': 'hold'}, {'formation': 'archers', 'do': 'go', 'at': {'behind': 'infantry', 'by': 20}, 'why': 'behind them'}]}");
                Formation f = _theirs.GetFormation(R);
                string does = Does(f);
                int had = (int)Last["n"];
                Quietly(() => { Set(_outer.DestructionComponent, "_hitPoint", 0f); foreach (SiegeLane l in TeamAISiegeComponent.SiegeLanes) l.RefreshLane(); });
                JObject w = Next(had);
                _check(!f.IsAIControlled && does == "Move", "contract, places beside a formation: inside the castle its archers go behind its infantry: it is given (" + does + "; " + string.Join(" | ", Wakes().Select(x => Texts(x["last"]) + " " + Texts(x["changes"]))) + "; " + All0(Calls.Where(c => c.StartsWith("their "))) + "; AI " + f.IsAIControlled + "; screen " + All0(Screen) + "; seen " + string.Join(" || ", _seen.Where(x => !x.StartsWith("MissingField")).Take(8)) + ")");
            }

            private const string NoRetreat = "a garrison fights to the end: there is no \"retreat\" here";
            private void GateFalls(CastleGate g) => Quietly(() => { Set(g.DestructionComponent, "_hitPoint", 0f); foreach (SiegeLane l in TeamAISiegeComponent.SiegeLanes) l.RefreshLane(); });

            /// <summary>Its agent holds a stormed castle: no retreat, alone, as a next order or in a written one. As the stormer it has none either, see BattleStormBench.cs; in the open see BattleRetreatBench.cs.</summary>
            private void ToTheDeath()
            {
                Theirs(() => Castle(true));
                Begins("{'wake': 1, 'write': [{'name': 'to the keep', 'definition': {'name': 'to the keep', 'start': 'a', 'steps': {'a': {'order': {'do': 'go', 'at': 'left wall'}, 'rules': [{'if': 'seconds_in_step > 3', 'go_on': 'b'}]}, 'b': {'order': {'do': 'retreat'}, 'rules': [{'if': 'false', 'end': true}]}}}}], 'orders': [{'formation': 'infantry', 'do': 'retreat', 'why': 'away'}, {'formation': 'archers', 'do': 'go', 'at': 'left wall', 'then': {'do': 'go', 'at': 'behind the left wall', 'then': {'do': 'retreat'}}, 'why': 'up, then away'}]}");
                int had = (int)Last["n"];
                GateFalls(_outer);
                JObject w = Next(had);
                string told = string.Join(" | ", Wakes().Select(x => Texts(x["last"]) + " " + Texts(x["changes"])));
                _check(!Does(_theirs.GetFormation(I)).StartsWith("Retreat") && told.Contains("retreat") && told.Contains(NoRetreat), "battle-siege.no-retreat-there: its infantry in the stormed castle is to run: refused, with the reason (" + Does(_theirs.GetFormation(I)) + "; " + told + ")");
                _check(Does(_theirs.GetFormation(R)) != "Retreat" && told.Contains("the \"retreat\" that was to follow is left out, " + NoRetreat), "battle-siege.no-retreat-there: a retreat deep in the chain is left out, and the order before it is given (" + Does(_theirs.GetFormation(R)) + "; " + told + ")");
                _check(told.Contains("its step \"b\" gives \"retreat\", and " + NoRetreat) && !told.Contains("can be used"), "battle-siege.no-retreat-there: a written order with a retreat is kept for other battles, and it is told that it can't be started here (" + told + ")");
                if (w == null) return;
                had = (int)w["n"];
                Answers("{'wake': " + had + ", 'orders': [{'formation': 'infantry', 'do': 'rules', 'order': 'to the keep', 'why': 'away'}]}");
                Until(() => false, 700);
                GateFalls(_inner);
                w = Next(had);
                _check(Texts(w?["last"]).Contains("gives \"retreat\"") && !Does(_theirs.GetFormation(I)).StartsWith("Retreat"), "battle-siege.no-retreat-there: and it isn't started when it is given all the same (" + Texts(w?["last"]) + ")");
                // what is left of it is what they do already: the cut is told all the same
                Theirs(() => Castle(true));
                Begins("{'wake': 1, 'orders': [{'formation': 'archers', 'do': 'go', 'at': 'left wall', 'why': 'up'}]}");
                had = (int)Last["n"];
                GateFalls(_outer);
                w = Next(had);
                if (w == null) return;
                had = (int)w["n"];
                Answers("{'wake': " + had + ", 'orders': [{'formation': 'archers', 'do': 'go', 'at': 'left wall', 'then': {'do': 'retreat'}, 'why': 'up, then away'}]}");
                Until(() => false, 700);
                GateFalls(_inner);
                w = Next(had);
                _check(Texts(w?["last"]).Contains("the \"retreat\" that was to follow is left out") && Does(_theirs.GetFormation(R)) == "Move", "contract, a garrison: its archers go to the left wall already, and now a retreat is to follow: that it is left out is told all the same (" + Texts(w?["last"]) + "; " + Does(_theirs.GetFormation(R)) + ")");
            }

            /// <summary>The same for the engine of the enemy's agent: it is woken when the engine begins to wait, and reads later that it goes on.</summary>
            private void ItsEngineWaits()
            {
                Reach = p => true;
                try
                {
                    Theirs(() => { Castle(true); Set(_ballista, "DefaultSide", BattleSideEnum.Defender); Set(_ballista, "CurrentAmmo", 20); Set(_ballista, "StartingAmmoCount", 20); Agent gunner = MenOf(_theirs.GetFormation(R)).First(); Set(_ballista.StandingPoints[0], "_userAgent", gunner); });
                    double[] at = FieldOf().Frame.FromMap(-60, 0);
                    int had = 1;
                    Begins("{'wake': 1, 'orders': [{'formation': 'infantry', 'do': 'stop', 'why': 'hold'}], 'engines': [{'engine': 'ballista', 'aim': [" + N0(at[0]) + ", " + N0(at[1]) + "]}]}");
                    JObject w = null;
                    Until(() => (w = Wakes().FirstOrDefault(x => Texts(x["why"]).Contains("waits with its shots"))) != null);
                    _check(w != null && Texts(w["why"]).Contains("nobody of theirs is within 10 m of it"), "battle-siege.empty-told: its ballista aims at bare ground: that wakes it (" + string.Join(" | ", Wakes().Select(x => Texts(x["why"]))) + ")");
                    if (w == null) return;
                    had = (int)w["n"];
                    _check(Texts(ThingOf(w, "ballista")?["state"]).Contains("(waits: nobody is there)"), "contract, an engine that waits: and its line says so (" + Texts(ThingOf(w, "ballista")) + ")");
                    Answers("{'wake': " + had + ", 'orders': []}");
                    Until(() => false, 700);
                    int n = (int)Last["n"];
                    Quietly(() => { int i = 0; foreach (Agent a in MenOf(F(I))) PutAt(a, -60 + i++ % 4, 0); });
                    JObject woken = Next(n, 1500);
                    _check(woken == null || !Texts(woken["why"]).Contains("shoots now"), "battle-siege.empty-told: mine come there and it goes on: that alone doesn't wake it (" + Texts(woken?["why"]) + ")");
                    GateFalls(_outer);
                    w = Next(woken == null ? n : (int)woken["n"]);
                    _check(string.Join(" ", Wakes().Select(x => Texts(x["changes"]) + Texts(x["last"]) + Texts(x["why"]))).Contains("shoots now: some of theirs are there"), "battle-siege.empty-told: it reads it in its next message (" + Texts(w?["changes"]) + "; " + Texts(w?["last"]) + ")");
                }
                finally { Reach = null; }
            }

            /// <summary>Its archers alone were to work the ballista, and they are all gone: it calls whoever is near again.</summary>
            private void NobodyWorksItAlone()
            {
                Theirs(() => { Castle(true); Set(_ballista, "DefaultSide", BattleSideEnum.Defender); });
                Begins("{'wake': 1, 'orders': [{'formation': 'infantry', 'do': 'stop', 'why': 'hold'}, {'formation': 'archers', 'do': 'work', 'thing': 'ballista', 'alone': true, 'why': 'shoot'}]}");
                bool alone = !_ballista.ForcedUse && _ballista.IsUsedByFormation(_theirs.GetFormation(R));
                foreach (Agent a in MenOf(_theirs.GetFormation(R)).ToList()) Fell(a, _me);
                Until(() => _ballista.ForcedUse, 3000);
                _check(alone && _ballista.ForcedUse, "battle-siege.crews: the archers who worked the ballista alone have all fallen: it calls its crew by itself again (" + (alone ? "" : "they never worked it alone; ") + "calls " + _ballista.ForcedUse + "; " + string.Join(" | ", Wakes().Select(x => Texts(x["changes"]))) + ")");
            }

            private void TheEndOfIt()
            {
                foreach (var (what, result, words) in new[] { ("I am beaten", false, "won"), ("I win", true, "won") })
                {
                    Theirs();
                    Beats(20);
                    _agent.OnMissionResultReady(result ? MissionResult.CreateSuccessful(_m) : MissionResult.CreateDefeated(_m));
                    Beats(5);
                    typeof(BattleAgent).GetMethod("OnEndMission", All).Invoke(_agent, null);
                    string over = Path.Combine(_files, "over.json");
                    for (int i = 0; i < 300 && !File.Exists(over); i++) System.Threading.Thread.Sleep(10);
                    JObject o = File.Exists(over) ? JObject.Parse(File.ReadAllText(over)) : null;
                    string want = what == "I win" ? "they won" : "you won";
                    _check((string)o?["result"] == want, "contract, the end: " + what + ": to its agent that reads \"" + want + "\" (" + (o == null ? "no over.json" : (string)o["result"]) + ")");
                    _check(o != null && (o["recording"] == null || o["recording"].Type == JTokenType.Null || Path.IsPathRooted((string)o["recording"])), "battle-safety.full-paths: the recording is named by its whole path, or not at all (" + Texts(o?["recording"]) + ")");
                }
            }

            /// <summary>The recording of such a battle: every man's height beside his place, and how high each formation stands.</summary>
            private void Recorded()
            {
                _now = null; _lieutenant = null;
                Fresh();
                Quietly(() => Soldiers(true));
                Quietly(() => { int i = 0; foreach (Agent a in _m.Agents) PutAt(a, a.Position.x, a.Position.y, 5 + i++ % 7); });   // each at his own height
                Set(_m, "_missionMode", MissionMode.Battle); Set(_m, "IsDeploymentFinished", true);
                _seen.Clear();
                var rec = new BattleRecorder();
                Set(rec, "Mission", _m);
                rec.EarlyStart();
                var since = DateTime.Now.AddSeconds(-1);
                for (int i = 0; i < 120; i++) { Set(_m, "_cachedMissionTime", _m.CurrentTime + 0.1f); rec.OnMissionTick(0.1f); }
                typeof(BattleRecorder).GetMethod("OnEndMission", All).Invoke(rec, null);
                System.Threading.Thread.Sleep(500);
                string root = Environment.GetEnvironmentVariable("BANNERLORD_AGENTS_ROOT");
                string file = Directory.GetFiles(root, "battle-*.jsonl", SearchOption.AllDirectories).Where(f => File.GetLastWriteTime(f) >= since).OrderBy(f => f).LastOrDefault();
                List<JObject> rows = file == null ? new List<JObject>() : ReadShared(file).Select(l => JObject.Parse(l)).ToList();
                JObject head = rows.FirstOrDefault(r => r["version"] != null);
                List<JObject> frames = rows.Where(r => r["a"] != null).ToList();
                _check(head != null && (int)head["version"] == 5 && frames.Count >= 5, "contract, the recording: a new one is version 5 and has frames (" + (file == null ? "no file; seen " + string.Join(" || ", _seen.Where(x => !x.StartsWith("MissingField")).Take(5)) : (head == null ? "no header" : (string)head["version"].ToString()) + ", " + frames.Count + " frames, " + rows.Count + " rows") + ")");
                if (frames.Count == 0) return;
                JObject f0 = frames[0];
                _check(frames.All(f => f["az"] is JArray), "contract, the recording: every frame has the height of each man (" + frames.Count(f => f["az"] is JArray) + " of " + frames.Count + ")");
                _check(f0["f"] is JObject fs && fs.Properties().All(p => p.Value["z"] != null) || f0["f"] is JArray fa && fa.All(x => x["z"] != null), "contract, the recording: every formation's row has its height (" + Texts(f0["f"]).Substring(0, Math.Min(200, Texts(f0["f"]).Length)) + ")");
                var high = new Dictionary<string, float>();
                foreach (Agent a in _m.Agents) high[a.Position.x.ToString("0.0", CultureInfo.InvariantCulture) + "/" + a.Position.y.ToString("0.0", CultureInfo.InvariantCulture)] = a.Position.z;
                int right = 0, off = 0;
                foreach (JObject f in frames)
                {
                    double[] a = f["a"].Select(v => (double)v).ToArray(), z = f["az"].Select(v => (double)v).ToArray();
                    if (z.Length * 3 != a.Length) { off++; continue; }
                    for (int k = 0; k < z.Length; k++) if (high.TryGetValue(a[3 * k].ToString("0.0", CultureInfo.InvariantCulture) + "/" + a[3 * k + 1].ToString("0.0", CultureInfo.InvariantCulture), out float h0) && Math.Abs(h0 - z[k]) < 0.06) right++; else off++;
                }
                _check(off == 0 && right == frames.Count * 86, "contract, the recording: the heights stand in the same order as the men, each man with his own (" + right + " right, " + off + " wrong)");
                JObject count = frames.Select(f => f["count"] as JObject).FirstOrDefault(c => c != null);
                _check(count?["f"] is JObject rowsOf && rowsOf.Properties().All(p => (p.Value["sight"] as JArray)?.Count == 5), "contract, the recording: a count holds the game's five answers about their targets (" + Texts(count?["f"]?["t0f1"]) + ")");
            }
            private static List<string> ReadShared(string file) { using (var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) using (var r = new StreamReader(s)) return r.ReadToEnd().Split('\n').Where(l => l.Trim().Length > 0).ToList(); }

            // ---------- no further answer comes (ontology/contracts/battle-stops.md) ----------

            private void Stops(string folder, string kind, string why = "the Claude plan is used to 90 percent (its week), and the agent stops at 90")
            {
                string to = Path.Combine(folder, "stopped.json");
                File.WriteAllText(to + ".tmp", "{\"kind\": \"" + kind + "\", \"why\": \"" + why + "\", \"at\": \"" + DateTime.Now.ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture) + "\"}");
                File.Move(to + ".tmp", to);
            }
            private static string Shows() => Screen.Count == 0 ? "nothing" : string.Join(" / ", Screen);
            private const string HasStopped = "The enemy's agent has stopped";

            /// <summary>The battle is on my screen, or something else is.</summary>
            private static void ISee(bool battle)
            {
                Type screens = Assembly.Load("TaleWorlds.ScreenSystem").GetType("TaleWorlds.ScreenSystem.ScreenManager", true);
                object screen = null;
                if (battle) { screen = FormatterServices.GetUninitializedObject(Assembly.Load("TaleWorlds.MountAndBlade.View").GetType("TaleWorlds.MountAndBlade.View.Screens.MissionScreen", true)); GC.SuppressFinalize(screen); }
                Set(screens, "TopScreen", screen);
            }

            private void StopInTheFight()
            {
                Theirs();
                Begins("{'wake': 1, 'orders': [{'formation': 'infantry', 'do': 'go', 'at': [60, 0], 'why': 'forward'}]}");
                Formation inf = _theirs.GetFormation(I);
                bool led = !inf.IsAIControlled;
                Screen.Clear();
                Stops(_files, "plan");
                Until(() => Screen.Any(s => s.Contains(HasStopped)));
                _check(led && inf.IsAIControlled && _theirs.GetFormation(R).IsAIControlled, "battle-safety.last-answer: the plan is used up in the middle of the fight: its army is the game's again at once (" + (led ? "" : "it had never led; ") + (inf.IsAIControlled ? "the game leads" : "nobody leads it") + ")");
                string[] said = Screen.Where(s => s.Contains(HasStopped)).ToArray();
                _check(said.Length == 1 && said[0].Contains("90 percent") && said[0].IndexOf("The game's AI leads the enemy's army again", StringComparison.OrdinalIgnoreCase) >= 0 && said[0].Contains("usage_most"), "battle-safety.stop-told: and I read it: who has stopped, why, who leads now, and what I can do (" + Shows() + ")");
                _check(Screen.Count == 1, "battle-safety.stop-told: in one line, not in two (" + Shows() + ")");
                Until(() => false, 1200);
                int n = (int)Last["n"];
                File.WriteAllText(Path.Combine(_files, "answer-" + n.ToString("000", CultureInfo.InvariantCulture) + ".json"), "{\"n\": " + n + ", \"ok\": false, \"why\": \"the plan is used up\", \"last\": true}");
                Until(() => false, 1500);
                _check(Screen.Count == 1, "contract, the module: an answer marked as the last one is found afterwards: no second line (" + Shows() + ")");
                foreach (Agent a in MenOf(inf).Take(12).ToList()) Fell(a, _me);
                _check(Next(n, 1500) == null, "battle-safety.stop-told: nobody is asked any more, whatever happens (" + Texts(Last["why"]) + ")");
            }

            /// <summary>The call that brought the news brought an answer, too. Both files lie there when the module looks.</summary>
            private void StopWithAnAnswer()
            {
                Theirs();
                Begins("{'wake': 1, 'orders': [{'formation': 'infantry', 'do': 'stop', 'why': 'hold'}]}");
                Agent me = _mine.ActiveAgents.First();
                int had = (int)Last["n"];
                foreach (Agent a in MenOf(_theirs.GetFormation(I)).Take(12).ToList()) Fell(a, me);
                JObject w = Next(had);
                if (w == null) { _check(false, "contract, the module: it was woken by its losses"); return; }
                Calls.Clear(); Screen.Clear();
                Stops(_files, "calls", "40 calls were made in this battle, and calls_most is 40");
                Answers("{'wake': " + w["n"] + ", 'orders': [{'formation': 'infantry', 'do': 'charge', 'why': 'now'}, {'formation': 'archers', 'do': 'charge', 'why': 'now'}]}");
                System.Threading.Thread.Sleep(600);       // both are there before the next frame
                Until(() => Screen.Any(s => s.Contains(HasStopped)));
                Until(() => false, 600);
                _check(!Calls.Any(c => c.Contains("SetMovementOrder Charge")) && _theirs.GetFormation(I).IsAIControlled && _theirs.GetFormation(R).IsAIControlled, "battle-safety.last-answer: an answer lay beside it: nothing of that is given, the game leads (" + All0(Calls) + "; " + Shows() + ")");
                _check(Screen.Count(s => s.Contains(HasStopped)) == 1, "battle-safety.stop-told: told once (" + Shows() + ")");
            }

            private void StopWhileLoading()
            {
                _least = 0;
                try { Theirs(); } finally { _least = null; }
                bool waits = _agent.HoldsPicture(out string say);
                Stops(_files, "sign-in", "Claude Code is signed out");
                bool over = Until(() => !_agent.HoldsPicture(out _), 3000);
                _check(waits && over, "contract, the module: the loading waits for the plan, and that can't come any more: it goes on at once (" + (waits ? "" : "it never waited; ") + (over ? "it went on" : "it still waits: " + say) + ")");
                Until(() => false, 600);
                _check(_theirs.GetFormation(I).IsAIControlled && !Calls.Any(c => c.StartsWith("their ") && c.Contains("SetMovementOrder")), "contract, the module: its men stay as the game places them (" + All0(Calls) + ")");
                _check(Screen.Count(s => s.Contains(HasStopped)) == 1 && Screen.Any(s => s.Contains("signed out") && s.IndexOf("again", StringComparison.OrdinalIgnoreCase) >= 0), "battle-safety.stop-told: and I read it (" + Shows() + ")");
                _check(!Screen.Any(s => s.Contains("the enemy's army again")), "contract, the words: it had never led, so the game doesn't lead \"again\" (" + Shows() + ")");
            }

            /// <summary>While the loading picture is up nobody could read it.</summary>
            private void StopUnderThePicture()
            {
                PropertyInfo up = typeof(TaleWorlds.Engine.LoadingWindow).GetProperty("IsLoadingWindowActive", All);
                Theirs();
                Until(() => false, 300);
                Screen.Clear();
                try
                {
                    up.SetValue(null, true);
                    Stops(_files, "limit", "Claude's limit is reached; it opens again at 23:00");
                    Until(() => false, 1800);
                    int hidden = Screen.Count(s => s.Contains(HasStopped));
                    ISee(false);
                    up.SetValue(null, false);
                    Until(() => false, 500);
                    hidden += Screen.Count(s => s.Contains(HasStopped));   // the picture is gone, but the battle isn't there yet
                    ISee(true);
                    Until(() => Screen.Any(s => s.Contains(HasStopped)), 2000);
                    _check(hidden == 0 && Screen.Count(s => s.Contains(HasStopped)) == 1, "battle-safety.stop-told: under the loading picture nothing is shown, and as soon as I see the battle it is, once (" + hidden + " under it; " + Shows() + ")");
                }
                finally { up.SetValue(null, false); ISee(true); }
            }

            private void MyLieutenantStops()
            {
                _roomThere = true;
                Army();
                _roomThere = false;
                Screen.Clear(); Heard.Clear();
                // the talk is open, as in a battle that began in the game
                var talk = new LieutenantBattleTalk(_lieutenant, "The war stands well.");
                talk.Open();
                Set(typeof(LieutenantBattle), "_talk", talk); Set(typeof(LieutenantBattle), "_side", _lieutenant); Set(typeof(LieutenantBattle), "_mission", _m);
                foreach (FieldInfo f in typeof(BattleMine).GetFields(All)) if (f.FieldType == typeof(bool) && f.Name.IndexOf("talk", StringComparison.OrdinalIgnoreCase) >= 0) f.SetValue(_lieutenant, true);
                Give(Orders(Order(R, "'do': 'go', 'at': [40, 10]"), Order(C, "'do': 'charge'")));
                Frames(20);
                string archers = Does(F(R)), riders = Does(F(C));
                Calls.Clear();
                string folder = _lieutenantFolder;
                talk.Says("Hold where you are, all of you."); talk.Tick(0.001);
                string wake = null;
                for (int i = 0; i < 200 && wake == null; i++) { Alive(); Frames(1); talk.Tick(0.1); System.Threading.Thread.Sleep(10); wake = Directory.Exists(folder) ? Directory.GetFiles(folder, "wake-*.json").FirstOrDefault(x => (string)JObject.Parse(Whole(x))["kind"] == "words") : null; }   // that of my words, not the opening one
                _check(wake != null, "contract, the module: my words went out as a message of their own");
                int n = wake == null ? 1 : (int)JObject.Parse(Whole(wake))["n"];
                Stops(folder, "plan");
                File.WriteAllText(Path.Combine(folder, "answer-" + n.ToString("000", CultureInfo.InvariantCulture) + ".json"), "{\"n\": " + n + ", \"ok\": true, \"seconds\": 2.0, \"answer\": {\"say\": \"they hold\"}}");
                System.Threading.Thread.Sleep(1200);
                string All1() => string.Join(" / ", talk.Lines.Select(l => l.Kind + ": " + l.Text));
                int At1(string words) { for (int i = 0; i < talk.Lines.Count; i++) if (talk.Lines[i].Text != null && talk.Lines[i].Text.Contains(words)) return i; return -1; }
                for (int i = 0; i < 250; i++) { Alive(); Frames(1); talk.Tick(0.1); BattleStopLines.Look(); System.Threading.Thread.Sleep(10); }
                int said = At1("they hold"), told = At1("Your lieutenant has stopped");
                _check(said >= 0 && told > said, "battle-safety.last-answer: my lieutenant's last answer lies beside the stop: it still counts, and I read it before the stop (" + All1() + ")");
                _check(Does(F(R)) == archers && Does(F(C)) == riders && !Calls.Any(AiOn) && !F(R).IsAIControlled && !F(C).IsAIControlled, "battle-safety.stop-says: my men keep the orders they have, and the game's AI isn't switched on for them (" + archers + " and " + riders + ", now " + Does(F(R)) + " and " + Does(F(C)) + ")");
                string line = told < 0 ? "" : talk.Lines[told].Text;
                _check(line.Contains("90 percent") && line.Contains("only you give new ones") && line.Contains("usage_most") && talk.Lines.Concat(Screen.Select(x => new LieutenantBattleTalk.Line { Text = x })).Count(l => l.Text != null && l.Text.Contains("Your lieutenant has stopped")) == 1, "battle-safety.stop-told: and I read once, in its box, that it has stopped (" + All1() + "; screen " + Shows() + ")");
                // whatever I write to it afterwards
                int wakes = Directory.GetFiles(folder, "wake-*.json").Length, lines = talk.Lines.Count;
                talk.Says("Archers back"); talk.Tick(0.001);
                for (int i = 0; i < 30; i++) { Alive(); Frames(1); talk.Tick(0.1); System.Threading.Thread.Sleep(10); }
                _check(Directory.GetFiles(folder, "wake-*.json").Length == wakes && talk.Lines.Skip(lines).Any(l => l.Text != null && l.Text.IndexOf("stopped", StringComparison.OrdinalIgnoreCase) >= 0) && !talk.Waiting, "contract, the module: my next words aren't sent any more, and I read at once why (" + string.Join(" / ", talk.Lines.Skip(lines).Select(l => l.Kind + ": " + l.Text)) + ")");
                Set(typeof(LieutenantBattle), "_talk", null); Set(typeof(LieutenantBattle), "_side", null);

                // words of mine still wait when it stops
                _roomThere = true;
                Army();
                _roomThere = false;
                Screen.Clear();
                talk = new LieutenantBattleTalk(_lieutenant, "The war stands well.");
                talk.Open();
                Set(typeof(LieutenantBattle), "_talk", talk); Set(typeof(LieutenantBattle), "_side", _lieutenant); Set(typeof(LieutenantBattle), "_mission", _m);
                foreach (FieldInfo f in typeof(BattleMine).GetFields(All)) if (f.FieldType == typeof(bool) && f.Name.IndexOf("talk", StringComparison.OrdinalIgnoreCase) >= 0) f.SetValue(_lieutenant, true);
                Frames(10);
                talk.Says("Archers to the wood"); talk.Tick(0.001);
                for (int i = 0; i < 40; i++) { Alive(); Frames(1); talk.Tick(0.1); System.Threading.Thread.Sleep(10); }
                talk.Says("And the riders back"); talk.Tick(0.001);
                for (int i = 0; i < 100; i++) { Alive(); Frames(1); talk.Tick(0.1); System.Threading.Thread.Sleep(10); }
                Stops(_lieutenantFolder, "limit", "Claude's limit is reached; it opens again at 23:00");
                foreach (string sent in Directory.GetFiles(_lieutenantFolder, "wake-*.json")) { int k = (int)JObject.Parse(Whole(sent))["n"]; File.WriteAllText(Path.Combine(_lieutenantFolder, "answer-" + k.ToString("000", CultureInfo.InvariantCulture) + ".json"), "{\"n\": " + k + ", \"ok\": false, \"why\": \"Claude's limit is reached\", \"last\": true}"); }
                for (int i = 0; i < 250; i++) { Alive(); Frames(1); talk.Tick(0.1); BattleStopLines.Look(); System.Threading.Thread.Sleep(10); }
                told = At1("Your lieutenant has stopped");
                line = told < 0 ? "" : talk.Lines[told].Text;
                _check(line.Contains("Your words \"Archers to the wood\" and \"And the riders back\" got no answer.") && talk.Lines.Skip(told + 1).Count() == 0 && !talk.Waiting, "contract, the module: two words of mine still waited, and a refusal came with the stop: the one line names both, and nothing else is said of them (" + All1() + ")");
                Set(typeof(LieutenantBattle), "_talk", null); Set(typeof(LieutenantBattle), "_side", null);
            }

            /// <summary>Both stop for the same reason: the second line is short. In the next battle the first one is whole again.</summary>
            private void BothStop()
            {
                foreach (string battle in new[] { "the first battle", "the next battle" })
                {
                    Army();
                    Screen.Clear();
                    BattleStop plan() => new BattleStop { Kind = "plan", Why = "the Claude plan is used to 90 percent (its week), and the agent stops at 90" };
                    BattleStopLines.Add(false, plan(), true);
                    BattleStopLines.Look();
                    BattleStopLines.Add(true, plan(), false);
                    BattleStopLines.Look();
                    _check(Screen.Count == 2 && Screen[0].StartsWith(HasStopped) && Screen[0].Contains("90 percent") && Screen[1].StartsWith("Your lieutenant has stopped") && Screen[1].Contains("for the same reason") && !Screen[1].Contains("90 percent"), "battle-safety.stop-says: " + battle + ": the enemy's agent stops, and then my lieutenant for the same reason: the first line whole, the second short (" + Shows() + ")");
                }
            }

            /// <summary>By which number I choose each of my formations.</summary>
            private void MyNumbersForThem()
            {
                Army();
                Screen.Clear();
                BattleStopLines.Add(false, new BattleStop { Kind = "failed", Why = "three calls in a row brought nothing: the network is down" }, true);
                BattleStopLines.Look();
                BattleStopLines.Add(true, new BattleStop { Kind = "failed", Why = "three calls in a row brought nothing: the program ended" }, false);
                BattleStopLines.Look();
                _check(Screen.Count == 2 && Screen[1].Contains("the program ended") && !Screen[1].Contains("for the same reason"), "contract, the words: both have failed, but for different reasons: the second line is whole, too (" + Shows() + ")");
                List<BattleFormation> own = _lieutenant.Moment(true).Own;
                _check(own.All(f => f.Group == (f.Slot < 8 ? f.Slot + 1 : (int?)null)) && _lieutenant.Moment(true).Theirs.All(f => f.Group == null), "battle-lieutenant.my-numbers: each formation of mine carries its number into the tables, my guards none, and theirs none (" + string.Join(", ", own.Select(f => f.Name + " " + (f.Group?.ToString() ?? "-"))) + ")");
                IReadOnlyDictionary<string, int> g = _lieutenant.Groups;
                int Of1(string n) => g.TryGetValue(n, out int k) ? k : 0;
                _check(g != null && Of1(N(I)) == 1 && Of1(N(R)) == 2 && Of1(N(C)) == 3 && Of1(N(H)) == 6 && !g.ContainsKey(N(G)) && g.Count == 4, "battle-lieutenant.my-numbers: my formations by the number of their place in the army: 1, 2, 3 and 6, and none for my guards (" + (g == null ? "none" : string.Join(", ", g.Select(x => x.Key + " " + x.Value))) + ")");
                string archers = N(R);
                foreach (Agent a in MenOf(F(R)).ToList()) Dies(a);
                Frames(20);
                g = _lieutenant.Groups;
                _check(Of1(archers) == 2, "contract, my numbers: the archers have died out: a line about them can still name their number (" + string.Join(", ", g.Select(x => x.Key + " " + x.Value)) + ")");
                Quietly(() => { for (int i = 0; i < 8; i++) Man(_mine, FormationClass.HorseArcher, i, 90).Formation = F(FormationClass.HorseArcher); });
                Frames(20);
                BattleFormation fresh = _lieutenant.Moment(true).Own.FirstOrDefault(f => f.Slot == (int)FormationClass.HorseArcher);
                g = _lieutenant.Groups;
                _check(fresh != null && Of1(fresh.Name) == 4, "battle-lieutenant.number-is-place: a new formation at the fourth place has the four, whatever its name (" + fresh?.Name + "; " + string.Join(", ", g.Select(x => x.Key + " " + x.Value)) + ")");
                Army(true, false);
                _check(_lieutenant.Groups != null, "contract, my numbers: in another lord's army the list is there, too");
            }

            private void MapUnreadable()
            {
                Theirs();
                Screen.Clear();
                File.WriteAllText(Path.Combine(_files, "trouble.json"), "{\"what\": \"map\", \"why\": \"no file terrain.bin\"}");
                Until(() => Screen.Any(), 6000);
                Until(() => false, 1200);
                _check(Screen.Count(s => s.Contains("terrain.bin")) == 1, "battle-spots.own-trouble: the battle room can't read this map: I am told so on my screen, once, with the reason (" + (Screen.Count == 0 ? "nothing" : string.Join(" / ", Screen)) + ")");
            }
        }
    }
}
