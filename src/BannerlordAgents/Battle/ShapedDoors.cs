using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using Shape = TaleWorlds.MountAndBlade.ArrangementOrder.ArrangementOrderEnum;

namespace BannerlordAgents.Battle
{
    /// <summary>
    /// Where the game asks for a man's place, and we answer for the formations that stand along a drawn line or are scattered over the walls (contract battle-shaped, section 5). For every
    /// other formation, and with everything switched off, each of these passes the question on at once. An error of ours is kept for the battle's own turn (BattleShaped), and from that
    /// moment on every question goes to the game.
    /// </summary>
    internal static class ShapedDoors
    {
        private const string Owner = "BannerlordAgents.battle.shaped";
        private static bool _tried;
        /// <summary>null while it wasn't tried, "" when all of the game's questions are found, else why not.</summary>
        internal static string Fault { get; private set; }

        /// <summary>One formation is itself and no other. The game's own key is made of its team, which the formations it draws previews with don't have.</summary>
        internal sealed class Same : IEqualityComparer<Formation>
        {
            internal static readonly Same One = new Same();
            public bool Equals(Formation a, Formation b) => ReferenceEquals(a, b);
            public int GetHashCode(Formation f) => RuntimeHelpers.GetHashCode(f);
        }

        private static volatile bool _any;
        private static volatile Dictionary<Formation, ShapedHeld> _held = new Dictionary<Formation, ShapedHeld>(Same.One);
        private static volatile string _broken;
        private static Exception _why;

        /// <summary>Asked by the game now and then for each scattered formation: true when we have it, or will have it, so that its own marked spots are left alone.</summary>
        internal static Func<Formation, bool> Scattered;

        internal static ShapedHeld Of(Formation f) => _any && f != null && _held.TryGetValue(f, out ShapedHeld h) ? h : null;
        internal static ICollection<ShapedHeld> All => _held.Values;

        // the list is copied for each change: other threads read it meanwhile
        internal static void Put(ShapedHeld h) { _held = new Dictionary<Formation, ShapedHeld>(_held, Same.One) { [h.F] = h }; _any = true; }
        internal static void Take(Formation f)
        {
            var l = new Dictionary<Formation, ShapedHeld>(_held, Same.One);
            if (!l.Remove(f)) return;
            _held = l;
            _any = l.Count > 0;
        }

        /// <summary>A battle begins or ends: nobody is held, and no old error counts.</summary>
        internal static void Clear() { _any = false; _held = new Dictionary<Formation, ShapedHeld>(Same.One); _broken = null; _why = null; Scattered = null; }

        /// <summary>The first error in answering the game since the last time this was asked.</summary>
        internal static bool Broke(out string what, out Exception why) { what = _broken; why = _why; return what != null; }

