using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using Newtonsoft.Json.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Library;

namespace BannerlordAgents
{
    /// <summary>
    /// Grain from my own inventory, sent by my lieutenant (Dec 30, unit my-grain, the lieutenant.grain-* entries). It goes the way my gold goes (LieutenantGold): only for an order out of
    /// its own answer to words I typed, which Carry hands in (Agree) and which is good for one sending; what replaces what, and what is refused for being sent twice, is GoldBook's, here
    /// lord by lord. The order comes in by the agents' own door (GrainOrder.ForRuler). What may be sent, taking the grain and its way are the shared part's (GrainGifts). Game's thread.
    /// </summary>
    internal static class LieutenantGrain
    {
        internal static readonly GrainBook Book = new GrainBook();
        private static string _note;

        /// <summary>At a load: what was agreed to in the game that is left is not sent in this one. The door to my grain stands open from the first load on.</summary>
        public static void Reset()
        {
            GrainOrder.ForRuler = Send;
            Book.Clear();
            _note = null;
        }

        private static string Str(JToken t) => t is JValue v && v.Type != JTokenType.Null ? v.ToString() : null;
        private static string N(double n) => n.ToString("N0", Text.Inv);

        private static bool FromMe(string verb, string lord) => string.Equals((verb ?? "").Trim(), "grain", StringComparison.OrdinalIgnoreCase) && LieutenantGold.IsMe(lord);
        private static bool FromMe(JObject o) => o != null && FromMe(LieutenantWords.VerbOf(o), Str(o["lord"]));

        // ---------- its numbers ----------

        private static bool IsNumber(string name) => string.Equals(name, "amount", StringComparison.OrdinalIgnoreCase) || string.Equals(name, "keep_days", StringComparison.OrdinalIgnoreCase);
        /// <summary>The numbers of an order for my grain as they are written: at its top, which wins, and in "settings".</summary>
        private static List<JProperty> Numbers(JObject o) => o.Properties().Concat((o["settings"] as JObject)?.Properties() ?? Enumerable.Empty<JProperty>()).Where(p => IsNumber(p.Name)).ToList();
        private static double? Number(JObject o, string name)
            => Numbers(o).Where(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase) && OrderFields.IsNumber(p.Value)).Select(p => (double?)p.Value).FirstOrDefault();

        /// <summary>An order for my grain with its numbers in quotes as numbers, as the other agents' orders are read (AgentChannel.Settle); any other order as it is.</summary>
        public static JObject Settled(JObject written)
        {
            if (!FromMe(written)) return written;
            var o = (JObject)written.DeepClone();
            foreach (JProperty p in Numbers(o))
                if (p.Value.Type == JTokenType.String && double.TryParse((string)p.Value, NumberStyles.Float, Text.Inv, out double d) && !double.IsNaN(d) && !double.IsInfinity(d)) p.Value = d;
            return o;
        }

        /// <summary>Why a number of an order for my grain can't be read as one; null when all can. Such an order is refused with it, for without the number it would do something else.</summary>
        public static string Unread(JObject settled) => AgentChannel.BadNumber(settled, IsNumber);

        private static bool Sends(JObject o) => FromMe(o) && Unread(o) == null && Number(o, "amount") >= 1;

        /// <summary>The days of food an order keeps by itself: those it names, or every giver's.</summary>
        private static double Days(JObject o) => GrainGifts.Keep(Number(o, "keep_days"), out _);

        // ---------- an answer's orders ----------

        /// <summary>An answer to words I did not type, alone or among those it answers: what it would send of my grain joins what it proposes and waits for my yes.</summary>
        public static void OnlyPropose(int chat, bool carry, ref JArray orders, ref JArray propose)
        {
            if (!carry || orders == null || !Book.OnlyProposes(chat)) return;
            List<JToken> mine = orders.Where(t => FromMe(t as JObject)).ToList();
            if (mine.Count == 0) return;
            JArray given = orders;
            propose = new JArray(mine.Concat(propose ?? new JArray()).Select(t => t.DeepClone()));
            orders = new JArray(given.Where(t => !mine.Contains(t)).Select(t => t.DeepClone()));
        }

