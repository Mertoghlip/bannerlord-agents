using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using BannerlordAgents.Tools;

namespace BannerlordAgents
{
    /// <summary>One order out of a task, from its answer on, as far as the game has said what became of it (FrontTalk).</summary>
    internal sealed class FrontOrder
    {
        /// <summary>
        /// It waits for the clock; the game took it; the game refused it; it wasn't given, for the front had changed; it waits for my yes; I said yes, and it went the way my lieutenant's own of that kind go;
        /// I said no.
        /// </summary>
        public const string Waits = "waits", Taken = "taken", Refused = "refused", Dropped = "dropped", Asked = "asked", Handed = "handed", Declined = "declined";

        /// <summary>The message of the task whose answer held it, and which of its orders it is.</summary>
        public int Chat, Index;
        /// <summary>The run of the game's side it started (0: none).</summary>
        public int Run;
        /// <summary>The lord it is for, by his id, and the order as I read it.</summary>
        public string Lord, Words;
        public string State = Waits, Why;
        /// <summary>What the card's rules had to say beside it, though they allowed it; null for nothing.</summary>
        public string Note;
        public double Hours;
        /// <summary>A report has named it as given and not begun yet: what the game makes of it is told.</summary>
        public bool Reported;
        /// <summary>As a proposal: its number, which no other of this task has.</summary>
        public int Number;
        /// <summary>I said yes to it, by its number or with the same order written out, in message YesIn of mine.</summary>
        public bool Agreed;
        public int YesIn = -1;
        /// <summary>The order as it goes out, with the card's limit and with ids; and as the task wrote it.</summary>
        public JObject Order, Written;

        public JObject ToJson() => new JObject { ["chat"] = Chat, ["index"] = Index, ["run"] = Run, ["lord"] = Lord, ["words"] = Words, ["state"] = State, ["why"] = Why, ["note"] = Note, ["hours"] = Hours, ["number"] = Number, ["agreed"] = Agreed, ["order"] = Order?.DeepClone(), ["written"] = Written?.DeepClone() };

        public static FrontOrder Read(JObject o) => new FrontOrder
        {
            Chat = (int?)o["chat"] ?? -1, Index = (int?)o["index"] ?? 0, Run = (int?)o["run"] ?? 0, Lord = (string)o["lord"], Words = (string)o["words"] ?? "an order",
            State = (string)o["state"] ?? Taken, Why = (string)o["why"], Note = (string)o["note"], Hours = (double?)o["hours"] ?? 0, Number = (int?)o["number"] ?? 0, Agreed = (bool?)o["agreed"] ?? false,
            Order = o["order"] as JObject, Written = o["written"] as JObject
        };
    }

    /// <summary>
    /// The reports of a front in my lieutenant's hands (Dec 30, unit front-talk, the lieutenant.task-report* entries): when one is due, what the game's side adds to it or says itself when the
    /// answer says nothing, the line in my lieutenant's window, and what a message to the task tells of its lords, its area and its orders. My lieutenant writes the report; what is said of
    /// an order here comes from the game alone, so one that hasn't begun is never called running (lieutenant.task-report-true). No game types: any thread.
    /// </summary>
    internal static class FrontReports
    {
        /// <summary>How many orders or lords a line names before it only counts them.</summary>
        internal const int MostNamed = 6;
        internal const int MostPlaces = 40, MostEnemies = 40;
        /// <summary>How many pieces of news stand under a report of the game's side.</summary>
        internal const int MostRest = 10;
        /// <summary>How many of those on the way to a place a line names before it only counts them.</summary>
        internal const int MostComing = 8;

        // ---------- when a report is due ----------

        /// <summary>
        /// News I am told of at once (lieutenant.task-reports): a fight, a siege, a place won or lost, a host, a lord beaten or taken, an army at its limit, any danger; and what an order itself says
        /// of such a thing, as that it lifts its siege before a relief or that its storm is held back (OrderNews).
        /// </summary>
        internal static bool AtOnce(FrontNews n)
            => n != null && (n.Danger || n.Kind == "battle" || n.Kind == "siege" || n.Kind == "place" || n.Kind == "host" || n.Kind == "lord" || n.Kind == "limit"
                             || (n.Kind == "order" || n.Kind == "decision") && n.Text != null && OrderNews.ReadingOf(new OrderNews.Line { Hours = n.Hours, Kind = "tool", Text = n.Text }).About < OrderNews.Topic.Failed);

