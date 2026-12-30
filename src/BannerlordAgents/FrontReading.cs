using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using BannerlordAgents.Tools;

namespace BannerlordAgents
{
    /// <summary>
    /// A front in my lieutenant's hands, read in every hour of the game, however fast it runs (lieutenant.task-every-hour, unit front-wakes): its lords and its area out of the realm's own
    /// picture, so only what my side sees, and from two hours what is new (FrontWakes.Of). The helper's thread reads; the game's thread says which task runs (Follow) and takes what was found
    /// (News). While no task runs, an hour costs one look at a field.
    /// </summary>
    internal static class FrontReading
    {
        // ---------- which task ----------

        /// <summary>One task as it is read: its card, the hour before, the news not taken yet, and the order news heard already. A load or another task begins a new one, so nothing old gets in.</summary>
        private sealed class Followed
        {
            public volatile FrontCard Card;
            public volatile FrontView Before;
            public readonly ConcurrentQueue<FrontNews> News = new ConcurrentQueue<FrontNews>();
            public readonly HashSet<int> Heard = new HashSet<int>();
        }

        private static volatile Followed _task;

        /// <summary>
        /// Game's thread: the task that runs, said when it begins, after a load and after each change of its card; null when none does. The same task (by the hour it began) goes on from what was
        /// read before. A load says null first, and gives what KeepForSave put into the save: the picture then is the hour before of the first one now, so that what was told isn't told again.
        /// </summary>
        public static void Follow(FrontCard card, JObject kept = null)
        {
            Followed old = _task;
            if (card == null) { _task = null; return; }
            // a copy: the card can be changed on the game's thread while an hour is read
            var copy = new FrontCard
            {
                Name = card.Name, Goal = card.Goal, EndsWhen = card.EndsWhen, Hold = Ids(card.Hold), Take = Ids(card.Take), Places = Ids(card.Places), Lords = Ids(card.Lords),
                ClanLords = card.ClanLords, PullBack = card.PullBack, ReportDays = card.ReportDays, Since = card.Since, Stay = card.Stay, Given = card.Given
            };
            if (kept == null && old != null && old.Card.Since == card.Since) old.Card = copy;
            else _task = new Followed { Card = copy, Before = Kept(kept) };
        }

        // ---------- with the save ----------

        /// <summary>
        /// Game's thread: the front as it was read last, for the save, with how strong each danger and each host was when it was told (lieutenant.task-told-again). Null when nothing has been read.
        /// Without the numbers the game gives a battle and we give a host: after a load they are others, and both are known again by their lords.
        /// </summary>
        public static JObject KeepForSave() => ToJson(Latest);

        internal static JObject ToJson(FrontView v)
        {
            if (v == null) return null;
            JObject With(params object[] pairs)
            {
                var o = new JObject();
                for (int i = 0; i + 1 < pairs.Length; i += 2)
                    if (pairs[i + 1] != null && !(pairs[i + 1] is double d && (double.IsNaN(d) || double.IsInfinity(d))) && !(pairs[i + 1] is bool b && !b)) o[(string)pairs[i]] = JToken.FromObject(pairs[i + 1]);
                return o;
            }
            return new JObject
            {
                ["hours"] = v.Hours,
                ["lords"] = new JArray(v.Lords.Select(l => With("id", l.Id, "name", l.Name, "besieging", l.Besieging, "in_battle", l.InBattle, "leads", l.Leads, "prisoner", l.Prisoner, "men", l.Men, "strength", l.Strength,
                    "near", l.Near, "food", l.FoodDays, "party", l.Party, "army", l.Army, "in_army", l.InArmy, "inside", l.Inside, "attacked", l.Attacked == null ? null : l.Attacked == true ? "yes" : "no", "small", l.Small, "side", l.Side,
                    "near_men", l.NearMen, "near_lords", l.NearLords, "reached", l.Reached, "told", l.Told, "fought", l.Fought))),
                ["places"] = new JArray(v.Places.Select(p => With("id", p.Id, "name", p.Name, "ours", p.Ours, "besieged", p.Besieged, "by_us", p.BesiegedByUs, "host_near", p.HostNear, "food", p.FoodDays, "shut", p.Shut, "besiegers", p.Besiegers, "told", p.Told))),
                ["hosts"] = new JArray(v.Hosts.Select(h => With("place", h.Place, "place_name", h.PlaceName, "lords", h.Lords, "men", h.Men, "strength", h.Strength, "x", h.X, "y", h.Y, "told", h.Told)))
            };
        }

