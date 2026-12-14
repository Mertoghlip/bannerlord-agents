using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BannerlordAgents;
using BannerlordAgents.Tools;
using Newtonsoft.Json.Linq;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// Module 0.30.0 (Dec 14: in my A game the look-up pages of the enemies a realm remembered were 95% of the helper's look-up time, for pages the agents read about a dozen
        /// times a session): an enemy's page as its first line in the book and the files, the very page made whole when asked, the page request answered through the channel,
        /// and the way threads running every item once.
        /// </summary>
        private static void PagesOnRequest0300Tests(string root)
        {
            PartyRow L(string id, string faction, float x, float y, int men) => new PartyRow
            {
                Id = "p_" + id, Leader = "lord_" + id, Name = "Lord " + id, Faction = faction, Kind = "lord", Men = men, Strength = men * 1.4f, Speed = 4.5f, FoodDays = 20, X = x, Y = y,
                Doing = "Hold", Spottable = true
            };
            Snapshot World0300(double h)
            {
                Snapshot s = ToolWorld(h, L("o1", "orcs", 100, 100, 300), L("o2", "orcs", 140, 100, 200), L("m1", "player_k", 160, 105, 500), L("m2", "player_k", 175, 100, 400),
                                       L("m3", "player_k", 150, 125, 350));
                s.WatchedSees.Remove("p_m3");   // out of sight: seen earlier only
                return s;
            }
            Snapshot snap = World0300(91000);
            List<SettlementRow> own = snap.Settlements.Where(x => x.Faction == "orcs").ToList();
            ViewParty earlier = Views.Party(snap, snap.PartyById["p_m3"], null, "enemy", own, "orcs");
            earlier.SeenHours = 90990;
            var lastSeen = new Dictionary<string, ViewParty> { ["p_m3"] = earlier };
            var w = new World(snap, "orcs", snap.WatchedSees, lastSeen);
            Dictionary<string, string> full = Facts.Lookups(w, lastSeen);
            var onRequest = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> heads = Facts.Lookups(new World(snap, "orcs", snap.WatchedSees, lastSeen), lastSeen, null, onRequest);
            Dictionary<string, string> noted = Facts.Lookups(new World(snap, "orcs", snap.WatchedSees, lastSeen), lastSeen, null, new HashSet<string>(StringComparer.OrdinalIgnoreCase), true);
            string First(string page) => page.Replace("\r", "").Split('\n')[0];
            bool keys = full.Keys.OrderBy(k => k).SequenceEqual(heads.Keys.OrderBy(k => k));
            bool ownSame = full.Where(kv => !onRequest.Contains(kv.Key)).All(kv => heads[kv.Key] == kv.Value);
            bool firstLines = onRequest.All(k => heads[k].TrimEnd() == First(full[k]) && full[k].Contains("Your lords who can reach it soonest:"));
            bool made = onRequest.All(k => Facts.EnemyPageFor(new World(snap, "orcs", snap.WatchedSees, lastSeen), k, lastSeen, null) == full[k]);
            bool byParty = Facts.EnemyPageFor(w, "p_m1", lastSeen, null) == full["lord_m1"];
            bool none = Facts.EnemyPageFor(w, "lord_o1", lastSeen, null) == null && Facts.EnemyPageFor(w, "lord_nobody", lastSeen, null) == null;
            bool note = onRequest.All(k => noted[k].StartsWith(First(full[k])) && noted[k].Contains(Facts.OnRequestNote(k)))
                        && Facts.OnRequestNote("lord_x").Contains("is made from the newest hour when you ask: look_up [");   // the war room's RouteTool.OnRequestMark
            Check(onRequest.SetEquals(new[] { "lord_m1", "lord_m2", "lord_m3" }) && keys && ownSame && firstLines && made && byParty && none && note,
                  "0.30.0: an enemy's page (in view or seen earlier) is its first line when asked for on request, the realm's own pages unchanged; made when asked, by its tag or its "
                  + "party, it is the very page the look-ups made whole; the files' note names how to ask (" + string.Join(", ", onRequest.OrderBy(k => k)) + "; " + keys + ownSame + firstLines + made
                  + byParty + none + note + ")");

            // through the channel: the war room's page-request in the orders folder, made in the writes lane from the newest hour, answered in book\pages
            string dir = Path.Combine(root, "pages0300");
            string keptDir = Settings.AgentDir, keptMode = Settings.Agent;
            Settings.AgentDir = dir;
            Settings.Agent = "live";
            try
            {
                Brain.Reset("smoketest-0300-pages", double.NaN, "orcs", null);
                Brain.Get("orcs").LastSeen["p_m3"] = earlier;
                Snapshot hour = World0300(91001);
                Brain.Decide(hour);
                for (Action step = Brain.NextStep(); step != null; step = Brain.NextStep()) step();
                for (Action a = Writes.Next(); a != null; a = Writes.Next()) a();
                RealmAgent ag = Agents.Of("orcs");
                string orders = Path.Combine(dir, "orders");
                Directory.CreateDirectory(orders);
                File.WriteAllText(Path.Combine(orders, "page-request-1.json"), "{\"page\":\"lord_m1\"}");
                File.WriteAllText(Path.Combine(orders, "page-request-2.json"), "{\"page\":\"lord_gone\"}");
                long madeBefore = Diag.CountOf("pages:made on asking");
                ag.Channel.Scan();
                for (Action a = Writes.Next(); a != null; a = Writes.Next()) a();
                string one = ReadIf(Path.Combine(dir, "book", "pages", "page-request-1.txt")), two = ReadIf(Path.Combine(dir, "book", "pages", "page-request-2.txt"));
                Snapshot latest = ag.Latest;
                string expect = Facts.EnemyPageFor(Runner.WorldFor(latest), "lord_m1", Brain.Get("orcs").LastSeen, Brain.Get("orcs").Trails);
                Check(one.Replace("\r", "") == ("ok\n" + expect).Replace("\r", "") && expect.Contains("Your lords who can reach it soonest:") && two.StartsWith("none: your realm knows no enemy lord or army lord_gone")
                      && !File.Exists(Path.Combine(orders, "page-request-1.json")) && Diag.CountOf("pages:made on asking") == madeBefore + 1,
                      "0.30.0: a page request in the orders folder is answered in book\\pages from the newest hour: the whole page, or why there is none (" + two.Split('\n')[0] + ")");
            }
            finally
            {
                Settings.AgentDir = keptDir;
                Settings.Agent = keptMode;
            }

            // the way threads: every item once, side by side; a failing item is told after all have run
            WayPool.Ensure(3);
            var got = new int[400];
            WayPool.Run(got.Length, i => got[i] += i * 2);
            bool once = got.Select((v, i) => v == i * 2).All(x => x);
            int ran = 0;
            bool told = false;
            try { WayPool.Run(50, i => { System.Threading.Interlocked.Increment(ref ran); if (i == 7) throw new InvalidOperationException("seven"); }); }
            catch (InvalidOperationException e) { told = e.InnerException?.Message == "seven"; }
            Check(WayPool.Threads == 3 && once && told && ran == 50, "0.30.0: the way threads run every item once, beside the caller, and an item's failure is told once all have run (" + WayPool.ItemsByPool + " items on the pool)");
        }
    }
}
