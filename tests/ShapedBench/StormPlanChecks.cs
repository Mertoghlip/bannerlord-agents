using System;
using System.Reflection;
using BannerlordAgents.Battle;
using HarmonyLib;
using TaleWorlds.MountAndBlade;

namespace ShapedBench
{
    /// <summary>A battle is given up by nobody (contract battle-retreat, section 6): BattleStormPlan on the game's own siege plan, made up without an army. What its formations then do isn't in it.</summary>
    internal static class StormPlanChecks
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        internal static void All()
        {
            bool there = BattleStormPlan.Install();
            Check.That("the game's own siege plan is as I know it", there && BattleStormPlan.Fault == "", BattleStormPlan.Fault);
            Check.That("its look is watched, once", Harmony.GetPatchInfo(typeof(TacticBreachWalls).GetMethod("CheckAndChangeState", Any))?.Prefixes.Count == 1 && BattleStormPlan.Install());
            FieldInfo numbers = typeof(TacticBreachWalls).GetField("_indicators", Any), start = numbers.FieldType.GetField("StartingPowerRatio", Any), state = typeof(TacticBreachWalls).GetField("_tacticState", Any);
            var plan = SavedChecks.Bare<TacticBreachWalls>();
            var team = SavedChecks.Bare<Team>();
            SavedChecks.Set(plan, "Team", team);
            object n = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(numbers.FieldType);
            float Start() => (float)start.GetValue(n);
            void Look() => typeof(BattleStormPlan).GetMethod("Before", Any).Invoke(null, new object[] { plan });
            void State(string s) => state.SetValue(plan, Enum.Parse(state.FieldType, s));
            bool serves = true; int wished = 0; Team asked = null;
            Func<Team, bool> was = BattleStormPlan.Served; Action wasWished = BattleStormPlan.Wished;
            BattleStormPlan.Served = t => { asked = t; return serves; };
            BattleStormPlan.Wished = () => wished++;
            try
            {
                State("TotalAttack");
                Look();
                Check.That("without its numbers nothing is touched, and it is asked for the plan's own side", ReferenceEquals(asked, team) && state.GetValue(plan).ToString() == "TotalAttack" && wished == 0);
                numbers.SetValue(plan, n); start.SetValue(n, 0.8f);
                Look();
                Check.That("its strength at the beginning is set to nothing, and its state stays", Start() == 0f && state.GetValue(plan).ToString() == "TotalAttack" && wished == 0);
                float none = 0.1f / Start(), nobody = 0f / Start();
                Check.That("so no share of it is missed, whatever is left", !(none < 1f) && !(nobody < 1f));
                Look();
                State("Retreating"); Look();
                Check.That("a retreat it had begun ends, and that is said", state.GetValue(plan).ToString() == "Unset" && wished == 1);
                State("Retreating"); Look();
                Check.That("  once", state.GetValue(plan).ToString() == "Unset" && wished == 1);
                serves = false; State("TotalAttack"); Look();
                Check.That("when the agent no longer serves it gets its number back", Start() == 0.8f);
                State("Retreating"); Look();
                Check.That("and may give up as the game has it", Start() == 0.8f && state.GetValue(plan).ToString() == "Retreating");
                serves = true; Look(); BattleStormPlan.Served = null; Look();
                Check.That("nobody to ask: as the game has it", Start() == 0.8f);
                BattleStormPlan.Served = t => throw new InvalidOperationException("made up");
                State("TotalAttack"); Look();
                Check.That("an error of ours is kept from the game", Start() == 0.8f);
            }
            finally { BattleStormPlan.Served = was; BattleStormPlan.Wished = wasWished; }
        }

        /// <summary>BattleOpenPlan on the game's own plan for leading an army off in the open.</summary>
        internal static void InTheOpen()
        {
            bool there = BattleOpenPlan.Install();
            Check.That("the game's plan for a retreat in the open is as I know it", there && BattleOpenPlan.Fault == "", BattleOpenPlan.Fault);
            Check.That("its answer is watched, once", Harmony.GetPatchInfo(typeof(TacticCoordinatedRetreat).GetMethod("GetTacticWeight", Any))?.Postfixes.Count == 1 && BattleOpenPlan.Install());
            var plan = SavedChecks.Bare<TacticCoordinatedRetreat>();
            var team = SavedChecks.Bare<Team>();
            SavedChecks.Set(plan, "Team", team);
            Func<Team, bool> was = BattleOpenPlan.Served;
            float Suits(float byTheGame) { var with = new object[] { plan, byTheGame }; typeof(BattleOpenPlan).GetMethod("After", Any).Invoke(null, with); return (float)with[1]; }
            try
            {
                Team asked = null;
                BattleOpenPlan.Served = t => { asked = t; return true; };
                Check.That("while the agent serves it suits less than nothing, and it is asked for the plan's own side", Suits(2.4f) < 0f && ReferenceEquals(asked, team));
                BattleOpenPlan.Served = t => false;
                Check.That("else as well as the game has it", Suits(2.4f) == 2.4f);
                BattleOpenPlan.Served = null;
                Check.That("nobody to ask: the same", Suits(2.4f) == 2.4f);
                BattleOpenPlan.Served = t => throw new InvalidOperationException("made up");
                Check.That("an error of ours is kept from the game", Suits(2.4f) == 2.4f);
            }
            finally { BattleOpenPlan.Served = was; }
        }

