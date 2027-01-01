using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using BannerlordAgents.Battle;
using BannerlordAgents.Tools;
using Newtonsoft.Json.Linq;

namespace BannerlordAgents
{
    /// <summary>
    /// The words of the realms' agents between their books (BattleWordBook) and the rest of the module (contract battle-word, sections 7 and 9): whom an id means on the realm's newest hour,
    /// what is written beside a save and taken back at its load, and the page. My lieutenant has no part in any of it. Only what is said there of the game's thread runs on it.
    /// </summary>
    internal static class BattleWordWay
    {
        /// <summary>The name of the look-up, and of the field in the save's orders file.</summary>
        internal const string LookupName = "battle_words";

        /// <summary>Has this agent a commander to give a word to? Not my lieutenant, nor a front of his.</summary>
        internal static bool Gives(RealmAgent a) => a != null && !a.Config.IsLieutenant;

        /// <summary>The campaign's hour now; right after a load, before the clock has run, the hour that was loaded.</summary>
        internal static double Now => Diag.Hours >= 0 ? Diag.Hours : Bridge.LoadedAt;

        /// <summary>Whom an id means for this realm on that hour; null as long as no hour of the realm has been copied.</summary>
        internal static Func<string, BattleWordWho> Who(Snapshot s, string realm) => s == null ? (Func<string, BattleWordWho>)null : id => Find(s, realm ?? s.Watched, id);

        private static BattleWordWho Find(Snapshot s, string realm, string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return null;
            if (Spots.TryParse(id, out float x, out float y)) return new BattleWordWho { Id = Spots.Id(x, y), Kind = BattleWord.Place, Name = Spots.Describe(s, x, y), X = x, Y = y };
            if (s.SettlementById.TryGetValue(id, out SettlementRow h))
                return h.Kind == "castle" || h.Kind == "town" || h.Kind == "village" ? new BattleWordWho { Id = h.Id, Kind = BattleWord.Place, Name = h.Name, X = h.X, Y = h.Y } : null;
            BattleWordWho Lord(string hero, string name) => new BattleWordWho { Id = hero, Kind = BattleWord.Lord, Name = name };
            if (s.PartyById.TryGetValue(id, out PartyRow p)) return p.Kind == "lord" && p.Faction == realm && p.Leader != null ? Lord(p.Leader, p.Name) : null;
            p = s.Parties.FirstOrDefault(r => r.Kind == "lord" && r.Leader == id);
            if (p != null) return p.Faction == realm ? Lord(id, p.Name) : null;
            // a lord with no party of his own, or a prisoner: he can lead an army again
            UnledRow u = s.Unled?.FirstOrDefault(r => r?.Hero == id);
            if (u != null) return Lord(id, u.Name);
            CaptiveRow c = s.Captives?.FirstOrDefault(r => r?.Hero == id);
            return c == null ? null : Lord(id, c.Name);
        }

        // ---------- who is under orders against me (battle-word.moves-nobody, named-lords) ----------

        /// <summary>Orders that leave the one their lord holds in force.</summary>
        private static readonly HashSet<string> Beside = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "adjust", "add", "wages", "boost", "gift", "grain" };

        /// <summary>
        /// The lords of this agent's realm whose orders lead them at me on its newest hour, but for those who get another order in the same answer (orders: that answer's) or have one waiting for the
        /// clock: once an army has reached me the clock stands still, and the agent would read that they still attack, though it has called them off. Empty before the realm's first hour. him: my name. Helper.
        /// </summary>
        internal static List<BattleWordOrder> UnderOrders(RealmAgent a, IEnumerable<AgentChannel.AgentOrder> orders, out string him)
        {
            him = null;
            Snapshot s = a?.Latest;
            if (s?.Watched == null || s.WatchedSees == null || !s.HumanPlays) return new List<BattleWordOrder>();
            try
            {
                IEnumerable<AgentChannel.AgentOrder> waiting = Background.ToMain.OfAgents().OfType<AgentChannel.AgentOrder>().Where(o => o.Realm == null || o.Realm == a.Realm);
                var anew = new HashSet<string>((orders ?? Enumerable.Empty<AgentChannel.AgentOrder>()).Concat(waiting).Where(o => o.Unread == null && o.Lord != null && !Beside.Contains((o.Do ?? "").Trim()))
                                                .Select(o => o.Lord.Trim().Trim('[', ']').Trim()), StringComparer.OrdinalIgnoreCase);
                return Runner.AgainstHim(s, anew, out him);
            }
            catch (Exception e)
            {
                Diag.Error("working out the receipt of an answer", e);   // the word stands all the same; nothing on the screen says that there is one (battle-word.not-for-me)
                return new List<BattleWordOrder>();
            }
        }

