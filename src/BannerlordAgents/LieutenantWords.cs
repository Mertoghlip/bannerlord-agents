using System;
using System.Collections.Generic;
using System.Linq;
using BannerlordAgents.Garrisons;
using Newtonsoft.Json.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.ObjectSystem;

namespace BannerlordAgents
{
    /// <summary>
    /// My lieutenant's orders in words, for the list of a proposal, and what of an order can be given at all (Dec 25, lieutenant.proposal-whole). Until then the list showed an order with its
    /// place or its enemy: of 162 proposals 37 had next orders it left out, and 60 gifts between lords stood there without their amount. Read the way the order itself is read
    /// (AgentChannel.OrderFrom), so that what I agree to is what is given. Game's thread.
    /// </summary>
    internal static class LieutenantWords
    {
        private static string Str(JToken t) => t == null || t.Type == JTokenType.Null || t is JContainer ? null : ((string)t)?.Trim().Trim('[', ']');

        /// <summary>What an order as written is to do.</summary>
        internal static string VerbOf(JObject o) => Str(o?["do"] ?? o?["order"] ?? o?["verb"]);

        private static string Plain(string name) => (name ?? "?").Replace('_', ' ');

        /// <summary>Is a name one of my lieutenant's own orders: one the realm keeps, or one the same answer brings along (tools)?</summary>
        public static Func<string, bool> Own(string realm, JArray tools)
        {
            var brought = new HashSet<string>((tools ?? new JArray()).OfType<JObject>().Select(t => Str(t["name"]) ?? Str((t["definition"] as JObject)?["name"])).Where(n => !string.IsNullOrEmpty(n)), StringComparer.OrdinalIgnoreCase);
            return name => brought.Contains(name) || Tools.OwnLibrary.Find(realm, name) != null;
        }

        /// <summary>One order of a proposal, whole: who, where, with whom, its numbers and all that is to come after it.</summary>
        public static string Line(JObject written, Func<string, bool> own)
        {
            JObject o = Cut(written, own, out JToken next, out string why);
            string text = Chain(o, null);
            if (next == null) return text;
            string lord = null;
            for (JObject at = o; at != null; at = at["then"] as JObject) lord = Str(at["lord"]) ?? lord;
            var order = next as JObject;
            if (Unread(next) != null) return text + "; then " + Short(next) + " (won't be given: " + why + ")";
            string his = Str(order["lord"]) ?? lord;
            var rest = order["then"] as JObject;
            return text + "; then " + One(order, his != lord ? Name(his) + ": " : "") + " (won't be given" + (rest != null ? ", nor what follows it" : "") + ": " + why + ")" + (rest != null ? "; then " + Chain(rest, his) : "");
        }

        /// <summary>
        /// An order as it is given: without the first of its next ones (then) that can't be, and what comes after that. next: what was left out, and why; null when all of it can be given.
        /// Left out are the next one of an order that takes none (Orders.TakesNext), an order for a garrison or a building (plans.orders-alone), one whose name nobody knows or that can't follow
        /// this one (Unfit), and what can't be read: a list, a word, or an order that doesn't say what to do. Until Dec 25 a list or a word was dropped without a word, an unknown name took the
        /// order before it along, and an unreadable one the rest of the answer. An empty "then" is none. own: my lieutenant's own orders, by name.
        /// </summary>
        public static JObject Cut(JObject written, Func<string, bool> own, out JToken next, out string why)
        {
            next = null;
            why = null;
            if (written["then"] == null) return written;
            var o = (JObject)written.DeepClone();
            for (JObject at = o; ; at = (JObject)at["then"])
            {
                JToken then = at["then"];
                bool none = then == null || then.Type == JTokenType.Null || (then is JContainer c ? c.Count == 0 : string.IsNullOrWhiteSpace(then.ToString()));
                if (!none && (why = Never(at, then, own)) == null) continue;
                if (!none) next = then;
                at.Remove("then");
                return o;
            }
        }

        /// <summary>Why this can't come after that order; null when it can (the game still checks it when its turn comes).</summary>
        private static string Never(JObject at, JToken then, Func<string, bool> own)
        {
            string verb = VerbOf(at);
            return GarrisonOrders.IsVerb(verb) || GarrisonOrders.IsVerb(VerbOf(then as JObject)) ? GarrisonOrders.Alone
                 : LieutenantGold.Words(at) != null ? "a gift from the ruler's purse takes no next order"
                 : !Orders.TakesNext(verb, Lords(at)) ? verb + " takes no next order" : Unread(then) ?? Unfit(verb, (JObject)then, own);
        }

        /// <summary>
        /// Why the order named can't follow that one, by their names alone (the game's own rule, Orders.PrepareTool): one that holds its lord goes on with another of its kind, or lets him go
        /// (free, disband); after one that is done at once comes any. Null when it can.
        /// </summary>
        private static string Unfit(string before, JObject then, Func<string, bool> own)
        {
            string after = (before ?? "").Trim().ToLowerInvariant(), name = VerbOf(then).ToLowerInvariant();
            if (Tools.Library.Get(name) != null || name == "free" || name == "disband" || own(name) || Tools.OwnLibrary.ByHash(Str(then["tool_hash"])) != null) return null;
            if (name != "gift" && name != "adjust" && !Orders.DoneAtOnce.Contains(name)) return "no order is called " + name;
            return after == "gift" || Orders.DoneAtOnce.Contains(after) ? null : name + " can't follow an order that keeps its lord busy";
        }