        /// <summary>An answer's orders for my grain, agreed to in my words. late: the answer to later words of mine was taken before it.</summary>
        public static void Agree(int chat, bool late, List<AgentChannel.AgentOrder> orders, string realm)
        {
            List<AgentChannel.AgentOrder> grain = orders.Where(o => FromMe(o.Do, o.Lord)).ToList();
            if (grain.Count == 0) return;
            // the most days hold for all that can be sent (GrainBook.Weighed): neither what is taken back nor what fails for its lord's sake has a say in them
            List<GoldBook.Gift> mine = grain.Select(o => new GoldBook.Gift { Order = o, Target = LieutenantGold.Plain(o.Target ?? o.At), Wanted = Number(o.Raw, "amount") ?? double.NaN, Keep = Days(o.Raw) }).ToList();
            foreach (GoldBook.Gift g in mine) if (Unread(((AgentChannel.AgentOrder)g.Order).Raw) is string wrong) g.Refuse(wrong);
            Agree(chat, late, mine, realm);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Agree(int chat, bool late, List<GoldBook.Gift> mine, string realmId)
        {
            Kingdom realm = Bridge.SeatOf(realmId);
            Book.Agree(chat, late, mine, g => Find(g, realm));
            // told at once, while the clock may still stand: what will not be sent, taken back or changed, before anything leaves
            foreach (GoldBook.Gift g in mine)
            {
                if (g.Refusal != null) NotSent(g);
                else if (g.Withdraws) Ui.Say("Your lieutenant took back the " + N(g.InPlaceOf.Amount) + " grain for " + g.Name + " before it was sent.", Colors.Yellow);
                else if (g.InPlaceOf != null && g.InPlaceOf.Amount != g.Amount) Ui.Say("Your lieutenant changed the grain for " + g.Name + " from " + N(g.InPlaceOf.Amount) + " to " + N(g.Amount) + ".", Colors.Yellow);
            }
        }

        /// <summary>Whom an order means, and why he can't be sent any grain; null when he can. How much I have is no lord's fault and is weighed for the whole answer (GrainBook).</summary>
        private static string Find(GoldBook.Gift g, Kingdom realm)
        {
            if (g.Target.Length == 0) return "the order needs \"target\", the lord who gets the grain, and \"amount\"";
            if (realm == null) return "the realm is no longer under watch";
            Hero lord = LieutenantGold.Named(g.Target, realm, "grain", out string nobody), me = Hero.MainHero;
            if (lord == null) return nobody;
            g.Hero = lord;
            g.To = g.Clan = lord.StringId;
            g.Name = Names.Hero(lord);
            if (g.Withdraws) return null;
            if (!(g.Wanted >= 1)) return "the order needs \"amount\": how much grain to send";
            string bar = GrainGifts.Bar(me, lord);
            if (bar != null) return bar;
            GrainLook one = GrainGifts.Look(me, lord, 1, 0);
            return one.CanSend >= 1 ? one.Refusal : null;
        }

        /// <summary>What I have, how much of it can go when so many days of food are kept, and how long my food lasts.</summary>
        internal static GrainLook Stock(double keepDays) => GrainGifts.Look(Hero.MainHero, null, 0, keepDays);

        private static string To(GoldBook.Gift g) => g.Name ?? (g.Target.Length > 0 ? g.Target : "nobody named");
        private static string Asked(GoldBook.Gift g) => g.Wanted >= 1 ? " (" + N(g.Amount) + " asked)" : "";

        /// <summary>Said in the game's own message log, once a reason in an answer. An order another took the place of is no news.</summary>
        private static void NotSent(GoldBook.Gift g)
        {
            if (g.Replaced || !g.Of.TellRuler(g.Refusal)) return;
            List<GoldBook.Gift> all = g.Of.Gifts.Where(x => !x.Replaced && x.Refusal == g.Refusal).ToList(), back = all.Where(x => x.Withdraws).ToList(), sent = all.Where(x => !x.Withdraws).ToList();
            if (back.Count > 0) Ui.Say("Your lieutenant did not take back the grain for " + Text.List(back.Select(To).Distinct().ToList()) + ": " + g.Refusal + ".", Colors.Red);
            if (sent.Count > 0) Ui.Say("Your lieutenant sent no grain to " + Text.List(sent.Select(x => To(x) + Asked(x)).Distinct().ToList()) + ": " + g.Refusal + ".", Colors.Red);
        }

        /// <summary>Did a newer answer take this order's place? It is refused then, but nothing went wrong.</summary>
        public static bool Changed(AgentChannel.AgentOrder a) => Book.WasReplaced(a);

        /// <summary>The order has had its turn: if it was refused before it came here, it waits no more.</summary>
        public static void Over(AgentChannel.AgentOrder a)
        {
            if (Book.Of(a) is GoldBook.Gift g) Book.Settle(g, false, Diag.Hours);
        }

        /// <summary>The order's turn (GrainOrder.ForRuler): the grain is sent or refused, or the order it takes back is gone; with the receipt's words.</summary>
        public static string Send(AgentChannel.AgentOrder a, Kingdom realm, bool shadow, ref string status)
        {
            GoldBook.Gift g = Book.Of(a);
            if (g == null) return "your ruler's own grain is sent only by the lieutenant's own answer to words your ruler typed";
            Hero me = Hero.MainHero;
            double now = CampaignTime.Now.ToHours;
            string mode = Agents.Of(realm.StringId)?.Config.Mode ?? Settings.Agent;
            if (!shadow && mode != "live") g.Refuse("the lieutenant gives no orders in this game");
            else if (me.MapFaction != realm) g.Refuse("your ruler is not of this realm");
            Book.Turn(g, GrainGifts.Has(me), now, x => Find(x, realm));
            GrainGifts.Keep(Number(a.Raw, "keep_days"), out string note);
            note = note != null ? ". " + note : "";
            if (g.Refusal == null && shadow)
            {
                Book.Settle(g, false, now);
                status = "checked";
                return "valid: your ruler would " + (g.Withdraws ? "take back the grain for " + g.Name : "send " + N(g.Amount) + " grain to " + g.Name) + " (shadow mode: not carried out)" + note;
            }
            GrainLook look = null;
            GrainLoad load = null;
            if (g.Refusal == null && !g.Withdraws)
            {
                var lord = (Hero)g.Hero;
                int had = GrainGifts.Has(me);
                string why = null;
                look = GrainGifts.Look(me, lord, (int)g.Amount, g.Keep);
                // written down as sent before it leaves, as gold is: what has left must never read as refused, whatever fails after it
                Book.Settle(g, true, now);
                try { load = GrainGifts.Send(me, lord, (int)g.Amount, g.Keep, "lieutenant", out why); }
                catch (Exception e)
                {
                    Diag.Error("sending the ruler's grain", e);
                    why = "the game could not send it (" + e.Message.TrimEnd('.') + ")";
                }
                if (load == null && GrainGifts.Has(me) == had) g.Refuse(why ?? "the game did not send it");
            }
            if (g.Refusal != null || g.Withdraws) Book.Settle(g, false, now);
            Diag.Event("order", "grain from the ruler", new { chat = g.Of.Chat, seen = g.Of.Seen, getter = g.To ?? g.Target, amount = g.Wanted, keep_days = g.Keep, sent = g.Paid, reason = g.Refusal, in_place_of = g.InPlaceOf?.Of.Chat, load = load?.Id });
            Diag.Count(g.Paid ? "order:grain from the ruler" : g.Refusal != null ? "order:grain from the ruler refused" : "order:grain from the ruler taken back");
            if (g.Refusal != null)
            {
                NotSent(g);
                return (g.Withdraws ? "your ruler's grain for " + To(g) + " was not taken back: " : "no grain left your ruler's inventory for " + To(g) + Asked(g) + ": ") + g.Refusal + (g.Advice != null ? ". " + g.Advice : "") + note;
            }
            status = "applied";
            string before = g.InPlaceOf != null ? "the " + N(g.InPlaceOf.Amount) + " of your answer to message #" + g.InPlaceOf.Of.Chat : null;
            if (g.Withdraws) return "the grain for " + g.Name + " [" + g.To + "] was taken back before it was sent, " + before + ": none has left";
            // I am told by the shared part, whoever of mine sends it (grain.i-am-told)
            GrainLook left = Stock(g.Keep);
            return "your ruler sent " + N(g.Amount) + " grain to " + g.Name + " [" + g.To + "]: it arrives " + Text.When(load?.ArrivesAt ?? look.ArrivesAt) + ", in " + GrainGifts.HoursText(look.Hours) + ", and can't be called back. "
                   + g.Name + " has food for " + GrainHand.Days(look.LordDays) + " now and for " + GrainHand.Days(look.LordDaysAfter) + " with it"
                   + (g.Amount > look.LordRoom ? ", but can carry only " + N(look.LordRoom) + " grain more" : "")
                   + ". Your ruler has " + N(left.Has) + " grain left, and food for " + GrainHand.Days(left.GiverDays)
                   + (before != null ? ". This was in place of " + before + ", which was not sent" : "") + note;
        }

        /// <summary>What grain sent leaves in the conversation of the save, beside its words (null: this order sent none).</summary>
        public static JObject Sent(AgentChannel.AgentOrder a) => Book.PaidBy(a) is GoldBook.Gift g ? new JObject { ["to"] = g.To, ["name"] = g.Name, ["amount"] = g.Amount } : null;

        // ---------- what the lieutenant is told ----------

        /// <summary>My grain as I write (null only when I lead no party and none of mine is under way): what I have, how long my food lasts, how much could go, and what is on its way.</summary>
        public static string Words()
        {
            try
            {
                Hero me = Hero.MainHero;
                List<string> way = GrainGifts.OnTheWay.Where(l => l.Mine).OrderBy(l => l.ArrivesAt).Select(Underway).ToList();
                if (!GrainHand.Leads(me) && way.Count == 0) return null;
                string bar = GrainHand.Shut("your ruler is", "your ruler leads");
                double keep = GrainGifts.Keep(null, out _);
                GrainLook k = Stock(keep);
                return (GrainHand.Leads(me) ? N(k.Has) + " grain when this message was sent, and food for " + GrainHand.Days(Stock(0).GiverDays) + " in all. " : "")
                       + (bar != null ? "None can be sent now: " + bar + "." : N(k.CanSend) + " of it can go while " + GrainHand.Days(keep) + " of food are kept for his own men (keep_days, when you give none).")
                       + (way.Count > 0 ? " On its way from him: " + string.Join("; ", way) + "." : " None of his is on its way.");
            }
            catch (Exception e) { Diag.Error("the ruler's grain for the lieutenant", e); return null; }
        }

        private static string Underway(GrainLoad l)
            => N(l.Amount) + (!l.Back ? " to " + l.LordName + " [" + l.Lord + "], there " + Text.When(l.ArrivesAt)
                              : " that could not be given to " + l.LordName + " [" + l.Lord + "], " + (l.ArrivesAt > CampaignTime.Now.ToHours ? "back with your ruler " + Text.When(l.ArrivesAt) : "waiting until your ruler can take it back"));

        /// <summary>The orders agreed to that still wait for the clock (null: none).</summary>
        public static string WaitingWords()
        {
            List<string> all = Book.Standing.Select(g => N(g.Amount) + " to " + g.Name + " [" + g.To + "]").ToList();
            return all.Count > 0 ? string.Join("; ", all) : null;
        }

        // ---------- a proposal ----------

        /// <summary>A proposal's or an answer's line for grain of mine (null: it is another order).</summary>
        public static string Words(JObject o)
        {
            if (!FromMe(o)) return null;
            string to = LieutenantGold.Plain(Str(o["target"]) ?? Str(o["at"]));
            Hero h = to.Length > 0 && Campaign.Current != null ? Hero.Find(to) : null;
            string whom = h != null ? Names.Hero(h) + (h.Clan != null ? " (" + Names.Faction(h.Clan) + ")" : "") : to;
            double? amount = Number(o, "amount"), asked = Number(o, "keep_days");
            if (amount == 0) return "Take back the grain for " + whom + " that is not sent yet";
            double keep = GrainGifts.Keep(asked, out string note);
            return (amount != null ? N(amount.Value) : "An unnamed amount of") + " grain from your own inventory to " + whom + ", your party keeping food for " + GrainHand.Days(keep) + (note != null ? ", not " + asked.Value.ToString("0.#", Text.Inv) : "");
        }

        /// <summary>Whether an order would send grain of mine now, as far as its lord goes: only such a one has a say in the days kept.</summary>
        private static bool Goes(JObject o) => Sends(o) && (Campaign.Current == null || Reaches(o));
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool Reaches(JObject o)
        {
            Hero me = Hero.MainHero;
            Hero lord = me?.MapFaction is Kingdom realm ? LieutenantGold.Named(LieutenantGold.Plain(Str(o["target"]) ?? Str(o["at"])), realm, "grain", out _) : null;
            return lord != null && GrainGifts.Bar(me, lord) == null;
        }

        /// <summary>A proposal's orders as they would be given: their numbers read, and where several send grain of mine, the most days of food that any of them keeps in each (lieutenant.grain-keeps-most).</summary>
        public static JArray AsGiven(JArray orders)
        {
            var given = new JArray((orders ?? new JArray()).Select(t => t is JObject o ? Settled(o) : t));
            List<JObject> mine = given.OfType<JObject>().Where(Goes).ToList();
            if (mine.Count < 2) return given;
            double most = mine.Max(Days);
            foreach (JObject o in mine)
            {
                foreach (JProperty p in Numbers(o).Where(p => string.Equals(p.Name, "keep_days", StringComparison.OrdinalIgnoreCase))) p.Remove();
                o["keep_days"] = most;
            }
            return given;
        }

        // ---------- a save made with orders still waiting ----------

        /// <summary>The save loaded was made while orders of these answers still waited: the lieutenant is told which of my grain had been sent by then, and the same again is refused once.</summary>
        public static void BeforeSave(IEnumerable<JObject> conversation, ICollection<int> answers)
        {
            List<GoldBook.Gift> sent = Book.FromSave(conversation, answers);
            _note = sent.Count == 0 ? null
                : "Grain sent from your ruler's inventory just before that save was made is gone from it in this game too, and is not among the orders the save did not hold: "
                  + string.Join("; ", sent.Select(g => N(g.Amount) + " to " + g.Name + " [" + g.To + "] (your answer to message #" + g.Of.Chat + ")")) + ".";
        }

        /// <summary>For the lieutenant, with my next words until it has answered some that carried it (Lieutenant.LoadNotes, LoadTold); null: nothing to tell.</summary>
        internal static string LoadNote => _note;
        internal static void LoadTold() => _note = null;
    }

