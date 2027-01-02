using System;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace BannerlordAgents.Battle
{
    /// <summary>
    /// Nobody of the agent's is sent off the field (battle-retreat.stops-at-the-edge). The game turns "fall back" into flight once the point 7 m behind a formation's middle lies outside
    /// the field (battle-moves.fall-back-flight); here the order ends some metres before that, and isn't given where that point is already too close. My lieutenant's men may leave as ever.
    /// </summary>
    internal sealed partial class BattleHands
    {
        /// <summary>The game's own way back, and how many metres before the edge the order ends: riders do about 10 m/s, and the game may look before we do.</summary>
        private const float WayBack = 7f, BeforeTheEdge = 8f;

        internal const string AtTheEdge = "it has come to the field's edge, and there is no \"retreat\" in this battle";
        internal const string NoWayBack = "the field's edge is right behind it, and there is no \"retreat\" in this battle";

        /// <summary>Its battle is fought to the end, by the battle's own rule.</summary>
        private bool ToTheEnd => Book == null && ByBattle != null;

        /// <summary>
        /// In every frame, also while orders are still being given or the ground of a next one is looked for: whoever has fallen back as far as that stands still at once. What becomes of the
        /// order is for its own turn (Over).
        /// </summary>
        private void StopAtTheEdge()
        {
            if (!Leads || !ToTheEnd) return;
            for (int s = 0; s < 8; s++)
            {
                Formation f = _field.Of(s);
                if (!(_held[s] is Held h) || h.AtEdge || h.Ready || h.NowReady || h.Move != MovementOrder.MovementOrderEnum.FallBack || f.CountOfUnits == 0 || !NearTheEdge(f, f.TargetFormation)) continue;
                h.AtEdge = true;
                f.SetMovementOrder(MovementOrder.MovementOrderMove(Here(f)));
            }
        }

        /// <summary>Would falling back lead this formation off the field soon? target: whom it backs away from; null: the nearest, as the game has it. What can't be told counts as no.</summary>
        private bool NearTheEdge(Formation f, Formation target)
        {
            if (!ToTheEnd) return false;
            try
            {
                Vec2 at = f.CachedAveragePosition;
                Formation from = target ?? f.CachedClosestEnemyFormation?.Formation;
                // without an enemy the game takes a direction of its own
                Vec2 to = from == null ? Vec2.One : (from.CachedMedianPosition.AsVec2 - at).Normalized();
                return !_mission.IsPositionInsideBoundaries(at - to * WayBack) || !_mission.IsPositionInsideBoundaries(at - to * (WayBack + BeforeTheEdge));
            }
            catch (Exception e) { Diag.Swallowed("the battle agent: how near the field's edge is", e); return false; }
        }
    }
}
