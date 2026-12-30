using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace BannerlordAgents
{
    /// <summary>A piece of news for a task. Kind: battle, siege, place, host, lord, food, order, decision, limit, quiet.</summary>
    internal sealed class FrontNews
    {
        public double Hours;
        public string Kind, Text, Lord, Place;
        public bool Danger;
    }

    /// <summary>A front in one hour of the game, as far as what wakes its task must know it (contract handed-over, 2).</summary>
    internal sealed class FrontView
    {
        internal sealed class Lord
        {
            public string Id, Name;
            /// <summary>The place he besieges (null: none).</summary>
            public string Besieging;
            public bool InBattle, Leads, Prisoner;
            public int Men;
            /// <summary>His strength with those who fight beside him (his camp, his army), and that of the enemies within a day's march of him.</summary>
            public double Strength, Near, FoodDays = double.PositiveInfinity;

            // what the reading knows beside that; a view made by hand may leave it out
            /// <summary>His party, the leader of the army he marches in (its party; his own when he leads one), and the castle or town of ours he is inside.</summary>
            public string Party, Army, Inside;
            /// <summary>In a battle: whether they came at him and those beside him (null: not known, taken as yes), and whether it is only his strike at bandits, a caravan or villagers.</summary>
            public bool? Attacked;
            public bool Small;
            /// <summary>Which battle it is: those of the task in the same one are one piece of news.</summary>
            public string Battle;
            /// <summary>Our side held against Near: those beside him and those whose order takes them there (orders.reach-ours; NaN: his strength).</summary>
            public double Side = double.NaN;
            /// <summary>The men and lords in Near, and for how many hours running it has reached the limit (-1: not counted, then this hour alone says it).</summary>
            public int NearMen, NearLords, Reached = -1;
            /// <summary>The share of his strength at which this danger was told last (FrontWakes.Of passes it on from hour to hour).</summary>
            internal double Told = double.NaN;
        }

        internal sealed class Place
        {
            public string Id, Name;
            public bool Ours, Besieged, BesiegedByUs;
            /// <summary>A place the task holds: an enemy host could be there within a day of its march.</summary>
            public bool HostNear;
            /// <summary>Ours: how many days its food would last under a siege.</summary>
            public double FoodDays = double.PositiveInfinity;
        }

        internal sealed class Host
        {
            public string Place;
            public List<string> Lords = new List<string>();
            public int Men;
            public double Strength;
            /// <summary>A number that stays with the host (null: known again by its lords, or by its place).</summary>
            public int? Id;
            /// <summary>The name of its place, which can be a village the view doesn't have, and where it stands.</summary>
            public string PlaceName;
            public float X, Y;
            /// <summary>What it had when it was told last (as Lord.Told).</summary>
            internal double Told = double.NaN;
        }

        public double Hours;
        public List<Lord> Lords = new List<Lord>();
        public List<Place> Places = new List<Place>();
        public List<Host> Hosts = new List<Host>();
    }

    /// <summary>
    /// What wakes a task I handed over (lieutenant.task-news, task-danger, unit front-wakes): what is new for it between two hours. Whatever lasts is told once, when it begins; a danger and a
    /// host again when it ended in between or is twice what it was. Lords of one camp, one army or one battle are one piece of news. It needs no game.
    /// </summary>
    internal static class FrontWakes
    {
        /// <summary>The setting lieutenant.task-pulls-back (0.3 to 3), for a card that names none.</summary>
        internal static double PullsBack = 0.75;
        /// <summary>The setting lieutenant.task-grown (1.1 to 5): a danger or a host is told again once it has grown to this many times what it was.</summary>
        internal static double Grown = 2;
        /// <summary>The settings lieutenant.task-food-lord (0 to 10) and lieutenant.task-food-place (0 to 20): food runs out with so many days left for a lord, and for a place of ours under siege (as in the realm's report).</summary>
        internal static double LordFood = 2, PlaceFood = 3;

        public static List<FrontNews> Of(FrontView now, FrontView before, IEnumerable<Trigger> triggers, FrontCard card)
        {
            var news = new List<FrontNews>();
            if (now == null) return news;
            void Tell(string kind, string text, string lord = null, string place = null, bool danger = false) =>
                news.Add(new FrontNews { Hours = now.Hours, Kind = kind, Text = text, Lord = lord, Place = place, Danger = danger });
            double limit = card != null && card.PullBack > 0 ? card.PullBack : PullsBack;
            Fights(now, before, Tell);
            Limits(now, before, limit, Tell);
            Places(now, before, card, Tell);
            HostsNear(now, before, Tell);
            LordsLost(now, before, Tell);
            Orders(now, triggers, card, news);
            return news.OrderBy(n => n.Danger ? 0 : 1).ToList();
        }

        private delegate void Say(string kind, string text, string lord = null, string place = null, bool danger = false);

        // ---------- those who stand together ----------

        /// <summary>Whom a lord stands with: his camp, his army, those in the same battle, or nobody.</summary>
        internal static string With(FrontView.Lord l) => l.Besieging != null ? "camp " + l.Besieging : l.Army != null ? "army " + l.Army : l.InBattle && l.Battle != null ? "battle " + l.Battle : "lord " + l.Id;

        /// <summary>
        /// The lords of the hour before whose news a group goes on from: those of the same camp, army or battle then, and for a lord by himself he alone, wherever he stood (one who leaves a camp
        /// in danger takes the danger with him, it isn't a new one; those who meet in a camp or an army are a new one).
        /// </summary>
        internal static List<FrontView.Lord> Earlier(FrontView before, FrontView.Lord one)
        {
            if (before == null) return new List<FrontView.Lord>();
            string with = With(one);
            List<FrontView.Lord> same = before.Lords.Where(l => With(l) == with).ToList();
            return same.Count > 0 || !with.StartsWith("lord ", StringComparison.Ordinal) ? same : before.Lords.Where(l => l.Id == one.Id).ToList();
        }

        /// <summary>The lords of a view by whom they stand with, the strongest of each first; prisoners and those without a party left out.</summary>
        private static IEnumerable<List<FrontView.Lord>> Groups(FrontView v) =>
            v.Lords.Where(l => !Lost(l)).GroupBy(With).Select(g => g.OrderByDescending(l => l.Men).ToList());

        // one whom nothing calls a leader, but who is in a fight, besieges or has strength, leads: a view made by hand may leave it out
        private static bool Lost(FrontView.Lord l) => l.Prisoner || (!l.Leads && !l.InBattle && l.Besieging == null && l.Strength <= 0);

        private static string Name(FrontView.Lord l) => l.Name ?? l.Id;
        private static string PlaceName(FrontView v, string id) => v.Places.FirstOrDefault(p => p.Id == id)?.Name ?? id;

        /// <summary>"Halbarad", "Halbarad and Elrohir", "Halbarad and 4 more lords of the task".</summary>
        private static string Names(List<FrontView.Lord> g) => Name(g[0]) + (g.Count == 1 ? "" : g.Count == 2 ? " and " + Name(g[1]) : " and " + (g.Count - 1) + " more lords of the task");

        /// <summary>A group in words: its lords, with their camp or the army they march in.</summary>
        private static string Words(FrontView v, List<FrontView.Lord> g) =>
            g[0].Besieging != null ? "the siege camp at " + PlaceName(v, g[0].Besieging) + " (" + Names(g) + ")" : g[0].Army != null ? "the army of " + Names(g) : Names(g);

        private static string Upper(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);

        // ---------- fights, and the limit for pulling back ----------

        private static void Fights(FrontView now, FrontView before, Say tell)
        {
            foreach (List<FrontView.Lord> all in Groups(now))
            {
                List<FrontView.Lord> g = all.Where(l => l.InBattle).ToList();
                if (g.Count == 0) continue;
                // a battle that was over and another one begun within the hour is a new one, though the same lords fight it
                List<FrontView.Lord> earlier = Earlier(before, g[0]).Where(l => l.InBattle && (l.Battle == null || g.Any(x => x.Battle == null || x.Battle == l.Battle))).ToList();
                FrontView.Lord one = g[0];
                bool camp = one.Besieging != null || one.Army != null, together = camp || all.Count == 1;
                string side = ": strength " + N(camp ? one.Strength : g.Sum(l => l.Strength)) + ".";
                if (g.Any(l => l.Attacked != false) && !earlier.Any(l => l.Attacked != false)) tell("battle", Upper(Words(now, all)) + (together ? " is attacked" : " are attacked") + side, one.Id, one.Besieging, true);
                else if (before != null && earlier.Count == 0 && g.Any(l => !l.Small)) tell("battle", Upper(Words(now, all)) + (together ? " has begun a fight" : " have begun a fight") + side, one.Id, one.Besieging);
            }
            if (before == null) return;
            // a fight is over when nobody of those who were in it is in one any more; one of whom nobody is left says itself in the news of its lords
            foreach (List<FrontView.Lord> was in before.Lords.Where(l => l.InBattle).GroupBy(With).Select(g => g.ToList()))
            {
                if (was.All(l => l.Small)) continue;
                List<FrontView.Lord> now2 = now.Lords.Where(l => was.Any(x => x.Id == l.Id)).ToList(), left = now2.Where(l => !Lost(l)).OrderByDescending(l => l.Men).ToList();
                if (left.Count == 0 || now2.Any(l => l.InBattle)) continue;
                tell("battle", "The fight of " + Names(left) + " is over: " + N(left.Sum(l => l.Men)) + " men left of the " + N(was.Sum(l => l.Men)) + " an hour ago.", left[0].Id, was[0].Besieging);
            }
        }

        /// <summary>The enemies who could be at him within a day against his strength and those beside him.</summary>
        private static double Share(FrontView.Lord l) => l.Near <= 0 ? 0 : Side(l) > 0 ? l.Near / Side(l) : double.PositiveInfinity;
        private static double Side(FrontView.Lord l) => double.IsNaN(l.Side) ? l.Strength : l.Side;

        /// <summary>
        /// The limit is reached: for so many hours running where the reading counts them (orders.limit-hours; one hour alone is often only an enemy who rides by), else in this hour. One behind the
        /// walls of a castle or town of ours has pulled back already; what threatens him there is a siege of it.
        /// </summary>
        private static bool Over(FrontView.Lord l, double limit) => l.Inside == null && l.Near > 0 && (l.Reached >= 0 ? l.Reached >= Safer.LimitHours : Share(l) >= limit - 1e-9);

        private static void Limits(FrontView now, FrontView before, double limit, Say tell)
        {
            foreach (List<FrontView.Lord> g in Groups(now))
            {
                List<FrontView.Lord> over = g.Where(l => Over(l, limit)).ToList();
                if (over.Count == 0) continue;
                FrontView.Lord worst = over.OrderByDescending(Share).First();
                double share = Share(worst), told = double.NaN;
                List<FrontView.Lord> earlier = Earlier(before, g[0]).Where(l => Over(l, limit)).ToList();
                if (earlier.Count > 0)
                {
                    // out of a camp or an army that was told of already: his own share is another number, so he goes on from the one he has now
                    bool apart = With(earlier[0]) != With(g[0]);
                    told = apart ? share : earlier.Max(l => double.IsNaN(l.Told) ? Share(l) : l.Told);
                }
                bool rings = double.IsNaN(told) || (!double.IsInfinity(told) && share >= told * Grown - 1e-9);
                foreach (FrontView.Lord l in over) l.Told = rings ? share : told;
                if (!rings) continue;
                tell("limit", "Enemies of strength " + N(worst.Near) + (worst.NearLords > 0 ? " (" + worst.NearLords + " lords, " + N(worst.NearMen) + " men)" : "") + " could be at " + Words(now, g)
                              + " within a day, against strength " + N(Side(worst)) + " of ours: " + (double.IsInfinity(share) ? "nobody" : Two(share) + " of it") + ", and the limit for pulling back is " + Two(limit)
                              + (double.IsNaN(told) ? "." : ". That is twice what it was when it was told last."), worst.Id, worst.Besieging, true);
            }
        }

        // ---------- places, hosts, lords, food ----------

        private static void Places(FrontView now, FrontView before, FrontCard card, Say tell)
        {
            foreach (FrontView.Place p in now.Places)
            {
                FrontView.Place b = before?.Places.FirstOrDefault(x => x.Id == p.Id);
                string name = p.Name ?? p.Id;
                bool held = card?.Hold != null && card.Hold.Contains(p.Id), theirs = p.Besieged && !p.BesiegedByUs;
                bool same = b != null && b.Besieged && p.Besieged && b.BesiegedByUs == p.BesiegedByUs;   // the siege that stood there an hour ago
                if (theirs && held && !same) tell("siege", name + ", which the task holds, is besieged.", null, p.Id, true);
                if (b == null) continue;
                if (b.Besieged && !same)
                {
                    bool changed = b.Ours != p.Ours;
                    tell("siege", (b.BesiegedByUs ? "Our siege of " : "The siege of ") + name + " is over" + (changed ? "" : p.Ours ? ", and it is still ours" : ", and it is still theirs") + ".", null, p.Id);
                }
                if (p.Besieged && !same && !(theirs && held)) tell("siege", p.BesiegedByUs ? "Our side lays siege to " + name + "." : name + " is besieged.", null, p.Id);
                if (b.Ours != p.Ours) tell("place", p.Ours ? name + " is ours now." : name + " is lost: it isn't ours any more.", null, p.Id);
                if (p.Ours && p.Besieged && Hunger(p.FoodDays, PlaceFood) > (b.Besieged ? Hunger(b.FoodDays, PlaceFood) : 0))
                    tell("food", p.FoodDays <= 0 ? "The food in " + name + " has run out." : "The food in " + name + " runs out: it lasts about " + Days(p.FoodDays) + " under this siege.", null, p.Id);
            }
        }

        /// <summary>0: enough; 1: it runs out; 2: none is left.</summary>
        private static int Hunger(double days, double low) => days <= 0 ? 2 : days <= low ? 1 : 0;

        private static void HostsNear(FrontView now, FrontView before, Say tell)
        {
            // out of sight or gone apart, nobody can say which
            foreach (FrontView.Host b in before?.Hosts ?? new List<FrontView.Host>())
                if (!now.Hosts.Any(h => Same(h, b)))
                    tell("host", "The enemy host near " + (b.PlaceName ?? (b.Place == null ? "the front" : PlaceName(before, b.Place))) + " has broken up, or isn't seen together near the front any more.", null, b.Place);
            foreach (FrontView.Host h in now.Hosts)
            {
                FrontView.Host b = before?.Hosts.FirstOrDefault(x => Same(x, h));
                double size = Size(h), told = b == null ? double.NaN : double.IsNaN(b.Told) ? Size(b) : b.Told;
                bool rings = double.IsNaN(told) || size >= told * Grown - 1e-9;
                h.Told = rings ? size : told;
                if (!rings || before == null) continue;
                tell("host", "An enemy host " + (b == null ? "gathers" : "has grown to twice what it was,") + " near " + (h.PlaceName ?? (h.Place == null ? "the front" : PlaceName(now, h.Place))) + ": " + (h.Lords.Count > 0 ? h.Lords.Count + " lords, " : "")
                             + N(h.Men) + " men, strength " + N(h.Strength) + ".", null, h.Place);
            }
        }

        private static double Size(FrontView.Host h) => h.Strength > 0 ? h.Strength : h.Men;

        internal static bool Same(FrontView.Host a, FrontView.Host b) =>
            a.Id.HasValue && b.Id.HasValue ? a.Id == b.Id : a.Lords.Count > 0 && b.Lords.Count > 0 ? a.Lords.Intersect(b.Lords).Any() : a.Place == b.Place;

        private static void LordsLost(FrontView now, FrontView before, Say tell)
        {
            foreach (FrontView.Lord l in now.Lords)
            {
                FrontView.Lord b = before?.Lords.FirstOrDefault(x => x.Id == l.Id);
                if (b == null) continue;
                if (l.Prisoner && !b.Prisoner) tell("lord", Name(l) + " was taken prisoner" + Had(b) + ".", l.Id, b.Besieging);
                else if (!l.Leads && b.Leads && !l.Prisoner) tell("lord", Name(l) + " has no party any more" + Had(b) + ".", l.Id, b.Besieging);
                if (!Lost(l) && Hunger(l.FoodDays, LordFood) > Hunger(b.FoodDays, LordFood))
                    tell("food", l.FoodDays <= 0 ? Name(l) + "'s food has run out." : Name(l) + "'s food runs out: it lasts " + Days(l.FoodDays) + ".", l.Id, l.Besieging);
            }
        }

        // ---------- what the orders say ----------

        /// <summary>An order that is over, that failed or can't go on, among the lines the wake rules have no finer kind for.</summary>
        private static readonly Regex Ends = new Regex(@"\border could not be (?:carried|given)|\bnext order (?:was refused|does not start)|\border (?:is over|was broken off|was refused)|\bso .+? (?:is over|stopped|gives? up|does not|did not|could not|rests there no longer)"
                                                       + @"|\bgives? up\b|\bgave up\b|\bbroke (?:off|up)\b|\bhas fallen\b|\bis lost\b|\bis taken\b|\bno longer\b|\bwas broken\b|\blifted the siege\b|\bis held in a raid\b", RegexOptions.Compiled | RegexOptions.CultureInvariant);

        /// <summary>"order" for a line of an order that ended, failed or didn't begin, "decision" for one that asks for a decision; null for any other.</summary>
        internal static string OrderKind(Trigger t)
        {
            if (t?.Text == null) return null;
            if (t.Kind == "order_ended") return "order";
            if (t.Kind != "tool") return null;
            switch (WakeRules.KindOf(t))
            {
                // the safer orders name their news themselves; that a storm has begun is a fight, which the view shows
                case "relief_asks": return "decision";
                case "pulled_back": case "gather_broken_off": case "not_begun": case "storm_not_begun": case "lord_lost": case "went_home": case "hungry_home": return "order";
                case "storm_decision": return "decision";
                case "siege_relief": return t.Text.Contains("lifts the siege") ? "order" : "decision";   // a relief on its way: stay or go
                case "gave_up": case "target_gone": case "no_hold": case "siege_given_up": case "on_guard": case "stuck": return "order";
                case "army_form": case "siege_note": case "strike_note": case "tool_other": return Ends.IsMatch(t.Text) ? "order" : null;
                default: return null;
            }
        }

        private static void Orders(FrontView now, IEnumerable<Trigger> triggers, FrontCard card, List<FrontNews> news)
        {
            if (triggers == null) return;
            foreach (Trigger t in triggers)
            {
                string kind = OrderKind(t);
                if (kind == null || !Ours(t, now, card, out string lord) || news.Any(n => n.Text == t.Text)) continue;
                news.Add(new FrontNews { Hours = t.Hours, Kind = kind, Text = t.Text, Lord = lord, Place = t.Place });
            }
        }

        /// <summary>Is a line about a lord of the task? By his party; a lord who has none any more is found by his name in the text.</summary>
        private static bool Ours(Trigger t, FrontView now, FrontCard card, out string lord)
        {
            FrontView.Lord l = t.Party == null ? now.Lords.FirstOrDefault(x => x.Name != null && Regex.IsMatch(t.Text, @"(?<![\p{L}\p{M}])" + Regex.Escape(x.Name) + @"(?![\p{L}\p{M}])"))
                                               : now.Lords.FirstOrDefault(x => x.Party == t.Party || x.Id == t.Party || t.Party.StartsWith(x.Id + "_party", StringComparison.Ordinal));
            lord = l?.Id ?? (t.Party != null ? card?.Lords?.FirstOrDefault(x => x == t.Party || t.Party.StartsWith(x + "_party", StringComparison.Ordinal)) : null);
            return lord != null;
        }

        private static string Had(FrontView.Lord b) => b.Men > 0 ? " (" + N(b.Men) + " men an hour ago)" : "";
        private static string N(double v) => Text.N((int)Math.Round(v));
        private static string Two(double v) => v.ToString("0.##", Text.Inv);
        private static string Days(double d) => d < 2 ? "a day or less" : ((int)Math.Floor(d)) + " days";
    }
}
