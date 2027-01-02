using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using BannerlordAgents.Battle;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using Order = TaleWorlds.MountAndBlade.MovementOrder.MovementOrderEnum;

namespace ShapedBench
{
    /// <summary>
    /// The retreat of the enemy agent's whole army (ontology area battle-retreat), in the made-up battle of OrderChecks. The formations, their orders, the reserve's switch
    /// (BattleReinforcementsSpawnController) and the module's hands and BattleAgent are real; made up are the men still to come and the word that the battle is decided. The fault this was
    /// written for: at Dale and Sirannon about 2,000 men each came in after all once the battle was decided, because the formations were given back in that moment.
    /// </summary>
    internal static class RetreatChecks
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        internal static void All()
        {
            MadeBattle.Ready();
            Keyboard();
            try { InTheOpen(); Edge(); Reserve(); CalledOff(); LastStander(); Decided(); GameAlone(); NotFull(); LateComers(); JustCome(); Alone(); Out(); Key(); Counted(); Mine(); }
            finally { MadeBattle.Over(); }
        }

        /// <summary>The agent's frame asks for my key first: a keyboard on which nothing is pressed.</summary>
        private static void Keyboard()
        {
            Type input = Type.GetType("TaleWorlds.InputSystem.Input, TaleWorlds.InputSystem", true);
            input.GetMethod("Initialize", Any).Invoke(null, new[] { Activator.CreateInstance(input.Assembly.GetType("TaleWorlds.InputSystem.EmptyInputManager", true), true), null });
        }

        /// <summary>The battle with the agent's part in it, and the game's own switch for the reserve.</summary>
        internal sealed class Part
        {
            internal readonly MadeBattle B = new MadeBattle(true);
            internal readonly BattleAgent Agent;
            internal readonly DefaultBattleMissionAgentSpawnLogic Spawn;
            internal readonly BattleLead Lead = new BattleLead(180, 600, 20, 3, 2);
            private readonly BattleReinforcementsSpawnController _switch = new BattleReinforcementsSpawnController();
            private readonly List<MissionSpawnPhase>[] _phases = { new List<MissionSpawnPhase> { new MissionSpawnPhase { RemainingSpawnNumber = 500 } }, new List<MissionSpawnPhase> { new MissionSpawnPhase { RemainingSpawnNumber = 700 } } };

            /// <summary>may: it attacks me at my siege camp from outside, where it may retreat. storms: it storms a castle or town, which is fought to the end. Neither: nothing is known of the battle.</summary>
            internal Part(bool may = true, bool storms = false)
            {
                Spawn = Bare<DefaultBattleMissionAgentSpawnLogic>();
                MadeBattle.Set(Spawn, "_phases", _phases);
                MadeBattle.Set(Spawn, "_battleSideSpawnContexts", new[] { Bare<MissionBattleSideSpawnContext>(), Bare<MissionBattleSideSpawnContext>() });
                Spawn.StartSpawner(BattleSideEnum.Attacker);
                Spawn.StartSpawner(BattleSideEnum.Defender);
                B.Mission.MissionBehaviors.Add(Spawn);
                MadeBattle.Set(B.Field, "_spawner", Spawn);
                In(_switch);
                B.Mission.MissionBehaviors.Add(_switch);
                MadeBattle.Set(_switch, "_missionAgentSpawnLogic", Spawn);
                _switch.AfterStart();
                if (storms)
                {
                    // only who storms is asked of it for these orders
                    B.Hands.Castle = Bare<BattleSiege>();
                    MadeBattle.Set(B.Hands.Castle, "Storms", true);
                    MadeBattle.Set(B.Hands.Castle, "_mine", true);
                }
                else if (may) B.Hands.About = new BattleAbout { Kind = BattleKinds.Camp, Side = "attacker", OpenRetreat = true };
                Agent = Bare<BattleAgent>();
                In(Agent);
                foreach (KeyValuePair<string, object> x in new Dictionary<string, object> { ["_opt"] = new BattleOptions(), ["_lead"] = Lead, ["_field"] = B.Field, ["_hands"] = B.Hands, ["_sinceFrame"] = new System.Diagnostics.Stopwatch(), ["_toldIdle"] = new HashSet<string>() })
                    MadeBattle.Set(Agent, x.Key, x.Value);
                Lead.Carried();
            }

