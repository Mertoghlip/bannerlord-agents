using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Newtonsoft.Json.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Library;

namespace BannerlordAgents
{
    /// <summary>
    /// Gold from my own purse (Dec 24: my lieutenant can make gifts from my clan's treasury to other clans in my realm). A clan's gold is its leader's purse, so my clan's is mine, and
    /// the gift order (Orders.GiftOrder) takes from me for nobody. A gift of mine is paid here instead, and only for an order out of my lieutenant's own answer to words I typed: Carry
    /// hands each in (Agree), and the order itself is the key, good for one payment. So no realm's agent has one, mine included, nor a next order (then), the console, an answer to a
    /// number never sent, or one to the lieutenant's watches or to words left in a file, which only proposes. What replaces what, and what is refused for being given twice, is
    /// GoldBook's. Gold set aside for building at my castles and towns (Dec 25) comes from the same purse and goes the same way (SetAside), always said as the whole amount that is to
    /// lie there. Game's thread.
    /// </summary>
    internal static class LieutenantGold
    {
        /// <summary>How the lieutenant names me as the giver ("lord"); my own id does as well.</summary>
        public const string Giver = "ruler";

        internal static readonly GoldBook Book = new GoldBook();
        private static string _note;

        /// <summary>At a load: what was agreed to in the game that is left is not paid in this one, whatever still comes through the queue.</summary>
        public static void Reset()
        {
            Book.Clear();
            _note = null;
        }

        internal static string Plain(string id) => (id ?? "").Trim().Trim('[', ']').Trim();

        private static bool FromMe(string verb, string lord) => string.Equals((verb ?? "").Trim(), "gift", StringComparison.OrdinalIgnoreCase) && IsMe(lord);

        /// <summary>Does an order name me as the giver? For my gold and my grain alike (LieutenantGrain).</summary>
        internal static bool IsMe(string lord)
        {
            string w = Plain(lord);
            return string.Equals(w, Giver, StringComparison.OrdinalIgnoreCase) || (w.Length > 0 && IsMyId(w));
        }

        /// <summary>Apart from FromMe, so that an answer without a gift can be carried out where the game's types are not (the smoke test).</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool IsMyId(string id) => Campaign.Current != null && string.Equals(id, Hero.MainHero?.StringId, StringComparison.OrdinalIgnoreCase);

        private static string Str(JToken t) => t is JValue v && v.Type != JTokenType.Null ? v.ToString() : null;

        /// <summary>
        /// An answer to words left in a file for this load (at-next-load.txt), alone or among those it answers: they are sent as mine, but I did not type them, so what it would give of my
        /// gold joins what it proposes and waits for my yes.
        /// </summary>
        public static void OnlyPropose(int chat, bool carry, ref JArray orders, ref JArray propose)
        {
            if (!carry || orders == null || !Book.OnlyProposes(chat)) return;
            var given = new JArray();
            var mine = new JArray();
            foreach (JToken t in orders)
            {
                JObject o = t as JObject;
                if (o != null && FromMe(Str(o["do"]), Str(o["lord"]))) mine.Add(o.DeepClone());
                else if (o != null && ForBuilding(Str(o["do"])) && Garrisons.Projects.Takes(o))
                {
                    // the gold alone waits for my yes; what the order says about the buildings is given
                    mine.Add(Garrisons.Projects.GoldOf(o));
                    if (Garrisons.Projects.WithoutGold(o) is JObject rest) given.Add(rest);
                }
                else given.Add(t.DeepClone());
            }
            if (mine.Count == 0) return;
            foreach (JToken t in propose ?? new JArray()) mine.Add(t.DeepClone());
            orders = given;
            propose = mine;
        }

        private static bool ForBuilding(string verb) => string.Equals((verb ?? "").Trim(), "projects", StringComparison.OrdinalIgnoreCase);

        /// <summary>An answer's gifts of mine, agreed to in my words. late: the answer to later words of mine was taken before it.</summary>
        public static void Agree(int chat, bool late, List<AgentChannel.AgentOrder> orders, string realm)
        {
            List<GoldBook.Gift> mine = orders.Where(o => FromMe(o.Do, o.Lord)).Select(o => new GoldBook.Gift
            {
                Order = o, Target = Plain(o.Target ?? o.At), Wanted = o.Settings.TryGetValue("amount", out double amount) ? amount : double.NaN,
                Keep = KeepOf(o)
            }).Concat(orders.Where(o => ForBuilding(o.Do) && Garrisons.Projects.Whole(o.Raw).HasValue).Select(o => new GoldBook.Gift
            {
                Order = o, Building = true, Target = Plain(o.At ?? Str(o.Raw["holding"])), Wanted = Garrisons.Projects.Whole(o.Raw).Value, Keep = KeepOf(o)
            })).ToList();
            if (mine.Count > 0) Agree(chat, late, mine, realm);
        }

