using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace BannerlordAgents
{
    /// <summary>
    /// The armies that have retreated from me and keep away from me for a while (Dec 30, contract retreat-rest, battle-retreat.goes-away): for each lord's party of the side that retreated, until when,
    /// and the number of the last message its realm's agent had been sent. An order that answers no later message is held back from me (Holds); a later one goes at once. Plain values, no game types.
    /// Written on the game's thread (Orders.RetreatMade) and by the helper, read by both; a row is never changed once it stands here, only replaced.
    /// </summary>
    internal static class RetreatRest
    {
        /// <summary>Within so much of me a fight at a village draws me in (the game's own reach for joining a battle).</summary>
        internal const double Near = 3;

        internal sealed class Row
        {
            public string Party, Realm;
            public double From, Until;
            /// <summary>int.MaxValue until the helper, which alone knows the message numbers, has put the right one in (Number): every order counts as old meanwhile.</summary>
            public int Poke;
        }

        private static readonly Dictionary<string, Row> Rows = new Dictionary<string, Row>(StringComparer.Ordinal);
        // asked for every lord every hour, and nearly always empty
        private static volatile bool _any;

        /// <summary>
        /// A retreat was made. parties: the lords' parties of that side that are left; realmOf: a party's realm; lastPoke: the highest number a message to that realm's agent has had in this campaign,
        /// -1 when it has no agent; myRealm: mine, whose parties are never taken in. hours: battle_retreat_rest; 0 or less: nothing new is kept, and older rows stay. A party that is in it already gets
        /// the new row.
        /// </summary>
        internal static void Made(IEnumerable<string> parties, Func<string, string> realmOf, Func<string, int> lastPoke, string myRealm, double now, double hours)
        {
            if (parties == null || !(hours > 0)) return;
            var rows = new List<Row>();
            foreach (string p in parties.Where(x => !string.IsNullOrEmpty(x)).Distinct(StringComparer.Ordinal))
            {
                string realm = realmOf?.Invoke(p);
                if (realm != null && realm == myRealm) continue;
                rows.Add(new Row { Party = p, Realm = realm, From = now, Until = now + hours, Poke = realm == null || lastPoke == null ? -1 : lastPoke(realm) });
            }
            if (rows.Count == 0) return;
            bool said;
            lock (Rows)
            {
                said = rows.All(r => Rows.TryGetValue(r.Party, out Row old) && old.Until == r.Until);   // the same retreat once more, for its numbers
                foreach (Row r in rows) Rows[r.Party] = r;
                _any = true;
            }
            if (!said) Log.Line(rows.Count + " parties that retreated keep away from the player until day " + Math.Floor((now + hours) / 24) + ", hour " + Math.Floor((now + hours) % 24));
        }

        /// <summary>The row that holds now, null when none does.</summary>
        internal static Row Of(string party, double now)
        {
            if (!_any || party == null) return null;
            lock (Rows) return Rows.TryGetValue(party, out Row r) && r.Until > now ? r : null;
        }

        /// <summary>Is an order that answers this message held back from me now? -1: an order without a message.</summary>
        internal static bool Holds(string party, int poke, double now) => Of(party, now) is Row r && poke <= r.Poke;

        /// <summary>The rows of a realm that still have int.MaxValue get this number; From and Until stay. How many there were.</summary>
        internal static int Number(string realm, int poke)
        {
            lock (Rows)
            {
                List<Row> without = Rows.Values.Where(r => r.Poke == int.MaxValue && r.Realm == realm).ToList();
                foreach (Row r in without) Rows[r.Party] = new Row { Party = r.Party, Realm = r.Realm, From = r.From, Until = r.Until, Poke = poke };
                return without.Count;
            }
        }

        /// <summary>The realms that have such a row that holds now.</summary>
        internal static List<string> Unnumbered(double now)
        {
            if (!_any) return new List<string>();
            lock (Rows) return Rows.Values.Where(r => r.Poke == int.MaxValue && r.Until > now).Select(r => r.Realm).Distinct().ToList();
        }

        internal static void Reset()
        {
            lock (Rows) { Rows.Clear(); _any = false; }
        }

        /// <summary>For the save's orders file, null when nothing holds. A retreat made after the hour asked for isn't the save's.</summary>
        internal static JArray Write(double now)
        {
            if (!_any) return null;
            lock (Rows)
            {
                var rows = new JArray(Rows.Values.Where(r => r.Until > now && r.From <= now + Same).OrderBy(r => r.Party, StringComparer.Ordinal)
                                          .Select(r => new JObject { ["party"] = r.Party, ["realm"] = r.Realm, ["from"] = r.From, ["until"] = r.Until, ["poke"] = r.Poke }));
                return rows.Count > 0 ? rows : null;
            }
        }

        private const double Same = 1e-6;

        /// <summary>From the save's orders file, added to what is there (the caller calls Reset first). Left out: a row that can't be read, one from after the hour loaded, and one whose time is up.</summary>
        internal static void Read(JToken rows, double now)
        {
            foreach (JToken t in rows as JArray ?? new JArray())
            {
                Row r = null;
                try
                {
                    if (t is JObject o) r = new Row { Party = (string)o["party"], Realm = (string)o["realm"], From = (double)o["from"], Until = (double)o["until"], Poke = (int)o["poke"] };
                }
                catch (Exception e) { Diag.Swallowed("reading a retreat's rest from the save", e); }
                if (string.IsNullOrEmpty(r?.Party) || !(r.From <= now + Same) || !(r.Until > now)) continue;
                lock (Rows) { Rows[r.Party] = r; _any = true; }
            }
        }

        /// <summary>
        /// For the realm's agent, with the report of the battle: until when its older orders rest, in the date and hour it reads everywhere; null when none of its lords' does now. me: my name. storms: the
        /// places I am in that one of these lords besieges, by name (Orders.RestSentence finds them).
        /// </summary>
        internal static string Sentence(string realm, string me, double now, IEnumerable<string> storms = null)
        {
            double until = double.NaN;
            if (_any && realm != null) lock (Rows) foreach (Row r in Rows.Values) if (r.Realm == realm && r.Until > now && !(r.Until <= until)) until = r.Until;
            if (double.IsNaN(until)) return null;
            string at = string.Join(" and ", (storms ?? new string[0]).Where(x => !string.IsNullOrEmpty(x)).Distinct());
            return "Your orders against " + me + "'s party rest until " + Text.When(until) + " for the lords who retreated with that army; an attack you order anew goes at once, also the same order again (adjust doesn't lift this)."
                   + (at.Length > 0 ? " A storm on " + at + " waits as long." : "");
        }
    }
}