    /// <summary>The book of my grain: GoldBook's rules lord by lord (a gift's Clan is its lord's own id), in words of its own. How much can go is asked of the shared part: all my food counts.</summary>
    internal sealed class GrainBook : GoldBook
    {
        protected override string Thing => " grain";
        protected override string Given => "sent";
        protected override string Paid => "sent";
        protected override string Gives => "sends";
        protected override string AGift => "gift of grain";
        protected override string OnItsWay => "waits to be sent";
        protected override string GivenOnce => "its grain is sent once";
        protected override string NotBack => "grain once sent can't be called back";
        protected override string OnTop => "Send more only if your ruler asks for more on top of that";
        protected override string Field => "grain";

        protected override double Most(int have, double keepDays) => LieutenantGrain.Stock(keepDays).CanSend;
        /// <summary>The most days that any of them keeps hold for all of them, also when the turn of each comes.</summary>
        protected override void Weighed(List<Gift> good, double keepDays) { foreach (Gift g in good) g.Keep = keepDays; }

        protected override string TooLittle(List<Gift> gifts, int have, double keepDays)
        {
            GrainLook k = LieutenantGrain.Stock(keepDays);
            string many = gifts.Count > 1 ? "the " + gifts.Count + " gifts of grain of this answer come to " + N(gifts.Sum(g => g.Amount)) + ", and " : "";
            return many + (k.Has == 0 ? "the ruler's party has no grain"
                           : "the ruler's party has " + N(k.Has) + " grain, " + (k.CanSend == k.Has ? "and no more than that can go" : "of which " + (k.CanSend == 0 ? "none" : "only " + N(k.CanSend)) + " can go, for it keeps food for " + GrainHand.Days(keepDays)))
                   + (gifts.Count > 1 ? ": none of it was sent" : "");
        }

        private static string N(double n) => n.ToString("N0", Text.Inv);
    }
}