        private static double KeepOf(AgentChannel.AgentOrder o) => o.Settings.TryGetValue("keep", out double keep) && !double.IsNaN(keep) ? Math.Max(0, keep) : Tools.ToolDef.GiftKeep;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Agree(int chat, bool late, List<GoldBook.Gift> mine, string realmId)
        {
            Kingdom realm = Bridge.SeatOf(realmId);
            Book.Agree(chat, late, mine, g => Find(g, realm));
            // told at once, while the clock may still stand: what will not be made, taken back or changed, before anything is paid
            foreach (GoldBook.Gift g in mine)
            {
                if (g.Refusal != null) NotMade(g);
                else if (g.Building)
                {
                    if (g.InPlaceOf != null && g.InPlaceOf.Wanted != g.Wanted) Ui.Say("Your lieutenant changed the gold for building at " + g.Name + " from " + N(g.InPlaceOf.Wanted) + " to " + N(g.Wanted) + ".", Colors.Yellow);
                }
                else if (g.Withdraws) Ui.Say("Your lieutenant took back the gift of " + N(g.InPlaceOf.Amount) + " to " + g.Name + " before it was paid.", Colors.Yellow);
                else if (g.InPlaceOf != null && g.InPlaceOf.Amount != g.Amount) Ui.Say("Your lieutenant changed the gift to " + g.Name + " from " + N(g.InPlaceOf.Amount) + " to " + N(g.Amount) + ".", Colors.Yellow);
            }
        }

        /// <summary>Said in the game's own message log, once a reason in an answer: the lieutenant's window holds my words and its answers only. A gift another took the place of is no news.</summary>
        private static void NotMade(GoldBook.Gift g)
        {
            if (g.Replaced || !g.Of.TellRuler(g.Refusal)) return;
            // one reason for several, as when the purse can't pay an answer's gifts and its gold for building together: each is named in the one line
            List<GoldBook.Gift> all = g.Of.Gifts.Where(x => !x.Replaced && !x.Withdraws && x.Refusal == g.Refusal).ToList();
            if (all.Count > 1)
            {
                List<string> what = all.Where(x => !x.Building).Select(x => "gave nothing to " + To(x) + (x.Wanted >= 1 ? " (" + N(x.Amount) + " asked)" : "")).Concat(all.Where(x => x.Building).Select(x => "set aside no gold for building at " + To(x))).Distinct().ToList();
                Ui.Say("Your lieutenant " + Text.List(what) + ": " + g.Refusal + ".", Colors.Red);
                return;
            }
            if (g.Building) { Ui.Say("Your lieutenant set aside no gold for building at " + To(g) + ": " + g.Refusal + ".", Colors.Red); return; }
            Ui.Say("Your lieutenant's gift" + (g.Wanted >= 1 ? " of " + N(g.Amount) : "") + " to " + To(g) + (g.Withdraws ? " was not taken back: " : " was not made: ") + g.Refusal + ".", Colors.Red);
        }

        /// <summary>Is this order one the lieutenant's answer handed in, and not carried out yet?</summary>
        public static bool Holds(AgentChannel.AgentOrder a) => Book.Of(a) != null;

        /// <summary>Did a newer answer take this gift's place? It is refused then, but nothing went wrong.</summary>
        public static bool Changed(AgentChannel.AgentOrder a) => Book.WasReplaced(a);

        /// <summary>The order has had its turn: if it was refused before it came here (its realm no longer under watch, say), its gift waits no more.</summary>
        public static void Over(AgentChannel.AgentOrder a)
        {
            if (Book.Of(a) is GoldBook.Gift g) Book.Settle(g, false, Diag.Hours);
        }

        /// <summary>The gift, paid or refused, or the one it takes back, with the receipt's words.</summary>
        public static string Give(AgentChannel.AgentOrder a, Kingdom realm, ref string status)
        {
            GoldBook.Gift g = Book.Of(a);
            Hero me = Hero.MainHero;
            double now = CampaignTime.Now.ToHours;
            string mode = Agents.Of(realm.StringId)?.Config.Mode ?? Settings.Agent;
            if (mode != "live" && mode != "shadow") g.Refuse("the lieutenant gives no orders in this game");
            else if (me.MapFaction != realm) g.Refuse("the purse is not of this realm");
            Book.Turn(g, me.Gold, now, x => Find(x, realm));
            if (g.Refusal == null && !g.Withdraws && g.Hero == null) g.Refuse("there is nobody to give it to");   // the game takes the giver's gold all the same
            if (g.Refusal == null && mode == "shadow")
            {
                Book.Settle(g, false, now);
                status = "checked";
                return "valid: your ruler would " + (g.Withdraws ? "take back the gift to " : "give " + N(g.Amount) + " to ") + Who(g) + " (shadow mode: not carried out)";
            }
            if (g.Refusal == null && !g.Withdraws)
            {
                // written down as paid before the gold moves: something else that listens to the payment can fail after it, and a gift paid must never read as refused
                Book.Settle(g, true, now);
                int had = me.Gold;
                try { GiveGoldAction.ApplyBetweenCharacters(me, (Hero)g.Hero, (int)g.Amount, true); }
                catch (Exception e)
                {
                    Diag.Error("paying a gift from the ruler's purse", e);
                    if (me.Gold == had) g.Refuse("the game could not pay it (" + e.Message.TrimEnd('.') + ")");
                }
            }
            if (g.Refusal != null || g.Withdraws) Book.Settle(g, false, now);
            Diag.Event("order", "gift from the ruler's purse", new
            {
                chat = g.Of.Chat, seen = g.Of.Seen, getter = g.To ?? g.Target, clan = g.Clan, amount = g.Wanted, keep = g.Keep, paid = g.Paid, reason = g.Refusal, in_place_of = g.InPlaceOf?.Of.Chat, gold = me.Gold
            });
            Diag.Count(g.Paid ? "order:gift from the ruler" : g.Refusal != null ? "order:gift from the ruler refused" : "order:gift from the ruler taken back");
            if (g.Refusal != null)
            {
                NotMade(g);
                return (g.Withdraws ? "the gift from your ruler's purse to " + To(g) + " was not taken back: " : "no gold left your ruler's purse for " + To(g) + (g.Wanted >= 1 ? " (" + N(g.Amount) + " asked)" : "") + ": ")
                       + g.Refusal + (g.Advice != null ? ". " + g.Advice : "");
            }
            status = "applied";
            if (g.Withdraws) return "the gift of " + N(g.InPlaceOf.Amount) + " to " + Who(g) + ", from your answer to message #" + g.InPlaceOf.Of.Chat + ", was taken back before it was paid: it moved no gold";
            var getter = (Hero)g.Hero;
            Ui.Say("Your lieutenant gave " + N(g.Amount) + " of your gold to " + g.Name + " (" + g.ClanName + "). You have " + N(me.Gold) + " left.", Colors.Yellow);
            return "your ruler gave " + N(g.Amount) + " to " + Who(g) + ": " + g.Name + " now has " + N(getter.Gold) + ", and " + N(me.Gold) + " is left in your ruler's purse"
                   + (g.InPlaceOf != null ? ". This was in place of the " + N(g.InPlaceOf.Amount) + " of your answer to message #" + g.InPlaceOf.Of.Chat + ", which was not paid" : "")
                   + (a.Then != null ? ". A gift from the ruler's purse takes no next order (then): it was not given" : "");
        }

