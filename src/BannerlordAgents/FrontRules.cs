using System;
using System.Collections.Generic;
using System.Linq;
using BannerlordAgents.Tools;
using Newtonsoft.Json.Linq;

namespace BannerlordAgents
{
    /// <summary>Whether an order out of a task may be given; if so, as it is given, with the card's limit in it.</summary>
    internal sealed class FrontVerdict
    {
        public bool Allowed;
        public string Why;
        /// <summary>The order with the card's limit in it and with ids for the names it used. It stands here for one that isn't allowed too, as it would be given on my yes.</summary>
        public JObject Order;
        /// <summary>What the answer to an allowed order has to say beside it, such as that no castle or town of ours is free for a retreat; null for nothing.</summary>
        public string Note;
    }

    /// <summary>
    /// The lords whom the orders of one answer have sent away from their guard. The orders of an answer are judged one after the other, and the game may not have moved anybody yet: make a new one for
    /// each answer and hand it to Judge with every order of it. Judge notes in it what it allows. A lord whom the game no longer counts as a guard (FrontWorld.GuardOf) isn't counted twice.
    /// </summary>
    internal sealed class FrontSent
    {
        internal readonly HashSet<string> Lords = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// What a task may do without asking me (unit front-card). An order is looked at whole, with all that is to come after it (then): the door gives those later ones without asking here again. Whatever
    /// these rules don't know isn't allowed. That costs me a proposal to read; the other way round it could cost me a front. What was looked at is what goes out: the lords and places by their ids, each
    /// once, in the field the door reads first (AgentChannel.OrderFrom, Orders.PrepareTool).
    /// </summary>
    internal static class FrontRules
    {
        /// <summary>lieutenant.task-around, in map units. This and the numbers below are for a check to set too.</summary>
        internal static double Around = 45;

        // The numbers without which a limit has nothing to count: how far ahead it looks, and for how long it must be reached. They are the values these options have by themselves in Tools/Library.
        /// <summary>near_hours in besiege.json, relieve.json and gather.json (orders.reach-march).</summary>
        internal static double NearHours = 24;
        /// <summary>avoid_hours in raid.json.</summary>
        internal static double AvoidHours = 3;
        /// <summary>join_hours, which every order has (Library.JoinHours): who counts in the fight that give_up_odds and bigger_ratio weigh.</summary>
        internal static double JoinHours = 8;
        /// <summary>radius in patrol.json: how far from the place he keeps when the order says nothing of it.</summary>
        internal static double PatrolRadius = 40;
        /// <summary>withdraw_hours in harass.json.</summary>
        internal static double WithdrawHours = 12;
        /// <summary>strike_below in defend.json and harass.json, raid_below in harass.json: the odds at which he strikes or raids when the order says nothing of it.</summary>
        internal static double StrikeBelow = 0.75, RaidBelow = 0.5;

        private const string PullBack = "pull_back", GiveUp = "give_up_odds";

        private static HashSet<string> Set(params string[] words) => new HashSet<string>(words, StringComparer.Ordinal);

        // the orders of the library that a task may give: moves, guards, attacks, a lord's own recruiting, food, selling, and an army under one of its lords
        private static readonly HashSet<string> Ours = Set("goto", "patrol", "follow", "hold", "leave", "watch", "shadow", "reserve", "screen", "defend", "garrison", "rest", "besiege", "relieve", "engage", "hunt",
                                                           "harass", "raid", "recruit", "supply", "sell", "gather", "join");
        // those about the army a lord leads, the numbers of the order he holds, or its end: they send him nowhere
        private static readonly HashSet<string> Still = Set("add", "release", "disband", "free", "boost", "adjust");
        // their lords are ordered too, not only waited for
        private static readonly HashSet<string> Calls = Set("gather", "add", "release");
        // those the clan of an army's leader pays influence for
        private static readonly HashSet<string> Paid = Set("gather", "add", "join", "boost");
        // a guard who gets one of these for the place he guards stays there
        private static readonly HashSet<string> Stays = Set("defend", "garrison", "goto", "rest", "sell", "gather", "relieve");
        // how a lord pulls back: he goes inside
        private static readonly HashSet<string> Back = Set("goto", "garrison", "rest");
        // the fields of an order that are looked at by themselves, or hold my lieutenant's own words
        private static readonly HashSet<string> Fields = Set("do", "order", "verb", "lord", "lords", "at", "place", "target", "places", "then", "why", "poke", "tool_hash");