            private void In(MissionBehavior b) => typeof(MissionBehavior).GetProperty(nameof(MissionBehavior.Mission)).SetValue(b, B.Mission);
            private static T Bare<T>() { object o = FormatterServices.GetUninitializedObject(typeof(T)); GC.SuppressFinalize(o); return (T)o; }

            internal void Call(string method, params object[] with) => typeof(BattleAgent).GetMethods(Any).Single(m => m.Name == method && m.GetParameters().Length == with.Length).Invoke(Agent, with);
            /// <summary>
            /// A frame of the battle in the game's own order, which goes through its parts from the last to the first: the module's, then the switch for the reserve, then whoever brings men in,
            /// so what counts is whether they are switched on at its end. Before the result as Fight has it; once the battle is decided or the agent is out, nothing but its own frame.
            /// </summary>
            internal void Frame(int times = 1)
            {
                for (int i = 0; i < times; i++)
                {
                    if (!Lead.Decided && !Lead.Out) { B.Frame(0.6f); Call("LookAtRetreat"); }
                    else { MadeBattle.Set(B.Mission, "_cachedMissionTime", B.Mission.CurrentTime + 0.6f); Agent.OnMissionTick(0.6f); }
                    Switch();
                }
            }
            internal void Switch() { _switch.OnMissionTick(0.1f); if (Comes && Retreat.Declared) Ever = true; }
            /// <summary>After the result somebody could have come in.</summary>
            internal bool Ever;
            /// <summary>The game's AI, or another mod, takes one of them and sends it back into the fight.</summary>
            internal void Turn(int s) { B.Of(s).SetControlledByAI(true); B.Of(s).SetMovementOrder(MovementOrder.MovementOrderCharge); }
            internal void Fall(int s) { foreach (Agent a in B.Of(s).GetUnitsWithoutDetachedOnes().ToList()) a.Formation = null; }
            internal void Come(int s, int men) { for (int i = 0; i < men; i++) B.Join(B.Of(s), new Vec3(i, 210 + s), new Vec3(0, -1), false, false, true); }
            internal bool All => Enumerable.Range(0, 8).All(s => B.Of(s).CountOfUnits == 0 || Runs(s));
            internal bool Ai => Enumerable.Range(0, 3).All(s => B.Of(s).IsAIControlled);
            internal BattleFullRetreat Retreat => B.Hands.Retreat;
            internal string Go(int s, string rest) => "{\"formation\": \"" + B.Name(s) + "\", " + rest + "}";
            internal List<string> Run(params int[] who) => B.Say(who.Select(s => Go(s, "\"do\": \"retreat\"")).ToArray());
            internal bool Runs(int s) => !B.Of(s).IsAIControlled && B.Of(s).GetReadonlyMovementOrderReference().OrderEnum == Order.Retreat;
            /// <summary>The game says that the battle is won for me, as it does: it stops both sides' new men, then tells everybody.</summary>
            internal void Result()
            {
                Spawn.StopSpawner(BattleSideEnum.Attacker);
                Spawn.StopSpawner(BattleSideEnum.Defender);
                Agent.OnMissionResultReady(null);
            }
            internal bool Comes => Spawn.IsSideSpawnEnabled(BattleSideEnum.Defender);
            internal string State => "formations on the run: " + string.Join(", ", Enumerable.Range(0, 8).Where(Runs)) + "; the reserve " + (Comes ? "comes" : "stays out") + "; a full retreat " + (Retreat.Stands ? "stands" : "doesn't stand");
        }

