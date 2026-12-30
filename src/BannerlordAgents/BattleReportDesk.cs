using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BannerlordAgents.Battle;
using Newtonsoft.Json.Linq;

namespace BannerlordAgents
{
    /// <summary>
    /// The way of the battles' reports to the realms' agents (contract battle-report, section 5): what the game hands over goes into the campaign's book, and at each hour of a realm what is
    /// due goes out as a notice for that realm alone. Whatever goes wrong here ends in the log: the hour, its message and the game go on (battle-report.nobody-waits).
    ///
    /// Helper's thread. No game types.
    /// </summary>
    internal static class BattleReportDesk
    {
        /// <summary>Kind: of every notice here. Lost, Words: the sorts of news that wake its agent, at once and within the hours news may wait (WakeRules.NewsLanes).</summary>
        internal const string Kind = "battle_report", Lost = "battle_lost", Words = "battle_words", LookupName = "commander_reports", FileName = "battle_reports.jsonl";

        private static BattleReportBook _book = new BattleReportBook(null, null, null);
        private static History _history;

        /// <summary>A part that was made into a notice and stands in no message yet. Notice: the one that wakes; 0 for one that goes along.</summary>
        private sealed class Given { public string Realm; public int Notice; public BattleTelling Telling; }
        private static readonly List<Given> Out = new List<Given>();

        /// <summary>A campaign was loaded: its book is read, and what the commanders have written of its battles meanwhile is looked for at once.</summary>
        internal static void Reset(string dataDir, string campaign, History history, double hours) => Quietly("the battles' reports at a load", () =>
        {
            Out.Clear();
            _history = history;
            _book = new BattleReportBook(null, campaign, history);   // should the next line fail, nothing of the game that was left is told in this one
            _book = new BattleReportBook(dataDir == null ? null : Path.Combine(dataDir, FileName), campaign, history);
            Look(hours);
        });

        /// <summary>A battle has ended on the map. others: the line for each other realm whose lords retreated beside the commander's.</summary>
        internal static void Over(BattleReport r, List<KeyValuePair<string, string>> others = null) => Quietly("a battle's report", () =>
        {
            _book.Over(r);
            foreach (KeyValuePair<string, string> o in others ?? new List<KeyValuePair<string, string>>()) _book.Rests(r, o.Key, o.Value);
            Log.Line("the battle agent: a report of battle " + r.Battle + " is made for the agent of " + r.Realm + ": " + r.Ended);
        });

        /// <summary>
        /// What is due at this hour of a realm. One that wakes is news like any other; one that doesn't opens the next message, among what happened since the agent's last answer. Either way
        /// the text stands whole in the realm's history.
        /// </summary>
        internal static void Hour(RealmAgent agent, double hours) => Quietly("the battles' reports of the hour", () =>
        {
            if (agent?.Realm == null || !agent.On || agent.Config.IsLieutenant) return;
            Look(hours);
            foreach (BattleTelling t in _book.Due(agent.Realm))
            {
                bool wakes = t.Wakes != BattleWaking.No;
                var n = new Notice
                {
                    Id = NoticeIds.Next(), Hours = hours, Kind = Kind, Text = t.Text, Factions = { agent.Realm }, Place = BattleReports.PlaceOf(_book.Held.FirstOrDefault(r => r.Battle == t.Battle)),
                    News = !wakes ? null : t.Wakes == BattleWaking.Soon ? Lost : Words, RecordOnly = !wakes, Since = wakes ? null : new Dictionary<string, string> { [agent.Realm] = t.Text }
                };
                Out.Add(new Given { Realm = agent.Realm, Notice = wakes ? n.Id : 0, Telling = t });
                Brain.OnNotice(n);
            }
        });

        /// <summary>A message to a realm's agent has been written: what stands in it counts as told from now on. news: why it is woken; since: what happened since its last answer.</summary>
        internal static void Written(string realm, int poke, double hours, IEnumerable<Trigger> news, ICollection<string> since) => Quietly("what was told of the battles", () =>
        {
            foreach (Given g in Out.Where(g => g.Realm == realm && (g.Notice != 0 ? news != null && news.Any(t => t.Notice == g.Notice) : since != null && since.Contains(g.Telling.Text))).ToList())
            {
                Out.Remove(g);
                _book.Told(g.Telling, poke, hours, _history?.Label, WallTime.Now());
            }
        });

        internal static string Page(string realm) => _book.Page(realm);
        /// <summary>The ids that stand in what this realm's agent is told of its battles, for the fog check.</summary>
        internal static List<string> Ids(string realm) => _book.Ids(realm).ToList();

        /// <summary>The commander's words on battles that have none yet: the battle room lays them into the battle's own folder when its look back is done.</summary>
        private static void Look(double hours)
        {
            foreach (string battle in _book.Missing)
                Quietly("the commander's words on a battle", () =>
                {
                    string path = Path.Combine(BattleOptions.Folder, battle, "report.json");
                    if (!File.Exists(path)) return;
                    JObject o = Json.Raw(File.ReadAllText(path));
                    if (o["battle"] is JToken b && (string)b != battle) return;
                    _book.Words(battle, (string)o["why"], (string)o["next"], hours, _history?.Label, WallTime.Now());
                });
        }

        private static void Quietly(string what, Action a)
        {
            try { a(); }
            catch (Exception e) { Diag.Error(what, e); }
        }
    }
}
