using System.Text.Json.Nodes;

namespace BannerlordAgents.WarRoom
{
    internal static partial class SelfTest
    {
        private static int CountOf(string text, string what) => System.Text.RegularExpressions.Regex.Matches(text ?? "", System.Text.RegularExpressions.Regex.Escape(what)).Count;

        /// <summary>The rarer cases of a held file (ticket of Dec 25): the conversation's checkpoints and the memory's own files.</summary>
        private static void HeldCheckpoints(string root)
        {
            // a load whose later checkpoints cannot be dropped now
            string dir = Path.Combine(root, "held-rollback");
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, Talk.CheckpointFile);
            var t = new Talk { Path = Path.Combine(dir, "conversation.json"), Started = true, SessionId = "s1" };
            foreach (int n in new[] { 1, 2, 3 }) { t.Tokens = n * 100; t.Unsent = n == 2 ? "Not told yet." : null; t.Save(); t.Checkpoint("u" + n, n * 10, "Day " + n, "L1"); }
            string broke = null, to = "";
            bool back = false;
            int inFile;
            using (HoldOpen(file))
            {
                try { back = t.RollBack(null, 25, out to); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { broke = e.Message; }
                inFile = CountOf(Room.ReadShared(file), "cp_uuid");
            }
            string session = t.SessionId;
            // the next answer's comes after the cut, and a later load finds just those
            t.Checkpoint("u4", 24, "Day 2, later", "L1");
            List<string> now = File.ReadAllLines(file).Where(l => l.Length > 0).ToList();
            Check(broke == null && back && to == "Day 2" && t.Tokens == 200 && t.ForkAt == "u2" && inFile == 3 && now.Count == 3 && now[2].Contains("\"u4\"") && !now.Any(l => l.Contains("\"u3\"")) && Talk.Load(dir).SessionId == session,
                  "held files: a load takes the conversation back though its checkpoints cannot be cut now, and they are cut with the next that can be written (" + (broke ?? to + ", " + now.Count + " lines") + ")");
            Check(t.Unsent == "Not told yet." && t.RollBack(null, 15, out _) && t.Unsent == null, "held files: what was still to be told goes back with the conversation too");

            // a checkpoint refused, and a memory's snapshot: written once the files are free, with no new wake; a load then finds them
            var b = new RefusedRealm(root, "held-checkpoint");
            using (var stop = new CancellationTokenSource())
            {
                Task run = Task.Run(() => b.Room.RunContinuous(stop.Token));
                b.Poke(1, 1001);
                b.Answered(1, run);
                using (HoldOpen(b.MemoryFile(Talk.CheckpointFile)))
                using (HoldOpen(b.MemoryFile("snapshots.jsonl")))
                {
                    b.Poke(2, 1002);
                    b.Answered(2, run);
                }
                bool written = Until(() => (Room.ReadShared(b.MemoryFile(Talk.CheckpointFile)) ?? "").Contains("\"u2\"") && (Room.ReadShared(b.MemoryFile("snapshots.jsonl")) ?? "").Contains("Plan 2."), run);
                b.Poke(3, 1010);
                b.Answered(3, run);
                b.Poke(4, 1003, "First look since the campaign was loaded.", load: "L2", loadedAt: 1002.5, before: "[{\"load\": \"L1\", \"until\": 1002.5}]");
                b.Answered(4, run);
                StopRoom(stop, run);
                string prompt = b.Prompts.LastOrDefault() ?? "";
                Check(written && prompt.Contains("just after your answer of Summer 1, 1087, 02:00") && CountOf(Room.ReadShared(b.MemoryFile(Talk.CheckpointFile)), "\"cp_uuid\":\"u2\"") == 1,
                      "held files: a checkpoint and a snapshot that were refused are written once they can be, and a load goes back to them (" + (written ? prompt.Split('\n')[0] : "not written") + ")");
            }

            // the checkpoints not even readable as an earlier save is loaded: the load waits whole, and is not taken for done
            b = new RefusedRealm(root, "held-load");
            using (var stop = new CancellationTokenSource())
            {
                Task run = Task.Run(() => b.Room.RunContinuous(stop.Token));
                b.Poke(1, 1001);
                b.Answered(1, run);
                b.Poke(2, 1020);
                b.Answered(2, run);
                int calls = b.Prompts.Count;
                bool told;
                using (Shut(b.MemoryFile(Talk.CheckpointFile)))
                {
                    b.Poke(3, 1002, "First look since the campaign was loaded.", load: "L2", loadedAt: 1001.5, before: "[{\"load\": \"L1\", \"until\": 1001.5}]");
                    told = Until(() => LogOf(b.Logs).Contains("Wake #3: it could not") || b.Prompts.Count > calls, run);
                    calls = b.Prompts.Count - calls;
                }
                b.Poke(4, 1003, load: "L2", loadedAt: 1001.5, before: "[{\"load\": \"L1\", \"until\": 1001.5}]");
                bool answered = Until(() => JsonOf(b.Orders("poke-4.json")) != null, run) && b.Answered(4, run);
                StopRoom(stop, run);
                string prompt = b.Prompts.LastOrDefault() ?? "";
                Check(told && calls == 0 && answered && b.Prompts.Skip(2).Any(p => p.Contains("THE GAME WAS LOADED FROM AN EARLIER SAVE") && p.Contains("just after your answer of Summer 1, 1087, 01:00")),
                      "held files: a load whose checkpoints cannot be read is taken up whole once they can be; the conversation never goes on as if nothing had been loaded (" + calls + " calls meanwhile; " + prompt.Split('\n')[0] + ")");
            }
        }