        private static void InTheOpen()
        {
            ToTheEnd("in the open", new Part(false), "this battle is fought to the end: there is no \"retreat\" here");
            ToTheEnd("in a storm", new Part(storms: true), "a storm of a castle or town is fought to the end: there is no \"retreat\" here");
        }

        /// <summary>"Fall back" and the field's edge (contract battle-retreat, section 6): in a storm it ends before the game would turn it into flight, elsewhere all stays as it was.</summary>
        private static void Edge()
        {
            const string Inside = "IMBMission.IsPositionInsideBoundaries";
            try
            {
                foreach (int kind in new[] { 0, 1, 2 })
                {
                    bool held = kind < 2;
                    string where = new[] { "in a storm ", "in the open ", "where a check allows a retreat " }[kind];
                    Part New(string rest, int s, out List<string> told) { Engine.On(Inside, a => ((Vec2)a[1]).Length < 1000); var q = new Part(kind == 2, kind == 0); told = q.B.Say(q.Go(s, rest)); q.B.Hands.TakeThings(); return q; }
                    // the field ends so many metres behind the formation's middle, seen from whom it backs away from
                    void Ends(Part q, int s, float behind)
                    {
                        Formation f = q.B.Of(s);
                        Vec2 at = f.CachedAveragePosition, to = ((f.TargetFormation ?? f.CachedClosestEnemyFormation.Formation).CachedMedianPosition.AsVec2 - at).Normalized();
                        Engine.On(Inside, a => Vec2.DotProduct((Vec2)a[1] - at, to) > -behind);
                    }
                    Order Now(Part q, int s) => q.B.Of(s).GetReadonlyMovementOrderReference().OrderEnum;
                    Part p = New("\"do\": \"fall back\"", 0, out _);
                    Ends(p, 0, 20); p.Frame(2);
                    Check.That(where + "with room behind it a formation goes on falling back", Now(p, 0) == Order.FallBack && p.B.Hands.TakeThings().Count == 0, Now(p, 0).ToString());
                    Ends(p, 0, 10); p.Frame();
                    List<string> things = p.B.Hands.TakeThings();
                    if (held) Check.That("  near the edge the order ends, it holds its ground, and the agent is told", Now(p, 0) == Order.Move && things.Count == 1 && things[0].EndsWith("fall back ended: it has come to the field's edge, and there is no \"retreat\" in this battle; it holds its ground"), Now(p, 0) + " " + string.Join(" / ", things));
                    else Check.That("  near the edge too, as before", Now(p, 0) == Order.FallBack && things.Count == 0, Now(p, 0) + " " + string.Join(" / ", things));
                    List<string> again = p.B.Say(p.Go(0, "\"do\": \"fall back\", \"target\": \"their infantry\""));
                    Check.That("  given there it is " + (held ? "refused, with the reason" : "taken, as before"), held ? Now(p, 0) == Order.Move && again.Count == 1 && again[0].EndsWith("not given, the field's edge is right behind it, and there is no \"retreat\" in this battle") : Now(p, 0) == Order.FallBack, string.Join(" / ", again));
                    if (!held) continue;
                    p = New("\"do\": \"fall back\", \"then\": {\"do\": \"charge\"}", 0, out _);
                    Ends(p, 0, 5); p.Frame(2);
                    Check.That("  what was to follow comes", Now(p, 0) == Order.Charge || Now(p, 0) == Order.ChargeToTarget, Now(p, 0) + " " + string.Join(" / ", p.B.Hands.TakeThings()));
                    p = New("\"do\": \"stop\"", 0, out _);
                    p.B.Hands.Take(BattleAnswers.Read("{\"write\": [{\"name\": \"back\", \"definition\": {\"does\": \"backs away\", \"start\": \"back\", \"steps\": {\"back\": {\"order\": {\"do\": \"fall back\"}, \"rules\": [{\"if\": \"seconds > 900\", \"end\": true}]}}}}]}"), p.B.Now, p.B.Ground);
                    List<string> said = p.B.Say(p.Go(1, "\"do\": \"rules\", \"order\": \"back\""));
                    p.B.Hands.TakeThings();
                    bool began = Now(p, 1) == Order.FallBack;
                    Ends(p, 1, 10); p.Frame(3);
                    // orders that take more than a frame, such as men who are moved, are still being given
                    Part w = New("\"do\": \"fall back\"", 0, out _);
                    var waiting = (Queue<Func<Func<bool>, bool>>)typeof(BattleHands).GetField("_todo", Any).GetValue(w.B.Hands);
                    waiting.Enqueue(_ => false);
                    Ends(w, 0, 10); w.Frame(2);
                    bool halted = w.B.Hands.Busy && Now(w, 0) == Order.Move && w.B.Hands.TakeThings().Count == 0;
                    waiting.Clear(); w.Frame();
                    List<string> late = w.B.Hands.TakeThings();
                    Check.That("  while other orders are still being given it is halted all the same, and its end is told after them", halted && Now(w, 0) == Order.Move && late.Count == 1 && late[0].Contains("it has come to the field's edge"), halted + " " + Now(w, 0) + " " + string.Join(" / ", late));
                    w.Frame(5);
                    Check.That("  and that is the end of it", w.B.Hands.TakeThings().Count == 0);
                    Engine.On(Inside, a => ((Vec2)a[1]).Length < 1000);
                    w.B.Say(w.Go(0, "\"do\": \"fall back\"")); w.Frame(2);
                    Check.That("  with room behind it again the same order is taken anew", Now(w, 0) == Order.FallBack, Now(w, 0).ToString());
                    Ends(p, 1, 10);
                    Check.That("  as a step of a written order it stands there", began && Now(p, 1) == Order.Move, began + " " + Now(p, 1) + " " + string.Join(" / ", said) + " / " + string.Join(" / ", p.B.Hands.TakeThings()));
                }
            }
            finally { Engine.On(Inside, a => ((Vec2)a[1]).Length < 1000); }
        }

