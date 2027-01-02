using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using BannerlordAgents;
using BannerlordAgents.Common;
using BannerlordAgents.Tools;
using Newtonsoft.Json.Linq;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// The wake reports since Jan 1, 2027: none for my own realm in a game I play, names out of a realm's own letters and joint plans raise no alarm, and the log times the orders (reports.none-for-mine, .checked,
        /// .both-know, .orders-timed). Written from the entries alone.
        /// </summary>
        private static void ReportsOfJan1Tests(string root)
        {
            string wasDir = Settings.AgentDir, wasAgent = Settings.Agent;
            var folders = Settings.AgentFolders.ToList();
            var dirs = Settings.AgentDirs.ToList();
            var moveSink = Runner.MoveSink; var releaseSink = Runner.ReleaseSink;
            try
            {
                Settings.Agent = "live";
                Settings.AgentFolders.Clear();
                Runner.MoveSink = (id, m) => { }; Runner.ReleaseSink = (id, why) => { };
                foreach (Action<string> part in new Action<string>[] { NoneForMine, BothKnow, OrdersTimed })
                    try { part(root); }
                    catch (Exception e) { Check(false, "reports of Jan 1: " + part.Method.Name + " ended early: " + e.ToString().Replace("\r\n", " | ")); }
            }
            finally
            {
                Settings.AgentDir = wasDir; Settings.Agent = wasAgent;
                Settings.AgentFolders.Clear(); Settings.AgentFolders.AddRange(folders);
                Settings.AgentDirs.Clear(); foreach (var d in dirs) Settings.AgentDirs[d.Key] = d.Value;
                Runner.MoveSink = moveSink; Runner.ReleaseSink = releaseSink;
                foreach (ToolInstance t in Runner.All()) Runner.Ended(t.Id, "test over");
            }
        }

        private static List<JObject> PokesOf(string realm) => Lines(ReadIf(Path.Combine(Brain.Dir, "pokes_" + realm + ".jsonl")));

        private static void NoneForMine(string root)
        {
            foreach (bool iPlay in new[] { true, false })
            {
                string what = iPlay ? "a game I play" : "a run nobody plays", dir = Path.Combine(root, "reports-mine-" + (iPlay ? "played" : "run"));
                AgentConfig mine = AgentConfig.FromSettings("player_k", Path.Combine(dir, "mine"), "live", "all");
                if (iPlay) { mine.Kind = "lieutenant"; mine.ChannelDir = Path.Combine(dir, "mine", "warroom"); Directory.CreateDirectory(mine.ChannelDir); }
                Brain.Reset("smoketest-reports-" + (iPlay ? "played" : "run"), double.NaN, new List<AgentConfig> { AgentConfig.FromSettings("orcs", Path.Combine(dir, "orcs"), "live", "all"), mine }, null);
                Snapshot World(double h)
                {
                    var me = new PartyRow { Id = "main_party", Leader = "main_hero", Name = "Aragorn", Faction = "player_k", Kind = "lord", Men = 500, Strength = 900, X = 165, Y = 105, Doing = "Hold", Spottable = true };
                    var vassal = new PartyRow { Id = "p_vas", Leader = "lord_vas", Name = "Halbarad", Faction = "player_k", Kind = "lord", Men = 300, Strength = 450, X = 168, Y = 100, Doing = "Hold", Spottable = true, InSettlement = "castle_men" };
                    var orc = new PartyRow { Id = "p_ug", Leader = "lord_ug", Name = "Ugluk", Faction = "orcs", Kind = "lord", Men = 400, Strength = 500, X = 150, Y = 104, Doing = "Hold", Spottable = true };
                    Snapshot s = ToolWorld(h, me, vassal, orc);
                    s.HumanPlays = iPlay;
                    s.Seats = new List<SeatSight>
                    {
                        new SeatSight { Realm = "orcs", Sees = s.WatchedSees, Inspected = s.InspectedByWatched, Hostile = s.HostileToWatched },
                        new SeatSight { Realm = "player_k", Sees = new Dictionary<string, Sighting> { ["p_ug"] = new Sighting { Party = "p_ug", By = "Halbarad", Distance = 18f } }, Inspected = new HashSet<string> { "castle_men", "village_men" }, Hostile = new HashSet<string> { "orcs" } }
                    };
                    return s;
                }
                double hour = iPlay ? 860000 : 861000;
                Brain.OnHour(World(hour));
                for (int i = 1; i <= 2; i++)
                {
                    Brain.OnNotice(new Notice { Id = 99000 + i + (iPlay ? 0 : 50), Hours = hour + i - 0.5, Kind = "besieged", Text = "Fornost is besieged by Ugluk (Misty Mountain Orcs), look " + i + ".", Factions = { "player_k" }, Place = "castle_men", Party = "p_ug" });
                    Brain.OnNotice(new Notice { Id = 99100 + i + (iPlay ? 0 : 50), Hours = hour + i - 0.5, Kind = "besieged", Text = "Orc Castle is besieged by Aragorn (Kingdom of Arnor and Gondor), look " + i + ".", Factions = { "orcs" }, Place = "castle_orc", Party = "main_party" });
                    Brain.OnHour(World(hour + i));
                }
                Files.FlushAll();
                List<JObject> mineWas = PokesOf("player_k"), orcs = PokesOf("orcs");
                // a wake report: the whole one or the one about the news
                bool Report(JObject p) => Regex.IsMatch(p.ToString(Newtonsoft.Json.Formatting.None), "YOUR LORDS AND ARMIES|REPORT FOR |WHAT BEARS ON IT|WHAT YOU CAN ASK");
                string Say(List<JObject> l) => l.Count + " records, " + l.Count(Report) + " with a report, the longest " + (l.Count == 0 ? 0 : l.Max(p => p.ToString().Length)) + " characters";
                Check(orcs.Count >= 2 && orcs.All(Report), "reports.none-for-mine: " + what + ": the rivals' wakes have their reports as before (" + Say(orcs) + ")");
                JObject[] news = mineWas.Where(p => p["triggers"]?.ToString().Contains("Fornost is besieged by Ugluk") == true).ToArray();
                Check(news.Length >= 1 && news.All(p => p["hours"] != null && Math.Abs((double)p["hours"] - hour) <= 3), "reports.none-for-mine: " + what + ": the record keeps when the news of my realm came, and what it was about (" + Say(mineWas) + "; " + (news.Length == 0 ? "none of Fornost" : news[0]["hours"] + " " + Regex.Replace(news[0]["triggers"].ToString(), @"\s+", " ")) + ")");
                string folder = Path.Combine(Brain.Dir, "reports");
                string[] files = Directory.Exists(folder) ? Directory.GetFiles(folder, "player_k_latest*") : new string[0];
                if (iPlay)
                {
                    Check(mineWas.Count > 0 && !mineWas.Any(Report) && files.All(f => !Regex.IsMatch(ReadIf(f), "YOUR LORDS AND ARMIES|REPORT FOR ")), "reports.none-for-mine: " + what + ": no wake report is written for my own realm (" + Say(mineWas) + "; files " + string.Join(", ", files.Select(Path.GetFileName)) + ")");
                    // what my lieutenant reads is brought up to date just before he is asked
                    Brain.OnHour(World(hour + 3));
                    Brain.LieutenantPapersNow(Agents.Of("player_k"));
                    Files.FlushAll();
                    string report = ReadIf(Path.Combine(mine.ChannelDir, "report.txt"));
                    Check(report.StartsWith("SITUATION AT " + Text.When(hour + 3)) && report.Contains("Halbarad"), "reports.caught-up: and what my lieutenant reads is written from the newest hour when he is asked (" + report.Split('\n')[0].Trim() + ")");
                }
                else
                {
                    Check(mineWas.Count > 0 && mineWas.All(Report), "reports.none-for-mine: " + what + ": every realm has an agent who reads its reports, the realm of the player's party too: nothing changes (" + Say(mineWas) + ")");
                    Check(ReadIf(Path.Combine(dir, "mine", "poke.txt")).Contains("WHY YOU ARE ASKED NOW"), "reports.none-for-mine: and its agent is asked");
                }
            }
        }

        private static void BothKnow(string root)
        {
            string[] realms = { "orcs", "dg", "rohan" };
            Brain.Reset("smoketest-both-know", double.NaN, realms.Select(r => AgentConfig.FromSettings(r, Path.Combine(root, "both-know-" + r), "live", "all")).ToList(), null);
            Snapshot World(double h)
            {
                Snapshot s = ToolWorld(h, new PartyRow { Id = "p_bolg", Leader = "lord_bolg", Name = "Bolg", Faction = "orcs", Kind = "lord", Men = 300, Strength = 400, Speed = 5, FoodDays = 10, X = 104, Y = 100, Doing = "Hold", Spottable = true });
                s.Factions["dg"] = new FactionRow { Id = "dg", Name = "Dol Guldur", Ruler = "Khamul", AtWar = { "player_k" }, Allies = { "orcs", "rohan" } };
                s.Factions["rohan"] = new FactionRow { Id = "rohan", Name = "Rohan", Ruler = "Theoden", AtWar = { "player_k" }, Allies = { "orcs", "dg" } };
                s.Factions["orcs"].Allies.AddRange(new[] { "dg", "rohan" });
                s.FactionNames["dg"] = "Dol Guldur"; s.FactionNames["rohan"] = "Rohan";
                // three lords of mine whom nobody of theirs has ever seen
                foreach (var (id, name) in new[] { ("hal", "Halbarad"), ("elf", "Haldir"), ("imr", "Imrahil") }) Add(s, new PartyRow { Id = "p_" + id, Leader = "lord_" + id, Name = name, Faction = "player_k", Kind = "lord", Men = 400, Strength = 800, X = 900, Y = 900, Doing = "Hold", Spottable = true });
                s.Seats = realms.Select(r => new SeatSight { Realm = r, Sees = new Dictionary<string, Sighting>(), Inspected = new HashSet<string>(), Hostile = new HashSet<string> { "player_k" } }).ToList();
                return s;
            }
            double hour = 870000;
            void Hour() { Brain.OnHour(World(++hour)); Files.FlushAll(); }
            // whether a name in a report for that realm raises an alarm
            bool Alarm(string realm, string id) => Flagged(realm, "- somebody [" + id + "] is on the march.").Count > 0;
            List<string> Flagged(string realm, string report)
            {
                Snapshot s = World(hour).SeatViews().Single(x => x.Watched == realm);
                List<string> known = Brain.Known(s, realm, s.WatchedSees, Brain.Get(realm), Runner.WorldFor(s), null).ToList();
                return Audit.Fog(Views.Build(s, realm, s.WatchedSees, s.HostileToWatched, Brain.Get(realm)), report, s.WatchedSees, s.InspectedByWatched, known).ToList();
            }
            string Alarms(string id) => string.Join(", ", realms.Select(r => r + " " + (Alarm(r, id) ? "alarm" : "none")));
            string Send(string from, string json, out string status) => Allies.Send(Agents.Of(from).Latest, from, JObject.Parse(json.Replace('\'', '"')), "agent", 1, out status);

            Hour();
            Check(realms.All(r => Alarm(r, "lord_hal") && Alarm(r, "lord_elf") && Alarm(r, "lord_imr")), "reports.checked: a lord a realm has no way to know of raises an alarm in a report for it (" + Alarms("lord_hal") + ")");
            string said = Send("orcs", "{'to': 'dg', 'text': 'Halbarad [lord_hal] is alone: fall on him with me.'}", out string st);
            Check(st == "sent" && !Alarm("orcs", "lord_hal") && !Alarm("dg", "lord_hal") && Alarm("rohan", "lord_hal"), "reports.both-know: a letter from the Orcs to Dol Guldur names Halbarad: his name raises none for either, and still does for Rohan (" + Alarms("lord_hal") + "; " + said + ")");
            Check(Alarm("orcs", "lord_elf") && Alarm("dg", "lord_elf"), "reports.both-know: a name that stands in no letter still does (" + Alarms("lord_elf") + ")");
            said = Send("orcs", "{'to': 'dg', 'text': 'Together, then.', 'plan': {'what': 'strike', 'where': 'p900_900', 'when': 'Summer 12', 'parts': {'orcs': 'the north, against Haldir [lord_elf]', 'dg': 'the south, against Imrahil [lord_imr]'}}}", out st);
            foreach (string id in new[] { "lord_elf", "lord_imr" })
                Check(st == "sent" && !Alarm("orcs", id) && !Alarm("dg", id) && Alarm("rohan", id), "reports.both-know: and so it is with what stands in a joint plan (" + id + ": " + Alarms(id) + "; " + said + ")");
            Hour(); Hour();
            // the reports as they went out. This made-up map has no section on diplomacy, so the allied realms' own ids are flagged in them, letter or not: only the lords of the letter and the plan are looked at
            string[] sent = realms.Take(2).Select(r => ReadIf(Path.Combine(root, "both-know-" + r, "poke.txt"))).ToArray(), named = { "[lord_hal]", "[lord_elf]", "[lord_imr]" };
            string[] wrong = realms.Take(2).SelectMany((r, k) => Flagged(r, realms.Aggregate(sent[k], (text, id) => text.Replace("[" + id + "]", "")))).Where(l => named.Any(l.Contains)).ToArray();
            Check(named.All(x => sent.Any(s => s.Contains(x))) && wrong.Length == 0, "reports.both-know: the letter and the plan stand in the reports of the two, and none of their names raises an alarm there (" + named.Count(x => sent.Any(s => s.Contains(x))) + " of 3 names stand in them; " + (wrong.Length == 0 ? "none" : wrong[0]) + ")");
            Check(ReadIf(Path.Combine(root, "both-know-dg", "poke.txt")).Contains("[lord_hal]"), "this bench: Dol Guldur's message has the letter with his name");
            // over a load
            Files.FlushAll();
            Brain.Reset("smoketest-both-know", double.NaN, realms.Select(r => AgentConfig.FromSettings(r, Path.Combine(root, "both-know-" + r), "live", "all")).ToList(), null);
            Hour();
            Check(!Alarm("orcs", "lord_hal") && !Alarm("dg", "lord_imr") && Alarm("rohan", "lord_hal") && Alarm("rohan", "lord_imr"), "reports.both-know: after a load it is the same (" + Alarms("lord_hal") + "; " + Alarms("lord_imr") + ")");
        }

        private static void OrdersTimed(string root)
        {
            if (Diag.SessionDir == null) Diag.StartLaunch();   // alone, without the checks before it
            Brain.Reset("smoketest-orders-timed", double.NaN, new List<AgentConfig> { AgentConfig.FromSettings("orcs", Path.Combine(root, "orders-timed"), "live", "all") }, null);
            PartyRow Orc(string id, float x) => new PartyRow { Id = "p_" + id, Leader = "lord_" + id, Name = id, Faction = "orcs", Kind = "lord", Men = 300, SizeLimit = 500, Strength = 400, Speed = 5, FoodDays = 20, X = x, Y = 100, Doing = "Hold", Spottable = true, Morale = 80 };
            Snapshot World(double h) => ToolWorld(h, Orc("one", 104), Orc("two", 130), new PartyRow { Id = "p_foe", Leader = "lord_foe", Name = "Halbarad", Faction = "player_k", Kind = "lord", Men = 100, Strength = 100, Speed = 4, X = 112, Y = 104, Doing = "Hold", Spottable = true });
            string Trace() { Diag.Drain(); return string.Concat(Directory.GetFiles(Diag.SessionDir, "trace*.jsonl").OrderBy(f => f).Select(ReadIf)); }
            Brain.OnHour(World(880000));
            Runner.Start(96001, new ToolOrder { Tool = "engage", Lord = "lord_one", LordName = "one", Party = "p_one", Target = "p_foe", Realm = "orcs" });
            Runner.Start(96002, new ToolOrder { Tool = "defend", Lord = "lord_two", LordName = "two", Party = "p_two", At = "castle_two", Realm = "orcs", Places = { "castle_two" } });
            int before = Trace().Length;
            for (int h = 1; h <= 3; h++) Brain.OnHour(World(880000 + h));
            Files.FlushAll();
            string[] since = Trace().Substring(before).Split('\n').Where(l => l.Trim().Length > 0).ToArray();
            // the names of the numbers are free: an order's kind with a number of its own, and the parts of the work with theirs
            string[] kinds = since.Where(l => Regex.IsMatch(l, "\"engage\"\\s*:\\s*([\\d.]|[\\[{][^\\]}]*\\d\\.\\d)") && Regex.IsMatch(l, "\"defend\"\\s*:\\s*([\\d.]|[\\[{][^\\]}]*\\d\\.\\d)")).ToArray(), parts = since.Where(l => new[] { "help", "shelter", "food" }.All(p => Regex.IsMatch(l, "\"[a-z_ ]*" + p + "[a-z_ ]*\"\\s*:\\s*[\\[{]?\\s*[\\d.]"))).ToArray();
            Check(kinds.Length >= 2, "reports.orders-timed: each in-game hour the log says how long the orders took, by their kind (" + kinds.Length + " lines in three hours" + (kinds.Length > 0 ? "; " + kinds[0].Substring(0, Math.Min(300, kinds[0].Length)) : "") + ")");
            Check(parts.Length >= 2, "reports.orders-timed: and by part of the work, such as help, shelter and food (" + parts.Length + " lines" + (parts.Length > 0 ? "; " + parts[0].Substring(0, Math.Min(300, parts[0].Length)) : "") + ")");
        }
    }
}