        // the orders that carry the card's limit (lieutenant.task-limit-in-orders), and the option each has for it (contract safer-orders). An attack has no pull_back but an option of its own for the
        // same: how many times his side the enemies may be before he gives it up. The door refuses an order with an option it doesn't have.
        private static readonly Dictionary<string, string> LimitIn = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["besiege"] = PullBack, ["relieve"] = PullBack, ["gather"] = PullBack, ["engage"] = GiveUp, ["hunt"] = "bigger_ratio", ["raid"] = "avoid_ratio", ["harass"] = "withdraw_at"
        };

        /// <summary>What no task may do (lieutenant.task-never); null for any other.</summary>
        private static string Never(string verb)
        {
            switch (verb)
            {
                case "gift": return "a task moves no gold";
                case "grain": return "a task moves no grain from one lord to another";
                case "wages": return "a task doesn't change what a lord may pay in wages";
                case "my_army": return "a task calls no lord into your army";
                case "projects": return "a task doesn't touch buildings";
                case "party_ai": return "a task changes nothing in Party AI Controls";
                default: return verb.StartsWith("garrison_", StringComparison.Ordinal) ? "a task doesn't touch garrisons and their plans" : null;
            }
        }

        public static FrontVerdict Judge(JObject order, FrontCard card, FrontWorld w) => Judge(order, card, w, null);

        /// <summary>The same for one of several orders of an answer: sent holds whom those before it have sent away (FrontSent).</summary>
        public static FrontVerdict Judge(JObject order, FrontCard card, FrontWorld w, FrontSent sent)
        {
            if (order == null) return new FrontVerdict { Why = "there is no order to read" };
            if (card == null) return new FrontVerdict { Why = "no task runs", Order = (JObject)order.DeepClone() };
            w = w ?? new FrontWorld();
            var look = new Look(card.Known(w), w, sent);
            var v = new FrontVerdict { Order = (JObject)order.DeepClone() };
            look.Numbers(v.Order);
            v.Why = look.Whole(v.Order);
            v.Allowed = v.Why == null;
            v.Note = v.Allowed ? look.Note : null;
            return v;
        }

        /// <summary>Is that spot in the area of the task (lieutenant.task-area)?</summary>
        public static bool InArea(FrontCard card, FrontWorld w, double[] at)
            => at != null && at.Length > 1 && card.All.Any(p => w.PlaceAt(p) is double[] c && c.Length > 1 && Apart(at, c) <= Around);

        private static double Apart(double[] a, double[] b) => Math.Sqrt((a[0] - b[0]) * (a[0] - b[0]) + (a[1] - b[1]) * (a[1] - b[1]));

        private static bool Same(string a, string b) => a != null && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        private static string Verb(JObject o) => (LieutenantWords.VerbOf(o) ?? "").Trim().ToLowerInvariant();

        /// <summary>Every order from this one on: its next ones to any depth.</summary>
        private static IEnumerable<JObject> Chain(JObject o)
        {
            for (; o != null; o = o["then"] as JObject) yield return o;
        }

        /// <summary>A value and all that is in it, at any depth; a text that is JSON itself is opened.</summary>
        private static IEnumerable<JToken> AllIn(JToken t)
        {
            t = Opened(t);
            yield return t;
            foreach (JToken x in t.Children())
                foreach (JToken y in AllIn(x)) yield return y;
        }

        private static JToken Opened(JToken t)
        {
            string text = t.Type == JTokenType.String ? ((string)t).Trim() : "";
            if (!text.StartsWith("{", StringComparison.Ordinal) && !text.StartsWith("[", StringComparison.Ordinal)) return t;
            try { return JToken.Parse(text); }
            catch (Newtonsoft.Json.JsonException) { return t; }   // an id in brackets, say
        }

        /// <summary>Is there an order in it: something that says what to do?</summary>
        private static bool HoldsOrder(JToken t) => AllIn(t).OfType<JObject>().Any(o => o.Properties().Any(p => (Same(p.Name, "do") || Same(p.Name, "order") || Same(p.Name, "verb")) && p.Value.Type == JTokenType.String));

        // ---------- an order's numbers: at its top, or under "settings"; the letters' case says nothing, and the top wins (AgentChannel.OrderFrom) ----------

        private static IEnumerable<JProperty> Written(JObject o, string name)
            => ((o["settings"] as JObject)?.Properties() ?? Enumerable.Empty<JProperty>()).Concat(o.Properties()).Where(p => Same(p.Name, name));

