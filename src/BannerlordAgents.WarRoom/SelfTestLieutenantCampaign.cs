using System.Globalization;
using System.Text.Json.Nodes;

namespace BannerlordAgents.WarRoom
{
    internal static partial class SelfTest
    {
        private const string FirstGame = "HANDOVER, Summer 3, 1089. Hold the fords of Isen.";

        /// <summary>
        /// The lieutenant's handover belongs to the game its conversation is of (Dec 25): none is asked for while another campaign, or an earlier save, is loaded. An answer that never reached
        /// me is told after a restart too, and a list of handovers that can't be read is never taken for none.
        /// </summary>
        private static void LieutenantCampaignTests(string root)
        {
            string oldRoot = Room.RootOverride, oldProjects = PastTalk.ProjectsRoot;
            int oldWait = LieutenantRoom.ReceiptWaitMs;
            bool? oldGame = Room.GameRunningForTest;
            Room.RootOverride = Path.Combine(root, "lieutenant-campaign-data");
            PastTalk.ProjectsRoot = Path.Combine(root, "lieutenant-campaign-projects");
            LieutenantRoom.ReceiptWaitMs = 100;
            Room.GameRunningForTest = true;
            try
            {
                foreach (Action<string> t in new Action<string>[] { LieutenantOtherGame, LieutenantOtherGameBattle, LieutenantLeftWords, LieutenantLostAnswer, LieutenantUnreadHandovers })
                {
                    NoLoads();
                    try { t(root); }
                    catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Check(false, "the lieutenant's game: " + t.Method.Name + " broke off: " + e.Message); }
                }
            }
            finally
            {
                Room.RootOverride = oldRoot;
                PastTalk.ProjectsRoot = oldProjects;
                LieutenantRoom.ReceiptWaitMs = oldWait;
                Room.GameRunningForTest = oldGame;
                Claude.Fake = null;
            }
        }

        private static void NoLoads() { try { Directory.Delete(Path.Combine(Room.RootOverride, "data"), true); } catch (DirectoryNotFoundException) { } }

        /// <summary>A lieutenant with one answered message in campaign "camp", at hour 100 of load L1; asked for a handover it writes one.</summary>
        private sealed class HandoverBench
        {
            public readonly OverlapBench Bench;
            public readonly string Folder, Memory, Logs;
            public readonly Config C;
            public LieutenantRoom Room => Bench.Room;
            public Talk Talk => Bench.Room.TalkNow;
            /// <summary>How often it was asked for a handover, and the newest one asked for.</summary>
            public int Asked;
            public string Prompt = "";

            public HandoverBench(string root, string name, bool answered = true)
            {
                Bench = new OverlapBench(root, name);
                Folder = Path.GetDirectoryName(Bench.Channel);
                Logs = Path.Combine(Folder, "logs");
                C = (Config)typeof(LieutenantRoom).GetField("_c", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(Bench.Room);
                Memory = Path.Combine(C.MemoryDir, "camp");
                Func<string, string, CallResult> before = Claude.Fake;
                Claude.Fake = (p, s) =>
                {
                    CallResult r = before(p, s);
                    if (!p.StartsWith("WRITE YOUR HANDOVER NOW", StringComparison.Ordinal)) { r.Text = "{\"say\": \"Yes.\"}"; return r; }
                    Asked++;
                    Prompt = p;
                    r.Text = "HANDOVER, Summer 4, 1089. " + string.Join("\n\n", Enumerable.Range(1, 8).Select(i => i + ". " + new string('w', 120)));
                    return r;
                };
                if (!answered) return;
                Write(1, 100);
                Bench.Answer("{\"say\": \"Yes.\"}");
            }

            /// <summary>The ruler's words, as the game writes them, in a game loaded at an hour.</summary>
            public void Write(int n, double hours, string campaign = "camp", string load = "L1", double? loadedAt = null, string before = null) =>
                File.WriteAllText(Path.Combine(Bench.Channel, "chat.json"), new JsonObject
                {
                    ["number"] = n, ["said"] = "Words " + n + ".", ["earlier"] = new JsonArray(), ["hours"] = hours, ["date"] = "Summer 4, 1089, 09:00", ["campaign"] = campaign, ["realm"] = "player", ["load_id"] = load,
                    ["loaded_at"] = loadedAt, ["history"] = new JsonArray(), ["history_total"] = 0, ["kind"] = "words", ["save_history"] = before == null ? null : new JsonObject { ["before"] = JsonNode.Parse(before) }
                }.ToJsonString());

            /// <summary>The game writes a load down so many minutes from now (module: Brain.MarkLoad), with the folder of the agent that plays in it.</summary>
            public void Load(string campaign, double minutes, bool mine = true, string load = "L2", double loadedAt = 500)
            {
                string file = LoadsFile(campaign);
                DateTime at = DateTime.UtcNow.AddMinutes(minutes);
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                File.AppendAllText(file, new JsonObject
                {
                    ["load_id"] = load, ["loaded_at"] = loadedAt, ["wall"] = at.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture),
                    ["agents"] = new JsonArray(new JsonObject { ["realm"] = "orcs", ["workspace"] = Folder + "-orcs" }, new JsonObject { ["realm"] = "player", ["workspace"] = mine ? Folder + "\\" : Folder + "-else" })
                }.ToJsonString() + "\n");
                File.SetLastWriteTimeUtc(file, at);
            }

