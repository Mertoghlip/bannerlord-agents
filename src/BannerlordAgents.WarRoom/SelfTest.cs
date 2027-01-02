using BannerlordAgents.Common;
using System.Text.Json.Nodes;

namespace BannerlordAgents.WarRoom
{
    /// <summary>
    /// "WarRoom selftest": the realm's memory checked in a scratch folder, without calling Claude (docs/MEMORY.md). The old
    /// journal becoming a campaign's notes, the notes an answer changes, a reload cutting the memory back, which chronicle
    /// lines a message carries, both memories' messages and instructions, when the story is due, and the replay's view of
    /// which recorded fights the bridge now keeps quiet. Prints ALL CHECKS PASSED, or what failed.
    /// </summary>
    internal static partial class SelfTest
    {
        private static int _failures;

        public static int Run()
        {
            string root = Path.Combine(Path.GetTempPath(), "warroom-selftest");
            try { Disk.Try(() => Directory.Delete(root, true)); } catch (DirectoryNotFoundException) { }
            string channel = Path.Combine(root, "warroom");
            Directory.CreateDirectory(channel);
            File.WriteAllText(Path.Combine(root, "warroom-system.md"),
                "# War council\n\n## How you are asked\n\nPokes.\n\n## Your memory\n\nThe story so far and your notes.\n\n## Look-ups\n\nRead lookups/<id>.txt and chronicle.txt.\n\n## Rules\n\nOrder only your own lords.\n");
            File.WriteAllText(Path.Combine(root, "journal.md"),
                "# Journal\n\n## Standing plan\nHold Western Moria.\n\n## Lords and their tasks\n- Shelza: inside Western Moria.\n\n## Lessons\n- Never fight Aragorn alone.\n");
            var c = new Config { AgentDir = root, Channel = "warroom", StoryEvery = 12, MaxLessons = 3 };
            var said = new List<string>();

            // the old journal becomes the first campaign's notes: the plan and the lessons, not the lords' tasks
            Memory m = Memory.Open(c, "camp1", said.Add);
            Check(m.Notes.Contains("## Plan\nHold Western Moria.") && m.Notes.Contains("- Never fight Aragorn alone.") && !m.Notes.Contains("Shelza"),
                  "the old journal's plan and lessons become the notes; the lords' tasks do not (the orders in force say them)");
            Check(!File.Exists(c.Journal) && Directory.GetFiles(root, "journal-before-memory-*.md").Length == 1, "the old journal is kept under a new name, so it is never read twice");
            Check(Memory.Open(c, "camp2", said.Add).Notes.Contains("(not set yet)"), "another campaign starts with empty notes");

            // an answer changes the notes: the plan replaced, an enemy noted by name, lessons added
            var answer = (JsonObject)JsonNode.Parse("{\"plan\": \"Relieve Western Moria.\", \"enemies\": {\"Aragorn\": \"Strikes from the west with 5,000.\"}, \"lessons\": [\"Mass before striking.\"]}");
            string changed = m.Apply(answer);
            Check(changed == "plan, 1 enemy, 1 lesson" && m.Notes.Contains("- Aragorn: Strikes from the west with 5,000.") && m.Notes.Contains("Relieve Western Moria."),
                  "an answer's plan, enemies and lessons go into the notes (" + changed + ")");
            m.Apply((JsonObject)JsonNode.Parse("{\"enemies\": {\"aragorn\": \"Retreated west.\", \"Galenor\": \"Picks off lone lords.\"}}"));
            Check(m.Notes.Contains("- Aragorn: Retreated west.") && m.Notes.Contains("- Galenor: Picks off lone lords.") && !m.Notes.Contains("5,000"),
                  "a note on an enemy replaces the old one on that name");
            m.Apply((JsonObject)JsonNode.Parse("{\"enemies\": {\"Galenor\": \"\"}, \"lessons\": [\"Mass before striking.\"]}"));
            Check(!m.Notes.Contains("Galenor") && m.Lessons().Count == 2, "an empty note removes an enemy, and a lesson already kept is not added twice");
            Check(m.Apply((JsonObject)JsonNode.Parse("{\"orders\": []}")) == "", "an answer without plan, enemies or lessons leaves the notes as they are");

            // a reload of an earlier save cuts the memory back to the last snapshot from no later than its date
            m.LastHours = 100;
            m.Save();
            m.Snapshot(100, "Summer 5", 10, "answer");
            string notesAt100 = m.Notes;
            m.Apply((JsonObject)JsonNode.Parse("{\"plan\": \"Besiege Hollin Gate.\"}"));
            m.View(out _, out _, out _, out _, out int gen);
            Check(m.SetStory("The war began.", 150, "Summer 7", gen), "a story is kept when nothing was cut meanwhile");
            m.LastHours = 200;
            m.Snapshot(200, "Summer 9", 20, "answer");
            string back = m.CutBack(120);
            Check(m.Notes == notesAt100 && m.Story == "" && back == "Summer 5" && m.LastHours == 120, "an earlier save cuts the notes and the story back to that date (" + back + ")");
            Check(!m.SetStory("A story from lines now cut.", 150, "Summer 7", gen), "a story begun before the cut is thrown away");
            Check(File.ReadAllLines(Path.Combine(m.Dir, "snapshots.jsonl")).Length == 2, "the snapshots after the cut are dropped (the seed and the one at 100 remain)");
            m.CutBack(10);
            Check(m.Notes.Contains("Hold Western Moria."), "cut back before any answer, the notes are the seed again");
            // since 0.9.1 each copy is labelled with the game session that wrote it and none is dropped: any save, earlier, later or
            // on another branch of play, gets its own memory back from the history the bridge found for it
            Memory hm = Memory.Open(c, "camp-branches", said.Add, double.NaN);
            hm.LoadId = "A";
            hm.Apply((JsonObject)JsonNode.Parse("{\"plan\": \"Plan of A at 110.\"}"));
            hm.Snapshot(110, "A 110", 1, "answer");
            hm.Apply((JsonObject)JsonNode.Parse("{\"plan\": \"Plan of A at 130.\"}"));
            hm.Snapshot(130, "A 130", 2, "answer");
            hm.LoadId = "B";
            hm.Apply((JsonObject)JsonNode.Parse("{\"plan\": \"Plan of B at 105.\"}"));
            hm.Snapshot(105, "B 105", 3, "answer");
            var KV = new Func<string, double, KeyValuePair<string, double>>((l, u) => new KeyValuePair<string, double>(l, u));
            string toA = hm.Restore(new List<KeyValuePair<string, double>> { KV(null, 100), KV("A", 120) }, 120);
            Check(hm.Notes.Contains("Plan of A at 110.") && !hm.Notes.Contains("at 130") && !hm.Notes.Contains("of B") && toA == "A 110",
                  "a save made in session A at 120 gets A's memory as it was then, not B's, though B came later (" + toA + ")");
            hm.Restore(new List<KeyValuePair<string, double>> { KV(null, 100), KV("B", 140) }, 140);
            Check(hm.Notes.Contains("Plan of B at 105.") && !hm.Notes.Contains("of A"), "a save of session B gets B's");
            hm.Restore(new List<KeyValuePair<string, double>> { KV(null, 100) }, 100);
            Check(!hm.Notes.Contains("Plan of"), "the save both began from gets the memory from before either");
            Check(File.ReadAllLines(Path.Combine(hm.Dir, "snapshots.jsonl")).Length >= 4, "and no copy is dropped on the way");
            Check(Memory.InHistory(new List<KeyValuePair<string, double>> { KV(null, 100) }, null, 90) && !Memory.InHistory(new List<KeyValuePair<string, double>> { KV(null, 100) }, "A", 90),
                  "a copy from before the labels counts only for the history from before them");

            // the old journal belonged to another run of the game: a save from before the memory began starts afresh
            File.WriteAllText(c.Journal, "# Journal\n\n## Standing plan\nRelieve Western Moria, besieged since Summer 17.\n\n## Lessons\n- A lesson from Summer 17.\n");
            Memory late = Memory.Open(c, "camp4", said.Add, 500);
            Check(late.Notes.Contains("besieged since Summer 17"), "the old journal becomes the notes at the first poke");
            late.CutBack(400);
            Check(late.Notes.Contains("(not set yet)") && !late.Notes.Contains("Summer 17"), "a save from before that poke starts without them");

            // the chronicle lines a message carries: after the story, and not the ones in the report's RECENT HISTORY
            var lines = new List<string>();
            for (int h = 1; h <= 100; h++)
                lines.Add(new JsonObject { ["hours"] = 1000 + h * 2, ["date"] = "Day " + h, ["kind"] = "battle", ["text"] = "Line " + h }.ToJsonString());
            File.WriteAllLines(Path.Combine(channel, "chronicle.jsonl"), lines);
            var room = new Room(c, Path.Combine(root, "logs"));
            room.EnsureMemory(new PokeMeta { Number = 5, Hours = 1200, Campaign = "camp3", LoadId = "load1", LoadedAt = 1000 });
            var meta = new PokeMeta { Number = 5, Hours = 1200, Date = "Day 100", Campaign = "camp3" };
            List<ChronicleLine> gap = room.Gap(1100, meta);
            // after the story (hours 1100): lines 51..100; the last 25 within 48 hours (lines 76..100) are in the report
            Check(gap.Count == 25 && gap[0].Text == "Line 51" && gap[gap.Count - 1].Text == "Line 75", "the message carries the lines after the story that the report's recent history does not (" + gap.Count + ")");
            Check(room.Gap(double.NaN, meta).Count == 75, "with no story yet, every line older than the recent history");

            string msg = room.Message("POKE #5, Day 100\nWHY YOU ARE ASKED NOW\n- test", meta, false, true, out int gapLines, out _);
            Check(msg.StartsWith("THE STORY SO FAR") && msg.Contains("YOUR NOTES") && msg.Contains("YOUR CHRONICLE SINCE THE STORY") && msg.Contains("- Day 1 · Line 1")
                  && msg.IndexOf("POKE #5", StringComparison.Ordinal) > msg.IndexOf("YOUR NOTES", StringComparison.Ordinal),
                  "a written-memory message: the story so far, the notes, the chronicle not in the story, then the poke");
            Check(room.DueStory(1200)?.Count == 100, "a story is due once enough new lines have come");
            var tidy = new List<string> { new JsonObject { ["hours"] = 1199, ["date"] = "Day 100", ["kind"] = "war", ["text"] = "One line" }.ToJsonString() };
            File.WriteAllLines(Path.Combine(channel, "chronicle.jsonl"), tidy);
            Check(room.DueStory(1200) == null && room.DueStory(1240) != null, "a single new line waits, until it is a day and a half old");

            // the one-long-conversation memory: notes in its first message only; its own memory section in the instructions
            var cc = new Config { AgentDir = root, Channel = "warroom", MemoryMode = "conversation" };
            var conv = new Room(cc, Path.Combine(root, "logs"));
            conv.EnsureMemory(meta);
            string first = conv.Message("POKE #5", meta, true, true, out _, out _), next = conv.Message("POKE #6", meta, true, false, out _, out _);
            Check(first.Contains("YOUR NOTES") && !first.Contains("THE STORY SO FAR") && !next.Contains("YOUR NOTES") && next.Contains("POKE #6"),
                  "a conversation's first message brings the notes; the later ones only the poke");
            string sysConv = File.ReadAllText(conv.SystemFile()), sysWritten = File.ReadAllText(room.SystemFile());
            Check(sysConv.Contains("Your memory is this conversation") && !sysConv.Contains("The story so far and your notes.") && sysWritten.Contains("The story so far and your notes."),
                  "each memory's instructions say how that memory works");
            var noRead = new Config { AgentDir = root, Channel = "warroom", Lookups = false };
            string sysNoRead = File.ReadAllText(new Room(noRead, Path.Combine(root, "logs")).SystemFile());
            Check(!sysNoRead.Contains("chronicle.txt") && sysNoRead.Contains("You have no tools in this call") && sysNoRead.Contains("## Rules"),
                  "without reading, the look-ups and the chronicle file are not promised");

            // an answer's notes come through the answer's checks
            string problem = Room.Extract("{\"poke\": 5, \"orders\": [], \"enemies\": {\"Aragorn\": \"x\"}}", 5, out JsonObject ans);
            Check(problem == null && ans?["enemies"] is JsonObject, "an answer with only notes and no orders is read");
            // war room 0.22.4 (Nov 28): an answer one } short inside a tool says how many brackets are missing and where the reader stops
            string shortOne = "{\"poke\": 5,\n \"tools\": [{\"name\": \"rally\", \"states\": {\"a\": {\"do\": \"hold\", \"when\": [{\"if\": \"x\", \"go\": \"b\", \"poke\": \"{at} is over.\"}]}, \"b\": {\"end\": \"free\"}}],\n \"orders\": []}";
            string whyShort = Room.Extract(shortOne, 5, out JsonObject shortAns);
            Check(shortAns == null && whyShort != null && whyShort.Contains("{ opens 6 times and } closes 5 (1 } missing)") && whyShort.Contains("<<HERE>>") && whyShort.Contains("line 2")
                  && !whyShort.Contains("there is no JSON object"),
                  "0.22.4: an answer one } short says how many are missing and where the reader stops, not \"there is no JSON object in it\": " + whyShort);

            // the council of war: when it sits, what its message holds, and the fast answers' orders winning over its older view
            var cw = new Config { AgentDir = root, Channel = "warroom", CouncilGapHours = 6, CouncilEveryHours = 24 };
            var council = new Room(cw, Path.Combine(root, "logs"));
            Check(council.CouncilDue(1000) == "no council has sat yet in this run of the war room", "a council sits once in each run of the war room, even with no event");
            council.CouncilSat(1000, null);
            Check(council.CouncilDue(1003) == null && council.NextCouncilHours == 1024, "after a council, none sits until its time (" + council.NextCouncilHours + ")");
            council.AfterAnswer("POKE #7\nWHY YOU ARE ASKED NOW\n- Western Moria is besieged by Aragorn (Kingdom of Arnor and Gondor), 5,532 men.\n\nREPORT", new JsonObject { ["orders"] = new JsonArray() });
            Check(council.CouncilDue(1003) == null && council.CouncilDue(1006)?.StartsWith("Western Moria is besieged by Aragorn", StringComparison.Ordinal) == true,
                  "a big event calls a council, but not within council_gap_hours of the last one");
            council.AfterAnswer("POKE #8\nWHY YOU ARE ASKED NOW\n- First look since the campaign was loaded.\n\nREPORT", new JsonObject { ["orders"] = new JsonArray() });
            Check(council.CouncilDue(1001) == "First look since the campaign was loaded.", "the first look calls a council at once, gap or not");
            council.CouncilSat(1001, 10);
            Check(council.CouncilDue(1010) == null && council.CouncilDue(1011) == "10 hours have passed since the last council", "a council may set when the next one sits (council_in)");
            council.CouncilSitting(true);
            council.AfterAnswer("POKE #9\nWHY YOU ARE ASKED NOW\n- test\n\nREPORT", (JsonObject)JsonNode.Parse("{\"orders\": [{\"lord\": \"lord_A\", \"do\": \"defend\"}, {\"lord\": \"lord_B\", \"do\": \"gather\", \"lords\": [\"lord_C\"]}]}"));
            Check(council.OrderedMeanwhile.SetEquals(new[] { "lord_A", "lord_B", "lord_C" }) && council.CouncilDue(2000) == null, "while a council sits, the lords a fast answer orders are noted, and no second council sits");
            council.CouncilSitting(false);
            // 0.12.4: an order given the moment before a council sits counts too (its briefing may not have it yet): Aragorn's sale at Mount Gundabad
            council.AfterAnswer("POKE #10\nWHY YOU ARE ASKED NOW\n- test\n\nREPORT", (JsonObject)JsonNode.Parse("{\"orders\": [{\"lord\": \"named_companion_aragorn\", \"do\": \"sell\", \"at\": \"town_G1\"}]}"));
            council.CouncilSitting(true);
            Check(council.OrderedMeanwhile.Contains("named_companion_aragorn"), "an order given the minute before a council sits stands against the council's older view (Aragorn sent back from Mount Gundabad)");
            council.CouncilSitting(false);
            var councilOrders = (JsonArray)JsonNode.Parse("[{\"lord\": \"lord_A\", \"do\": \"join\", \"target\": \"lord_X\"}, {\"lord\": \"lord_X\", \"do\": \"gather\", \"at\": \"town_1\", \"lords\": [\"lord_C\", \"lord_D\"]}, {\"lord\": \"lord_E\", \"do\": \"gather\", \"at\": \"town_2\", \"lords\": [\"lord_C\"]}]");
            JsonArray keptOrders = Room.DropOrdered(councilOrders, new HashSet<string>(new[] { "lord_A", "lord_C" }, StringComparer.OrdinalIgnoreCase), out List<string> droppedOrders);
            Check(keptOrders.Count == 1 && (string)keptOrders[0]["lord"] == "lord_X" && ((JsonArray)keptOrders[0]["lords"]).Count == 1 && droppedOrders.Count == 4,
                  "the council's orders for lords ordered meanwhile do not go out, and those lords leave its gathers (" + string.Join("; ", droppedOrders) + ")");
            string ct = Room.CouncilText("First look since the campaign was loaded.", new PokeMeta { Number = 8, Date = "Summer 9, 1087, 12:00" }, 8, "COUNCIL BRIEFING FOR X\n\nYOUR PURSE", "SITUATION AT Summer 9\nREPORT FOR X");
            Check(ct.StartsWith("COUNCIL OF WAR, Summer 9, 1087, 12:00") && ct.Contains("\"poke\": 8") && ct.IndexOf("YOUR PURSE", StringComparison.Ordinal) < ct.IndexOf("REPORT FOR X", StringComparison.Ordinal),
                  "the council's message: why it sits, then the whole-realm briefing, then the situation");
            council.EnsureMemory(meta);
            Check(council.Message("POKE #10", meta, false, true, out _, out _, "YOUR COUNCIL OF WAR gave 3 orders; 1 did not go out.").Contains("YOUR COUNCIL OF WAR gave 3 orders"),
                  "what became of the council's orders goes into the next fast message");
            cw.Save();
            Config cl = Config.Load(root);
            Check(cl.Council && cl.CouncilGapHours == 6 && cl.CouncilAfter.Contains("is besieged by") && File.ReadAllText(cw.FilePath).Contains("council_thinking_cap = 12000"),
                  "the council's settings are written and read back");

            RouteToolTests(root, c);
            LieutenantTests(root);
            BriefingTests(c, Path.Combine(root, "logs"));
            RecordTests(root);
            NewsTests(root);
            PagesOnRequestTests(root);
            ToolCheckTests(root);
            ContinuousTests(root);
            LieutenantContinuousTests(root);
            LieutenantOverlapTests(root);
            RefusedFileTests(root);
            InstructionsTests(root);
            RollbackTests(root);
            PastTests(root);
            KeptTests(root);
            LieutenantLoadTests(root);
            LieutenantGoldTests(root);
            LieutenantGrainTests(root);
            MyGrainTests(root);
            LieutenantWakeTests(root);
            LieutenantCampaignTests(root);
            BattleReportTests(root);
            LieutenantNewsTests(root);
            WakeShortChecks(root);
            FrontRoomChecks(root);
            ReviewFateTests(root);
            FilesTests(root);
            Fixes022Tests(root);
            Fixes0290ETests(root);
            Fixes0290CTests(root);
            Fixes0290DTests(root);
            Directory.CreateDirectory(Path.Combine(root, "maps-agent"));
            MapsTests(root);
            BrokenAnswersTests(root);
            StormHeldTests(root);
            BattleWordTests(root);
            GoesOnUnit.Run(root);
            OddsToTheEndUnit.Run(root);
            OrderNewsTests(root);
            FrontUnitTests(root);

            // the replay's view of what the bridge now keeps quiet
            Check(Program.Quiet(T("battle", "Battle: Bolg (Misty Mountain Orcs) against Looters (Looters); Bolg won.")), "replay: a fight with bandits is kept quiet");
            Check(Program.Quiet(T("battle", "Battle: Galenor (Kingdom of Arnor and Gondor) against Villagers of Celebloth (Misty Mountain Orcs); Galenor won.")), "replay: a fight with villagers is kept quiet");
            Check(!Program.Quiet(T("battle", "Battle: Galenor (Kingdom of Arnor and Gondor) against Grakmaw's Party (Misty Mountain Orcs); Galenor won.")), "replay: a battle between lords is history");
            Check(!Program.Quiet(T("enemy_in_view", "Enemy army in view: Aragorn (Kingdom of Arnor and Gondor), 5,532 men")) && Program.Quiet(T("enemy_in_view", "Enemy lord in view: Haldir")),
                  "replay: an enemy army sighted is history, a lord passing by is not");
            Check(Program.When(2192097.4) == "Summer 9, 1087, 09:00", "replay: the game's date from in-game hours (" + Program.When(2192097.4) + ")");

            Console.WriteLine(_failures == 0 ? "\nALL CHECKS PASSED" : "\n" + _failures + " CHECK(S) FAILED");
            return _failures == 0 ? 0 : 1;
        }