        private static double? Number(JObject o, string name) => Written(o, name).Select(p => FrontCard.Number(p.Value)).LastOrDefault(d => d != null);

        /// <summary>The number that counts from now on, where the one that counted stood; the others of that name go.</summary>
        private static void Put(JObject o, string name, double value)
        {
            List<JProperty> had = Written(o, name).ToList();
            foreach (JProperty p in had.Take(had.Count - 1)) p.Remove();
            if (had.Count == 0) o[name] = value; else had[had.Count - 1].Value = value;
        }

        /// <summary>A number that is named and doesn't lie between these two is brought to the nearer; what is no number, to the least.</summary>
        private static void Within(JObject o, string name, double least, double most)
        {
            if (!Written(o, name).Any()) return;
            double? d = Number(o, name);
            if (!(d >= least && d <= most)) Put(o, name, d > most ? most : least);
        }

        /// <summary>One order looked at by one card.</summary>
        private sealed class Look
        {
            private readonly FrontCard _card;
            private readonly FrontWorld _w;
            private readonly FrontSent _sent;
            private readonly double _limit;
            // who is sent away from his guard by the order, and from where; and who gets one that keeps him there
            private readonly Dictionary<string, string> _leaves = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            private readonly HashSet<string> _kept = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            public Look(FrontCard card, FrontWorld w, FrontSent sent)
            {
                _card = card;
                _w = w;
                _sent = sent;
                _limit = card.PullBack > 0 && !double.IsInfinity(card.PullBack) ? card.PullBack : FrontCard.UsualPullBack;
            }

            /// <summary>What has to be said beside the order when it is given; null for nothing.</summary>
            public string Note;

            private string Task => string.IsNullOrEmpty(_card.Name) ? "the task" : "\"" + _card.Name + "\"";

            // ---------- its name and its numbers (lieutenant.task-limit-in-orders) ----------

            /// <summary>
            /// The order and all after it as they go out: what to do in one word under "do", the card's limit in every order that carries one, and no number that would leave that limit nothing to count.
            /// A stricter limit stays. 0 means never there, so it is looser than any. A pull_back in an order that has another option for it is taken for that one. New numbers for an order under way
            /// (adjust) can't loosen it either; which order he holds isn't known here, so each of these options is looked at.
            /// </summary>
            public void Numbers(JObject order)
            {
                foreach (JObject o in Chain(order))
                {
                    if (OrderFields.Empty(o["then"])) o.Remove("then");
                    // NaN and Infinity can be written as numbers, the door would take them, and nothing is ever more than the one or less than the other
                    foreach (JProperty p in ((o["settings"] as JObject)?.Properties() ?? Enumerable.Empty<JProperty>()).Concat(o.Properties()).ToList())
                        if (p.Value.Type == JTokenType.Float && FrontCard.Number(p.Value) == null) p.Remove();
                    string verb = Verb(o);
                    if (verb.Length > 0)
                    {
                        o["do"] = verb;
                        o.Remove("order");
                        o.Remove("verb");
                    }
                    if (LimitIn.TryGetValue(verb, out string option))
                    {
                        double? named = Stricter(Number(o, option), option == PullBack ? null : Number(o, PullBack));
                        if (option != PullBack) foreach (JProperty p in Written(o, PullBack).ToList()) p.Remove();
                        Put(o, option, Math.Min(named ?? _limit, _limit));
                    }
                    else if (verb == "adjust")
                        foreach (string name in LimitIn.Values.Distinct())
                            if (Written(o, name).Any()) Put(o, name, Math.Min(Stricter(Number(o, name), null) ?? _limit, _limit));
                    // a guard and a harasser strike out of their order: at no worse odds than the card's, whether it says so or not
                    if (verb == "defend" || verb == "harass" || verb == "adjust") Strikes(o, "strike_below", verb == "adjust" ? (double?)null : StrikeBelow);
                    if (verb == "harass" || verb == "adjust") Strikes(o, "raid_below", verb == "adjust" ? (double?)null : RaidBelow);
                    Within(o, "near_hours", NearHours, double.MaxValue);
                    Within(o, "avoid_hours", AvoidHours, double.MaxValue);
                    Within(o, "withdraw_hours", 0, WithdrawHours);
                    if (verb == "engage" || verb == "hunt" || verb == "adjust") Within(o, "join_hours", JoinHours, double.MaxValue);
                }
            }