            public string Handovers => Disk.Read(Path.Combine(Memory, LieutenantRoom.HandoverList)) ?? "";
        }

        private static void LieutenantOtherGame(string root)
        {
            // another campaign loaded, and its report in the channel already
            var b = new HandoverBench(root, "other-campaign");
            b.Load("cb", 1);
            File.WriteAllText(Path.Combine(b.Bench.Channel, "report.txt"), "SITUATION AT Winter 9, 1200, 09:00 (refreshed every in-game hour)\n\nYOUR ORDERS IN FORCE\n- lord_other besieges Bree\n");
            bool first = b.Room.Handover("your ruler's battle has begun", 1);
            Check(!first && b.Asked == 0 && b.Talk.Started && b.Handovers == "" && LogOf(b.Logs).Contains("put off, NOT ASKED for: the game has campaign cb loaded, and this conversation is of campaign camp"),
                  "the lieutenant's game: with another campaign loaded, and no word of mine there yet, the first one's conversation isn't handed over from the new game's report (asked " + b.Asked + " times)");
            b.Load("cb", 2, mine: false, load: "L3");
            bool still = b.Room.Handover("your ruler has closed the game", 1);
            bool unread;
            using (Shut(LoadsFile("cb"))) unread = b.Room.Handover("your ruler has closed the game", 1);
            Check(!still && !unread && b.Asked == 0 && b.Talk.Started && LogOf(b.Logs).Contains("it can't be told which game is loaded"),
                  "the lieutenant's game: nor when a load without it followed (its folder is still the other game's), or when the list of loads can't be read (" + still + ", " + unread + ", asked " + b.Asked + " times)");
            File.AppendAllText(LoadsFile("cb"), "{\"load_id\": \"L4\", \"agen");
            File.SetLastWriteTimeUtc(LoadsFile("cb"), DateTime.UtcNow.AddMinutes(3));
            bool half = b.Room.Handover("your ruler has closed the game", 1);
            b.Load("camp", 4, load: "L5", loadedAt: 100);
            File.WriteAllText(Path.Combine(b.Bench.Channel, "report.txt"), "SITUATION AT Summer 4, 1089, 11:00 (refreshed every in-game hour)\n\nYOUR ORDERS IN FORCE\n- lord_dain defends Erebor\n");
            bool back = b.Room.Handover("your ruler has closed the game", 1);
            Check(!half && back && b.Asked == 1 && b.Prompt.Contains("lord_dain defends Erebor") && !b.Talk.Started && b.Handovers.Contains("Summer 4, 1089, 11:00"),
                  "the lieutenant's game: with its own campaign loaded again, from where the conversation left off, the handover is written as before (" + half + ", " + back + ", asked " + b.Asked + " times)");

            // an earlier save of the same campaign: my next words take the conversation back, so a handover now would be paid for and set aside
            NoLoads();
            b = new HandoverBench(root, "earlier-save");
            b.Load("camp", 1, load: "L2", loadedAt: 60);
            bool early = b.Room.Handover("your ruler's battle has begun", 1);
            Check(!early && b.Asked == 0 && b.Talk.Started && LogOf(b.Logs).Contains("a save of " + Program.When(60) + " was loaded, from before this conversation's last words"),
                  "the lieutenant's game: after an earlier save of the same campaign no handover is asked for either, until my next words take the conversation back (asked " + b.Asked + " times)");

            // what must not stand in its way
            NoLoads();
            b = new HandoverBench(root, "no-other-game");
            b.Load("cb", -60, load: "L0");
            b.Load("cb", 1, mine: false, load: "L3");
            bool written = b.Room.Handover("your ruler's battle has begun", 1);
            Check(written && b.Asked == 1 && !b.Talk.Started, "the lieutenant's game: a load it has no part in, in a campaign where it once played, keeps no handover back (" + written + ")");
        }

