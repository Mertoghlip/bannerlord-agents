using System;
using System.Collections.Generic;
using System.Linq;
using BannerlordAgents.Tools;
using Newtonsoft.Json.Linq;

namespace BannerlordAgents
{
    /// <summary>
    /// Where each realm last saw its enemies, kept with the save (Dec 30, orders.sightings-kept). The realm's own memory of them (Brain.Memory.LastSeen) begins empty
    /// at a load: a siege whose limit had been met at two looks running then counted only those in sight, the third look found nobody, and a host that had stood there for days came out as new.
    /// Only the count of who is within reach and the hosts read this (World.SeenLately); every older rule goes by the realm's memory alone, as before. Worker, once an hour, but for the save.
    /// </summary>
    internal static class SightBook
    {
        // by realm and party: the enemy lords and armies seen in the last day, each as he was last seen, by the last hourly picture or by the save that was loaded
        private static readonly Dictionary<string, Dictionary<string, ViewParty>> Books = new Dictionary<string, Dictionary<string, ViewParty>>(StringComparer.Ordinal);

        public static void Reset() { lock (Books) Books.Clear(); }

        /// <summary>This hour's, once for each hourly picture: those in sight now as they stand, the others where they were last seen as long as they count there.</summary>
        public static void Note(World w)
        {
            if (w?.Realm == null) return;
            var seen = new Dictionary<string, ViewParty>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, ViewParty> kv in w.OutOfSight()) seen[kv.Key] = kv.Value;
            foreach (KeyValuePair<string, ViewParty> kv in w.InSightNow()) seen[kv.Key] = kv.Value;
            lock (Books) Books[w.Realm] = seen;
        }

        /// <summary>What the book of a realm holds; empty when there is none.</summary>
        public static IEnumerable<KeyValuePair<string, ViewParty>> Of(string realm)
        {
            lock (Books) return realm != null && Books.TryGetValue(realm, out Dictionary<string, ViewParty> kept) ? kept.ToList() : new List<KeyValuePair<string, ViewParty>>();
        }

        public static JObject KeepForSave()
        {
            var o = new JObject();
            lock (Books)
                foreach (KeyValuePair<string, Dictionary<string, ViewParty>> realm in Books)
                    if (realm.Value.Count > 0)
                        o[realm.Key] = new JArray(realm.Value.Select(kv => new JObject
                        {
                            ["id"] = kv.Key, ["lord"] = kv.Value.Lord, ["name"] = kv.Value.Name, ["faction"] = kv.Value.Faction, ["doing"] = kv.Value.Doing, ["toward"] = kv.Value.Toward, ["entrance"] = kv.Value.Entrance,
                            ["men"] = kv.Value.Men, ["army_men"] = kv.Value.ArmyMen, ["army_parties"] = kv.Value.ArmyParties, ["shut"] = kv.Value.Shut ? true : (bool?)null, ["with"] = kv.Value.With == null ? null : new JArray(kv.Value.With),
                            ["strength"] = kv.Value.Strength, ["x"] = kv.Value.X, ["y"] = kv.Value.Y, ["seen"] = kv.Value.SeenHours, ["march"] = kv.Value.March == null ? null : JObject.FromObject(kv.Value.March)
                        }));
            return o;
        }

        /// <summary>At a load: what that save had, in place of what is here (null: nothing).</summary>
        public static void AtLoad(JObject kept)
        {
            lock (Books)
            {
                Books.Clear();
                foreach (JProperty p in kept?.Properties() ?? Enumerable.Empty<JProperty>())
                    try
                    {
                        var seen = new Dictionary<string, ViewParty>(StringComparer.Ordinal);
                        foreach (JObject j in (p.Value as JArray ?? new JArray()).OfType<JObject>())
                            seen[(string)j["id"]] = new ViewParty
                            {
                                Id = (string)j["id"], Lord = (string)j["lord"], Name = (string)j["name"], Faction = (string)j["faction"], Relation = "enemy", Kind = "lord", Doing = (string)j["doing"], Toward = (string)j["toward"],
                                Entrance = (string)j["entrance"], Men = (int?)j["men"] ?? 0, ArmyMen = (int?)j["army_men"] ?? 0, ArmyParties = (int?)j["army_parties"] ?? 0,
                                Shut = (bool?)j["shut"] == true, With = (j["with"] as JArray)?.Select(x => (string)x).ToList(), Strength = (float?)j["strength"] ?? 0, X = (float?)j["x"] ?? 0, Y = (float?)j["y"] ?? 0, SeenHours = (double)j["seen"],
                                March = (j["march"] as JObject)?.ToObject<Common.Pace>()
                            };
                        if (seen.Count > 0) Books[p.Name] = seen;
                    }
                    catch (Exception e) { Diag.Error("the enemies out of sight written down at the save", e); }
            }
        }
    }
}