        /// <summary>That picture again; null for none, or one that can't be read.</summary>
        internal static FrontView Kept(JObject o)
        {
            if (o == null) return null;
            try
            {
                double Num(JToken t, double otherwise) => (double?)t ?? otherwise;
                IEnumerable<JObject> Rows(string key) => (o[key] as JArray ?? new JArray()).OfType<JObject>();
                return new FrontView
                {
                    Hours = Num(o["hours"], 0),
                    Lords = Rows("lords").Select(l => new FrontView.Lord
                    {
                        Id = (string)l["id"], Name = (string)l["name"], Besieging = (string)l["besieging"], InBattle = (bool?)l["in_battle"] ?? false, Leads = (bool?)l["leads"] ?? false, Prisoner = (bool?)l["prisoner"] ?? false,
                        Men = (int?)l["men"] ?? 0, Strength = Num(l["strength"], 0), Near = Num(l["near"], 0), FoodDays = Num(l["food"], double.PositiveInfinity), Party = (string)l["party"], Army = (string)l["army"], InArmy = (bool?)l["in_army"] ?? false,
                        Inside = (string)l["inside"], Attacked = l["attacked"] == null ? (bool?)null : (string)l["attacked"] == "yes", Small = (bool?)l["small"] ?? false, Side = Num(l["side"], double.NaN),
                        NearMen = (int?)l["near_men"] ?? 0, NearLords = (int?)l["near_lords"] ?? 0, Reached = (int?)l["reached"] ?? -1, Told = Num(l["told"], double.NaN), Fought = Num(l["fought"], double.NaN)
                    }).ToList(),
                    Places = Rows("places").Select(p => new FrontView.Place
                    {
                        Id = (string)p["id"], Name = (string)p["name"], Ours = (bool?)p["ours"] ?? false, Besieged = (bool?)p["besieged"] ?? false, BesiegedByUs = (bool?)p["by_us"] ?? false, HostNear = (bool?)p["host_near"] ?? false,
                        FoodDays = Num(p["food"], double.PositiveInfinity), Shut = Num(p["shut"], double.NaN), Besiegers = Num(p["besiegers"], 0), Told = Num(p["told"], double.NaN)
                    }).ToList(),
                    Hosts = Rows("hosts").Select(h => new FrontView.Host
                    {
                        Place = (string)h["place"], PlaceName = (string)h["place_name"], Lords = (h["lords"] as JArray ?? new JArray()).Select(x => (string)x).ToList(), Men = (int?)h["men"] ?? 0, Strength = Num(h["strength"], 0),
                        X = (float)Num(h["x"], 0), Y = (float)Num(h["y"], 0), Told = Num(h["told"], double.NaN)
                    }).ToList()
                };
            }
            catch (Exception e) { Diag.Error("the front's picture out of the save", e); return null; }   // then it begins anew, and what stands is told once more
        }

        private static List<string> Ids(List<string> ids) => ids == null ? new List<string>() : new List<string>(ids);

        /// <summary>Game's thread: what was found since the last call, oldest first.</summary>
        public static List<FrontNews> News()
        {
            var news = new List<FrontNews>();
            Followed t = _task;
            while (t != null && t.News.TryDequeue(out FrontNews n)) news.Add(n);
            return news;
        }

        /// <summary>The picture news is being told from is the one that goes with the save (FrontWakes.Of): what it says was told is kept there. While no task runs, none is.</summary>
        internal static void Seen(FrontView now)
        {
            if (_task is Followed t) t.Before = now;
        }

        /// <summary>The front as it was read last (null: not yet). Not to be changed.</summary>
        public static FrontView Latest => _task?.Before;

        /// <summary>
        /// Helper's thread, each hour of the game (Brain.Decide), after the realm has looked round: v is the realm's own part of the hour. Never throws, so that no order waits because of it.
        /// </summary>
        public static void Hour(Snapshot v, RealmAgent agent)
        {
            Followed t = _task;
            if (t == null || agent == null || !agent.Config.IsLieutenant || v?.WatchedSees == null) return;
            try
            {
                FrontCard card = t.Card;
                FrontView now = View(Runner.WorldFor(v), card, t.Before);
                List<FrontNews> news = FrontWakes.Of(now, t.Before, OrderNews(t, v, card), card);
                t.Before = now;
                foreach (FrontNews n in news) t.News.Enqueue(n);
                if (news.Count > 0) Diag.Count("front:news", news.Count);
            }
            catch (Exception e) { Diag.Error("reading the front in the lieutenant's hands", e); }
        }