        /// <summary>Is a report due with this look: news of that kind, or the card's days since the last one?</summary>
        internal static bool Due(double reportDays, double last, double hours, IEnumerable<FrontNews> news) => news.Any(AtOnce) || (reportDays > 0 && hours - last >= reportDays * 24 - 1e-6);

        // ---------- what I read ----------

        internal static string Count(int n, string one) => n + " " + one + (n == 1 ? "" : "s");

        internal static string Named(IEnumerable<string> names, int most = MostNamed)
        {
            List<string> all = names.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().ToList();
            if (all.Count > most) return string.Join(", ", all.Take(most)) + " and " + (all.Count - most) + " more";
            return all.Count <= 1 ? string.Concat(all) : string.Join(", ", all.Take(all.Count - 1)) + " and " + all[all.Count - 1];
        }

        internal static string Cut(string text, int most)
        {
            string t = (text ?? "").Replace('\r', ' ').Replace('\n', ' ').Trim();
            return t.Length <= most ? t : t.Substring(0, most - 3).TrimEnd() + "...";
        }

        /// <summary>The line in my lieutenant's window (lieutenant.task-seen): how the front stands by its last report, how many lords and men, when it last reported, and a question that waits.</summary>
        internal static string Line(string name, string said, int lords, int men, double reported, string question)
            => name + ": " + (string.IsNullOrWhiteSpace(said) ? "no report yet" : Cut(said, 110)) + " (" + Count(lords, "lord") + ", " + Text.N(men) + " men; " + (double.IsNaN(reported) ? "it hasn't reported yet" : "last report " + Text.When(reported)) + ")"
               + (string.IsNullOrWhiteSpace(question) ? "" : " It asks you: " + Cut(question, 160));

        /// <summary>What the game's side says under a report of the orders that came with it: given and not begun, held back, waiting for my yes. Null for none.</summary>
        internal static List<string> With(IEnumerable<FrontOrder> fresh)
        {
            var lines = new List<string>();
            List<FrontOrder> all = fresh.ToList(), waits = all.Where(o => o.State == FrontOrder.Waits).ToList(), dropped = all.Where(o => o.State == FrontOrder.Dropped).ToList(), asked = all.Where(o => o.State == FrontOrder.Asked).ToList();
            if (waits.Count > 0) lines.Add("Given with this and not begun yet: " + string.Join("; ", waits.Take(MostNamed).Select(o => o.Words)) + (waits.Count > MostNamed ? "; and " + (waits.Count - MostNamed) + " more" : "") + ".");
            if (dropped.Count > 0) lines.Add("Not given: " + string.Join("; ", dropped.Take(MostNamed).Select(o => o.Words + " (" + (o.Why ?? "").TrimEnd('.') + ")")) + (dropped.Count > MostNamed ? "; and " + (dropped.Count - MostNamed) + " more" : "") + ".");
            if (asked.Count > 0) lines.Add("It asks for your yes: " + string.Join("; ", asked.Select(o => (o.Number > 0 ? "proposal " + o.Number + ": " : "") + o.Words + (string.IsNullOrWhiteSpace(o.Why) ? "" : " (" + o.Why.TrimEnd('.') + ")"))) + ".");
            return lines;
        }

        /// <summary>All that has happened, the gravest first: dangers, what is told at once, the rest. A quiet look by itself is nothing that has happened.</summary>
        private static List<FrontNews> Gravest(IEnumerable<FrontNews> news) => news.Where(n => n != null && n.Kind != "quiet").OrderBy(n => n.Danger ? 0 : AtOnce(n) ? 1 : 2).ToList();

        /// <summary>What stands under that report: the news its first line only counts.</summary>
        internal static string Rest(IEnumerable<FrontNews> news)
        {
            List<string> rest = Gravest(news).Skip(1).Select(n => Text.When(n.Hours) + ": " + Cut(n.Text, 300)).ToList();
            return rest.Count == 0 ? null : string.Join("\n", rest.Take(MostRest)) + (rest.Count > MostRest ? "\nAnd " + Count(rest.Count - MostRest, "more piece") + "." : "");
        }