            /// <summary>The odds named, or those he has without a word (usual; null: not known, then nothing is written where none stand), brought down to the card's limit when they are looser.</summary>
            private void Strikes(JObject o, string name, double? usual)
            {
                bool named = Written(o, name).Any();
                if (!named && usual == null) return;
                double? odds = Number(o, name) is double d && d > 0 ? d : (double?)null;
                // a word, 0 or less where the odds belong count as none named
                if (named && odds == null || !((odds ?? usual) <= _limit)) Put(o, name, Math.Min(odds ?? usual ?? _limit, _limit));
            }

            private static double? Stricter(double? a, double? b) => !(a > 0) ? (b > 0 ? b : null) : !(b > 0) ? a : Math.Min(a.Value, b.Value);

            // ---------- may it be given? ----------

            /// <summary>Why the order isn't allowed; null when it is, and then whom it sends away is noted.</summary>
            public string Whole(JObject order)
            {
                string why = Each(order) ?? Guards();
                if (why != null || _sent == null) return why;
                _sent.Lords.ExceptWith(_kept);
                _sent.Lords.UnionWith(_leaves.Keys);
                return null;
            }

            /// <summary>The order and all after it, one after the other: whose the one before was, who marches with him since, and where that one left him.</summary>
            private string Each(JObject order)
            {
                string lord = null;
                var army = new List<string>();
                double[] from = null;
                foreach (JObject o in Chain(order))
                {
                    string why = One(o, ref lord, army, ref from);
                    if (why != null) return o == order ? why : "what is to come next: " + why;
                    // whoever reads a next order takes only one that is written out: a list or a text is passed over without a word
                    if (o["then"] != null && !(o["then"] is JObject)) return "what is to come next isn't written as one order";
                }
                return null;
            }

            /// <summary>One order by itself. What it would cost my clan stands beside whatever else is in its way, so that I never say yes to it unawares (lieutenant.task-never).</summary>
            private string One(JObject o, ref string lord, List<string> army, ref double[] from)
            {
                string why = Fits(o, ref lord, army, ref from), dear = Costs(o, lord);
                return why == null ? dear : dear == null ? why : why + "; and " + dear;
            }

            /// <summary>What an order that calls lords to an army or buys one cohesion would cost my own clan, in words; null when it costs my clan nothing, as when the army's leader is of another.</summary>
            private string Costs(JObject o, string lord)
            {
                string verb = Verb(o);
                if (!Paid.Contains(verb) || lord == null) return null;
                double cost;
                if (_w.Influence == null)
                {
                    string with = verb == "join" ? _w.IdOf(Named(o["target"]).FirstOrDefault()) : lord;
                    cost = _w.OfMyClan(_w.ArmyOf?.Invoke(with)?.FirstOrDefault() ?? with) ? double.NaN : 0;
                }
                else
                {
                    var alone = (JObject)o.DeepClone();
                    alone.Remove("then");
                    alone["lord"] = lord;
                    cost = _w.Influence(alone);
                }
                return cost == 0 ? null : cost > 0 ? "it would cost your clan " + Math.Ceiling(cost).ToString("0", Text.Inv) + " influence" : "it would cost your clan influence, and nobody can say how much";
            }

