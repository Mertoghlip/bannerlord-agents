using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Newtonsoft.Json.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.Library;

namespace BannerlordAgents
{
    /// <summary>
    /// Gold from my own purse (Dec 24: my lieutenant can make gifts from my clan's treasury to other clans in my realm). A clan's gold is its leader's purse, so my clan's is mine, and
    /// the gift order (Orders.GiftOrder) takes from me for nobody. A gift of mine is paid here instead, and only for an order out of my lieutenant's own answer to my words: Carry hands
    /// each in (Agree), and the order itself is the key, good for one payment. So no realm's agent has one, mine included, nor a next order (then), the console, or an answer to the
    /// lieutenant's watches, which only proposes. What is refused for being given twice is GoldBook's. Game's thread.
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

        private static string Plain(string id) => (id ?? "").Trim().Trim('[', ']').Trim();

        private static bool FromMe(string verb, string lord)
        {
            if (!string.Equals((verb ?? "").Trim(), "gift", StringComparison.OrdinalIgnoreCase)) return false;
            string w = Plain(lord);
            return string.Equals(w, Giver, StringComparison.OrdinalIgnoreCase) || (w.Length > 0 && IsMyId(w));
        }

        /// <summary>Apart from FromMe, so that an answer without a gift can be carried out where the game's types are not (the smoke test).</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool IsMyId(string id) => Campaign.Current != null && string.Equals(id, Hero.MainHero?.StringId, StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// An answer's gifts of mine, agreed to in my words. seen: the last answer of the lieutenant's I had when I wrote them (-1: none in this load). again: an answer to that message
        /// was taken before.
        /// </summary>
        public static void Agree(int chat, int seen, bool again, IEnumerable<AgentChannel.AgentOrder> orders)
        {
            List<GoldBook.Gift> mine = orders.Where(o => FromMe(o.Do, o.Lord)).Select(o => new GoldBook.Gift
            {
                Order = o, Target = Plain(o.Target ?? o.At), Wanted = o.Settings.TryGetValue("amount", out double amount) ? amount : double.NaN,
                Keep = o.Settings.TryGetValue("keep", out double keep) && !double.IsNaN(keep) ? Math.Max(0, keep) : Tools.ToolDef.GiftKeep
            }).ToList();
            if (mine.Count > 0) Book.Agree(chat, seen, again, mine);
        }

        /// <summary>Is this order one the lieutenant's answer handed in, and not carried out yet?</summary>
        public static bool Holds(AgentChannel.AgentOrder a) => Book.Of(a) != null;

        /// <summary>The order has had its turn: if it was refused before it came here (its realm no longer under watch, say), its gift waits no more.</summary>
        public static void Over(AgentChannel.AgentOrder a)
        {
            if (Book.Of(a) is GoldBook.Gift g) Book.Settle(g, false, Diag.Hours);
        }

        /// <summary>The gift, paid or refused, with the receipt's words.</summary>
        public static string Give(AgentChannel.AgentOrder a, Kingdom realm, ref string status)
        {
            GoldBook.Gift g = Book.Of(a);
            Hero me = Hero.MainHero;
            double now = CampaignTime.Now.ToHours;
            string mode = Agents.Of(realm.StringId)?.Config.Mode ?? Settings.Agent;
            string no = mode != "live" && mode != "shadow" ? "the lieutenant gives no orders in this game" : me.MapFaction != realm ? "the purse is not of this realm" : Book.Turn(g, me.Gold, now, x => Find(x, realm));
            if (no == null && mode == "shadow")
            {
                Book.Settle(g, false, now);
                status = "checked";
                return "valid: your ruler would give " + N(g.Amount) + " to " + Who(g) + " (shadow mode: not carried out)";
            }
            if (no == null)
            {
                // written down as paid before the gold moves: something else that listens to the payment can fail after it, and a gift paid must never read as refused
                Book.Settle(g, true, now);
                int had = me.Gold;
                try { GiveGoldAction.ApplyBetweenCharacters(me, (Hero)g.Hero, (int)g.Amount, true); }
                catch (Exception e)
                {
                    Diag.Error("paying a gift from the ruler's purse", e);
                    if (me.Gold == had)
                    {
                        Book.Settle(g, false, now);
                        no = "the game could not pay it (" + e.Message.TrimEnd('.') + ")";
                    }
                }
            }
            string to = g.Name ?? (g.Target.Length > 0 ? g.Target : "nobody named");
            Diag.Event("order", "gift from the ruler's purse", new { chat = g.Of.Chat, seen = g.Of.Seen, getter = g.To ?? g.Target, clan = g.Clan, amount = g.Wanted, keep = g.Keep, paid = no == null, reason = no, gold = me.Gold });
            Diag.Count(no == null ? "order:gift from the ruler" : "order:gift from the ruler refused");
            if (no != null)
            {
                // said in the game's own message log: the window holds my words and its answers only. Once when one reason refuses all of an answer's gifts
                if (g.Of.TellRuler(no)) Ui.Say("Your lieutenant's gift" + (g.Wanted >= 1 ? " of " + N(g.Amount) : "") + " to " + to + " was not made: " + no + ".", Colors.Red);
                return "no gold left your ruler's purse for " + to + (g.Wanted >= 1 ? " (" + N(g.Amount) + " asked)" : "") + ": " + no;
            }
            status = "applied";
            var getter = (Hero)g.Hero;
            Ui.Say("Your lieutenant gave " + N(g.Amount) + " of your gold to " + g.Name + " (" + g.ClanName + "). You have " + N(me.Gold) + " left.", Colors.Yellow);
            return "your ruler gave " + N(g.Amount) + " to " + Who(g) + ": " + g.Name + " now has " + N(getter.Gold) + ", and " + N(me.Gold) + " is left in your ruler's purse"
                   + (a.Then != null ? ". A gift from the ruler's purse takes no next order (then): it was not given" : "");
        }

