using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using TaleWorlds.Library;
using TaleWorlds.Localization;
using TaleWorlds.MountAndBlade;
using TaleWorlds.MountAndBlade.View.MissionViews.Order;
using TaleWorlds.MountAndBlade.ViewModelCollection.Order;
using TaleWorlds.MountAndBlade.ViewModelCollection.Order.Visual;
using Shape = TaleWorlds.MountAndBlade.ArrangementOrder.ArrangementOrderEnum;

namespace BannerlordAgents.Battle
{
    /// <summary>One of the two ways to stand along a drawn line. Chosen, it holds for what I draw next, and at once for lines the chosen formations stand along already.</summary>
    internal sealed class ShapedKind : VisualOrder
    {
        private readonly Shape _shape;
        internal ShapedKind(Shape shape) : base(shape == Shape.ShieldWall ? "order_form_close" : "order_form_line") { _shape = shape; }
        public override TextObject GetName(OrderController orderController) => new TextObject(_shape == Shape.ShieldWall ? "{=!}Shield wall along a line" : "{=!}Line along a line I draw");
        public override bool IsTargeted() => false;
        public override void ExecuteOrder(OrderController orderController, VisualOrderExecutionParameters executionParameters) => ShapedMenu.Choose(_shape);
        protected override bool? OnGetFormationHasOrder(Formation formation) => BattleShaped.On(formation)?.Shape == _shape;
    }

    /// <summary>"Shaped formation" in the order menu, in the place of its short cut for the shield wall, which stays under Form.</summary>
    internal sealed class ShapedSet : VisualOrderSet
    {
        internal ShapedSet() { AddOrder(new ShapedKind(Shape.ShieldWall)); AddOrder(new ShapedKind(Shape.Line)); AddOrder(new ReturnVisualOrder()); }
        public override bool IsSoloOrder => false;
        public override string StringId => "order_type_shaped";
        public override string IconId => ShapedMenu.Shape == Shape.ShieldWall ? "order_form_close" : "order_form_line";
        public override TextObject GetName(OrderController orderController) => new TextObject("{=!}Shaped formation");
    }

    /// <summary>
    /// The way into the shaped formation by the game's order menu (contract battle-shaped, section 6): F8 opens it, F1 is shield wall, F2 line, F9 goes back, and while it is open the left
    /// button draws. The menu's other parts, the game's own drag and what a click means are only touched while it is open.
    /// </summary>
    internal static class ShapedMenu
    {
        private const string Owner = "BannerlordAgents.battle.shaped.menu", Cut = "order_form_close";
        private static bool _tried, _good, _stay, _back;
        private static WeakReference<MissionOrderVM> _menu;

        /// <summary>The spacing used last; it is the chosen one when the menu opens.</summary>
        internal static Shape Shape { get; private set; } = Shape.ShieldWall;

        /// <summary>Its page of the order menu is open.</summary>
        internal static bool Open => BattleShaped.Now != null && _menu != null && _menu.TryGetTarget(out MissionOrderVM m) && m.IsToggleOrderShown && m.SelectedOrderSet?.OrderSet is ShapedSet;

