using System;
using System.Collections.Generic;
using System.Linq;
using BannerlordAgents.Tools;
using Newtonsoft.Json.Linq;

namespace BannerlordAgents
{
    /// <summary>
    /// The numbers my lieutenant's orders start with where they name none (Dec 30, unit order-starts, the entries lieutenant.*-start and .starts-*). In the library these options are off for every
    /// agent alike (decision.same-for-all), so that the realms against me play as before; only an order out of an answer of my lieutenant's gets them, as it is given (Orders.FromAgent), with every
    /// next order in it. From then on they are the order's own numbers. An order that began before this has none, whatever comes next in it.
    /// </summary>
    internal static class OrderStarts
    {
        /// <summary>lieutenant.limit-start: the limit for pulling back of a siege order that names no number for withdrawing or pulling back.</summary>
        public static double PullBack = 0.75;
        /// <summary>lieutenant.food-start: the days of food beyond the way home a lord in a siege camp must still have.</summary>
        public static double FoodHome = 1;
        /// <summary>lieutenant.stand-start: how many hours an army gathered with no next order stands ready.</summary>
        public static double StandHours = 48;

        private const string Pull = "pull_back", Withdraw = "withdraw_on_relief", Food = "food_home", Stand = "stand_hours";

        /// <summary>
        /// Puts the starting numbers an order lacks into its options, which hold only what the answer named; the names of those it put in. For a siege the limit, unless any number for withdrawing or
        /// pulling back is named, a zero too (then the camp stays), and the food; for a gathering the hours it stands ready. lieutenant false: none, for any order.
        /// </summary>
        public static List<string> Fill(string tool, IDictionary<string, double> options, bool lieutenant)
        {
            var put = new List<string>();
            if (!lieutenant || options == null) return put;
            bool Named(string name) => options.Keys.Any(k => string.Equals(k, name, StringComparison.OrdinalIgnoreCase));
            void Put(string name, double value)
            {
                if (Named(name)) return;
                options[name] = value;
                put.Add(name);
            }
            switch ((tool ?? "").Trim().ToLowerInvariant())
            {
                case "besiege":
                    if (!Named(Withdraw)) Put(Pull, PullBack);
                    Put(Food, FoodHome);
                    break;
                case "gather": Put(Stand, StandHours); break;
            }
            return put;
        }

        /// <summary>
        /// The same for an order as it is given or proposed (follows: whether another comes after it). An option the order doesn't have isn't put in, nor the hours an army stands ready for one that
        /// goes on with its next order.
        /// </summary>
        internal static List<string> For(string tool, IDictionary<string, double> options, bool follows)
        {
            List<string> put = Fill(tool, options, true);
            ToolDef def = Library.Get((tool ?? "").Trim().ToLowerInvariant());
            foreach (string name in put.Where(n => def?.Settings.ContainsKey(n) != true || (follows && n == Stand)).ToList())
            {
                options.Remove(name);
                put.Remove(name);
            }
            return put;
        }

        // under this name a next order carries which of its numbers were put in, until it starts (AgentChannel.OrderFrom); no order an agent writes has it
        internal const string Mark = "(starts)";

        /// <summary>An order out of an answer of my lieutenant's, with every next one in it.</summary>
        internal static void Give(AgentChannel.AgentOrder a)
        {
            if (a == null) return;
            if (a.Tool == null) a.Starts.AddRange(For(a.Do, a.Settings, a.Then != null));   // one of its own making has only the numbers it wrote for it, its next orders have theirs all the same
            if (a.Then == null) return;
            var chain = (JObject)a.Then.DeepClone();   // the answer itself stays as it was written
            for (JObject at = chain; at != null; at = at["then"] as JObject)
            {
                AgentChannel.AgentOrder next = AgentChannel.OrderFrom(at, null, -1, "then");
                if (next.Tool != null) continue;
                List<string> put = For(next.Do, next.Settings, next.Then != null);
                if (put.Count == 0) continue;
                if (!(at["settings"] is JObject set)) at["settings"] = set = new JObject();
                foreach (string name in put) set[name] = next.Settings[name];
                at[Mark] = new JArray(put);
            }
            a.Then = chain;
        }

        // ---------- in words ----------

        /// <summary>What an order started with, for its answer, its proposal and its line among the orders in force.</summary>
        internal static string Said(IEnumerable<string> starts, IDictionary<string, double> options, Func<string, string> plain = null)
            => "started with the ruler's values: " + string.Join(", ", starts.Select(n => (plain != null ? plain(n) : n) + " " + (options.TryGetValue(n, out double v) ? ToolDef.Num(v) : "?"))) + "; 0 switches one off";

        /// <summary>The same of a next order that waits for its turn, with a space before it; empty when nothing was put into it.</summary>
        internal static string SaidOf(JObject next)
            => next?[Mark] is JArray put && put.Count > 0 && next["settings"] is JObject set
                ? " (" + Said(put.Select(x => (string)x), set.Properties().Where(p => p.Value.Type == JTokenType.Integer || p.Value.Type == JTokenType.Float).ToDictionary(p => p.Name, p => (double)p.Value)) + ")" : "";

        /// <summary>
        /// Is this number of an order in force said although it is the library's own? One the order named or started with is, for a zero there means that he stays; and of my lieutenant's the zero for
        /// withdrawing too, since it is why the order has no limit.
        /// </summary>
        internal static bool SaidAtDefault(ToolInstance t, string name)
            => t.Order.Settings.ContainsKey(name) && (name == Pull || name == Food || name == Stand || (name == Withdraw && (t.Order.Settings.ContainsKey(Pull) || t.Order.Settings.ContainsKey(Food)) && Lieutenant.IsRealm(t.Owner?.Realm ?? t.Order.Realm)));
    }
}
