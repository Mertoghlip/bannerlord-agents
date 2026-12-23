using System.Text.Json.Nodes;

namespace BannerlordAgents.WarRoom
{
    internal static partial class SelfTest
    {
        /// <summary>
        /// Two close messages and then a load (Dec 23), the war room's side: while the clock stands still the lieutenant is told that its last answer's orders start by themselves and are
        /// not to be given again. A save loaded at that hour carries the conversation on, and those orders never start: the next message must say so, from the module's note, and must
        /// not bring the older word back. No real call.
        /// </summary>
        private static void LieutenantLoadTests(string root)
        {
            string oldRootEnv = Environment.GetEnvironmentVariable("BANNERLORD_AGENTS_ROOT"), oldRoot = Room.RootOverride, oldProjects = PastTalk.ProjectsRoot;
            string dir = Path.Combine(root, "lieutenant-load"), channel = Path.Combine(dir, "warroom");
            Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", Path.Combine(root, "lieutenant-load-data"));
            Room.RootOverride = Path.Combine(root, "lieutenant-load-data");
            PastTalk.ProjectsRoot = Path.Combine(root, "lieutenant-load-projects");
            try
            {
                Directory.CreateDirectory(channel);
                File.WriteAllText(Path.Combine(channel, "report.txt"), "SITUATION AT Summer 4, 1089, 09:00 (refreshed every in-game hour)\n\nYOUR ORDERS IN FORCE\n- none\n");
                File.WriteAllText(Path.Combine(channel, "receipts.log"), "09:00:00  order ended: an older order ended.\n");
                var room = new LieutenantRoom(new Config { AgentDir = dir, Channel = "warroom", MemoryMode = "continuous" }, Path.Combine(dir, "logs"));
                var prompts = new List<string>();
                Action meanwhile = null;
                string answer = "{\"say\": \"They march.\", \"carry_out\": true, \"orders\": [{\"lord\": \"lord_M6_5\", \"do\": \"besiege\", \"at\": \"castle_S5\"}]}";
                Claude.Fake = (prompt, session) =>
                {
                    prompts.Add(prompt);
                    // Claude Code's own record of the conversation, without which the war room begins a new one
                    Directory.CreateDirectory(KeptTalk.ProjectFolder(channel));
                    File.AppendAllText(Path.Combine(KeptTalk.ProjectFolder(channel), session + ".jsonl"), "{\"type\":\"assistant\"}\n");
                    meanwhile?.Invoke();
                    meanwhile = null;
                    return new CallResult { Ok = true, Text = answer, Raw = "{\"type\":\"assistant\"}", LastUuid = "m" + prompts.Count, LastContext = 1000 };
                };
                void Write(int n, string said, string load, int taken, string[] earlier, string[] notes) => File.WriteAllText(Path.Combine(channel, "chat.json"), new JsonObject
                {
                    ["number"] = n, ["said"] = said, ["earlier"] = new JsonArray(earlier.Select(e => (JsonNode)e).ToArray()), ["notes"] = new JsonArray(notes.Select(e => (JsonNode)e).ToArray()), ["hours"] = 100,
                    ["loaded_at"] = 100, ["date"] = "Summer 4, 1089, 09:00", ["campaign"] = "camp", ["realm"] = "player", ["load_id"] = load, ["history"] = new JsonArray(), ["history_total"] = 0,
                    ["orders_waiting"] = 0, ["answers_waiting"] = 0, ["answer_taken"] = taken, ["kind"] = "words"
                }.ToJsonString());
                Write(1, "Take Torndal.", "L1", -1, new string[0], new string[0]);
                meanwhile = () => Write(2, "And be quick.", "L1", -1, new[] { "Take Torndal." }, new string[0]);
                room.Answer(LieutenantRoom.ReadChat(channel));
                answer = "{\"say\": \"As you say.\"}";
                room.Answer(LieutenantRoom.ReadChat(channel));
                // the module's words (LieutenantRules.LeftWaiting), as it puts them in "notes" after the load
                const string note = "1 order of your answer to message #1 still waited for the clock when your ruler loaded a save. It belongs to the game he left and will not be carried out here, whatever this conversation says of it.";
                Write(3, "How goes Torndal?", "L2", -1, new string[0], new[] { note });
                room.Answer(LieutenantRoom.ReadChat(channel));
                string after = prompts[prompts.Count - 1];
                Check(prompts.Count == 3 && after.Contains("- " + note) && after.IndexOf(note, StringComparison.Ordinal) < after.IndexOf("How goes Torndal?", StringComparison.Ordinal)
                      && prompts.Skip(1).All(p => !p.Contains("A NEW CONVERSATION WITH YOUR RULER BEGINS")) && !after.Contains("start by themselves") && !after.Contains("STANDS") && !after.Contains("besiege castle_S5"),
                      "two close messages, then a load at the same hour: the lieutenant hears that the orders will not start here, and nothing tells it any more that they start by themselves");
                Check(after.Contains("THE GAME WAS LOADED AGAIN"), "the conversation that gave those orders carries on over such a load");
                LoadNoteOnceTests(root);
            }
            finally
            {
                Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", oldRootEnv);
                Room.RootOverride = oldRoot;
                PastTalk.ProjectsRoot = oldProjects;
                Claude.Fake = null;
            }
        }

