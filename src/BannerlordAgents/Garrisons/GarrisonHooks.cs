using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.CampaignBehaviors;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Settlements;

namespace BannerlordAgents.Garrisons
{
    /// <summary>
    /// The garrison keeper's hooks (module 0.32.0), attached only when a lieutenant is in the agents' settings (GameHooks.InstallGarrisons), each acting only
    /// while the keeper runs (my lieutenant live) and only at my realm's holdings with a plan:
    /// - Improved Garrisons' settings lookup (GarrisonBehavior.GetTownSettings), a postfix after any other mod's: a vassal's holding with a plan gets our
    ///   settings object (TFAOMFixes' ComputerGarrisons postfix touches only the shared object, so the two never meet);
    /// - the game's garrison exchange (GarrisonTroopsCampaignBehavior): its take (TakeTroopsFromGarrison) stands aside where a plan sets "draw" (our DrawRule
    ///   takes instead), and its leave (LeaveTroopsToGarrison) where a plan sets lords_leave off;
    /// - TFAOMFixes' garrison draw (GarrisonDraw.Draw, my clan's lords from my clan's garrisons) stands aside where a plan sets "draw".
    /// - Improved Garrisons' patrol order (OrderPatrol.ExecuteOrder), a prefix acting only on the orders GuardHideouts sent at a bandit hideout (module 0.33.0).
    /// </summary>
    internal static class GarrisonHooks
    {
        internal static bool SettingsInstalled, TakeInstalled, LeaveInstalled, FixesInstalled, HideoutsInstalled;

        internal static void SettingsPostfix(Town __0, ref object __result)
        {
            try { GarrisonKeeper.SettingsPostfix(__0, ref __result); }
            catch (Exception e) { Diag.Swallowed("the garrison settings postfix", e); }
        }

        internal static bool TakePrefix(MobileParty __0, Settlement __1)
        {
            try { return !GarrisonKeeper.DrawOwns(__1); }
            catch (Exception e) { Diag.Swallowed("the garrison take prefix", e); return true; }
        }

        internal static bool LeavePrefix(MobileParty __0, Settlement __1)
        {
            try { return GarrisonKeeper.LeaveAllowed(__1); }
            catch (Exception e) { Diag.Swallowed("the garrison leave prefix", e); return true; }
        }

        internal static bool FixesDrawPrefix(MobileParty __0, Settlement __1, ref int __result)
        {
            try
            {
                if (!GarrisonKeeper.DrawOwns(__1)) return true;
                __result = 0;
                return false;
            }
            catch (Exception e) { Diag.Swallowed("the fixes mod's draw prefix", e); return true; }
        }

        /// <summary>Attaches what it finds; the words say what attached.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static string Install(HarmonyLib.Harmony h)
        {
            var said = new List<string>();
            const BindingFlags any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            MethodInfo settings = IgLink.GetTownSettingsMethod;
            if (settings == null) said.Add("the garrison mod's settings: not found (" + IgLink.Why + "), so vassals' holdings keep the shared settings");
            else
            {
                h.Patch(settings, postfix: new HarmonyLib.HarmonyMethod(typeof(GarrisonHooks).GetMethod(nameof(SettingsPostfix), any)) { priority = HarmonyLib.Priority.Last });
                SettingsInstalled = true;
                said.Add("the garrison mod's settings attached");
            }
            Type exchange = typeof(GarrisonTroopsCampaignBehavior);
            MethodInfo take = exchange.GetMethod("TakeTroopsFromGarrison", any, null, new[] { typeof(MobileParty), typeof(Settlement), typeof(int), typeof(bool) }, null);
            MethodInfo leave = exchange.GetMethod("LeaveTroopsToGarrison", any, null, new[] { typeof(MobileParty), typeof(Settlement), typeof(int), typeof(bool) }, null);
            if (take != null) { h.Patch(take, prefix: new HarmonyLib.HarmonyMethod(typeof(GarrisonHooks).GetMethod(nameof(TakePrefix), any))); TakeInstalled = true; }
            if (leave != null) { h.Patch(leave, prefix: new HarmonyLib.HarmonyMethod(typeof(GarrisonHooks).GetMethod(nameof(LeavePrefix), any))); LeaveInstalled = true; }
            said.Add("the game's garrison take " + (TakeInstalled ? "attached" : "not found") + ", its leave " + (LeaveInstalled ? "attached" : "not found"));
            Type fixes = HarmonyLib.AccessTools.TypeByName("TFAOMFixes.GarrisonDraw");
            MethodInfo draw = fixes?.GetMethod("Draw", any, null, new[] { typeof(MobileParty), typeof(Settlement), typeof(bool) }, null);
            if (fixes == null) said.Add("TFAOMFixes' garrison draw: not loaded");
            else if (draw == null) said.Add("TFAOMFixes' garrison draw: its Draw was not found, so it may take troops beside the plan's rule");
            else
            {
                h.Patch(draw, prefix: new HarmonyLib.HarmonyMethod(typeof(GarrisonHooks).GetMethod(nameof(FixesDrawPrefix), any)));
                FixesInstalled = true;
                said.Add("TFAOMFixes' garrison draw attached");
            }
            // module 0.33.0: the garrison mod's patrol order, for its hideout mode (GuardHideouts)
            MethodInfo patrol = GuardHideouts.ExecuteOrder;
            if (patrol == null) said.Add("the garrison mod's patrol order: not found (" + GuardHideouts.Why + "), so guard parties do not clear bandit hideouts");
            else
            {
                h.Patch(patrol, prefix: new HarmonyLib.HarmonyMethod(typeof(GuardHideouts).GetMethod(nameof(GuardHideouts.ExecutePrefix), any)));
                HideoutsInstalled = true;
                said.Add("the garrison mod's patrol order attached (guard parties clear bandit hideouts where a plan says so)");
            }
            return string.Join("; ", said);
        }
    }
}