        /// <summary>The report the game's side makes itself when one was due and the answer says nothing, out of all that has happened since the last one: the news, word for word, the gravest first.</summary>
        internal static string Own(IEnumerable<FrontNews> news, int lords, int men)
        {
            List<FrontNews> all = Gravest(news);
            if (all.Count == 0) return "nothing new; " + Count(lords, "lord") + " with " + Text.N(men) + " men go on by their orders.";
            return Cut(all[0].Text, 300) + (all.Count > 1 ? " (and " + Count(all.Count - 1, "more piece") + " of news)" : "");
        }

        /// <summary>How one lord stands at the moment I ask for the task back (AfterTaskBack).</summary>
        internal sealed class Standing
        {
            public string Name;
            /// <summary>The place he besieges, and the place of ours he guards already (null: none).</summary>
            public string Besieges, Guards;
            public bool Fights, NoParty;
        }

        /// <summary>What happens to the lords when I take the task back by the button, said before I click a second time (lieutenant.task-lords-after).</summary>
        internal static string TakingBack(List<Standing> lords)
        {
            var parts = new List<string>();
            List<Standing> here = lords.Where(l => !l.NoParty).ToList(), stay = here.Where(l => l.Guards != null && !l.Fights).ToList(), go = here.Except(stay).ToList();
            foreach (IGrouping<string, Standing> g in go.Where(l => l.Besieges != null).GroupBy(l => l.Besieges)) parts.Add(Named(g.Select(l => l.Name)) + (g.Count() == 1 ? " lifts" : " lift") + " the siege of " + g.Key + ".");
            if (go.Count > 0) parts.Add(Named(go.Select(l => l.Name)) + (go.Count == 1 ? " goes" : " go") + " into the nearest castle or town of ours that would hold, and " + (go.Count == 1 ? "guards" : "guard") + " it.");
            List<Standing> fight = go.Where(l => l.Fights).ToList();
            if (fight.Count > 0) parts.Add(Named(fight.Select(l => l.Name)) + (fight.Count == 1 ? " is" : " are") + " in a fight and " + (fight.Count == 1 ? "goes" : "go") + " after it.");
            foreach (IGrouping<string, Standing> g in stay.GroupBy(l => l.Guards)) parts.Add(Named(g.Select(l => l.Name)) + (g.Count() == 1 ? " stays" : " stay") + " on guard at " + g.Key + ".");
            List<Standing> gone = lords.Where(l => l.NoParty).ToList();
            if (gone.Count > 0) parts.Add(Named(gone.Select(l => l.Name)) + (gone.Count == 1 ? " leads" : " lead") + " no party now.");
            return parts.Count > 0 ? string.Join(" ", parts) : "No lord is left on it.";
        }

        // ---------- what the task reads ----------

        /// <summary>A piece of news as the task reads it.</summary>
        internal static string News(FrontNews n) => (n.Danger ? "DANGER, " : "") + Text.When(n.Hours) + ": " + (n.Text ?? "").Trim();

        /// <summary>What became of an order it gave before, by what the game said (lieutenant.task-report-true). held: the run its lord is on now (0: none).</summary>
        internal static string Became(FrontOrder o, int held) => Came(o, held) + (string.IsNullOrWhiteSpace(o.Note) ? "" : " " + o.Note.Trim().TrimEnd('.') + ".");

        private static string Came(FrontOrder o, int held)
        {
            string from = (o.Agreed ? "your ruler said yes to " : "") + o.Words + " (your answer to #" + o.Chat + ")", why = (o.Why ?? "").Trim().TrimEnd('.');
            switch (o.State)
            {
                case FrontOrder.Waits: return from + ": it still waits for the game's clock, so it hasn't begun.";
                case FrontOrder.Refused: return from + ": REFUSED by the game: " + why + ".";
                case FrontOrder.Dropped: return from + ": NOT GIVEN: " + why + ".";
                case FrontOrder.Declined: return "your ruler said no to " + from + ".";
                case FrontOrder.Handed: return from + ": it went the way of your ruler's own dealings of that kind. What becomes of it is told in your other conversation with your ruler.";
                case FrontOrder.Asked: return from + ": NOT GIVEN; it waits for your ruler's yes" + (why.Length > 0 ? ": " + why : "") + ".";
                default:
                    return from + ": taken by the game" + (o.Run > 0 && held == o.Run ? " and in force. How far he is with it stands with the lord." : o.Run > 0 ? ". It is no longer the order he is on." : ".") + (why.Length > 0 ? " The game said: " + why + "." : "");
            }
        }