        /// <summary>
        /// What a load leaves to tell goes with every message until the game has taken an answer to one that carried it. So a message sent while the lieutenant answers "give them again"
        /// carries it too, and told twice the second telling asks for the same gifts once more: what an answered message carried is left out, and only that.
        /// </summary>
        private static void LoadNoteOnceTests(string root)
        {
            const string note = "Your ruler loaded a save while you were still answering message #0.", newer = "The ruler declined your proposal of message #1 with the button; nothing was given.";
            // what the game adds to a message after such a load
            void Carry(OverlapBench b, params string[] notes)
            {
                JsonObject chat = LieutenantRoom.ReadChat(b.Channel);
                chat["not_in_save"] = new JsonObject { ["save"] = "TEST A", ["orders"] = 2, ["answers"] = 1 };
                chat["notes"] = new JsonArray(notes.Select(x => (JsonNode)x).ToArray());
                File.WriteAllText(Path.Combine(b.Channel, "chat.json"), chat.ToJsonString());
            }
            var bench = new OverlapBench(root, "note-once");
            bench.Write(1, "Give them again.", taken: -1);
            Carry(bench, note);
            string first = bench.Answer(OverlapGifts, () => { bench.Write(2, "And Elrohir?", earlier: new[] { "Give them again." }, taken: -1); Carry(bench, note, newer); });
            string second = bench.Answer(OverlapTalk);
            Check(first.Contains("ORDERS THE SAVE DID NOT HOLD") && first.Contains(note) && second.Contains("Do not give any of these again") && !second.Contains("ORDERS THE SAVE DID NOT HOLD") && !second.Contains(note),
                  "lost orders given again are not asked for a second time by the next message");
            Check(second.Contains(newer), "a note no answered message has carried still comes");

            // three in a row, the game slow to take the first answer: the third still leaves out what the first carried
            bench = new OverlapBench(root, "note-three");
            bench.Write(1, "Give them again.", taken: -1);
            Carry(bench, note);
            bench.Answer(OverlapGifts, () => { bench.Write(2, "And Elrohir?", earlier: new[] { "Give them again." }, taken: -1); Carry(bench, note); });
            bench.Answer(OverlapTalk, () => { bench.Write(3, "Well?", earlier: new[] { "Give them again.", "And Elrohir?" }, taken: -1); Carry(bench, note); });
            string third = bench.Answer(OverlapTalk);
            Check(third.Contains("TO MESSAGE #2, STANDS") && !third.Contains("ORDERS THE SAVE DID NOT HOLD") && !third.Contains(note), "nor by the one after it");

            // a call that failed answered nothing: the next message tells it all, and the game is told that this was no answer
            bench = new OverlapBench(root, "note-failed");
            bench.Write(1, "Give them again.", taken: -1);
            Carry(bench, note);
            bench.Answer("no JSON here", () => { bench.Write(2, "Well?", earlier: new[] { "Give them again." }, taken: -1); Carry(bench, note); });
            string file = File.ReadAllText(Path.Combine(bench.Channel, "orders", "chat-1.json"));
            string again = bench.Answer(OverlapTalk);
            Check(again.Contains("ORDERS THE SAVE DID NOT HOLD") && again.Contains(note), "after a call that failed the next message still tells it");
            Check(JsonNode.Parse(file)["failed"]?.GetValue<bool>() == true && JsonNode.Parse(File.ReadAllText(Path.Combine(bench.Channel, "orders", "chat-2.json")))["failed"] == null, "an answer file says when the call failed, and only then");
        }
    }
}