        private static void ToTheEnd(string where, Part p, string why)
        {
            List<string> told = p.Run(0);
            Check.That(where + " a retreat is refused, and the agent is told why", !p.Runs(0) && told.Count == 1 && told[0].EndsWith("not given, " + why), string.Join(" / ", told));
            told = p.B.Say(p.Go(1, "\"do\": \"advance\", \"target\": \"their infantry\", \"then\": {\"do\": \"retreat\"}"));
            Check.That(where + " it is left out as a next order, and the order before it is given", p.B.Of(1).GetReadonlyMovementOrderReference().OrderEnum == Order.Advance && told.Any(t => t.Contains("the \"retreat\" that was to follow is left out, " + why)), string.Join(" / ", told));
            p.B.Hands.Take(BattleAnswers.Read("{\"write\": [{\"name\": \"away\", \"definition\": " + Away("stop") + "}]}"), p.B.Now, p.B.Ground);
            told = p.B.Hands.TakeTold();
            Check.That(where + " a written order with that step is kept, but for other battles", told.Any(t => t.Contains("is kept for other battles and can't be used in this one: its step \"run\" gives \"retreat\", and " + why)), string.Join(" / ", told));
            told = p.B.Say(p.Go(2, "\"do\": \"rules\", \"order\": \"away\""));
            Check.That(where + " it can't be started", !p.Runs(2) && told.Any(t => t.Contains("not given, its step \"run\" gives \"retreat\"")), string.Join(" / ", told));
            told = p.B.Say(p.Go(0, "\"do\": \"fall back\""));
            Check.That(where + " falling back is still an order", p.B.Of(0).GetReadonlyMovementOrderReference().OrderEnum == Order.FallBack, string.Join(" / ", told));
            p.Frame(3);
            Check.That(where + " nothing of it counts as a retreat, and the reserve comes", !p.Retreat.Stands && p.Comes, p.State);
        }