        /// <summary>
        /// What orders have said since the last hour, and the game's own news of battles and sieges, for those that no hour shows (FrontWakes.Between). It only looks: the report round takes these lines for itself. Some come after the hour's own look, and not in the order of their numbers, so
        /// each is kept by its number until the realm's memory lets go of it.
        /// </summary>
        private static List<Trigger> OrderNews(Followed t, Snapshot v, FrontCard card)
        {
            var fresh = new List<Trigger>();
            List<Notice> kept = Brain.Get(v.Watched).News;
            foreach (Notice n in kept)
                if ((n.Kind == "tool" || n.Kind == "order_ended" || n.Kind == "battle" || n.Kind == "siege_started" || n.Kind == "siege_ended") && t.Heard.Add(n.Id) && n.Hours >= card.Since - 1e-6)
                    fresh.Add(new Trigger { Hours = n.Hours, Kind = n.Kind, Text = n.Text, Party = n.Party, Place = n.Place, Notice = n.Id, News = n.News, Reason = n.Reason });
            if (t.Heard.Count > 4000) t.Heard.IntersectWith(kept.Select(n => n.Id));
            return fresh;
        }

        // ---------- one hour ----------

        /// <summary>The front of a card in the realm's picture of an hour. before: the hour before, which the hours running at the limit and the hosts' ids go on from (null: none).</summary>
        public static FrontView View(World w, FrontCard card, FrontView before = null)
        {
            var v = new FrontView { Hours = w.Hours };
            if (card == null) return v;
            List<float[]> spots = card.Hold.Concat(card.Take).Concat(card.Places).Distinct().Select(w.Holding).Where(h => h != null).Select(h => new[] { h.X, h.Y }).ToList();
            bool InArea(float x, float y) => spots.Any(p => (p[0] - x) * (p[0] - x) + (p[1] - y) * (p[1] - y) <= FrontRules.Around * FrontRules.Around);
            Places(w, card, v, InArea);
            Lords(w, card, v, before);
            foreach (var h in w.Hosts())
                if (InArea(h.X, h.Y)) v.Hosts.Add(new FrontView.Host { Id = h.Id, Place = h.Place, PlaceName = w.Name(h.Place), X = h.X, Y = h.Y, Lords = h.Lords, Men = h.Men, Strength = h.Strength });
            return v;
        }

        /// <summary>The castles and towns of the area, and what the card names. (A village goes with its castle or town, so of the others it would only say the same again.)</summary>
        private static void Places(World w, FrontCard card, FrontView v, Func<float, float, bool> inArea)
        {
            var named = new HashSet<string>(card.Hold.Concat(card.Take).Concat(card.Places), StringComparer.Ordinal);
            foreach (SettlementRow h in w.S.Settlements)
            {
                if (!named.Contains(h.Id) && !(World.IsFort(h) && inArea(h.X, h.Y))) continue;
                bool ours = h.Faction == w.Realm;
                v.Places.Add(new FrontView.Place
                {
                    Id = h.Id, Name = h.Name, Ours = ours, Besieged = w.Besieged(h), BesiegedByUs = w.OurSiege(h),
                    FoodDays = ours && w.Besieged(h) ? FoodOf(w.Siege(h.Id)) : double.PositiveInfinity,
                    Besiegers = ours && w.Besieged(h) ? w.S.Parties.Where(r => r.Kind == "lord" && r.Besieging == h.Id && !r.Attached && !w.Own(r) && !w.Ally(r.Faction)).Sum(World.StrengthOf) : 0,
                    // only for what is held: the way of a host is dear to work out, and only there must lords stay (lieutenant.task-keeps-places)
                    HostNear = ours && card.Hold.Contains(h.Id) && w.HostNear(h.Id, Safer.ReachHours) != null
                });
            }
        }

        private static double FoodOf(SiegeRow g) => g == null || g.FoodChange >= 0 && !g.Starving ? double.PositiveInfinity : g.Starving ? 0 : g.Food / -g.FoodChange;

