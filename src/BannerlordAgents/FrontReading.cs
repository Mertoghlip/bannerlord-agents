using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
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
        /// <summary>The setting lieutenant.task-around (10 to 150).</summary>
        internal const double Around = 45;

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
        /// read before. A load says null first.
        /// </summary>
        public static void Follow(FrontCard card)
        {
            Followed old = _task;
            if (card == null) { _task = null; return; }
            // a copy: the card can be changed on the game's thread while an hour is read
            var copy = new FrontCard
            {
                Name = card.Name, Goal = card.Goal, EndsWhen = card.EndsWhen, Hold = Ids(card.Hold), Take = Ids(card.Take), Places = Ids(card.Places), Lords = Ids(card.Lords),
                ClanLords = card.ClanLords, PullBack = card.PullBack, ReportDays = card.ReportDays, Since = card.Since, Stay = card.Stay, Given = card.Given
            };
            if (old != null && old.Card.Since == card.Since) old.Card = copy;
            else _task = new Followed { Card = copy };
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
        /// What orders have said since the last hour. It only looks: the report round takes these lines for itself. Some come after the hour's own look, and not in the order of their numbers, so
        /// each is kept by its number until the realm's memory lets go of it.
        /// </summary>
        private static List<Trigger> OrderNews(Followed t, Snapshot v, FrontCard card)
        {
            var fresh = new List<Trigger>();
            List<Notice> kept = Brain.Get(v.Watched).News;
            foreach (Notice n in kept)
                if ((n.Kind == "tool" || n.Kind == "order_ended") && t.Heard.Add(n.Id) && n.Hours >= card.Since - 1e-6)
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
            bool InArea(float x, float y) => spots.Any(p => (p[0] - x) * (p[0] - x) + (p[1] - y) * (p[1] - y) <= Around * Around);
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
                if (!Limited(l)) continue;
                // those who stand together count their hours together
                string with = FrontWakes.With(l);
                if (!reached.TryGetValue(with, out int hours))
                    reached[with] = hours = r.Strength > 0 && r.Share >= limit - 1e-9 ? 1 + FrontWakes.Earlier(before, l).Select(x => Math.Max(0, x.Reached)).DefaultIfEmpty(0).Max() : 0;
                l.Reached = hours;
            }
        }

        /// <summary>
        /// Whether the limit for pulling back counts for him: in a siege camp, in an army, and in a fight that is more than a strike at bandits. A lord who rides by himself has nothing to pull
        /// back from, and in enemy land somebody is nearly always within a day of him (besiege.pulls-back): when he is attacked, that is told. The orders that carry a limit of their own while
        /// they wait, a relief and a gathering, come here with Runner.PullBackOf.
        /// </summary>
        private static bool Limited(FrontView.Lord l) => l.Besieging != null || l.Army != null || (l.InBattle && !l.Small);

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