        /// <summary>
        /// Version 0.7, the "ask the way" tool on the made-up map (a river with one bridge): the protocol, a lord's way over the
        /// bridge with how marching works told once, an enemy from where it was seen with its trail's pace and who gets there
        /// first, a party the realm never saw refused, every question logged, and its section of the instructions only when offered.
        /// </summary>
        private static void RouteToolTests(string root, Config c)
        {
            string data = Path.Combine(root, "agents-data");
            Routes.WalkMap m = Routes.Samples.SmallMap();
            string mapDir = Path.Combine(data, "map", "test");
            Directory.CreateDirectory(mapDir);
            File.WriteAllBytes(Path.Combine(mapDir, "ground.bin"), m.Ground);
            Routes.JsonText.Write(Path.Combine(mapDir, "places.json"), m.Places);
            Routes.JsonText.Write(Path.Combine(mapDir, "meta.json"), m.Meta);
            m.Dir = mapDir;
            Routes.JsonText.Write(Routes.Atlas.PathIn(mapDir), Routes.Atlas.Build(m));
            string live = Path.Combine(data, "live");
            Directory.CreateDirectory(Path.Combine(live, "camp5"));
            File.WriteAllText(Path.Combine(live, "current.json"), "{\"calendar\":{\"hours_in_day\":24,\"days_in_season\":21,\"seasons_in_year\":4,\"season_names\":[\"Spring\",\"Summer\",\"Autumn\",\"Winter\"]}}");
            File.WriteAllText(Path.Combine(live, "camp5", "view_orcs.json"),
                "{\"hours\":1000,\"map\":\"test\",\"own\":[{\"id\":\"p_bolg\",\"lord\":\"lord_bolg\",\"name\":\"Bolg\",\"x\":20,\"y\":29,\"men\":300,\"strength\":400,\"morale\":60,\"tactics\":50,\"pace\":4,\"doing\":\"holding position\"}],"
                + "\"seen\":[{\"id\":\"p_ar\",\"lord\":\"lord_ar\",\"name\":\"Aragorn\",\"in_person\":true,\"relation\":\"enemy\",\"faction_name\":\"Arnor\",\"men\":900,\"army_men\":5000,\"strength\":12000,\"x\":80,\"y\":29,\"doing\":\"going to Edoras\",\"toward\":\"castle_e\",\"seen_hours\":1000},"
                + "{\"id\":\"p_sc\",\"lord\":\"lord_sc\",\"name\":\"Hirgon\",\"relation\":\"enemy\",\"faction_name\":\"Arnor\",\"men\":30,\"strength\":40,\"x\":30,\"y\":29,\"doing\":\"holding position\",\"seen_hours\":1000}],"
                + "\"takings\":{\"battles\":4,\"fallen\":400,\"loot\":8000,\"prisoners\":160,\"ransom\":3200,\"loot_per_fallen\":20,\"prisoners_per_fallen\":0.4,\"ransom_per_prisoner\":20},\"takings_enough\":3,"
                + "\"last_seen\":[{\"id\":\"p_oh\",\"lord\":\"lord_oh\",\"name\":\"Ohtar\",\"relation\":\"enemy\",\"faction_name\":\"Arnor\",\"men\":500,\"strength\":700,\"x\":60,\"y\":29,\"doing\":\"going to Edoras\",\"toward\":\"castle_e\",\"seen_hours\":970,\"march\":{\"base\":1.0}}],\"trails\":[{\"id\":\"p_ar\",\"points\":[{\"hours\":990,\"x\":90,\"y\":29},{\"hours\":1000,\"x\":80,\"y\":29}]}],\"holdings\":[],"
                + "\"frontier\":[{\"id\":\"castle_e\",\"name\":\"Edoras\",\"kind\":\"castle\",\"garrison\":100,\"militia\":50,\"defence\":260,\"wall_level\":1}],"
                + "\"enemy_holdings\":{\"Arnor\":[\"town_b\",\"castle_d\"]}}");
            string logs = Path.Combine(root, "logs");
            var tool = new RouteTool(data, logs, "camp5", "orcs", 12, "answer");
            Check(tool.Ready(out string why), "the tool is offered once the map and the realm's view are there (" + (why ?? "ready") + ")");
            JsonNode init = tool.Handle((JsonObject)JsonNode.Parse("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"initialize\",\"params\":{\"protocolVersion\":\"2025-06-18\"}}"));
            JsonNode list = tool.Handle((JsonObject)JsonNode.Parse("{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"tools/list\"}"));
            Check(init?["result"]?["capabilities"]?["tools"] != null && (string)list?["result"]?["tools"]?[0]?["name"] == "ask_the_way"
                  && tool.Handle((JsonObject)JsonNode.Parse("{\"jsonrpc\":\"2.0\",\"method\":\"notifications/initialized\"}")) == null,
                  "the tool answers Claude Code's handshake and lists itself; a notification gets no answer");
            string Call(string args) => (string)tool.Handle((JsonObject)JsonNode.Parse("{\"jsonrpc\":\"2.0\",\"id\":3,\"method\":\"tools/call\",\"params\":{\"name\":\"ask_the_way\",\"arguments\":" + args + "}}"))?["result"]?["content"]?[0]?["text"];
            string a1 = Call("{\"from\":\"lord_bolg\",\"to\":\"town_b\"}");
            Check(a1 != null && a1.StartsWith("THE WAY FROM Bolg [lord_bolg] TO Bree [town_b]") && a1.Contains("bridge") && a1.Contains("no other way") && a1.Contains(", so about ") && a1.Contains("Spots on the way") && System.Text.RegularExpressions.Regex.IsMatch(a1, @"the bridge [^[]*[pd+_d+]")
                  && a1.Contains("HOW MARCHING WORKS"), "a lord's way over the bridge, its time at its own pace, the bridge the only way, and how marching works: " + a1?.Replace("\n", " | "));
            string a2 = Call("{\"from\":\"p_ar\",\"to\":\"Edoras\",\"also_from\":[\"p_bolg\"]}");
            Check(a2 != null && a2.Contains("pace its trail shows") && a2.Contains("WHO GETS THERE FIRST") && !a2.Contains("HOW MARCHING WORKS"),
                  "an enemy from where it was seen, at the pace its trail shows, against one of the realm's lords; the rules told once a call: " + a2?.Replace("\n", " | "));
            // 0.21.0, the march clock: an enemy seen 30 hours ago at speed 1 is reckoned from where it was seen at no slower than speed 2.8, and the answer says so
            string a4 = Call("{\"from\":\"p_oh\",\"to\":\"Edoras\",\"also_from\":[\"p_bolg\"]}");
            Check(a4 != null && a4.Contains("it could be there already") && a4.Contains("last seen 30 hours ago at speed 1.0, counted at no slower than 2.8") && a4.Contains("the soonest it could be there"),
                  "an enemy seen 30 hours ago is reckoned by the march clock, at no slower than speed 2.8 from where it was seen, and the answer says what it rests on: " + a4?.Replace("\n", " | "));
            string a3 = Call("{\"from\":\"p_hidden\",\"to\":\"town_b\"}");
            Check(a3 != null && a3.Contains("knows no lord, army or holding called \"p_hidden\""), "a party the realm never saw is refused: " + a3);
            string[] logged = File.Exists(Path.Combine(logs, "routes.jsonl")) ? File.ReadAllLines(Path.Combine(logs, "routes.jsonl")) : new string[0];
            Check(logged.Length == 4 && logged[0].Contains("\"poke\":12") && logged[0].Contains("\"from_id\":\"p_bolg\"") && logged[3].Contains("\"error\""), "every question is logged with its poke (" + logged.Length + ")");
            // 0.13.22 (Nov 1: Zulgora's army ran for Westoft, 8 hours ahead by the race, and was caught on the way about 16 hours later):
            // can the other side cut the way? Hirgon stands on Bolg's road east, Aragorn's slow army at its end; nobody can reach the pass road south first
            string c1 = Call("{\"from\":\"lord_bolg\",\"to\":\"town_b\",\"also_from\":[\"lord_sc\",\"lord_ar\"]}");
            string c2 = Call("{\"from\":\"lord_bolg\",\"to\":\"castle_c\",\"also_from\":[\"lord_sc\"]}");
            System.Text.RegularExpressions.Match hirgon = System.Text.RegularExpressions.Regex.Match(c1 ?? "", @"Hirgon \[lord_sc\] could be on the way about (\d+) along");
            System.Text.RegularExpressions.Match aragorn = System.Text.RegularExpressions.Regex.Match(c1 ?? "", @"Aragorn \[lord_ar\] could be on the way about (\d+) along");
            Check(c1 != null && c1.Contains("CAN THEY CUT THE WAY?") && hirgon.Success && int.Parse(hirgon.Groups[1].Value) <= 12 && aragorn.Success && int.Parse(aragorn.Groups[1].Value) >= 35
                  && c1.Contains("could not keep to this way without meeting it")
                  && c2 != null && c2.Contains("Hirgon [lord_sc] could reach no point of the way before Bolg passes there"),
                  "the way says where an enemy could get onto it first (Hirgon on the road early, Aragorn's army near its end) and when none can: "
                  + c1?.Replace("\n", " | ") + " || " + c2?.Replace("\n", " | "));
            // 0.7.4: the battle odds and the roads in, served beside the way
            string Ask(string name, string args) => (string)tool.Handle((JsonObject)JsonNode.Parse("{\"jsonrpc\":\"2.0\",\"id\":4,\"method\":\"tools/call\",\"params\":{\"name\":\"" + name + "\",\"arguments\":" + args + "}}"))?["result"]?["content"]?[0]?["text"];
            Check((list?["result"]?["tools"] as JsonArray)?.Count == 7 && (string)list?["result"]?["tools"]?[1]?["name"] == "battle_odds" && (string)list?["result"]?["tools"]?[2]?["name"] == "roads_in"
                  && (string)list?["result"]?["tools"]?[3]?["name"] == "can_catch" && (string)list?["result"]?["tools"]?[4]?["name"] == "engagement" && (string)list?["result"]?["tools"]?[5]?["name"] == "muster"
                  && (string)list?["result"]?["tools"]?[6]?["name"] == "check_tool",
                  "the server lists the battle odds, the roads in, the chase, the engagement, (0.20.7) the muster and (0.13) checking a tool beside the way");
            // 0.12.3: the engagement: when Bolg gets to Hirgon, the fight, and Aragorn's army (50 off at the pace its trail shows) too late to join it
            string e1 = Ask("engagement", "{\"ours\":[\"lord_bolg\"],\"target\":\"lord_sc\"}");
            Check(e1 != null && e1.StartsWith("ENGAGEMENT: Bolg [lord_bolg] against Hirgon [lord_sc]") && System.Text.RegularExpressions.Regex.IsMatch(e1, @"Bolg in about \d+ hours")
                  && e1.Contains("1A: you win") && e1.Contains("Arriving after it ends, so not in these numbers: Aragorn [lord_ar] (5,000 men") && e1.Contains("Every way is the same battle: nobody else gets there before it ends")
                  && e1.Contains("give that order join_hours"),
                  "the engagement: when Bolg reaches Hirgon, the fight by the game's rules, Aragorn's army too far to join, and the join_hours for the orders: " + e1?.Replace("\n", " | "));
            string e2 = Ask("engagement", "{\"ours\":[\"lord_bolg\"],\"target\":\"lord_ar\"}");
            Check(e2 != null && e2.Contains("It is marching somewhere") && e2.Contains("1A: they win"), "against an army on the march: it says the fight may come later, and Bolg loses: " + e2?.Replace("\n", " | "));
            string e3 = Ask("engagement", "{\"ours\":[\"lord_bolg\"],\"target\":\"lord_nobody\"}");
            Check(e3 != null && e3.StartsWith("Name an enemy lord or army in view in target"), "an enemy the realm never saw is refused: " + e3);
            // 0.9.3: the chase question before a hunt (Bolg at his own pace against Aragorn's army at the pace its trail shows)
            string k1 = Ask("can_catch", "{\"hunter\":\"lord_bolg\",\"quarry\":\"lord_ar\"}");
            Check(k1 != null && k1.StartsWith("CAN Bolg [lord_bolg] CATCH Aragorn [lord_ar]?") && k1.Contains("Bolg is the faster") && k1.Contains("caught in about") && k1.Contains("It is marching to Edoras [castle_e]"),
                  "the chase: each side's pace, the way between them, how long to run it down, and who gets first to where it is marching: " + k1?.Replace("\n", " | "));
            string k2 = Ask("can_catch", "{\"hunter\":\"lord_ar\",\"quarry\":\"lord_bolg\"}");
            Check(k2 != null && k2.StartsWith("Name one of your own lords or armies in hunter"), "the chase is asked only for the realm's own hunters: " + k2);
            string o1 = Ask("battle_odds", "{\"ours\":[\"lord_bolg\"],\"theirs\":[\"lord_ar\"]}");
            Check(o1 != null && o1.StartsWith("BATTLE ODDS: Bolg [lord_bolg] against Aragorn [lord_ar], in the open") && o1.Contains("they win") && o1.Contains("two rounds an hour"),
                  "a field battle by the game's rules: Bolg's 300 against Aragorn's army of 5,000 loses: " + o1?.Replace("\n", " | "));
            // 0.9.4: a win's takings, by the realm's own won battles on record (in its view file)
            string o3 = Ask("battle_odds", "{\"ours\":[\"lord_bolg\"],\"theirs\":[\"lord_sc\"]}");
            Check(o3 != null && o3.Contains("you win") && o3.Contains("What a win would bring in, by your realm's 4 won battles on record: about 30 of theirs fall, leaving about 600 in loot and 12 prisoners worth about 240 in ransom"),
                  "a field battle won says what the win would bring in, by the realm's own battles: " + o3?.Replace("\n", " | "));
            // war room 0.23.1 (Nov 30): a fight in the open runs every way it could go: Ohtar (500 men, near Hirgon, not marching there) could join, so nobody else joining is
            // the best way and everyone who could reach it the worst
            // Dec 7 (KNOWN-FAULTS 12): Ohtar, last seen 30 hours ago, is timed from where he was seen as if he set off now, in a line of his own: 36 hours, so after the fight
            // (the march clock from his sighting had him "near it, in about 6 hours", joining in 4A and turning it: "they win in about 11 hours, you retreat")
            Check(o3 != null && o3.Contains("Out of sight now, so each is timed from where your realm last saw him") && o3.Contains("Ohtar [lord_oh] (500 men, last seen 30 hours ago; could be here within 36 hours of setting off from there)")
                  && !o3.Contains("Ohtar [lord_oh] (500 men, near it") && o3.Contains("1A: you win") && o3.Contains("Every way is the same battle") && o3.Contains("Arriving after it ends, so not in these numbers: Aragorn"),
                  "a fight in the open runs every way it could go; a lord out of sight 30 hours is timed from where he was seen, in a line of his own, and comes after it ends: " + o3?.Replace("\n", " | "));
            // 0.17.3: a battle of the human player's is fought on the spot, and he is worth more than the rules' odds give (0.19.3: about a quarter more)
            Check(o1 != null && o1.Contains("The human player fights this one in person") && o1.Contains("lookups/the_human_player.txt") && o3 != null && !o3.Contains("human player"),
                  "the battle odds say when the human player fights in a battle, and only then: " + o1?.Replace("\n", " | "));
            // 0.11.6: the run's end says what each side has left of what it brought, the loser too
            Check(o3 != null && System.Text.RegularExpressions.Regex.IsMatch(o3, @"you win in about [^;]*, with about [\d,]+ of your [\d,]+ still standing; (they (break|retreat) with about [\d,]+ of their [\d,]+|all [\d,]+ of their men are down)")
                  && o1 != null && System.Text.RegularExpressions.Regex.IsMatch(o1, @"they win in about [^;]*, with about [\d,]+ of their [\d,]+ still standing; (you (break|retreat) with about [\d,]+ of your [\d,]+|all [\d,]+ of your men are down)"),
                  "the run ahead says what the winner and the loser each have left of what they brought: " + o3?.Replace("\n", " | "));
            string o2 = Ask("battle_odds", "{\"ours\":[\"lord_bolg\"],\"at\":\"castle_e\"}");
            Check(o2 != null && o2.StartsWith("BATTLE ODDS: Bolg [lord_bolg] storming Edoras [castle_e]") && System.Text.RegularExpressions.Regex.IsMatch(o2, @"preparations, about \d+ hours for 300 men")
                  && o2.Contains("grow only with the defenders' number") && o2.Contains("Run ahead, every way it could go") && o2.Contains("Best for you: 4A") && o2.Contains("Worst for you: 5A")
                  // Dec 7 (KNOWN-FAULTS 12): Ohtar, out of sight, now comes 26 hours from where he was seen, after it ends (it was 5,643 of 5,680 with him, and 4A the worst
                  // way with him in it; without him 4A, Hirgon alone joining, is the best)
                  && o2.Contains("5A: they win in about 20 hours, you break: 62 of your 300 left, 5,143 of their 5,180 (theirs together about 20 hours in)")
                  && o2.Contains("Ohtar [lord_oh] (500 men, seen marching to it, last seen 30 hours ago; could be here within 26 hours of setting off from there)"),
                  "a storm by the game's rules, with the camp's preparation time first: " + o2?.Replace("\n", " | "));
            // war room 0.20.4: a relief that joins a storm turns it into a battle outside the walls (the game's MapEvent.AddInvolvedParty), for everyone
            var wallsOnly = GameBattle.Run("siege", false, 3f, new BattleSide { Men = 2000, Power = 2f, Advantage = 0.9f, Morale = 70 }, new BattleSide { Men = 300, Power = 2f, Morale = 50, Walls = true });
            var withRelief = GameBattle.Run("siege", false, 3f, new BattleSide { Men = 2000, Power = 2f, Advantage = 0.9f, Morale = 70 }, new BattleSide { Men = 300, Power = 2f, Morale = 50, Walls = true },
                new[] { new BattleJoiner { Attackers = false, Men = 600, At = 5, Power = 2f } });
            var reinforced = GameBattle.Run("siege", false, 3f, new BattleSide { Men = 2000, Power = 2f, Advantage = 0.9f, Morale = 70 }, new BattleSide { Men = 300, Power = 2f, Morale = 50, Walls = true },
                new[] { new BattleJoiner { Attackers = true, Men = 600, At = 5, Power = 2f } });
            Check(double.IsNaN(wallsOnly.OutsideAt) && double.IsNaN(reinforced.OutsideAt) && Math.Abs(withRelief.OutsideAt - 5) < 0.01 && withRelief.Winner == "attackers" && withRelief.Hours < wallsOnly.Hours,
                  "a relief joining a storm turns it into a battle outside the walls from its hour, and with the walls gone the camp wins sooner; the besiegers' own reinforcements leave it a storm ("
                  + wallsOnly.Hours + " h alone, " + withRelief.Hours + " h with the relief from hour " + withRelief.OutsideAt + ")");
            string ownView = File.ReadAllText(Path.Combine(live, "camp5", "view_orcs.json"));
            File.WriteAllText(Path.Combine(live, "camp5", "view_orcs.json"),
                "{\"hours\":1000,\"map\":\"test\",\"own\":[{\"id\":\"p_bolg\",\"lord\":\"lord_bolg\",\"name\":\"Bolg\",\"x\":20,\"y\":29,\"men\":300,\"strength\":400,\"morale\":60,\"tactics\":50,\"pace\":4},"
                + "{\"id\":\"p_gor\",\"lord\":\"lord_gor\",\"name\":\"Gorbag\",\"x\":40,\"y\":29,\"men\":800,\"strength\":1200,\"morale\":60,\"tactics\":50,\"pace\":4}],"
                + "\"seen\":[{\"id\":\"p_sc\",\"lord\":\"lord_sc\",\"name\":\"Hirgon\",\"relation\":\"enemy\",\"faction_name\":\"Arnor\",\"men\":3000,\"strength\":6000,\"x\":22,\"y\":29,\"doing\":\"besieging Orc Keep\",\"seen_hours\":1000,\"toward\":\"castle_k\",\"arrives_at\":1000}],"
                + "\"holdings\":[{\"id\":\"castle_k\",\"name\":\"Orc Keep\",\"kind\":\"castle\",\"garrison\":150,\"militia\":50,\"defence\":300,\"wall_level\":2,\"x\":20,\"y\":29}]}");
            string own1 = Ask("battle_odds", "{\"ours\":[\"lord_bolg\",\"lord_gor\"],\"theirs\":[\"lord_sc\"],\"at\":\"castle_k\"}");
            Check(own1 != null && own1.Contains("your lords inside: Bolg [lord_bolg]") && own1.Contains("Outside the walls: Gorbag [lord_gor]") && own1.Contains("on your side, named or marching there: Gorbag [lord_gor] (in about")
                  && own1.Contains("turns the storm into a battle outside the walls") && own1.Contains("Only lords already inside defend behind the walls"),
                  "the battle odds of a storm of your place: lords inside defend behind the walls, a lord outside comes as a relief and turns the storm into a battle outside the walls: " + own1?.Replace("\n", " | "));
            // war room 0.20.7: the besieger named in theirs, seen marching to the place, is counted once (run 20261125-0020-C2: "22,640 of the besiegers' 11,478 still standing")
            Check(own1 != null && own1.Contains("of the besiegers' 3,000") && !own1.Contains("Also marching there") && !own1.Contains("do not add up") && own1.Contains("ask again with how = strike"),
                  "the battle odds count a besieger named in theirs once, though it is also seen marching to the place, and point to the strike: " + own1?.Replace("\n", " | "));
            string st1 = Ask("battle_odds", "{\"ours\":[\"lord_gor\"],\"theirs\":[\"lord_sc\"],\"at\":\"castle_k\",\"how\":\"strike\"}");
            Check(st1 != null && st1.StartsWith("BATTLE ODDS: Gorbag [lord_gor] strike the siege camp of Hirgon [lord_sc] at your Orc Keep [castle_k], all together, in the open")
                  && st1.Contains("stay inside: you and they are not more than 1.5 times the camp") && st1.Contains("1A: they win in about 10 hours") && st1.Contains("other lords of yours who could reach it before it ends: Bolg [lord_bolg] (300 men, if ordered now") && st1.Contains("gather them first"),
                  "the strike: your lords gathered against the siege camp in the open, the garrison staying inside under the 1.5 rule: " + st1?.Replace("\n", " | "));
            string mu1 = Ask("muster", "{\"at\":\"castle_k\"}");
            // war room 0.22.0: by the way the game would march at each one's pace (20 across open ground at speed 4 by day: 6 hours), not the straight line over the pace (5)
            Check(mu1 != null && mu1.StartsWith("MUSTER AT Orc Keep [castle_k]") && mu1.Contains("by the way the game would march") && mu1.Contains("Bolg [lord_bolg]: 300 men, strength 400, about 0 hours") && mu1.Contains("Gorbag [lord_gor]: 800 men, strength 1,200, about 6 hours")
                  && mu1.Contains("Gathered within 12 hours: 2 lords and armies, 1,100 men, strength 1,600"),
                  "the muster: who of the realm's lords could be at the place by when, and the strength gathered by each hour: " + mu1?.Replace("\n", " | "));
            // war room 0.20.10 (Nov 25, run 20261125-1457-C2's two lost battles): the strike is led by the first of yours to arrive and fought outside the walls, with no retreat
            Check(st1 != null && st1.Contains("Led by Gorbag, the first of yours to reach the camp") && st1.Contains("neither side can retreat") && !st1.Contains("may retreat"),
                  "the strike is led by the first lord to reach the camp and is a battle outside the walls with no retreat: " + st1?.Replace("\n", " | "));
            // a side led by a holding never breaks, a side led by a lord does; unseen morale's headline is full
            var held = GameBattle.Run("siege_outside", false, 1f, new BattleSide { Men = 4000, Power = 2.5f, Advantage = 1.33f, Morale = 100 }, new BattleSide { Men = 1500, Power = 2.5f, Advantage = 1f, Morale = 8, LedByPlace = true });
            var led = GameBattle.Run("siege_outside", false, 1f, new BattleSide { Men = 4000, Power = 2.5f, Advantage = 1.33f, Morale = 100 }, new BattleSide { Men = 1500, Power = 2.5f, Advantage = 1f, Morale = 8 });
            Check(held.Winner == "attackers" && held.How == "all down" && led.How == "rout" && GameBattle.UnseenMorale[1] == 100f,
                  "a side led by a holding fights to the last man, one led by a lord breaks at no morale; the other side's unseen morale is run at full first (" + held.How + ", " + led.How + ")");
            // war room 0.23.0 (Nov 30, run 20261129-1125-C2 at Caras Laerolin, its numbers at the storm's start): the relief two ways, the worse the answer
            BattleSide ClAtt() => new BattleSide { Men = 5346, Power = 12323f / 5346, Advantage = 0.95f, Morale = 99 };
            BattleSide ClDef() => new BattleSide { Men = 1143, Power = 2826f / 1143, Advantage = 1f, Morale = 100, Walls = true, LedByPlace = true };
            int[,] cl = { { 1, 242 }, { 1, 118 }, { 2, 133 }, { 4, 422 }, { 5, 361 }, { 5, 424 }, { 8, 427 }, { 10, 113 }, { 12, 414 }, { 12, 490 }, { 16, 253 }, { 20, 167 }, { 20, 181 },
                          { 25, 200 }, { 26, 383 }, { 26, 276 }, { 26, 151 }, { 29, 127 }, { 31, 86 }, { 32, 118 }, { 35, 110 }, { 35, 168 }, { 41, 275 }, { 46, 864 }, { 50, 129 } };
            var clJ = new List<BattleJoiner>();
            for (int i = 0; i < cl.GetLength(0); i++) clJ.Add(new BattleJoiner { Attackers = false, At = cl[i, 0], Men = cl[i, 1], Power = 1.6f });
            BattleOutcome clEach = GameBattle.Run("siege", true, 4.96f, ClAtt(), ClDef(), clJ);
            BattleOutcome clWorse = GameBattle.Run("siege", true, 4.96f, ClAtt(), ClDef(), clJ, double.NaN, Massing.Defenders);
            BattleOutcome clAlone = GameBattle.Run("siege", true, 4.96f, ClAtt(), ClDef());
            Check(clEach.Winner == "attackers" && Math.Abs(clEach.OutsideAt - 1) < 0.01 && clWorse.Massed && Math.Abs(clWorse.MassAt - 50) < 0.01 && clWorse.MassCount == 25
                  && GameBattle.Worse(clWorse, clEach, true) && clWorse.Other != null && !clWorse.Other.Massed && clWorse.JoinedAt(clJ[0]) == 50 && Math.Abs(clWorse.OutsideAt - 50) < 0.6,
                  "a storm's relief two ways: one by one from the first hour it turns the storm into a battle outside the walls and the 15 lords win; the same lords holding back and striking together at hour 50 is worse, and is the answer ("
                  + clEach.Winner + " " + clEach.AttackersLeft + " left at " + clEach.Hours + " h; held back: " + (clWorse.Winner ?? "none") + ", " + clWorse.AttackersLeft + " of ours left at " + clWorse.Hours + " h)");
            Check(clAlone.Horizon == GameBattle.StormHorizon && !double.IsNaN(clAlone.Hours) && clAlone.Hours > 24 * 5
                  && GameBattle.Run("field", false, 1f, ClAtt(), new BattleSide { Men = 1143, Power = 2f, Morale = 100 }).Horizon == GameBattle.BattleHorizon,
                  "a storm is run ahead up to 30 days (Caras Laerolin's alone ends after " + Math.Round(clAlone.Hours) + " hours, past the old 5 days), any other battle 5");
            BattleSide hotAtt = ClAtt(); hotAtt.Hit = 1.5; hotAtt.HitOutside = 1;
            BattleSide hotAttKept = ClAtt(); hotAttKept.Hit = 1.5;
            var oneJ = new[] { new BattleJoiner { Attackers = false, At = 5, Men = 3000, Power = 2.4f } };
            BattleOutcome cooled = GameBattle.Run("siege", true, 4.96f, hotAtt, ClDef(), oneJ), kept = GameBattle.Run("siege", true, 4.96f, hotAttKept, ClDef(), oneJ);
            Check(GameBattle.Worse(cooled, kept, true) && GameBattle.Copy(hotAtt).HitOutside == 1,
                  "a rate measured in a storm holds only while it is one: once a relief turns it into a battle outside the walls the rules' rate is used (" + cooled.AttackersLeft + " of ours left against " + kept.AttackersLeft + " keeping 150%)");
            BattleOutcome oneSide = GameBattle.Run("siege", true, 4.96f, ClAtt(), ClDef(), new[] { new BattleJoiner { Attackers = false, At = 5, Men = 600, Power = 2f } }, double.NaN, Massing.Defenders);
            Check(!oneSide.Massed && double.IsNaN(oneSide.MassAt), "one joiner alone has no second way to come");
            // the battle at Lasgalor, Winter 4, 1087, 16:06: two days in, the kingdom's 4,582 under the castle (strength 12,113) against Lorgath's 5,318 (13,089), every lord at Tactics 330.
            // The old question re-reckoned a fresh battle from the named lords, gave the kingdom its biggest lord's edge and Lorgath none at morale 50, and said "you win in about 32 hours";
            // Dol Guldur won 25 hours later with 4,176 left
            string keptView = File.ReadAllText(Path.Combine(live, "camp5", "view_orcs.json"));
            string LasgalorView(string measured) =>
                "{\"hours\":2192960,\"map\":\"test\",\"own\":[{\"id\":\"p_bolg\",\"lord\":\"lord_bolg\",\"name\":\"Bolg\",\"x\":20,\"y\":29,\"men\":131,\"strength\":452,\"morale\":100,\"tactics\":330,\"captain\":0.1,\"pace\":3},"
                + "{\"id\":\"p_gor\",\"lord\":\"lord_gor\",\"name\":\"Gorbag\",\"x\":60,\"y\":29,\"men\":800,\"strength\":2000,\"morale\":100,\"tactics\":330,\"captain\":0.1,\"pace\":4}],"
                + "\"seen\":[{\"id\":\"p_lg\",\"lord\":\"lord_lg\",\"name\":\"Lorgath\",\"relation\":\"enemy\",\"faction_name\":\"Dol Guldur\",\"army_parties\":26,\"army_men\":5318,\"strength\":13089,\"x\":20.5,\"y\":29,\"doing\":\"fighting\"}],"
                + "\"holdings\":[{\"id\":\"castle_k\",\"name\":\"Orc Keep\",\"kind\":\"castle\",\"garrison\":1,\"militia\":0,\"defence\":3,\"wall_level\":2,\"x\":20,\"y\":29}],"
                + "\"battles\":[{\"key\":\"p_lg@2192830.73\",\"kind\":\"siege_outside\",\"place\":\"castle_k\",\"place_name\":\"Orc Keep\",\"town\":false,\"x\":20,\"y\":29,\"started\":2192830.73,\"hours_in\":129,\"ours\":\"defenders\",\"walls_worth\":1,"
                + "\"us\":{\"healthy\":4582,\"wounded\":7960,\"casualties\":11300,\"power\":2.644,\"advantage\":1,\"morale\":100,\"led_by\":\"Orc Keep\",\"settlement_led\":true,\"parties\":[\"p_bolg\",\"castle_k\"]},"
                + "\"them\":{\"healthy\":5318,\"casualties\":8261,\"power\":2.461,\"advantage\":1.33,\"led_by\":\"Lorgath\",\"settlement_led\":false,\"parties\":[\"p_lg\"]}" + measured + "}]}";
            File.WriteAllText(Path.Combine(live, "camp5", "view_orcs.json"), LasgalorView(""));
            string uw1 = Ask("battle_odds", "{\"ours\":[\"lord_bolg\"],\"theirs\":[\"lord_lg\"]}");
            File.WriteAllText(Path.Combine(live, "camp5", "view_orcs.json"), LasgalorView(",\"measured\":{\"hours\":12,\"hit_us\":0.97,\"hit_them\":1.21,\"loss_us\":152,\"loss_them\":104}"));
            string uw2 = Ask("battle_odds", "{\"ours\":[\"lord_bolg\",\"lord_gor\"],\"theirs\":[\"lord_lg\"]}");
            // war room 0.21.1: a named lord in a skirmish elsewhere does not take over a question about a named enemy (run 20261125-2341-C2: six questions about Lorgath
            // came back as forecasts of small fights with raiders); asked about that skirmish alone, it is still run on
            string skirmish = LasgalorView("").Replace("\"doing\":\"fighting\"", "\"doing\":\"marching\"")
                .Replace("\"kind\":\"siege_outside\",\"place\":\"castle_k\",\"place_name\":\"Orc Keep\"", "\"kind\":\"field\",\"place\":null,\"place_name\":null")
                .Replace("\"led_by\":\"Orc Keep\",\"settlement_led\":true,\"parties\":[\"p_bolg\",\"castle_k\"]", "\"led_by\":\"Gorbag\",\"settlement_led\":false,\"parties\":[\"p_gor\"]")
                .Replace("\"led_by\":\"Lorgath\",\"settlement_led\":false,\"parties\":[\"p_lg\"]", "\"led_by\":\"Looters\",\"settlement_led\":false,\"parties\":[\"p_looters\"]");
            File.WriteAllText(Path.Combine(live, "camp5", "view_orcs.json"), skirmish);
            string uw3 = Ask("battle_odds", "{\"ours\":[\"lord_bolg\",\"lord_gor\"],\"theirs\":[\"lord_lg\"]}");
            string uw4 = Ask("battle_odds", "{\"ours\":[\"lord_gor\"]}");
            File.WriteAllText(Path.Combine(live, "camp5", "view_orcs.json"), keptView);
            Check(uw3 != null && !uw3.Contains("already under way") && uw3.Contains("against Lorgath [lord_lg]") && uw4 != null && uw4.StartsWith("BATTLE ODDS: a battle already under way")
                  && uw4.Contains("Gorbag [lord_gor]"),
                  "a question about a named enemy is not taken over by a skirmish one of the named lords is in elsewhere; asked about that lord alone, his skirmish is run on: "
                  + uw3?.Split('\n')[0] + " | " + uw4?.Split('\n')[0]);
            Check(uw1 != null && uw1.StartsWith("BATTLE ODDS: a battle already under way at Orc Keep [castle_k], a battle outside the walls, 129 hours in; in it: Bolg [lord_bolg]")
                  && uw1.Contains("Your side is led by Orc Keep (a holding") && uw1.Contains("1A: they win") && uw1.Contains("Too early to measure") && !uw1.Contains("you win"),
                  "a battle under way is run on from now, not reckoned afresh: Lasgalor two days in, the kingdom under its castle against Lorgath, by the rules alone: Dol Guldur wins: " + uw1?.Replace("\n", " | "));
            Check(uw2 != null && uw2.Contains("Measured over its last 12 hours, your side's blows landed 97% and theirs 121%") && uw2.Contains("1B: they win in about 50 hours")
                  && uw2.Contains("Your lords named, by the way the game would march") && System.Text.RegularExpressions.Regex.IsMatch(uw2, @"Gorbag \[lord_gor\] \(if he marches now\) in about 1[0-9] hours") && System.Text.RegularExpressions.Regex.IsMatch(uw2, @"First hour: you lose about 1[0-9]{2} men, they about [0-9]{2,3}"),
                  "a battle under way, measured: its last hours' rates carry on, a named lord not in it joins as he arrives, and Dol Guldur wins: " + uw2?.Replace("\n", " | "));
            // war room 0.20.7: every lord under an order: the lords with no order read from the files, the lords an answer orders, and the review's question
            string lordsDir = Path.Combine(root, "every-lord", Shelf.DirName, "lords");
            Directory.CreateDirectory(lordsDir);
            File.WriteAllText(Path.Combine(lordsDir, "no-order.md"), "# Lords with no order\nAs of Summer 1.\n\n- Frar [lord_frar] (frar): 271 men, strength 556; 7.9 from Angloss\n- Chinua Hûz [lord_6_23_8] (chinua-huz): 1,260 men, strength 2,631; going to Rochthir\n");
            var noOrd = Room.NoOrderLords(Path.Combine(root, "every-lord"));
            var ordered = Room.OrderedIn((JsonObject)JsonNode.Parse("{\"orders\":[{\"lord\":\"lord_a\",\"do\":\"defend\",\"at\":\"castle_k\",\"lords\":[\"lord_b\"]},{\"lord\":\"lord_c\",\"do\":\"supply\",\"at\":\"castle_k\",\"then\":{\"do\":\"defend\",\"lords\":[\"lord_d\"]}}]}"));
            var standView = (JsonObject)JsonNode.Parse("{\"own\":[{\"lord\":\"lord_frar\",\"x\":10,\"y\":10,\"men\":271,\"strength\":556},{\"lord\":\"lord_6_23_8\",\"x\":10,\"y\":10,\"men\":1260,\"strength\":2631}],"
                + "\"holdings\":[{\"id\":\"castle_front\",\"kind\":\"castle\",\"x\":12,\"y\":10,\"threat_men\":1500,\"threat_distance\":10},{\"id\":\"castle_back\",\"kind\":\"castle\",\"x\":20,\"y\":10,\"threat_men\":0,\"threat_distance\":0},{\"id\":\"village_x\",\"kind\":\"village\",\"x\":10,\"y\":11}],"
                + "\"seen\":[{\"id\":\"p_lg\",\"lord\":\"lord_lg\",\"name\":\"Lorgath\",\"faction_name\":\"Dol Guldur\",\"relation\":\"enemy\",\"army_parties\":26,\"army_men\":11478,\"strength\":25271,\"x\":14,\"y\":10,\"doing\":\"besieging Front Keep\"}]}");
            // war room 0.21.0: lords with no order wake the agent, which decides; nobody else orders them, and a lord ordered after the list was made is not asked about
            string lordsAsk = Room.LordsQuestion(41, noOrd, "after your answer to wake #41");
            var wall = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase) { ["lord_frar"] = noOrd[0].AsOf.AddSeconds(5), ["lord_6_23_8"] = noOrd[1].AsOf.AddMinutes(-10) };
            string question = Room.ArmyQuestion(standView);
            Check(noOrd.Count == 2 && noOrd[0].Id == "lord_frar" && noOrd[0].Men == 271 && noOrd[1].Men == 1260
                  && ordered.SetEquals(new[] { "lord_a", "lord_c" })   // Dec 7 (KNOWN-FAULTS 54): a guard's partners (lord_b, lord_d) hold no order of their own
                  && lordsAsk.StartsWith("LORDS WITH NO ORDER OF YOURS (after your answer to wake #41): 2 lords hold no order of yours, so the game's own AI leads them, and nobody else will order them:")
                  && lordsAsk.Contains("- Frar [lord_frar]: 271 men, strength 556; 7.9 from Angloss") && lordsAsk.Contains("or leave him to the game's AI") && lordsAsk.Contains("\"poke\": 41")
                  && Room.OrderedSince(noOrd[0], wall) && !Room.OrderedSince(noOrd[1], wall)
                  && question.Contains("THE QUESTION, at every review") && question.Contains("Lorgath [lord_lg] (Dol Guldur): 26 parties, 11,478 men, strength 25,271")
                  && question.Contains("within 24 hours strength 0 (2 lords and armies)") == false && question.Contains("(2 lords and armies)"),
                  "every lord under an order: the lords with no order read from the files, the lords an answer's orders name (group and follow-on orders too), the message that wakes "
                  + "the agent about them (each with where he is, its choice to order or leave him), a lord ordered after the list was made not asked about (an order's partners are not ordered by it), and the review's question "
                  + "with each enemy army and what could gather against it: " + string.Join(", ", noOrd.Select(n => n.Id + "/" + n.Men)) + " | " + string.Join(",", ordered) + " | "
                  + lordsAsk.Replace("\n", " | ") + " | " + question.Replace("\n", " | "));
            File.WriteAllText(Path.Combine(live, "camp5", "view_orcs.json"), ownView);
            string r1 = Ask("roads_in", "{\"to\":\"town_a\",\"hours_out\":3}");
            Check(r1 != null && r1.StartsWith("THE ROADS INTO Aldburg [town_a]") && r1.Contains("Bree (Arnor") && System.Text.RegularExpressions.Regex.IsMatch(r1, @"\[p\d+_\d+\]") && r1.Contains("hours before it reaches the walls"),
                  "the roads into a holding from the enemy's places, with a watch spot and its warning: " + r1?.Replace("\n", " | "));
            File.AppendAllText(c.SystemTemplate, "\n## Asking the way\n\nAsk with ask_the_way.\n");
            var room = new Room(c, logs);
            string with = File.ReadAllText(room.SystemFile(true)), without = File.ReadAllText(room.SystemFile(false));
            Check(with.Contains("ask_the_way") && !without.Contains("ask_the_way") && without.Contains("## Rules"), "the instructions speak of the tool only in a call that has it");
            // war room 0.20.2: a game nobody plays in person (the C runs)
            string human = "## Orders\n\n- `enemies` notes an enemy, by name, in one line (the human player's, up to five sentences: The human player).\n\n## The human player\n\nOne enemy lord is commanded in person by a human player.\n\n## How battles are joined\n\nThe game's own rules (the human player's own battles are the exception, above):\n- a rule.\n";
            string none = Room.NoHumanPlayer(human);
            Check(!none.Contains("the human player") && none.Contains("## No human player") && none.Contains("your ruler's party takes your orders like any other") && none.Contains("## How battles are joined")
                  && none.Contains("The game's own rules:") && none.Contains("in one line.") && none.IndexOf("## No human player", StringComparison.Ordinal) < none.IndexOf("## How battles are joined", StringComparison.Ordinal),
                  "with human_player = none the instructions say nobody plays in person and no longer speak of a human player: " + none.Replace("\n", " | "));
            // war room 0.20.3: a files agent's whole instructions (the kingdom's in the C runs), from the templates as installed
            string agentDir = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "agent");
            string[] layers = { "warroom-system.template.md", "warroom-continuous.template.md", "warroom-files.template.md" };
            if (layers.All(l => File.Exists(Path.Combine(agentDir, l))))
            {
                string[] texts = layers.Select(l => File.ReadAllText(Path.Combine(agentDir, l)).Replace("\r", "")).ToArray();
                string filesFull = Room.Overlay(Room.Overlay(texts[0], texts[1]), texts[2]);
                string filesNone = Room.NoHumanPlayer(filesFull);
                string factsLayer = Path.Combine(agentDir, "facts-only", "warroom-system.template.md");
                string[] corpus = File.Exists(factsLayer) ? texts.Append(File.ReadAllText(factsLayer).Replace("\r", "")).ToArray() : texts;
                var unused = Room.NoHumanEdits.Where(e => !corpus.Any(t => t.Contains(e.from))).Select(e => e.from).ToList();
                var left = Room.NoHumanEdits.Where(e => filesNone.Contains(e.from)).Select(e => e.from).ToList();
                Check(unused.Count == 0, "every line the no-human-player instructions change is still in the templates" + (unused.Count > 0 ? ": not found " + string.Join(" / ", unused) : ""));
                Check(left.Count == 0 && filesNone.Contains("## No human player") && !filesNone.Contains("## The human player") && !filesNone.Contains("human-player-record") && !filesNone.Contains("THE HUMAN PLAYER")
                      && filesNone.Contains("3. **The enemy's main armies**") && filesNone.Contains("4. **Chances to strike**") && filesNone.Contains("yours, an ally's or an enemy's,") && filesNone.Contains(" (as the game closes) to write your handover"),
                      "a files agent nobody plays against in person is never pointed at a human player: its attention, its handover's hour, what it copies, its files" + (left.Count > 0 ? ": still there " + string.Join(" / ", left) : ""));
            }
            // war room 0.20.5 (Nov 24): the facts-only instructions, as a files agent reads them: game facts and the interface, no doctrine
            string factsDir = Path.Combine(agentDir, "facts-only");
            if (layers.All(l => File.Exists(Path.Combine(factsDir, l))))
            {
                string[] ft = layers.Select(l => File.ReadAllText(Path.Combine(factsDir, l)).Replace("\r", "")).ToArray();
                string facts =Room.Overlay(Room.Overlay(ft[0], ft[1]), ft[2]);
                string factsNone = Room.NoHumanPlayer(facts);
                string[] gone = { "## Who you are", "## Doctrine", "principle", "## Where your attention goes", "## Command through orders", "## Following your own orders", "## Learning from what happens",
                                  "Worth copying", "chances-to-strike", "Vegetius", "Strategikon", "great captains" };
                var still = gone.Where(g => facts.IndexOf(g, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
                Check(still.Count == 0 && facts.Contains("## What the game does") && facts.Contains("more than twice the camp's strength") && facts.Contains("Your notes carry over between conversations; what you keep in them is up to you.")
                      && facts.Contains("## Your goal") && facts.Contains("## How battles are joined") && facts.Contains("orders/writing-your-own") && !facts.Contains("\"circuit\"")
                      && ft[0].Contains("\"circuit\"") && facts.Length < 55000,   // module 0.27.6: 50,000 to 52,000 (the rest and garrison line in Recruiting, 50,256); war room 0.27.1: to 53,000 (the ground of the human player's field battles, 52,528); Dec 25: to 54,000 (what wakes an agent, as the module does it: 53,211); 0.45.0: to 55,000 (the commander, its word and its report)
                      "the facts-only instructions hold the game's facts and the interface, with no persona, principle, priority or advice, the tools manual on its Orders page, " + facts.Length.ToString("N0") + " characters"
                      + (still.Count > 0 ? ": still there " + string.Join(" / ", still) : ""));
                Check(factsNone.Contains("## No human player") && !factsNone.Contains("## The human player") && !factsNone.Contains("human-player-record") && facts.Contains("a quarter stronger than his own"),
                      "with nobody playing in person the facts-only instructions say so, and with the human player they keep only his measured facts");
                // war room 0.27.1: the ground of the human player's field battles, said only in a game with the generated battlefields
                string doctrine = Room.Overlay(Room.Overlay(File.ReadAllText(Path.Combine(agentDir, layers[0])).Replace("\r", ""), File.ReadAllText(Path.Combine(agentDir, layers[1])).Replace("\r", "")),
                                               File.ReadAllText(Path.Combine(agentDir, layers[2])).Replace("\r", ""));
                bool groundOk = true;
                foreach ((string set, string text, string next) in new[] { ("facts-only", facts, "- Your lords sent at him"), ("doctrine", doctrine, "- Lords who reach him one by one") })
                {
                    string line = text.Split('\n').FirstOrDefault(l => l.StartsWith(Room.MapBattlefieldsLine, StringComparison.Ordinal));
                    string game = Room.NoMapBattlefields(text);
                    groundOk &= line != null && line.Contains("about a kilometre across") && line.Contains("Fords of Isen") && !game.Contains("kilometre")
                                && game.Length == text.Length - line.Length - 1 && game.Contains("take in lords as they arrive.\n" + next)
                                && !Room.NoHumanPlayer(text).Contains("kilometre") && Room.NoMapBattlefields(game) == game;
                }
                string bfDir = Path.Combine(root, "battlefields-agent");
                Directory.CreateDirectory(bfDir);
                File.WriteAllText(Path.Combine(bfDir, "warroom.txt"), "human_battlefields = map\n");
                bool bfMap = Config.Load(bfDir).MapBattlefields;
                File.WriteAllText(Path.Combine(bfDir, "warroom.txt"), "human_player = on\n");
                bool bfDefault = Config.Load(bfDir).MapBattlefields;
                Check(groundOk && bfMap && !bfDefault,
                      "the ground of the human player's field battles is one line of his section in both instruction sets, said only with human_battlefields = map (off by default) and gone with him");
            }
            RouteTool.WriteRules(data, c.ChannelDir);
            Check(File.Exists(Path.Combine(c.ChannelDir, "marching.txt")) && File.ReadAllText(Path.Combine(c.ChannelDir, "marching.txt")).StartsWith("HOW MARCHING WORKS"), "marching.txt is written for the agent to read");
        }

        /// <summary>
        /// Version 0.10, the lieutenant's war room without a call: its kind read from the folder's agent.txt, its message, its
        /// answer read and written for the bridge (with the waiting proposal's number from chat.json, never the model's).
        /// </summary>
        private static void LieutenantTests(string root)
        {
            string dir = Path.Combine(root, "lieutenant");
            string channel = Path.Combine(dir, "warroom");
            Directory.CreateDirectory(channel);
            File.WriteAllText(Path.Combine(dir, "agent.txt"), "realm = player\nmode = live\nlords = all\nchannel = warroom\nkind = lieutenant\n");
            Check(Config.Load(dir).IsLieutenant, "a folder whose agent.txt says kind = lieutenant gets the lieutenant's war room");
            var chat = (JsonObject)JsonNode.Parse("{\"number\":7,\"said\":\"yes, send them\",\"earlier\":[\"hold on\"],\"notes\":[\"The ruler declined your proposal of message #5 with the button; nothing was given.\"],\"date\":\"Summer 3, 1087, 14:00\",\"campaign\":\"camp5\",\"realm\":\"new_kingdom\","
                                                  + "\"pending\":{\"chat\":6,\"say\":\"Send Dain and Nori to Goblin Town?\",\"orders\":[{\"lord\":\"lord_dain\",\"do\":\"defend\",\"at\":\"town_gt\"}]}}");
            var history = new List<JsonObject> { (JsonObject)JsonNode.Parse("{\"date\":\"Summer 3, 1087, 13:00\",\"said\":\"hold Goblin Town\",\"say\":\"Send Dain and Nori to Goblin Town?\",\"proposed\":\"lord_dain defend town_gt\"}") };
            string m = LieutenantRoom.Message(chat, history, "REPORT FOR X", new List<string> { "order applied: lord_dain defend" });
            Check(m.Contains("THE CONVERSATION SO FAR") && m.Contains("Ruler: hold Goblin Town") && m.Contains("[you proposed: lord_dain defend town_gt]") && m.Contains("YOUR PROPOSAL WAITING FOR YOUR RULER'S ANSWER (from message #6)")
                  && m.IndexOf("REPORT FOR X", StringComparison.Ordinal) < m.IndexOf("YOUR RULER SAYS", StringComparison.Ordinal) && m.Contains("(said just before) \"hold on\"") && m.TrimEnd().EndsWith("\"yes, send them\"")
                  && m.Contains("WHAT YOUR RULER DID SINCE YOUR LAST ANSWER") && m.Contains("- The ruler declined your proposal of message #5")
                  && m.IndexOf("WHAT YOUR RULER DID", StringComparison.Ordinal) < m.IndexOf("YOUR PROPOSAL WAITING", StringComparison.Ordinal),
                  "the lieutenant's message: the conversation, what became of its orders, what the ruler did with the buttons, the waiting proposal, the realm, then the ruler's words");
            // 0.20.9 (Nov 25, run 20261125-1331-C2): no answer is stopped for its length, a realm agent's strike (a group order per lord, each naming the whole group) or the
            // lieutenant's; an answer that types tool calls as text still is
            {
                var group = string.Join(",", Enumerable.Range(1, 36).Select(i => "\"lord_E" + i + "_1\""));
                var strike = new System.Text.StringBuilder("{\"poke\": 12916,\n \"orders\": [\n");
                for (int i = 1; i <= 500; i++)
                    strike.Append("  {\"lord\": \"lord_E" + i + "_1\", \"do\": \"muster_at\", \"at\": \"castle_village_M5_1\", \"lords\": [" + group + "], \"need\": 0.7, \"max_wait\": 30, \"radius\": 8, "
                                  + "\"then\": {\"do\": \"engage\", \"target\": \"lord_D3_1\", \"give_up_odds\": 3, \"join_hours\": 40}, \"why\": \"gather all, then strike Lorgath's camp\"},\n");
                string s = strike.ToString();
                Check(s.Length > 300000 && Claude.RunawayReason(s) == null && Claude.RunawayReason("{\"say\":\"Done.\",\"carry_out\":true,\"orders\":[" + s) == null
                      && Claude.RunawayReason("HANDOVER, Misty Mountain Orcs\n" + s) == null,
                      "no answer is stopped for its length: a strike of 500 group orders of 36 lords each (" + s.Length.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)
                      + " characters), the lieutenant's answer and a handover");
                Check(Claude.RunawayReason("{\"poke\": 7, \"orders\": []} <function_calls><invoke name=\"battle_odds\">") != null
                      && Claude.RunawayReason("<invoke name=\"Read\">") != null, "an answer that types tool calls as text is still stopped at once");
            }
            // 0.15.2: told when its orders wait for the clock, so it does not write them all again
            string waiting = LieutenantRoom.Message((JsonObject)JsonNode.Parse("{\"number\":8,\"said\":\"go on\",\"orders_waiting\":338,\"answers_waiting\":6}"), history, "REPORT", new List<string>());
            string oneWaiting = LieutenantRoom.Message((JsonObject)JsonNode.Parse("{\"number\":8,\"said\":\"go on\",\"orders_waiting\":1,\"answers_waiting\":1}"), history, "REPORT", new List<string>());
            string noneWaiting = LieutenantRoom.Message((JsonObject)JsonNode.Parse("{\"number\":8,\"said\":\"go on\",\"orders_waiting\":0,\"answers_waiting\":0}"), history, "REPORT", new List<string>());
            Check(waiting.Contains("ORDERS WAITING FOR THE CLOCK") && waiting.Contains("338 orders of your last 6 answers have not started") && waiting.Contains("Do not give them again")
                  && oneWaiting.Contains("1 order of your last answer has not started")
                  && !noneWaiting.Contains("ORDERS WAITING FOR THE CLOCK") && !m.Contains("ORDERS WAITING FOR THE CLOCK"),
                  "the lieutenant is told how many of its orders wait for the clock, and only when some do");
            // 0.19.2 (Nov 13: TEST START NEW was saved while 78 of chat-119's orders waited for the clock): told once that the loaded save did not hold them
            string lostAtLoad = LieutenantRoom.Message((JsonObject)JsonNode.Parse("{\"number\":9,\"said\":\"go on\",\"not_in_save\":{\"save\":\"TEST START NEW\",\"orders\":78,\"answers\":1}}"), history, "REPORT", new List<string>());
            string nullLost = LieutenantRoom.Message((JsonObject)JsonNode.Parse("{\"number\":9,\"said\":\"go on\",\"not_in_save\":null}"), history, "REPORT", new List<string>());
            Check(lostAtLoad.Contains("ORDERS THE SAVE DID NOT HOLD") && lostAtLoad.Contains("the save TEST START NEW") && lostAtLoad.Contains("78 of your orders had not started")
                  && waiting.Contains("A save made before they start does not hold them") && !nullLost.Contains("ORDERS THE SAVE DID NOT HOLD") && !m.Contains("ORDERS THE SAVE DID NOT HOLD"),
                  "the lieutenant is told when the loaded save did not hold orders of its that had not started, and warned that a save before they start loses them");
            // 0.11.3: raw line breaks typed inside a JSON string (the orcs' chronicler did it) are read, not thrown away
            string broken = "{\"story\": \"First part.\n\nSecond part.\", \"lessons\": [\"one\"]}";
            JsonObject fixedStory = JsonNode.Parse(Room.EscapeBreaks(broken)) as JsonObject;
            string fine = LieutenantRoom.ExtractAnswer("{\"say\": \"Two lines:\nhere.\"}", out JsonObject twoLines);
            Check(fixedStory != null && ((string)fixedStory["story"]).Contains("\n\nSecond part.") && fine == null && twoLines != null && ((string)twoLines["say"]).Contains("\nhere."),
                  "line breaks typed raw inside an answer's text are kept as line breaks, and the answer is read");
            string bad = LieutenantRoom.ExtractAnswer("{\"say\":\"ok\",\"orders\":[{\"lord\":\"x\"}]}", out JsonObject none);
            string good = LieutenantRoom.ExtractAnswer("thinking it over... {\"say\":\"Riding out.\",\"carry_out\":true,\"orders\":[{\"lord\":\"lord_dain\",\"do\":\"defend\",\"at\":\"town_gt\"}],\"pending_chat\":99}", out JsonObject ok);
            Check(bad != null && none == null && good == null && ok != null, "an answer is read from the last JSON object with \"say\", and an order without \"do\" is refused (" + bad + ")");
            // 0.13.9: the ruler's own army names no lord of its own; any other order still needs one
            string army = LieutenantRoom.ExtractAnswer("{\"say\":\"Your army forms.\",\"carry_out\":true,\"orders\":[{\"do\":\"my_army\",\"lords\":[\"lord_a\",\"lord_b\"]}]}", out JsonObject armyOk);
            string noLord = LieutenantRoom.ExtractAnswer("{\"say\":\"ok\",\"orders\":[{\"do\":\"defend\",\"at\":\"town_gt\"}]}", out JsonObject noLordAnswer);
            Check(army == null && armyOk != null && noLord != null && noLordAnswer == null, "the ruler's own army (my_army) needs no lord, and every other order still does (" + army + ")");
            // war room 0.28.0: the garrison and building orders name a holding, not a lord; a template or the defaults name neither
            string plan = LieutenantRoom.ExtractAnswer("{\"say\":\"Set.\",\"carry_out\":true,\"orders\":[{\"do\":\"garrison_plan\",\"at\":\"town_gt\",\"set\":{\"food_surplus\":5}},"
                                                       + "{\"do\":\"garrison_template\",\"name\":\"front\",\"set\":{\"recruit\":true}},{\"do\":\"garrison_defaults\",\"vassals\":\"front\"},{\"do\":\"projects\",\"at\":\"town_gt\",\"daily\":\"irrigation\"}]}", out JsonObject planOk);
            string planNowhere = LieutenantRoom.ExtractAnswer("{\"say\":\"ok\",\"orders\":[{\"do\":\"garrison_party\",\"party\":\"guards\",\"men\":50}]}", out JsonObject planNowhereAnswer);
            Check(plan == null && planOk != null && planNowhere != null && planNowhereAnswer == null,
                  "the garrison and building orders need no lord; a holding's order needs its holding (\"at\"), a template or the defaults do not (" + plan + "; " + planNowhere + ")");
            LieutenantRoom.WriteAnswer(channel, 7, ok, 6);
            var written = (JsonObject)JsonNode.Parse(File.ReadAllText(Path.Combine(channel, "orders", "chat-7.json")));
            Check((int)written["pending_chat"] == 6 && (int)written["chat"] == 7 && (bool)written["carry_out"] && LieutenantRoom.LastAnsweredOnDisk(channel) == 7,
                  "the answer file carries the waiting proposal's number from chat.json, never the model's, and counts as answered");
            // 0.11.1: the save's conversation from the bridge, and Party AI Controls now
            chat["history"] = new JsonArray("Summer 2, 1087, 09:00 · Ruler: keep the elves at Imnagath", "  You: They hold there now.");
            chat["history_total"] = 80;
            chat["party_ai"] = "Managed now (1):\n- Thalion [lord_m5_3]: order: defend Imnagath (yours)";
            string m2 = LieutenantRoom.Message(chat, history, "REPORT FOR X", new List<string>());
            Check(m2.Contains("THE CONVERSATION IN THIS SAVE SO FAR") && m2.Contains("its last 2 of 80 lines") && m2.Contains("conversation.txt") && m2.Contains("Ruler: keep the elves at Imnagath")
                  && !m2.Contains("[you proposed: lord_dain defend town_gt]") && m2.Contains("PARTY AI CONTROLS NOW") && m2.Contains("Thalion [lord_m5_3]")
                  && m2.IndexOf("PARTY AI CONTROLS NOW", StringComparison.Ordinal) < m2.IndexOf("YOUR RULER SAYS", StringComparison.Ordinal),
                  "with the save's conversation from the bridge, the message has its latest lines (not the war room's own memory) and Party AI Controls before the ruler's words");
            // 0.13 (B5): letters from the ruler's allies, a proposal's tools, diplomacy and letters waiting for the same yes, and the answer file carrying them
            chat["letters"] = new JsonArray("A letter from the ruler of Rohan (l4): \"We ride for Lasgalor on the 12th.\"");
            ((JsonObject)chat["pending"])["letters"] = new JsonArray(JsonNode.Parse("{\"to\": \"rohan\", \"text\": \"We come too.\"}"));
            string m3 = LieutenantRoom.Message(chat, history, "REPORT FOR X", new List<string>());
            Check(m3.Contains("LETTERS FROM YOUR RULER'S ALLIES SINCE YOUR LAST ANSWER") && m3.Contains("We ride for Lasgalor") && m3.Contains("letters: [{\"to\":\"rohan\"")
                  && m3.Contains("with its tools, diplomacy and letters in") && m3.Contains("what they want changed goes, changed, in \"propose\""),
                  "the lieutenant hears its ruler's allies' letters, and its proposal's letters, tools and diplomacy wait for the same yes as its orders");
            LieutenantRoom.ExtractAnswer("{\"say\": \"Writing to Rohan.\", \"carry_out\": true, \"orders\": [], \"letters\": [{\"to\": \"rohan\", \"text\": \"We come too.\"}], \"tools\": [{\"name\": \"x\"}], \"diplomacy\": [{\"act\": \"propose_trade\", \"with\": \"rohan\"}]}", out JsonObject withAll);
            LieutenantRoom.WriteAnswer(channel, 8, withAll, 7);
            var written2 = (JsonObject)JsonNode.Parse(File.ReadAllText(Path.Combine(channel, "orders", "chat-8.json")));
            Check(written2["letters"] is JsonArray wl && wl.Count == 1 && written2["tools"] is JsonArray && written2["diplomacy"] is JsonArray, "the answer file carries the lieutenant's tools, diplomacy and letters to the bridge");
            // 0.13.16 (Nov 1: the lieutenant was not able to see what happened at Nanduhirion): each message says how long the realm's
            // whole chronicle is and at which line each of its last days begins, so it can read just that day
            File.WriteAllText(Path.Combine(channel, "chronicle.txt"), "THE CHRONICLE OF THE KINGDOM\nEverything your realm has learned.\n\n"
                + "Autumn 21, 1087, 22:00 · Dáin II Ironfoot (Kingdom of Arnor and Gondor) was taken prisoner by Dramthak (Dol Guldur).\n"
                + "Autumn 21, 1087, 23:00 · Amarië is sheltering in Torech Emel.\n"
                + "Winter 1, 1087, 02:00 · Fight over a raid at Tinnulas: Azgar (Gundabad) against Tinnulas (Kingdom of Arnor and Gondor); Azgar won.\n"
                + "Winter 2, 1087, 05:00 · Ulf rides with all haste to relieve Osven.\n");
            string index = LieutenantRoom.ChronicleIndex(channel);
            string m4 = LieutenantRoom.Message(chat, history, "REPORT FOR X", new List<string>(), index);
            Check(index != null && index.Contains("chronicle.txt, 7 lines") && index.Contains("Winter 2, 1087 at line 7; Winter 1, 1087 at line 6; Autumn 21, 1087 at line 4")
                  && m4.Contains("YOUR WHOLE CHRONICLE") && m4.IndexOf("YOUR WHOLE CHRONICLE", StringComparison.Ordinal) < m4.IndexOf("YOUR RULER SAYS", StringComparison.Ordinal)
                  && LieutenantRoom.ChronicleIndex(Path.Combine(root, "no such folder")) == null,
                  "the lieutenant's message says how long its realm's whole chronicle is and where each of its last days begins: " + index);
            string system = File.Exists(TemplatePath("lieutenant-system.template.md")) ? File.ReadAllText(TemplatePath("lieutenant-system.template.md")) : "";
            Check(system.Length == 0 || (system.Contains("`chronicle.txt`") && system.Contains("before you answer that you cannot tell")),
                  "the lieutenant's instructions tell it of the realm's whole chronicle and to read it before saying it cannot tell what happened");
            // 0.16: its talks with the ruler in his other saves, one file a save, which the bridge writes at each load
            string noTalks = LieutenantRoom.OtherTalksNote(channel);
            Directory.CreateDirectory(Path.Combine(channel, "other_chats"));
            File.WriteAllText(Path.Combine(channel, "other_chats", "index.txt"), "YOUR TALKS WITH YOUR RULER IN HIS OTHER SAVES (written at this load)\nEach file ...\n"
                + "- 'TEST A1': saved at Autumn 8, 1087, 08:00 (Nov 7, 2026 14:53 by the clock); 23 messages from him, 400 lines, Summer 20, 1087 to Autumn 8, 1087; other_chats/TEST A1.txt\n"
                + "- 'TEST CONTINUOUS SAVE' (another campaign, c2): saved at Spring 16, 1088, 08:00 (Nov 2, 2026 14:11 by the clock); 96 messages from him, 900 lines; other_chats/TEST CONTINUOUS SAVE (c2).txt\n");
            string talks = LieutenantRoom.OtherTalksNote(channel);
            string m5 = LieutenantRoom.Message(chat, history, "REPORT FOR X", new List<string>(), string.Join("\n\n", new[] { index, talks }.Where(x => x != null)));
            Check(noTalks == null && talks != null && talks.Contains("lists the 2 other saves he has talked with you in ('TEST A1', 'TEST CONTINUOUS SAVE')") && m5.Contains("YOUR TALKS IN YOUR RULER'S OTHER SAVES")
                  && (system.Length == 0 || system.Contains("`other_chats/index.txt`")),
                  "the lieutenant's message and instructions tell it where its talks in the ruler's other saves are: " + talks);
        }