        private static void HeldMemory(string root)
        {
            // one file held: the others are written, and a war room stopped then loses neither them nor its conversation
            foreach (string held in new[] { "notes.md", "story.md", "pages.json" })
            {
                var b = new RefusedRealm(root, "held-" + Path.GetFileNameWithoutExtension(held));
                b.Poke(1, 1001);
                b.Room.Wake(1, "Summer 1", b.Text);
                b.Room.TalkNow.Reset("a test");   // the next wake begins another conversation, of another session
                using (HoldOpen(b.MemoryFile(held)))
                {
                    b.Poke(2, 1002);
                    b.Room.Wake(2, "Summer 1", b.Text);
                    b.Room.Mem.Pages["plan/front-south"] = new PageRec { Text = "Hold Dale.", By = "you" };
                    b.Room.Mem.SetStory("The story now.", 1002, "Summer 1", b.Room.Mem.Generation);
                    b.Room.Mem.Save();
                    b.Room.Mem.Save();
                    string Of(string f) => Room.ReadShared(b.MemoryFile(f)) ?? "";
                    bool notes = Of("notes.md").Contains("Plan 2."), story = Of("story.md").Contains("The story now."), pages = Of("pages.json").Contains("Hold Dale.");
                    double through = (double?)JsonOf(b.MemoryFile("state.json"))?["story_hours"] ?? double.NaN;
                    // a restart now
                    var again = new Room(b.C, b.Logs);
                    int calls = b.Prompts.Count;
                    b.Poke(3, 1003);
                    again.Wake(3, "Summer 1", b.Text);
                    string prompt = b.Prompts.LastOrDefault() ?? "";
                    Check(notes == (held != "notes.md") && story == (held != "story.md") && pages == (held != "pages.json") && double.IsNaN(through) && b.Prompts.Count == calls + 1 && !prompt.Contains("A NEW CONVERSATION"),
                          "held files: with " + held + " held the other files of the memory are written, state.json tells of no more than they hold, and a war room started again carries its conversation on (notes " + notes + ", story " + story + ", pages " + pages
                          + "; " + prompt.Split('\n')[0] + ")");
                }
            }
        }