            private string Fits(JObject o, ref string lord, List<string> army, ref double[] from)
            {
                string verb = Verb(o);
                if (verb.Length == 0) return "it doesn't say what to do";
                if (Never(verb) is string never) return never;
                ToolDef d = Ours.Contains(verb) ? Library.Get(verb) : null;
                if (Named(o["tool_hash"]).Count > 0 || (d == null && !Still.Contains(verb) && _w.OwnOrder?.Invoke(verb) != null)) return "a task gives no order that your lieutenant wrote itself";
                if (d == null && !Still.Contains(verb)) return "a task has no order called \"" + verb.Replace('_', ' ') + "\"";

                // whom (lieutenant.task-whom)
                if (o["lord"] != null && o["lord"].Type != JTokenType.Null)
                {
                    List<string> one = Named(o["lord"]);
                    if (one.Count != 1) return one.Count == 0 ? "it names no lord" : "it names several lords where one belongs";
                    string his = Lord(one[0], out string no);
                    if (no != null) return no;
                    if (!Same(his, lord)) { army.Clear(); from = null; }
                    lord = his;
                    o["lord"] = his;
                }
                if (lord == null) return "it names no lord";
                if (!_w.LeadsNow(lord)) return _w.Called(lord) + " leads no party now";
                var with = new List<string>();
                foreach (string x in FrontCard.Listed(o["lords"]))
                {
                    string id = Lord(x, out string no);
                    if (no != null) return no;
                    with.Add(id);
                }
                if (with.Count > 0) o["lords"] = new JArray(with); else o.Remove("lords");
                if (verb == "disband" && Disbands(lord) is string stay) return stay;

                // where to (lieutenant.task-where, lieutenant.task-sieges)
                if (Goes(o, d, Back.Contains(verb) ? from ?? _w.LordAt(lord) : null, out string at) is string away) return away;
                if (Besieges(d, at) is string siege) return siege;
                if (Strange(o) is string strange) return strange;
                if (o.Properties().FirstOrDefault(p => p.Name != "then" && HoldsOrder(p.Value)) is JProperty hidden) return "an order stands under \"" + hidden.Name + "\", where none is read";
                if ((Number(o, "radius") ?? (verb == "patrol" ? PatrolRadius : (double?)null)) is double wide && (wide > Around || wide <= 0))
                    return wide <= 0 ? "with a radius of " + wide.ToString("0.#", Text.Inv) + " nothing holds him near that place" : "a radius of " + wide.ToString("0.#", Text.Inv) + " map units is more than the " + Around.ToString(Text.Inv) + " of a task's area";
                if (Number(o, "garrison_floor") is double floor && floor != 0) return "a task takes no men out of garrisons";

                // whom it takes from his guard: he, those he has called to him, and the army he leads
                var moved = new List<string>();
                if (d != null || verb == "free" || (verb == "release" && with.Count == 0))
                {
                    moved.Add(lord);
                    moved.AddRange(army);
                    if (_w.ArmyOf?.Invoke(lord) is string[] his && Same(his.FirstOrDefault(), lord)) moved.AddRange(his);
                }
                if (Calls.Contains(verb)) moved.AddRange(with);
                foreach (string m in moved.Distinct(StringComparer.OrdinalIgnoreCase))
                    if (_w.GuardOf(m) is string p && FrontCard.In(_card.Hold, p))
                        if (Stays.Contains(verb) && Same(at, p)) _kept.Add(m); else _leaves[m] = p;
                if (verb == "gather" || verb == "add") army.AddRange(with);
                if (at != null) from = Spot(at) ?? _w.PlaceAt(at) ?? from;
                return null;
            }

            /// <summary>
            /// The place an order leads to and the party it is aimed at, each looked at in whatever field it stands. The door reads "at", else "place", and "target"; it takes the one for the other where an
            /// order needs that and names only this. So each goes out once, where the door looks first. What the order has no use for is looked at all the same, and left out.
            /// </summary>
            private string Goes(JObject o, ToolDef d, double[] from, out string at)
            {
                at = null;
                string whom = null;
                bool noAt = Named(o["at"]).Count + Named(o["place"]).Count == 0, noTarget = Named(o["target"]).Count == 0;
                foreach (string key in new[] { "at", "place", "target" })
                {
                    string kind = key == "target" ? d?.Target ?? (noAt ? d?.At : null) : d?.At ?? (noTarget ? d?.Target : null);
                    foreach (string word in Named(o[key]))
                    {
                        string id = word;
                        bool place = kind != null && !ToolDef.TargetKinds.Contains(kind);
                        string no = kind == null ? Anything(ref id, from, out place) : place ? Place(ref id, from) : Whom(ref id, kind);
                        if (no != null) return no;
                        if ((place ? d?.At : d?.Target) == null) continue;
                        string other = place ? at : whom;
                        if (other != null && !Same(other, id)) return "it names both " + _w.Called(other) + " and " + _w.Called(id) + ", and only one can be meant";
                        if (place) at = id; else whom = id;
                    }
                }
                List<string> places = FrontCard.Listed(o["places"]);
                for (int i = 0; i < places.Count; i++)
                {
                    string id = places[i], no = Place(ref id, from);
                    if (no != null) return no;
                    places[i] = id;
                }
                foreach (string key in new[] { "at", "place", "target", "places" }) o.Remove(key);
                if (at != null) o["at"] = at;
                if (whom != null) o["target"] = whom;
                if (places.Count > 0) o["places"] = new JArray(places);
                return null;
            }

