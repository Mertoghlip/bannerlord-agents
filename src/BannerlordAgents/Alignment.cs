using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;

namespace BannerlordAgents
{
    /// <summary>
    /// The pack's sides of the war (0.29.3): free, evil or neutral, by realm id and by people (culture) id in one list, the pack's own
    /// <c>ModuleData\execution\alignment.json</c> (TAOM's AlignmentService reads the same file for its recruiting and desertion rules). A realm's side is
    /// its own entry unless that is neutral or missing, then its people's (the pack's own rule, MomentumEnrollmentService.ResolveSide). Game-free, so the
    /// smoke test checks it.
    /// </summary>
    internal static class Alignment
    {
        public const string Free = "free", Evil = "evil", Neutral = "neutral";

        private static Dictionary<string, string> _sides = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Where the list was read from, and how many entries it had (the self-check and the log say so).</summary>
        public static string Source { get; private set; }
        public static int Count => _sides.Count;

        /// <summary>The list as the pack writes it: an object of id to side; anything but free and evil counts as neutral.</summary>
        public static Dictionary<string, string> Parse(string json)
        {
            var sides = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var raw = JsonConvert.DeserializeObject<Dictionary<string, string>>(json ?? "") ?? new Dictionary<string, string>();
            foreach (KeyValuePair<string, string> kv in raw)
            {
                if (string.IsNullOrWhiteSpace(kv.Key)) continue;
                string v = (kv.Value ?? "").Trim().ToLowerInvariant();
                sides[kv.Key.Trim()] = v == Free || v == Evil ? v : Neutral;
            }
            return sides;
        }

        /// <summary>Reads the pack's list; a missing or broken file leaves every realm neutral (then no realm counts as evil, and the reason is returned).</summary>
        public static string Load(string path)
        {
            Source = path;
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) { _sides = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); return "the pack's side list was not found at " + path; }
                _sides = Parse(File.ReadAllText(path));
                return null;
            }
            catch (Exception e)
            {
                _sides = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                return "the pack's side list could not be read (" + e.Message + ")";
            }
        }

        /// <summary>For the smoke test: a list given outright.</summary>
        public static void Use(Dictionary<string, string> sides, string source)
        {
            _sides = sides ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Source = source;
        }

        private static string Of(string id) => !string.IsNullOrEmpty(id) && _sides.TryGetValue(id, out string s) ? s : Neutral;

        /// <summary>A realm's side: its own entry unless neutral or missing, then its people's (the pack's rule).</summary>
        public static string Side(string realmId, string peopleId)
        {
            string own = Of(realmId);
            return own != Neutral ? own : Of(peopleId);
        }

        public static bool IsEvil(string realmId, string peopleId) => Side(realmId, peopleId) == Evil;
    }
}