        /// <summary>What only the war room itself knew was gone at a restart: the note that an answer never reached the game, news of a message broken off, a lost opening review.</summary>
        private static void HeldThroughRestart(string root)
        {
            var b = new RefusedRealm(root, "held-note");
            b.Poke(1, 1001);
            b.Room.Wake(1, "Summer 1", b.Text);
            FileStream held = null;
            b.Meanwhile = p => held ??= HoldOpen(b.Orders("poke-2.json"));
            b.Poke(2, 1002);
            b.Room.Wake(2, "Summer 1", b.Text);
            held?.Dispose();
            b.Meanwhile = null;
            var again = new Room(b.C, b.Logs);
            b.Poke(3, 1003);
            again.Wake(3, "Summer 1", b.Text);
            string third = b.Prompts.LastOrDefault() ?? "";
            again = new Room(b.C, b.Logs);
            b.Poke(4, 1004);
            again.Wake(4, "Summer 1", b.Text);
            string fourth = b.Prompts.LastOrDefault() ?? "";
            Check(third.StartsWith("Your answer to wake #2 never reached the game") && !fourth.Contains("never reached the game"), "held files: that an answer never reached the game is told after a restart too, and once (" + third.Split('\n')[0] + ")");

            // a war room ended in the middle of a call: what its message was to tell is told by the next
            string poke = Path.Combine(b.Channel, "poke.json");
            b.Poke(5, 1005);
            JsonObject meta = JsonOf(poke);
            meta["since_last"] = new JsonArray("Lek was taken prisoner near Dale.");
            File.WriteAllText(poke, meta.ToJsonString());
            b.Meanwhile = p => throw new OperationCanceledException("the war room is ended");
            try { again.Wake(5, "Summer 1", b.Text); } catch (OperationCanceledException) { }
            b.Meanwhile = null;
            again = new Room(b.C, b.Logs);
            b.Poke(6, 1006);
            again.Wake(6, "Summer 1", b.Text);
            string sixth = b.Prompts.LastOrDefault() ?? "";
            b.Poke(7, 1007);
            again.Wake(7, "Summer 1", b.Text);
            Check(sixth.Contains("Lek was taken prisoner near Dale.") && !(b.Prompts.LastOrDefault() ?? "").Contains("Lek was taken"), "held files: so is the news of a message broken off by the war room's end (" + sixth.Split('\n')[0] + ")");

            // an opening review whose answer was lost
            b = new RefusedRealm(root, "held-opening", files: true);
            held = null;
            b.Meanwhile = p => held ??= HoldOpen(b.Orders("poke-1.json"));
            b.Poke(1, 1001, "First look since the campaign was loaded.");
            b.Room.Wake(1, "Summer 1", b.Text);
            held?.Dispose();
            b.Meanwhile = null;
            again = new Room(b.C, b.Logs);
            b.Poke(2, 1002);
            again.Wake(2, "Summer 1", b.Text);
            string due = again.ReviewDue(1002);
            bool sat = due != null && again.Review(due);
            Check(due == Room.OpeningAgainWhy && sat && again.ReviewDue(1003) == null && new Room(b.C, b.Logs).ReviewDue(1003) == null, "held files: a lost opening review sits again after a restart too (due: " + (due ?? "no") + ")");
        }

