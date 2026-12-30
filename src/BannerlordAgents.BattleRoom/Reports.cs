using Newtonsoft.Json.Linq;

namespace BannerlordAgents.BattleRoom
{
    /// <summary>The commander's words on one battle for its realm's agent; a part it didn't write is null.</summary>
    internal sealed class ReportWords { public string Battle, Why, Next; }

    /// <summary>
    /// What the look back asks the commander to tell its realm's agent, the one that leads the war on the map, and what its answer gives (contract battle-report, section 6): for each battle by
    /// itself, so that a battle's words can come, or be undone by a load, alone. Nothing here throws.
    /// </summary>
    internal static class Reports
    {
        /// <summary>The battles of a look back whose realm has an agent that is switched on.</summary>
        internal static List<string> Of(IEnumerable<Battle> battles) => battles.Where(b => Js.Yes(b.About["realm_agent"])).Select(b => b.Name).ToList();

        /// <summary>What the message of the look back adds for these battles; "" for none.</summary>
        internal static string Ask(IReadOnlyList<string> battles)
            => battles == null || battles.Count == 0 ? "" : "\"reports\" is read by your realm's agent. It leads the war on the campaign map and has not seen this field. Tell it for each battle by itself, in \"why\", why it went as it did, and in \"next\", "
                + "what it would take next time. At most " + BattleReports.WordsMost + " characters each. Battles: " + string.Join(", ", battles) + ".";

        /// <summary>How they stand in the example of the answer, before all else in it; "" for none.</summary>
        internal static string Example(IReadOnlyList<string> battles)
            => battles == null || battles.Count == 0 ? "" : "\"reports\": [" + string.Join(", ", battles.Select(b => "{\"battle\": \"" + b + "\", \"why\": \"...\", \"next\": \"...\"}")) + "], ";

        /// <summary>The commander's words out of the answer, each cut, one for each battle that was asked for and has any.</summary>
        internal static List<ReportWords> Read(JObject answer, IReadOnlyList<string> battles)
        {
            var found = new Dictionary<string, ReportWords>(StringComparer.Ordinal);
            if (battles == null || battles.Count == 0) return new List<ReportWords>();
            JToken said = answer?["reports"];
            foreach (JObject o in said is JObject one ? new[] { one } : (said as JArray ?? new JArray()).OfType<JObject>())
            {
                string name = o["battle"] is JToken t && t.Type != JTokenType.Null ? t.ToString().Trim() : "";
                // it needn't name the only battle there is
                string battle = name.Length == 0 ? battles.Count == 1 ? battles[0] : null : battles.FirstOrDefault(b => string.Equals(b, name, StringComparison.OrdinalIgnoreCase));
                var w = new ReportWords { Battle = battle, Why = Words(o["why"]), Next = Words(o["next"]) };
                if (battle != null && (w.Why ?? w.Next) != null) found[battle] = w;
            }
            return battles.Where(found.ContainsKey).Distinct().Select(b => found[b]).ToList();
        }

        private static string Words(JToken t) => t != null && t.Type == JTokenType.String ? BattleReports.Cut((string)t) : null;
    }
}
