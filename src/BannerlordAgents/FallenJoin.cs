using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Settlements;

namespace BannerlordAgents
{
    /// <summary>
    /// The fallen evil realms' houses (0.29.3, settings.txt <c>fallen_join</c>, docs/DIPLOMACY.md#a-fallen-evil-realms-houses-join-the-nearest-evil-realm-0293).
    /// When the game ends a realm that lost its last holding, each of its houses leaves it for none
    /// (FactionDiscontinuationCampaignBehavior.DiscontinueKingdom) and the game ends such a house 28 days later unless a realm takes it in. I take the free
    /// peoples' fallen houses into my realm by talking to their leaders; the computer's evil realms have no such talk, so here a fallen evil realm's houses
    /// join the evil realm nearest to them: the realm with a castle or town nearest the house's home, by the game's own distance between places (the
    /// straight line where the game has no way). Never the player's realm.
    /// - a house leaving an evil realm the game is ending is noted at the game's event and joins on the next frame (the game is still ending the realm then);
    /// - at each load and each day, any landless house with no realm whose people are evil joins the same way (a fall noted but not yet carried out when the
    ///   game was saved, or one from before the rule was on);
    /// - the realm it joins hears of it (a "clan_joined" notice: its agent, if it has one, is woken).
    /// Game's thread. Nothing in the save.
    /// </summary>
    internal static class FallenJoin
    {
        public const string Kind = "clan_joined";

        private static readonly List<Clan> Waiting = new List<Clan>();
        private static readonly Dictionary<Clan, Kingdom> FellFrom = new Dictionary<Clan, Kingdom>();
        private static bool _sweepDue, _loaded;

        /// <summary>Something to do on the next frame (per-frame test: no allocation).</summary>
        public static bool Due => Settings.FallenJoin && (_sweepDue || Waiting.Count > 0);

        public static void Reset()
        {
            Waiting.Clear();
            FellFrom.Clear();
            _sweepDue = false;
        }

        /// <summary>At each load: the sides read again, and a sweep on the first frame.</summary>
        public static void AtLoad()
        {
            Reset();
            LoadSides();
            _sweepDue = true;
        }

        public static void Daily() => _sweepDue = true;

        private static void LoadSides()
        {
            string path = null;
            try { path = Path.Combine(TaleWorlds.ModuleManager.ModuleHelper.GetModuleFullPath("TAOM"), "ModuleData", "execution", "alignment.json"); }
            catch (Exception e) { Diag.Swallowed("finding the pack's folder", e); }
            string problem = Alignment.Load(path);
            _loaded = true;
            Log.Line("Fallen realms' houses join the nearest evil realm: " + (Settings.FallenJoin ? "on" : "off (settings.txt fallen_join)") + "; the pack's sides: "
                     + (problem ?? Alignment.Count + " realms and peoples, evil: " + string.Join(", ", Kingdom.All.Where(k => k != null && !k.IsEliminated && Evil(k)).Select(k => k.StringId))));
            if (problem != null) Diag.Event("fallen_join", "no sides", new { problem, path });
        }

        private static bool Evil(Kingdom k) => k != null && Alignment.IsEvil(k.StringId, k.Culture?.StringId);

        /// <summary>A house the rule may move: in no realm, a landed house (not bandits, a minor faction, mercenaries or rebels), its leader alive, never the player's.</summary>
        private static bool Free(Clan c) =>
            c != null && !c.IsEliminated && c.Kingdom == null && c != Clan.PlayerClan && !c.IsBanditFaction && !c.IsMinorFaction && !c.IsRebelClan && !c.IsClanTypeMercenary
            && !c.IsUnderMercenaryService && c.Leader != null && c.Leader.IsAlive;

        /// <summary>Will the rule move this house, which just left its realm? (Then no "clan_free" notice is sent for it: it joins a realm on the next frame.)</summary>
        public static bool Takes(Clan clan) => Settings.FallenJoin && clan != null && (Waiting.Contains(clan) || Free(clan) && clan.Settlements.Count == 0 && clan.Culture != null && Alignment.IsEvil(null, clan.Culture.StringId));

        /// <summary>The game's event: a house of an evil realm the game is ending is noted, to join on the next frame.</summary>
        public static void OnClanChangedKingdom(Clan clan, Kingdom from, Kingdom to, ChangeKingdomAction.ChangeKingdomActionDetail detail)
        {
            if (!Settings.FallenJoin || to != null || detail != ChangeKingdomAction.ChangeKingdomActionDetail.LeaveByKingdomDestruction) return;
            if (!_loaded) LoadSides();
            if (!Evil(from) || !Free(clan) || Waiting.Contains(clan)) return;
            Waiting.Add(clan);
            FellFrom[clan] = from;
            Diag.Event("fallen_join", "noted", new { clan = clan.StringId, from = from?.StringId });
        }