        private static void Lords(World w, FrontCard card, FrontView v, FrontView before)
        {
            double limit = card.PullBack > 0 ? card.PullBack : FrontWakes.PullsBack;
            var on = new HashSet<string>(card.Lords, StringComparer.Ordinal);
            var leads = new Dictionary<string, PartyRow>(StringComparer.Ordinal);
            // the strength of each siege camp of ours, by its place
            var camps = new Dictionary<string, double>(StringComparer.Ordinal);
            foreach (PartyRow r in w.S.Parties)
            {
                if (r.Kind != "lord") continue;
                if (r.Leader != null && on.Contains(r.Leader) && w.Own(r)) leads[r.Leader] = r;
                if (r.Besieging != null && !r.Attached && (w.Own(r) || w.Ally(r.Faction))) camps[r.Besieging] = (camps.TryGetValue(r.Besieging, out double had) ? had : 0) + World.StrengthOf(r);
            }
            var taken = new Dictionary<string, CaptiveRow>(StringComparer.Ordinal);
            foreach (CaptiveRow c in w.S.Captives) if (c.Hero != null) taken[c.Hero] = c;
            var reached = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (string id in card.Lords)
            {
                leads.TryGetValue(id, out PartyRow me);
                taken.TryGetValue(id, out CaptiveRow captive);
                var l = new FrontView.Lord { Id = id, Name = me?.Name ?? captive?.Name ?? before?.Lords.FirstOrDefault(x => x.Id == id)?.Name, Prisoner = captive != null, Leads = me != null && captive == null };
                v.Lords.Add(l);
                if (!l.Leads) continue;
                PartyRow lead = w.Lead(me);
                l.Party = me.Id;
                l.Besieging = lead.Besieging;
                l.Army = lead.ArmyLeader == lead.Id ? lead.Id : null;
                l.InArmy = l.Army != null;
                l.Inside = Behind(w, lead.InSettlement);
                l.Men = me.Men;
                l.FoodDays = me.FoodDays < 0 ? double.PositiveInfinity : me.FoodDays;
                l.Strength = l.Besieging != null && camps.TryGetValue(l.Besieging, out double camp) ? Math.Max(camp, World.StrengthOf(lead)) : World.StrengthOf(lead);
                Fight(w, me, lead, l);
                // behind walls no enemy is a day away, and the marches are the dear part of an hour
                if (l.Inside != null) continue;
                World.Reach r = w.WithinADay(l.Besieging ?? lead.Id);
                l.Near = r.Strength;
                l.NearMen = r.Men;
                l.NearLords = r.Lords;
                l.Side = r.Ours;
                l.Reached = 0;
                if (!FrontWakes.Limited(l)) continue;
                // those who stand together count their hours together
                string with = FrontWakes.With(l);
                if (!reached.TryGetValue(with, out int hours))
                    reached[with] = hours = r.Strength > 0 && r.Share >= limit - 1e-9 ? 1 + FrontWakes.Earlier(before, l).Select(x => Math.Max(0, x.Reached)).DefaultIfEmpty(0).Max() : 0;
                l.Reached = hours;
            }
        }

        /// <summary>The castle or town of ours, or of an ally's, he is inside; null in the field.</summary>
        private static string Behind(World w, string place) => w.Holding(place) is SettlementRow h && World.IsFort(h) && (h.Faction == w.Realm || w.Ally(h.Faction)) ? h.Id : null;

        /// <summary>Whether he fights, who came at whom, and whether it is only a strike of his at somebody without a lord.</summary>
        private static void Fight(World w, PartyRow me, PartyRow lead, FrontView.Lord l)
        {
            string camp = l.Besieging == null ? null : w.Siege(l.Besieging)?.CampBattle;
            l.InBattle = camp != null || me.InBattle || lead.InBattle;
            if (!l.InBattle) return;
            if (camp != null) { l.Attacked = camp != "storm"; return; }   // a relief at the camp, or those inside come out at it
            BattleRow b = w.BattleOf(me.Id);
            l.Battle = b?.Key;
            bool? attacks = World.SideIn(b, me.Id) ?? World.SideIn(b, lead.Id);
            l.Attacked = attacks == null ? me.Raiding != null ? false : (bool?)null : !attacks;
            if (attacks != true) return;
            l.Small = !b.Defenders.Parties.Any(p => w.Party(p)?.Kind == "lord") && !World.IsFort(w.Holding(b.Settlement));
        }
    }
}