        // ---------- a save and a load ----------

        /// <summary>The words of the save just loaded, until the helper has put them into the realms' books: which game they belong to, its campaign, and the field of the save's file (null: none).</summary>
        private sealed class Loaded { public int Game; public string Campaign, Load; public JObject Kept; }
        private static Loaded _loaded;
        private static Loaded Waiting { get { Loaded l = Volatile.Read(ref _loaded); return l != null && l.Game == Background.WorkingFor ? l : null; } }

        /// <summary>
        /// The words of one realm that are in force now, for the game's thread: at once after a load too, also while the helper is still at the game that was left
        /// (battle-word.with-the-save). Nothing is read from a file, and nothing is waited for.
        /// </summary>
        internal static IReadOnlyList<BattleWord> Standing(string realm, double hours)
        {
            BattleWordBook own = !Background.IsWorker && Background.HelperBehind ? null : Agents.Of(realm)?.Words;
            Loaded l = Waiting;
            return (l == null ? own : Together(l, realm, own))?.Standing(hours) ?? new BattleWord[0];
        }

        /// <summary>The save's words, and over them what was given since its load: an answer to a message from before the save can have been read already.</summary>
        private static BattleWordBook Together(Loaded l, string realm, BattleWordBook own)
        {
            var b = new BattleWordBook();
            b.Import(new JArray((l.Kept?[realm] as JArray ?? new JArray()).Concat(own?.Export(double.NaN).Where(w => (string)w["load"] == l.Load) ?? Enumerable.Empty<JToken>())), l.Campaign);
            return b;
        }

        /// <summary>The words in force at a save, by realm; empty when there is none. On the game's thread as the save begins, so that none given later is among them, or on the helper's.</summary>
        internal static JObject KeepForSave(double hours)
        {
            bool behind = !Background.IsWorker && Background.HelperBehind;
            IEnumerable<string> realms = behind ? Waiting?.Kept?.Properties().Select(p => p.Name) ?? Enumerable.Empty<string>() : Agents.All.Where(a => a.Realm != null && Gives(a)).Select(a => a.Realm);
            var o = new JObject();
            foreach (string realm in realms.Distinct())
            {
                var b = new BattleWordBook();
                JArray own = b.With(Standing(realm, hours)).Export(hours);
                if (own.Count > 0) o[realm] = own;
            }
            return o;
        }

        /// <summary>Game's thread, at a load, after the helper's reset was posted: the words written down at that save count from now on. kept: the file's field; null: no file, or none in it.</summary>
        internal static void AtLoad(JObject kept)
        {
            Volatile.Write(ref _loaded, kept == null ? null : new Loaded { Game = Background.Game, Campaign = Bridge.CampaignId, Load = Bridge.LoadId, Kept = kept });
            if (kept != null) Background.Post("words to the commanders carried on", TakeUp);
        }

        /// <summary>Helper, once after a load's reset: the save's words go into the realms' books. Before an answer changes one or the page is written it is done if it hasn't been yet.</summary>
        internal static void TakeUp()
        {
            Loaded l = Waiting;
            if (l == null) return;
            foreach (RealmAgent a in Agents.All)
            {
                if (a.Realm == null || !Gives(a)) continue;
                a.Words.With(Together(l, a.Realm, a.Words).Standing(double.NaN));
                int n = a.Words.Standing(Now).Count;
                if (n > 0) Diag.Event("orders", "words to the commander carried on", new { realm = a.Realm, words = n });
            }
            Interlocked.CompareExchange(ref _loaded, null, l);
        }

        // ---------- the page ----------

        /// <summary>The realm's page of them, for its agent alone, and only in a game I play in person; null when none stands.</summary>
        internal static string Page(Snapshot s, string realm)
        {
            RealmAgent a = Agents.Of(realm);
            if (s == null || !s.HumanPlays || !Gives(a)) return null;
            TakeUp();
            return a.Words.Page(s.Hours);
        }
    }
}