        /// <summary>
        /// The gold an order of the building projects sets aside at a holding of my clan (Dec 25). Always the whole amount that is to lie there: the same order carried out twice takes it
        /// once, and a smaller one gives back what is not spent yet. More than lies there now is taken from my purse only for an order my lieutenant's answer handed in, weighed with that
        /// answer's gifts. False when no gold was moved for a reason, which said then holds; else what was done.
        /// </summary>
        public static bool SetAside(AgentChannel.AgentOrder a, Settlement s, bool shadow, out string said)
        {
            Town t = s.Town;
            int lies = t.BoostBuildingProcess;
            double? whole = Garrisons.Projects.Whole(a.Raw);
            if (whole == null)
            {
                said = "gold for building is said as the whole amount that is to lie there (\"reserve\"), not as what is added or taken out. " + N(lies) + " lies there now, so with this order it would be "
                       + N(Math.Max(0, lies + Garrisons.Projects.Added(a.Raw)));
                return false;
            }
            Hero me = Hero.MainHero;
            double now = CampaignTime.Now.ToHours;
            GoldBook.Gift g = Book.Of(a);
            if (g != null) Book.Turn(g, me.Gold, now, x => Find(x, s.MapFaction as Kingdom));
            else { said = "gold for building is moved only by the lieutenant's own answer to its ruler's words, into the holding or out of it"; return false; }
            if (g?.Refusal != null)
            {
                Book.Settle(g, false, now);
                Told(g, "refused");
                NotMade(g);
                said = g.Refusal + (g.Advice != null ? ". " + g.Advice : "");
                return false;
            }
            int to = (int)Math.Round(whole.Value), more = to - lies;
            if (shadow)
            {
                if (g != null) Book.Settle(g, false, now);
                said = "gold for building " + N(lies) + " to " + N(to);
                return true;
            }
            if (more != 0)
            {
                int had = me.Gold;
                if (g != null) Book.Settle(g, true, now);   // before it moves, as a gift is
                try { Helpers.BuildingHelper.BoostBuildingProcessWithGold(to, t); }
                catch (Exception e)
                {
                    // the game moves the gold first and writes down what lies there after: something else that listens to the payment can fail between the two
                    Diag.Error("setting gold aside for building", e);
                    if (t.BoostBuildingProcess == lies) t.BoostBuildingProcess = lies + had - me.Gold;
                    if (t.BoostBuildingProcess == lies)
                    {
                        g?.Refuse("the game could not move it (" + e.Message.TrimEnd('.') + ")");
                        if (g != null) Book.Settle(g, false, now);
                        said = "the game could not move it (" + e.Message.TrimEnd('.') + ")";
                        return false;
                    }
                }
                Ui.Say("Your lieutenant " + (more > 0 ? "set aside " + N(more) + " of your gold for building at " : "took back " + N(-more) + " of the gold for building at ") + Names.Settlement(s) + ": " + N(to) + " lies there. You have "
                       + N(me.Gold) + " left.", Colors.Yellow);
            }
            else if (g != null) Book.Settle(g, false, now);
            if (g != null) Told(g, more > 0 ? "set aside" : more < 0 ? "taken back" : "as it was");
            said = "gold for building " + (more == 0 ? "stays at " + N(to) : N(lies) + " to " + N(to) + (more > 0 ? " (" + N(more) + " from your ruler's purse, which holds " : " (" + N(-more) + " back to your ruler's purse, which holds ") + N(me.Gold) + " now)");
            return true;
        }