        private static void Reserve()
        {
            var p = new Part();
            p.Run(0, 1);
            p.Frame(2);
            Check.That("two of three formations on a retreat are no full one, and the reserve comes", p.Runs(0) && p.Runs(1) && !p.Retreat.Stands && p.Comes, p.State);
            p.Run(2);
            p.Frame(2);
            Check.That("with the third it is a full one, and the game itself keeps the reserve out", p.Retreat.Stands && !p.Comes && p.Retreat.ToCome == 500, p.State + "; to come " + p.Retreat.ToCome);
        }

        private static void CalledOff()
        {
            var p = new Part();
            p.Run(0, 1, 2);
            p.Frame(2);
            p.B.Say(p.Go(1, "\"do\": \"advance\""));
            p.Frame(2);
            Check.That("before the result another order to one of them calls it off, and the reserve comes again", !p.Retreat.Stands && p.Comes && !p.Runs(1) && p.Runs(0), p.State);
            p.Run(1);
            p.Frame(2);
            Check.That("and it can be made anew", p.Retreat.Stands && !p.Comes, p.State);
        }

        /// <summary>The last that stood falls to the last man: nobody gives an order then, and the game asks only when one is given.</summary>
        private static void LastStander()
        {
            var p = new Part();
            p.Run(0, 1);
            p.B.Say(p.Go(2, "\"do\": \"advance\""));
            p.Frame(2);
            bool before = p.Comes && !p.Retreat.Stands;
            p.B.Hands.TakeThings();
            p.Fall(2);
            p.Frame();
            Check.That("a rear guard that has fallen leaves a full retreat behind, and the game keeps the reserve out at once", before && p.Retreat.Stands && !p.Comes && p.Runs(0) && p.Runs(1), p.State);
            List<string> things = p.B.Hands.TakeThings();
            Check.That("the agent is woken for it, for nobody ordered it", things.Count == 1 && things[0] == "every formation you have left is on a retreat: no new men come until one of them gets another order", string.Join(" / ", things));
            p.B.Say(p.Go(0, "\"do\": \"advance\""));
            p.Frame();
            bool again = p.Comes;
            p.Run(0);
            p.Frame();
            Check.That("it can have its reserve back, and one that it orders itself wakes nobody", again && p.Retreat.Stands && !p.Comes && p.B.Hands.TakeThings().Count == 0, p.State);
        }

        private static void Decided()
        {
            var p = new Part();
            p.Run(0, 1, 2);
            p.Frame(2);
            p.Result();
            p.Frame(5);
            Check.That("the battle is decided: all go on running under the agent's hand", p.Lead.Decided && p.Lead.Leads && !p.Lead.Takes && p.All && p.Retreat.Declared, p.State);
            p.Turn(0);
            p.Switch();
            bool turned = !p.Runs(0);
            p.Frame(2);
            Check.That("whoever turns one of them round: it runs again, and nobody ever comes in", turned && p.All && !p.Ever && p.Retreat.Stands, p.State);
            p.Come(6, 2);
            p.Frame(2);
            Check.That("nobody stays behind either", p.All, p.State);
        }

        /// <summary>The fault itself, with the game's parts alone: a full retreat, the result, another order. And the same with the agent's part there.</summary>
        private static void GameAlone()
        {
            foreach (bool ours in new[] { false, true })
            {
                var p = new Part();
                // the game's own AI has sent everybody running; the agent leads nobody
                p.Lead.Back("silent", false);
                MadeBattle.Set(p.B.Hands, "Leads", false);
                for (int s = 0; s < 3; s++) p.B.Of(s).SetMovementOrder(MovementOrder.MovementOrderRetreat);
                p.Switch();
                bool out_ = !p.Comes;
                if (ours) p.Result(); else { p.Spawn.StopSpawner(BattleSideEnum.Attacker); p.Spawn.StopSpawner(BattleSideEnum.Defender); }
                p.Turn(1);
                p.Switch();
                if (!ours) Check.That("the game by itself brings the reserve in again after the result, with the first other order", out_ && p.Comes, p.State);
                else Check.That("with the agent's part it doesn't, whoever leads the army by then", out_ && !p.Comes, p.State);
                if (!ours) continue;
                p.Spawn.StartSpawner(BattleSideEnum.Defender);
                p.Agent.OnMissionTick(0.6f);
                Check.That("and should anything else switch them on, that is over with the next frame", !p.Comes, p.State);
            }
        }

