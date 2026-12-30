using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using BannerlordAgents;
using BannerlordAgents.Battle;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;
using Part = ShapedBench.RetreatChecks.Part;

namespace ShapedBench
{
    /// <summary>What a battle notes for its report as I leave the field (contract battle-report): who fell, who led to its end, whether the commander answered, and whether its army was on a retreat.</summary>
    internal static class ReportFieldChecks
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        internal static void All()
        {
            MadeBattle.Ready();
            try { Led(); Counted(); Out(); Left(); Told(); }
            finally { BattleReportMap.Reset(); MadeBattle.Over(); }
        }

        /// <summary>The battle with its commander, for whose realm a report is made. The game's AI leads until it answers.</summary>
        private static BattleReport Report(Part p)
        {
            var go = new BattleReportMap.Go { Report = new BattleReport { Battle = "b" } };
            MadeBattle.Set(p.Agent, "_go", go);
            MadeBattle.Set(p.Agent, "_aiFrom", 0d);
            return go.Report;
        }
        private static BattleReportMap.Go Go(Part p) => (BattleReportMap.Go)typeof(BattleAgent).GetField("_go", Any).GetValue(p.Agent);
        private static void Answers(Part p, string answer = "{\"orders\": []}") => p.Call("Heard", new BattleReply { Ok = true, Answer = BattleAnswers.Read(answer) });
        /// <summary>An order of its was carried out, so it leads.</summary>
        private static void Leads(Part p) { p.Lead.Back("before", false); MadeBattle.Set(p.Agent, "_trial", FormatterServices.GetUninitializedObject(typeof(BattleTrial))); p.Call("Carried"); MadeBattle.Set(p.Agent, "_trial", null); }
        private static double Now(Part p) => p.B.Mission.CurrentTime;

        private static void Led()
        {
            var p = new Part();
            BattleReport r = Report(p);
            Answers(p, "{\"orders\": [{\"formation\": \"nobody\", \"do\": \"dance\"}]}");
            p.Call("Heard", new BattleReply { Ok = false, Why = "no answer" });
            p.Call("Tell");
            Check.That("an answer nobody could read is none: it never answered", !r.Answered && r.AiFrom == null);
            Answers(p, "{\"orders\": [{\"formation\": \"infantry\", \"do\": \"charge\"}]}");
            p.Call("Tell");
            Check.That("it answered and led nobody: the game's AI led from the start", r.Answered && r.AiFrom == 0, r.AiFrom);
            Leads(p);
            p.Call("Tell");
            Check.That("it leads to the end", r.Answered && r.AiFrom == null, r.AiFrom);
            p.Frame(3);
            double t = Now(p);
            p.Call("GiveBack", p.Lead.Silent(), null, false);
            p.Frame(3);
            p.Call("GiveBack", p.Lead.RoomGone(), null, false);
            p.Call("Tell");
            Check.That("handed back, the game's AI leads from then on, and a second word of it changes nothing", r.AiFrom == t && Now(p) > t, r.AiFrom + " of " + t);
            Leads(p);
            p.Result();
            p.Call("Tell");
            Check.That("it led again when the battle was decided", r.AiFrom == null, r.AiFrom);
        }

        private static void Counted()
        {
            var p = new Part();
            BattleReport r = Report(p);
            List<Agent> own = p.B.Of(0).GetUnitsWithoutDetachedOnes().ToList(), mine = p.B.Mission.PlayerTeam.GetFormation(FormationClass.Infantry).GetUnitsWithoutDetachedOnes().ToList();
            // one runs on an order, with heart left; the others have none any more
            var heart = (CommonAIComponent)FormatterServices.GetUninitializedObject(typeof(CommonAIComponent));
            GC.SuppressFinalize(heart);
            MadeBattle.Set(heart, "_morale", 40f);
            MadeBattle.Set(own[0], "CommonAIComponent", heart);
            void Gone(Agent a, AgentState s) => p.Agent.OnAgentRemoved(a, null, s, default(KillingBlow));
            Gone(own[0], AgentState.Routed); Gone(own[1], AgentState.Routed); Gone(own[2], AgentState.Killed); Gone(mine[0], AgentState.Unconscious); Gone(mine[1], AgentState.Routed);
            // three errors of ours, and it is out for the rest of the battle: both sides still fall
            for (int i = 0; i < 3; i++) p.Call("GiveBack", p.Lead.Error("made"), null, false);
            Gone(own[3], AgentState.Unconscious); Gone(own[4], AgentState.Routed); Gone(mine[2], AgentState.Killed);
            p.Call("Tell");
            Check.That("who fell, who ran off with no heart left, who never came in and how many of mine fell, also once the commander is out", p.Lead.Out && r.Fallen == 2 && r.RanOff == 2 && r.TheirFallen == 2 && r.NeverCame == 500, r.Fallen + ", " + r.RanOff + ", " + r.TheirFallen + ", " + r.NeverCame);
            p = new Part();
            MadeBattle.Set(p.Agent, "_field", null);
            r = Report(p);
            p.Call("Tell");
            Check.That("numbers nobody has counted aren't known", r.Fallen == -1 && r.RanOff == -1 && r.TheirFallen == -1 && r.NeverCame == -1);
        }

        private static void Out()
        {
            var p = new Part();
            BattleReport r = Report(p);
            MadeBattle.Set(p.Agent, "_field", null);
            p.Lead.Back("a limit", true);
            foreach (Agent a in p.B.Of(1).GetUnitsWithoutDetachedOnes().Take(3).ToList()) p.Agent.OnAgentRemoved(a, null, AgentState.Killed, default(KillingBlow));
            p.Call("Tell");
            Check.That("one that was out before it saw the field: its fallen are counted all the same", r.Fallen == 3 && !r.Answered, r.Fallen);
        }

        private static void Left()
        {
            var p = new Part();
            BattleReport r = Report(p);
            p.Call("Tell");
            Check.That("I left before it was decided", r.LeftByPlayer);
            p.Agent.OnMissionResultReady(new MissionResult(BattleState.AttackerVictory, true, false, false));
            p.Call("Tell");
            Check.That("and not once it was", !r.LeftByPlayer && r.EndedUtc != null);
        }

        /// <summary>Whether its whole army was on a retreat by its orders when my victory was declared.</summary>
        private static void Told()
        {
            foreach (bool full in new[] { true, false })
                foreach (bool won in new[] { true, false })
                {
                    var p = new Part();
                    BattleReport r = Report(p);
                    Answers(p);
                    Leads(p);
                    if (full) p.Run(0, 1, 2); else p.Run(0, 1);
                    p.Frame(2);
                    if (full && won) p.Call("GiveBack", p.Lead.Silent(), null, false);   // it falls silent, and its army runs on by itself
                    var result = new MissionResult(won ? BattleState.AttackerVictory : BattleState.DefenderVictory, won, !won, false);
                    MadeBattle.Set(p.B.Mission, "MissionResult", result);
                    p.Agent.OnMissionResultReady(result);
                    p.Call("Tell");
                    Check.That((full ? "its whole army" : "a part of its army") + " on a retreat, and " + (won ? "I won" : "it won"), Go(p).Retreated == (full && won) && r.AiFrom == null, Go(p).Retreated + ", the AI from " + r.AiFrom);
                }
        }
    }
}