        /// <summary>The next frame: the noted houses join, then (at a load or a new day) every other fallen evil house.</summary>
        public static void Drain()
        {
            if (!Settings.FallenJoin) { Reset(); return; }
            if (!_loaded) LoadSides();
            if (Waiting.Count > 0)
            {
                var now = Waiting.ToList();
                Waiting.Clear();
                foreach (Clan c in now) Join(c, FellFrom.TryGetValue(c, out Kingdom k) ? k : null, "its realm fell");
                FellFrom.Clear();
            }
            if (_sweepDue)
            {
                _sweepDue = false;
                foreach (Clan c in Clan.All.Where(c => Free(c) && c.Settlements.Count == 0 && c.Culture != null && Alignment.IsEvil(null, c.Culture.StringId)).ToList())
                    Join(c, null, "landless with no realm, of an evil people");
            }
        }

        private static void Join(Clan clan, Kingdom fell, string why)
        {
            if (!Free(clan)) return;
            Kingdom to = Nearest(clan, fell, out float distance, out Settlement near, out bool straight);
            int lords = clan.Heroes.Count(h => h.IsLord && h.IsAlive);
            int strength = (int)clan.CurrentTotalStrength;
            if (to == null)
            {
                Diag.Event("fallen_join", "no realm", new { clan = clan.StringId, from = fell?.StringId, why });
                return;
            }
            ChangeKingdomAction.ApplyByJoinToKingdom(clan, to);
            bool joined = clan.Kingdom == to;
            Diag.Count(joined ? "fallen_join:joined" : "fallen_join:not joined");
            Diag.Event("fallen_join", joined ? "joined" : "not joined", new { clan = clan.StringId, from = fell?.StringId, to = to.StringId, near = near?.StringId, distance = Math.Round(distance, 1), straight, lords, strength, why });
            if (!joined) return;
            string people = Diplomacy.PeopleName(clan.Culture?.StringId);
            Log.Line(Names.Faction(clan) + " (" + people + ", " + lords + " lords) joined " + Names.Faction(to) + ", the nearest evil realm to its home (" + why + (fell != null ? ": " + Names.Faction(fell) : "") + ").");
            Notices.Diplomacy(to, Kind, Names.Faction(clan) + " (" + people + ") has joined your realm: " + (fell != null ? "its realm, " + Names.Faction(fell) + ", fell, " : "it had no realm and no lands, ")
                                        + "and a fallen evil realm's houses join the evil realm with a castle or town nearest their home" + (near != null ? " (yours: " + Names.Settlement(near) + ")" : "")
                                        + ". " + lords + " lords, strength " + Text.N(strength) + "; the game's own AI leads each until you order him or leave him to it.");
        }

        /// <summary>
        /// The evil realm with a castle or town nearest the house's home (the game's distance between places; the straight line where the game has none, or from
        /// its leader's place when it has no home). Never the player's realm or the fallen one; only realms that hold a castle or town.
        /// </summary>
        internal static Kingdom Nearest(Clan clan, Kingdom fell, out float best, out Settlement at, out bool straight)
        {
            best = float.MaxValue; at = null; straight = false;
            Settlement home = clan.HomeSettlement;
            TaleWorlds.CampaignSystem.ComponentInterfaces.MapDistanceModel model = Campaign.Current.Models.MapDistanceModel;
            CampaignVec2 from = home != null ? home.Position : clan.Leader.GetCampaignPosition();
            Kingdom player = Clan.PlayerClan?.Kingdom, pick = null;
            foreach (Kingdom k in Kingdom.All)
            {
                if (k == null || k.IsEliminated || k == fell || k == player || k.Fiefs.Count == 0 || !Evil(k)) continue;
                foreach (Town t in k.Fiefs)
                {
                    Settlement s = t?.Settlement;
                    if (s == null) continue;
                    float d = float.MaxValue;
                    bool line = false;
                    if (home != null)
                    {
                        try { d = model.GetDistance(home, s, false, false, MobileParty.NavigationType.Default); }
                        catch (Exception e) { Diag.Swallowed("the game's distance between places", e); }
                    }
                    if (float.IsNaN(d) || d >= float.MaxValue / 2) { d = from.Distance(s.Position); line = true; }
                    if (d < best) { best = d; at = s; pick = k; straight = line; }
                }
            }
            return pick;
        }
    }
}