        /// <summary>Why this can't be read as an order; null when it can.</summary>
        private static string Unread(JToken t)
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

        private static bool Lords(JObject o) => o["lords"] is JArray a ? a.Any(x => !string.IsNullOrEmpty(Str(x))) : !string.IsNullOrEmpty(Str(o["lords"]));

        /// <summary>An order and those after it; whose each is stands with it where he is another than the one before (lord).</summary>
        private static string Chain(JObject o, string lord)
        {
            var parts = new List<string>();
            for (JObject at = o; at != null; at = at["then"] as JObject)
            {
                string his = Str(at["lord"]) ?? lord;
                parts.Add(One(at, his != lord ? Name(his) + ": " : ""));
                lord = his;
            }
            return string.Join("; then ", parts);
        }

        private static string One(JObject o, string whose)
        {
            string verb = VerbOf(o);
            if (string.Equals(verb, "party_ai", StringComparison.OrdinalIgnoreCase)) return whose + PartyAi(o);
            // the realm's garrisons and the ruler's clan's buildings (0.32.0): orders that name a holding
            if (GarrisonOrders.IsVerb(verb)) return GarrisonOrders.Words(o);
            if (LieutenantGold.Words(o) is string gold) return gold;   // from my purse (Dec 24)
            if (Unread(o) is string bad) return whose + Plain(verb) + " (won't be given: " + bad + ")";
            AgentChannel.AgentOrder a = AgentChannel.OrderFrom(o, null, -1, "words");
            string lords = string.Join(", ", a.Lords.Select(Name)), place = a.At != null ? Name(a.At) : null, target = a.Target != null ? Name(a.Target) : null;
            // the ruler's own army (0.13.9)
            if (string.Equals(verb, "my_army", StringComparison.OrdinalIgnoreCase)) return "Your army" + (place != null ? " (gathering at " + place + ")" : "") + ": call " + (lords.Length > 0 ? lords : "no one");
            bool army = string.Equals(verb, "add", StringComparison.OrdinalIgnoreCase) || string.Equals(verb, "release", StringComparison.OrdinalIgnoreCase);   // these lords are what it is about
            return whose + Plain(verb) + (place != null ? " " + place : "") + (target != null && target != place ? " " + target : "") + (lords.Length == 0 ? "" : army ? " " + lords : ", with " + lords)
                   + (a.Places.Count > 0 ? ", places " + string.Join(", ", a.Places.Select(Name)) : "")
                   + (a.Settings.Count > 0 ? " (" + string.Join(", ", a.Settings.Select(s => Plain(s.Key) + " " + Number(s.Value))) + ")" : "");
        }

        private static string Number(double d) => Math.Abs(d) >= 1000 && Math.Abs(d - Math.Round(d)) < 1e-9 ? d.ToString("N0", Text.Inv) : Tools.ToolDef.Num(d);

        /// <summary>A lord or a holding by its name; one the game doesn't know, by its id.</summary>
        private static string Name(string id)
        {
            id = (id ?? "").Trim().Trim('[', ']');
            if (id.Length == 0 || Campaign.Current == null) return id.Length == 0 ? "?" : id;
            if (Hero.Find(id) is Hero h) return Names.Hero(h);
            return MBObjectManager.Instance != null && Settlement.Find(id) is Settlement s ? Names.Settlement(s) : id;
        }

        /// <summary>A party_ai order in words.</summary>
        private static string PartyAi(JObject o)
        {
            string Place(JToken t) => Str(t) is string id ? " " + Name(id) : "";
            string Each(JToken t) => t is JObject j ? Plain(Str(j["do"])) + Place(j["at"] ?? j["target"]) : Str(t) ?? "?";
            var parts = new List<string>();
            if (o["order"] != null) parts.Add("order " + Each(o["order"]));
            if (o["queue"] is JArray q) parts.Add(q.Count == 0 ? "queue emptied" : "queue " + string.Join(", then ", q.Select(Each)));
            if (o["fallback"] != null) parts.Add("backup order " + Each(o["fallback"]));
            if (o["new_template"] is JObject nt) parts.Add("new template " + Str(nt["name"]));
            else if (o["template"] != null) parts.Add("template " + Str(o["template"]));
            if (o["composition"] is JObject c) parts.Add("troop mix " + string.Join(", ", c.Properties().Select(p => Plain(p.Name) + " " + p.Value + "%")));
            if (o["options"] is JObject op) parts.Add(string.Join(", ", op.Properties().Select(p => Plain(p.Name) + " " + (p.Value.Type == JTokenType.Boolean ? ((bool)p.Value ? "yes" : "no") : p.Value.ToString()))));
            if (o["managed"] != null && o["managed"].Type == JTokenType.Boolean && !(bool)o["managed"]) parts.Add("handed back to the game's own AI");
            return "in Party AI Controls, " + (parts.Count > 0 ? string.Join("; ", parts) : "nothing");
        }
    }
}
