using System.Text.Json.Nodes;

namespace BannerlordAgents.WarRoom
{
    internal static partial class SelfTest
    {
        /// <summary>The reports of the commander's battles against the human player (contract battle-report, section 5): their page, what marks it as changed, and that no word in them calls a strategy review.</summary>
        private static void BattleReportTests(string root)
        {
            string oldRootEnv = Environment.GetEnvironmentVariable("BANNERLORD_AGENTS_ROOT"), oldRoot = Room.RootOverride, oldProjects = PastTalk.ProjectsRoot;
            TimeSpan oldBriefing = Room.BriefingWait, oldFresh = Room.FreshWait;
            bool? oldGame = Room.GameRunningForTest;
            int oldReview = Room.ReviewWaitMs;
            Room.BriefingWait = Room.FreshWait = TimeSpan.FromMilliseconds(100);
            Room.GameRunningForTest = true;
            Room.ReviewWaitMs = 100;
            Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", Path.Combine(root, "battle-report-data"));
            Room.RootOverride = Path.Combine(root, "battle-report-data");
            PastTalk.ProjectsRoot = Path.Combine(root, "battle-report-projects");
            try { BattleReports(root); }
            finally
            {
                Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", oldRootEnv);
                Room.RootOverride = oldRoot;
                PastTalk.ProjectsRoot = oldProjects;
                Room.BriefingWait = oldBriefing;
                Room.FreshWait = oldFresh;
                Room.GameRunningForTest = oldGame;
                Room.ReviewWaitMs = oldReview;
                Claude.Fake = null;
            }
        }

        private static void BattleReports(string root)
        {
            const string head = "YOUR COMMANDER'S REPORTS ON BATTLES AGAINST THE HUMAN PLAYER (newest first)\n- The battle at Osgiliath [town_V2], Autumn 3, 1089, 14:00 (field battle), which the human player fought in person: ";
            const string report = head + "you lost. Your commander says why: \"The bridge is besieged by archers.\"", older = head + "you won.";
            ShelfInput Input(int poke, string page) => new ShelfInput
            {
                Book = new JsonObject { ["poke"] = poke, ["hours"] = 2200 + poke, ["date"] = "Autumn 3", ["realm"] = "rhun", ["realm_name"] = "Rhûn", ["areas"] = new JsonArray(), ["lists"] = new JsonObject(), ["pages"] = page == null ? new JsonObject() : new JsonObject { ["commander_reports"] = page } },
                Poke = poke, Campaign = "camp", LoadId = "L1", RealmName = "Rhûn", Date = "Autumn 3", Hours = 2200 + poke, AgentPages = new Dictionary<string, PageRec>(StringComparer.Ordinal), Why = "", PokeText = "", ToolsText = ""
            };
            string channel = Path.Combine(root, "report-channel"), file = Path.Combine(channel, Shelf.DirName, "intelligence", "commander-reports.md");
            var shelf = new Shelf(channel);
            string Read() => File.Exists(file) ? File.ReadAllText(file).Replace("\r", "") : "";
            string All() => File.ReadAllText(Path.Combine(channel, Shelf.DirName, "shelf.md"));
            shelf.Build(Input(1, null));
            Check(Read().StartsWith("# Your commander's reports\n", StringComparison.Ordinal) && Read().TrimEnd().EndsWith("No report yet.", StringComparison.Ordinal), "a battle's report: before the first one the page says so: " + Read());
            shelf.Build(Input(2, older));
            shelf.Build(Input(3, older));
            string first = All();
            shelf.Build(Input(4, report));
            Check(Read().Contains(report, StringComparison.Ordinal), "a battle's report: it stands whole on the page");
            Check(first.Contains("your commander's reports changed", StringComparison.Ordinal) && Read().Contains("▲ Autumn 3: your commander's reports changed", StringComparison.Ordinal), "a battle's report: a new one marks the page as changed: " + first);
            var nobody = new Shelf(Path.Combine(root, "report-nobody")) { NoHumanPlayer = true };
            nobody.Build(Input(1, report));
            Check(!File.Exists(Path.Combine(root, "report-nobody", Shelf.DirName, "intelligence", "commander-reports.md")), "a battle's report: where nobody plays in person there is no such page");
            Check(Shelf.Reserved.Contains("intelligence/commander-reports"), "a battle's report: no agent writes over the page");

            // the commander's sentences can hold any word; only the game's own news calls a review
            string line = report.Split('\n')[1].Substring(2), later = "Your commander on the battle at Osgiliath [town_V2], Autumn 3, 1089, 14:00 (lost). Why it went so: \"Its gate passed from us to them.\"";
            var b = new RefusedRealm(root, "battle-report");
            b.Poke(1, 1001);
            b.Room.Wake(1, "Summer 1", b.Text);
            b.Room.TalkNow.LastReviewHours = 1001;
            b.Poke(2, 1002, line + "\n- " + later);
            b.Room.Wake(2, "Summer 1", b.Text);
            string by = b.Room.ReviewDue(1002);
            Check(by == null && b.Prompts.LastOrDefault()?.Contains("is besieged by archers", StringComparison.Ordinal) == true, "a battle's report: it wakes the agent whole, and no word in it calls a review: " + (by ?? "none"));
            b.Poke(3, 1003, line + "\n- Orc Keep is besieged by Aragorn.");
            b.Room.Wake(3, "Summer 1", b.Text);
            by = b.Room.ReviewDue(1003);
            Check(by == "Orc Keep is besieged by Aragorn.", "a battle's report: a siege told beside it calls one as ever: " + (by ?? "none"));
            var council = new Room(new Config { AgentDir = root, Channel = "warroom", CouncilGapHours = 6, CouncilEveryHours = 24 }, Path.Combine(root, "logs"));
            council.CouncilSat(1000, null);
            council.AfterAnswer("POKE #7\nWHY YOU ARE ASKED NOW\n- " + line + "\n\nREPORT", new JsonObject { ["orders"] = new JsonArray() });
            Check(council.CouncilDue(1007) == null, "a battle's report: nor does it call a council where the war room holds one: " + council.CouncilDue(1007));
        }
    }
}