        private static void NotFull()
        {
            var p = new Part();
            p.Run(0, 1);
            p.Frame(2);
            p.Result();
            Check.That("a result without a full retreat: the army goes back to the game's AI", !p.Lead.Leads && p.Ai && !p.Retreat.Declared, p.State);
            p.Turn(0);
            p.Frame(2);
            Check.That("and nobody comes in there either", !p.Comes && !p.Runs(0), p.State);
        }

        private static void LateComers()
        {
            var p = new Part();
            p.Run(0, 1, 2);
            p.Frame(2);
            p.B.Hands.TakeThings();
            p.Come(5, 4);
            p.Frame(2);
            List<string> things = p.B.Hands.TakeThings();
            Check.That("men who come into an empty formation go with the others, and it stays a full retreat", p.Runs(5) && p.Retreat.Stands && !p.Comes, p.State);
            Check.That("the agent is told of them", things.Count == 1 && things[0].StartsWith("men came into an empty formation: ") && things[0].EndsWith(", 4 so far; your whole army retreats, and they go with it"), string.Join(" / ", things));
        }

        /// <summary>An answer's orders are spread over several frames, and new men can come between two of them.</summary>
        private static void JustCome()
        {
            foreach (bool told in new[] { false, true })
            {
                var p = new Part();
                p.Run(0, 1);
                p.Frame();
                p.Come(5, 3);
                p.Come(6, 2);
                p.Frame();
                bool stood = !p.Runs(5) && !p.Runs(6) && !p.Retreat.Stands;
                if (told) p.B.Hands.AllTold();
                p.Run(2);
                p.Frame();
                if (!told) Check.That("formations that arose while the orders were given, and of which the agent doesn't know, go with the others", stood && p.All && p.Runs(5) && p.Runs(6) && p.Retreat.Stands && !p.Comes, p.State);
                else Check.That("one it had been told of and gave no order stays where it is, and the reserve comes", stood && !p.Runs(5) && !p.Retreat.Stands && p.Comes, p.State);
            }
            // only some are sent off, the others fight on and fall: whoever has just come isn't sent after them
            var q = new Part();
            q.Run(0);
            q.B.Say(q.Go(1, "\"do\": \"advance\""), q.Go(2, "\"do\": \"advance\""));
            q.Frame();
            q.Come(5, 3);
            q.Frame();
            q.Fall(1);
            q.Fall(2);
            q.Frame(3);
            Check.That("fresh men aren't sent off because those who fought have fallen", !q.Runs(5) && q.Runs(0) && !q.Retreat.Stands && q.Comes, q.State);
            // the game's AI had led for a while: of the ones it knew and left out it is the agent's own choice
            q = new Part();
            q.B.Hands.AllTold();
            q.B.Hands.Release();
            q.Run(0, 1);
            q.B.Hands.TakeOver();
            q.Frame(2);
            Check.That("one it knew before and left out goes on as the game's AI had it", !q.Runs(2) && !q.Retreat.Stands && q.Comes, q.State);
        }

