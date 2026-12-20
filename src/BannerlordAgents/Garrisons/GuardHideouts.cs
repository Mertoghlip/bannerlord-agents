using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Settlements;

namespace BannerlordAgents.Garrisons
{
    /// <summary>
    /// The garrison plan's guards_hideouts made to work (module 0.33.0). Improved Garrisons has the setting (EnableHideoutClear) and a mode of its patrol order
    /// for it (OrderPatrol.Mode.ClearHideout, which marches the guard party to OrderPatrol.hideoutTarget), but nothing in the mod ever switches that mode on
    /// (its OrderPatrol.SetMoveEngageNearestHideout is never called; read in the mod's code, Dec 20), so the setting did nothing.
    ///
    /// Each hour, while the keeper runs, a guard party of a holding whose plan has guards_hideouts on, patrolling (in no battle, no other mode), with no enemy
    /// lord or army within its sight, is sent at a bandit hideout with bands inside that it sees (within its sight of the gate), inside its patrol area (the
    /// mod's own patrolRadius, which sends it home beyond it), and that it would clearly win against: its strength at least Enough times the bands inside and the
    /// bands about the gate. The weakest such hideout first. The mod then marches it there in its own way. At the hideout our prefix on the order starts the
    /// game's own hideout battle (HideoutStrike) instead of the mod's never-tried start (a field battle with the rest added by reflection), and keeps the mod
    /// from starting another while the battle runs; once the hideout is clear the mod's own branch tells "cleared a hideout" and patrols again.
    /// Only orders this class switched are touched; any other patrol runs as the mod has it. Game's thread.
    /// </summary>
    internal static class GuardHideouts
    {
        /// <summary>How many times the bands' strength the guard party must be (the guard order's own "enough" bar, 2).</summary>
        public const double Enough = 2;

        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private static bool _tried;
        private static Type _patrol;
        private static PropertyInfo _mode;
        private static FieldInfo _target, _radius;
        private static object _clear, _patrolling;
        private static string _why = "not looked for yet";

        private sealed class Sent
        {
            public MobileParty Party;
            public Settlement Hideout, Home;
            public double At;
        }

        /// <summary>The patrol orders this class switched to clearing a hideout, by the order object.</summary>
        private static readonly Dictionary<object, Sent> Ours = new Dictionary<object, Sent>();
        private static List<Settlement> _hideouts;

        public static string Why { get { Find(); return _why; } }

        private static bool Find()
        {
            if (_tried) return _patrol != null && _mode != null && _target != null && _clear != null;
            _tried = true;
            try
            {
                _patrol = HarmonyLib.AccessTools.TypeByName("ImprovedGarrisons.AI.Orders.PartyOrder.OrderPatrol");
                _mode = _patrol?.GetProperty("CurrentMode", Any);
                _target = _patrol?.GetField("hideoutTarget", Any);
                _radius = _patrol?.GetField("patrolRadius", Any);
                Type modes = _mode?.PropertyType;
                if (modes != null && modes.IsEnum && Enum.GetNames(modes).Contains("ClearHideout") && Enum.GetNames(modes).Contains("Patrol"))
                {
                    _clear = Enum.Parse(modes, "ClearHideout");
                    _patrolling = Enum.Parse(modes, "Patrol");
                }
                _why = _patrol == null ? "the garrison mod's patrol order was not found" : _mode == null || _target == null || _clear == null ? "the patrol order's hideout mode was not found" : "found";
            }
            catch (Exception e) { Diag.Swallowed("finding the garrison mod's patrol order", e); _why = "looking for it failed: " + e.Message; }
            return _patrol != null && _mode != null && _target != null && _clear != null;
        }

        /// <summary>The patrol order's hourly step, for the prefix (null: not found).</summary>
        public static MethodInfo ExecuteOrder { get { Find(); return _patrol?.GetMethod("ExecuteOrder", Any, null, Type.EmptyTypes, null); } }

        /// <summary>A new campaign or load: nothing sent.</summary>
        public static void Reset()
        {
            Ours.Clear();
            _hideouts = null;
        }

        /// <summary>
        /// The prefix on OrderPatrol.ExecuteOrder: for an order this class sent at a hideout, the game's hideout battle once the party stands at it, and no step of
        /// the mod's own while that battle runs; anything else runs as the mod has it.
        /// </summary>
        internal static bool ExecutePrefix(object __instance)
        {
            try
            {
                if (__instance == null || Ours.Count == 0 || !Ours.TryGetValue(__instance, out Sent sent)) return true;
                if (!Equals(_mode.GetValue(__instance), _clear)) { Ours.Remove(__instance); return true; }   // the mod moved it on (home, to heal...)
                MobileParty g = sent.Party;
                if (g == null || !g.IsActive) { Ours.Remove(__instance); return true; }
                if (g.MapEvent != null) return false;   // the battle is under way: the mod must not start another
                if (!HideoutStrike.HasBands(sent.Hideout))
                {
                    Ours.Remove(__instance);
                    Diag.Event("garrison", "guards cleared hideout", new { holding = sent.Home?.StringId, party = g.StringId, hideout = sent.Hideout?.StringId, hours = Math.Round(CampaignTime.Now.ToHours - sent.At, 1) });
                    GarrisonKeeper.Note("The guards of " + Names.Settlement(sent.Home) + " cleared the bandit hideout " + Names.Settlement(sent.Hideout) + ".");
                    return true;   // the mod's own branch: "cleared a hideout", and back to its patrol
                }
                if (HideoutStrike.AtGate(g, sent.Hideout))
                {
                    HideoutStrike.Strike(g, sent.Hideout, -1);
                    return false;
                }
                if (CampaignTime.Now.ToHours - sent.At > 72)
                {
                    // three days and still not there: give it back to its patrol
                    _mode.SetValue(__instance, _patrolling);
                    Ours.Remove(__instance);
                    Diag.Event("garrison", "guards gave up hideout", new { holding = sent.Home?.StringId, party = g.StringId, hideout = sent.Hideout?.StringId });
                }
                return true;   // the mod marches it there
            }
            catch (Exception e) { Diag.Swallowed("the guards' hideout prefix", e); return true; }
        }