        /// <summary>The same as it happens: the war room runs, another campaign is loaded, and a battle of mine begins there before I write.</summary>
        private static void LieutenantOtherGameBattle(string root)
        {
            var b = new HandoverBench(root, "other-battle", answered: false);
            b.C.CompactAtTokens = b.C.CompactAtCloseTokens = 500;
            b.C.CompactGrowthTokens = 0;
            using var stop = new CancellationTokenSource();
            Task run = Task.Run(() => b.Room.Run(stop.Token));
            bool Answered(int n) => Until(() => File.Exists(Path.Combine(b.Bench.Channel, "orders", "chat-" + n + ".json")) && LogOf(b.Logs).Contains("last answered #" + n), run);
            void Battle(int minute) { File.WriteAllText(Path.Combine(b.Bench.Channel, "spare.txt"), "battle"); File.SetLastWriteTimeUtc(Path.Combine(b.Bench.Channel, "spare.txt"), DateTime.UtcNow.AddSeconds(minute)); }
            b.Write(1, 100);
            bool first = Answered(1);
            b.Load("cb", 1, load: "L2", loadedAt: 7);
            Battle(1);
            bool putOff = Until(() => LogOf(b.Logs).Contains("put off, NOT ASKED for: the game has campaign cb loaded"), run);
            int asked = b.Asked;
            // my first words there, written after the load
            b.Write(2, 8, campaign: "cb", load: "L2", loadedAt: 7);
            File.SetLastWriteTimeUtc(Path.Combine(b.Bench.Channel, "chat.json"), DateTime.UtcNow.AddMinutes(2));
            bool second = Answered(2);
            Battle(2);
            bool own = Until(() => LogOf(b.Logs).Contains("Handover written"), run);
            StopRoom(stop, run);
            string list = Path.Combine(b.C.MemoryDir, "cb", LieutenantRoom.HandoverList);
            Check(first && putOff && asked == 0 && second && own && b.Asked == 1 && b.Handovers == "" && File.Exists(list) && (bool?)JsonOf(Path.Combine(b.Memory, "conversation.json"))?["Started"] == true,
                  "the lieutenant's game: a battle of mine in another campaign, before I wrote there, hands nothing over; one after my words there hands over that campaign's own conversation, and the first one's is kept (put off " + putOff
                  + ", asked " + asked + " then " + b.Asked + " times)");
        }