        internal static void Choose(Shape shape)
        {
            Shape = shape;
            _stay = _back = true;   // the game closes its menu after an order: here I go on to draw
            // while I draw it only means the line under my hand: the flags follow, and nobody who stands along another one is touched
            if (ShapedView.Draws) return;
            try { ShapedView.Again(shape); }
            catch (Exception e) { Broke("the other spacing", e); }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool Install()
        {
            _menu = null;
            _stay = _back = false;
            if (_tried) return _good;
            _tried = true;
            var h = new Harmony(Owner);
            try
            {
                Type handler = AccessTools.TypeByName("TaleWorlds.MountAndBlade.GauntletUI.GauntletOrderUIHandler");
                Patch(h, AccessTools.Method(typeof(VisualOrderFactory), nameof(VisualOrderFactory.GetOrders)), "the order menu", null, nameof(OrdersPostfix));
                Patch(h, AccessTools.Method(typeof(MissionOrderVM), nameof(MissionOrderVM.TryCloseToggleOrder)), "closing the order menu", nameof(ClosePrefix), null);
                Patch(h, AccessTools.Method(handler, "TickInput"), "the order menu's keys", nameof(InputPrefix), nameof(InputPostfix));
                Patch(h, AccessTools.Method(handler, "GetFocusedOrderableObject"), "what lies under the cursor", null, nameof(FocusPostfix));
                Patch(h, AccessTools.Method(handler, "IsOrderRadialActive"), "the order wheel", null, nameof(WheelPostfix));
                Patch(h, AccessTools.Method(typeof(OrderTroopPlacer), nameof(OrderTroopPlacer.UpdateFormationDrawing)), "the drag for placing men", nameof(DrawPrefix), null);
                Patch(h, AccessTools.Method(typeof(OrderTroopPlacer), "GetCursorState"), "the drag's cursor", null, nameof(CursorPostfix));
                Patch(h, AccessTools.Method(typeof(OrderTroopPlacer), "Reset"), "the end of a drag", null, nameof(ResetPostfix));
                Patch(h, AccessTools.PropertySetter(typeof(OrderTroopPlacer), nameof(OrderTroopPlacer.SuspendTroopPlacer)), "the end of a drag with the menu", null, nameof(ResetPostfix));
                _good = true;
            }
            catch (Exception e)
            {
                Diag.Error("the shaped formation: its place in the order menu", e, true);
                try { h.UnpatchAll(Owner); } catch (Exception u) { Diag.Swallowed("taking the menu's changes back", u); }
            }
            Diag.Event("battle", "shaped formation: the order menu", new { found = _good });
            return _good;
        }

        private static bool _key;
        /// <summary>
        /// The menu's key for facing is a switch: it offers a direction only to men who face the enemy by the game's own order. A drawn line always has a direction there, and scattered men can face
        /// him without a word of mine. So for men at our places the key goes by what they were told last (battle-shaped.face-key). Without this the key stays as the game has it.
        /// </summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool Key()
        {
            if (_key) return true;
            var h = new Harmony(Owner + ".facing");
            try
            {
                Patch(h, AccessTools.DeclaredMethod(typeof(TaleWorlds.MountAndBlade.View.VisualOrders.Orders.ToggleOrders.ToggleFacingVisualOrder), "OnGetFormationHasOrder"), "the key for facing", null, nameof(FacingPostfix));
                return _key = true;
            }
            catch (Exception e)
            {
                Diag.Swallowed("the shaped formation: the menu's key for facing", e);
                return false;
            }
        }
        private static void FacingPostfix(Formation __0, ref bool? __result) { if (BattleShaped.Told(__0) is ShapedTold told) __result = told == ShapedTold.Enemy; }

        private static void Patch(Harmony h, MethodBase m, string what, string before, string after)
        {
            if (m == null) throw new MissingMethodException("the game has no longer what stands for " + what);
            h.Patch(m, before == null ? null : new HarmonyMethod(Own(before)), after == null ? null : new HarmonyMethod(Own(after)));
        }

        private static MethodInfo Own(string name) => typeof(ShapedMenu).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic);

        /// <summary>
        /// An error of ours in the screen's turn. The game's second thread may be going through the men at this very moment, so nobody is touched here: from now on every question goes to the game, and
        /// the battle's next turn ends ours (battle-shaped.own-turn).
        /// </summary>
        private static void Broke(string what, Exception e) { if (BattleShaped.Now != null) ShapedDoors.Break(what, e); else Diag.Swallowed("the shaped formation: " + what, e); }

        // ---------------------------------------------------------------- the menu

        private static void OrdersPostfix(ref MBReadOnlyList<VisualOrderSet> __result)
        {
            if (BattleShaped.Now == null || __result == null || __result.Count == 0) return;
            try
            {
                var l = new MBList<VisualOrderSet>();
                foreach (VisualOrderSet s in __result) l.Add(s);
                int at = l.FindIndex(s => s.IsSoloOrder && s.SoloOrder?.StringId == Cut);
                if (at >= 0) l[at] = new ShapedSet();
                else
                {
                    // the older menu has no short cut for it: ours comes last, before the way back
                    at = l.FindIndex(s => s.IsSoloOrder && s.SoloOrder is ReturnVisualOrder);
                    if (at < 0) at = l.Count;
                    if (at > 7) return;   // no key would reach it
                    l.Insert(at, new ShapedSet());
                }
                __result = l;
            }
            catch (Exception e) { Broke("the order menu", e); }
        }