        private static void Told(GoldBook.Gift g, string how)
        {
            Diag.Event("order", "gold for building", new { chat = g.Of.Chat, holding = g.To ?? g.Target, whole = g.Wanted, keep = g.Keep, how, reason = g.Refusal, gold = Hero.MainHero.Gold });
            Diag.Count("order:gold for building " + how);
        }

        /// <summary>What lies for building at each of my clan's castles and towns, for the lieutenant's next message (null: nothing anywhere).</summary>
        public static string BuildingWords()
        {
            List<string> all = Clan.PlayerClan.Fiefs.Where(t => t.BoostBuildingProcess > 0).Select(t => Names.Settlement(t.Settlement) + " [" + t.Settlement.StringId + "] " + N(t.BoostBuildingProcess)).ToList();
            return all.Count > 0 ? string.Join("; ", all) : null;
        }

        /// <summary>The holding an amount for building is for; null when gold can lie there, else why not.</summary>
        private static string FindHolding(GoldBook.Gift g, Kingdom realm)
        {
            Settlement s = Garrisons.GarrisonOrders.Holding((AgentChannel.AgentOrder)g.Order, ((AgentChannel.AgentOrder)g.Order).Raw, realm, out string error);
            if (s == null) return (error ?? "no such holding").TrimEnd('.');
            g.To = g.Clan = "holding " + s.StringId;
            g.Name = Names.Settlement(s);
            g.ClanName = g.Name + " [" + s.StringId + "]";
            g.Lies = s.Town.BoostBuildingProcess;
            if (!Garrisons.GarrisonKeeper.IsOwnClan(s)) return g.Name + " is not the ruler's own clan's";
            return g.Wanted >= 0 ? null : "less than nothing cannot lie there";
        }

        /// <summary>Who gets the gold; null when it can go to him, else why not. By his id or his whole name only: a part of a name that fits one lord today can mean another.</summary>
        private static string Find(GoldBook.Gift g, Kingdom realm)
        {
            if (g.Building) return FindHolding(g, realm);
            if (g.Target.Length == 0) return "the order needs \"target\", the leader of the clan that gets the gold (YOUR PURSE in the report has each clan's), and \"amount\"";
            if (realm == null) return "the realm is no longer under watch";
            Hero h = Named(g.Target, realm, "gold", out string nobody);
            if (h == null) return nobody;
            if (!h.IsAlive || h.MapFaction != realm) return Names.Hero(h) + (h.IsAlive ? " is not of this realm" : " is dead");
            g.Hero = h;
            g.To = h.StringId;
            g.Name = Names.Hero(h);
            g.Clan = h.Clan?.StringId;
            g.ClanName = h.Clan != null ? Names.Faction(h.Clan) : "no clan";
            g.Leads = h.Clan != null && h.Clan.Leader == h;
            if (h == Hero.MainHero) return "it cannot go back to the giver";
            if (h.Clan == null || h.Clan == Clan.PlayerClan) return "this gold goes to the other clans of the realm, and " + g.Name + " is of " + (h.Clan == null ? "none" : "the giver's own");
            if (!g.Withdraws && !(g.Wanted >= 1)) return "the order needs \"amount\": how many denars to give";
            return null;
        }

        /// <summary>The lord an order means, by his id or his whole name; null, and who it could be, when it is neither. thing: what he is to get, gold or grain.</summary>
        internal static Hero Named(string target, Kingdom realm, string thing, out string nobody)
        {
            nobody = null;
            Hero h = Hero.Find(target);
            if (h != null) return h;
            string q = Text.Plain(target);
            List<Hero> all = realm.Clans.SelectMany(c => c.Heroes).Where(x => x != null && x.IsAlive).Distinct().ToList(), whole = all.Where(x => Text.Plain(Names.Hero(x)) == q).ToList();
            if (whole.Count == 1) return whole[0];
            List<Hero> part = whole.Count > 0 ? whole : all.Where(x => Text.Plain(Names.Hero(x)).Contains(q)).ToList();
            nobody = part.Count == 0 ? "nobody living in the realm is called " + target
                   : (whole.Count > 1 ? "several lords are called " + target : "no lord's whole name is " + target + ", and " + thing + " goes only by an id or a whole name") + ": "
                     + string.Join(", ", part.Take(8).Select(x => Names.Hero(x) + " [" + x.StringId + "]" + (x.Clan != null ? " of " + Names.Faction(x.Clan) : ""))) + (part.Count > 8 ? " and " + (part.Count - 8) + " more" : "");
            return null;
        }

        private static string N(double n) => n.ToString("N0", Text.Inv);
        private static string To(GoldBook.Gift g) => g.Name ?? (g.Target.Length > 0 ? g.Target : "nobody named");
        private static string Who(GoldBook.Gift g) => g.Name + " [" + g.To + "], " + (g.Leads ? "leader of " : "of ") + g.ClanName;

        /// <summary>What a gift paid leaves in the conversation of the save, beside its words: whom, which clan, how much (null: this order paid nothing).</summary>
        public static JObject Paid(AgentChannel.AgentOrder a)
            => Book.PaidBy(a) is GoldBook.Gift g ? new JObject { ["to"] = g.To, ["name"] = g.Name, ["clan"] = g.Clan, ["clan_name"] = g.ClanName, ["amount"] = g.Amount } : null;