        private static void Alone()
        {
            var p = new Part();
            p.Run(0, 1);
            p.B.Hands.Take(BattleAnswers.Read("{\"write\": [{\"name\": \"away\", \"definition\": " + Away("stop") + "}]}"), p.B.Now, p.B.Ground);
            List<string> told = p.B.Say(p.Go(2, "\"do\": \"rules\", \"order\": \"away\""));
            p.Frame(2);
            bool full = p.Retreat.Stands;
            p.Call("GiveBack", p.Lead.Silent(), "no answer for 60 seconds", false);
            p.Frame(12);
            Check.That("the agent falls silent during a full retreat: it goes on without it, also where a written order would have ended it", full && !p.Lead.Leads && p.Retreat.Stands && p.All && !p.Comes, p.State + " " + string.Join(" / ", told));
            p.Result();
            p.Frame(2);
            Check.That("and it is led to its end after the result too", p.Retreat.Declared && p.All && !p.Ever, p.State);
            p = new Part();
            p.Run(0, 1);
            p.Frame(2);
            p.Call("GiveBack", p.Lead.Silent(), null, false);
            Check.That("without a full retreat the army goes back as always", p.Ai, p.State);
        }

        private static string Away(string then) => "{\"does\": \"runs\", \"start\": \"run\", \"steps\": {\"run\": {\"order\": {\"do\": \"retreat\"}, \"rules\": [{\"if\": \"seconds > 4\", \"go_on\": \"halt\"}]}, \"halt\": {\"order\": {\"do\": \"" + then + "\"}, \"rules\": [{\"if\": \"seconds > 900\", \"end\": true}]}}}";

        /// <summary>Our own code has failed three times, and the agent is out: its frame does nothing any more but look after the retreat.</summary>
        private static void Out()
        {
            var p = new Part();
            p.Run(0, 1, 2);
            p.Frame(2);
            for (int i = 0; i < 3; i++) p.Call("GiveBack", p.Lead.Error("a made error"), null, false);
            p.Turn(1);
            p.Come(4, 3);
            p.Frame(2);
            Check.That("the agent is out: who is turned round and who comes late runs all the same, and the reserve stays out", p.Lead.Out && p.Runs(1) && p.Runs(4) && p.All && !p.Comes, p.State);
            p.Agent.OnAgentRemoved(p.B.Of(0).GetUnitsWithoutDetachedOnes().First(), null, AgentState.Routed, default(KillingBlow));
            p.Result();
            p.Frame(2);
            string told = p.Retreat.Told(p.B.Field.Left());
            Check.That("it is counted and told to its end", p.All && !p.Ever && told != null && told.Contains("declared lost") && told.Contains(" 1 of them got off the field"), told);
        }

