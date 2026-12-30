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
        /// Dec 7 (docs/KNOWN-FAULTS.md, group E: the order door and its progress checks, the agent channel, the look-up pages, the fog check, the alarms, counters and logs):
        /// each fault's example run through the code it went through, with the entry's numbers where it gives them.
        /// </summary>
        private static void Fixes0290ETests(string root)
        {
            // the realm agent the tests before these left, put back at the end
            AgentConfig keptConfig = Agents.Of("orcs")?.Config;
            string keptCampaign = Path.GetFileName(Brain.Dir);
            try
            {
                OrderRules0290E();
                Gold0290E();
                Lags0290E(root);
                Channel0290E(root);
                Fog0290E(root);
                Steps0290E(root);
                Logs0290E(root);
            }
            finally
            {
                if (keptConfig != null) Brain.Reset(keptCampaign, double.NaN, new List<AgentConfig> { keptConfig }, null);
            }
        }

        /// <summary>Entries 8, 27, 58, 45, 36 and 43: the order door's and the hourly checks' rules (OrderRules), which Orders asks on the game's thread.</summary>
        private static void OrderRules0290E()
        {
            // 8: Alenon leads an army and his guard order holds him; the game's army logic moves him every hour or two for 16 days
            Check(OrderRules.TakesArmyMove("hold", true) && !OrderRules.TakesArmyMove("hold", false) && !OrderRules.TakesArmyMove("goto", true),
                  "entry 8: a lord who leads an army and holds takes the army's own move; a lord alone, or an army leader sent somewhere, is turned back to his order");
            int alarms = 0, oldAlarms = 0;
            double lastAlarm = double.NaN;
            double h0 = 2195300;
            for (int day = 0; day < 16; day++)
                for (int move = 0; move < 4; move++)
                {
                    // each new move of his order clears the once-a-move mark; each move is given again three times by the army logic within 6 hours
                    bool alarmedThisMove = false, oldAlarmed = false;
                    for (int k = 1; k <= 3; k++)
                    {
                        double now = h0 + day * 24 + move * 6 + k;
                        if (OrderRules.FightAlarmDue(k, alarmedThisMove, lastAlarm, now)) { alarms++; alarmedThisMove = true; lastAlarm = now; }
                        if (k >= 3 && !oldAlarmed) { oldAlarms++; oldAlarmed = true; }
                    }
                }
            Check(alarms == 16 && oldAlarms == 64,
                  "entry 8: \"something keeps turning him from the order\" fires at most once a day for one order: 16 alarms in 16 days, where the once-a-move rule gave " + oldAlarms + " (" + alarms + ")");

            // 27: Feren in a battle from Winter 15, 16:00 to Winter 16, 02:00, 13.7 from Dale, then standing a few hours after it
            float best = float.MaxValue, spotX = 0, spotY = 0;
            double progressAt = 0, movedAt = 0;
            bool hasSpot = false, stuckMark = false;
            double b0 = 2196000;
            bool Hour(float d, double now, bool stand) => OrderRules.StuckHour(d, 500, 500, stand, now, ref best, ref progressAt, ref hasSpot, ref spotX, ref spotY, ref movedAt, ref stuckMark);
            bool early = false;
            for (int k = 0; k < 3; k++) early |= Hour(17.7f - 2 * k, b0 + k, false);     // marching on Dale, 13.7 away when the battle finds him
            for (int k = 3; k <= 13; k++) early |= Hour(13.7f, b0 + k, true);           // in the battle, 10 hours: the clocks stand
            bool firstHourOut = Hour(13.7f, b0 + 14, false), secondHourOut = Hour(13.7f, b0 + 15, false);
            bool sixOut = false;
            for (int k = 16; k <= 20; k++) sixOut |= Hour(13.7f, b0 + k, false);
            // the old way: the battle's hours skipped without moving the clocks
            float ob = float.MaxValue, osx = 0, osy = 0;
            double op = 0, om = 0;
            bool ohs = false, oal = false;
            for (int k = 0; k < 3; k++) OrderRules.StuckHour(17.7f - 2 * k, 500, 500, false, b0 + k, ref ob, ref op, ref ohs, ref osx, ref osy, ref om, ref oal);
            bool oldFirstOut = OrderRules.StuckHour(13.7f, 500, 500, false, b0 + 14, ref ob, ref op, ref ohs, ref osx, ref osy, ref om, ref oal);
            Check(!early && !firstHourOut && !secondHourOut && sixOut && oldFirstOut,
                  "entry 27: the stuck check's clocks move on through a 10-hour battle: no \"order stuck\" in his first hours out (the old way said it at once), only after 6 more hours with no progress");

            // 58: Thálfi bound into Felegoth, 5.3 away, from 1.5 minutes after its siege began, for 12 hours
            best = float.MaxValue; progressAt = movedAt = 0; hasSpot = stuckMark = false;
            bool besiegedAlarm = false;
            for (int k = 0; k <= 12; k++) besiegedAlarm |= Hour(5.3f, b0 + 100 + k, OrderRules.ClocksStand(false, false, false, true));
            Check(!besiegedAlarm && OrderRules.ClocksStand(false, false, true, false) && OrderRules.ClocksStand(true, false, false, false) && !OrderRules.ClocksStand(false, false, false, false),
                  "entry 58: no \"order stuck\" for a lord bound into a holding under siege (12 hours at 5.3 from Felegoth's gate), nor for one inside one, nor in a battle");

            // 45: Ratagost at Rad-snar, looted: he stands 1.0 from its gate, outside
            Check(OrderRules.AtVillageEdge(true, false, 1.0f) && !OrderRules.AtVillageEdge(true, false, 2.6f) && !OrderRules.AtVillageEdge(false, false, 1.0f) && !OrderRules.AtVillageEdge(true, true, 0f)
                  && OrderRules.VillageEdge == 2f,
                  "entry 45: a lord standing at a village's edge (1.0 from Rad-snar's gate, looted) has reached his stop, as the tools' own \"arrived\" counts within 2; a castle's gate is not its inside");

            // 36 and 43: Aragorn (the ruler) told to join; 11 lords told to join Aragorn, who leads no army, with no gather in the answer
            string ruler = OrderRules.JoinRefusal("Aragorn", true, false, "Dáin II Ironfoot", true, false);
            string noArmy = OrderRules.JoinRefusal("Alenon", false, false, "Aragorn", false, false);
            string ownArmy = OrderRules.JoinRefusal("Górli", false, true, "Aragorn", true, false);
            Check(ruler == "Aragorn rules the realm, and the game never calls a ruler into another lord's army, so he cannot join one"
                  && noArmy == "Aragorn leads no army, and this answer forms none under him (gather), so there is no army to join"
                  && ownArmy != null && ownArmy.Contains("leads an army of his own")
                  && OrderRules.JoinRefusal("Alenon", false, false, "Aragorn", false, true) == null && OrderRules.JoinRefusal("Alenon", false, false, "Aragorn", true, false) == null,
                  "entries 36 and 43: a join is refused when given for the ruler, and to a lord who leads no army unless a gather in the same answer forms it: " + ruler + " | " + noArmy);

            // 42: the gift's text and the instructions say the giver keeps his order
            string library = Library.Text();
            string root = FindRepo();
            string system = root != null ? File.ReadAllText(Path.Combine(root, "agent", "warroom-system.template.md")) : "";
            string files = root != null ? File.ReadAllText(Path.Combine(root, "agent", "warroom-files.template.md")) : "";
            string cont = root != null ? File.ReadAllText(Path.Combine(root, "agent", "warroom-continuous.template.md")) : "";
            const string line = "A new order for a lord replaces the old one; wages, gift and grain are not orders of that kind and leave his order as it is.";
            Check(library.Contains("A gift is no order for the giver: he keeps the order he holds. A then on a gift is the giver's next order, started as soon as the gift is made.")
                  && root != null && system.Contains(line) && files.Contains(line) && cont.Contains(line),
                  "entry 42: the gift's text says the giver keeps his order and what its then does, and the instructions' one-order rule leaves gifts and wages out");
        }

        /// <summary>The repository's root, found up from the smoke test's folder (null when not there).</summary>
        private static string FindRepo()
        {
            for (string d = AppDomain.CurrentDomain.BaseDirectory; d != null; d = Path.GetDirectoryName(d))
                if (File.Exists(Path.Combine(d, "agent", "warroom-system.template.md"))) return d;
            return null;
        }

        /// <summary>Entry 30: the "too little gold" ending names the recruit's price beside the floor.</summary>
        private static void Gold0290E()
        {
            string text = OrderRules.TooLittleGold(3075, 26, 3050);
            Check(text == "volunteers are within reach, but he has too little gold: 3,075, and the cheapest of them costs 26; the game keeps a lord from recruiting when paying would leave him below 3,050"
                  && OrderRules.TooLittleGold(3075, -1, 3050).EndsWith("below 3,050"),
                  "entry 30 (day 34): the ending names the recruit's price, so gold above the floor reads right: " + text);
        }

        /// <summary>Entry 21: the measured order delay is kept across game sessions; until it is measured, the figure is said to be the earlier runs'.</summary>
        private static void Lags0290E(string root)
        {
            string dir = Path.Combine(root, "fix0290e_lags");
            var cfg = AgentConfig.FromSettings("orcs", dir, "live", "all");
            Brain.Reset("smoketest-0290e-lags", double.NaN, new List<AgentConfig> { cfg }, null);
            Channel ch = AgentChannel.For("orcs");
            ch.Lag(out double wu0, out double wl0);
            ch.ReviewLag(out double ru0, out double rl0);
            string unmeasured = Views.LagLine(wu0, wl0, ru0, rl0, reviewFirst: true, wakeMeasured: ch.LagMeasured, reviewMeasured: ch.ReviewLagMeasured);
            double h = 2194000;
            for (int k = 0; k < 6; k++)
            {
                int n = 31000 + k;
                ch.OnPoke(n, h + 30 * k, new List<Trigger> { new Trigger { Hours = h + 30 * k, Kind = "quiet_day", Text = "A full day." } }, "report");
                ch.Receipt(new AgentChannel.AgentOrder { Poke = n, File = "poke-" + n + ".json", Lord = "lord_x", Do = "hold", Received = DateTime.Now }, "applied", "held", h + 30 * k + 4);
                ch.BriefingWritten(h + 30 * k + 2);
                ch.ReviewAnswerRead("poke-" + n + "-council-1.json", n);
                ch.Receipt(new AgentChannel.AgentOrder { Poke = n, File = "poke-" + n + "-council-1.json", Lord = "lord_x", Do = "hold", Received = DateTime.Now }, "applied", "held", h + 30 * k + 7);
            }
            Files.FlushAll();
            // the game is launched again: a new session of the same campaign takes the measure up
            Brain.Reset("smoketest-0290e-lags", double.NaN, new List<AgentConfig> { AgentConfig.FromSettings("orcs", dir, "live", "all") }, null);
            Channel again = AgentChannel.For("orcs");
            again.Lag(out double wu, out double wl);
            again.ReviewLag(out double ru, out double rl);
            string measured = Views.LagLine(wu, wl, ru, rl, reviewFirst: true, wakeMeasured: again.LagMeasured, reviewMeasured: again.ReviewLagMeasured);
            Check(!ReferenceEquals(ch, again) && Math.Abs(wu - 4) < 1e-6 && Math.Abs(ru - 5) < 1e-6 && again.LagMeasured && again.ReviewLagMeasured
                  && measured.Contains("Review answers: about 5 hours (5 for one in ten).") && !measured.Contains("not measured"),
                  "entry 21: after a launch the first review is told this campaign's measure, 5 hours, not the old 16: " + measured);
            Check(unmeasured.Contains("Review answers: not measured yet in this campaign; the earlier runs' figure: about 16 hours (30 for one in ten).")
                  && unmeasured.Contains("Wake answers: not measured yet in this campaign; the earlier runs' figure: about 7 hours"),
                  "entry 21: until it is measured, the default is said to be the earlier runs' figure: " + unmeasured);
        }

        /// <summary>Entries 55, 60 and 29: the agent channel's take-at-load rule, the tool check's unreadable request, and the counters.</summary>
        private static void Channel0290E(string root)
        {
            // 55: the restart's save was made 8 s after wake #21550; the game is loaded again, and the answer to #21550 (7 orders) is written after the reload
            string dir = Path.Combine(root, "fix0290e_load");
            Directory.CreateDirectory(Path.Combine(dir, "orders"));
            File.WriteAllText(Path.Combine(dir, "pokes.log"), "#21549 | Autumn 1, 1088, 10:00 | news\n#21550 | Autumn 1, 1088, 11:00 | news\n");
            CarryOn.SetSaveMark(new JObject { ["wall_utc"] = DateTime.UtcNow.AddMinutes(-4).ToString("o"), ["pokes"] = new JObject { ["orcs"] = 21550 }, ["answered"] = new JObject { ["orcs"] = 21549 } });
            Brain.Reset("smoketest-0290e-load", double.NaN, new List<AgentConfig> { AgentConfig.FromSettings("orcs", dir, "live", "all") }, null);
            Channel ch = AgentChannel.For("orcs");
            ch.CheckLeftovers();
            while (Background.ToMain.TryDequeue(out _)) { }
            long beforeLoad = Diag.CountOf("agent:before load"), taken = Diag.CountOf("agent:taken at load");
            string answer = "{\"poke\": 21550, \"orders\": [" + string.Join(", ", Enumerable.Range(0, 7).Select(i => "{\"lord\": \"lord_" + i + "\", \"do\": \"besiege\", \"at\": \"castle_" + i + "\"}")) + "]}";
            File.WriteAllText(Path.Combine(dir, "orders", "poke-21550.json"), answer);
            File.SetLastWriteTimeUtc(Path.Combine(dir, "orders", "poke-21550.json"), DateTime.UtcNow.AddSeconds(-2));
            ch.Scan();
            int queued = 0;
            while (Background.ToMain.TryDequeue(out _)) queued++;
            Files.FlushAll();
            string receipts = ReadIf(Path.Combine(dir, "receipts.log"));
            Check(queued == 7 && Diag.CountOf("agent:before load") == beforeLoad && Diag.CountOf("agent:taken at load") == taken + 1 && !receipts.Contains("from before the game was loaded again"),
                  "entry 55: the answer to the last wake before the save, written after the reload, is taken by its poke number: its 7 orders go to the game (" + queued + " queued)");
            // a wake made after the save (in the session that has gone) is still refused
            File.WriteAllText(Path.Combine(dir, "pokes.log"), "#21549 | x\n#21550 | x\n#21551 | x\n");
            Brain.Reset("smoketest-0290e-load", double.NaN, new List<AgentConfig> { AgentConfig.FromSettings("orcs", dir, "live", "all") }, null);
            ch = AgentChannel.For("orcs");
            ch.CheckLeftovers();
            File.WriteAllText(Path.Combine(dir, "orders", "poke-21551.json"), "{\"poke\": 21551, \"orders\": [{\"lord\": \"lord_1\", \"do\": \"hold\"}]}");
            File.SetLastWriteTimeUtc(Path.Combine(dir, "orders", "poke-21551.json"), DateTime.UtcNow.AddSeconds(-2));
            ch.Scan();
            int later = 0;
            while (Background.ToMain.TryDequeue(out _)) later++;
            Files.FlushAll();
            Check(later == 0 && ReadIf(Path.Combine(dir, "receipts.log")).Contains("it answers poke #21551, from before the game was loaded again"),
                  "entry 55: an answer to a wake made after the save, in a session that has gone, is still refused");
            CarryOn.SetSaveMark(null);

            // 60: a tool check's request still held by its writer is left for the next look, then answered
            string request = Path.Combine(dir, "orders", "toolcheck-request-162023446-9.json");
            File.WriteAllText(request, "{\"id\": \"t9\", \"name\": \"x\", \"lord\": \"lord_nobody\"}");
            string answerFile = Path.Combine(dir, "toolcheck-162023446-9.txt");
            using (new FileStream(request, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) ch.Scan();
            bool waited = File.Exists(request) && !File.Exists(answerFile);
            ch.Scan();
            string tried = ReadIf(answerFile);
            Check(waited && tried.Length > 0 && !tried.Contains("could not be read") && !File.Exists(request),
                  "entry 60: a tool check's request being written is left for the next look, and answered then, never \"The request could not be read.\": " + tried.Split('\n')[0]);

            // 29: a wake's answer, then its lords question and a review's answer to the same wake; a next order's receipt
            long dup = Diag.CountOf("agent:duplicate"), outdated = Diag.CountOf("agent:outdated"), lordsQ = Diag.CountOf("agent:follow-up:lords question"), reviews = Diag.CountOf("agent:follow-up:review");
            long orders = Diag.CountOf("agent:orders"), next = Diag.CountOf("agent:next orders");
            ch.OnPoke(21552, 2194900, new List<Trigger> { new Trigger { Hours = 2194900, Kind = "quiet_day", Text = "A full day." } }, "report");
            ch.OnPoke(21553, 2194901, new List<Trigger> { new Trigger { Hours = 2194901, Kind = "quiet_day", Text = "A full day." } }, "report");
            foreach (string f in new[] { "poke-21552.json", "poke-21552-lords-120000.json", "poke-21552-council-120100.json" })
            {
                File.WriteAllText(Path.Combine(dir, "orders", f), "{\"poke\": 21552, \"orders\": []}");
                File.SetLastWriteTimeUtc(Path.Combine(dir, "orders", f), DateTime.UtcNow.AddSeconds(-2));
                ch.Scan();
            }
            ch.Receipt(new AgentChannel.AgentOrder { Poke = 21552, File = "then", Lord = "lord_x", Do = "defend", Received = DateTime.Now }, "applied", "defends", 2194902);
            Check(Diag.CountOf("agent:duplicate") == dup && Diag.CountOf("agent:outdated") == outdated + 1 && Diag.CountOf("agent:follow-up:lords question") == lordsQ + 1
                  && Diag.CountOf("agent:follow-up:review") == reviews + 1 && Diag.CountOf("agent:orders") == orders + 1 && Diag.CountOf("agent:next orders") == next + 1,
                  "entry 29: the lords question and a review's answer are counted as follow-ups by kind, never as second answers or as answers to a poke replaced; a next order counts as an order");
            Check(!Watchdog.Playing("screen: GameLoading") && !Watchdog.Playing("loading") && Watchdog.Playing("campaign map") && Watchdog.Playing("campaign map, in a menu") && Watchdog.Playing("battle or scene"),
                  "entry 29: a freeze on a load screen is counted apart from freezes in play");
            string summary = Diag.Summary(false);
            Check(summary.Contains(" flagged lines (in ") && summary.Contains("of them next orders (then)") && summary.Contains("load screens of 20 s or more, not counted as freezes"),
                  "entry 29: the summary says flagged lines (in N reports), counts next orders among the orders, and leaves load screens out of the freezes");
        }

        /// <summary>Entry 26: the fog check's known list takes what the pages were built from, trails, parties forgotten lately, lords with no party and ids the agent named; flagged reports are counted apart.</summary>
        private static void Fog0290E(string root)
        {
            string dir = Path.Combine(root, "fix0290e_fog");
            Brain.Reset("smoketest-0290e-fog", double.NaN, new List<AgentConfig> { AgentConfig.FromSettings("orcs", dir, "live", "all") }, null);
            double h = 2192500;
            var bolg = new PartyRow { Id = "p_bolg26", Leader = "lord_bolg26", Name = "Bolg", Faction = "orcs", Kind = "lord", Men = 300, Strength = 400, Speed = 5, FoodDays = 20, X = 104, Y = 100, Doing = "Hold", Spottable = true };
            Snapshot s = ToolWorld(h, bolg);
            s.Unled.Add(new UnledRow { Hero = "lord_E3_4", Name = "Níli", Holding = "castle_orc", State = "freed" });
            Brain.Memory m = Brain.Get("orcs");
            // a deserters' band last seen 71 hours ago, dropped from the memory between the book's steps (here: destroyed); an army's trail
            m.LastSeen["deserters_36174"] = new ViewParty { Id = "deserters_36174", Name = "Deserters", Relation = "enemy", SeenHours = h - 71, Lord = null };
            Dictionary<string, ViewParty> copy = new Dictionary<string, ViewParty>(m.LastSeen);
            Brain.OnNotice(new Notice { Id = NoticeIds.Next(), Hours = h, Kind = "party_destroyed", Party = "deserters_36174", Text = "Deserters were destroyed." });
            m.Trails["p_army26"] = new ViewTrail { Id = "p_army26", Lord = "lord_army26", Name = "Thrurg" };
            // an id the agent wrote itself in a watch: a receipt quotes it back
            Channel ch = AgentChannel.For("orcs");
            Directory.CreateDirectory(Path.Combine(dir, "orders"));
            ch.CheckLeftovers();
            File.WriteAllText(Path.Combine(dir, "orders", "poke-5.json"), "{\"poke\": 5, \"orders\": [], \"watch\": [{\"name\": \"twin\", \"lord\": \"lord_bolg26\", \"names\": {\"nt\": \"lord_naltur\"}, \"when\": \"strength_of(nt) > 3000\"}]}");
            File.SetLastWriteTimeUtc(Path.Combine(dir, "orders", "poke-5.json"), DateTime.UtcNow.AddSeconds(-2));
            ch.Scan();
            BannerlordAgents.Tools.World w = Runner.WorldFor(s);
            View v = Views.Build(s, "orcs", s.WatchedSees, s.HostileToWatched, m);
            List<string> known = Brain.Known(s, "orcs", s.WatchedSees, m, w, null, copy, m.Trails).ToList();
            string book = "- SEEN EARLIER Deserters [deserters_36174] (Deserters): 6 men, strength 13; last seen 71 hours ago, fighting.\n- TRAIL Thrurg [lord_army26] [p_army26]\n"
                          + "- Níli [lord_E3_4], your lord: lately freed\n- watch twin: wakes you if strength_of(nt) > 3000 (nt = Naltûr [lord_naltur])\n";
            List<string> flagged = Audit.Fog(v, book, s.WatchedSees, s.InspectedByWatched, known);
            Check(!m.LastSeen.ContainsKey("deserters_36174") && flagged.Count == 0,
                  "entry 26: a party seen 71 hours ago and dropped from the memory while the book was built, a trail's ids, a lord of ours with no party and an id the agent wrote itself pass the fog check"
                  + (flagged.Count > 0 ? ": " + string.Join("; ", flagged) : ""));
            long lines = Diag.CountOf("fog:leaks"), reports = Diag.CountOf("fog:flagged reports"), alarms = Diag.AlarmCount("fog_leak");
            Audit.CheckReport(v, "- [lord_hidden1] and [lord_hidden2] and [lord_hidden3]", s.WatchedSees, s.InspectedByWatched, "smoke test's book", known);
            Check(Diag.CountOf("fog:leaks") == lines + 3 && Diag.CountOf("fog:flagged reports") == reports + 1 && Diag.AlarmCount("fog_leak") == alarms + 1,
                  "entry 26: a report with three flagged lines counts three lines in one flagged report, and raises one alarm");

            // 67: Níli, ransomed two hours before and with no party yet, has a page of his own
            Dictionary<string, string> pages = Facts.Lookups(w, m.LastSeen, m.Trails);
            string page = pages.TryGetValue("lord_E3_4", out string p) ? p : "";
            Check(page.StartsWith("Níli [lord_E3_4], your lord: lately freed from captivity, he leads no party yet; he is in Orc Castle [castle_orc]. He takes no order of yours until he leads a party.")
                  && pages["README"].Contains("- a lord of yours with no party of his own: where he is;"),
                  "entry 67: a lord of ours just freed, with no party yet, has a look-up page saying so, not \"not a lord of yours\": " + page.Trim());
        }

        /// <summary>Entry 25: a poke's look-up pages are built in steps of their own, between the round's other steps.</summary>
        private static void Steps0290E(string root)
        {
            string dir = Path.Combine(root, "fix0290e_steps");
            string keptDir = Settings.AgentDir, keptMode = Settings.Agent;
            Settings.AgentDir = dir;
            Settings.Agent = "live";
            Brain.Reset("smoketest-0290e-steps", double.NaN, "orcs", null);
            Agents.Of("orcs").Config.News = "theatre";
            PartyRow Lord(string id, float x, float y, int men) => new PartyRow { Id = "p_" + id, Leader = "lord_" + id, Name = "Lord " + id, Faction = "orcs", Kind = "lord", Men = men, Strength = men * 1.4f, Speed = 4.5f, FoodDays = 20, X = x, Y = y, Doing = "Hold", Spottable = true };
            Snapshot World(double hh)
            {
                var parties = new List<PartyRow>();
                for (int i = 0; i < 40; i++) parties.Add(Lord("s" + i, 100 + 7 * i, 120 + 3 * i, 200 + i));
                return ToolWorld(hh, parties.ToArray());
            }
            int Round(double hh)
            {
                Brain.Decide(World(hh));
                int n = 0;
                for (Action step = Brain.NextStep(); step != null; step = Brain.NextStep()) { step(); n++; }
                return n;
            }
            int withPoke = Round(82001);   // the first look: a poke, its book built page by page
            Files.FlushAll();
            JObject meta = JObject.Parse(ReadIf(Path.Combine(dir, "poke.json")));
            int number = (int)meta["number"];
            string book = ReadIf(Path.Combine(dir, "book", "poke-" + number + ".json"));
            int quiet = Round(82002);      // an hour with nothing to wake for: no poke
            Check(book.Contains("\"lord_s39\"") && withPoke >= quiet + 3 && meta["pid"] != null,
                  "entry 25: a poke's 40 lords' pages are built " + Facts.PagesAStep + " at a time, each batch a step of its own (" + withPoke + " steps against " + quiet + " in a round with no poke), and its book is whole");
            Agents.Of("orcs").Config.News = "full";
            Settings.AgentDir = keptDir;
            Settings.Agent = keptMode;
        }

        /// <summary>Entries 59, 28 and 62: the detailed log rolls over, the hourly copy's alarms, and the autopilot's status around a save.</summary>
        private static void Logs0290E(string root)
        {
            // 59: past its cap the trace goes on in a second file instead of keeping only alarms
            long keptCap = Diag.TraceCap;
            Diag.Drain();
            Diag.TraceCap = 4096;
            try
            {
                for (int i = 0; i < 200; i++) Diag.Event("smoke", "a line to fill the trace", new { i, pad = new string('x', 60) });
                Diag.Drain();
                Diag.Event("smoke", "after the roll-over");
                Diag.Drain();
            }
            finally { Diag.TraceCap = keptCap; }
            string second = ReadIf(Path.Combine(Diag.SessionDir, "trace-2.jsonl"));
            Check(second.Length > 0 && (second.Contains("after the roll-over") || ReadIf(Path.Combine(Diag.SessionDir, "trace-3.jsonl")).Contains("after the roll-over") || second.Contains("a line to fill")),
                  "entry 59: the detailed log goes on in trace-2.jsonl at its cap, ordinary lines included");

            // 28: a day of hourly copies at 34 to 37 ms (the frozen runs' cost) with one spike of 190 ms
            long slowBefore = Diag.AlarmCount("slow_call");
            Diag.HookStat hook = Diag.Hook("hourly copy (smoke test)", HourlyCopyRules.SpikeMs);
            int spikes = 0, oldAlarms = 0;
            HourlyCopyRules.Reset();
            for (int k = 0; k < 24; k++)
            {
                double ms = k == 13 ? 190 : 34 + (k % 4);
                if (ms > HourlyCopyRules.SpikeMs) spikes++;
                if (ms > 33) oldAlarms++;
                HourlyCopyRules.Note(ms);
            }
            bool day = HourlyCopyRules.Day(out double median, out double slowest, out int hours, out bool dear);
            for (int k = 0; k < 24; k++) HourlyCopyRules.Note(85);
            HourlyCopyRules.Day(out double median2, out _, out _, out bool dear2);
            Check(day && spikes == 1 && oldAlarms == 24 && Math.Abs(median - 36) < 1e-6 && slowest == 190 && hours == 24 && !dear && dear2 && hook.LimitTicks > 0,
                  "entry 28: a day at the copy's usual 34 to 37 ms raises no alarm (the 33 ms limit raised 24), its one spike over 150 ms does, and a day whose median is "
                  + median2 + " ms is one alarm (median " + median + ", slowest " + slowest + ")");

            // 62: the run's daily save: busy from its start to 20 s after it
            Check(AutopilotRules.SaveBusy(true, "TEST AUTO C2", false, -1) == "saving TEST AUTO C2" && AutopilotRules.SaveBusy(true, null, false, -1) == "saving"
                  && AutopilotRules.SaveBusy(false, null, true, 3) == "writing the save's orders file" && AutopilotRules.SaveBusy(false, null, false, 5) == "a save just ended: its memory settles"
                  && AutopilotRules.SaveBusy(false, null, false, 25) == null && AutopilotRules.SaveBusy(false, null, false, -1) == null,
                  "entry 62: the autopilot's status says busy during any save, the daily one too, and for 20 s after it, while the memory falls back from the save's peak");
        }
    }
}
