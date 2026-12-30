using System;
using System.Collections.Generic;
using System.Linq;
using BannerlordAgents.Garrisons;
using BannerlordAgents.Tools;
using Newtonsoft.Json.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.ObjectSystem;

namespace BannerlordAgents
{
    /// <summary>
    /// The fields of an order as written, each marked when what the game does with it is known. Whatever is left at the end changes nothing, and is named as not used: so nothing written can
    /// be missing from a proposal's list, a field nobody has thought of yet included (Dec 25).
    /// </summary>
    internal sealed class OrderFields
    {
        private readonly JObject _o;
        private readonly HashSet<string> _taken;

        /// <summary>What is written in vain, in words.</summary>
        public readonly List<string> Unused = new List<string>();
        /// <summary>Why the game would refuse the order for what is written in it, whatever the hour (null: it wouldn't).</summary>
        public string Bad { get; private set; }
        public JObject Raw => _o;

        /// <summary>known: fields that say nothing about what is done (the order's name, its reason).</summary>
        public OrderFields(JObject o, params string[] known)
        {
            _o = o;
            _taken = new HashSet<string>(known, StringComparer.Ordinal);
        }

        public void Refuse(string why) { if (Bad == null) Bad = why; }

        /// <summary>This field, taken; null when it is missing or empty.</summary>
        public JToken Take(string key)
        {
            _taken.Add(key);
            return Empty(_o[key]) ? null : _o[key];
        }

        /// <summary>The first of these fields that is written (as "at", else "place"); the others are written in vain.</summary>
        public JToken First(params string[] keys)
        {
            string key = keys.FirstOrDefault(k => _o[k] != null);
            return key == null ? null : Take(key);
        }

        /// <summary>A number under this name, whichever its letters' case (as an order's numbers are read).</summary>
        public bool TakeNumber(string name)
        {
            JProperty p = _o.Properties().LastOrDefault(x => !_taken.Contains(x.Name) && string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase) && IsNumber(x.Value));
            return p != null && _taken.Add(p.Name);
        }

        public void Vain(string name, JToken t) { if (!Empty(t)) Unused.Add(LieutenantWords.Plain(name) + " " + LieutenantWords.Value(t)); }

        /// <summary>What nobody took.</summary>
        public void Rest() { foreach (JProperty p in _o.Properties().Where(p => !_taken.Contains(p.Name)).ToList()) { _taken.Add(p.Name); Vain(p.Name, p.Value); } }

