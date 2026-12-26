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
        /// <summary>
        /// groups: the number by the name in the tables. "archers 3 can't get up" becomes "group 6 (archers 3) can't get up"; a name that comes again is only "group 6". Only where our lines
        /// speak of a formation of mine: at the beginning, after a semicolon, "men from A to B", so many metres beside one, whom one follows, and where a reason begins with one. Elsewhere the same word can be a wall, a kind
        /// of men or part of an enemy's name, because the lieutenant may call a formation what it likes. Nothing in quotation marks is touched.
        /// </summary>
        internal static string In(string line, IReadOnlyDictionary<string, int> groups)
        {
            if (string.IsNullOrEmpty(line) || groups == null) return line;
            string names = string.Join("|", groups.Keys.Where(k => !string.IsNullOrWhiteSpace(k)).Select(k => k.Trim()).OrderByDescending(k => k.Length).Select(Regex.Escape));
            if (names.Length == 0) return line;
            var told = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            const string Men = @"\bmen(?: \([^)]*\))? from ";
            string before = @"(?<=^|; |; now: | Now: |given \(|went, |not given, |not done, |ended: |not understood: |\d m (?:ahead of|behind|left of|right of) |\bfollow |" + Men + "|" + Men + "(?:" + names + ") to )", after = @"(?![\p{L}\p{N}]|[ -]\d)";
            return Regex.Replace(line, before + "(?:" + names + ")" + after, m =>
            {
                if (line.Take(m.Index).Count(c => c == '"') % 2 == 1) return m.Value;   // my own words, or a name as somebody wrote it
                int n = groups.First(g => string.Equals(g.Key.Trim(), m.Value, StringComparison.OrdinalIgnoreCase)).Value;
                return told.Add(m.Value) ? "group " + n + " (" + m.Value + ")" : "group " + n;
            }, RegexOptions.IgnoreCase);
        }

        /// <summary>Only the name with which the line begins: what follows are words the lieutenant wrote itself.</summary>
        internal static string AtTheStart(string line, string name, IReadOnlyDictionary<string, int> groups)
        {
            if (string.IsNullOrEmpty(line) || string.IsNullOrEmpty(name) || groups == null || !line.StartsWith(name, StringComparison.OrdinalIgnoreCase)) return line;
            return In(line.Substring(0, name.Length), groups) + line.Substring(name.Length);
        }
    }
}
