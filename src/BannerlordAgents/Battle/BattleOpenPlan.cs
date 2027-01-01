using System;
using System.Reflection;
using HarmonyLib;
using TaleWorlds.MountAndBlade;

namespace BannerlordAgents.Battle
{
    /// <summary>
    /// In a battle the agent serves in, the game's own AI doesn't lead its army off the field (battle-retreat.nobody-leads-off). In the open it has one plan for that (TacticCoordinatedRetreat):
    /// the army draws back to the field's edge and runs. Every few seconds the game asks each of its plans how well it suits and takes the best; this one answers less than nothing here, so
    /// any other goes before it. The plan for a storm is held by BattleStormPlan; the one for a garrison never leads it off.
    /// </summary>
    internal static class BattleOpenPlan
    {
        private const string Owner = "BannerlordAgents.battle.open";
        internal const float Never = -1f;
        private static bool _tried;
        /// <summary>null while it wasn't tried, "" when the game's plan is as I know it, else why not.</summary>
        internal static string Fault { get; private set; }

        /// <summary>Asked for the plan's side each time: does the agent serve in this battle, so that nobody leads its army off?</summary>
        internal static Func<Team, bool> Served;

        internal static bool Install()
        {
            if (_tried) return Fault == "";
            _tried = true;
            try
            {
                MethodInfo suits = typeof(TacticCoordinatedRetreat).GetMethod("GetTacticWeight", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                    ?? throw new MissingMethodException("how well it suits");
                new Harmony(Owner).Patch(suits, postfix: new HarmonyMethod(typeof(BattleOpenPlan).GetMethod(nameof(After), BindingFlags.Static | BindingFlags.NonPublic)));
                Fault = "";
            }
            catch (Exception e)
            {
                Fault = e.Message;
                Diag.Error("the battle agent: the game's own plan for a retreat is another than I know, so it may still lead an army off", e, true);
            }
            Diag.Event("battle", "the game's own plan for a retreat", new { found = Fault == "", fault = Fault });
            return Fault == "";
        }

        private static void After(TacticCoordinatedRetreat __instance, ref float __result)
        {
            try { if (Served?.Invoke(__instance.Team) == true) __result = Never; }
            catch (Exception e) { Diag.Swallowed("the battle agent: keeping the game's AI from leading an army off", e); }
        }
    }
}