        /// <summary>How each lord of the task stands, and by which order, as the realm's own picture of the hour has it (helper's thread). name: a lord's name by his id.</summary>
        internal static List<string> Lords(World w, IEnumerable<string> lords, Func<string, string> name)
        {
            Dictionary<string, string> orders = Runner.ByParty(w);
            var lines = new List<string>();
            foreach (string id in lords)
            {
                PartyRow r = w.S.Parties.FirstOrDefault(p => p.Kind == "lord" && p.Leader == id);
                string who = (r?.Name ?? name(id)) + " [" + id + "]: ";
                if (r == null)
                {
                    CaptiveRow held = w.S.Captives.FirstOrDefault(c => c.Hero == id);
                    lines.Add(who + (held != null ? "a prisoner" + (held.Holding != null ? " in " + w.Name(held.Holding) : held.Party != null ? " of " + w.Name(held.Party) : "") : "leads no party now") + ".");
                    continue;
                }
                var parts = new List<string> { Text.N(r.Men) + " men, strength " + Text.N((int)r.Strength) };
                if (r.FoodDays >= 0) parts.Add("food for " + Count(r.FoodDays, "day"));
                if (r.ArmyLeader == r.Id && r.ArmyMen > r.Men) parts.Add("leads an army of " + Text.N(r.ArmyMen) + " men");
                else if (r.ArmyLeader != null && r.ArmyLeader != r.Id) parts.Add((r.Attached ? "in " : "on his way to ") + w.Name(r.ArmyLeader) + "'s army");
                parts.Add(w.WhereOf(r.Id));
                if (r.Besieging != null) parts.Add("besieging " + w.Name(r.Besieging));
                if (r.InBattle) parts.Add("IN A FIGHT NOW");
                string order = orders.TryGetValue(r.Id, out string o) ? o : null, head = who;
                if (order != null && order.StartsWith(head, StringComparison.Ordinal)) order = order.Substring(head.Length);
                lines.Add(who + string.Join("; ", parts) + ". " + (order != null ? "Order: " + order : r.ArmyLeader != null && r.ArmyLeader != r.Id ? "He goes with that army." : "No order of yours: the game's own AI leads him."));
            }
            return lines;
        }

