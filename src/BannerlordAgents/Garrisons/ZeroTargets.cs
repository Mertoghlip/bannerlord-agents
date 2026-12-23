using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace BannerlordAgents.Garrisons
{
    /// <summary>A holding whose size target came out at 0, so it takes no recruits from its villages (GarrisonMath.NoRecruits).</summary>
    internal sealed class ZeroTarget
    {
        public string Id, Name;
        /// <summary>Why, in plain words, and the plan's settings that decide it.</summary>
        public string Why, Settings;
    }

    /// <summary>
    /// Holdings whose size target came out at 0, told once each, to me and to my lieutenant (Dec 23: eight of my realm's had one for days, Goblin Town and Rivendell among them, and
    /// nobody said so). Which were told is written beside each save with the plans, so a load does not tell them again. Game-free.
    /// </summary>
    internal sealed class ZeroTargets
    {
        private readonly HashSet<string> _told = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>Those not told before, now told.</summary>
        public List<ZeroTarget> New(IEnumerable<ZeroTarget> now) => now.Where(z => _told.Add(z.Id)).ToList();

        public void Reset(JArray told)
        {
            _told.Clear();
            foreach (JToken t in told ?? new JArray()) if (t.Type == JTokenType.String) _told.Add((string)t);
        }

        public JArray ToJson() => new JArray(_told.OrderBy(x => x, StringComparer.Ordinal).Cast<object>().ToArray());

        private static string Head(int n) => n == 1 ? "a holding has a size target of 0, so it takes no recruits from its villages" : n + " holdings have a size target of 0, so they take no recruits from their villages";

        /// <summary>For the ruler's window and the message log: a line each.</summary>
        public static string ForRuler(IReadOnlyList<ZeroTarget> zeros)
            => "(Garrisons: " + Head(zeros.Count) + ".\n" + string.Join("\n", zeros.Select(z => "- " + z.Name + ": " + z.Why + ".")) + "\nThis is said once a holding; your lieutenant knows too.)";

        /// <summary>For the lieutenant, one line of receipts.log: the holdings by id and the settings that decide it.</summary>
        public static string ForLieutenant(IReadOnlyList<ZeroTarget> zeros)
            => "garrisons: " + Head(zeros.Count) + " (your ruler was told; said once a holding): "
               + string.Join("; ", zeros.Select(z => z.Name + " [" + z.Id + "]: " + z.Why + (z.Settings.Length > 0 ? ", by its plan's " + z.Settings : ""))) + ".";
    }
}
