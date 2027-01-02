using System;
using System.Reflection;
using HarmonyLib;
using TaleWorlds.MountAndBlade;

namespace BannerlordAgents.Battle
{
    /// <summary>
    /// In every battle the agent serves in, it waits for men of its side who are still to come (battle-retreat.next-men-go-on). The game looks about once a second whether the enemy has anybody on the field
    /// who doesn't run; when it has found nobody for some seconds it counts the whole side as retreating, for good. While men are still to come that count is begun anew at each look, until
    /// for Longest seconds nobody of theirs has come or left: new men find room only as those who run get off the field. Then the battle ends as the game has it.
    /// </summary>
    internal static class BattleNextMen
    {
        private const string Owner = "BannerlordAgents.battle.next.men";
        private const BindingFlags All = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        internal const float Longest = 60f;

        private static bool _tried;
        /// <summary>null while it wasn't tried, "" when the game's look is as I know it, else why not.</summary>
        internal static string Fault { get; private set; }
        private static FieldInfo _last;

        /// <summary>Asked at each look: the men of its side still to come in a battle the agent serves in; 0 or less when there are none, or when it serves in none.</summary>
        internal static Func<int> StillToCome;
        /// <summary>The battle waits for them (true), or has waited long enough (false); each once until somebody stands again. With it the men still to come.</summary>
        internal static Action<bool, int> Waits;

        internal static bool Install()
        {
            if (_tried) return Fault == "";
            _tried = true;
            try
            {
                Type end = typeof(BattleEndLogic);
                _last = end.GetField("_enemySideNotYetRetreatingTime", All) ?? throw new MissingFieldException("when somebody last stood");
                if (_last.FieldType != typeof(MissionTime)) throw new MissingFieldException("when somebody last stood, as a time");
                MethodInfo look = end.GetMethod("CheckIsEnemySideRetreatingOrOneSideDepleted", All) ?? throw new MissingMethodException("its look");
                new Harmony(Owner).Patch(look, postfix: new HarmonyMethod(typeof(BattleNextMen).GetMethod(nameof(After), BindingFlags.Static | BindingFlags.NonPublic)));
                Fault = "";
            }
            catch (Exception e)
            {
                Fault = e.Message;
                Diag.Error("the battle agent: the game ends a battle in another way than I know, so a battle may end while men of the enemy are still to come", e, true);
            }
            Diag.Event("battle", "how the game ends a battle", new { found = Fault == "", fault = Fault });
            return Fault == "";
        }

        /// <summary>A new battle, or somebody stands: nobody is waited for.</summary>
        internal static void Begin() { _empty = _moved = float.NaN; _told = false; }

        /// <summary>Since when nobody stands, when one of theirs last came or left (battle time), how many there were then, and whether that it waits was told.</summary>
        private static float _empty = float.NaN, _moved = float.NaN;
        private static long _men;
        private static bool _told;

        private static void After(BattleEndLogic __instance)
        {
            try
            {
                if (__instance.Mission.MissionEnded) return;   // decided: the game looks on, but no longer at the enemy when I am beaten
                int come = StillToCome?.Invoke() ?? 0;
                var last = (MissionTime)_last.GetValue(__instance);
                // before the fight the game hasn't looked yet; and when its look has just set the time, somebody stands
                if (come <= 0 || last.NumberOfTicks == 0 || last.ElapsedSeconds < 0.01f) { Begin(); return; }
                float now = __instance.Mission.CurrentTime;
                long men = come * 100000L + (__instance.Mission.PlayerEnemyTeam?.ActiveAgents.Count ?? 0);
                if (float.IsNaN(_empty)) { _empty = now; _men = -1; }
                if (men != _men) { _men = men; _moved = now; }
                bool waits = now - _moved < Longest;
                if (waits) _last.SetValue(__instance, MissionTime.Now);
                // said only when it lasts: when my side is beaten the game doesn't look at the other any more
                if (waits == _told || waits && now - _empty < 2f) return;
                _told = waits;
                Waits?.Invoke(waits, come);
            }
            catch (Exception e) { Diag.Swallowed("the battle agent: waiting for the enemy's men still to come", e); }
        }
    }
}