        public static bool IsNumber(JToken t) => t != null && (t.Type == JTokenType.Integer || t.Type == JTokenType.Float);
        public static bool Empty(JToken t) => t == null || t.Type == JTokenType.Null || (t is JContainer c ? c.Count == 0 : t.Type == JTokenType.String && string.IsNullOrWhiteSpace((string)t));
    }

    /// <summary>
    /// My lieutenant's orders in words, for the list of a proposal, and what of an order can be given at all (Dec 25, lieutenant.proposal-whole). Until then the list showed an order with its
    /// place or its enemy: of 162 proposals 37 had next orders it left out, and 60 gifts between lords stood there without their amount. The list and the hand-in (Lieutenant.Carry) read an
    /// order here, by the rules the game's door goes by (Orders, GarrisonOrders, PacLink), so that what I agree to is what is given. Game's thread.
    /// </summary>
    internal static class LieutenantWords
    {
        private static string Str(JToken t) => t == null || t.Type == JTokenType.Null || t is JContainer ? null : ((string)t)?.Trim().Trim('[', ']');

        /// <summary>What an order as written is to do.</summary>
        internal static string VerbOf(JObject o) => Str(o?["do"] ?? o?["order"] ?? o?["verb"]);

        internal static string Plain(string name) => (name ?? "?").Replace('_', ' ');

        // ---------- my lieutenant's own orders ----------

        /// <summary>
        /// A tool as an answer writes it, read as the library will (OwnLibrary.Written). One with a value of the wrong kind ("about" as a list) can't be read: a tool the checker doesn't pass, with
        /// the reason. The list is read whenever the window is drawn, and thrown from here it kept my next words from being written (Dec 25).
        /// </summary>
        internal static ToolDef Definition(JObject t, string realm)
        {
            string name = null, why;
            try
            {
                JObject def = OwnLibrary.Written(t, out name);
                if (name.Length > 0) return ToolDef.FromJson(def.ToString(), name, realm ?? "player");
                why = "it has no name";
            }
            catch (Exception e)
            {
                Diag.Swallowed("reading a tool of the lieutenant's for the list", e);
                why = "a value in it is of the wrong kind: " + e.Message.TrimEnd('.');
            }
            var unread = new ToolDef { Name = string.IsNullOrEmpty(name) ? "a tool with no name" : name, Author = realm ?? "player", About = "it can't be read" };
            unread.Problems.Add(why);
            return unread;
        }

        /// <summary>My lieutenant's own orders by name: those the same answer brings along (tools; one it retires is none), and those the realm keeps.</summary>
        public static Func<string, ToolDef> Own(string realm, JArray tools)
        {
            var brought = new Dictionary<string, ToolDef>(StringComparer.OrdinalIgnoreCase);
            foreach (JObject t in (tools ?? new JArray()).OfType<JObject>())
            {
                ToolDef d = Definition(t, realm);
                brought[d.Name] = t["retire"]?.Type == JTokenType.Boolean && (bool)t["retire"] ? null : d;
            }
            return name => brought.TryGetValue(name, out ToolDef d) ? d : OwnLibrary.Find(realm, name);
        }

        // ---------- an order and what comes after it ----------

        /// <summary>One order of a proposal, whole: who, where, with whom, its numbers and all that is to come after it.</summary>
        public static string Line(JObject written, Func<string, ToolDef> own)
        {
            JObject o = Cut(written, own, out JToken next, out string why);
            string text = Read(o, null, own, out string lord, out string bad);
            var rest = o["then"] as JObject;
            if (bad != null)
            {
                // the whole order is refused for what is written in it, and all that was to follow with it
                string after = rest != null ? "; then " + Chain(rest, lord, own) : "";
                return text + Mark(bad, after.Length > 0 || next != null) + after + (next != null ? "; then " + Left(next, LastLord(o, lord), own) : "");
            }
            if (rest != null) text += "; then " + Chain(rest, lord, own);
            if (next == null) return text;
            JToken later = (next as JObject)?["then"];
            if (Unread(next) != null) return text + "; then " + Short(next) + Mark(why, false);
            string link = Read((JObject)next, LastLord(o, lord), own, out string his, out _);
            return text + "; then " + link + Mark(why, !OrderFields.Empty(later)) + (OrderFields.Empty(later) ? "" : "; then " + Left(later, his, own));
        }

        private static string Mark(string why, bool more) => " (won't be given" + (more ? ", nor what follows it" : "") + ": " + why + ")";

        private static string LastLord(JObject o, string lord)
        {
            for (JObject at = o["then"] as JObject; at != null; at = at["then"] as JObject) lord = Str(at["lord"]) ?? lord;
            return lord;
        }

        /// <summary>An order and those after it, without a mark; whose each is stands with it where he is another than the one before (lord).</summary>
        private static string Chain(JObject o, string lord, Func<string, ToolDef> own)
        {
            string text = Read(o, lord, own, out string his, out _);
            return OrderFields.Empty(o["then"]) ? text : text + "; then " + Left(o["then"], his, own);
        }

        private static string Left(JToken t, string lord, Func<string, ToolDef> own) => t is JObject o ? Chain(o, lord, own) : Short(t);

        /// <summary>
        /// An order as it is given: without the first of its next ones (then) that can't be, and what comes after that. next: what was left out, and why; null when all of it can be given.
        /// Left out are the next one of an order that takes none (Orders.TakesNext), a gift from my purse, grain of mine and an order for a garrison or a building (gold.who-gives, lieutenant.grain-nothing-after, plans.orders-alone), one
        /// whose name nobody knows or that can't follow this one (Unfit), one the game refuses for what is written in it, and what can't be read: a list, a word, or an order that doesn't say
        /// what to do. Until Dec 25 a list or a word was dropped without a word, an unknown name took the order before it along, and an unreadable one the rest of the answer. An empty "then"
        /// is none. own: my lieutenant's own orders, by name.
        /// </summary>
        public static JObject Cut(JObject written, Func<string, ToolDef> own, out JToken next, out string why)
        {
            next = null;
            why = null;
            if (written["then"] == null) return written;
            var o = (JObject)written.DeepClone();
            string lord = null;
            for (JObject at = o; ; at = (JObject)at["then"])
            {
                lord = Str(at["lord"]) ?? lord;
                JToken then = at["then"];
                bool none = OrderFields.Empty(then);
                if (then is JObject t && t["do"] == null)
                {
                    // its name may stand under "order" or "verb", as an order's own may, but the game looks for a next one's under "do" alone
                    string key = t["order"] != null ? "order" : "verb";
                    if (!string.IsNullOrEmpty(Str(t[key]))) { t["do"] = t[key]; t.Remove(key); }
                }
                if (!none && (why = Never(at, then, lord, own)) == null) continue;
                if (!none) next = then;
                at.Remove("then");
                return o;
            }
        }

        /// <summary>Why this can't come after that order; null when it can (the game still checks it when its turn comes).</summary>
        private static string Never(JObject at, JToken then, string lord, Func<string, ToolDef> own)
        {
            string verb = VerbOf(at);
            if (GarrisonOrders.IsVerb(verb) || GarrisonOrders.IsVerb(VerbOf(then as JObject))) return GarrisonOrders.Alone;
            if (LieutenantGold.Words(at) != null) return "a gift from the ruler's purse takes no next order";
            if (LieutenantGrain.Words(at) != null) return "sending the ruler's grain takes no next order";
            if (!Orders.TakesNext(verb, HasLords(at))) return verb + " takes no next order";
            string no = Unread(then) ?? (LieutenantGold.Words((JObject)then) != null ? "a gift from the ruler's purse stands by itself in the answer" : LieutenantGrain.Words((JObject)then) != null ? "sending the ruler's grain stands by itself in the answer" : null)
                        ?? Unfit(verb, (JObject)then, own);
            if (no == null) Read((JObject)then, lord, own, out _, out no);
            return no;
        }

        /// <summary>
        /// Why the order named can't follow that one, by their names alone (the game's own rule, Orders.PrepareTool): one that holds its lord goes on with another of its kind, or lets him go
        /// (free, disband); after one that is done at once comes any. Null when it can.
        /// </summary>
        private static string Unfit(string before, JObject then, Func<string, ToolDef> own)
        {
            string after = (before ?? "").Trim().ToLowerInvariant(), name = VerbOf(then).ToLowerInvariant();
            if (Library.Get(name) != null || name == "free" || name == "disband" || own(name) != null || OwnLibrary.ByHash(Str(then["tool_hash"])) != null) return null;
            if (name != "gift" && name != "grain" && name != "adjust" && !Orders.DoneAtOnce.Contains(name)) return "no order is called " + name;
            return after == "gift" || after == "grain" || Orders.DoneAtOnce.Contains(after) ? null : name + " can't follow an order that keeps its lord busy";
        }

        /// <summary>Why this can't be read as an order; null when it can.</summary>
        internal static string Unread(JToken t)
        {
            if (!(t is JObject o)) return t is JArray ? "a list can't come next, only one order, which can have a next one of its own" : "only an order can come next, written out like any other";
            if (string.IsNullOrEmpty(VerbOf(o))) return "it doesn't say what to do: \"do\" is one word";
            try { AgentChannel.OrderFrom(o, null, -1, "then"); return null; }
            catch (Exception e) when (e is ArgumentException || e is FormatException || e is InvalidCastException || e is OverflowException) { return "it could not be read: " + e.Message.TrimEnd('.'); }
        }

        /// <summary>What was left out, in a word or two.</summary>
        internal static string Called(JToken next) => next is JObject o ? (string.IsNullOrEmpty(VerbOf(o)) ? "an order" : VerbOf(o)) : next is JArray ? "a list" : "the word " + Short(next);

        private static string Short(JToken t)
        {
            string s = t.ToString(Newtonsoft.Json.Formatting.None);
            return s.Length > 160 ? s.Substring(0, 160) + "..." : s;
        }

        private static bool HasLords(JObject o) => o["lords"] is JArray a ? a.Any(x => !string.IsNullOrEmpty(Str(x))) : !string.IsNullOrEmpty(Str(o["lords"]));

        // ---------- one order ----------

        /// <summary>
        /// One order without what comes after it: what the game does with each field, then what is written in vain. before: the lord of the order before it (null: none), whose name isn't said
        /// again; his: whose this one is. bad: why the game would refuse it for what is written in it; null when nothing in it says so.
        /// </summary>
        private static string Read(JObject o, string before, Func<string, ToolDef> own, out string his, out string bad)
        {
            his = Str(o["lord"]) ?? before;
            string verb = VerbOf(o), whose = his != before ? Name(his) + ": " : "", text;
            if ((bad = Unread(o)) != null) return whose + Plain(verb);
            var f = new OrderFields(o, "why", "poke", "then", "tool_hash");
            f.First("do", "order", "verb");
            string kind = verb.ToLowerInvariant();
            // the realm's garrisons and the ruler's clan's buildings (0.32.0): orders that name a holding
            if (GarrisonOrders.IsVerb(kind)) text = GarrisonOrders.Words(kind, f);
            else
            {
                f.Take("lord");
                text = kind == "party_ai" ? whose + PartyAi(f) : Lords(o, f, kind, whose, his, own);
            }
            f.Rest();
            bad = f.Bad;
            return text + (f.Unused.Count > 0 ? " (not used: " + string.Join("; ", f.Unused) + ")" : "");
        }

        /// <summary>An order to a lord, my own army or my purse.</summary>
        private static string Lords(JObject o, OrderFields f, string kind, string whose, string his, Func<string, ToolDef> own)
        {
            AgentChannel.AgentOrder a = AgentChannel.OrderFrom(o, null, -1, "words");
            OrderFields set = o["settings"] is JObject so ? new OrderFields(so) : null;
            if (set != null) f.Take("settings");
            var shown = new List<string>();
            double? Number(string name)
            {
                if (!a.Settings.TryGetValue(name, out double v)) return null;
                if (!f.TakeNumber(name)) set?.TakeNumber(name);   // at the order's top level it wins over "settings"
                return v;
            }
            void Show(string name, double v, double written) => shown.Add(Plain(name) + " " + Text(v) + (Math.Abs(v - written) > 1e-9 ? ", not " + Text(written) : ""));
            // one name only stands under "at" and "target": of a list the first
            string Named(params string[] keys)
            {
                JToken t = f.First(keys);
                if (t is JArray more) foreach (JToken x in more.Skip(1)) f.Vain(keys[0], x);
                return t is JArray list ? Str(list[0]) : Str(t);
            }
            string At() => Named("at", "place");
            string With()
            {
                f.Take("lords");
                var names = new List<string>();
                foreach (string l in a.Lords) if (string.Equals(l.Trim('[', ']'), his, StringComparison.OrdinalIgnoreCase)) f.Unused.Add("lords " + Name(l) + " himself"); else if (!names.Contains(Name(l))) names.Add(Name(l));
                return string.Join(", ", names);
            }
            string Done(string text)
            {
                if (set != null) { set.Rest(); f.Unused.AddRange(set.Unused); }
                return whose + text + (shown.Count > 0 ? " (" + string.Join(", ", shown) + ")" : "");
            }

            if (LieutenantGold.Words(o) is string gold)   // from my purse (Dec 24)
            {
                if (string.IsNullOrEmpty(a.Target != null ? Named("target") : At())) f.Refuse("it names nobody to give to");
                if (Number("amount") == null) f.Refuse("it names no amount");   // 0 takes back a gift that still waits
                Number("keep");
                whose = "";
                return Done(o["target"] == null && o["at"] == null && a.At != null ? LieutenantGold.Words(new JObject(o) { ["at"] = a.At }) : gold);
            }
            if (LieutenantGrain.Words(o) is string mine)   // from my inventory (Dec 30)
            {
                if (LieutenantGrain.Unread(o) is string wrong) f.Refuse(wrong);
                if (string.IsNullOrEmpty(a.Target != null ? Named("target") : At())) f.Refuse("it names nobody to send to");
                if (Number("amount") is double most) { if (most != 0 && !(most >= 1)) f.Refuse("it sends at least 1"); } else f.Refuse("it names no amount");   // 0 takes back what still waits
                Number("keep_days");
                whose = "";
                return Done(o["target"] == null && o["at"] == null && a.At != null ? LieutenantGrain.Words(new JObject(o) { ["at"] = a.At }) : mine);
            }
            string lords;
            switch (kind)
            {
                case "my_army":   // the ruler's own army (0.13.9)
                    whose = "";
                    lords = With();
                    if (lords.Length == 0) f.Refuse("it names no lord to call");
                    string meets = At();
                    if (meets != null && !Known(meets)) { f.Vain("at", meets); meets = null; }
                    return Done("Your army" + (meets != null ? " (gathering at " + Name(meets) + ")" : "") + ": call " + (lords.Length > 0 ? lords : "no one"));
                case "free":
                case "disband":
                    return Done(kind);
                case "release":
                case "add":
                    lords = With();
                    if (lords.Length == 0 && kind == "add") f.Refuse("it names no lord to add");
                    return Done(kind + (lords.Length > 0 ? " " + lords : ""));
                case "boost":
                    if (Number("cohesion") is double points) { if (points < 1) f.Refuse("boost buys at least 1 point"); Show("cohesion", Math.Min(100, Math.Round(points)), points); }
                    return Done(kind);
                case "adjust":
                    foreach (string name in a.Settings.Keys.ToList()) Show(name, Number(name).Value, a.Settings[name]);
                    if (shown.Count == 0) f.Refuse("it names no number to change"); else shown.Add("within what the order he holds allows");
                    return Done(kind);
                case "wages":
                    lords = With();
                    string word = null;
                    if (Number("cap") is double cap) Show("cap", Math.Round(Math.Max(0, cap)), cap);
                    else
                    {
                        word = (a.Target != null ? Named("target") : At())?.Trim('"').ToLowerInvariant();
                        if (word == "none" || word == "no cap" || word == "lift") word = "none (no cap)";
                        else if (word == "game" || word == "the game's") word = "game (its own cap)";
                        else f.Refuse("it names no cap, nor none or game");
                    }
                    return Done(kind + (word != null ? " " + word : "") + (lords.Length > 0 ? ", also for " + lords : ""));
                case "gift":
                    string to = a.Target != null ? Named("target") : At();
                    if (string.IsNullOrEmpty(to)) f.Refuse("it names nobody to give to");
                    if (Number("amount") is double amount && amount >= 1) Show("amount", Math.Round(amount), amount); else f.Refuse("it names no amount");
                    // what the giver holds back, as the game does when nothing is said: he gives less when he has not enough above it
                    if (Number("keep") is double keep) Show("keep", Math.Max(0, keep), keep); else shown.Add("keep " + Text(ToolDef.GiftKeep));
                    return Done(kind + (string.IsNullOrEmpty(to) ? "" : " " + Name(to)));
                case "grain":   // from one lord of the realm to another (Dec 30)
                    string getter = a.Target != null ? Named("target") : At();
                    if (string.IsNullOrEmpty(getter)) f.Refuse("it names nobody to send to");
                    if (Number("amount") is double load && load >= 1) Show("amount", Math.Round(load), load); else f.Refuse("it names no amount");
                    double? days = Number("keep_days");
                    double kept = GrainGifts.Keep(days, out _);
                    Show("keep_days", kept, days ?? kept);
                    return Done(kind + (string.IsNullOrEmpty(getter) ? "" : " " + Name(getter)));
            }

            // an order that holds its lord: ours, else one of my lieutenant's own
            ToolDef def = Library.Get(kind) ?? OwnLibrary.ByHash(Str(o["tool_hash"])) ?? own(kind);
            if (def == null)
            {
                // nobody can say what it would take, so all it names is shown as if it did
                f.Refuse("no order is called " + kind);
                string where = At(), whom = Named("target"), who = With();
                f.Take("places");
                foreach (string name in a.Settings.Keys.ToList()) Show(name, Number(name).Value, a.Settings[name]);
                return Done(Plain(VerbOf(o)) + (where != null ? " " + Name(where) : "") + (whom != null ? " " + Name(whom) : "") + (who.Length > 0 ? ", with " + who : "") + (a.Places.Count > 0 ? ", places " + string.Join(", ", a.Places.Select(Name)) : ""));
            }
            if (!def.Valid) f.Refuse("the checker doesn't pass " + kind);
            string place = null, foe = null;
            if (def.At != null)
            {
                place = a.At != null ? At() : def.Target == null ? Named("target") : a.Target;   // the one stands for the other where only one is written
                if (string.IsNullOrWhiteSpace(place)) f.Refuse("it names no place");
            }
            if (def.Target != null)
            {
                foe = a.Target != null ? Named("target") : def.At == null ? At() : a.At;
                if (string.IsNullOrWhiteSpace(foe)) f.Refuse("it names no lord to go after");
            }
            lords = def.Lords ? With() : "";
            if (kind == "gather" && lords.Length == 0) f.Refuse("it names no lord to call");
            var places = new List<string>();
            if (def.Places != null)
            {
                f.Take("places");
                places = a.Places.Select(Name).Distinct().ToList();
                if (places.Count == 0 && def.PlacesDefault == null) f.Refuse("it names no places");
            }
            foreach (string name in a.Settings.Keys.ToList())
            {
                double v = Number(name).Value;
                if (def.Settings.TryGetValue(name, out SettingDef s)) Show(name, Math.Max(s.Min, Math.Min(s.Max, v)), v);
                else { Show(name, v, v); f.Refuse(kind + " has no number called " + Plain(name)); }
            }
            // what it starts with where it names nothing (Dec 30, lieutenant.starts-said), as it will be given; one that won't be starts with nothing
            List<string> starts = f.Bad == null && Library.Get(kind) == def ? OrderStarts.For(kind, a.Settings, !OrderFields.Empty(o["then"])) : new List<string>();
            if (starts.Count > 0) shown.Add(OrderStarts.Said(starts, a.Settings, Plain));
            return Done(Plain(VerbOf(o)) + (string.IsNullOrWhiteSpace(place) ? "" : " " + Name(place)) + (string.IsNullOrWhiteSpace(foe) || foe == place ? "" : " " + Name(foe)) + (lords.Length > 0 ? ", with " + lords : "")
                        + (places.Count > 0 ? ", places " + string.Join(", ", places) : ""));
        }

        /// <summary>A party_ai order, as Party AI Controls' panel is set by it (PacLink.Apply).</summary>
        private static string PartyAi(OrderFields f)
        {
            var parts = new List<KeyValuePair<string, string>>();   // the field, and what is set
            void Set(string field, string words) => parts.Add(new KeyValuePair<string, string>(field, words));
            // as PacLink reads them: a field written as null is there, and stands for "none"
            bool Written(string field, out JToken t) { t = f.Raw[field]; f.Take(field); return t != null; }
            bool None(JToken t) => t.Type == JTokenType.Null || string.Equals(Str(t), "none", StringComparison.OrdinalIgnoreCase);
            string Each(JToken t)
            {
                if (!(t is JObject j)) { f.Refuse("an order of Party AI Controls is written out, with \"do\""); return Value(t); }
                var x = new OrderFields(j, "why");
                string name = Str(x.First("do", "order"))?.ToLowerInvariant();
                PacRules.KindDef def = PacRules.Kinds.FirstOrDefault(k => k.Word == name);
                if (def == null) f.Refuse("Party AI Controls has no order called " + (name ?? "?"));
                string where = null;
                if (def == null || def.Needs != null)
                {
                    where = Str(j["at"] ?? j["place"]) != null ? Str(x.First("at", "place")) : Str(x.Take("target"));
                    if (def != null && string.IsNullOrEmpty(where)) f.Refuse(name + " names no place or lord");
                }
                x.Rest();
                f.Unused.AddRange(x.Unused);
                return Plain(name) + (string.IsNullOrEmpty(where) ? "" : " " + Name(where));
            }
            if (Written("order", out JToken order)) Set("order", None(order) ? "no order" : "order " + Each(order));
            if (Written("queue", out JToken queue))
            {
                if (queue is JArray q) Set("queue", q.Count == 0 ? "queue emptied" : "queue " + string.Join(", then ", q.Select(Each)));
                else { f.Refuse("queue is a list of orders"); Set("queue", "queue " + Value(queue)); }
            }
            if (Written("fallback", out JToken fallback)) Set("fallback", None(fallback) ? "no backup order" : "backup order " + Each(fallback));
            if (Written("new_template", out JToken made))
            {
                var x = new OrderFields(made as JObject ?? new JObject(), "why");
                string name = Str(x.Take("name"));
                List<string> troops = (x.Take("troops") as JArray)?.Select(t => Name(Str(t))).Distinct().ToList() ?? new List<string>();
                if (string.IsNullOrEmpty(name) || troops.Count == 0) f.Refuse("a new template needs a name and its troops");
                Set("new_template", "new template " + (name ?? "?") + " (" + string.Join(", ", troops) + ")");
                x.Rest();
                f.Unused.AddRange(x.Unused);   // a "template" beside it is written in vain
            }
            else if (Written("template", out JToken template)) Set("template", None(template) ? "no template" : "template " + Str(template));
            if (Written("composition", out JToken mix))
            {
                bool fits = PacRules.Composition(mix as JObject, out float[] shares, out string no);
                if (!fits) f.Refuse(no);
                Set("composition", "troop mix " + (fits ? string.Join(", ", new[] { "infantry", "ranged", "cavalry", "horse archers" }.Select((n, i) => n + " " + Math.Round(shares[i] * 100) + "%").Where((n, i) => shares[i] > 0)) : Value(mix)));
            }
            if (Written("options", out JToken options))
            {
                if (!(options is JObject all)) { f.Refuse("options are names with values"); Set("options", Value(options)); }
                else
                    foreach (JProperty p in all.Properties())
                    {
                        bool fits = PacRules.Option(p.Name, p.Value, out _, out _, out string words, out string no);
                        if (!fits) f.Refuse(no);
                        Set("options", Plain(fits ? words : p.Name + " " + Value(p.Value)));
                    }
            }
            if (f.Raw["managed"]?.Type == JTokenType.Boolean && !(bool)f.Raw["managed"])
            {
                f.Take("managed");
                f.Unused.InsertRange(0, parts.Select(p => p.Value));   // he is out of it, whatever else is written
                return "in Party AI Controls, handed back to the game's own AI, his order, queue and backup order there cleared";
            }
            if (parts.Count == 0) f.Refuse("it sets nothing");
            return "in Party AI Controls, " + (parts.Count > 0 ? string.Join("; ", parts.Select(p => p.Value)) : "nothing");
        }

        // ---------- names and numbers ----------

        internal static string Text(double d) => Math.Abs(d) >= 1000 && Math.Abs(d - Math.Round(d)) < 1e-9 ? d.ToString("N0", BannerlordAgents.Text.Inv) : ToolDef.Num(d);

        /// <summary>Any value as written: ids by their names.</summary>
        internal static string Value(JToken t)
        {
            switch (t)
            {
                case null: return "nothing";
                case JArray a: return string.Join(", ", a.Select(Value));
                case JObject o: return string.Join(", ", o.Properties().Select(p => (Known(p.Name) ? Name(p.Name) : Plain(p.Name)) + " " + Value(p.Value)));
            }
            if (OrderFields.IsNumber(t)) return Text((double)t);
            if (t.Type == JTokenType.Boolean) return (bool)t ? "yes" : "no";
            string s = Name(t.ToString());
            return s.Length > 120 ? s.Substring(0, 120) + "..." : s;
        }

        /// <summary>Troops with their numbers: "30 Iron Guard, 12 Dale Archer".</summary>
        internal static string Troops(IEnumerable<KeyValuePair<string, int>> troops) => string.Join(", ", troops.Select(t => Text(t.Value) + " " + Name(t.Key)));

        private static string Bare(string id) => (id ?? "").Trim().Trim('[', ']').Trim();

        internal static bool Known(string id) => Found(Bare(id)) != null;

        /// <summary>A lord, a holding, a troop or a people by its name; what the game doesn't know, as written.</summary>
        internal static string Name(string id)
        {
            id = Bare(id);
            return id.Length == 0 ? "?" : Found(id) ?? id;
        }

        private static string Found(string id)
        {
            if (id.Length == 0 || Campaign.Current == null) return null;
            if (Hero.Find(id) is Hero h) return Names.Hero(h);
            if (MBObjectManager.Instance == null) return null;
            if (Settlement.Find(id) is Settlement s) return Names.Settlement(s);
            return MBObjectManager.Instance.GetObject<CharacterObject>(id) is CharacterObject c ? c.Name?.ToString() ?? id : MBObjectManager.Instance.GetObject<CultureObject>(id) is CultureObject p ? p.Name?.ToString() ?? id : null;
        }
    }
}