        /// <summary>Words of mine that still wait for an answer when I load another game: no answer to them would count there, and the conversation would keep the other game's report.</summary>
        private static void LieutenantLeftWords(string root)
        {
            var b = new HandoverBench(root, "left-words", answered: false);
            using var stop = new CancellationTokenSource();
            string Chat(int n) => Path.Combine(b.Bench.Channel, "orders", "chat-" + n + ".json");
            // a message sent so many minutes from now
            void Say(int n, double minutes, string campaign = "camp", string load = "L1")
            {
                string file = Path.Combine(b.Bench.Channel, "chat.json");
                b.Write(n, 100, campaign, load, 100);
                File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddMinutes(minutes));
            }
            int Passed(int n) => LogOf(b.Logs).Split("Message #" + n + ": passed by, NOT ANSWERED: ").Length - 1;
            // sent in one campaign, and another one loaded before the war room came to it (as it starts, or once an answer before it is done)
            Say(1, 0);
            b.Load("cb", 1, load: "L2", loadedAt: 7);
            Task run = Task.Run(() => b.Room.Run(stop.Token));
            bool first = Until(() => LogOf(b.Logs).Contains("Waiting for the player's next words (last answered #1"), run);
            Check(first && Passed(1) == 1 && LogOf(b.Logs).Contains("the game has loaded campaign cb since it was sent") && b.Bench.Prompts.Count == 0 && !File.Exists(Chat(1)) && !Directory.Exists(b.Memory),
                  "the lieutenant's game: words still unanswered when another campaign was loaded are passed by, which the log says once: it isn't asked, and nothing goes to the game or into its memory (" + b.Bench.Prompts.Count + " calls)");
            Say(2, 2, "cb", "L2");
            bool there = Until(() => JsonOf(Chat(2)) != null, run);
            // the same campaign, another save of it
            Say(3, 3, "cb", "L2");
            Until(() => JsonOf(Chat(3)) != null, run);
            b.Load("cb", 4, load: "L3", loadedAt: 7);
            Say(4, 3.5, "cb", "L2");
            bool same = Until(() => LogOf(b.Logs).Contains("last answered #4"), run);
            Check(there && same && Passed(2) == 0 && Passed(3) == 0 && Passed(4) == 1 && LogOf(b.Logs).Contains("the game has loaded a save of " + Program.When(7) + " since it was sent") && !File.Exists(Chat(4)) && b.Bench.Prompts.Count == 2,
                  "the lieutenant's game: words said there are answered, and passed by too when a save of the same campaign was loaded since (" + b.Bench.Prompts.Count + " calls)");
            // a load without it leaves my words as they are; so does one that can't be read
            b.Load("cc", 6, mine: false, load: "L4");
            Say(5, 5, "cb", "L3");
            bool without = Until(() => JsonOf(Chat(5)) != null, run);
            bool unread;
            b.Load("cc", 8, load: "L5");
            using (Shut(LoadsFile("cc")))
            {
                Say(6, 7, "cb", "L3");
                unread = Until(() => JsonOf(Chat(6)) != null, run);
            }
            StopRoom(stop, run);
            Check(without && unread && Passed(5) + Passed(6) == 0, "the lieutenant's game: a load it has no part in passes nothing by, and when the list of loads can't be read my words are answered (" + without + ", " + unread + ")");
        }

        private static void LieutenantLostAnswer(string root)
        {
            const string Lost = "YOUR ANSWER TO MESSAGE #2 NEVER REACHED YOUR RULER";
            using (var b = new RefusedLieutenant(root, "lost-restart"))
            {
                b.Say(1);
                using (HoldOpen(b.Chat(2))) b.Say(2);
            }
            using (var b = new RefusedLieutenant(root, "lost-restart"))
            {
                b.Say(3, "Words 2.");
                b.Say(4);
                Check(b.Prompts.Count == 2 && b.Prompts[0].Contains(Lost) && !b.Prompts[0].Contains("A NEW CONVERSATION WITH YOUR RULER BEGINS") && !b.Prompts[1].Contains(Lost),
                      "the lieutenant's game: that an answer of its never reached me is told after its war room was restarted too, and once (" + b.Prompts.Count + " calls)");
            }

            // a handover between: the conversation that wrote it took the answer for given
            var h = new HandoverBench(root, "lost-handover");
            h.Write(2, 110);
            using (HoldOpen(Path.Combine(h.Bench.Channel, "orders", "chat-2.json"))) h.Bench.Answer("{\"say\": \"Yes.\"}");
            bool handed = h.Room.Handover("a test", 2);
            h.Write(3, 120);
            string opening = h.Bench.Answer("{\"say\": \"Yes.\"}");
            Check(handed && opening.StartsWith("A NEW CONVERSATION WITH YOUR RULER BEGINS", StringComparison.Ordinal) && opening.IndexOf("YOUR HANDOVER (written by you", StringComparison.Ordinal) is int at && at > 0 && opening.IndexOf(Lost, StringComparison.Ordinal) > at,
                  "the lieutenant's game: and after a handover, whose writer took that answer for given");

            // it goes with the conversation at a load: back to where it was still untold, and gone with a game that did not happen
            h.Write(4, 125, load: "L2", loadedAt: 112, before: "[{\"load\": \"L1\", \"until\": 112}]");
            string rolled = h.Bench.Answer("{\"say\": \"Yes.\"}");
            h.Write(5, 126, load: "L2", loadedAt: 112);
            using (HoldOpen(Path.Combine(h.Bench.Channel, "orders", "chat-5.json"))) h.Bench.Answer("{\"say\": \"Yes.\"}");
            bool waits = h.Talk.Unsent?.Contains("MESSAGE #5 NEVER REACHED") == true;
            h.Write(6, 60, load: "L3", loadedAt: 50, before: "[{\"load\": \"L1\", \"until\": 50}]");
            string gone = h.Bench.Answer("{\"say\": \"Yes.\"}");
            Check(rolled.Contains(Lost) && waits && !gone.Contains("NEVER REACHED YOUR RULER"),
                  "the lieutenant's game: a load that takes the conversation back takes this with it, and a save from before that answer forgets it (" + rolled.Contains(Lost) + ", " + waits + ", " + gone.Contains("NEVER REACHED YOUR RULER") + ")");
        }

        private static void LieutenantUnreadHandovers(string root)
        {
            string memory = Path.Combine(new Config { AgentDir = Path.Combine(root, "overlap-unread-handovers"), Channel = "warroom" }.MemoryDir, "camp"), list = Path.Combine(memory, LieutenantRoom.HandoverList);
            Directory.CreateDirectory(memory);
            string name = LieutenantRoom.KeepHandover(memory, FirstGame, 90, "Summer 3, 1089, 23:00");
            using (var b = new RefusedLieutenant(root, "unread-handovers"))
            {
                bool told = true;
                int n = 0;
                foreach (string file in new[] { list, Path.Combine(memory, name) })
                    using (Shut(file))
                    {
                        b.Say(++n);
                        told &= Until(() => JsonOf(b.Chat(n)) != null, b.Run) && ((string)JsonOf(b.Chat(n))?["say"] ?? "").StartsWith("(I could not answer that", StringComparison.Ordinal);
                    }
                int asked = b.Prompts.Count;
                b.Say(3, "Words 1.", "Words 2.");
                Check(told && asked == 0 && b.Prompts.Count == 1 && b.Prompts[0].Contains(FirstGame) && !b.Prompts[0].Contains("(No handover yet") && b.Prompts[0].Contains("Words 1."),
                      "the lieutenant's game: a handover, or their list, that can't be read is never taken for none: no conversation begins without it, I'm told so, and my next words begin one with it (" + asked + " calls meanwhile, " + b.Prompts.Count + " in all)");
            }

            // an earlier save loaded while the list can't be read: nothing half done, and the later handover is set aside once it can
            var h = new HandoverBench(root, "unread-void");
            LieutenantRoom.KeepHandover(h.Memory, FirstGame, 90, "Summer 3, 1089, 23:00");
            LieutenantRoom.KeepHandover(h.Memory, "HANDOVER, Summer 4, 1089. The later one.", 99, "Summer 4, 1089, 08:00");
            h.Write(2, 95, load: "L2", loadedAt: 94);
            string broke = null;
            using (Shut(Path.Combine(h.Memory, LieutenantRoom.HandoverList)))
                try { h.Bench.Answer("{\"say\": \"Yes.\"}"); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { broke = e.Message; }
            string load = h.Talk.LoadId;
            string opening = h.Bench.Answer("{\"say\": \"Yes.\"}");
            Check(broke != null && load == "L1" && opening.Contains(FirstGame) && !opening.Contains("The later one.") && h.Handovers.Contains("\"void\":true") && h.Talk.LoadId == "L2",
                  "the lieutenant's game: an earlier save loaded while the list of handovers can't be read is taken up whole with my next words, the later handover set aside (" + (broke ?? "read all the same") + ")");
        }
    }
}
