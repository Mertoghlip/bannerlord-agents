using System;
using System.Collections.Generic;
using System.Linq;
using BannerlordAgents.Tools;

namespace BannerlordAgents.Garrisons
{
    /// <summary>One kind of troop in a garrison, as a dismiss rule sees it (module 0.32.1).</summary>
    internal sealed class TroopFacts
    {
        public string Id;
        public int Tier, Men, Wounded;
        public bool Mounted, Ranged, TopOfLine, OnList, HoldingPeople, ClanPeople;
        /// <summary>On the troop list or trained into a troop on it by its upgrade lines (null: the holding has no troop list).</summary>
        public bool? ToList;
        /// <summary>Men of it the troop list asks for (0 when not on it).</summary>
        public int ListMen;
        public bool? Misfit => ToList.HasValue ? !ToList.Value : (bool?)null;
    }

    /// <summary>The holding a dismiss rule is worked out at (module 0.32.1).</summary>
    internal sealed class HoldFacts
    {
        public int Garrison, Day;
        public int? Target;
        public bool Besieged;
        public double FoodStores, FoodChange;
    }

    /// <summary>
    /// The dismiss rule of a garrison plan (module 0.32.1, Dec 18; docs/GARRISONS.md): I want my lieutenant to clear the troops that can never become the ones
    /// a holding's troop list names (true misfits) by itself, without walking them to another holding, and to say which itself rather than by a rule fixed in
    /// code. So the rule is an expression of the tool language the lieutenant writes, worked out each day for each kind of troop in the garrison with the names
    /// below: true dismisses every man of that kind, a number that many, false, none or 0 none of them. dismiss_floor keeps the garrison from going below a size
    /// (the lowest tiers go first when it would). The misfit test follows each troop's upgrade lines to their ends. Game-free (the game's side is in
    /// GarrisonKeeper.Dismiss), so the smoke test checks it.
    /// </summary>
    internal static class DismissRule
    {
        /// <summary>The names a dismiss rule may use, with what each is (the setting's meaning, the instructions and the checker read this).</summary>
        public static readonly IReadOnlyList<KeyValuePair<string, string>> Names = new List<KeyValuePair<string, string>>
        {
            P("misfit", "true when the troop is not on the holding's troop list and can never be trained into a troop on it by its upgrade lines, none when the holding has no troop list"),
            P("on_list", "it is on the troop list"),
            P("to_list", "it is on the troop list or can be trained into a troop on it, none with no troop list"),
            P("list_men", "men of it the troop list asks for, 0 when it is not on the list"),
            P("tier", "its tier"),
            P("men", "men of it in the garrison, wounded counted"),
            P("fit", "those not wounded"),
            P("wounded", "those wounded"),
            P("mounted", "it rides"),
            P("ranged", "it shoots, on foot or mounted"),
            P("top_of_line", "it cannot be trained any further"),
            P("holding_people", "it is of the holding's own people"),
            P("clan_people", "it is of the people of the clan that owns the holding"),
            P("garrison", "men in the whole garrison"),
            P("target", "the holding's size target, none when its plan sets none"),
            P("besieged", "the holding is under siege"),
            P("food_stores", "the holding's food in store"),
            P("food_change", "its food a day, all counted, negative when its stores run down"),
            P("day", "the day of the campaign"),
        };

        /// <summary>The functions a dismiss rule may call, with how many values each takes.</summary>
        public static readonly IReadOnlyDictionary<string, int> Functions = new Dictionary<string, int>(StringComparer.Ordinal) { ["min"] = 2, ["max"] = 2, ["round"] = 1, ["pick"] = 3 };

        public const int MaxLength = 1200;

        private static KeyValuePair<string, string> P(string n, string m) => new KeyValuePair<string, string>(n, m);
        private static readonly HashSet<string> NameSet = new HashSet<string>(Names.Select(kv => kv.Key), StringComparer.Ordinal);

        /// <summary>The names in words, for the setting's meaning: "misfit: ...; on_list: ...; ...".</summary>
        public static string NamesWords() => string.Join("; ", Names.Select(kv => kv.Key + ": " + kv.Value)) + "; and the functions min(a, b), max(a, b), round(x), pick(c, a, b)";

        /// <summary>A rule written to dismiss nobody (false, none or 0), or none at all.</summary>
        public static bool Nobody(string rule) => string.IsNullOrWhiteSpace(rule) || new[] { "false", "none", "0" }.Contains(rule.Trim(), StringComparer.OrdinalIgnoreCase);

        /// <summary>A rule as written checked: it parses, and uses only the names and functions above. Null when good (rule: the parsed rule), else what is wrong.</summary>
        public static string Check(string text, out Expr rule)
        {
            rule = null;
            if (string.IsNullOrWhiteSpace(text)) return "needs a rule, as \"misfit\"";
            if (text.Length > MaxLength) return "a rule of at most " + MaxLength + " characters";
            Expr e;
            try { e = Expr.Parse(text); }
            catch (FormatException ex) { return ex.Message; }
            var wrong = new List<string>();
            e.Walk(n => { if (!NameSet.Contains(n)) wrong.Add("'" + n + "' is not a name a dismiss rule knows"); },
                   (fn, args) =>
                   {
                       if (!Functions.TryGetValue(fn, out int want)) wrong.Add("'" + fn + "' is not a function a dismiss rule knows (min, max, round, pick)");
                       else if (args != want) wrong.Add(fn + " takes " + want + (want == 1 ? " value" : " values"));
                   });
            if (wrong.Count > 0) return string.Join("; ", wrong.Distinct());
            rule = e;
            return null;
        }

