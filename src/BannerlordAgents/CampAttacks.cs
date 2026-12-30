using System;
using System.Collections.Generic;
using System.Linq;
using BannerlordAgents.Tools;

namespace BannerlordAgents
{
    /// <summary>
    /// Word of a battle that begins at a siege camp of the realm's and isn't its own storm (Dec 30, besiege.camp-attacked): a relief that strikes, the garrison coming out, or a relief that
    /// turns a storm into a battle outside the walls. At Nanduhirion such a battle went on for three days, and no message said that it had begun: the agent had heard of the relief before it,
    /// and heard of the captured lords after it. Once for each battle, whoever leads the camp and whatever orders its lords hold. Worker thread, once an hour for each agent's realm.
    /// </summary>
    internal static class CampAttacks
    {
        // the battles at our camps each realm has been told of, or that were under way when the game was loaded: "realm|battle"
        private static readonly HashSet<string> Told = new HashSet<string>(StringComparer.Ordinal);
        private static readonly HashSet<string> Looked = new HashSet<string>(StringComparer.Ordinal);
        // battles that were storms of ours: one that goes on outside the walls was turned by a relief
        private static readonly HashSet<string> Storms = new HashSet<string>(StringComparer.Ordinal);

        public static void Reset()
        {
            Told.Clear();
            Looked.Clear();
            Storms.Clear();
        }

        public static void Hour(Snapshot s, Func<World> world)
        {
            bool first = Looked.Add(s.Watched);
            World w = null;
            foreach (SiegeRow g in s.Sieges)
            {
                if (g.BesiegerFaction != s.Watched || g.CampBattle == null) continue;
                BattleRow b = s.Battles.FirstOrDefault(x => x.Attackers.Parties.Contains(g.Besieger) || x.Defenders.Parties.Contains(g.Besieger)) ?? s.Battles.FirstOrDefault(x => World.AtSiegeOf(s, x, g.Settlement));
                if (b == null) continue;
                // by its place and its beginning: the battle's own key names the attackers' leader, who may fall out of it
                string key = g.Settlement + "@" + b.StartHours.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
                if (g.CampBattle == "storm") { Storms.Add(key); continue; }
                if (!Told.Add(s.Watched + "|" + key)) continue;
                // one that was under way at a load has been told of in the game it was saved in
                if (first && s.Hours - b.StartHours > 1.5) continue;
                w = w ?? world();
                bool weDefend = b.Defenders.Parties.Contains(g.Besieger) || b.Defenders.Faction == s.Watched;
                BattleSideRow ours = weDefend ? b.Defenders : b.Attackers, theirs = weDefend ? b.Attackers : b.Defenders;
                string place = w.Name(g.Settlement);
                string who = g.CampBattle == "sally" ? "the defenders of " + place + " have come out" + (theirs.Parties.Count > 0 ? " with " + Names(w, theirs) : "")
                             : (Storms.Contains(key) ? "a relief has turned the storm into a battle outside the walls: " : "") + Names(w, theirs) + (Storms.Contains(key) ? " fight there" : " struck");
                string text = "Your siege camp at " + place + " is attacked: " + who + ". Theirs " + Side(w, theirs, w.Holding(g.Settlement)) + ", yours " + Side(w, ours, null) + ". Nobody leaves this battle until it is over.";
                Diag.Count("camp attacked");
                Brain.ToolNotice(text, g.Besieger, s.Hours, g.Settlement, s.Watched, "camp_attacked");
            }
        }

        /// <summary>Men still standing, and their strength by the measure of every other line: each lord's own, the garrison's and the militia's by their share who are out, and for anybody else the power of the battle's men.</summary>
        private static string Side(World w, BattleSideRow x, SettlementRow place)
        {
            double strength = 0;
            int known = 0;
            foreach (PartyRow r in x.Parties.Select(w.Party).Where(r => r != null && r.Strength > 0)) { strength += r.Strength; known += r.Men; }
            int rest = Math.Max(0, x.Healthy - known), inside = place == null ? 0 : Math.Max(0, place.Garrison) + Math.Max(0, place.Militia);
            strength += inside > 0 && place.GarrisonStrength + place.MilitiaStrength > 0 ? (place.GarrisonStrength + place.MilitiaStrength) * Math.Min(1.0, rest / (double)inside) : rest * (double)x.Power;
            return Text.N(x.Healthy) + " men, strength " + Text.N((int)Math.Round(strength));
        }

        private static string Names(World w, BattleSideRow x)
        {
            List<string> names = x.Parties.Where(p => w.Party(p)?.Kind == "lord").Select(w.Name).ToList();
            if (names.Count == 0) return "the enemy";
            return names.Count <= 4 ? Text.List(names) : string.Join(", ", names.Take(3)) + " and " + (names.Count - 3) + " more";
        }
    }
}