        /// <summary>Game's thread, each hour while the keeper runs: guard parties of holdings whose plan has guards_hideouts on are sent at a hideout they would clearly win against.</summary>
        public static void Hourly()
        {
            if (!GarrisonKeeper.Active || !Find() || !GarrisonHooks.HideoutsInstalled) return;
            List<KeyValuePair<MobileParty, Settlement>> guards = IgLink.AllGuards();
            if (guards.Count == 0) return;
            foreach (KeyValuePair<MobileParty, Settlement> kv in guards)
            {
                MobileParty g = kv.Key;
                Settlement home = kv.Value;
                try
                {
                    if (g == null || !g.IsActive || home == null || g.MapEvent != null) continue;
                    if (GarrisonKeeper.PlanAt(home)?.Plan.Switch("guards_hideouts") != true) continue;
                    object order = IgLink.GuardsCurrentOrder(home);
                    if (order == null || !_patrol.IsInstanceOfType(order) || Ours.ContainsKey(order) || !Equals(_mode.GetValue(order), _patrolling)) continue;
                    Settlement best = Pick(g, home, order, out double bands);
                    if (best == null) continue;
                    _target.SetValue(order, best);
                    _mode.SetValue(order, _clear);
                    Ours[order] = new Sent { Party = g, Hideout = best, Home = home, At = CampaignTime.Now.ToHours };
                    Diag.Event("garrison", "guards to hideout", new { holding = home.StringId, party = g.StringId, hideout = best.StringId, strength = Math.Round(g.Party.EstimatedStrength), bands = Math.Round(bands) });
                    GarrisonKeeper.Note("The guards of " + Names.Settlement(home) + " (strength " + Text.N((int)Math.Round(g.Party.EstimatedStrength)) + ") ride against the bandit hideout "
                                        + Names.Settlement(best) + " (its bands about " + Text.N((int)Math.Round(bands)) + ").");
                }
                catch (Exception e) { Diag.Swallowed("sending guards at a hideout", e); }
            }
        }

        /// <summary>The weakest hideout this guard party sees, inside its patrol area, that it would clearly win against; null when none (or an enemy lord is near).</summary>
        private static Settlement Pick(MobileParty g, Settlement home, object order, out double bandsOf)
        {
            bandsOf = 0;
            float sight = g.SeeingRange;
            IFaction mine = g.MapFaction;
            // no enemy lord or army within its sight: it keeps to its holding while one is about
            foreach (MobileParty l in MobileParty.AllLordParties)
                if (l != null && l.IsActive && l.MapFaction != null && mine != null && FactionManager.IsAtWarAgainstFaction(l.MapFaction, mine) && l.Position.Distance(g.Position) <= sight)
                    return null;
            float radius = 30f;
            try { if (_radius != null && _radius.GetValue(order) is float r && r > 0) radius = r; } catch { }
            if (_hideouts == null) _hideouts = Settlement.All.Where(s => s != null && s.IsHideout).ToList();
            Settlement best = null;
            double bestBands = double.MaxValue, mineStrength = g.Party.EstimatedStrength;
            foreach (Settlement h in _hideouts)
            {
                if (HideoutStrike.BandIn(h) == null) continue;
                CampaignVec2 gate = h.GatePosition.IsValid() ? h.GatePosition : h.Position;
                if (g.Position.Distance(gate) > sight) continue;                  // it sees the hideout
                if (home.Position.Distance(h.Position) > radius * 0.8f) continue;   // well inside its patrol area (beyond it the mod sends it home)
                double bands = 0;
                foreach (MobileParty b in h.Parties) if (b != null && b.IsActive && (b.IsBandit || b.IsBanditBossParty)) bands += b.Party.EstimatedStrength;
                foreach (MobileParty b in MobileParty.AllBanditParties)
                    if (b != null && b.IsActive && b.CurrentSettlement == null && b.Position.Distance(gate) <= 5f) bands += b.Party.EstimatedStrength;
                if (mineStrength < Enough * bands || bands >= bestBands) continue;
                best = h;
                bestBands = bands;
            }
            bandsOf = best != null ? bestBands : 0;
            return best;
        }
    }
}