        /// <summary>BattleNextMen on the game's own look whether the battle is over: the look itself isn't made, only what it leaves behind, the time at which somebody last stood.</summary>
        internal static void TheEnd()
        {
            MadeBattle.Ready();
            Func<int> was = BattleNextMen.StillToCome; Action<bool, int> wasWaits = BattleNextMen.Waits;
            try
            {
                bool there = BattleNextMen.Install();
                Check.That("the game's look at the end is as I know it", there && BattleNextMen.Fault == "", BattleNextMen.Fault);
                Check.That("it is watched, once", Harmony.GetPatchInfo(typeof(BattleEndLogic).GetMethod("CheckIsEnemySideRetreatingOrOneSideDepleted", Any))?.Postfixes.Count == 1 && BattleNextMen.Install());
                var b = new MadeBattle(true);
                var time = new MissionTimeTracker();
                SavedChecks.Set(b.Mission, "MissionTimeTracker", time);
                var end = SavedChecks.Bare<BattleEndLogic>();
                typeof(MissionBehavior).GetProperty("Mission").SetValue(end, b.Mission);
                FieldInfo last = typeof(BattleEndLogic).GetField("_enemySideNotYetRetreatingTime", Any);
                float Since() => ((MissionTime)last.GetValue(end)).ElapsedSeconds;
                int come = 300; var said = new System.Collections.Generic.List<string>();
                BattleNextMen.StillToCome = () => come;
                BattleNextMen.Waits = (w, n) => said.Add(w + " " + n);
                // a second goes by, the game looks, and finds somebody or not
                void Look(bool stands, int times = 1)
                {
                    for (int i = 0; i < times; i++)
                    {
                        time.Tick(1); MadeBattle.Set(b.Mission, "_cachedMissionTime", b.Mission.CurrentTime + 1);
                        if (stands) last.SetValue(end, MissionTime.Now);
                        typeof(BattleNextMen).GetMethod("After", Any).Invoke(null, new object[] { end });
                    }
                }
                BattleNextMen.Begin();
                Look(false, 5);
                Check.That("before the game has ever looked nothing is touched", ((MissionTime)last.GetValue(end)).NumberOfTicks == 0 && said.Count == 0);
                Look(true, 3);
                Look(false, 30);
                Check.That("nobody stands and men are still to come: the count begins anew at each look, and that is said once", Since() < 0.01f && said.Count == 1 && said[0] == "True 300", Since() + " " + string.Join(", ", said));
                Look(false, 40);
                Check.That("but not for ever", Since() > 5f && said.Count == 2 && said[1] == "False 300", Since() + " " + string.Join(", ", said));
                said.Clear(); Look(true); Look(false, 20);
                Check.That("somebody stood again: it waits anew", Since() < 0.01f && said.Count == 1, Since() + " " + string.Join(", ", said));
                said.Clear(); Look(true); Look(false, 50); come = 299; Look(false, 50);
                Check.That("as long as one of them comes or leaves, the minute begins anew", Since() < 0.01f && said.Count == 1 && said[0] == "True 300", Since() + " " + string.Join(", ", said));
                Look(false, 20);
                Check.That("  and then it ends too", Since() > 5f && said.Count == 2, Since() + " " + string.Join(", ", said));
                come = 300; said.Clear(); Look(true); come = 0; Look(false, 6);
                Check.That("nobody is still to come, or the agent serves in no storm: the game counts as ever", Since() > 5.5f && said.Count == 0, Since() + " " + string.Join(", ", said));
                come = 300; Look(true); Look(false);
                Check.That("a single look without anybody isn't worth a word", said.Count == 0, string.Join(", ", said));
                Look(true); MadeBattle.Set(b.Mission, "_missionEnded", true); Look(false, 30);
                Check.That("once the battle is decided nothing is touched or said", Since() > 29f && said.Count == 0, Since() + " " + string.Join(", ", said));
                MadeBattle.Set(b.Mission, "_missionEnded", false);
                BattleNextMen.StillToCome = () => throw new InvalidOperationException("made up");
                Look(true); Look(false, 3);
                Check.That("an error of ours is kept from the game", Since() > 2.5f);
            }
            finally { BattleNextMen.StillToCome = was; BattleNextMen.Waits = wasWaits; BattleNextMen.Begin(); MadeBattle.Over(); }
        }
    }
}