        private sealed class Scope : IScope
        {
            public TroopFacts T;
            public HoldFacts H;

            public object Get(string name)
            {
                switch (name)
                {
                    case "misfit": return T.Misfit;
                    case "on_list": return T.OnList;
                    case "to_list": return T.ToList;
                    case "list_men": return (double)T.ListMen;
                    case "tier": return (double)T.Tier;
                    case "men": return (double)T.Men;
                    case "fit": return (double)Math.Max(0, T.Men - T.Wounded);
                    case "wounded": return (double)T.Wounded;
                    case "mounted": return T.Mounted;
                    case "ranged": return T.Ranged;
                    case "top_of_line": return T.TopOfLine;
                    case "holding_people": return T.HoldingPeople;
                    case "clan_people": return T.ClanPeople;
                    case "garrison": return (double)H.Garrison;
                    case "target": return H.Target.HasValue ? (object)(double)H.Target.Value : null;
                    case "besieged": return H.Besieged;
                    case "food_stores": return H.FoodStores;
                    case "food_change": return H.FoodChange;
                    case "day": return (double)H.Day;
                }
                return null;
            }

            public object Call(string fn, object[] a)
            {
                double N(int i) => Expr.Number(a[i]);
                switch (fn)
                {
                    case "min": return double.IsNaN(N(0)) || double.IsNaN(N(1)) ? null : (object)Math.Min(N(0), N(1));
                    case "max": return double.IsNaN(N(0)) || double.IsNaN(N(1)) ? null : (object)Math.Max(N(0), N(1));
                    case "round": return double.IsNaN(N(0)) ? null : (object)Math.Round(N(0));
                    case "pick": return Expr.Truthy(a[0]) ? a[1] : a[2];
                }
                return null;
            }
        }

        /// <summary>How many men of a kind the rule dismisses: true all, a number that many (whole men, at most all), anything else none.</summary>
        public static int CountFor(Expr rule, TroopFacts t, HoldFacts h)
        {
            object v = rule.Eval(new Scope { T = t, H = h });
            if (v is bool b) return b ? t.Men : 0;
            double d = Expr.Number(v);
            if (v is double && !double.IsNaN(d) && d > 0) return Math.Min(t.Men, (int)Math.Floor(d));
            return 0;
        }

        /// <summary>
        /// The men a rule dismisses at a holding now: (troop id, men) pairs, never taking the garrison below the floor (the lowest tiers first, then the kinds with
        /// the most men, when the floor cuts). error: a rule that failed on a troop (that troop is kept).
        /// </summary>
        public static List<KeyValuePair<string, int>> Dismissals(IList<TroopFacts> troops, Expr rule, HoldFacts h, double floor, out string error)
        {
            error = null;
            var wanted = new List<KeyValuePair<TroopFacts, int>>();
            foreach (TroopFacts t in troops)
            {
                if (t == null || t.Men <= 0) continue;
                int n;
                try { n = CountFor(rule, t, h); }
                catch (Exception e) { error = error ?? t.Id + ": " + e.Message; continue; }
                if (n > 0) wanted.Add(new KeyValuePair<TroopFacts, int>(t, n));
            }
            int room = Math.Max(0, h.Garrison - (int)Math.Ceiling(Math.Max(0, floor)));
            var picked = new List<KeyValuePair<string, int>>();
            foreach (KeyValuePair<TroopFacts, int> w in wanted.OrderBy(x => x.Key.Tier).ThenByDescending(x => x.Value).ThenBy(x => x.Key.Id, StringComparer.Ordinal))
            {
                if (room <= 0) break;
                int n = Math.Min(room, w.Value);
                picked.Add(new KeyValuePair<string, int>(w.Key.Id, n));
                room -= n;
            }
            return picked;
        }

        /// <summary>
        /// Whether a troop is on the list or is trained into a troop on it, following its upgrade lines to their ends (upgrades: a troop's id to the ids it is
        /// trained into). Each troop is looked at once, so a line that loops ends.
        /// </summary>
        public static bool Reaches(string id, ICollection<string> list, Func<string, IEnumerable<string>> upgrades)
        {
            if (id == null || list == null || list.Count == 0) return false;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var next = new Queue<string>();
            next.Enqueue(id);
            while (next.Count > 0 && seen.Count < 500)
            {
                string at = next.Dequeue();
                if (!seen.Add(at)) continue;
                if (list.Contains(at)) return true;
                foreach (string u in upgrades(at) ?? Enumerable.Empty<string>()) if (u != null && !seen.Contains(u)) next.Enqueue(u);
            }
            return false;
        }
    }
}
