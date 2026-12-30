using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using BannerlordAgents.Tools;
using Newtonsoft.Json.Linq;

namespace BannerlordAgents
{
    /// <summary>What a news line is about, in facts a wake rule can read (0.15): set where the line is made. Game-free.</summary>
    internal sealed class LineFacts
    {
        public double Strength = double.NaN, Men = double.NaN, OwnNear = double.NaN;
        /// <summary>What an enemy is doing, in one word (WakeRules.DoingOf).</summary>
        public string Doing;
        public string Realm, Near;
        public bool Army, Urgent;
    }

    /// <summary>
    /// The wake rule (0.15, docs/reports/2026-11-06-news-wake-study.md): the game sorts each line of news before any model call. The rules are data
    /// (Wake\wake-rules.json), read in order, written in the behavior language over a line's facts. Agents do not change them yet. Game-free; worker.
    /// </summary>
    internal static class WakeRules
    {
        public const string Now = "now", Wait = "wait", Digest = "digest";
        /// <summary>A map distance within which the realm's strength counts as near a raider on its way, as the study measured it.</summary>
        public const float Reach = 40f;

        internal sealed class Rule
        {
            public string Name, Lane, IfText;
            public bool Locked;
            public HashSet<string> Kinds = new HashSet<string>(StringComparer.Ordinal);
            public Expr If;
            public Dictionary<string, double> Settings = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        }

        private static readonly string[] FactNames = { "strength", "men", "own_near", "urgent", "army", "chasing", "inside", "besieging", "raiding", "on_way_to_raid", "fighting" };

        private static readonly List<KeyValuePair<string, Regex>> Sorts = new List<KeyValuePair<string, Regex>>();
        private static readonly List<Rule> List = new List<Rule>();
        private static readonly List<string> Wrong = new List<string>();
        public static double WaitHours { get; private set; } = 6;
        public static IReadOnlyList<Rule> Rules => List;
        /// <summary>What is wrong with the rule list (the smoke test and the self-check): empty when it reads.</summary>
        public static IReadOnlyList<string> Problems => Wrong;

        static WakeRules()
        {
            try
            {
                Assembly a = typeof(WakeRules).Assembly;
                string name = a.GetManifestResourceNames().First(n => n.EndsWith("wake-rules.json", StringComparison.OrdinalIgnoreCase));
                using (var r = new StreamReader(a.GetManifestResourceStream(name))) Load(JObject.Parse(r.ReadToEnd()));
            }
            catch (Exception e) { Wrong.Add("the rule list could not be read: " + e.Message); }
        }

        private static void Load(JObject o)
        {
            WaitHours = (double?)o["wait_hours"] ?? 6;
            foreach (JArray s in (o["sorts"] as JArray ?? new JArray()).OfType<JArray>())
                Sorts.Add(new KeyValuePair<string, Regex>((string)s[0], new Regex((string)s[1], RegexOptions.Compiled | RegexOptions.CultureInvariant)));
            foreach (JObject j in (o["rules"] as JArray ?? new JArray()).OfType<JObject>())
            {
                var rule = new Rule { Name = (string)j["name"], Lane = (string)j["lane"], IfText = (string)j["if"], Locked = (bool?)j["locked"] ?? false };
                if (rule.Lane != Now && rule.Lane != Wait && rule.Lane != Digest) Wrong.Add(rule.Name + ": no such lane as " + rule.Lane);
                foreach (JToken k in j["kinds"] as JArray ?? new JArray()) rule.Kinds.Add((string)k);
                if (j["settings"] is JObject set) foreach (JProperty p in set.Properties()) rule.Settings[p.Name] = (double)p.Value;
                if (rule.IfText != null)
                {
                    try
                    {
                        rule.If = Expr.Parse(rule.IfText);
                        rule.If.Walk(n => { if (!FactNames.Contains(n) && !rule.Settings.ContainsKey(n)) Wrong.Add(rule.Name + ": no such fact as " + n); },
                                     (fn, _) => Wrong.Add(rule.Name + ": no such function as " + fn));
                    }
                    catch (FormatException e) { Wrong.Add(rule.Name + ": " + e.Message); }
                }
                List.Add(rule);
            }
        }

        /// <summary>
        /// The lane of an order's news that names its own sort (Dec 30, safer orders: wakes.pulled-back, wakes.asked, wakes.not-begun, besiege.camp-attacked), for every agent alike. What isn't here comes with the
        /// next message, as word of an order that hasn't begun does. And the report of a battle its commander didn't win against the human player, and the
        /// commander's own words on it when they come later (battle-report.wakes; BattleReportDesk).
        /// </summary>
        public static readonly Dictionary<string, string> NewsLanes = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["pulled_back"] = Now, ["gather_broken_off"] = Now, ["camp_attacked"] = Now, ["battle_lost"] = Now, ["battle_words"] = Wait, ["relief_asks"] = Wait, ["lord_lost"] = Wait, ["went_home"] = Wait, ["hungry_home"] = Wait,
            ["not_begun"] = Digest, ["storm_not_begun"] = Digest, ["storm_begun"] = Digest
        };

