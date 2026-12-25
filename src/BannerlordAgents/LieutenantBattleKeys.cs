using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using TaleWorlds.GauntletUI.BaseTypes;
using TaleWorlds.InputSystem;

namespace BannerlordAgents
{
    /// <summary>
    /// What I type to my lieutenant in a battle goes to its box alone. The game itself gives a key only to the layer that has the keyboard, but some of my mods ask for keys past that,
    /// in every frame of a battle: RTS Camera for H, J and K (volleys), L (its menu), E (to lead another soldier) and the semicolon, TAOM for V (my career's ability) and L (mixed
    /// formations). So while the box is open the engine's own look at a key answers "no" to everybody but the box's line of text; only Esc and Enter are left as they are. Put on when the
    /// first battle in which I can talk to my lieutenant opens, never before: with the talk switched off nothing of the game's keys is touched.
    /// </summary>
    internal static class LieutenantBattleKeys
    {
        private const string Owner = "BannerlordAgents.lieutenant.battle.keys";
        private static bool _tried;

        /// <summary>The box's keys are kept from the others: null while it wasn't tried, "" when it is so, else why not.</summary>
        internal static string Fault { get; private set; }
        /// <summary>
        /// Whether the keyboard is the box's now. Asked anew at every look, and "no" as soon as the box is shut, has lost the keyboard, or its frames stop coming (LieutenantBattleBox.HasKeys):
        /// nothing in here remembers that it was open, so no key can stay taken from me. For the checks another answer can stand here.
        /// </summary>
        internal static Func<bool> Shut = () => LieutenantBattleBox.HasKeys;
        /// <summary>The line of text reads its keys at this moment.</summary>
        private static bool _typing;

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Install(Type manager = null)
        {
            if (_tried) return;
            _tried = true;
            try
            {
                // the engine's reader stands behind an interface, so it is never folded into the callers, as the small ones in front of it can be
                manager = manager ?? Input.InputManager.GetType();
                var h = new Harmony(Owner);
                var quiet = new HarmonyMethod(typeof(LieutenantBattleKeys).GetMethod(nameof(QuietPrefix), BindingFlags.Static | BindingFlags.NonPublic));
                InterfaceMapping map = manager.GetInterfaceMap(typeof(IInputManager));
                string[] looks = { nameof(IInputManager.IsKeyPressed), nameof(IInputManager.IsKeyDown), nameof(IInputManager.IsKeyDownImmediate), nameof(IInputManager.IsKeyReleased) };
                int put = 0;
                for (int i = 0; i < map.InterfaceMethods.Length; i++)
                    if (looks.Contains(map.InterfaceMethods[i].Name)) { h.Patch(map.TargetMethods[i], prefix: quiet); put++; }
                MethodInfo typed = typeof(EditableTextWidget).GetMethod(nameof(EditableTextWidget.HandleInput), new[] { typeof(IReadOnlyList<int>) });
                h.Patch(typed, prefix: new HarmonyMethod(typeof(LieutenantBattleKeys).GetMethod(nameof(TypingPrefix), BindingFlags.Static | BindingFlags.NonPublic)),
                    finalizer: new HarmonyMethod(typeof(LieutenantBattleKeys).GetMethod(nameof(TypingFinalizer), BindingFlags.Static | BindingFlags.NonPublic)));
                Fault = put == looks.Length ? "" : "only " + put + " of the engine's " + looks.Length + " looks at a key were found";
            }
            catch (Exception e) { Fault = e.Message; Diag.Error("keeping what I type to my lieutenant from the other mods", e, true); }
            Diag.Event("lieutenant", "keys in battles", new { kept = Fault == "", fault = Fault });
        }

        /// <summary>The keys everybody may see while the box is open: Esc and Enter close it and send. Mouse and controller (222 and up) are no keys of the keyboard.</summary>
        internal static bool Kept(int key) => key > 0 && key < 222 && key != (int)InputKey.Escape && key != (int)InputKey.Enter && key != (int)InputKey.NumpadEnter;

        private static bool QuietPrefix(InputKey __0, ref bool __result)
        {
            if (_typing || !Kept((int)__0) || !IsShut()) return true;
            __result = false;
            return false;
        }

        private static bool IsShut() { try { return Shut(); } catch { return false; } }

        private static void TypingPrefix() => _typing = true;
        private static void TypingFinalizer() => _typing = false;
    }
}
