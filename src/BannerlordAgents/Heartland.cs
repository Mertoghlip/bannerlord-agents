using System;
using System.Collections.Generic;
using System.Linq;

namespace BannerlordAgents
{
    /// <summary>
    /// The strong-lords-in-the-heartland wake (module 0.27.7, Nov 30). In run 20261130-0840-C2, at day 84, eight of the kingdom's lords of strength 931 to 1,305 stayed
    /// in its heartland (by Redhorn Gate, Dûglarshun, Bagbûrz, Mount Gundabad, Hithaegrist and Mount Gram) while lords of strength 105 to 630 held its fronts at
    /// Torech Emel, Nanduhirion, Baracharn and Fennas Drúnin. I wanted the agent woken when a lord above a strength line stays in the heartland.
    /// The realm's hourly look: an own lord of strength StrongLine or more who has stayed StayHours in the heartland is told once, and again every AgainHours while he
    /// stays; all told in one hour go in one line. In the heartland: the castle or town he stays by (the one he is in, the one the village he is in belongs to, else the
    /// nearest of the realm's castles, towns and villages within a day's march, a village counting as its castle or town) faces no enemy castle or town within
    /// Views.BorderDays' march, the same test as YOUR BORDERS. His stay is forgotten when he leads or rides in an army, besieges, raids, is shut in a besieged holding,
    /// marches to a castle or town facing an enemy (or one of its villages) or to an enemy's place, or out of the realm's lands; in a battle he keeps his stay and is
    /// told once it is over. Nothing when the realm faces no enemy castle or town. Facts only: the instructions say what to make of it. Worker.
    /// </summary>
    internal static class Heartland
    {
        public const float StrongLine = 880f;
        public const double StayHours = 24, AgainHours = 72;
        public const string Kind = "heartland_strong";

        private sealed class Due
        {
            public PartyRow Lord;
            public SettlementRow Home, Front;
            public double Since;
            public float FrontDays;
        }