        /// <summary>After F1 or F2 the game would close the menu; the page stays, for the drawing comes now.</summary>
        private static bool ClosePrefix(ref bool __result)
        {
            if (!_stay) return true;
            _stay = false;
            __result = false;
            return false;
        }

        private static void InputPrefix(MissionOrderVM ____dataSource, ref MBReadOnlyList<Formation> ____focusedFormationsCache, out MBReadOnlyList<Formation> __state)
        {
            __state = null;
            if (BattleShaped.Now == null || ____dataSource == null) return;
            if (_menu == null || !_menu.TryGetTarget(out MissionOrderVM m) || m != ____dataSource) _menu = new WeakReference<MissionOrderVM>(____dataSource);
            _page = Open ? ____dataSource.SelectedOrderSet : null;
            if (!Ours || ____focusedFormationsCache == null || ____focusedFormationsCache.Count == 0) return;
            // letting the button go over an enemy formation would send everybody at it
            __state = ____focusedFormationsCache;
            ____focusedFormationsCache = null;
        }

        private static void InputPostfix(MissionOrderVM ____dataSource, ref MBReadOnlyList<Formation> ____focusedFormationsCache, MBReadOnlyList<Formation> __state)
        {
            if (__state != null) ____focusedFormationsCache = __state;
            _stay = false;
            // choosing formations by their numbers makes the menu anew: our page opens again with it
            if (_page != null && ____dataSource != null && ____dataSource.IsToggleOrderShown && !____dataSource.OrderSets.Contains(_page)) _back = true;
            _page = null;
            if (!_back) return;
            _back = false;
            if (BattleShaped.Now == null || ____dataSource == null || !____dataSource.IsToggleOrderShown || Open) return;
            // while I place my men the game leaves the page after an order: back to it
            try { ____dataSource.OrderSets.FirstOrDefault(s => s.OrderSet is ShapedSet)?.ExecuteSelect(); }
            catch (Exception e) { Broke("the order menu", e); }
        }

        /// <summary>The page is open, or was left while I drew and the button isn't up yet: whatever lies under the cursor when I let go means nothing.</summary>
        private static bool Ours => Open || ShapedView.Busy;
        private static OrderSetVM _page;

        private static void FocusPostfix(ref IOrderable __result) { if (__result != null && Ours) __result = null; }

        /// <summary>While I place my men an open page counts as an order wheel, which holds the camera: with ours open I still turn it, for my look says which way the men shall face.</summary>
        private static void WheelPostfix(ref bool __result) { if (__result && Open && !TaleWorlds.InputSystem.Input.IsGamepadActive) __result = false; }

        // ---------------------------------------------------------------- the drag

        private static bool DrawPrefix(OrderTroopPlacer __instance, bool __0)
        {
            BattleShaped b = BattleShaped.Now;
            if (b == null || ShapedDoors.Broke(out string _, out Exception _)) return true;
            var t = System.Diagnostics.Stopwatch.StartNew();
            try { return !ShapedView.Draw(__instance, __0); }
            catch (Exception e) { Broke("drawing a line", e); return true; }
            finally { b.Took(t.Elapsed.TotalMilliseconds); }
        }

        /// <summary>
        /// After every order of the menu a camera mod puts the game's drag back to its beginning, as if the button were up. While I draw a line it goes on: it ends when I let go or leave the page, and
        /// then the drawing is over before the game asks again.
        /// </summary>
        private static void ResetPostfix(ref bool ____isMouseDown, ref bool ____formationDrawingMode) { if (ShapedView.Draws) ____isMouseDown = ____formationDrawingMode = true; }

        /// <summary>Over a machine or a gate the game's cursor doesn't draw, and over the sky it doesn't even notice that I let go: with ours open it does everywhere.</summary>
        private static void CursorPostfix(OrderTroopPlacer __instance, ref OrderTroopPlacer.CursorState __result)
        {
            if (ShapedView.Busy) __result = OrderTroopPlacer.CursorState.Ground;
            else if ((__result == OrderTroopPlacer.CursorState.OrderableEntity || __result == OrderTroopPlacer.CursorState.Rotation) && Open) __result = __instance.GetGroundOrNormalCursor();
        }
    }
}