        private static void Key()
        {
            // in a storm the agent serves in nobody gives up, until my key; that counts also when it is out for good and its own frame does nothing any more
            var s = new Part(storms: true);
            MadeBattle.Set(s.Agent, "_about", new BattleAbout { Kind = BattleKinds.Storm, Side = "attacker", Siege = true });
            FieldInfo current = typeof(BattleAgent).GetField("_current", Any); object was = current.GetValue(null);
            Func<Team, bool> wasServed = BattleStormPlan.Served; Action wasWished = BattleStormPlan.Wished; Func<int> wasCome = BattleNextMen.StillToCome; Action<bool, int> wasWaits = BattleNextMen.Waits;
            Team own = s.B.Field.Own;
            Attacks();
            bool Serves() => BattleStormPlan.Served(own);
            // in the made-up battle I attack
            void Attacks() { MadeBattle.Set(own, "Side", BattleSideEnum.Attacker); MadeBattle.Set(s.B.Mission.PlayerTeam, "Side", BattleSideEnum.Defender); }
            try
            {
                BattleAgent.Serves(s.Agent);
                bool before = Serves();
                for (int i = 0; i < 3; i++) s.Call("GiveBack", s.Lead.Error("a made error"), null, false);
                bool still = s.Lead.Out && Serves();
                s.Call("OutOfBattle");
                Check.That("in a storm nobody gives up while the agent serves, also when it is out by errors", before && still, own.Side + " " + before + " " + still);
                Check.That("and after my key the game's plan may", !Serves());
                s = new Part(storms: true);
                MadeBattle.Set(s.Agent, "_about", new BattleAbout { Kind = BattleKinds.Camp, Side = "attacker" });
                own = s.B.Field.Own; Attacks();
                BattleAgent.Serves(s.Agent);
                Check.That("an attack on my siege camp is held like a storm", Serves());
                MadeBattle.Set(s.Agent, "_about", new BattleAbout { Kind = BattleKinds.Field, Side = "defender" });
                Check.That("and so is a battle in which its army defends", Serves());
                own = s.B.Mission.PlayerTeam;
                Check.That("but never my own side", !Serves());
                MadeBattle.Set(s.B.Mission.PlayerTeam, "Side", BattleSideEnum.Attacker); own = s.B.Field.Own; MadeBattle.Set(own, "Side", BattleSideEnum.Defender);
                Check.That("nor, once the sides were switched, the army that was mine before", !Serves());
            }
            finally { current.SetValue(null, was); BattleStormPlan.Served = wasServed; BattleStormPlan.Wished = wasWished; BattleNextMen.StillToCome = wasCome; BattleNextMen.Waits = wasWaits; }
            var p = new Part();
            p.Run(0, 1, 2);
            p.Frame(2);
            p.Call("GiveBack", p.Lead.MyKey(), null, true);
            Check.That("my key hands it back out of a full retreat", p.Ai && !p.Retreat.Stands && p.Lead.Out, p.State);
            p.Turn(0);
            p.Frame(2);
            Check.That("and then the reserve may come again, for nothing is decided", !p.Runs(0) && p.Comes, p.State);
            p = new Part();
            p.Run(0, 1, 2);
            p.Frame(2);
            p.Result();
            p.Frame(2);
            p.Call("GiveBack", p.Lead.MyKey(), null, true);
            p.Turn(0);
            p.Frame(2);
            Check.That("after the result too, but then nobody comes in, and nothing is told of a retreat led to its end", p.Ai && !p.Runs(0) && !p.Comes && p.Retreat.Told(0) == null, p.State);
        }

        private static void Counted()
        {
            var p = new Part();
            List<Agent> men = p.B.Of(0).GetUnitsWithoutDetachedOnes().ToList();
            p.Agent.OnAgentRemoved(men[7], null, AgentState.Killed, default(KillingBlow));
            p.Run(0, 1, 2);
            p.Frame(2);
            foreach (Agent a in men.Take(3)) p.Agent.OnAgentRemoved(a, null, AgentState.Routed, default(KillingBlow));
            p.Agent.OnAgentRemoved(men[4], null, AgentState.Unconscious, default(KillingBlow));
            p.Agent.OnAgentRemoved(p.B.Mission.PlayerTeam.GetFormation(FormationClass.Infantry).GetUnitsWithoutDetachedOnes().First(), null, AgentState.Killed, default(KillingBlow));
            Check.That("counted are its own men from the full retreat on: who got off, and who fell", p.Retreat.Off == 3 && p.Retreat.Fell == 1, p.Retreat.Off + " off, " + p.Retreat.Fell + " fell");
            p.Result();
            string told = p.Retreat.Told(p.B.Field.Left());
            Check.That("the look back is told of it", told != null && told.Contains("The battle was declared lost at ") && told.Contains(" 3 of them got off the field, 1 fell on the way and ") && told.EndsWith(" 500 never came in."), told);
        }

        /// <summary>My lieutenant's men may be sent off the field anywhere, and that is never a full retreat.</summary>
        private static void Mine()
        {
            var b = new MadeBattle();
            List<string> told = b.Say(Enumerable.Range(0, 8).Select(s => "{\"formation\": \"" + b.Name(s) + "\", \"do\": \"retreat\"}").ToArray());
            b.Hands.LookAtRetreat();
            Check.That("my lieutenant's orders are as they were", Enumerable.Range(0, 8).All(s => b.Of(s).GetReadonlyMovementOrderReference().OrderEnum == Order.Retreat) && !b.Hands.Retreat.Stands, string.Join(" / ", told.Take(3)));
        }
    }
}
