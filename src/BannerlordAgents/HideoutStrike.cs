using System;
using System.Linq;
using Helpers;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Settlements;

namespace BannerlordAgents
{
    /// <summary>
    /// A lord's attack on a bandit hideout (module 0.33.0), on the game's thread: an "engage" whose target is a hideout (a guard's strike on one it knows of)
    /// marches him to its gate and, once he stands there, starts the game's own hideout battle by StartBattleAction on one band inside it. The game takes it from
    /// there: a lord outside with a band inside makes a battle of the hideout kind (StartBattleAction: the defender's settlement), every band inside joins its
    /// side (MapEvent.Initialize adds the parties inside the battle's settlement; Hideout.GetDefenderParties), and with no player in it the battle is fought out
    /// by the game's simulation like any other; the hideout's end-of-battle listeners in the game and TAOM act only for the player (1.4.8 source, Dec 20).
    /// The game's AI never sends its lords at hideouts, which is why this is ours.
    /// </summary>
    internal static class HideoutStrike
    {
        /// <summary>How near the hideout's gate the lord must stand to attack it, in map units.</summary>
        public const float StrikeRange = 1.5f;

        /// <summary>An engage aimed at a hideout (its Place), not at a party.</summary>
        public static bool IsTarget(Orders.HandOrder o) => o != null && o.Verb == "engage" && o.Target == null && o.Place != null && o.Place.IsHideout;

        /// <summary>A band of bandits inside the hideout, free to be attacked (in no battle); null when none.</summary>
        public static MobileParty BandIn(Settlement h) =>
            h?.Parties.FirstOrDefault(x => x != null && x.IsActive && (x.IsBandit || x.IsBanditBossParty) && x.MapEvent == null);

        /// <summary>Does the hideout hold bands (any, in a battle or not)?</summary>
        public static bool HasBands(Settlement h) => h != null && h.Parties.Any(x => x != null && x.IsActive && (x.IsBandit || x.IsBanditBossParty));

        private static CampaignVec2 Gate(Settlement h) => h.GatePosition.IsValid() ? h.GatePosition : h.Position;

        /// <summary>He stands at the hideout, ready to attack it: inside it (the game let him in) or within StrikeRange of its gate, in no battle.</summary>
        public static bool AtGate(MobileParty p, Settlement h) => p != null && h != null && p.MapEvent == null && (p.CurrentSettlement == h || p.Position.Distance(Gate(h)) <= StrikeRange);

        /// <summary>The move: to the gate, or the attack once there.</summary>
        public static void Apply(MobileParty p, Settlement h, MobileParty.NavigationType nav, int orderId)
        {
            if (p == null || h == null || p.MapEvent != null) return;
            if (AtGate(p, h) && Strike(p, h, orderId)) return;
            CampaignVec2 gate = Gate(h);
            p.SetMoveGoToPoint(NavigationHelper.IsPositionValidForNavigationType(gate, nav) ? gate : NavigationHelper.FindReachablePointAroundPosition(gate, nav, 1f), p.NavigationCapability);
        }

        /// <summary>On course: fighting at the hideout, or on the way to its gate; at the gate in no battle he is not, so the next look attacks.</summary>
        public static bool OnCourse(MobileParty p, Settlement h)
        {
            if (p == null || h == null) return false;
            if (p.MapEvent != null) return p.MapEvent.MapEventSettlement == h;
            if (AtGate(p, h) && BandIn(h) != null) return false;
            return p.DefaultBehavior == AiBehavior.GoToPoint && p.TargetPosition.Distance(Gate(h)) < 3f;
        }

        /// <summary>The attack itself: the game's hideout battle against the bands inside. False when there is none to fight (or the game would not start it).</summary>
        public static bool Strike(MobileParty p, Settlement h, int orderId)
        {
            MobileParty band = BandIn(h);
            if (band == null || p.MapEvent != null || (p.CurrentSettlement != null && p.CurrentSettlement != h)) return false;
            try
            {
                StartBattleAction.Apply(p.Party, band.Party);
                bool started = p.MapEvent != null;
                Diag.Event("order", "hideout attacked", new
                {
                    id = orderId, lord = p.LeaderHero?.StringId, hideout = h.StringId, started,
                    bands = h.Parties.Count(x => x != null && x.IsActive && (x.IsBandit || x.IsBanditBossParty)),
                    kind = p.MapEvent?.EventType.ToString()
                });
                if (started) Log.Line("order #" + orderId + ": " + Names.Party(p) + " attacks the bandit hideout " + Names.Settlement(h));
                return started;
            }
            catch (Exception e)
            {
                Diag.Error("attacking a bandit hideout", e);
                return false;
            }
        }
    }
}