        /// <summary>The gifts agreed to that still wait for the clock, for the lieutenant's next message (null: none).</summary>
        public static string WaitingWords()
        {
            List<string> all = Book.Standing.Where(g => !g.Building).Select(g => N(g.Amount) + " to " + g.Name + " [" + g.To + "]").Concat(Book.Standing.Where(g => g.Building).Select(g => "gold for building at " + g.ClanName + " to " + N(g.Wanted))).ToList();
            return all.Count > 0 ? string.Join("; ", all) : null;
        }

        /// <summary>A proposal's or an answer's line for a gift from my purse (null: it is another order).</summary>
        public static string Words(JObject o)
        {
            if (!FromMe(Str(o["do"]), Str(o["lord"]))) return null;
            JToken Setting(string key) => o[key] ?? (o["settings"] as JObject)?[key];
            double? Number(JToken t) => t != null && (t.Type == JTokenType.Integer || t.Type == JTokenType.Float) ? (double)t : (double?)null;
            string to = Plain(Str(o["target"]) ?? Str(o["at"]));
            Hero h = to.Length > 0 && Campaign.Current != null ? Hero.Find(to) : null;
            string whom = h != null ? Names.Hero(h) + (h.Clan != null ? " (" + Names.Faction(h.Clan) + ")" : "") : to;
            double? amount = Number(Setting("amount"));
            if (amount == 0) return "Take back the gift of gold to " + whom + " that is not paid yet";
            return (amount != null ? N(amount.Value) : "An unnamed amount of") + " gold from your own purse to " + whom + ", keeping at least " + N(Number(Setting("keep")) ?? Tools.ToolDef.GiftKeep);
        }

        // ---------- a save made with orders still waiting ----------

        /// <summary>
        /// The save loaded was made while orders of these answers still waited (Lieutenant.NotInSave). Gifts go first of an answer's orders, so theirs may well have been paid before the
        /// save, and the lieutenant is told only how many orders are gone: on Nov 13 the clock ran for a second, the gold was given, and 78 of the answer's 85 orders were not in the
        /// save. So it is told which gold was paid, and the same gift again is refused once.
        /// </summary>
        public static void BeforeSave(IEnumerable<JObject> conversation, ICollection<int> answers)
        {
            List<GoldBook.Gift> paid = Book.FromSave(conversation, answers);
            _note = paid.Count == 0 ? null
                : "Gold given from your ruler's purse just before that save was made is in this game, and is not among the orders the save did not hold: "
                  + string.Join("; ", paid.Select(g => N(g.Amount) + " to " + g.Name + " [" + g.To + "] (your answer to message #" + g.Of.Chat + ")")) + ".";
        }

        /// <summary>For the lieutenant, with my next words until it has answered some that carried it (Lieutenant.LoadNotes, LoadTold); null: nothing to tell.</summary>
        internal static string LoadNote => _note;
        internal static void LoadTold() => _note = null;
    }

    /// <summary>
    /// The gifts agreed to and paid in this load (it needs no game: the smoke test reads it). On Dec 21 two messages close together cost 293,973 gold: the second was answered as if the
    /// first had not been. The lieutenant is told now what its last answer gave (war room, LastAnswer), but gold given twice is gone, so the game looks for itself.
    ///
    /// While a gift still waits for the clock, which stands still while I write, nothing is lost yet: a new gift to the same lord takes its place, so "make it 30,000" and the same gift
    /// written again both pay once, and an amount of 0 takes it back ("not Girion, Brand": one taken back, one given). A lord never has two gifts waiting.
    ///
    /// Once gold is paid, these are refused:
    /// - any gift in a second answer to one message, and a second gift to a lord in one answer;
    /// - a gift to a lord whose last one was still waiting when I wrote the words it answers, and has been paid since: it was meant in that one's place;
    /// - every gift of an answer that takes one back, or makes one smaller, too late: "Brand instead" and "split it with Brand" would pay Brand on top;
    /// - a gift to a clan that got gold by an answer I had not seen when I wrote, unless it changes a gift of that very answer in time;
    /// - the same gift again, once, when a save had it paid but not the rest of its answer (FromSave).
    /// Each passes once I have written again, so a second gift I do want is an answer away. All of an answer's gifts are weighed together against my purse before the first is paid.
    ///
    /// Gold for building (Building) is the whole amount that is to lie at a holding, so it needs none of the rules on giving twice: said again, it costs nothing. It is weighed with the
    /// gifts by what is missing there, a newer amount takes the place of one that waits, and one that takes no gold (Frees) is never refused for the purse's sake.
    ///
    /// My grain has a book of its own kind (GrainBook, Dec 30): the same rules, with its own words and its own reckoning of how much can go.
    /// </summary>
    internal class GoldBook
    {
        // ---------- what a book of another thing says and reckons its own way ----------

        /// <summary>What stands after an amount, and how the giving is spoken of.</summary>
        protected virtual string Thing => "";
        protected virtual string Given => "given";
        protected virtual string Paid => "paid";
        protected virtual string Gives => "gives";
        protected virtual string AGift => "gift";
        protected virtual string OnItsWay => "is on its way";
        protected virtual string GivenOnce => "its gold is given once";
        protected virtual string NotBack => "gold given cannot be taken back";
        protected virtual string OnTop => "Give more only if your ruler asks for more on top of that";
        /// <summary>The field of the save's conversation that holds what was given (Lieutenant.Keep).</summary>
        protected virtual string Field => "g";

