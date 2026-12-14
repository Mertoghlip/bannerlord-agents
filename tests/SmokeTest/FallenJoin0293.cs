using System;
using System.Collections.Generic;
using BannerlordAgents;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// 0.29.3 (Dec 14: lords whose evil realm falls should join the nearest evil realm, as I take the free peoples' fallen houses into mine): the pack's
        /// side list read as the pack reads it (realm and people ids in one list, anything but free and evil neutral), a realm's side its own unless neutral
        /// or missing, then its people's, and the realm told of a house that joined it woken even when it wakes itself.
        /// </summary>
        private static void FallenJoinTests()
        {
            Dictionary<string, string> sides = Alignment.Parse("{ \"gondor\": \"free\", \"khuzait\": \"evil\", \"Mordor\": \"Evil\", \"umbar\": \"neutral\", \"battania\": \"neutral\", \"odd\": \"grey\" }");
            bool parsed = sides.Count == 6 && sides["gondor"] == Alignment.Free && sides["khuzait"] == Alignment.Evil && sides["mordor"] == Alignment.Evil && sides["odd"] == Alignment.Neutral;
            Alignment.Use(sides, "smoke test");
            bool rule = Alignment.Side("khuzait", "vlandia") == Alignment.Evil          // the realm's own entry first
                        && Alignment.Side("gondor", "mordor") == Alignment.Free
                        && Alignment.Side("battania", "mordor") == Alignment.Evil       // a neutral realm takes its people's side
                        && Alignment.Side("new_kingdom", "gondor") == Alignment.Free   // a realm the list does not name, too
                        && Alignment.Side("umbar", "umbar") == Alignment.Neutral
                        && Alignment.Side(null, "khuzait") == Alignment.Evil           // a house with no realm: its people
                        && Alignment.Side(null, null) == Alignment.Neutral
                        && Alignment.IsEvil("MORDOR", null) && !Alignment.IsEvil("umbar", "umbar");
            Check(parsed && rule, "the pack's sides: free, evil or neutral by realm or people id (case aside, anything else neutral); a realm's side is its own unless neutral or missing, "
                                  + "then its people's (" + parsed + ", " + rule + ")");
            string missing = Alignment.Load(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "no-such-folder-0293", "alignment.json"));
            Check(missing != null && Alignment.Count == 0 && !Alignment.IsEvil("khuzait", "khuzait"), "with no side list every realm is neutral, so no house moves, and the reason is given (" + missing + ")");
            Check(WakeRules.SelfAlways.Contains(FallenJoin.Kind) && FallenJoin.Kind == "clan_joined", "a house that joined the realm wakes its agent even when it wakes itself (" + FallenJoin.Kind + ")");
            Check(!Settings.FallenJoin, "the fallen houses' rule is off unless settings.txt switches it on (the playerless runs compare with those before it)");
        }
    }
}