        /// <summary>Who gets the gold; null when it can go to him, else why not.</summary>
        private static string Find(GoldBook.Gift g, Kingdom realm)
        {
            if (g.Target.Length == 0) return "the order needs \"target\", the leader of the clan that gets the gold (YOUR PURSE in the report has each clan's), and \"amount\"";
            Hero h = Orders.FindHero(realm, g.Target, out string error);
            if (h == null) return (error ?? "nobody in the realm is called " + g.Target).TrimEnd('.');
            g.Hero = h;
            g.To = h.StringId;
            g.Name = Names.Hero(h);
            g.Clan = h.Clan?.StringId;
            g.ClanName = h.Clan != null ? Names.Faction(h.Clan) : "no clan";
            g.Leads = h.Clan != null && h.Clan.Leader == h;
            if (h == Hero.MainHero) return "it cannot go back to the giver";
            if (h.Clan == null || h.Clan == Clan.PlayerClan) return "this gold goes to the other clans of the realm, and " + g.Name + " is of " + (h.Clan == null ? "none" : "the giver's own");
            if (double.IsNaN(g.Wanted) || g.Wanted < 1) return "the order needs \"amount\": how many denars to give";
            return null;
        }

        private static string N(double n) => n.ToString("N0", Text.Inv);
        private static string Who(GoldBook.Gift g) => g.Name + " [" + g.To + "], " + (g.Leads ? "leader of " : "of ") + g.ClanName;

        /// <summary>What a gift paid leaves in the conversation of the save, beside its words: whom, which clan, how much (null: this order paid nothing).</summary>
        public static JObject Paid(AgentChannel.AgentOrder a)
            => Book.PaidBy(a) is GoldBook.Gift g ? new JObject { ["to"] = g.To, ["name"] = g.Name, ["clan"] = g.Clan, ["clan_name"] = g.ClanName, ["amount"] = g.Amount } : null;

        /// <summary>The gifts agreed to that still wait for the clock, for the lieutenant's next message (null: none).</summary>
        public static string WaitingWords()
        {
            List<string> all = Book.Waiting.Where(g => g.Wanted >= 1).Select(g => N(g.Amount) + " to " + Named(g.Target)).ToList();
            return all.Count > 0 ? string.Join("; ", all) : null;
        }

        private static string Named(string id) => Campaign.Current != null && Hero.Find(id) is Hero h ? Names.Hero(h) + " [" + h.StringId + "]" : id;

        /// <summary>A proposal's or an answer's line for a gift from my purse (null: it is another order).</summary>
        public static string Words(JObject o)
        {
            string Str(JToken t) => t is JValue v && v.Type != JTokenType.Null ? v.ToString() : null;
            if (!FromMe(Str(o["do"]), Str(o["lord"]))) return null;
            JToken Setting(string key) => o[key] ?? (o["settings"] as JObject)?[key];
            string Gold(JToken t) => t != null && (t.Type == JTokenType.Integer || t.Type == JTokenType.Float) ? N((double)t) : null;
            string to = Plain(Str(o["target"]) ?? Str(o["at"]));
            Hero h = to.Length > 0 && Campaign.Current != null ? Hero.Find(to) : null;
            return (Gold(Setting("amount")) ?? "An unnamed amount of") + " gold from your own purse to " + (h != null ? Names.Hero(h) + (h.Clan != null ? " (" + Names.Faction(h.Clan) + ")" : "") : to)
                   + ", keeping at least " + (Gold(Setting("keep")) ?? N(Tools.ToolDef.GiftKeep));
        }

