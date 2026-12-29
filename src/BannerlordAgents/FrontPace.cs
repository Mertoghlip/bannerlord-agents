using System;
using System.Collections.Generic;
using TaleWorlds.CampaignSystem;

namespace BannerlordAgents
{
    /// <summary>The game at normal speed while a danger of a task waits for its answer (unit front-wakes).</summary>
    internal static class FrontPace
    {
        /// <summary>What I had before, and for which danger I sped the game up again.</summary>
        internal sealed class State { }

        /// <summary>The mode the game is to have now; null: leave it as it is. danger: a number that is new for each danger.</summary>
        public static CampaignTimeControlMode? Next(State s, CampaignTimeControlMode mode, bool dangerWaits, int danger) => throw new NotImplementedException();
    }
}