        /// <summary>A line's kind: its notice's kind, or for a sighting, a tool's words, a battle and an ended order the finer kind the study sorted by.</summary>
        public static string KindOf(Trigger t)
        {
            if (t.News != null) return t.News;
            string text = t.Text ?? "";
            switch (t.Kind)
            {
                case "tool":
                    foreach (KeyValuePair<string, Regex> s in Sorts) if (s.Value.IsMatch(text)) return s.Key;
                    return "tool_other";
                case "enemy_in_view": return text.StartsWith("Enemy army", StringComparison.Ordinal) ? "enemy_army" : "enemy_lord";
                case "order_ended":
                    if (text.Contains("taken prisoner")) return "ended_captured";
                    if (text.Contains("handed over")) return "ended_supply";
                    if (text.Contains("wages") || text.Contains("too little")) return "ended_recruit_stop";
                    if (Regex.IsMatch(text.Length > 120 ? text.Substring(0, 120) : text, "recruit")) return "ended_recruit";
                    return "ended_other";
                case "battle": return text.StartsWith("Fight over a raid", StringComparison.Ordinal) ? "battle_raid" : "battle";
                default: return t.Kind;
            }
        }

        /// <summary>What an enemy is doing, in one word, from the words its line uses (the study's own sorting).</summary>
        public static string DoingOf(string doing)
        {
            string d = doing ?? "";
            if (d.Contains("raid")) return d.Contains("way") ? "on_way_to_raid" : "raiding";
            if (d.Contains("besieg")) return "besieging";
            if (d.StartsWith("chasing", StringComparison.Ordinal)) return "chasing";
            if (d.StartsWith("going to", StringComparison.Ordinal) || d.StartsWith("marching to", StringComparison.Ordinal)) return "going";
            if (d.StartsWith("fighting", StringComparison.Ordinal)) return "fighting";
            if (d.Contains("on the move")) return "moving";
            if (d.Contains("patrol") || d.Contains("holding") || d.Contains("defending")) return "patrolling";
            if (d.Contains("inside") || d.StartsWith("resting", StringComparison.Ordinal) || d.StartsWith("in ", StringComparison.Ordinal)) return "inside";
            return "other";
        }

        /// <summary>Gives a line its kind, its lane and the rule that gave it. A line no rule matches wakes the agent.</summary>
        public static void Sort(Trigger t)
        {
            t.Sub = KindOf(t);
            t.Lane = Now;
            t.Rule = null;
            if (t.News != null) { t.Lane = NewsLanes.TryGetValue(t.News, out string lane) ? lane : Digest; t.Rule = "news_" + t.News; return; }
            var scope = new Scope(t.Facts);
            foreach (Rule r in List)
            {
                if (!r.Kinds.Contains(t.Sub)) continue;
                scope.Settings = r.Settings;
                if (r.If != null && !Expr.Truthy(r.If.Eval(scope))) continue;
                t.Lane = r.Lane;
                t.Rule = r.Name;
                return;
            }
        }

        /// <summary>
        /// News that wakes a self-waking agent at once beside the locked rules (0.18): a war or a peace of its realm's, and an offer, which is accepted by itself if left
        /// unanswered; since 0.24 a clan of its peoples that lost its realm ("clan_free"), which the game ends in 28 days and another realm may take in first; since
        /// 0.27.7 strong lords of its staying in its heartland (Heartland.Kind), told once a lord has stayed a day and again every three days. Dec 7 (KNOWN-FAULTS 17): lords of its
        /// left with no order (FreeLords.Kind), all of an hour in one line; they rode its next wake ("self_rides_next") and waited up to 73 hours. Dec 25: such a lord goes on guard by himself now, so
        /// his line (on_guard) waits for the agent up to WaitHours, as food running low in a camp does; a place that wouldn't hold and a siege given up wake it at once (SortSelf).
        /// </summary>
        public static readonly HashSet<string> SelfAlways = new HashSet<string>(StringComparer.Ordinal) { "war", "peace", "offer", "clan_free", FallenJoin.Kind, Heartland.Kind, FreeLords.Kind };

