using System.Text.Json.Nodes;

namespace BannerlordAgents.WarRoom
{
    internal static partial class SelfTest
    {
        /// <summary>A file no other program can even read (a virus check or a backup at its worst).</summary>
        private static FileStream Shut(string path) => new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        private const string UnreadLesson = "Never fight Aragorn alone.", UnreadHandover = "HANDOVER, Orcs, Summer 1. We hold the pass.";

        /// <summary>A realm with a past: a plan and a lesson in its notes, and a handover as its story, whose conversation it ended.</summary>
        private static RefusedRealm WithAPast(string root, string name, bool continuous = true)
        {
            var b = new RefusedRealm(root, name, continuous);
            if (!continuous) b.C.Council = false;   // its council sits on its own, beside the pokes counted here
            string dir = Path.Combine(b.C.MemoryDir, "cr");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "notes.md"), Memory.Compose("Hold the pass.", new List<KeyValuePair<string, string>>(), new List<string> { UnreadLesson }));
            File.WriteAllText(Path.Combine(dir, "story.md"), UnreadHandover);
            File.WriteAllText(Path.Combine(dir, "state.json"), "{\"campaign\": \"cr\", \"story_hours\": 1000, \"story_date\": \"Summer 1\", \"last_hours\": 1000, \"last_poke\": 0, \"load_id\": \"L1\"}");
            return b;
        }

        /// <summary>
        /// The ticket of Dec 25: notes.md or story.md that cannot be read as a war room starts, at its first wake, or later. They counted as empty, and the next save wrote that over them.
        /// </summary>
        private static void UnreadMemory(string root)
        {
            int again = Room.ReadAgainMs;
            Room.ReadAgainMs = 300;
            try
            {
                foreach (bool continuous in new[] { true, false })
                    foreach (string file in new[] { "notes.md", "story.md", "pages.json", "state.json" })
                    {
                        RefusedRealm b = WithAPast(root, "unread-" + Path.GetFileNameWithoutExtension(file) + (continuous ? "" : "-older"), continuous);
                        if (!File.Exists(b.MemoryFile(file))) File.WriteAllText(b.MemoryFile(file), "{\"plan/front-south\": {\"text\": \"Hold Dale.\"}}");
                        string was = File.ReadAllText(b.MemoryFile(file)), what = continuous ? "Wake" : "Poke";
                        using var stop = new CancellationTokenSource();
                        Task run;
                        bool told, still;
                        int asked;
                        using (Shut(b.MemoryFile(file)))
                        {
                            run = Task.Run(() => continuous ? b.Room.RunContinuous(stop.Token) : b.Room.Run(stop.Token));
                            b.Poke(1, 1001);
                            told = Until(() => LogOf(b.Logs).Contains(what + " #1: it could not be taken up yet"), run);
                            b.Poke(2, 1002);
                            still = Until(() => LogOf(b.Logs).Contains(what + " #2: it could not be taken up yet"), run);
                            asked = b.Prompts.Count;
                        }
                        bool answered = Until(() => JsonOf(b.Orders("poke-2.json")) != null && System.Text.RegularExpressions.Regex.IsMatch(LogOf(b.Logs), what + " #2( \\(a new conversation\\))?: 1 order"), run);
                        string prompt = b.Prompts.LastOrDefault() ?? "", notes = Room.ReadShared(b.MemoryFile("notes.md")) ?? "", story = Room.ReadShared(b.MemoryFile("story.md")) ?? "", log = LogOf(b.Logs);
                        StopRoom(stop, run);
                        Check(told && still && asked == 0 && answered && b.Prompts.Count == 1 && prompt.Contains(UnreadLesson) && prompt.Contains(UnreadHandover) && notes.Contains(UnreadLesson) && notes.Contains("Plan 2.") && story == UnreadHandover
                              && log.Contains("THE AGENT IS NOT ASKED") && log.Contains("The campaign's memory can be read now.") && (file != "pages.json" || (Room.ReadShared(b.MemoryFile(file)) ?? "").Contains("Hold Dale.")),
                              "unread memory: a " + (continuous ? "realm's war room" : "war room that keeps no conversation") + " whose " + file + " cannot be read asks for nothing, says so, writes nothing over it, and answers the newest wake with the whole memory once it can (told "
                              + told + ", " + asked + " calls meanwhile, answered " + answered + ", " + was.Length + " characters before; " + b.Prompts.Count + " calls)");
                    }

                // later on: a load, whose copies of the notes cannot be read
                RefusedRealm r = WithAPast(root, "unread-load");
                using (var stop = new CancellationTokenSource())
                {
                    Task run = Task.Run(() => r.Room.RunContinuous(stop.Token));
                    r.Poke(1, 1001);
                    r.Answered(1, run);
                    r.Poke(2, 1020);
                    r.Answered(2, run);
                    bool told;
                    int asked = r.Prompts.Count;
                    using (Shut(r.MemoryFile("snapshots.jsonl")))
                    {
                        r.Poke(3, 1002, "First look since the campaign was loaded.", load: "L2", loadedAt: 1001.5, before: "[{\"load\": \"L1\", \"until\": 1001.5}]");
                        told = Until(() => LogOf(r.Logs).Contains("Wake #3: it could not be taken up yet"), run);
                        asked = r.Prompts.Count - asked;
                    }
                    bool answered = Until(() => JsonOf(r.Orders("poke-3.json")) != null, run) && r.Answered(3, run);
                    string prompt = r.Prompts.LastOrDefault() ?? "";
                    StopRoom(stop, run);
                    Check(told && asked == 0 && answered && prompt.Contains("THE GAME WAS LOADED FROM AN EARLIER SAVE") && r.Prompts.Count == 3 && (Room.ReadShared(r.MemoryFile("notes.md")) ?? "").Contains(UnreadLesson),
                          "unread memory: a load whose copies of the notes cannot be read waits too, and its first wake is not lost (told " + told + ", answered " + answered + ")");
                }
            }
            finally { Room.ReadAgainMs = again; }
        }

        /// <summary>
        /// Files a power cut left blank or full of zeros (Dec 25): they read without an error, so they counted as what the memory held. They are set aside, and what the last copy of the
        /// memory's own days holds is taken. An empty story that never was one stays what it is.
        /// </summary>
        private static void UnreadBlank(string root)
        {
            RefusedRealm b = WithAPast(root, "unread-blank");
            var said = new List<string>();
            Memory m = Memory.Open(b.C, "cr", said.Add);
            m.LoadId = "L1";
            m.LastHours = 1010;
            m.Pages["plan/front-south"] = new PageRec { Text = "Hold Dale.", By = "you" };
            m.SetStory("The war so far.", 1005, "Summer 1", m.Generation);
            m.Save();
            m.Snapshot(1010, "Summer 1", 3, "answer");
            // a later copy, of days another load of the game lived through
            File.AppendAllText(b.MemoryFile("snapshots.jsonl"), new JsonObject { ["hours"] = 1050, ["date"] = "Summer 3", ["load"] = "L7", ["notes"] = "# Undone.", ["story"] = "Undone.", ["story_hours"] = 1050 }.ToJsonString() + "\n");
            var files = new[] { "notes.md", "story.md", "pages.json", "state.json" }.ToDictionary(f => f, f => File.ReadAllText(b.MemoryFile(f)));
            Action<string> say = Disk.Say;
            var log = new List<string>();
            Disk.Say = log.Add;
            try
            {
                foreach (string held in new[] { "", "\0" })
                    foreach (string file in new[] { "notes.md", "story.md", "pages.json", "all" })
                    {
                        foreach (KeyValuePair<string, string> f in files) File.WriteAllText(b.MemoryFile(f.Key), file == "all" || file == f.Key ? string.Concat(Enumerable.Repeat(held, f.Value.Length)) : f.Value);
                        foreach (string f in Directory.GetFiles(m.Dir, "*.unreadable-*")) File.Delete(f);
                        log.Clear();
                        Memory r = Memory.Open(b.C, "cr", said.Add);
                        int aside = Directory.GetFiles(r.Dir, "*.unreadable-*").Length;
                        bool written = File.ReadAllText(b.MemoryFile("notes.md")).Contains(UnreadLesson) && File.ReadAllText(b.MemoryFile("story.md")).Length > 0 && File.ReadAllText(b.MemoryFile("pages.json")).Contains("Hold Dale.");
                        // with state.json gone too nothing says which load's days it holds, so the last copy of all is taken; the load that follows a power cut then takes the right one
                        bool right = file != "all" ? r.Notes.Contains(UnreadLesson) && r.Story == "The war so far." && r.StoryHours == 1005 && r.Pages.ContainsKey("plan/front-south") && r.LoadId == "L1" && written
                                                   : r.Story == "Undone." && r.LoadId == "";
                        Check(right && aside == (file == "all" ? 4 : 1) && log.Count(l => l.Contains("its last copy")) == (file == "all" ? 2 : 1),
                              "unread memory: " + (file == "all" ? "every file" : file) + " " + (held == "" ? "blank" : "full of zeros") + " is set aside and taken from the last copy (" + aside + " aside; notes " + r.Notes.Length + ", story " + r.Story.Length + ", " + r.Pages.Count + " pages; "
                              + string.Join(" / ", log) + ")");
                    }

                foreach (KeyValuePair<string, string> f in files) File.WriteAllText(b.MemoryFile(f.Key), f.Value);
                foreach (string f in Directory.GetFiles(m.Dir, "*.unreadable-*")) File.Delete(f);
                Memory none = Memory.Open(b.C, "no-story", said.Add);
                none = Memory.Open(b.C, "no-story", said.Add);
                bool quiet = none.Story == "" && Directory.GetFiles(none.Dir, "*.unreadable-*").Length == 0;
                File.WriteAllText(Path.Combine(none.Dir, "notes.md"), "");
                File.Delete(Path.Combine(none.Dir, "snapshots.jsonl"));
                none = Memory.Open(b.C, "no-story", said.Add);
                Check(quiet && none.Notes.Contains("(not set yet)") && Directory.GetFiles(none.Dir, "notes.md.unreadable-*").Length == 1, "unread memory: a story not begun yet is nothing lost, and blank notes with no copy anywhere begin anew");
            }
            finally { Disk.Say = say; }
        }

        /// <summary>One file at a time: a moment's refusal is waited out, a file that is not there is a new start, and nothing is written over what could not be read.</summary>
        private static void UnreadFiles(string root)
        {
            RefusedRealm b = WithAPast(root, "unread-files");
            var said = new List<string>();
            LetGoAfter(2, Shut(b.MemoryFile("notes.md")), Shut(b.MemoryFile("story.md")));
            string broke = null;
            Memory m = null;
            try { m = Memory.Open(b.C, "cr", said.Add); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { broke = e.Message; }
            Check(m != null && m.Notes.Contains(UnreadLesson) && m.Story == UnreadHandover, "unread memory: notes and a story refused for a moment are read all the same (" + (broke ?? "read") + ")");

            Memory none = Memory.Open(b.C, "brand-new", said.Add);
            File.Delete(b.MemoryFile("notes.md"));
            Memory without = Memory.Open(b.C, "cr", said.Add);
            Check(none.Notes.Contains("(not set yet)") && none.Story == "" && File.Exists(Path.Combine(none.Dir, "notes.md")) && without.Notes.Contains("(not set yet)") && without.Story == UnreadHandover
                  && File.ReadAllText(b.MemoryFile("story.md")) == UnreadHandover, "unread memory: a file that is not there at all is a new start, as before; a story whose notes are gone stays");

            // cut short: no waiting mends it, so what it held is kept beside it
            File.WriteAllText(b.MemoryFile("pages.json"), "{\"plan/front-south\": {\"text\": \"Hold Da");
            var log = new List<string>();
            Action<string> say = Disk.Say;
            Disk.Say = log.Add;
            Memory cut = Memory.Open(b.C, "cr", said.Add);
            cut.Save();
            Disk.Say = say;
            string aside = Directory.GetFiles(cut.Dir, "pages.json.unreadable-*").FirstOrDefault();
            Check(cut.Pages.Count == 0 && aside != null && File.ReadAllText(aside).Contains("Hold Da") && log.Any(l => l.Contains("pages.json cannot be understood")),
                  "unread memory: a file cut short, which no waiting mends, is kept beside before anything is written in its place (" + (aside == null ? "nothing kept" : Path.GetFileName(aside)) + ")");

            // the lords left to the game's AI, and what was measured of the enemy
            RefusedRealm r = WithAPast(root, "unread-marks");
            File.WriteAllText(r.MemoryFile("left-to-ai.json"), "[{\"Id\": \"lord_ug\", \"Name\": \"Ugluk\", \"Until\": \"hours\", \"UntilHours\": 1100, \"SetHours\": 1000}]");
            r.Poke(1, 1001);
            r.Reply = p => "{\"poke\": 1, \"orders\": [], \"leave_to_ai\": [{\"lord\": \"lord_lek\", \"until\": 24}]}";
            broke = null;
            using (Shut(r.MemoryFile("left-to-ai.json")))
                try { r.Room.Wake(1, "Summer 1", r.Text); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { broke = e.Message; }
            int asked = r.Prompts.Count;
            r.Room.Wake(1, "Summer 1", r.Text);
            string marks = File.ReadAllText(r.MemoryFile("left-to-ai.json"));
            Check(broke != null && asked == 0 && marks.Contains("lord_ug") && marks.Contains("lord_lek"), "unread memory: nor are the lords left to the game's AI forgotten when their list cannot be read (" + asked + " calls meanwhile; " + marks.Replace("\r", "").Replace("\n", " ") + ")");

            string edge = r.MemoryFile("enemy-edge.json");
            const string Kept = "{\"battles\": {\"old\": {\"realm\": \"Dol Guldur\", \"hit\": 1.4, \"hours\": 5, \"started\": 900}}}";
            File.WriteAllText(edge, Kept);
            var view = (JsonObject)JsonNode.Parse("{\"hours\": 1001, \"seen\": [{\"id\": \"p1\", \"lord\": \"lord_lg\", \"faction_name\": \"Dol Guldur\", \"relation\": \"enemy\", \"men\": 100}], \"battles\": [{\"key\": \"new\", \"started\": 1000, \"them\": {\"parties\": [\"p1\"]}, \"measured\": {\"hit_them\": 1.2, \"hours\": 4}}]}");
            broke = null;
            using (Shut(edge))
                try { RouteTool.RecordEdge(edge, view); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { broke = e.Message; }
            bool left = File.ReadAllText(edge) == Kept;
            LetGoAfter(1, Shut(edge));   // and for a moment only: read when it can be, never written anew over what was not read
            RouteTool.RecordEdge(edge, view);
            string both = File.ReadAllText(edge);
            Check(broke == null && left && both.Contains("\"old\"") && both.Contains("\"new\""), "unread memory: nor is what was measured of the enemy written over (" + (broke ?? (left ? "left as it was, and added to later" : "written over")) + ")");
        }
    }
}