        /// <summary>An error of ours outside the battle's own turn: from now on every question goes to the game, and the next turn ends ours for this battle.</summary>
        internal static void Break(string what, Exception e)
        {
            if (_broken == null) { _why = e; _broken = what; }
            _any = false;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool Install()
        {
            if (_tried) return Fault == "";
            _tried = true;
            var h = new Harmony(Owner);
            try
            {
                if (!ShapedHeld.Reach()) throw new MissingFieldException("the game's facing order is another than I know");
                InterfaceMapping map = typeof(Formation).GetInterfaceMap(typeof(IFormation));
                int n = Array.FindIndex(map.InterfaceMethods, m => m.Name == nameof(IFormation.BatchUnitPositions));
                Patch(h, n < 0 ? null : map.TargetMethods[n], "the table of places", nameof(PlacesPrefix), nameof(PlacesPostfix));
                Patch(h, AccessTools.Method(typeof(Agent), nameof(Agent.GetBaseFormationFrame)), "a man's place", null, nameof(FramePostfix));
                Patch(h, AccessTools.Method(typeof(Formation), nameof(Formation.GetOrderPositionOfUnit)), "a man's place, for its flag", null, nameof(PlacePostfix));
                // the small one first: once it is changed the other can't have it folded in
                Patch(h, AccessTools.Method(typeof(Formation), nameof(Formation.CalculateFormationDirectionEnforcingFactorForRank)), "how firmly a rank keeps its face to the front", null, nameof(RankPostfix));
                Patch(h, AccessTools.Method(typeof(Agent), nameof(Agent.TrySetFormationFrame)), "how firmly a man keeps his face to the front", nameof(FirmPrefix), nameof(FirmPostfix));
                Patch(h, AccessTools.Method(typeof(Formation), nameof(Formation.GetCurrentGlobalPositionOfUnit)), "a man's place on the march", nameof(MarchPrefix), null);
                Patch(h, AccessTools.Method(typeof(ArrangementOrder), nameof(ArrangementOrder.GetShieldDirectionOfUnit)), "how a shield is held", nameof(ShieldPrefix), null);
                Patch(h, AccessTools.Method(typeof(ArrangementOrder), nameof(ArrangementOrder.TickOccasionally)), "a scattered formation", nameof(ScatterPrefix), null);
                Patch(h, AccessTools.Method(typeof(LineFormation), "TryToKeepDepth"), "closing up when men fall", nameof(OwnPrefix), null);
                Patch(h, AccessTools.Method(typeof(LineFormation), "SwitchFrontUnitTypesToFrontRows"), "shields to the front", nameof(SortPrefix), null);
                Fault = "";
            }
            catch (Exception e)
            {
                Fault = e.Message;
                Diag.Error("the shaped formation: reaching the game's table of places", e, true);
                try { h.UnpatchAll(Owner); } catch (Exception u) { Diag.Swallowed("taking the shaped formation's reach back", u); }
            }
            Diag.Event("battle", "shaped formation: the game's questions", new { found = Fault == "", fault = Fault });
            return Fault == "";
        }

        private static void Patch(Harmony h, MethodBase m, string what, string before, string after)
        {
            if (m == null) throw new MissingMethodException("the game has no longer what asks for " + what);
            h.Patch(m, before == null ? null : new HarmonyMethod(Own(before)), after == null ? null : new HarmonyMethod(Own(after)));
        }

        private static MethodInfo Own(string name) => typeof(ShapedDoors).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic);

        // ---------------------------------------------------------------- the answers

        private static bool PlacesPrefix(Formation __instance, MBList2D<int> __2, MBList2D<WorldPosition> __3, int __4, int __5, ref bool __result)
        {
            if (!_any) return true;
            try
            {
                ShapedHeld h = Of(__instance);
                if (h == null) return true;
                if (!h.Stands(false)) { h.End(); return true; }
                if (h.ByMan) return true;
                h.Fill(__2, __3, __4, __5);
                __result = true;
                return false;
            }
            catch (Exception e) { Break("filling the table of places", e); return true; }
        }

        private static void PlacesPostfix(Formation __instance, MBList2D<int> __2, MBList2D<WorldPosition> __3, int __4, int __5, bool __result)
        {
            if (!_any || !__result) return;
            try
            {
                ShapedHeld h = Of(__instance);
                if (h == null || !h.ByMan || !h.Stands(false)) return;
                h.Clear(__2, __3, __4, __5);
            }
            catch (Exception e) { Break("filling the table of places", e); }
        }

        /// <summary>
        /// The last word on where a man goes and looks. The place is said here too, and not only in the game's table: TAOM lays formations of archers and foot soldiers out by itself, past that
        /// table (its mixed formations), and would draw them up as a block in the middle of my line.
        /// </summary>
        private static void FramePostfix(Agent __instance, ref WorldPosition __0, ref Vec2 __1, bool __result)
        {
            if (!_any || !__result) return;
            try
            {
                ShapedHeld h = Of(__instance.Formation);
                if (h == null || h.Over || __instance.IsDetachedFromFormation || !h.Frame(__instance, out WorldPosition at, out Vec2 way)) return;
                __0 = at;
                __1 = way;
            }
            catch (Exception e) { Break("telling a man where to look", e); }
        }