        /// <summary>The repo's agent template of that name, from the war room's build folder up (null outside the repo).</summary>
        private static string TemplatePath(string name)
        {
            for (DirectoryInfo d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
            {
                string p = Path.Combine(d.FullName, "agent", name);
                if (File.Exists(p)) return p;
            }
            return Path.Combine("agent", name);
        }

        private static Program.Trigger T(string kind, string text) => new Program.Trigger { Kind = kind, Text = text };

        /// <summary>
        /// Version 0.12.0: a council asks the game for its briefing (a request in the orders folder), and has it when the game writes
        /// council.txt; with no game to answer, it gives up after its wait, says so and takes the request back. A stand-in thread
        /// plays the bridge.
        /// </summary>
        private static void BriefingTests(Config c, string logs)
        {
            var room = new Room(c, logs);
            string orders = Path.Combine(c.ChannelDir, "orders");
            TimeSpan wait = Room.BriefingWait;
            Room.BriefingWait = TimeSpan.FromMilliseconds(SlowMs);
            Task<bool> bridge = Task.Run(() =>
            {
                for (var sw = System.Diagnostics.Stopwatch.StartNew(); sw.ElapsedMilliseconds < SlowMs;)
                {
                    string[] asked = Directory.Exists(orders) ? Directory.GetFiles(orders, Room.BriefingRequest + "*.json") : new string[0];
                    if (asked.Length > 0)
                    {
                        DateTime at = File.GetLastWriteTimeUtc(asked[0]);   // the briefing in the same moment as its asking, by the files' own clock
                        File.Delete(asked[0]);
                        File.WriteAllText(Path.Combine(c.ChannelDir, "report.txt"), "SITUATION AT Summer 9, 1087, 09:00");
                        PutWhole(Path.Combine(c.ChannelDir, "council.txt"), "COUNCIL BRIEFING FOR THE ORCS", at);
                        return true;
                    }
                    Thread.Sleep(30);
                }
                return false;
            });
            bool came = room.RequestBriefing(out string note1);
            Check(came && bridge.Result && note1 == null && !Directory.GetFiles(orders, Room.BriefingRequest + "*").Any(),
                  "a council asks the game for its briefing in the orders folder, and has it when the game writes it");
            Thread.Sleep(100);
            Room.BriefingWait = TimeSpan.FromMilliseconds(400);
            bool none = room.RequestBriefing(out string note2);
            Check(!none && note2 != null && note2.Contains("did not write a fresh briefing") && !Directory.GetFiles(orders, Room.BriefingRequest + "*").Any(),
                  "with no game to answer, it gives up after its wait, says so, and takes its request back: " + note2);
            Room.BriefingWait = wait;
        }

        /// <summary>
        /// 0.13, the training record: the thinking's summary read from Claude Code's stream (and nothing from a block left empty), the
        /// setting that asks for it, and a call's thinking kept beside its prompt.
        /// </summary>
        /// <summary>
        /// 0.13, "check a tool" (docs/PLAN-0.13.md A4): the game's own checker in the war room, an answer's tool form read, the try asked of a
        /// stand-in bridge through the channel and the checker's result alone when none answers; and no length limit on an answer that writes tools.
        /// </summary>
        private static void ToolCheckTests(string root)
        {
            const string Watch = "{\"name\": \"watch_home\", \"about\": \"patrols around its castle\", \"takes\": {\"at\": \"own_fort: the castle\"}, \"settings\": {\"radius\": [12, 3, 30, \"how far\"]},"
                                 + " \"start\": \"a\", \"states\": {\"a\": {\"do\": \"patrol at\", \"when\": [{\"if\": \"hours_in_state >= 24\", \"go\": \"b\"}]}, \"b\": {\"end\": \"free\"}}}";
            var tool = new RouteTool(root, Path.Combine(root, "check-logs"), "camp-t", "orcs", 7, "answer");
            string Ask(string args) => (string)tool.Handle((JsonObject)JsonNode.Parse("{\"jsonrpc\":\"2.0\",\"id\":9,\"method\":\"tools/call\",\"params\":{\"name\":\"check_tool\",\"arguments\":" + args + "}}"))?["result"]?["content"]?[0]?["text"];
            string ok = Ask("{\"definition\": " + Watch + "}");
            Check(ok != null && ok.StartsWith("THE CHECKER: watch_home passes (2 states, 1 rule") && ok.Contains("Name one of your lords"), "check_tool: a sound tool passes the game's own checker: " + ok);
            string bad = Ask("{\"definition\": {\"name\": \"bad\", \"start\": \"a\", \"states\": {\"a\": {\"do\": \"patrol at\", \"when\": [{\"if\": \"next_due(places, 24)\", \"go\": \"z\"}]}}}}");
            Check(bad != null && bad.Contains("problems, so it would be refused") && bad.Contains("state a, rule 1 (\"next_due(places, 24)\"): next_due takes 3 values, given 2") && bad.Contains("go must name one of the states"),
                  "check_tool: each problem with its place in the definition: " + bad?.Replace("\n", " | "));
            string entry = Ask("{\"definition\": {\"name\": \"watch_home\", \"keep\": true, \"definition\": " + Watch.Replace("\"name\": \"watch_home\", ", "") + "}}");
            Check(entry != null && entry.StartsWith("THE CHECKER: watch_home passes"), "check_tool reads a tool written as in an answer's tools too ({name, keep, definition})");
            Check(Ask("{\"definition\": " + Watch + ", \"lord\": \"lord_bolg\"}").Contains("THE TRY is not available in this call"), "a replay's call (no channel) has the checker only");

            // the try, asked of a stand-in bridge through the channel folder, as the game answers it
            string channel = Path.Combine(root, "check-channel");
            Directory.CreateDirectory(Path.Combine(channel, "orders"));
            tool.ChannelDir = channel;
            string seen = null;
            var stop = new CancellationTokenSource();
            var bridge = new Thread(() =>
            {
                while (!stop.IsCancellationRequested)
                {
                    foreach (string f in Directory.GetFiles(Path.Combine(channel, "orders"), "toolcheck-request-*.json"))
                    {
                        JsonObject q = JsonNode.Parse(File.ReadAllText(f)) as JsonObject;
                        File.Delete(f);
                        seen = (string)q?["lord"] + " " + (string)q?["at"] + " " + ((string)q?["definition"])?.Length;
                        PutWhole(Path.Combine(channel, "toolcheck-" + (string)q?["id"] + ".txt"), "THE TRY: watch_home for Bolg (a stand-in bridge).");
                    }
                    Thread.Sleep(20);
                }
            }) { IsBackground = true };
            bridge.Start();
            TimeSpan wait = RouteTool.TryWait;
            RouteTool.TryWait = TimeSpan.FromMilliseconds(SlowMs);
            string tried = Ask("{\"definition\": " + Watch + ", \"lord\": \"lord_bolg\", \"at\": \"castle_orc\"}");
            stop.Cancel();
            bool ended = bridge.Join(SlowMs);   // it answers nothing any more
            Check(ended && tried != null && tried.Contains("THE TRY: watch_home for Bolg (a stand-in bridge).") && seen != null && seen.StartsWith("lord_bolg castle_orc ") && Directory.GetFiles(channel, "toolcheck-*.txt").Length == 0,
                  "with a lord, the try is asked of the bridge through the channel with the order's parts, and its answer read and tidied away: " + tried?.Replace("\n", " | "));
            RouteTool.TryWait = TimeSpan.FromMilliseconds(300);
            string late = Ask("{\"definition\": " + Watch + ", \"lord\": \"lord_bolg\"}");
            RouteTool.TryWait = wait;
            Check(late.Contains("THE TRY was not available: the game did not answer") && Directory.GetFiles(Path.Combine(channel, "orders")).Length == 0,
                  "with no bridge answering, the checker's result stands alone, and the request is taken back");
            string[] logged = File.ReadAllLines(Path.Combine(root, "check-logs", "routes.jsonl"));
            Check(logged.Count(l => l.Contains("\"tool\":\"check_tool\"")) == 6 && logged.Any(l => l.Contains("\"valid\":false") && l.Contains("next_due takes 3 values")),
                  "every check is logged with the definition, its problems and the answer (" + logged.Length + ")");
            Check(Claude.RunawayReason("{\"poke\": 3, \"tools\": [{\"name\": \"watch_home\", \"definition\": " + string.Concat(Enumerable.Repeat(Watch, 400)) + "}]}") == null,
                  "an answer that writes tools is not stopped for its length");
            // 0.13.5 (Oct 29: the time limit on the lieutenant's thinking removed): a time limit of 0 is none, and the lieutenant's
            // proposal, which may name every lord of the realm, is not stopped for its length (0.20.9: none is)
            string limits = Path.Combine(root, "limits");
            Directory.CreateDirectory(limits);
            File.WriteAllText(Path.Combine(limits, "warroom.txt"), "timeout_seconds = 0\nthinking_cap = 0\n");
            Config none = Config.Load(limits);
            Check(none.TimeoutSeconds == 0 && none.ThinkingCap == 0 && Claude.RunawayReason("{\"say\": \"My proposal\", \"propose\": [{\"lord\":" + new string('x', 200000)) == null,
                  "a time limit and a thinking cap of 0 are read as none, and a long proposal is not stopped");
        }

        private static void RecordTests(string root)
        {
            var sb = new System.Text.StringBuilder();
            Claude.Thoughts("{\"type\":\"assistant\",\"message\":{\"content\":[{\"type\":\"thinking\",\"thinking\":\"The orcs must hold the pass.\",\"signature\":\"x\"},{\"type\":\"text\",\"text\":\"{}\"}]}}", sb);
            Claude.Thoughts("{\"type\":\"assistant\",\"message\":{\"content\":[{\"type\":\"thinking\",\"thinking\":\"\",\"signature\":\"y\"}]}}", sb);
            Check(sb.ToString().Trim() == "The orcs must hold the pass.", "the thinking's summary is read from each assistant message of the stream; an empty block adds nothing");
            string dir = Path.Combine(root, "think-agent");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "warroom.txt"), "model = claude-opus-5-5\nthinking_display = omitted\n");
            Config t = Config.Load(dir);
            Check(t.ThinkingDisplay == "omitted" && Claude.ThinkingDisplay == "omitted", "warroom.txt's thinking_display sets how each call asks for the thinking");
            File.Delete(Path.Combine(dir, "warroom.txt"));
            Config d = Config.Load(dir);
            Check(d.ThinkingDisplay == "summarized" && File.ReadAllText(Path.Combine(dir, "warroom.txt")).Contains("thinking_display = summarized"), "by default the summary is asked for, and the setting is written for the agent's folder");
            // 0.17.7: the prompt cache's lifetime for fresh calls
            Check(d.CacheTtl == "5m" && Claude.CacheTtl == "5m" && File.ReadAllText(Path.Combine(dir, "warroom.txt")).Contains("cache_ttl = 5m"), "by default each call's writes go to the five-minute cache, and the setting is written for the agent's folder");
            File.WriteAllText(Path.Combine(dir, "warroom.txt"), "model = claude-opus-5-5\nmemory = written\ncouncil = on\nroute_tool = on\nthinking_display = summarized\ncache_ttl = 1h\n");
            Config h = Config.Load(dir);
            Check(h.CacheTtl == "1h" && Claude.CacheTtl == "1h", "warroom.txt's cache_ttl sets the cache's lifetime for each call");
            File.WriteAllText(Path.Combine(dir, "warroom.txt"), "model = claude-opus-5-5\nmemory = written\ncouncil = on\nroute_tool = on\nthinking_display = summarized\ncache_ttl = 3h\n");
            Config bad = Config.Load(dir);
            Check(bad.CacheTtl == "" && Claude.CacheTtl == "", "a cache_ttl Claude Code would not take leaves Claude Code's default");
            File.WriteAllText(Path.Combine(dir, "warroom.txt"), "model = claude-opus-5-5\nmemory = written\ncouncil = on\nroute_tool = on\nthinking_display = summarized\n");
            Config old = Config.Load(dir);
            Check(old.CacheTtl == "5m" && Claude.CacheTtl == "5m" && File.ReadAllText(Path.Combine(dir, "warroom.txt")).Contains("cache_ttl = 5m"), "a settings file from before the setting gets it added, at five minutes");
            string folder = Path.Combine(root, "call-folder");
            Directory.CreateDirectory(folder);
            Room.KeepThinking(folder, new CallResult { ThinkingText = "Mass first." });
            Check(File.ReadAllText(Path.Combine(folder, "thinking.txt")).Trim() == "Mass first.", "a call's thinking is kept beside its prompt and answer (thinking.txt)");
        }

        /// <summary>
        /// How long a check waits, at the very most, for something that should happen (ms). A busy computer can hold a thread up for seconds, and with limits of a second or a few now and
        /// then another check failed (Dec 25). Each such wait ends with the thing itself, so the long limit costs nothing when all is well.
        /// </summary>
        private const int SlowMs = 120_000;

        /// <summary>A file as the game writes those it answers with: whole at once, so nobody reads it half written.</summary>
        private static void PutWhole(string path, string text, DateTime? stamped = null)
        {
            File.WriteAllText(path + ".half", text);
            if (stamped != null) File.SetLastWriteTimeUtc(path + ".half", stamped.Value);
            Disk.Move(path + ".half", path, true);
        }

        private static void Check(bool ok, string what)
        {
            Console.WriteLine((ok ? "  pass: " : "  FAIL: ") + what);
            if (!ok) _failures++;
        }
    }
}
