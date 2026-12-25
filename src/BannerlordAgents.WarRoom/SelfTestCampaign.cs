using System.Text.Json.Nodes;

namespace BannerlordAgents.WarRoom
{
    internal static partial class SelfTest
    {
        private const string OtherLesson = "The other campaign's lesson.";

        /// <summary>The other campaign of these checks ("cb"), with a memory of its own.</summary>
        private static string OtherMemory(RefusedRealm b, string file) => Path.Combine(b.C.MemoryDir, "cb", file);

        private static void MakeOther(RefusedRealm b)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(OtherMemory(b, "notes.md")));
            File.WriteAllText(OtherMemory(b, "notes.md"), Memory.Compose("Take Bree.", new List<KeyValuePair<string, string>>(), new List<string> { OtherLesson }));
        }

        private static string LoadsFile(string campaign) => Path.Combine(Room.RootOverride, "data", campaign, "loads.jsonl");

        /// <summary>The game writes a load down (module: Brain.MarkLoad), before the campaign's first wake comes; agent: the folder of the agent it names.</summary>
        private static void WriteLoad(string campaign, string agent, DateTime at)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LoadsFile(campaign)));
            File.AppendAllText(LoadsFile(campaign), new JsonObject { ["load_id"] = "L9", ["agents"] = new JsonArray(new JsonObject { ["realm"] = "orcs", ["workspace"] = agent, ["mode"] = "live" }) }.ToJsonString() + "\n");
            File.SetLastWriteTimeUtc(LoadsFile(campaign), at);
        }

        private static string[] OrderFiles(RefusedRealm b) => Directory.GetFiles(Path.Combine(b.Channel, "orders"), "poke-*.json").Select(Path.GetFileName).ToArray();

        /// <summary>The game writes poke #n and not its details: poke.json stays what it is.</summary>
        private static void PokeWithout(RefusedRealm b, int n)
        {
            b.Now = n;
            string date = "Summer 1, 1087, " + n.ToString("00", System.Globalization.CultureInfo.InvariantCulture) + ":00";
            File.WriteAllText(Path.Combine(b.Channel, "poke.txt"), "POKE #" + n + ", " + date + "\nAnswer.\n\nWHY YOU ARE ASKED NOW\n- Lasgalor is quiet.\n");
            File.AppendAllText(Path.Combine(b.Channel, "pokes.log"), "#" + n + " | " + date + " | news\n");
        }

        /// <summary>
        /// A wake whose own details never come (poke.txt written, poke.json refused to the game): it waited for the game's next one. After a minute it is answered with those of the wake
        /// before, when that one was of the campaign up and nothing was loaded since. And a memory with a value nobody writes ends no war room.
        /// </summary>
        private static void WakeWithoutDetails(string root)
        {
            int unsure = Room.UnsureMs;
            Room.UnsureMs = 400;
            try
            {
                try { Directory.Delete(Path.Combine(Room.RootOverride, "data"), true); } catch (DirectoryNotFoundException) { }
                foreach (bool continuous in new[] { true, false })
                {
                    var b = new RefusedRealm(root, "details" + (continuous ? "" : "-older"), continuous);
                    if (!continuous) b.C.Council = false;
                    using var stop = new CancellationTokenSource();
                    Task run = Task.Run(() => continuous ? b.Room.RunContinuous(stop.Token) : b.Room.Run(stop.Token));
                    b.Poke(1, 1001);
                    b.Answered(1, run);
                    PokeWithout(b, 2);
                    bool answered = b.Answered(2, run) && JsonOf(b.Orders("poke-2.json")) != null;
                    int calls = b.Prompts.Count;
                    // the same with a load since: what that load took back is not known yet, so it waits
                    WriteLoad("cr", b.C.AgentDir, DateTime.UtcNow.AddMinutes(20));
                    PokeWithout(b, 3);
                    Thread.Sleep(1500);
                    bool waits = b.Prompts.Count == calls;
                    StopRoom(stop, run);
                    File.Delete(LoadsFile("cr"));
                    Check(answered && calls == 2 && waits && LogOf(b.Logs).Contains("#2: poke.json still tells of #1, so it is answered with the hour and the load of that one"),
                          "another campaign loaded: a wake whose own details never come is answered after a while in the campaign up" + (continuous ? "" : ", by the war room that keeps no conversation too") + ", but not when a save was loaded since (answered " + answered + ", waited "
                          + waits + ", " + b.Prompts.Count + " calls)");
                }

                // details of another campaign: whose the wake is stays unknown, so it waits
                var o = new RefusedRealm(root, "details-other");
                MakeOther(o);
                using (var stop = new CancellationTokenSource())
                {
                    Task run = Task.Run(() => o.Room.RunContinuous(stop.Token));
                    o.Poke(1, 1001);
                    o.Answered(1, run);
                    File.WriteAllText(Path.Combine(o.Channel, "poke.json"), "{\"number\":2,\"hours\":500,\"date\":\"Summer 1\",\"campaign\":\"cb\",\"realm\":\"orcs\",\"load_id\":\"L9\",\"loaded_at\":500}");
                    PokeWithout(o, 3);
                    Thread.Sleep(1500);
                    int calls = o.Prompts.Count;
                    StopRoom(stop, run);
                    Check(calls == 1 && !run.IsFaulted, "another campaign loaded: a wake whose details still tell of another campaign's waits for as long as they do (" + calls + " calls)");
                }

                RefusedRealm w = WithAPast(root, "details-value", continuous: false);
                File.WriteAllText(w.MemoryFile("state.json"), "{\"last_poke\": \"three\"}");
                using (var stop = new CancellationTokenSource())
                {
                    Task run = Task.Run(() => w.Room.Run(stop.Token));
                    w.Poke(1, 1001);
                    bool said = Until(() => LogOf(w.Logs).Contains("Poke #1: it could not be answered"), run);
                    Thread.Sleep(300);
                    bool on = !run.IsCompleted;
                    StopRoom(stop, run);
                    Check(said && on, "unread memory: a value in it that nobody writes costs the wake, not the war room that keeps no conversation (" + (on ? "it runs on" : Ended(run)) + ")");
                }
            }
            finally { Room.UnsureMs = unsure; }
        }

        /// <summary>An earlier save loaded in the same campaign while the chronicler writes: its pages of days that did not happen went into the memory taken back, and the real days up to them were skipped.</summary>
        private static void ChroniclerCutBack(string root)
        {
            var b = new RefusedRealm(root, "chronicler", files: true);
            b.Poke(1, 1100);
            b.Room.EnsureMemory(b.Room.ReadMetaForTest(-1));
            Memory m = b.Room.Mem;
            var days = new List<List<ChronicleLine>> { new List<ChronicleLine> { new ChronicleLine { Hours = 1050, Date = "Summer 3, 1087, 18:00", Kind = "battle", Text = "Dale fell." } } };
            b.Reply = p => "{\"days\": {\"summer-3\": \"Dale fell.\"}, \"the_war_so_far\": \"Dale is lost.\"}";
            b.Meanwhile = p => m.CutBack(1010);
            bool first = b.Room.WriteChronicle(m, days);
            bool clean = !m.Pages.Keys.Any(k => k.Contains("chronicle")) && double.IsNaN(m.ChronicleThrough()) && !(Room.ReadShared(b.MemoryFile("snapshots.jsonl")) ?? "").Contains("Dale is lost.");
            b.Meanwhile = null;
            bool second = b.Room.WriteChronicle(m, days);
            Check(!first && clean && second && m.Pages.TryGetValue("chronicle/the-war-so-far", out PageRec page) && page.Text == "Dale is lost." && LogOf(b.Logs).Contains("an earlier save was loaded while it wrote"),
                  "another save loaded while the chronicler writes: its pages are thrown away, and it writes on from the days that stand (first " + first + ", clean " + clean + ", then " + second + ")");
        }

        /// <summary>The ticket of Dec 25: another campaign loaded in the same war room. No review, wake or order of one campaign may reach another.</summary>
        private static void OtherCampaignTests(string root)
        {
            try { Directory.Delete(Path.Combine(Room.RootOverride, "data"), true); } catch (DirectoryNotFoundException) { }

            // a review more than 12 hours overdue, and another campaign's first wake: the wake is answered in its own conversation, and the review waits for its own game
            var b = new RefusedRealm(root, "other-review");
            MakeOther(b);
            using (var stop = new CancellationTokenSource())
            {
                Task run = Task.Run(() => b.Room.RunContinuous(stop.Token));
                b.Poke(1, 1001);
                b.Answered(1, run);
                double due = (double?)JsonOf(b.MemoryFile("conversation.json"))?["LastReviewHours"] ?? double.NaN;
                b.Poke(2, 1100, campaign: "cb", load: "L9", loadedAt: 1099);
                b.Answered(2, run);
                string second = b.Prompts.Count > 1 ? b.Prompts[1] : "";
                b.Poke(3, 1101, campaign: "cb", load: "L9", loadedAt: 1099);
                b.Answered(3, run);
                JsonObject first = JsonOf(b.MemoryFile("conversation.json"));
                StopRoom(stop, run);
                Check(due == 1001 && b.Prompts.Count == 3 && !b.Prompts.Any(p => p.Contains("STRATEGY REVIEW,")) && second.Contains("POKE #2") && second.Contains(OtherLesson) && !second.Contains("Plan 1.") && (int?)first?["Messages"] == 1
                      && !OrderFiles(b).Any(f => f.Contains("council")) && (Room.ReadShared(OtherMemory(b, "notes.md")) ?? "").Contains("Plan 3.") && !(Room.ReadShared(b.MemoryFile("notes.md")) ?? "").Contains("Plan 2."),
                      "another campaign loaded: its first wake is answered in its own conversation, and a review of the campaign before, days overdue, does not sit ahead of it (" + b.Prompts.Count + " calls: "
                      + string.Join(" || ", b.Prompts.Select(p => p.Split('\n')[0])) + "; files " + string.Join(", ", OrderFiles(b)) + ")");
            }

            // an answer under way as the other campaign is loaded: not given to it, and its own conversation goes back to the answer before when it is loaded again
            b = new RefusedRealm(root, "other-underway");
            MakeOther(b);
            using (var stop = new CancellationTokenSource())
            {
                RefusedRealm r = b;
                Task run = Task.Run(() => r.Room.RunContinuous(stop.Token));
                b.Poke(1, 1001);
                b.Answered(1, run);
                b.Meanwhile = p => { if (r.Now == 2) r.Poke(3, 500, "First look since the campaign was loaded.", campaign: "cb", load: "L9", loadedAt: 500); };
                b.Poke(2, 1002, "Orc Keep is besieged by Aragorn.");
                b.Answered(3, run);
                b.Meanwhile = null;
                string others = b.Prompts.LastOrDefault() ?? "";
                bool notGiven = JsonOf(b.Orders("poke-2.json")) == null;
                b.Poke(4, 1002, "First look since the campaign was loaded.", load: "L3", loadedAt: 1001.5, before: "[{\"load\": \"L1\", \"until\": 1001.5}]");
                b.Answered(4, run);
                StopRoom(stop, run);
                string back = b.Prompts.LastOrDefault() ?? "", log = LogOf(b.Logs);
                Check(notGiven && log.Contains("Wake #2: NO ANSWER (the game has loaded another campaign (cb) since") && !(Room.ReadShared(b.MemoryFile("notes.md")) ?? "").Contains("Plan 2.")
                      && JsonOf(b.Orders("poke-3.json")) != null && others.Contains(OtherLesson) && !others.Contains("wake #2") && !others.Contains("never reached"),
                      "another campaign loaded: an answer that was under way is not given to it, nor kept in the notes, and its agent hears nothing of it (given: " + !notGiven + ")");
                Check(back.Contains("THE GAME WAS LOADED") && back.Contains("just after your answer of Summer 1, 1087, 01:00") && back.Contains("POKE #4") && !back.Contains(OtherLesson) && JsonOf(b.Orders("poke-4.json")) != null,
                      "another campaign loaded: and loaded again, the first one's conversation goes on from the answer before (" + back.Split('\n')[0] + ")");
            }

            // what the war room itself held of the first campaign: a big event's review, what was not told yet, refusals, lords ordered
            b = new RefusedRealm(root, "other-held");
            MakeOther(b);
            b.Poke(1, 1001);
            b.Room.Wake(1, "Summer 1", b.Text);
            b.Room.WantReview("Orc Keep is besieged by Aragorn");
            b.Room.NotePoke(new PokeMeta { Number = 2, Hours = 1002, Campaign = "cr", SinceLast = new List<string> { "Orc Keep was lost to Aragorn." } });
            File.WriteAllText(Path.Combine(b.Channel, "receipts.log"), "20:10:00  poke #1, poke-1.json order 1 (lord_lek hold): REFUSED. he is in a battle.\n");
            b.Room.NoteOrderedForTest((JsonObject)JsonNode.Parse("{\"orders\": [{\"lord\": \"lord_lek\", \"do\": \"hold\"}]}"), 1001);
            File.WriteAllText(Path.Combine(b.Channel, "clock.txt"), "9999\nWinter 9, 1099, 15:00");   // the old game's last hour
            b.Poke(3, 1003, campaign: "cb", load: "L9", loadedAt: 1003);
            b.Room.Wake(3, "Summer 1", b.Text);
            b.Room.ReadClock();
            string told = b.Prompts.LastOrDefault() ?? "";
            string dueNow = b.Room.ReviewDue(1003);
            Check(!told.Contains("Orc Keep") && !told.Contains("he is in a battle") && told.Contains(OtherLesson) && dueNow == null && b.Room.CouncilHoursNow == 1003 && !((System.Collections.IDictionary)FieldOf(b.Room, "_orderedAt")).Contains("lord_lek"),
                  "another campaign loaded: nothing the war room held of the one before is told or asked in it (a review due there: " + (dueNow ?? "none") + ")");

            // before the new campaign's first wake: the load is written down, and nothing of the campaign before begins, is given, or is answered
            b = new RefusedRealm(root, "other-load");
            b.Poke(1, 1001);
            b.Room.Wake(1, "Summer 1", b.Text);
            b.Room.TalkNow.NextReviewHours = 1001;
            double before = b.Room.NextReviewAt();
            WriteLoad("cb", Path.Combine(root, "somebody-else"), DateTime.UtcNow.AddMinutes(20));
            string elsewhere = b.Room.OtherCampaign(true);
            WriteLoad("cb", b.C.AgentDir + "\\", DateTime.UtcNow.AddMinutes(40));
            string other = b.Room.OtherCampaign(true);
            double after = b.Room.NextReviewAt();
            int calls = b.Prompts.Count;
            bool sat = b.Room.Review("the hour you set for it has come");
            using (var stop = new CancellationTokenSource())
            {
                Task run = Task.Run(() => b.Room.RunContinuous(stop.Token));
                Until(() => LogOf(b.Logs).Contains("Waiting for the next wake"), run);
                // a wake of the old game's, still unanswered
                File.SetLastWriteTimeUtc(LoadsFile("cb"), DateTime.UtcNow.AddHours(1));
                b.Poke(2, 1002);
                Until(() => LogOf(b.Logs).Contains("Wake #2: passed by") || b.Prompts.Count > calls, run);
                bool quiet = b.Prompts.Count == calls;
                b.Poke(3, 500, "First look since the campaign was loaded.", campaign: "cb", load: "L9", loadedAt: 500);
                File.SetLastWriteTimeUtc(Path.Combine(b.Channel, "poke.json"), DateTime.UtcNow.AddHours(2));   // as a wake that comes after the load
                bool goesOn = b.Answered(3, run) && JsonOf(b.Orders("poke-3.json")) != null;
                StopRoom(stop, run);
                Check(before == 1001 && elsewhere == null && other == "cb" && double.IsNaN(after) && !sat && quiet && goesOn && JsonOf(b.Orders("poke-2.json")) == null && b.Prompts.Count == calls + 1,
                      "another campaign loaded, its first wake still to come: no review, wake or answer of the one before (" + (other ?? "not seen") + ", passed by " + quiet + ", then answered " + goesOn + "); a load this agent has no part in counts for nothing");
            }
            // an answer under way as that load is written down
            b = new RefusedRealm(root, "other-load-underway");
            File.Delete(LoadsFile("cb"));
            b.Poke(1, 1001);
            b.Meanwhile = p => WriteLoad("cb", b.C.AgentDir, DateTime.UtcNow.AddMinutes(20));
            b.Room.Wake(1, "Summer 1", b.Text);
            Check(b.Prompts.Count == 1 && JsonOf(b.Orders("poke-1.json")) == null && LogOf(b.Logs).Contains("the game has loaded another campaign (cb) since"), "another campaign loaded while an answer is under way, its first wake still to come: the answer is not given (" + string.Join(", ", OrderFiles(b)) + ")");
            File.Delete(LoadsFile("cb"));

            // a wake whose poke.json cannot be read yet: it waits, and is not taken for a campaign without a name, or the one before
            b = new RefusedRealm(root, "other-unknown");
            MakeOther(b);
            using (var stop = new CancellationTokenSource())
            {
                Task run = Task.Run(() => b.Room.RunContinuous(stop.Token));
                b.Poke(1, 1001);
                b.Answered(1, run);
                int asked;
                string poke = Path.Combine(b.Channel, "poke.json"), was = File.ReadAllText(poke);
                b.Room.LastAnsweredForTest = 2;
                b.Poke(2, 500, campaign: "cb", load: "L9", loadedAt: 500);
                using (Shut(poke))
                {
                    b.Room.LastAnsweredForTest = 1;
                    Until(() => LogOf(b.Logs).Contains("Wake #2: it waits, since poke.json cannot be read") || b.Prompts.Count > 1, run);
                    asked = b.Prompts.Count;
                }
                bool answered = b.Answered(2, run) && JsonOf(b.Orders("poke-2.json")) != null;
                StopRoom(stop, run);
                string p2 = b.Prompts.LastOrDefault() ?? "";
                Check(asked == 1 && answered && p2.Contains(OtherLesson) && !p2.Contains("Plan 1.") && !Directory.Exists(Path.Combine(b.C.MemoryDir, "unknown")),
                      "another campaign loaded: a wake whose campaign cannot be read waits until it can, and goes to no other campaign's conversation (" + (asked - 1) + " calls meanwhile, answered " + answered + ")");
            }

            // a memory let go while its files were held is not lost with it
            b = new RefusedRealm(root, "other-unsaved");
            MakeOther(b);
            b.Poke(1, 1001);
            b.Room.Wake(1, "Summer 1", b.Text);
            using (HoldOpen(b.MemoryFile("notes.md")))
            {
                b.Poke(2, 1002);
                b.Room.Wake(2, "Summer 1", b.Text);
                b.Poke(3, 500, campaign: "cb", load: "L9", loadedAt: 500);
                b.Room.Wake(3, "Summer 1", b.Text);
            }
            SetField(b.Room, "_savedAgain", DateTime.MinValue);
            typeof(Room).GetMethod("SaveAgain", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(b.Room, null);
            string kept = Room.ReadShared(b.MemoryFile("notes.md")) ?? "";
            Check(kept.Contains("Plan 2.") && (Room.ReadShared(OtherMemory(b, "notes.md")) ?? "").Contains("Plan 3."), "another campaign loaded while the memory of the one before could not be written: it is written once it can be (" + kept.Replace("\n", " ") + ")");

            // the war room that keeps no conversation: a council that sat as the other campaign was taken up
            b = new RefusedRealm(root, "other-council", continuous: false);
            MakeOther(b);
            b.Poke(1, 1001);
            b.Room.EnsureMemory(b.Room.ReadMetaForTest(-1));
            RefusedRealm c = b;
            b.Meanwhile = p => { c.Poke(2, 500, campaign: "cb", load: "L9", loadedAt: 500); c.Room.EnsureMemory(c.Room.ReadMetaForTest(-1)); };
            b.Reply = p => "{\"poke\": 1, \"plan\": \"The old council's.\", \"orders\": [{\"lord\": \"lord_lek\", \"do\": \"hold\"}]}";
            bool held = b.Room.SitCouncil("a test");
            Check(!held && b.Prompts.Count == 1 && OrderFiles(b).Length == 0 && !(Room.ReadShared(OtherMemory(b, "notes.md")) ?? "").Contains("The old council's") && b.Room.CouncilDue(500) == "no council has sat yet in this run of the war room",
                  "another campaign loaded while a council sat: its orders are not given, its plan goes into no other notes, and the new campaign's councils begin anew (" + string.Join(", ", OrderFiles(b)) + ")");
        }
    }
}
