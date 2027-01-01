using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace BannerlordAgents.Tools
{
    /// <summary>
    /// How long the orders of one in-game hour took, for the log (Jan 1, 2027, reports.orders-timed): by kind of order, and by part of the work. It only measures; nothing in it decides anything.
    /// A part's time is its own with all it sets off. Work that several orders share is done by the first that asks and counts there; how much that was stands apart (shared). The helper's thread
    /// only, and no game types.
    /// </summary>
    internal static class OrderTimes
    {
        internal const string Before = "before", Help = "help", Shelter = "shelter", Food = "food", Limit = "limit", Rules = "rules", Closing = "closing in", Storm = "storm", Rest = "rest";

        private sealed class Sum { public int Orders; public long Ticks; }
        private static readonly Dictionary<string, Sum> Kinds = new Dictionary<string, Sum>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, long> Parts = new Dictionary<string, long>(StringComparer.Ordinal);
        private static long _mark, _shared;

        /// <summary>A new hour: what was counted is gone. shared: the runner's count of shared work as it begins.</summary>
        internal static void Begin(long shared)
        {
            Kinds.Clear();
            Parts.Clear();
            _mark = Stopwatch.GetTimestamp();
            _shared = shared;
        }

        /// <summary>The next part begins here.</summary>
        internal static void Mark() => _mark = Stopwatch.GetTimestamp();

        /// <summary>The time since the last mark belongs to this part, and the next begins here. result is given back as it is, so a step can stand inside a condition.</summary>
        internal static bool Lap(string part, bool result = true)
        {
            long now = Stopwatch.GetTimestamp();
            Parts.TryGetValue(part, out long had);
            Parts[part] = had + (now - _mark);
            _mark = now;
            return result;
        }

        /// <summary>One order of this kind took so long, all in all.</summary>
        internal static void Order(string kind, long ticks)
        {
            if (!Kinds.TryGetValue(kind ?? "?", out Sum s)) Kinds[kind ?? "?"] = s = new Sum();
            s.Orders++;
            s.Ticks += ticks;
        }

        /// <summary>
        /// For the hour's line in the log, in milliseconds: each kind with how many orders it had, the slowest first; each part; rest, what the orders took besides the parts; shared. Null when no
        /// order ran.
        /// </summary>
        internal static object Take(long shared)
        {
            if (Kinds.Count == 0) return null;
            long inParts = Parts.Where(p => p.Key != Before).Sum(p => p.Value), all = Kinds.Values.Sum(k => k.Ticks);
            var parts = Parts.ToDictionary(p => p.Key, p => Ms(p.Value));
            parts[Rest] = Ms(Math.Max(0, all - inParts));
            return new
            {
                kinds = Kinds.OrderByDescending(k => k.Value.Ticks).ThenBy(k => k.Key, StringComparer.Ordinal).ToDictionary(k => k.Key, k => new { orders = k.Value.Orders, ms = Ms(k.Value.Ticks) }),
                parts, all_ms = Ms(all), shared_ms = Ms(Math.Max(0, shared - _shared))
            };
        }

        private static double Ms(long ticks) => Math.Round(ticks * 1000.0 / Stopwatch.Frequency, 2);
    }
}