        // ---------- a save made with orders still waiting ----------

        /// <summary>
        /// The save loaded was made while orders of the last so many answers still waited (Lieutenant.NotInSave). Gifts go first of an answer's orders, so theirs may well have been paid
        /// before the save, and the lieutenant is told only how many orders are gone: on Nov 13 the clock ran for a second, the gold was given, and 78 of the answer's 85 orders were not
        /// in the save. So it is told which gold was paid, and the same gift again is refused once.
        /// </summary>
        public static void BeforeSave(IEnumerable<JObject> conversation, int answers)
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
    /// The gifts agreed to and paid in this load, and what is refused for being given twice (it needs no game: the smoke test reads it). On Dec 21 two messages close together cost
    /// 293,973 gold: the second was answered as if the first had not been. The lieutenant is told now what its last answer gave (war room, LastAnswer), but gold given twice is gone, so
    /// the game looks for itself. It refuses:
    /// - a second gift to a lord in one answer, and any gift in a second answer to one message;
    /// - a gift to a clan that got gold by an answer I had not seen when I wrote the words this one answers;
    /// - the same gift again (lord and amount) while the first still waited for the clock when this one was agreed to;
    /// - the same gift again, once, when a save had it paid but not the rest of its answer (FromSave).
    /// Each passes once I have written again, so a second gift I do want is an answer away. All of an answer's gifts are weighed together against my purse before the first is paid.
    /// </summary>
    internal sealed class GoldBook
    {
        /// <summary>One answer's gifts.</summary>
        internal sealed class Answer
        {
            public int Chat, Seen;
            public bool Again, Weighed;
            public List<Gift> Gifts;
            /// <summary>The gifts of answers before it that still waited for the clock when it was agreed to.</summary>
            public List<Gift> Ahead = new List<Gift>();
            private readonly HashSet<string> _told = new HashSet<string>(StringComparer.Ordinal);

            /// <summary>Whether I am still to be told of this reason: once an answer.</summary>
            public bool TellRuler(string reason) => _told.Add(reason);
        }

        internal sealed class Gift
        {
            public Answer Of;
            /// <summary>The order it came as: the key to its payment.</summary>
            public object Order;
            /// <summary>Whom the order names; and who that is, known once its answer's gifts are weighed.</summary>
            public string Target = "", To, Name, Clan, ClanName;
            public object Hero;
            public bool Leads;
            /// <summary>As ordered (NaN: no amount).</summary>
            public double Wanted, Keep;
            public double Amount => Math.Round(Wanted);
            public double Hours;
            public bool Waiting = true, Paid;
            public string Refusal;
            /// <summary>Paid before a save that did not hold the rest of its answer; the answer in which the same gift was refused for it.</summary>
            public bool FromSave;
            public int ToldIn = int.MaxValue;
        }

        /// <summary>How long a gift paid before such a save stands in the way of the same one, in in-game hours: the lost orders are given again right after the load, if at all.</summary>
        internal const double AfterSaveHours = 48;

        private readonly List<Gift> _all = new List<Gift>();

        public void Clear() => _all.Clear();
        public List<Gift> Waiting => _all.Where(g => g.Waiting).ToList();
        public Gift Of(object order) => _all.FirstOrDefault(g => g.Waiting && ReferenceEquals(g.Order, order));
        public Gift PaidBy(object order) => order == null ? null : _all.FirstOrDefault(g => g.Paid && ReferenceEquals(g.Order, order));

        public void Agree(int chat, int seen, bool again, List<Gift> gifts)
        {
            var answer = new Answer { Chat = chat, Seen = seen, Again = again, Gifts = gifts, Ahead = Waiting };
            foreach (Gift g in gifts) g.Of = answer;
            _all.AddRange(gifts);
        }

        /// <summary>A gift's turn: null when it is to be paid now, else why not. find: who gets it, or why he cannot.</summary>
        public string Turn(Gift g, int gold, double hours, Func<Gift, string> find)
        {
            if (!g.Of.Weighed) Weigh(g.Of, gold, hours, find);
            if (g.Refusal == null && g.Amount > gold - g.Keep) g.Refusal = TooLittle(new List<Gift> { g }, gold, g.Keep);   // the purse has shrunk since they were weighed
            if (g.Refusal != null) Settle(g, false, hours);
            return g.Refusal;
        }