        /// <summary>
        /// A line for an agent that sets its own wakes (0.18, wake = self; Sort has run first): the locked rules keep their lane; its watches' lines, their check-ins,
        /// news of war, peace and offers, and the order news of the lords its watches follow wake it; every other line rides its next wake.
        /// </summary>
        public static void SortSelf(Trigger t, ISet<string> followed, string realm = null)
        {
            if (t.News != null || t.Rule != null && List.Any(r => r.Locked && r.Name == t.Rule)) return;
            if (t.Kind == "watch" || t.Kind == "check_in") { t.Lane = Now; t.Rule = "your_watch"; return; }
            if (t.Kind == "first_look") { t.Lane = Now; t.Rule = "first_look"; return; }
            if (SelfAlways.Contains(t.Kind)) { t.Lane = Now; t.Rule = "self_" + t.Kind; return; }
            // 0.27.0 (Nov 30, run 20261129-1125-C2: "A relief is coming to Caras Laerolin: 28 enemy lords" rode as quieter news, two days before 41 lords took the
            // kingdom's whole siege host): a siege order's relief warning, or its lifting of the siege, always wakes the agent (the warning comes again only as the
            // relief grows by half the camp more)
            if (t.Sub == "siege_relief" || t.Sub == "storm_decision" || t.Sub == "siege_given_up" || t.Sub == "no_hold") { t.Lane = Now; t.Rule = t.Sub; return; }
            if (t.Sub == "on_guard" || t.Sub == "food_low") { t.Lane = Wait; t.Rule = "self_waits_" + t.Sub; return; }
            if (followed != null && t.Party != null && followed.Contains(t.Party) && (t.Kind == "tool" || t.Kind == "order_ended" || t.Kind == "order_arrived"))
            {
                // 0.25.0 (item 21, run 20261125-2341-C2: "X is besieged by strength N, too strong to break in time; Y shelters in Z" came about every hour, 53 such lines in
                // wakes, 8 wakes with nothing else): a routine line about a followed lord wakes the agent the first time only; the same line again, numbers aside, within
                // FollowedAgainHours rides as background news
                if (SaidLately(realm, t))
                {
                    t.Lane = Digest;
                    t.Rule = "your_watch_follows_again";
                    return;
                }
                t.Lane = Now;
                t.Rule = "your_watch_follows";
                return;
            }
            t.Lane = Digest;
            t.Rule = "self_rides_next";
        }

        /// <summary>A followed lord's same routine line, numbers aside, wakes the agent once in this many in-game hours (0.25.0).</summary>
        public const double FollowedAgainHours = 24;

        // each followed lord's routine lines with their numbers taken out, by realm, lord and line, and when each last woke the agent (worker)
        private static readonly Dictionary<string, double> FollowedSaid = new Dictionary<string, double>(StringComparer.Ordinal);
        private static readonly Regex Numbers = new Regex(@"\d[\d,.]*", RegexOptions.Compiled | RegexOptions.CultureInvariant);

        /// <summary>Did this line, numbers aside, wake the agent about the same lord within FollowedAgainHours? Notes it as said now when not.</summary>
        private static bool SaidLately(string realm, Trigger t)
        {
            string key = (realm ?? "") + "|" + t.Party + "|" + Numbers.Replace(t.Text ?? "", "#");
            if (FollowedSaid.TryGetValue(key, out double at) && t.Hours - at < FollowedAgainHours - 1e-6 && t.Hours >= at) return true;
            FollowedSaid[key] = t.Hours;
            if (FollowedSaid.Count > 4000)
                foreach (string k in FollowedSaid.Where(kv => t.Hours - kv.Value > FollowedAgainHours).Select(kv => kv.Key).ToList()) FollowedSaid.Remove(k);
            return false;
        }

        /// <summary>A new campaign session: the lines said before are forgotten (they were the other session's).</summary>
        public static void Reset() => FollowedSaid.Clear();

        private sealed class Scope : IScope
        {
            private readonly LineFacts _f;
            public Dictionary<string, double> Settings;
            public Scope(LineFacts f) { _f = f ?? new LineFacts(); }

            public object Get(string name)
            {
                if (Settings != null && Settings.TryGetValue(name, out double v)) return v;
                switch (name)
                {
                    case "strength": return double.IsNaN(_f.Strength) ? null : (object)_f.Strength;
                    case "men": return double.IsNaN(_f.Men) ? null : (object)_f.Men;
                    case "own_near": return double.IsNaN(_f.OwnNear) ? null : (object)_f.OwnNear;
                    case "urgent": return _f.Urgent;
                    case "army": return _f.Army;
                    case "chasing": case "inside": case "besieging": case "raiding": case "on_way_to_raid": case "fighting": return _f.Doing == name;
                    default: return null;
                }
            }

            public object Call(string fn, object[] args) => null;
        }
    }
}