        /// <summary>The most that can go when so much is kept. have: what I have.</summary>
        protected virtual double Most(int have, double keep) => have - keep;

        private string A(double n) => N(n) + Thing;

        /// <summary>A message sent to the lieutenant in this load.</summary>
        private sealed class Message
        {
            /// <summary>The last answer I had when I wrote it (-1: none in this load).</summary>
            public int Seen;
            /// <summary>Its words were left in a file for this load, not typed; or (Dec 25) I typed them in a battle.</summary>
            public bool FromFile;
            /// <summary>The gifts that waited for the clock when it was sent.</summary>
            public List<Gift> Waiting;
        }

        /// <summary>One answer's gifts.</summary>
        internal sealed class Answer
        {
            public int Chat, Seen = -1;
            public bool Weighed;
            public List<Gift> Gifts, WaitedThen = new List<Gift>();
            private readonly HashSet<string> _told = new HashSet<string>(StringComparer.Ordinal);

            /// <summary>Whether I am still to be told of this reason: once an answer.</summary>
            public bool TellRuler(string reason) => _told.Add(reason);
        }

        internal sealed class Gift
        {
            public Answer Of;
            /// <summary>The order it came as: the key to its payment.</summary>
            public object Order;
            /// <summary>Whom the order names; and who that is, once looked up.</summary>
            public string Target = "", To, Name, Clan, ClanName;
            public object Hero;
            public bool Leads;
            /// <summary>As ordered (NaN: no amount; 0: the gift to him that waits is taken back).</summary>
            public double Wanted, Keep;
            public double Amount => Building ? Math.Max(0, Math.Round(Wanted) - Lies) : Math.Round(Wanted);
            public bool Withdraws => !Building && Wanted == 0;
            /// <summary>Gold for building at a holding of mine: Wanted is the whole that is to lie there, Lies what did when it was last looked up.</summary>
            public bool Building;
            public double Lies;
            public bool Frees => Building && Amount <= 0;
            /// <summary>Agreed to in words that can't take gold (from a file, or a message never sent): it may only give back.</summary>
            public bool OnlyFrees;
            public double Hours;
            /// <summary>Its order has not had its turn yet; it stands when nothing refused it or took its place meanwhile.</summary>
            public bool Waiting = true, Paid;
            public string Refusal { get; private set; }
            /// <summary>For the lieutenant alone, after the reason: what a refusal means for what it does next.</summary>
            public string Advice { get; private set; }
            /// <summary>Another gift took its place, or took it back; and the gift this one did that to.</summary>
            public bool Replaced;
            public Gift InPlaceOf;
            /// <summary>It asks for less than its lord has been given meanwhile: a change that came too late.</summary>
            public bool CutsTooLate;
            /// <summary>Paid before a save that did not hold the rest of its answer; the answer in which the same gift was refused for it.</summary>
            public bool FromSave;
            public int ToldIn = int.MaxValue;

            /// <summary>The first reason stands: a gift taken back or refused is never made after all.</summary>
            public void Refuse(string why, string advice = null)
            {
                if (Refusal != null) return;
                Refusal = why;
                Advice = advice;
            }
        }

        /// <summary>How long a gift paid before such a save stands in the way of the same one, in in-game hours: the lost orders are given again right after the load, if at all.</summary>
        internal const double AfterSaveHours = 48;

        private readonly List<Gift> _all = new List<Gift>();
        private readonly SortedDictionary<int, Message> _sent = new SortedDictionary<int, Message>();

        public void Clear()
        {
            _all.Clear();
            _sent.Clear();
        }

        /// <summary>The gifts that will be paid when the clock runs.</summary>
        public List<Gift> Standing => _all.Where(g => g.Waiting && g.Refusal == null && !g.Withdraws).ToList();
        public Gift Of(object order) => _all.FirstOrDefault(g => g.Waiting && ReferenceEquals(g.Order, order));
        public bool WasReplaced(object order) => _all.Any(g => g.Replaced && ReferenceEquals(g.Order, order));
        public Gift PaidBy(object order) => order == null ? null : _all.FirstOrDefault(g => g.Paid && ReferenceEquals(g.Order, order));

        /// <summary>A message goes out. seen: the last answer I had by then; fromFile: I did not type it.</summary>
        public void Sent(int chat, int seen, bool fromFile) => _sent[chat] = new Message { Seen = seen, FromFile = fromFile, Waiting = Standing };

        /// <summary>Whether an answer to this message may only propose gold: words from a file are among those it answers, its own or older ones not answered when it was sent.</summary>
        public bool OnlyProposes(int chat) => _sent.TryGetValue(chat, out Message m) && FileWordsOpen(m.Seen, chat);
        /// <summary>Whether words from a file were sent after the last answer I had (seen) and up to message upTo.</summary>
        public bool FileWordsOpen(int seen, int upTo = int.MaxValue) => _sent.Any(x => x.Value.FromFile && x.Key > seen && x.Key <= upTo);