        /// <summary>The places of the task and the enemies in its area, as the realm knows them (helper's thread). around: how far from a place of the card the area reaches.</summary>
        internal static List<string> Area(World w, FrontCard card, FrontView view, double around)
        {
            var lines = new List<string>();
            List<string> places = card.Hold.Concat(card.Take).Concat(card.Places).Distinct().ToList();
            foreach (string id in places.Take(MostPlaces))
            {
                SettlementRow h = w.Holding(id);
                string what = card.Hold.Contains(id) ? "to hold" : card.Take.Contains(id) ? "may be taken" : "belongs to it";
                if (h == null) { lines.Add(id + " (" + what + "): not on the map."); continue; }
                bool ours = h.Faction == w.Realm;
                var parts = new List<string> { ours ? "ours" : "of " + w.Name(h.Faction) };
                if (World.IsFort(h) && w.SeesInside(h)) parts.Add("garrison " + Text.N(h.Garrison) + ", militia " + Text.N(h.Militia));
                if (h.VillageState != null && h.VillageState != "Normal") parts.Add(h.VillageState.ToLowerInvariant());
                if (h.BesiegedBy != null) parts.Add("BESIEGED by " + w.Name(h.Besieger ?? h.BesiegedBy));
                List<string> guards = w.S.Parties.Where(p => p.Kind == "lord" && p.Faction == w.Realm && p.InSettlement == id).Select(p => p.Name).ToList();
                if (guards.Count > 0) parts.Add("inside: " + Named(guards));
                lines.Add(h.Name + " [" + id + "] (" + h.Kind + ", " + what + "): " + string.Join("; ", parts) + ".");
            }
            if (places.Count > MostPlaces) lines.Add("And " + (places.Count - MostPlaces) + " more places of the card; the report has them.");
            List<SettlementRow> walled = w.S.Settlements.Where(h => h.Faction == w.Realm && World.IsFort(h)).ToList();
            if (walled.Count > 0 && walled.All(w.Besieged)) lines.Add("NONE OF YOUR CASTLES AND TOWNS IS FREE OF A SIEGE: whoever pulls back may go to any of them.");
            lines.AddRange(OnTheWay(w, card.Lords));
            bool Near(PartyRow r) => places.Select(w.Holding).Any(h => h != null && (h.X - r.X) * (h.X - r.X) + (h.Y - r.Y) * (h.Y - r.Y) <= around * around);
            List<PartyRow> foes = w.Enemies.Where(r => r.Kind == "lord" && !r.Attached && w.Visible(r) && Near(r)).OrderByDescending(World.StrengthOf).ToList();
            foreach (PartyRow r in foes.Take(MostEnemies))
                lines.Add("ENEMY " + r.Name + " [" + r.Leader + "]: " + Text.N(w.KnownMen(r.Id) ?? World.MenOf(r)) + " men, strength " + Text.N((int)(w.KnownStrength(r.Id) ?? World.StrengthOf(r))) + "; " + (w.DoingOf(r.Id) ?? "doing nothing known") + "; " + w.WhereOf(r.Id) + ".");
            if (foes.Count > MostEnemies) lines.Add("And " + (foes.Count - MostEnemies) + " weaker enemies in the area; the report has them.");
            if (foes.Count == 0) lines.Add("No enemy lord is in sight in the area.");
            foreach (FrontView.Host h in view?.Hosts ?? new List<FrontView.Host>())
                lines.Add("AN ENEMY HOST GATHERS" + (h.Place != null ? " near " + w.Name(h.Place) + " [" + h.Place + "]" : "") + ": " + Count(h.Lords.Count, "lord") + (h.Men > 0 ? ", " + Text.N(h.Men) + " men" : "") + ", strength " + Text.N((int)h.Strength) + ": " + Named(h.Lords.Select(l => w.Name(l))) + ".");
            return lines;
        }

        /// <summary>
        /// For each place the task's lords besiege, gather at or ride to: who of ours is there, who is on the way and when each arrives, and the strength of all of them together
        /// (lieutenant.task-on-the-way). All of ours bound there count, not only the task's own; an army once.
        /// </summary>
        private static List<string> OnTheWay(World w, IEnumerable<string> lords)
        {
            var his = new HashSet<string>(lords, StringComparer.Ordinal);
            List<PartyRow> ours = w.S.Parties.Where(r => r.Kind == "lord" && w.Own(r)).ToList(), mine = ours.Where(r => r.Leader != null && his.Contains(r.Leader)).ToList();
            var places = new List<string>();
            foreach (PartyRow r in mine)
            {
                PartyRow lead = GoesWith(w, r);
                if (lead.Besieging != null) places.Add(lead.Besieging);
                else if (Rides(lead) is string to) places.Add(to);
            }
            foreach (ToolInstance t in Agents.Serving(w.Realm)?.Tools.Values.ToList() ?? new List<ToolInstance>())
            {
                if (t.Finished || t.Order.At == null) continue;
                HashSet<string> bound = Runner.BoundFor(w, t.Order.At, null);   // not one on his way home, or away to another fight
                List<PartyRow> on = mine.Where(r => (r.Id == t.Order.Party || t.Order.Lords.Contains(r.Id)) && bound.Contains(r.Id)).ToList();
                // one who stands on guard inside the place already rides nowhere
                if (on.Any(r => r.InSettlement != t.Order.At || t.Def?.Name == "gather")) places.Add(t.Order.At);
            }
            return places.Distinct().Select(p => OnTheWay(w, p, ours)).Where(x => x != null).ToList();
        }

