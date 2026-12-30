using System;
using TaleWorlds.CampaignSystem;

namespace BannerlordAgents
{
    /// <summary>
    /// The game at normal speed while a danger of a task waits for its answer (lieutenant.task-slows, unit front-wakes). It never locks the clock, which would take my own keys away: it changes
    /// the speed once, and a key of mine after that counts for more. A game that stands, and one that waits in a place or a camp for time to pass, stays as it is.
    /// </summary>
    internal static class FrontPace
    {
        /// <summary>The setting lieutenant.task-slows-on.</summary>
        internal static bool On = true;

        /// <summary>What I had before, and for which danger I sped the game up again.</summary>
        internal sealed class State
        {
            /// <summary>The game goes slower than I had it: it was fast until a danger slowed it.</summary>
            internal bool Slowed;
            /// <summary>The danger that waited in the frame before, and the one I sped the game up for.</summary>
            internal int? Seen, SpedUp;
            /// <summary>How the game ran last, a pause passed over (0: not known).</summary>
            internal int Ran;
            /// <summary>The fast speed I had when it was slowed.</summary>
            internal CampaignTimeControlMode Had;
        }

        /// <summary>The mode the game is to have now; null: leave it as it is. danger: a number that is new for each danger.</summary>
        public static CampaignTimeControlMode? Next(State s, CampaignTimeControlMode mode, bool dangerWaits, int danger)
        {
            const int normal = 1, fast = 2;
            bool begins = s.Seen != danger;
            int ran = s.Ran;
            s.Seen = dangerWaits && On ? danger : (int?)null;
            // it stands (a pause of mine, a menu, an encounter, a battle that is over): nothing is learnt from that. Back to the speed it had before, everything goes on as it was
            if (!IsNormal(mode) && !IsFast(mode)) return null;
            s.Ran = IsFast(mode) ? fast : normal;
            if (dangerWaits && On)
            {
                if (!IsFast(mode) || s.SpedUp == danger) return null;
                if (!begins && ran != fast)
                {
                    // slowed, or not fast before this danger, and fast now: that was my key
                    s.SpedUp = danger;
                    s.Slowed = false;
                    return null;
                }
                s.Slowed = true;
                s.Had = mode;
                s.Ran = normal;
                return Normal(mode);
            }
            if (!s.Slowed) return null;
            s.Slowed = false;
            if (!IsNormal(mode)) return null;
            s.Ran = fast;
            return Normal(s.Had) == mode ? s.Had : Fast(mode);
        }

        private static bool IsNormal(CampaignTimeControlMode m) => m == CampaignTimeControlMode.StoppablePlay || m == CampaignTimeControlMode.UnstoppablePlay;
        private static bool IsFast(CampaignTimeControlMode m) => m == CampaignTimeControlMode.StoppableFastForward || Unstoppable(m);
        // the last one is set by nothing in the game of 1.4.8 (a wait in a town runs at the ordinary one); it runs as fast
        private static bool Unstoppable(CampaignTimeControlMode m) => m == CampaignTimeControlMode.UnstoppableFastForward || m == CampaignTimeControlMode.UnstoppableFastForwardForPartyWaitTime;
        private static CampaignTimeControlMode Normal(CampaignTimeControlMode m) => Unstoppable(m) ? CampaignTimeControlMode.UnstoppablePlay : CampaignTimeControlMode.StoppablePlay;
        private static CampaignTimeControlMode Fast(CampaignTimeControlMode m) => m == CampaignTimeControlMode.UnstoppablePlay ? CampaignTimeControlMode.UnstoppableFastForward : CampaignTimeControlMode.StoppableFastForward;

        private static Campaign _of;
        private static State _state = new State();

        /// <summary>Game's thread, every frame in every state (beside LieutenantWindow.Frame). With no danger waiting and nothing slowed it does nothing.</summary>
        public static void Frame(bool dangerWaits, int danger)
        {
            try
            {
                Campaign c = Campaign.Current;
                if (!ReferenceEquals(c, _of))
                {
                    // another game: what I had in the last one says nothing here
                    _of = c;
                    _state = new State();
                }
                // locked by a window or a scene: neither the game nor I can change the speed now, so nothing is read out of it
                if (c == null || c.TimeControlModeLock) return;
                CampaignTimeControlMode? to = Next(_state, c.TimeControlMode, dangerWaits, danger);
                if (to == null) return;
                c.TimeControlMode = to.Value;
                Diag.Count(IsNormal(to.Value) ? "front:slowed for a danger" : "front:as fast as before again");
            }
            catch (Exception e) { Diag.Swallowed("the game's speed for a danger of a front", e); }
        }
    }
}