        /// <summary>
        /// An answer's gifts are agreed to. find: who gets one, or why he cannot. outOfTurn: it came in after the answer to later words of mine, which may have changed its gold ("make it 30,000"),
        /// so none of it is given (Dec 25; until then the refusal said that the message had been answered before). The book refuses a second answer to one message the same way.
        /// </summary>
        public void Agree(int chat, bool outOfTurn, List<Gift> gifts, Func<Gift, string> find)
        {
            var answer = new Answer { Chat = chat, Gifts = gifts };
            foreach (Gift g in gifts) g.Of = answer;
            List<Gift> ahead = Standing;
            _all.AddRange(gifts);
            if (_sent.TryGetValue(chat, out Message m)) { answer.Seen = m.Seen; answer.WaitedThen = m.Waiting; }
            string none = m == null ? "no message #" + chat + " was sent in this game" : OnlyProposes(chat) ? "the words of message #" + chat + " were left in a file, or written in a battle, not typed here" : null;
            foreach (Gift g in gifts)
            {
                string no = Ask(find, g);
                if (none != null && (no != null || !g.Frees)) g.Refuse(none, m != null ? "Propose it, and give it on your ruler's own yes" : null);
                if (no != null) g.Refuse(no);
                g.OnlyFrees = none != null;
                if (!outOfTurn) continue;
                if (!_all.Any(p => p.Of != answer && p.Of.Chat == chat))
                {
                    g.Refuse("the answer to later words of your ruler's was taken before this one, and those words may have changed it", "Propose it, and give it on your ruler's own yes");
                    continue;
                }
                Gift first = _all.LastOrDefault(p => p.Of != answer && p.Of.Chat == chat && p.To == g.To && !p.Withdraws && (p.Paid || (p.Waiting && p.Refusal == null)));
                g.Refuse("message #" + chat + " had been answered already" + (first != null ? ", and " + A(first.Amount) + " to " + first.Name + (first.Paid ? " has been " + Given : " " + OnItsWay) + " by that answer" : "") + "; " + GivenOnce, OnTop);
            }
            // those taken back first: a gift of the same answer may be meant in their place
            Gift Old(Gift g) => ahead.LastOrDefault(p => p.Refusal == null && p.To == g.To);
            List<Gift> back = gifts.Where(g => g.Withdraws).ToList(), given = gifts.Where(g => !g.Withdraws).ToList();
            foreach (Gift g in back.Where(x => x.Refusal == null))
            {
                if (Old(g) is Gift old) Replace(old, g, "the answer to message #" + chat + " took it back before it was " + Paid);
                else
                {
                    Gift paid = _all.LastOrDefault(p => p.Paid && p.To == g.To);
                    g.Refuse(paid != null ? A(paid.Amount) + " has been " + Given + " to " + g.Name + " by the answer to message #" + paid.Of.Chat + ", and " + NotBack : "no " + AGift + " to " + g.Name + " is waiting");
                }
            }
            if (back.FirstOrDefault(g => g.Refusal != null) is Gift late)
                foreach (Gift g in given.Where(x => !x.Frees)) MeantInstead(g, late);
            for (int i = 0; i < given.Count; i++)
            {
                Gift g = given[i];
                Gift same = given.Take(i).FirstOrDefault(p => p.Refusal == null && p.To == g.To);
                if (same != null && g.Building && g.Refusal == null) Replace(same, g, "the same answer says " + N(g.Wanted) + " for it later on");
                else if (same != null) g.Refuse("the same answer " + Gives + " " + A(same.Amount) + " to " + g.Name + " already: one " + AGift + " to a lord in an answer");
                if (g.Refusal == null && Old(g) is Gift old) Replace(old, g, "the answer to message #" + chat + " put " + A(g.Building ? g.Wanted : g.Amount) + " in its place before it was " + (g.Building ? "done" : Paid));
            }
        }

        /// <summary>A gift of an answer that also changes one, which came too late: it may have been meant out of that gold ("Brand instead", "split it with Brand").</summary>
        private void MeantInstead(Gift g, Gift late)
            => g.Refuse("the same answer was to " + (late.Withdraws ? "take back a " : "make smaller a ") + AGift + " to " + (late.Name ?? late.Target) + ", which could not be done, and this one may have been meant in its place",
                        "Tell your ruler what has been " + Given + ", and give this only when your ruler says so");

        private static void Replace(Gift old, Gift by, string why)
        {
            old.Refuse(why);
            old.Replaced = true;
            by.InPlaceOf = old;
        }

        /// <summary>A lord who cannot be looked up is a gift that cannot be made, not the end of the rest.</summary>
        private static string Ask(Func<Gift, string> find, Gift g)
        {
            try { return find(g); }
            catch (Exception e)
            {
                Diag.Error("looking up who gets a gift from the ruler's purse", e);
                g.Hero = null;
                return "looking up " + g.Target + " failed (" + e.Message.TrimEnd('.') + ")";
            }
        }

        /// <summary>A gift's turn: it is refused by now (Refusal), or to be paid.</summary>
        public void Turn(Gift g, int gold, double hours, Func<Gift, string> find)
        {
            if (!g.Of.Weighed) Weigh(g.Of, gold, hours, find);
            if (g.Building && Ask(find, g) is string no) g.Refuse(no);   // what lies there may have changed since
            if (g.OnlyFrees && !g.Frees) g.Refuse("some of what lay there has been spent, so more would leave the purse now, and nobody typed words for that");
            if (!g.Withdraws && !g.Frees && g.Amount > Most(gold, g.Keep)) g.Refuse(TooLittle(new List<Gift> { g }, gold, g.Keep));   // the purse has shrunk since they were weighed
        }