        public void Settle(Gift g, bool paid, double hours)
        {
            g.Waiting = false;
            g.Paid = paid;
            g.Hours = hours;
        }

        /// <summary>All of an answer's gifts at once: those that cannot be made, then whether the purse can pay the rest; when it cannot, none is made, so that no order of mine is half done.</summary>
        private void Weigh(Answer a, int gold, double hours, Func<Gift, string> find)
        {
            a.Weighed = true;
            var good = new List<Gift>();
            foreach (Gift g in a.Gifts.Where(x => x.Waiting))
            {
                g.Refusal = find(g) ?? Twice(g, good, hours);
                if (g.Refusal == null) good.Add(g);
            }
            if (good.Count == 0) return;
            double keep = good.Max(g => g.Keep);
            if (good.Sum(g => g.Amount) <= gold - keep) return;
            string why = TooLittle(good, gold, keep);
            foreach (Gift g in good) g.Refusal = why;
        }

        private static string N(double n) => n.ToString("N0", Text.Inv);

        private static string TooLittle(List<Gift> gifts, int gold, double keep)
        {
            double most = Math.Max(0, gold - keep);
            return (gifts.Count > 1 ? "the " + gifts.Count + " gifts of this answer come to " + N(gifts.Sum(g => g.Amount)) + ", and " : "")
                   + "the purse holds " + N(gold) + " and keeps at least " + N(keep) + ", so it can give " + (most < 1 ? "nothing" : N(Math.Floor(most)) + " at most")
                   + (gifts.Count > 1 ? ": none of them was made" : "");
        }

        private string Twice(Gift g, List<Gift> before, double hours)
        {
            const string later = ". Nothing is given twice; a gift on top of it goes in an answer to words written after this";
            if (g.Of.Again) return "an answer to message #" + g.Of.Chat + " was taken before, and its gold is given once";
            Gift same = before.FirstOrDefault(p => p.To == g.To);
            if (same != null) return "the same answer gives " + N(same.Amount) + " to " + g.Name + " already: one gift to a lord in an answer";
            List<Gift> paid = _all.Where(p => p.Paid && p.Of != g.Of).ToList();
            Gift unseen = paid.LastOrDefault(p => !p.FromSave && p.Of.Chat > g.Of.Seen && p.Clan == g.Clan);
            if (unseen != null)
                return unseen.ClanName + " got " + N(unseen.Amount) + " (" + unseen.Name + ") by the answer to message #" + unseen.Of.Chat + ", which had not been read yet when message #" + g.Of.Chat + " was written" + later;
            if (paid.LastOrDefault(p => p.To == g.To && p.Amount == g.Amount && g.Of.Ahead.Contains(p)) is Gift ahead)
                return g.Name + " got the same " + N(ahead.Amount) + " by the answer to message #" + ahead.Of.Chat + ", which still waited for the clock when this one was agreed to" + later;
            if (paid.LastOrDefault(p => p.FromSave && p.To == g.To && p.Amount == g.Amount && p.ToldIn > g.Of.Seen && hours - p.Hours <= AfterSaveHours) is Gift saved)
            {
                saved.ToldIn = Math.Min(saved.ToldIn, g.Of.Chat);
                return g.Name + " got the same " + N(saved.Amount) + " by the answer to message #" + saved.Of.Chat + ", before the save this game was loaded from, and has it" + later;
            }
            return null;
        }

        /// <summary>The gifts the save's conversation holds as paid (their "g") by the last so many answers whose orders were given, for a save that did not hold all of those answers.</summary>
        public List<Gift> FromSave(IEnumerable<JObject> conversation, int answers)
        {
            List<JObject> lines = conversation.Where(l => l["n"] != null).ToList();
            var cut = new HashSet<int>(lines.Where(l => (string)l["k"] == "carried").Select(l => (int)l["n"]).Distinct().Reverse().Take(answers));
            var paid = new List<Gift>();
            foreach (JObject l in lines)
            {
                if (!(l["g"] is JObject g) || !cut.Contains((int)l["n"])) continue;
                paid.Add(new Gift
                {
                    Of = new Answer { Chat = (int)l["n"], Seen = -1, Weighed = true }, To = (string)g["to"], Name = (string)g["name"], Clan = (string)g["clan"], ClanName = (string)g["clan_name"],
                    Wanted = (double?)g["amount"] ?? 0, Hours = (double?)l["h"] ?? 0, Waiting = false, Paid = true, FromSave = true
                });
            }
            _all.AddRange(paid);
            return paid;
        }
    }
}
