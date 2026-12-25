using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace BannerlordAgents.WarRoom
{
    internal static partial class SelfTest
    {
        /// <summary>
        /// War room checks for the Dec 7 fixes of docs/KNOWN-FAULTS.md (the war room's wakes, handovers, reviews, the agent's files and its questions), entries 17 to 24, 33 to 35, 48, 53,
        /// 54, 56, 61, 64 and 65's war room side, each with numbers like its entry's example, on a scratch channel, with no real call (a stand-in for Claude Code where the order of calls
        /// matters).
        /// </summary>
        private static void Fixes0290DTests(string root)
        {
            string data = Path.Combine(root, "fix0290d-data");
            string oldRootEnv = Environment.GetEnvironmentVariable("BANNERLORD_AGENTS_ROOT");
            string oldProjects = PastTalk.ProjectsRoot;
            TimeSpan oldBriefing = Room.BriefingWait, oldFresh = Room.FreshWait, oldStarted = Room.FreshStartedWait;
            int oldReviewWait = Room.ReviewWaitMs, oldPause = Room.RetryPauseMs;
            Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", data);
            Room.RootOverride = data;
            PastTalk.ProjectsRoot = Path.Combine(root, "fix0290d-projects");
            Room.BriefingWait = TimeSpan.FromMilliseconds(150);
            Room.FreshWait = TimeSpan.FromMilliseconds(200);
            Room.ReviewWaitMs = 50;
            Room.RetryPauseMs = 0;
            try
            {
                PureFixes0290D();
                ShelfFixes0290D(root);
                CallFixes0290D(root);
                FreshFixes0290D(root);
            }
            finally
            {
                Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", oldRootEnv);
                Room.RootOverride = null;
                PastTalk.ProjectsRoot = oldProjects;
                Room.BriefingWait = oldBriefing;
                Room.FreshWait = oldFresh;
                Room.FreshStartedWait = oldStarted;
                Room.ReviewWaitMs = oldReviewWait;
                Room.RetryPauseMs = oldPause;
                Room.GameRunningForTest = null;
                Claude.Fake = null;
            }
        }

        // ---------- the rules on their own ----------

        private static void PureFixes0290D()
        {
            // 18: "called to Oropherion's army, marching to join it" is marching to an army (day 80: Flói was put to the agent as led by the game's AI, and 34 orders were refused)
            Check(Shelf.MarchesToArmy("Flói [lord_E6_1]: 277 men, strength 512; called to Oropherion's army, marching to join it, 45.5 from it (about 16 hours).")
                  && Shelf.MarchesToArmy("Gorbag [lord_MM7_2]: 300 men, strength 450; 6.1 from Starkmoore; following Khamûl, the Easterling, 6.1 from it (about 3 hours).")
                  && !Shelf.MarchesToArmy("Chinua Hûz [lord_6_23_8]: 1,260 men, strength 2,631; going to Rochthir"),
                  "KNOWN-FAULTS 18: a lord \"called to Oropherion's army, marching to join it\" marches to an army, so he is no lord with no order");

            // 48: "taken prisoner" only for a captive, not for "sell his loot and prisoners" (day 20: "himrion: Himrion: taken prisoner (was raiding)")
            Check(Shelf.StateOf("sell Rivendell [town_R1]: to sell his loot and prisoners. Now going to Rivendell") != "taken prisoner"
                  && Shelf.StateOf("defend Dale with Táli (prisoner). Now holding") != "taken prisoner" && Shelf.StateOf("raiding Bree", captive: true) == "taken prisoner"
                  && Shelf.StateOf("raiding Bree") == "raiding",
                  "KNOWN-FAULTS 48: a lord's state is \"taken prisoner\" only when he is a captive himself, never for the word in his order (a sale of prisoners, a captured partner)");

            // 54: only the order's own lord, and the lords a gather calls into its army; gift and wages give no order (day 10: Nár's siege named 8 lords, who had no order for 49 hours)
            var siege = (JsonObject)JsonNode.Parse("{\"orders\":[{\"lord\":\"lord_nar\",\"do\":\"besiege\",\"at\":\"castle_C1\",\"lords\":[\"lord_1\",\"lord_2\",\"lord_3\",\"lord_4\",\"lord_5\",\"lord_6\",\"lord_7\",\"lord_8\"]},"
                + "{\"lord\":\"lord_g\",\"do\":\"gather\",\"at\":\"town_T1\",\"lords\":[\"lord_9\",\"lord_10\"]},{\"lord\":\"lord_e4\",\"do\":\"gift\",\"target\":\"lord_r1\",\"amount\":30000},"
                + "{\"lord\":\"lord_w\",\"do\":\"wages\",\"cap\":500},{\"lord\":\"lord_s\",\"do\":\"gift\",\"target\":\"lord_r2\",\"amount\":100,\"then\":{\"do\":\"defend\",\"at\":\"town_T1\",\"lords\":[\"lord_11\"]}}]}");
            HashSet<string> ordered = Room.OrderedIn(siege);
            Check(ordered.SetEquals(new[] { "lord_nar", "lord_g", "lord_9", "lord_10", "lord_s" }),
                  "KNOWN-FAULTS 54: an order's partners (a siege's 8 named lords, a guard's group) count as ordered no more, a gather's lords do, and a gift or a wage cap orders nobody (its next order orders its giver): " + string.Join(", ", ordered));
            string ask = Room.LordsQuestion(41, new List<Room.Unordered> { new Room.Unordered { Id = "lord_frar", Name = "Frar", Men = 271, Line = "271 men" } }, "after your answer to wake #41");
            Check(ask.Contains("give him an order of his own") && ask.Contains("only that lord's partners and get no order by it") && !ask.Contains("a group order may cover several"),
                  "KNOWN-FAULTS 54: the lords question no longer invites naming a lord in another's order as his order: " + ask.Replace("\n", " | "));

            // 23: the same notice once per siege (day 72: 16 copies of "A relief is coming to Caras Laerolin"); lines that differ only in the lord, once with the others named
            string relief = "- A relief is coming to Dale: 44 enemy lords and armies within 15 of it or heading for it, strength 20,658 together, against your side's 16,361 at the siege.";
            var why = Enumerable.Repeat(relief, 11).Concat(new[]
            {
                "- Grishnákh holds the storm of Felegoth (the storm guard): enemy strength 9,000 could reach the camp before a storm begun now would end.",
                "- Ugluk holds the storm of Felegoth (the storm guard): enemy strength 9,000 could reach the camp before a storm begun now would end.",
                "- Bolg holds the storm of Felegoth (the storm guard): enemy strength 9,000 could reach the camp before a storm begun now would end.",
                "- Your watch \"dale\": Dale is besieged."
            }).ToList();
            string wake = Room.FilesWake(22282, "WHY YOU ARE ASKED NOW\n" + string.Join("\n", why), new[] { "Grishnákh", "Ugluk", "Bolg", "Gárjan" });
            Check(Regex.Matches(wake, "A relief is coming to Dale").Count == 1 && wake.Contains("(11 of your orders said the same.)") && Regex.Matches(wake, "holds the storm of Felegoth").Count == 1
                  && wake.Contains("- Grishnákh holds the storm of Felegoth") && wake.Contains("(The same for 2 more lords of yours: Ugluk, Bolg.)") && wake.Contains("Your watch \"dale\": Dale is besieged.")
                  && wake.Split('\n').Count(l => l.StartsWith("- ", StringComparison.Ordinal)) == 3,
                  "KNOWN-FAULTS 23: a wake's 11 copies of one siege's relief warning are one line, and three lords' storm holds that differ only in the lord are one line naming the others: " + wake.Replace("\n", " | "));

            // 53: the handover counts growth past the opening: the doctrine agent's 108,600-token opening no longer hands over at 250,000
            var cfg = new Config();
            var doctrine = new Talk { FirstTokens = 108_600 };
            var facts = new Talk { FirstTokens = 75_000 };
            var older = new Talk();
            Check(cfg.CompactGrowthTokens == 175_000 && Room.HandoverTokens(doctrine, cfg, 250_000) < cfg.CompactAtTokens && Room.HandoverTokens(doctrine, cfg, 283_600) >= cfg.CompactAtTokens
                  && Room.HandoverTokens(facts, cfg, 250_000) == 250_000 && Room.HandoverTokens(older, cfg, 250_000) == 250_000
                  && Room.HandoverTokens(doctrine, new Config { CompactGrowthTokens = 0 }, 250_000) == 250_000,
                  "KNOWN-FAULTS 53: a conversation is handed over at 175,000 tokens of growth past its opening (the facts-only agent's 75,000-token opening at 250,000 as before, the doctrine agent's 108,600 at 283,600, not 250,000); with its opening's size unknown, or compact_growth_tokens 0, its whole size counts");

            // 20: which failed calls are asked again, and what the next message says
            var died = new CallResult { Error = "no answer: ==========", Died = true };
            var stalled = new CallResult { Error = "stalled: nothing came for 45 s", Stalled = true };
            var slow = new CallResult { Error = "the call took over 420 s and was stopped" };
            Check(Room.RetryWanted(died, 1) && Room.RetryWanted(died, 2) && !Room.RetryWanted(died, 3) && Room.RetryWanted(stalled, 1) && !Room.RetryWanted(stalled, 2) && !Room.RetryWanted(slow, 1)
                  && Room.RetryWanted(new CallResult { Reported = true, Error = "Claude Code reported an error: overloaded" }, 1),
                  "KNOWN-FAULTS 20: a call that died, or ended in Claude Code's own error, is asked again twice at most; a stall once, as before; one stopped for its time never");
            Check(Claude.First("======\n\n======\nTypeError: cannot read properties of undefined\nat x") == "TypeError: cannot read properties of undefined" && Claude.First("=====") == "=====" && Claude.First("") == "",
                  "KNOWN-FAULTS 20: a failed call's error is named by its first line that says something, not by Claude Code's frame of '=' lines");
            string note = Room.NoAnswerNote("your strategy review: the hour you set for it has come", "no answer: ==========\nmore");
            Check(note.StartsWith("Your last message (your strategy review: the hour you set for it has come) got no answer: the call failed before you replied (no answer: ==========)") && note.EndsWith("so nothing of it was carried out."),
                  "KNOWN-FAULTS 20: the next message is told the review got no answer: " + note);

            // 64: the instructions name the questions as the call offers them (Claude Code answers a bare "open" or "look_up" with "No such tool available": 8 times in each later run)
            string agentDir = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "agent");
            string filesTemplate = Path.Combine(agentDir, "warroom-files.template.md");
            if (File.Exists(filesTemplate))
            {
                string lookUps = Room.NewsSections(File.ReadAllText(filesTemplate).Replace("\r", "")).FirstOrDefault(s => s.Key == "## Look-ups").Value ?? "";
                string server = new RouteTool(Path.GetTempPath(), Path.GetTempPath(), "c", "orcs", 1, "wake").Server;
                Check(lookUps.Contains("mcp__" + server + "__open") && lookUps.Contains("mcp__" + server + "__look_up") && lookUps.Contains("No such tool available"),
                      "KNOWN-FAULTS 64: a files agent's Look-ups name its questions as its call offers them (mcp__" + server + "__open), and what a short name alone gets");
            }

            // 24: the chronicler's next days are due a week after the day it last wrote
            double through = 99 * 24 + 24 - 1e-3;
            Check(Room.ChronicleDueAt(through, 7) == 107 * 24 && Room.ChronicleDueAt(through, 1) == 101 * 24 && double.IsNaN(Room.ChronicleDueAt(double.NaN, 7)) && new Config().ChronicleEveryDays == 7,
                  "KNOWN-FAULTS 24: the chronicler writes its day pages 7 in-game days at a time by default (written through day 100, the next are due at the start of day 108; every day: day 102)");
        }

        // ---------- the files: entries 18, 33, 48 ----------

        private static void ShelfFixes0290D(string root)
        {
            string channel = Path.Combine(root, "fix0290d-shelf");
            try { Directory.Delete(channel, true); } catch (DirectoryNotFoundException) { }
            Directory.CreateDirectory(Path.Combine(channel, "tools"));
            File.WriteAllText(Path.Combine(channel, "tools", "camp_strike.json"), "{\"name\": \"camp_strike\"}");
            JsonObject Book(string himrionOrder) => (JsonObject)JsonNode.Parse(@"{
              ""poke"": 9, ""hours"": 2300, ""date"": ""Autumn 7, 1087, 04:00"", ""realm"": ""orcs"", ""realm_name"": ""Misty Mountain Orcs"",
              ""lists"": {
                ""lords"": [
                  {""t"": ""- Flói [lord_E6_1]: 277 men, strength 512; called to Oropherion's army, marching to join it, 45.5 from it (about 16 hours)."", ""ids"": [""lord_E6_1""]},
                  {""t"": ""- Himrion [lord_him]: 300 men, strength 600; going to Rivendell."", ""ids"": [""lord_him""]},
                  {""t"": ""- Frar [lord_frar]: 271 men, strength 556; 7.9 from Angloss."", ""ids"": [""lord_frar""]}
                ],
                ""orders"": [{""t"": ""- Himrion [lord_him]: " + himrionOrder + @""", ""ids"": [""lord_him""]}],
                ""captives"": [], ""realm"": [], ""enemies"": [], ""holdings"": [], ""purse"": [], ""allies"": [], ""diplomacy"": [], ""votes"": []
              },
              ""pages"": {}
            }");
            var view = (JsonObject)JsonNode.Parse("{\"load_id\":\"load1\",\"hours\":2300,\"own\":[],\"holdings\":[]}");
            var shelf = new Shelf(channel);
            ShelfInput In(JsonObject b) => new ShelfInput
            {
                Book = b, View = view, Poke = 9, Campaign = "c", LoadId = "load1", RealmName = "Misty Mountain Orcs", Date = (string)b["date"], Hours = (double)b["hours"],
                ToolsText = "ORDERS YOU CAN GIVE\n\nTools:\n- **camp_strike** (at: a castle): strikes a siege camp.\n\nMoney:\n- **gift** (target: a lord of yours; amount): gives gold.\n", Receipts = new List<string>()
            };
            shelf.Build(In(Book("raid Bree [village_B1]. Now raiding")));
            shelf.Build(In(Book("sell Rivendell [town_R1]: to sell his loot and prisoners. Now going to Rivendell")));
            string dir = Path.Combine(channel, Shelf.DirName);
            string noOrder = File.ReadAllText(Path.Combine(dir, "lords", "no-order.md"));
            List<Room.Unordered> listed = Room.NoOrderLords(channel);
            Check(listed.Count == 1 && listed[0].Id == "lord_frar" && noOrder.Contains("Not listed here: 1 lord marching to join an army of yours") && shelf.InArmies == 1,
                  "KNOWN-FAULTS 18: a lord called to an army and marching to join it is counted in the realm's armies, not on the no-order page (" + shelf.InArmies + "): " + noOrder.Replace("\n", " | "));
            string changes = string.Concat(Directory.GetFiles(dir, "*.md", SearchOption.AllDirectories).Where(f => Path.GetFileName(f) == "shelf.md" || Path.GetFileName(f) == "changes.md" || f.Contains("himrion")).Select(File.ReadAllText));
            Check(!changes.Contains("taken prisoner"), "KNOWN-FAULTS 48: Himrion's sale of \"his loot and prisoners\" flags no \"taken prisoner\" anywhere in the files");
            string camp = shelf.Pages.TryGetValue("orders/camp_strike", out string cp) ? cp : "", gift = shelf.Pages.TryGetValue("orders/gift", out string gp) ? gp : "";
            Check(camp.Contains(Path.Combine(channel, "tools", "camp_strike.json")) && !camp.Contains("read tools/camp_strike.json in your channel") && gift.Length > 0 && !gift.Contains("whole definition"),
                  "KNOWN-FAULTS 33: an order's page gives its definition's whole path (not \"tools/<name>.json in your channel\", read under the files folder), and an order with no file (gift) has no such line: "
                  + camp.Replace("\n", " | "));
        }

        // ---------- the wakes, handovers and reviews: entries 17, 19, 20, 34, 35, 56, 61, and 24's opening ----------

        private static void CallFixes0290D(string root)
        {
            string agent = Path.Combine(root, "fix0290d-calls"), channel = Path.Combine(agent, "warroom");
            try { Directory.Delete(agent, true); } catch (DirectoryNotFoundException) { }
            Directory.CreateDirectory(Path.Combine(channel, "book"));
            File.WriteAllText(Path.Combine(agent, "warroom-system.md"), "# War council\n\n## How you are asked\n\nWakes.\n\n## Rules\n\nOnly your lords.\n");
            string projects = Path.Combine(PastTalk.ProjectsRoot, "p");
            Directory.CreateDirectory(projects);
            void Transcript(string session) { if (!string.IsNullOrEmpty(session)) File.WriteAllText(Path.Combine(projects, session + ".jsonl"), "{\"type\":\"user\",\"message\":{\"role\":\"user\",\"content\":\"x\"},\"uuid\":\"u1\"}\n"); }
            string bookLords = "{\"t\": \"- Lek [lord_lek]: 300 men, strength 400; at Dale.\", \"ids\": [\"lord_lek\"]}, {\"t\": \"- Frar [lord_frar]: 271 men, strength 556; 7.9 from Angloss.\", \"ids\": [\"lord_frar\"]}";
            void Poke(int n, double hours, string date, string whyLines)
            {
                File.WriteAllText(Path.Combine(channel, "poke.json"), "{\"number\":" + n + ",\"hours\":" + hours + ",\"date\":\"" + date + "\",\"campaign\":\"c9\",\"realm\":\"orcs\",\"load_id\":\"L1\",\"loaded_at\":990}");
                File.WriteAllText(Path.Combine(channel, "poke.txt"), "POKE #" + n + ", " + date + "\nAnswer.\n\nWHY YOU ARE ASKED NOW\n" + whyLines + "\n");
                File.AppendAllText(Path.Combine(channel, "pokes.log"), "#" + n + " | " + date + " | " + whyLines.Split('\n')[0] + "\n");
                File.WriteAllText(Path.Combine(channel, "book", "poke-" + n + ".json"), "{\"poke\":" + n + ",\"hours\":" + hours + ",\"date\":\"" + date + "\",\"realm\":\"orcs\",\"lists\":{\"lords\":[" + bookLords + "]},\"pages\":{}}");
            }
            File.WriteAllText(Path.Combine(channel, "council.txt"), "COUNCIL BRIEFING FOR ORCS, Summer 1, 1087, 17:00\n");
            File.WriteAllText(Path.Combine(channel, "report.txt"), "SITUATION\n");
            string Busy()
            {
                string f = Directory.Exists(Room.BusyDir) ? Directory.GetFiles(Room.BusyDir, "*.json").FirstOrDefault() : null;
                return f != null && File.Exists(f) ? File.ReadAllText(f) : "";
            }
            Room NewRoom(bool everyLord, out Talk talk, long tokens, long first, string session)
            {
                var c = new Config { AgentDir = agent, Channel = "warroom", MemoryMode = "continuous", Context = "files", EveryLordOrdered = everyLord };
                var room = new Room(c, Path.Combine(root, "fix0290d-logs"));
                Memory mem = Memory.Open(c, "c9", _ => { });
                mem.LoadId = "L1";
                mem.SessionId = session;
                mem.SessionStarted = session != null;
                mem.Save();
                talk = Talk.Load(mem.Dir);
                talk.Reset("test");
                talk.SessionId = session;
                talk.Started = session != null;
                talk.Tokens = tokens;
                talk.FirstTokens = first;
                talk.Context = "files";
                talk.LastReviewHours = 1000;
                talk.NextReviewHours = 1100;
                talk.Messages = 5;
                talk.LastUuid = "u-last";
                talk.LastUuidAt = 5;
                talk.Save();
                Transcript(session);
                room.UseForTest(mem, talk);
                return room;
            }

            // ---- 19, 34, 24, 61: past the hard ceiling, a wake comes during the handover: the new conversation answers it first, briefly, then sits its opening review ----
            File.Delete(Path.Combine(channel, "pokes.log"));
            Poke(7, 1001, "Summer 1, 1087, 17:00", "- A relief is coming to Caras Laerolin: 36 enemy lords.");
            Room room = NewRoom(false, out Talk talk, 340_000, 100_000, "s-old");
            Memory m0 = Memory.Open(new Config { AgentDir = agent, Channel = "warroom", MemoryMode = "continuous", Context = "files" }, "c9", _ => { });
            m0.SetChroniclePages(new Dictionary<string, string> { ["the-war-so-far"] = "The war began.", ["turning-points"] = "- day 1" }, 990, "Spring 1, 1087", 990, m0.Generation);
            m0.Save();
            room.UseForTest(m0, talk);
            var prompts = new List<string>();
            var busyAt = new List<string>();
            Claude.Fake = (p, s) =>
            {
                prompts.Add(p);
                busyAt.Add(Busy());
                Transcript(s);
                if (p.Contains("WRITE YOUR HANDOVER NOW"))
                {
                    // the wake that comes in during the handover (the game runs 4 to 5 in-game hours meanwhile)
                    Poke(8, 1005, "Summer 1, 1087, 21:00", "- Lasgalor is besieged by Lorgath.");
                    return new CallResult { Ok = true, Raw = "{\"type\":\"assistant\"}", LastContext = 345_000, Text = "{\"pages\": [], \"handover\": \"HANDOVER, Orcs, Summer 1 (" + new string('w', 200) + ")\"}" };
                }
                int n = p.Contains("WAKE #8") || p.Contains("\"poke\": 8") ? 8 : 7;
                long size = p.Contains("STRATEGY REVIEW") ? 80_000 : p.Contains("A NEW CONVERSATION") ? 60_000 : 340_000;
                return new CallResult { Ok = true, Raw = "{\"type\":\"assistant\"}", LastContext = size, LastUuid = "u" + prompts.Count, Text = "{\"poke\": " + n + ", \"orders\": []}" };
            };
            room.LastAnsweredForTest = 6;
            room.Wake(7, "Summer 1, 1087, 17:00", File.ReadAllText(Path.Combine(channel, "poke.txt")));
            int afterWake7 = prompts.Count;
            room.Wake(8, "Summer 1, 1087, 21:00", File.ReadAllText(Path.Combine(channel, "poke.txt")));
            Check(afterWake7 == 2 && prompts.Count == 4 && prompts[0].Contains("WAKE #7") && prompts[1].Contains("WRITE YOUR HANDOVER NOW") && prompts[2].StartsWith("A NEW CONVERSATION BEGINS")
                  && prompts[2].Contains("WAKE #8") && prompts[2].Contains("answer that wake first, briefly") && !prompts[2].Contains("REVIEW DIGEST")
                  && prompts[3].Contains("STRATEGY REVIEW") && prompts[3].Contains(Room.OpeningReviewWhy) && prompts[3].Contains("REVIEW DIGEST"),
                  "KNOWN-FAULTS 19 and 56: a wake that comes during a handover opens the new conversation, answered first and briefly, and the full opening review follows it at once (the review no longer makes it wait): "
                  + afterWake7 + " then " + prompts.Count + " calls: " + string.Join(" || ", prompts.Select(p => p.Replace("\n", " | ").Substring(0, Math.Min(400, p.Replace("\n", " | ").Length)))));
            Check(prompts[2].Contains("Read first your last handover (notes/handover)") && !prompts[2].Contains("handover below") && prompts[2].Contains("chronicle/the-war-so-far and chronicle/turning-points"),
                  "KNOWN-FAULTS 34 and 24: a new conversation is pointed to notes/handover, where its handover is, and to the chronicler's war so far: " + prompts[2].Split('\n')[0]);
            Check(room.TalkNow.FirstTokens == 80_000 && room.TalkNow.Reviews == 1 && room.TalkNow.Wakes == 1 && busyAt[1].Contains("\"handover\"") && busyAt[1].Contains("\"kinds\""),
                  "KNOWN-FAULTS 53: the new conversation's size after its opening review (80,000) is what its growth counts from; the handover's call held under the busy mark: " + busyAt[1]);

            // ---- 61: a quiet-moment handover and the opening review under one busy mark (until now each call alone was marked) ----
            File.Delete(Path.Combine(channel, "pokes.log"));
            Poke(9, 1010, "Summer 2, 1087, 02:00", "- Your watch \"dale\": quiet.");
            room = NewRoom(false, out talk, 340_000, 100_000, "s-quiet");
            room.LastAnsweredForTest = 9;
            prompts.Clear();
            busyAt.Clear();
            Claude.Fake = (p, s) =>
            {
                prompts.Add(p);
                busyAt.Add(Busy());
                Transcript(s);
                if (p.Contains("WRITE YOUR HANDOVER NOW"))
                    return new CallResult { Ok = true, Raw = "{\"type\":\"assistant\"}", LastContext = 345_000, Text = "{\"pages\": [], \"handover\": \"HANDOVER, Orcs, Summer 2 (" + new string('w', 200) + ")\"}" };
                return new CallResult { Ok = true, Raw = "{\"type\":\"assistant\"}", LastContext = 70_000, LastUuid = "u-q", Text = "{\"poke\": 9, \"orders\": []}" };
            };
            Room.GameRunningForTest = true;
            room.HandoverIfDueForTest();
            Room.GameRunningForTest = null;
            int review = prompts.FindIndex(p => p.Contains("STRATEGY REVIEW"));
            Check(prompts.Count == 2 && prompts[0].Contains("WRITE YOUR HANDOVER NOW") && review == 1 && busyAt[1].Contains("\"handover\"") && busyAt[1].Contains("\"review\""),
                  "KNOWN-FAULTS 61: a quiet-moment handover and the new conversation's opening review sit under one busy mark, so the autopilot never finds the war room idle between them: " + (review >= 0 ? busyAt[review] : "no review"));

            // ---- 20: a review whose call dies is asked again at once, from just after the last message (a fork), its error output kept ----
            room = NewRoom(false, out talk, 150_000, 100_000, "s-rev");
            File.Delete(Path.Combine(channel, "pokes.log"));
            Poke(10, 1020, "Summer 2, 1087, 12:00", "- quiet");
            room.LastAnsweredForTest = 10;
            prompts.Clear();
            int calls = 0;
            Claude.Fake = (p, s) =>
            {
                prompts.Add(p);
                calls++;
                Transcript(s);
                if (calls == 1) return new CallResult { Error = "no answer: ======================================", Died = true, ErrorOutput = "======================================\nTypeError: cannot read properties of undefined", Seconds = 3 };
                return new CallResult { Ok = true, Raw = "{\"type\":\"assistant\"}", LastContext = 160_000, LastUuid = "u-after", Text = "{\"poke\": 10, \"orders\": [], \"review_in\": 12}" };
            };
            bool sat = room.Review("the hour you set for it has come");
            string revFolder = Directory.GetDirectories(Path.Combine(root, "fix0290d-logs", "calls"), "*", SearchOption.AllDirectories).Where(d => d.Contains("-review-10")).OrderBy(d => d).LastOrDefault();
            string error = revFolder != null && File.Exists(Path.Combine(revFolder, "error.txt")) ? File.ReadAllText(Path.Combine(revFolder, "error.txt")) : "";
            Check(sat && calls == 2 && prompts[0] == prompts[1] && error.Contains("TypeError: cannot read properties of undefined") && room.TalkNow.SessionId != "s-rev" && room.TalkNow.ForkFrom == null
                  && room.TalkNow.LastUuid == "u-after",
                  "KNOWN-FAULTS 20: a review whose call died is asked again at once, from just after the conversation's last message (a new session forked there, so the failed message and a made-up reply never stay), and its whole error output is kept in its folder: "
                  + error.Replace("\n", " | "));

            // ---- 20: every try fails: the next message says the review got no answer, and its digest's lords are still put to the agent after that wake's answer ----
            room = NewRoom(true, out talk, 150_000, 100_000, "s-rev2");
            File.Delete(Path.Combine(channel, "pokes.log"));
            Poke(11, 1030, "Summer 2, 1087, 22:00", "- quiet");
            room.LastAnsweredForTest = 11;
            prompts.Clear();
            Claude.Fake = (p, s) => { prompts.Add(p); return new CallResult { Error = "no answer: =====", Died = true, ErrorOutput = "=====\nboom" }; };
            bool sat2 = room.Review("the hour you set for it has come");
            int failedTries = prompts.Count;
            Poke(12, 1032, "Summer 3, 1087, 00:00", "- Lasgalor is besieged by Lorgath.");
            prompts.Clear();
            Claude.Fake = (p, s) => { prompts.Add(p); Transcript(s); return new CallResult { Ok = true, Raw = "{\"type\":\"assistant\"}", LastContext = 151_000, LastUuid = "u-w", Text = "{\"poke\": 12, \"orders\": []}" }; };
            room.Wake(12, "Summer 3, 1087, 00:00", File.ReadAllText(Path.Combine(channel, "poke.txt")));
            Check(!sat2 && failedTries == 3 && prompts.Count == 2 && prompts[0].StartsWith("Your last message (your strategy review: the hour you set for it has come) got no answer: the call failed")
                  && prompts[0].Contains("The review sits again.") && prompts[1].Contains("LORDS WITH NO ORDER OF YOURS") && prompts[1].Contains("Frar [lord_frar]"),
                  "KNOWN-FAULTS 20: a review that got no answer after three tries is told in the next message, and the lords its digest listed are still put to the agent after that wake: "
                  + string.Join(" || ", prompts.Select(p => p.Split('\n')[0])));

            // ---- 17: a wake that names lords left with no order puts them to the agent itself: the lords question after its answer does not ask about them again ----
            room = NewRoom(true, out talk, 150_000, 100_000, "s-free");
            File.Delete(Path.Combine(channel, "pokes.log"));
            Poke(13, 1040, "Summer 3, 1087, 08:00", "- Lords left with no order (the game's own AI leads each until you order him or leave him to it): Lek [lord_lek], 300 men (his order ended).");
            room.LastAnsweredForTest = 12;
            prompts.Clear();
            Claude.Fake = (p, s) => { prompts.Add(p); Transcript(s); return new CallResult { Ok = true, Raw = "{\"type\":\"assistant\"}", LastContext = 151_000, LastUuid = "u-f", Text = "{\"poke\": 13, \"orders\": []}" }; };
            room.Wake(13, "Summer 3, 1087, 08:00", File.ReadAllText(Path.Combine(channel, "poke.txt")));
            string lordsAsked = prompts.FirstOrDefault(p => p.Contains("LORDS WITH NO ORDER OF YOURS")) ?? "";
            Check(prompts.Count == 2 && prompts[0].Contains("Lords left with no order") && lordsAsked.Contains("Frar [lord_frar]") && !lordsAsked.Contains("lord_lek"),
                  "KNOWN-FAULTS 17: the lords a wake names as left with no order count as asked about by it; the question after its answer asks only about the others: " + lordsAsked.Replace("\n", " | "));

            // ---- 35: a watch's old end is forgotten once its name is used again ----
            room.NoteWatchEnds("Your watch \"keep_road\" ended: its time ran out (Summer 12, 1089, 03:00).", "Summer 12, 1089, 03:00");
            room.TakeRefusals();
            room.CheckWatchNames((JsonObject)JsonNode.Parse("{\"watch\": [{\"name\": \"keep_road\", \"wake_if\": [{\"if\": \"besieged(keep)\"}], \"names\": {\"keep\": \"castle_two\"}}]}"));
            File.AppendAllText(Path.Combine(channel, "receipts.log"), "12:00:00  poke #14, poke-14.json watch 1 (keep_road): REFUSED. you have no watch of that name.\n");
            string refusal = string.Join(" ", room.TakeRefusals());
            Check(refusal.Contains("keep_road") && !refusal.Contains("it ended Summer 12") && refusal.Contains("it had ended or was never kept"),
                  "KNOWN-FAULTS 35: once a watch's name is used again, a later refusal no longer gives the old watch's end date: " + refusal);
            Claude.Fake = null;
        }

        // ---------- 22: a fresh book the game has started is waited for ----------

        private static void FreshFixes0290D(string root)
        {
            string agent = Path.Combine(root, "fix0290d-fresh"), channel = Path.Combine(agent, "warroom"), book = Path.Combine(channel, "book"), orders = Path.Combine(channel, "orders");
            try { Directory.Delete(agent, true); } catch (DirectoryNotFoundException) { }
            Directory.CreateDirectory(book);
            Directory.CreateDirectory(orders);
            File.WriteAllText(Path.Combine(channel, "poke.json"), "{\"number\":3,\"hours\":1001,\"date\":\"Summer 1, 1087, 17:00\",\"campaign\":\"c9\",\"realm\":\"orcs\",\"load_id\":\"L1\"}");
            File.WriteAllText(Path.Combine(book, "now.json"), "{\"poke\":-1,\"hours\":900,\"date\":\"Spring 20, 1087, 12:00\"}");
            var c = new Config { AgentDir = agent, Channel = "warroom", MemoryMode = "continuous", Context = "files" };
            var room = new Room(c, Path.Combine(root, "fix0290d-fresh-logs"));
            TimeSpan oldFresh = Room.FreshWait, oldStarted = Room.FreshStartedWait;
            Room.FreshWait = Room.FreshStartedWait = TimeSpan.FromMilliseconds(SlowMs);
            Room.GameRunningForTest = true;
            // the game's side: it takes the request and says it has started its book; then the question's first wait is over, at once however slow the computer is, and the book is
            // stamped only some looks later
            var game = Task.Run(() =>
            {
                for (var sw = System.Diagnostics.Stopwatch.StartNew(); sw.ElapsedMilliseconds < SlowMs;)
                {
                    string req = Directory.GetFiles(orders, Room.BookRequest + "-*.json").FirstOrDefault();
                    if (req == null) { Thread.Sleep(10); continue; }
                    string id = Path.GetFileNameWithoutExtension(req);
                    File.Delete(req);
                    PutWhole(Path.Combine(book, "started.txt"), id + "\n1001\n");
                    Room.FreshWait = TimeSpan.FromMilliseconds(1);
                    Thread.Sleep(400);
                    PutWhole(Path.Combine(book, "now.txt"), id + "\n1001\nSummer 1, 1087, 17:00\n\n");
                    return id;
                }
                return null;
            });
            var waited = System.Diagnostics.Stopwatch.StartNew();
            string got = room.FreshNow();
            waited.Stop();
            string asked = game.Result;
            Check(got != null && asked != null && waited.Elapsed > Room.FreshWait && !File.Exists(Path.Combine(orders, asked + ".withdrawn")) && Room.BookStarted(book, asked),
                  "KNOWN-FAULTS 22: a question waits on past its 8 s for a fresh book the game says it has started (book\\started.txt), instead of withdrawing it (" + (got == null ? "withdrawn after " : "there after ") + waited.ElapsedMilliseconds + " ms)");
            Room.FreshWait = oldFresh;
            Room.FreshStartedWait = oldStarted;
            Room.GameRunningForTest = null;
        }
    }
}