        public void Settle(Gift g, bool paid, double hours)
        {
            g.Waiting = false;
            g.Paid = paid;
            g.Hours = hours;
        }

        /// <summary>
        /// All of an answer's gifts at once, when the first has its turn: those that cannot be made (any more), then whether the purse can pay the rest; when it cannot, none is made, so
        /// that no order of mine is half done. Those already refused, or whose place another took, stay so and are not counted.
        /// </summary>
        private void Weigh(Answer a, int gold, double hours, Func<Gift, string> find)
        {
            var good = new List<Gift>();
            foreach (Gift g in a.Gifts.Where(x => x.Waiting && x.Refusal == null && !x.Withdraws))
            {
                if (Ask(find, g) is string no) g.Refuse(no);
                else if (!g.Building) Twice(g, hours);
                if (g.Refusal == null && !g.Frees) good.Add(g);
            }
            if (a.Gifts.FirstOrDefault(g => g.CutsTooLate) is Gift late)
            {
                foreach (Gift g in good) MeantInstead(g, late);
                good.Clear();
            }
            if (good.Count > 0)
            {
                double keep = good.Max(g => g.Keep);
                Weighed(good, keep);
                if (good.Sum(g => g.Amount) > Most(gold, keep))
                {
                    string why = TooLittle(good, gold, keep);
                    foreach (Gift g in good) g.Refuse(why);
                }
            }
            a.Weighed = true;
        }

        private static string N(double n) => n.ToString("N0", Text.Inv);

        /// <summary>Those of an answer that can be made are weighed with this much kept. For gold each still keeps what its own order says when its turn comes.</summary>
        protected virtual void Weighed(List<Gift> good, double keep) { }

        protected virtual string TooLittle(List<Gift> gifts, int gold, double keep)
        {
            double most = Math.Max(0, gold - keep);
            bool building = gifts.Any(g => g.Building);
            return (gifts.Count > 1 ? (building ? "what this answer gives and sets aside comes to " : "the " + gifts.Count + " gifts of this answer come to ") + N(gifts.Sum(g => g.Amount)) + ", and " : building ? N(gifts[0].Amount) + " more are needed, and " : "")
                   + "the purse holds " + N(gold) + " and keeps at least " + N(keep) + ", so it can give " + (most < 1 ? "nothing" : N(Math.Floor(most)) + " at most")
                   + (gifts.Count > 1 ? building ? ": none of it was done" : ": none of them was made" : "");
        }

        private void Twice(Gift g, double hours)
        {
            List<Gift> paid = _all.Where(p => p.Paid && p.Of != g.Of).ToList();
            string Was(Gift p) => A(p.Amount) + " has been " + Given + " to " + p.Name + (p.To == g.To ? "" : " of the same clan, " + p.ClanName + ",") + " by the answer to message #" + p.Of.Chat;
            void Refuse(Gift p, string why)
            {
                g.Refuse(why, OnTop);
                if (p.To == g.To && g.Amount < p.Amount) g.CutsTooLate = true;
            }
            // it took the place of a waiting gift of that answer (or of one that had): what else the answer gave its clan is no reason to lose the change
            bool Changes(Answer a) { for (Gift o = g.InPlaceOf; o != null; o = o.InPlaceOf) if (o.Of == a) return true; return false; }
            if (paid.LastOrDefault(p => p.To == g.To && g.Of.WaitedThen.Contains(p)) is Gift since)
                Refuse(since, Was(since) + ", which still waited for the clock when message #" + g.Of.Chat + " was written, so this " + AGift + " was meant in its place");
            if (paid.LastOrDefault(p => !p.FromSave && p.Of.Chat > g.Of.Seen && p.Clan == g.Clan && !Changes(p.Of)) is Gift unseen)
                Refuse(unseen, Was(unseen) + ", which had not been read yet when message #" + g.Of.Chat + " was written");
            if (g.Refusal == null && paid.LastOrDefault(p => p.FromSave && p.To == g.To && p.Amount == g.Amount && p.ToldIn > g.Of.Seen && hours - p.Hours <= AfterSaveHours) is Gift saved)
            {
                saved.ToldIn = Math.Min(saved.ToldIn, g.Of.Chat);
                g.Refuse(Was(saved) + ", before the save this game was loaded from was made, and is in this game", OnTop);
            }
        }

        /// <summary>The gifts the save's conversation holds as paid (Field) by the answers of which it did not hold every order.</summary>
        public List<Gift> FromSave(IEnumerable<JObject> conversation, ICollection<int> answers)
        {
            var paid = new List<Gift>();
            foreach (JObject l in conversation)
            {
                if (l["n"] == null || !(l[Field] is JObject g) || !answers.Contains((int)l["n"])) continue;
                paid.Add(new Gift
                {
                    Of = new Answer { Chat = (int)l["n"], Weighed = true }, To = (string)g["to"], Name = (string)g["name"], Clan = (string)g["clan"], ClanName = (string)g["clan_name"],
                    Wanted = (double?)g["amount"] ?? 0, Hours = (double?)l["h"] ?? 0, Waiting = false, Paid = true, FromSave = true
                });
            }
            _all.AddRange(paid);
            return paid;
        }
    }
}
