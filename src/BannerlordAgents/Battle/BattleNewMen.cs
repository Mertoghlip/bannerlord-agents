using System;
using System.Reflection;

namespace BannerlordAgents.Battle
{
    /// <summary>
    /// How new men come into this battle (contract battle-new-men): behind their formation, as a mod of mine brings them, or the game's old way. Asked once as a battle opens, so that both
    /// commanders are told what is true in it. No game types, and nothing here throws.
    /// </summary>
    internal static class BattleNewMen
    {
        internal const string Behind = "behind";

        /// <summary>"behind", or null for the old way. storm: a castle or town is stormed.</summary>
        internal static string Way(bool storm)
        {
            try { return Way(Type.GetType("TFAOMFixes.NewMen, TFAOMFixes") ?? Loaded(), storm); }
            catch (Exception) { return null; }
        }

        /// <summary>By the assembly that is loaded, whatever its file is called.</summary>
        private static Type Loaded()
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies()) if (!a.IsDynamic && a.GetType("TFAOMFixes.NewMen") is Type t) return t;
            return null;
        }

        /// <summary>The same from a type that has the word: its public static property BehindFormations. In a storm its public static field StormDefenders counts too, when it has one.</summary>
        internal static string Way(Type newMen, bool storm = false)
        {
            try
            {
                const BindingFlags its = BindingFlags.Public | BindingFlags.Static;
                return newMen?.GetProperty("BehindFormations", its)?.GetValue(null) as bool? == true && !(storm && newMen.GetField("StormDefenders", its)?.GetValue(null) as bool? == false) ? Behind : null;
            }
            catch (Exception) { return null; }
        }
    }
}
