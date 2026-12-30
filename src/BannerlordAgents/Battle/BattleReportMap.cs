using System;
using System.Collections.Generic;
using System.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.MapEvents;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;

namespace BannerlordAgents.Battle
{
    /// <summary>
    /// The two moments in the game from which a battle's report is made (contract battle-report, section 5): what the battle noted as I left its field, and its end on the map, which may
    /// come after further goes at it. Then the finished report goes to the helper (BattleReportDesk). When none can be made, the game's news lines go out as they always did.
    ///
    /// Game's thread. Nothing here throws.
    /// </summary>
    internal static class BattleReportMap
    {
        /// <summary>One go at a battle of the map in which the commander served.</summary>
        internal sealed class Go
        {
            internal MapEvent Event;
            internal BattleSideEnum Side;
            internal BattleReport Report;
            /// <summary>My victory was declared while its whole army was on a retreat by its orders.</summary>
            internal bool Retreated;
        }

        private static readonly List<Go> Goes = new List<Go>();

        /// <summary>A campaign was loaded: what was noted belongs to the game that was left.</summary>
        internal static void Reset() => Goes.Clear();

        /// <summary>A battle opens in which this realm's commander serves: what is known of it from the start. battle: the name of its folder.</summary>
        internal static Go Opens(MapEvent me, BattleAbout about, string realm, string battle)
        {
            BattleSideEnum side = BattleSeat.SideOf(me, false);
            return new Go
            {
                Event = me, Side = side,
                Report = new BattleReport
                {
                    Battle = battle, Campaign = about.Campaign, Realm = realm, Load = about.Load, Wall = WallTime.Now(), Hours = about.Hours, Date = about.Date,
                    Where = Where(me), Kind = about.Kind, Side = about.Side, Leader = Leader(me.GetMapEventSide(side)?.LeaderParty), OwnMen = about.OwnMen, TheirMen = about.TheirMen
                }
            };
        }

        /// <summary>I have left its field. Whether anything comes of it is known when the battle has ended on the map.</summary>
        internal static void Left(Go go)
        {
            go.Report.EndedUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", Text.Inv);
            Goes.Add(go);
        }

        /// <summary>A battle has ended on the map. Gives the realms whose agents get a report of it: they read nothing else of it (battle-report.instead).</summary>
        internal static List<string> Ended(MapEvent me)
        {
            var told = new List<string>();
            List<Go> goes = Goes.Where(g => ReferenceEquals(g.Event, me)).ToList();
            if (goes.Count == 0) return told;
            Goes.RemoveAll(goes.Contains);
            if (!Bridge.Running) return told;
            foreach (Go go in goes)
                try
                {
                    BattleReport r = go.Report;
                    // an agent that was switched off meanwhile reads the news lines as ever, should it be switched on again (battle-report.no-report)
                    if (!Serves(r.Realm)) continue;
                    List<KeyValuePair<string, string>> others = null;
                    if (go == goes[goes.Count - 1]) others = End(me, go);
                    else { r.Ended = BattleReports.Undecided; r.LeftByPlayer = true; }
                    Background.Post("a battle's report", () => BattleReportDesk.Over(r, others));
                    if (!told.Contains(r.Realm)) told.Add(r.Realm);
                }
                catch (Exception e) { Diag.Error("the battle agent: a battle's report", e); }
            return told;
        }

        /// <summary>The result on the map and what it cost, which stand in the last go's report alone (battle-report.several-goes). Gives the lines for other realms.</summary>
        private static List<KeyValuePair<string, string>> End(MapEvent me, Go go)
        {
            BattleReport r = go.Report;
            // a storm called off has no winner on the map, and the siege goes on; one in the open is made when the results are handed out, which was just before this
            BattleRetreatMap.Made made = BattleRetreatMap.Last != null && BattleRetreatMap.Last.Battle == r.Battle ? BattleRetreatMap.Last : null;
            r.Ended = BattleReports.Ending(me.HasWinner, me.HasWinner && me.WinningSide == go.Side, made != null || (go.Retreated && me.IsSiegeAssault && !me.HasWinner));
            MapEventSide side = me.GetMapEventSide(go.Side);
            IFaction own = side?.Parties?.Select(p => p?.Party?.MapFaction).FirstOrDefault(f => f?.StringId == r.Realm);
            if (own != null) { Notices.Losses(side, own, out int lost, out List<string> taken); r.Lost = lost; r.Taken = taken; }
            if (made == null) return null;
            r.Rests = Rests(r.Realm);
            var others = new List<KeyValuePair<string, string>>();
            foreach (string realm in Beside(side, made).Where(x => x != r.Realm && Serves(x)))
                if (BattleReports.OthersRest(r, Rests(realm)) is string line) others.Add(new KeyValuePair<string, string>(realm, line));
            return others;
        }

        /// <summary>The realms whose lords retreated in that army and still have a party.</summary>
        private static IEnumerable<string> Beside(MapEventSide side, BattleRetreatMap.Made made)
            => (side?.Parties ?? Enumerable.Empty<MapEventParty>()).Select(p => p?.Party?.MobileParty)
                .Where(p => p != null && p.IsLordParty && made.Ids.IndexOf(p.StringId) is int i && i >= 0 && BattleSaved.Stay(made.Parties[i]) > 0)
                .Select(p => p.MapFaction?.StringId).Where(x => x != null).Distinct().ToList();

        /// <summary>Until when orders of that realm's agent against me rest for the lords who retreated, and that a new one goes at once (contract retreat-rest, section 2); null when none do.</summary>
        private static string Rests(string realm) => null;   // RetreatRest.Sentence(realm, Names.Hero(Hero.MainHero), CampaignTime.Now.ToHours)

        /// <summary>The realm has an agent of its own that is switched on. My lieutenant is none.</summary>
        private static bool Serves(string realm) => Agents.Of(realm) is RealmAgent a && a.On && !a.Config.IsLieutenant;

        // ---------------------------------------------------------------- names

        /// <summary>The castle, town or village it is at; in the open the spot on the map, named by what lies nearest to it.</summary>
        private static string Where(MapEvent me)
        {
            Settlement at = me.MapEventSettlement;
            if (at != null) return "at " + Names.Settlement(at) + " [" + at.StringId + "]";
            float x = me.Position.X, y = me.Position.Y, d = float.MaxValue;
            Settlement near = null;
            foreach (Settlement s in Settlement.All)
            {
                if (s == null || s.IsHideout) continue;
                float to = Views.Dist(s.Position.X, s.Position.Y, x, y);
                if (to < d) { d = to; near = s; }
            }
            string id = Tools.Spots.Id(x, y);
            return "at " + (near == null ? "the spot" : Tools.Spots.Beside(Names.Settlement(near), near.Position.X, near.Position.Y, d, x, y)) + " [" + id + "]";
        }

        private static string Leader(PartyBase p)
        {
            if (p == null) return null;
            if (p.LeaderHero != null) return Names.Hero(p.LeaderHero);
            Settlement place = p.Settlement ?? (p.MobileParty != null && (p.MobileParty.IsGarrison || p.MobileParty.IsMilitia) ? p.MobileParty.HomeSettlement : null);
            return place != null ? Names.Settlement(place) : p.Name?.ToString();
        }
    }
}