        /// <summary>The lord he goes with, on the way to that one's army too; himself when he goes with nobody.</summary>
        private static PartyRow GoesWith(World w, PartyRow r) => r.ArmyLeader != null && r.ArmyLeader != r.Id && w.Party(r.ArmyLeader) is PartyRow lead ? lead : r;

        /// <summary>The place he rides to as the game has it, whatever his order; null for one who only rides about a place.</summary>
        private static string Rides(PartyRow r) => r.Doing == "PatrolAroundPoint" ? null : Views.Toward(r);

        /// <summary>The line of one place; null when nobody of ours is there or bound there.</summary>
        private static string OnTheWay(World w, string place, List<PartyRow> ours)
        {
            if (!w.Locate(place, out float x, out float y, out _, out _)) return null;
            const double close = 6;   // as near as World counts a lord as being at a place (OursAt)
            HashSet<string> bound = Runner.BoundFor(w, place, null);
            bool There(PartyRow r) => r.Besieging == place || r.InSettlement == place || (r.X - x) * (r.X - x) + (r.Y - y) * (r.Y - y) <= close * close;
            bool Bound(PartyRow r) => bound.Contains(r.Id) || r.Besieging == place || Rides(r) == place;
            int Heads(PartyRow r) => 1 + ours.Count(m => m.Attached && m.ArmyLeader == r.Id);
            // an army once, with each of its lords by his name
            List<string> With(PartyRow r) => ours.Where(m => m.Attached && m.ArmyLeader == r.Id).Select(m => m.Name ?? m.Id).ToList();
            string Who(PartyRow r) => (r.Name ?? r.Id) + (Heads(r) > 1 ? " with " + Named(With(r), MostComing) : "");
            var here = new List<PartyRow>();
            var coming = new List<KeyValuePair<PartyRow, double>>();
            var cannot = new List<string>();
            foreach (PartyRow r in ours)
            {
                if (r.Attached) continue;   // counted with his army
                if (There(r)) { here.Add(r); continue; }
                PartyRow lead = GoesWith(w, r);
                if (!Bound(r) && (ReferenceEquals(lead, r) || !There(lead) && !Bound(lead))) continue;
                string why = r.InBattle ? "in a fight" : r.Besieging != null ? "besieging " + w.Name(r.Besieging) : r.InSettlement != null && w.Besieged(w.Holding(r.InSettlement)) ? "shut in at " + w.Name(r.InSettlement) : null;
                double hours = why == null ? w.HoursFor(r, place) : double.NaN;
                if (double.IsNaN(hours)) cannot.Add(Who(r) + " (" + (why ?? "no way there") + ")");
                else coming.Add(new KeyValuePair<PartyRow, double>(r, hours));
            }
            if (here.Count + coming.Count + cannot.Count == 0) return null;
            coming = coming.OrderBy(c => c.Value).ToList();
            string N(double strength) => Text.N((int)Math.Round(strength));
            double there = here.Sum(World.StrengthOf);
            string line = "Ours at " + w.Name(place) + ": " + (here.Count == 0 ? "no lord there now" : Count(here.Sum(Heads), "lord") + " there now (" + Named(here.SelectMany(r => new[] { r.Name ?? r.Id }.Concat(With(r))), MostComing) + "), strength " + N(there)) + ".";
            if (coming.Count > 0)
            {
                List<string> named = coming.Take(MostComing).Select(c => Who(c.Key) + " (" + N(World.StrengthOf(c.Key)) + ", " + GrainGifts.HoursText(c.Value) + ")").ToList();
                int more = coming.Skip(MostComing).Sum(c => Heads(c.Key));
                line += " On the way: " + (more > 0 ? string.Join(", ", named) + " and " + more + " more, the last in " + GrainGifts.HoursText(coming[coming.Count - 1].Value) : Named(named, MostComing)) + "."
                        + " All together strength " + N(there + coming.Sum(c => World.StrengthOf(c.Key))) + ".";
            }
            if (cannot.Count > 0) line += " Bound there, but not counted, for they can't get there now: " + Named(cannot, MostComing) + ".";
            return line;
        }
    }
}
