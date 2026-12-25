using System;
using System.Collections.Generic;
using System.Linq;

namespace BannerlordAgents
{
    /// <summary>
    /// Lords left with no order wake a self-waking agent (Dec 7, KNOWN-FAULTS 17). My rule is that the war room never orders a lord itself: a lord with no order wakes the agent, and the
    /// agent decides. Until now the no-order question was asked only after the answer to some other wake, so a lord who lost his order waited under the game's AI until one came: in run
    /// 20261205-1200-C2, when Gárjan's army of 10 parties broke up on day 38, Lek, Imák, Ask and the rest had no order for about 38 hours, and 113 such stretches of 12 hours or more were
    /// never put to the agent (221 in the doctrine run, the worst 73 hours).
    /// The realm's hourly look: an own lord leading his own party (or an army of his own) who holds no order of the agent's this hour, and did the hour before (an order of the agent's, a place in
    /// another lord's army, or no party at all: taken, or not yet of the realm), is told; all told in one hour go in one line, so a broken army is one wake, not ten. A lord told is not told
    /// again within AgainHours unless an order of the agent's held him in between. Only for an agent that sets its own wakes (agent.txt: wake = self); nothing at a load's first look (it reads
    /// the whole realm). Facts only. Worker.
    /// </summary>
    internal static class FreeLords
    {
        public const string Kind = "lords_no_order";
        /// <summary>How the line begins (the war room marks the lords it names as asked about: Room.LordsNoOrderLine).</summary>
        public const string LineStart = "Lords left with no order";
        public const int MostNamed = 12;
        public const double AgainHours = 24;

        private sealed class RealmState
        {
            /// <summary>Each own lord's party as the last hour saw it: 'o' under an order of the agent's, 'a' in another lord's army (or marching to join it), 'f' free.</summary>
            public Dictionary<string, char> Was = new Dictionary<string, char>(StringComparer.Ordinal);
            /// <summary>When each lord was last told about, by party.</summary>
            public readonly Dictionary<string, double> Told = new Dictionary<string, double>(StringComparer.Ordinal);
            public double Hours = double.NaN;
        }

        private static readonly Dictionary<string, RealmState> States = new Dictionary<string, RealmState>(StringComparer.Ordinal);

        // lords the game's side has just found out of their army, by party, with the hour: they go on guard now (Orders.OutOfArmies), so this hour's picture alone shows them without an order
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, double> Guarding = new System.Collections.Concurrent.ConcurrentDictionary<string, double>(StringComparer.Ordinal);

        internal static void OnGuardNext(string party, double hours) { if (party != null) Guarding[party] = hours; }

        /// <summary>A new campaign session (the smoke test): every realm's last hour forgotten.</summary>
        public static void Reset() { States.Clear(); Guarding.Clear(); }

        /// <summary>This hour's line for the realm, or none. first: the realm's first look of the session (nothing is told; the hour is only noted).</summary>
        public static List<Trigger> Look(Snapshot s, string fid, bool first)
        {
            var found = new List<Trigger>();
            RealmAgent ag = Agents.Of(fid);
            if (ag == null || !ag.Config.WakeSelf || s == null) { States.Remove(fid); return found; }
            if (!States.TryGetValue(fid, out RealmState st) || first || double.IsNaN(st.Hours) || s.Hours < st.Hours - 1e-6 || s.Hours - st.Hours > 48) States[fid] = st = new RealmState { Hours = double.NaN };
            bool fresh = double.IsNaN(st.Hours);
            var now = new Dictionary<string, char>(StringComparer.Ordinal);
            var told = new List<KeyValuePair<PartyRow, string>>();
            // the parties under an order of the agent's, once for the hour (not one search of the orders per lord)
            var held = new HashSet<string>(StringComparer.Ordinal);
            foreach (Tools.ToolInstance t in Tools.Runner.All()) if (t?.Order?.Party != null) held.Add(t.Order.Party);
            foreach (PartyRow r in s.Parties)
            {
                if (r.Kind != "lord" || r.Faction != fid || r.Id == s.PlayerParty || r.Leader == null || r.Men <= 0) continue;
                char state = held.Contains(r.Id) || (Guarding.TryGetValue(r.Id, out double since) && Math.Abs(s.Hours - since) < 1) ? 'o' : r.Attached || (r.ArmyLeader != null && r.ArmyLeader != r.Id) ? 'a' : 'f';
                now[r.Id] = state;
                if (state == 'o') { st.Told.Remove(r.Id); continue; }
                if (state != 'f' || fresh) continue;
                bool had = st.Was.TryGetValue(r.Id, out char was);
                if (had && was == 'f') continue;
                if (st.Told.TryGetValue(r.Id, out double at) && s.Hours - at < AgainHours - 1e-6) continue;
                told.Add(new KeyValuePair<PartyRow, string>(r, !had ? "freed, or new to your realm" : was == 'o' ? "his order ended" : "he is out of the army he marched in"));
            }
            st.Was = now;
            st.Hours = s.Hours;
            foreach (string id in st.Told.Where(kv => s.Hours - kv.Value > AgainHours).Select(kv => kv.Key).ToList()) st.Told.Remove(id);
            if (told.Count == 0) return found;
            told = told.OrderByDescending(kv => kv.Key.Strength).ThenBy(kv => kv.Key.Name, StringComparer.Ordinal).ToList();
            foreach (KeyValuePair<PartyRow, string> kv in told) st.Told[kv.Key.Id] = s.Hours;
            string Lord(KeyValuePair<PartyRow, string> kv) => (kv.Key.Name ?? kv.Key.Leader) + " [" + kv.Key.Leader + "], " + Text.N(kv.Key.Men) + " men (" + kv.Value + ")";
            string text = LineStart + " (the game's own AI leads each until you order him or leave him to it): " + string.Join("; ", told.Take(MostNamed).Select(Lord))
                          + (told.Count > MostNamed ? "; and " + (told.Count - MostNamed) + " more (lords/no-order)" : "") + ".";
            Diag.Count("notice:lords left with no order");
            Diag.Event("free lords", "told", new { realm = fid, hours = s.Hours, lords = told.Select(kv => new { party = kv.Key.Id, lord = kv.Key.Leader, why = kv.Value }).ToList() });
            found.Add(new Trigger { Hours = s.Hours, Kind = Kind, Text = text });
            return found;
        }
    }
}