        /// <summary>The game's flags for where everybody goes ask here, past the one above.</summary>
        private static void PlacePostfix(Formation __instance, Agent __0, ref WorldPosition __result)
        {
            if (!_any) return;
            try
            {
                ShapedHeld h = Of(__instance);
                if (h != null && !h.Over && !__0.IsDetachedFromFormation && h.Frame(__0, out WorldPosition at, out Vec2 _)) __result = at;
            }
            catch (Exception e) { Break("telling a man's place", e); }
        }

        // whose place is being set on this thread: on walls he looks out firmly, whatever rank the game's own table gives him
        [ThreadStatic] private static bool _firm;
        private static void FirmPrefix(Agent __instance)
        {
            if (!_any) return;
            try { ShapedHeld h = Of(__instance.Formation); _firm = h != null && h.ByMan && !h.Over && h.At(__instance) >= 0; }
            catch (Exception e) { _firm = false; Break("keeping a man's face to the front", e); }
        }
        private static void FirmPostfix() => _firm = false;
        private static void RankPostfix(ref float __result) { if (_firm) __result = 1f; }

        /// <summary>The game keeps men together on the march by where they would stand in a straight block. Along a bent line everybody goes his own way instead, at the formation's pace.</summary>
        private static bool MarchPrefix(Formation __instance, Agent __0, ref Vec2 __result)
        {
            if (!_any) return true;
            try
            {
                ShapedHeld h = Of(__instance);
                if (h == null || h.Over) return true;
                __result = __0.Position.AsVec2;
                return false;
            }
            catch (Exception e) { Break("keeping men together", e); return true; }
        }

        /// <summary>Archers hold no shield before they are told to hold their fire (battle-shaped.shields-archers); all others as in the game's own shield wall.</summary>
        private static bool ShieldPrefix(Formation __0, Agent __1, Shape __2, ref Agent.UsageDirection __result)
        {
            if (!_any || __2 != Shape.ShieldWall) return true;
            try
            {
                ShapedHeld h = Of(__0);
                if (h == null || h.Over) return true;
                bool shoots = h.Shoots(__1) && __0.FiringOrder.OrderEnum != FiringOrder.RangedWeaponUsageOrderEnum.HoldYourFire;
                int place = h.ByMan && !shoots ? h.At(__1) : -1;
                if (!shoots && place < 0) return true;
                // on walls the row of his own place counts, not the rank he has in the game's table
                __result = shoots ? Agent.UsageDirection.None : h.Plan.Places[place].Row == 0 ? Agent.UsageDirection.DefendDown : Agent.UsageDirection.AttackEnd;
                return false;
            }
            catch (Exception e) { Break("holding shields", e); return true; }
        }

        private static bool ScatterPrefix(Formation __0)
        {
            Func<Formation, bool> ours = Scattered;
            if (ours == null || __0 == null || __0.ArrangementOrder.OrderEnum != Shape.Scatter) return true;
            try { return !ours(__0); }
            catch (Exception e) { Break("a scattered formation", e); return true; }
        }

        /// <summary>The game makes a line narrower as men fall. Along our places that would shift everybody.</summary>
        private static bool OwnPrefix(IFormation ___owner)
        {
            if (!_any) return true;
            ShapedHeld h = ___owner is Formation f ? Of(f) : null;
            return h == null || h.Over;
        }

        /// <summary>The game brings shields to the front, and does so along a drawn line on the ground too. On walls each man has his own place, and whom it exchanges doesn't matter.</summary>
        private static bool SortPrefix(IFormation ___owner)
        {
            if (!_any) return true;
            ShapedHeld h = ___owner is Formation f ? Of(f) : null;
            return h == null || h.Over || !h.ByMan;
        }
    }
}