            /// <summary>An army is disbanded only when every lord in it is on the card: each of them is sent off.</summary>
            private string Disbands(string lord)
            {
                if (_w.ArmyOf == null) return "nobody can say who marches in the army of " + _w.Called(lord);
                foreach (string x in _w.ArmyOf(lord) ?? new string[0])
                    if (Same(x, _w.Player)) return "your own party marches in that army";
                    else if (!FrontCard.In(_card.Lords, x)) return _w.Called(x) + " marches in that army and isn't on the card of " + Task;
                return null;
            }

            /// <summary>
            /// A place or lord named in a field these rules don't know. The door reads none of them, but whoever wrote it there meant something by it that isn't looked at, so one that isn't the task's keeps
            /// the order back. Words that name nobody are remarks.
            /// </summary>
            private string Strange(JObject o)
            {
                foreach (JProperty p in o.Properties().Where(p => !Fields.Contains(p.Name)))
                    foreach (JValue v in AllIn(p.Value).OfType<JValue>())
                        if (v.Type == JTokenType.String && FrontCard.Number(v) == null)
                            foreach (string word in FrontCard.Listed(v))
                            {
                                string id = word, known = _w.IdOf(word);
                                if (Meant(_card.Lords, word) != null) continue;
                                if (Spot(word) == null && (known == null || !(_w.IsPlace(known) || _w.IsLord(known) || Same(known, _w.Player) || _w.PartyAt(known) != null))) continue;
                                if (Anything(ref id, null, out _) is string no) return no;
                            }
                return null;
            }

            /// <summary>What a field holds that takes one name: a word with a comma in it is one word there. The door takes the first of a list, and all of it is looked at.</summary>
            private static List<string> Named(JToken t) => t is JValue v ? new[] { FrontCard.Clean(v.ToString(Text.Inv)) }.Where(x => x.Length > 0).ToList() : FrontCard.Listed(t);

            /// <summary>In a task only what its card says may be taken is besieged.</summary>
            private string Besieges(ToolDef d, string at)
            {
                if (d == null || !d.States.Values.Any(s => s.Do?.Verb == "besiege")) return null;
                return at == null ? "it doesn't say which place to besiege" : FrontCard.In(_card.Take, at) ? null : "the card of " + Task + " doesn't say that " + _w.Called(at) + " may be taken";
            }

            /// <summary>lieutenant.task-keeps-places: would too few stay in a place the card holds, while a host stands near it?</summary>
            private string Guards()
            {
                foreach (string p in _leaves.Values.Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    if (_card.Stay <= 0 || !_w.HostNear(p)) continue;
                    var gone = new HashSet<string>(_leaves.Where(k => Same(k.Value, p)).Select(k => k.Key), StringComparer.OrdinalIgnoreCase);
                    if (_sent != null) gone.UnionWith(_sent.Lords.Where(l => Same(_w.GuardOf(l), p)));
                    int left = Math.Max(0, _w.Guarding(p) - gone.Count);
                    if (left < _card.Stay)
                        return (left == 0 ? "no lord" : left == 1 ? "only one lord" : "only " + left + " lords") + " would be left to guard " + _w.Called(p) + ", with an enemy host within a day's march; the card says " + _card.Stay;
                }
                return null;
            }

            // ---------- whom and what the words of an order mean ----------

            /// <summary>
            /// The one of these ids that is meant: by itself, or by a name. The game knows all names (Id), and one that two have is nobody's, though only one of them is on the card; while it can't be
            /// asked, the names on the card are compared. Null when none is meant.
            /// </summary>
            private string Meant(IEnumerable<string> ids, string word)
            {
                List<string> all = ids.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                if (all.FirstOrDefault(x => Same(x, word)) is string id) return id;
                if (_w.Id != null) return _w.IdOf(word) is string known ? all.FirstOrDefault(x => Same(x, known)) : null;
                string plain = Text.Plain(word);
                List<string> named = all.Where(x => Text.Plain(_w.Called(x)) == plain).ToList();
                return named.Count == 1 ? named[0] : null;
            }

