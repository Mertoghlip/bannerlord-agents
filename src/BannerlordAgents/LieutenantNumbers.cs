using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace BannerlordAgents
{
    /// <summary>
    /// I know my formations by the numbers of the game's order menu; the battle tools call them by names. In every line that code writes to me about them the number comes first
    /// (contract battle-stops, section 3). No game types.
    /// </summary>
    internal static class LieutenantNumbers
    {
        /// <summary>groups: the number by the name in the tables. "archers 3 can't get up" becomes "group 6 (archers 3) can't get up"; a name that comes again is only "group 6".</summary>
        internal static string In(string line, IReadOnlyDictionary<string, int> groups)
        {
            if (string.IsNullOrEmpty(line) || groups == null || groups.Count == 0) return line;
            var told = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            return Names(groups).Replace(line, m =>
            {
                if (m.Groups["other"].Success) return m.Value;   // the enemy's, or an ally's
                string name = m.Groups["name"].Value;
                int n = groups.First(g => string.Equals(g.Key.Trim(), name, StringComparison.OrdinalIgnoreCase)).Value;
                return told.Add(name) ? "group " + n + " (" + name + ")" : "group " + n;
            });
        }

        /// <summary>Only the name with which the line begins: what follows are words the lieutenant wrote itself.</summary>
        internal static string AtTheStart(string line, string name, IReadOnlyDictionary<string, int> groups)
        {
            if (string.IsNullOrEmpty(line) || string.IsNullOrEmpty(name) || groups == null || !line.StartsWith(name, StringComparison.OrdinalIgnoreCase)) return line;
            return In(line.Substring(0, name.Length), groups) + line.Substring(name.Length);
        }

        /// <summary>The longest name first, as a whole word, and not the beginning of a longer one: "archers" isn't found in "archers 3", also when that one is no formation of mine.</summary>
        private static Regex Names(IReadOnlyDictionary<string, int> groups)
            => new Regex(@"(?<![\p{L}\p{N}])(?<other>(?:their|allied)\s+)?(?<name>" + string.Join("|", groups.Keys.Select(k => k.Trim()).Where(k => k.Length > 0).OrderByDescending(k => k.Length).Select(Regex.Escape)) + @")(?![\p{L}\p{N}]|\s+\d)", RegexOptions.IgnoreCase);
    }
}