        /// <summary>The pause after answers lost in a row: over once a test shows the trouble gone, ten minutes at most, and not ended by a test that was wrong.</summary>
        private static void HeldPause(string root)
        {
            int look = Room.PlaceLookMs;
            Room.PlaceLookMs = 100;
            var held = new List<FileStream>();
            try
            {
                var b = new RefusedRealm(root, "held-pause");
                b.Poke(1, 1001);
                b.Room.Wake(1, "Summer 1", b.Text);
                void Lose(bool keep)
                {
                    b.Meanwhile = p => held.AddRange(HoldNames(b, "poke-1-council-"));
                    b.Room.Review("a test");
                    b.Meanwhile = null;
                    if (!keep) Free();
                }
                void Free() { foreach (FileStream f in held) f.Dispose(); held.Clear(); }
                Lose(false);
                Lose(false);
                Lose(true);
                int before = b.Prompts.Count;
                Thread.Sleep(300);
                bool still = !b.Room.MayAsk() && !b.Room.Review("a test") && b.Prompts.Count == before;
                Free();
                bool over = Until(() => b.Room.MayAsk(), null);
                Check(still && over && LogOf(b.Logs).Contains("ASKING AGAIN") && !OrderFiles(b).Any(f => f.EndsWith(".test")) && Directory.GetFiles(Path.Combine(b.Channel, "orders"), "*.test").Length == 0,
                      "held files: the pause after answers lost in a row ends as soon as the last one's file could be put in its place, long before its minute is over (held on " + still + ", over " + over + ")");
                // that test was wrong: the next answer is lost too, so the pauses go by their time from here
                Lose(true);
                Free();
                Thread.Sleep(300);
                bool byTime = !b.Room.MayAsk() && !b.Room.MayAsk();
                var end = (DateTime)FieldOf(b.Room, "_askAgainAt");
                Check(byTime && (end - DateTime.UtcNow).TotalMinutes > 1, "held files: when an answer is lost again after such a test, the next pause runs its time");
                for (int k = 0; k < 6; k++) { SetField(b.Room, "_askAgainAt", DateTime.MinValue); Lose(false); }
                double longest = ((DateTime)FieldOf(b.Room, "_askAgainAt") - DateTime.UtcNow).TotalMinutes;
                SetField(b.Room, "_askAgainAt", DateTime.MinValue);
                bool sat = b.Room.Review("a test");
                Check(longest > 5 && longest <= 10 && sat && b.Room.MayAsk(), "held files: no pause is longer than ten minutes, about four in-game days (" + longest.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " after nine losses)");
            }
            finally
            {
                foreach (FileStream f in held) f.Dispose();
                Room.PlaceLookMs = look;
            }
        }

        /// <summary>The lieutenant's conversation past its ceiling, the list of its handovers held: no handover is paid for that could not be kept.</summary>
        private static void HeldHandoverList(string root)
        {
            var bench = new OverlapBench(root, "held-list");
            string memory = Path.Combine(new Config { AgentDir = Path.GetDirectoryName(bench.Channel), Channel = "warroom" }.MemoryDir, "camp");
            bench.Write(1, "Words 1.");
            bench.Answer("{\"say\": \"Yes.\"}");
            Func<string, string, CallResult> before = Claude.Fake;
            Claude.Fake = (p, s) =>
            {
                CallResult r = before(p, s);
                if (p.Contains("WRITE YOUR HANDOVER NOW")) r.Text = "HANDOVER, Summer 4, 1089. " + string.Join("\n\n", Enumerable.Range(1, 8).Select(i => i + ". " + new string('w', 120)));
                return r;
            };
            int Paid() => bench.Prompts.Count(p => p.Contains("WRITE YOUR HANDOVER NOW"));
            int paid;
            using (HoldOpen(Path.Combine(memory, LieutenantRoom.HandoverList)))
            {
                for (int n = 2; n <= 4; n++)
                {
                    bench.Room.TalkNow.Tokens = 900_000;
                    bench.Write(n, "Words " + n + ".");
                    bench.Answer("{\"say\": \"Yes.\"}");
                }
                paid = Paid();
            }
            bench.Room.TalkNow.Tokens = 900_000;
            bench.Write(5, "Words 5.");
            string next = bench.Answer("{\"say\": \"Yes.\"}");
            Check(paid == 0 && Paid() == 1 && next.Contains("A NEW CONVERSATION WITH YOUR RULER BEGINS"), "held files: with the list of its handovers held, my lieutenant is not asked for one at every message, and writes it once it can be kept (" + paid + " paid for in 3 messages, then " + (Paid() - paid) + ")");
        }
    }
}