            /// <summary>A lord on the card, by his id, his name or his party's id (the lord's with "_party" behind it). One of my own clan is there because I named him or said yes to it.</summary>
            private string Lord(string word, out string no)
            {
                int party = word.IndexOf("_party", StringComparison.OrdinalIgnoreCase);
                string id = Meant(_card.Lords, word) ?? (party > 0 ? Meant(_card.Lords, word.Substring(0, party)) : null), known = id ?? _w.IdOf(word) ?? word;
                if (Same(known, _w.Player) || (_w.Player != null && Text.Plain(word) == Text.Plain(_w.Called(_w.Player)))) no = "your own party takes no part in a task";
                else no = id == null ? _w.Called(known) + " isn't on the card of " + Task : _w.IsLord(id) ? null : _w.Called(id) + " is no lord of your realm any more";
                return id;
            }

            private static double[] Spot(string word) => Spots.TryParse(word, out float x, out float y) ? new double[] { x, y } : null;

            /// <summary>A place or spot inside the area. from: where a lord stands who may pull back by this order; the castle or town of ours nearest to there that isn't besieged is allowed wherever it is, and any of ours when none is free.</summary>
            private string Place(ref string word, double[] from)
            {
                if (Spot(word) is double[] spot)
                {
                    word = Spots.Id((float)spot[0], (float)spot[1]);
                    return InArea(_card, _w, spot) ? null : "the spot " + word + Outside;
                }
                if (Meant(_card.All, word) is string id) { word = id; return null; }
                string known = _w.IdOf(word);
                double[] at = known == null ? null : _w.PlaceAt(known);
                if (at == null && (known == null || !_w.IsPlace(known))) return "nobody knows a place called " + word;
                word = known;
                return InArea(_card, _w, at) || Refuge(known, from) ? null : _w.Called(known) + Outside;
            }

            private bool Refuge(string place, double[] from)
            {
                if (from == null || _w.NearestOurs == null || !_w.Ours(place)) return false;
                string free = _w.NearestOurs(from);
                if (free != null || place.IndexOf("village", StringComparison.OrdinalIgnoreCase) >= 0) return Same(free, place);   // a village has no walls
                Note = "no castle or town of ours is free of a siege, " + _w.Called(place) + " neither";
                return true;
            }

            private string Outside => " lies outside the area of " + Task;

            /// <summary>
            /// An enemy inside the area, or a lord on the card who is there: with another he could be led anywhere. For a lord who marches in an army the door takes its leader, so he has to be on the card too.
            /// </summary>
            private string Whom(ref string word, string kind)
            {
                if (kind == "own_lord")
                {
                    string id = Lord(word, out string no);
                    if (no != null) return no;
                    word = id;
                    string leader = _w.ArmyOf?.Invoke(id)?.FirstOrDefault();
                    if (leader != null && Same(leader, _w.Player)) return _w.Called(id) + " marches in your army, and a task sends nobody there";
                    if (leader != null && !FrontCard.In(_card.Lords, leader)) return _w.Called(id) + " marches in the army of " + _w.Called(leader) + ", who isn't on the card of " + Task;
                    return There(id, _w.LordAt(id) ?? _w.PartyAt(id));
                }
                // one of ours is no enemy, and one who isn't of the task has no business in its orders
                string known = _w.IdOf(word), mine = Lord(word, out string not);   // one who has left us stands on the card until he is struck off
                if (mine != null) return not ?? _w.Called(mine) + " is a lord of yours, no enemy";
                if (Same(known ?? word, _w.Player) || (known != null && _w.IsLord(known))) return not;
                double[] At(string x) => x == null ? null : _w.PartyAt(x) ?? _w.LordAt(x) ?? _w.PlaceAt(x);   // a bandits' hideout is a place that is attacked
                double[] at = At(known);
                if (at != null) word = known;
                return There(word, at ?? At(word));
            }

            /// <summary>One whose place nobody knows isn't inside the area.</summary>
            private string There(string id, double[] at) => at == null ? "nobody knows where " + _w.Called(id) + " is" : InArea(_card, _w, at) ? null : _w.Called(id) + " is outside the area of " + Task;

            /// <summary>Something named where this order has no use for it: weighed as whatever it is. place: it is a place.</summary>
            private string Anything(ref string word, double[] from, out bool place)
            {
                place = Spot(word) != null || Meant(_card.All, word) != null;
                if (place) return Place(ref word, from);
                string id = Lord(word, out string no), known = _w.IdOf(word);
                if (no == null) return Whom(ref word, "own_lord");
                if (Same(known ?? word, _w.Player)) return no;
                place = known != null && _w.IsPlace(known);
                return place ? Place(ref word, from) : known != null && _w.IsLord(known) ? no : Whom(ref word, null);
            }
        }
    }
}