        /// <summary>This hour's line for the realm, or none.</summary>
        public static List<Trigger> Look(Snapshot s, string fid, Brain.Memory m)
        {
            var found = new List<Trigger>();
            List<SettlementRow> forts = s.Settlements.Where(h => h.Faction == fid && Tools.World.IsFort(h)).ToList();
            HashSet<string> front = Views.FacingEnemy(s, fid, forts);
            float perDay = Views.BorderDay;
            if (front.Count == 0 || front.Count == forts.Count || perDay <= 0 || !s.Factions.TryGetValue(fid, out FactionRow me))
            {
                m.HeartlandSince.Clear();
                m.HeartlandTold.Clear();
                return found;
            }
            var fortIds = new HashSet<string>(forts.Select(h => h.Id), StringComparer.Ordinal);
            // the realm's castles and towns, and its villages that belong to one of them
            List<SettlementRow> places = s.Settlements.Where(h => h.Faction == fid && (fortIds.Contains(h.Id) || (h.Kind == "village" && h.Bound != null && fortIds.Contains(h.Bound)))).ToList();
            List<SettlementRow> fronts = forts.Where(h => front.Contains(h.Id)).ToList();

            SettlementRow FortOf(SettlementRow h)
            {
                if (h == null || h.Faction != fid) return null;
                if (fortIds.Contains(h.Id)) return h;
                return h.Kind == "village" && h.Bound != null && fortIds.Contains(h.Bound) ? s.SettlementById[h.Bound] : null;
            }
            SettlementRow Nearest(float x, float y)
            {
                SettlementRow best = null;
                float bestD = perDay;
                foreach (SettlementRow h in places)
                {
                    float d = Views.Dist(x, y, h.X, h.Y);
                    if (d <= bestD) { bestD = d; best = h; }
                }
                return FortOf(best);
            }
            SettlementRow Home(PartyRow r)
            {
                if (r.InSettlement != null && s.SettlementById.TryGetValue(r.InSettlement, out SettlementRow inside) && FortOf(inside) is SettlementRow f) return f;
                return Nearest(r.X, r.Y);
            }
            bool Outbound(PartyRow r)
            {
                if (r.TargetSettlement != null && s.SettlementById.TryGetValue(r.TargetSettlement, out SettlementRow t))
                {
                    if (t.Faction != null && me.AtWar.Contains(t.Faction)) return true;
                    SettlementRow tf = FortOf(t);
                    if (tf != null && front.Contains(tf.Id)) return true;
                }
                if (r.InSettlement == null && (r.Tx != 0 || r.Ty != 0) && Views.Dist(r.X, r.Y, r.Tx, r.Ty) > 2f)
                {
                    SettlementRow to = Nearest(r.Tx, r.Ty);
                    if (to == null || front.Contains(to.Id)) return true;
                }
                return false;
            }

            var due = new List<Due>();
            var staying = new HashSet<string>(StringComparer.Ordinal);
            foreach (PartyRow r in s.Parties)
            {
                if (r.Kind != "lord" || r.Faction != fid || r.Id == s.PlayerParty || r.Men <= 0) continue;
                if (r.Attached || r.ArmyLeader != null || r.Besieging != null || r.Raiding != null) continue;
                SettlementRow home = Home(r);
                if (home == null || front.Contains(home.Id)) continue;
                if (r.InSettlement != null && s.SettlementById.TryGetValue(r.InSettlement, out SettlementRow shut) && shut.BesiegedBy != null) continue;
                if (Outbound(r)) continue;
                staying.Add(r.Id);
                if (!m.HeartlandSince.TryGetValue(r.Id, out double since)) m.HeartlandSince[r.Id] = since = s.Hours;
                if (r.InBattle || r.Strength < StrongLine || s.Hours - since < StayHours - 1e-6) continue;
                if (m.HeartlandTold.TryGetValue(r.Id, out double told) && s.Hours - told < AgainHours - 1e-6) continue;
                // the nearest of the realm's castles and towns facing an enemy, by road where the game's table knows the way
                SettlementRow nearestFront = null;
                float bestFront = float.MaxValue;
                foreach (SettlementRow f in fronts)
                {
                    float crow = Views.Dist(r.X, r.Y, f.X, f.Y);
                    float road = Roads.To(s, r, f);
                    float d = float.IsNaN(road) ? crow : Math.Max(crow, road);
                    if (d < bestFront) { bestFront = d; nearestFront = f; }
                }
                due.Add(new Due { Lord = r, Home = home, Front = nearestFront, Since = since, FrontDays = bestFront / perDay });
            }
            // a lord no longer staying in the heartland starts afresh when he comes back
            foreach (string id in m.HeartlandSince.Keys.Where(k => !staying.Contains(k)).ToList()) m.HeartlandSince.Remove(id);
            foreach (string id in m.HeartlandTold.Keys.Where(k => !staying.Contains(k)).ToList()) m.HeartlandTold.Remove(id);
            if (due.Count == 0) return found;

            due = due.OrderByDescending(d => d.Lord.Strength).ThenBy(d => d.Lord.Name, StringComparer.Ordinal).ToList();
            foreach (Due d in due) m.HeartlandTold[d.Lord.Id] = s.Hours;
            string Lord(Due d)
            {
                PartyRow r = d.Lord;
                return r.Name + " [" + (r.Leader ?? r.Id) + "]: strength " + Text.N((int)Math.Round(r.Strength)) + ", " + Text.N(r.Men) + " men"
                       + (r.SizeLimit > 0 ? " (ranks at " + Text.N((int)Math.Round(100.0 * r.Men / r.SizeLimit)) + "%)" : "")
                       + ", by " + d.Home.Name + " [" + d.Home.Id + "], in your heartland for " + Text.D((float)((s.Hours - d.Since) / 24)) + " days"
                       + (d.Front != null ? ", about " + Text.D(d.FrontDays) + " days' march from " + d.Front.Name + " [" + d.Front.Id + "], the nearest of your castles and towns facing an enemy" : "");
            }
            string text = "Strong lords in your heartland: " + (due.Count == 1 ? "a lord" : "lords") + " of strength " + Text.N((int)StrongLine) + " or more who "
                          + (due.Count == 1 ? "has" : "have") + " stayed a day or more by your castles and towns with no enemy castle or town within two days' march, or their villages. "
                          + string.Join("; ", due.Select(Lord)) + ". Each is told again every 3 days while he stays there.";
            Diag.Count("notice:heartland strong lords");
            Diag.Event("heartland", "strong lords told", new
            {
                realm = fid,
                lords = due.Select(d => new
                {
                    party = d.Lord.Id, lord = d.Lord.Leader, strength = Math.Round(d.Lord.Strength), men = d.Lord.Men, home = d.Home.Id, days = Math.Round((s.Hours - d.Since) / 24, 1),
                    front = d.Front?.Id, front_days = Math.Round(d.FrontDays, 1)
                }).ToList()
            });
            found.Add(new Trigger { Hours = s.Hours, Kind = Kind, Text = text, Party = due[0].Lord.Id, Place = due[0].Home.Id });
            return found;
        }
    }
}
