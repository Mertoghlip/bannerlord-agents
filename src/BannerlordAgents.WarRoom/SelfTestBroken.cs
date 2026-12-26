using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;

namespace BannerlordAgents.WarRoom
{
    internal static partial class SelfTest
    {
        /// <summary>
        /// The war room's side of the unit read-answer (orders.unreadable, orders.read-alone, orders.next-unreadable; ontology/contracts/broken-answers.md, "In the war room" and "What the agent is told"):
        /// an order that can't be read gets no map and keeps no other from getting one, an answer with one goes back to be written again as before, and what the game refused reaches the agent.
        /// </summary>
        private static void BrokenAnswersTests(string root)
        {
            const string Siege = "{\"lord\": \"lord_k\", \"do\": \"besiege\", \"at\": \"castle_d\"}", Relief = "{\"lord\": \"lord_a\", \"do\": \"muster_at\", \"at\": \"village_x\", \"then\": {\"do\": \"relieve\", \"at\": \"castle_e\"}}";
            string Picks(string orders)
            {
                try { return string.Join("; ", Room.DecisionPicks((JsonArray)JsonNode.Parse(orders)).Select(p => p.Verb + " " + p.At + " by " + string.Join(",", p.Lords) + (p.After ? " after " + p.FirstDo + " " + p.FirstAt : ""))); }
                catch (Exception e) { return "it ended with " + e.GetType().Name; }
            }
            const string both = "besiege castle_d by lord_k; relieve castle_e by lord_a after muster_at village_x";
            Check(Picks("[" + Siege + ", " + Relief + "]") == both, "orders.read-alone: of two sound orders both are picked for a map, as before: " + Picks("[" + Siege + ", " + Relief + "]"));

            // each would be a decision of its own at castle_z, could it be read
            string[] broken =
            {
                "\"besiege castle_z\"", "7", "null", "true", "[{\"lord\": \"lord_b\", \"do\": \"besiege\", \"at\": \"castle_z\"}]",
                "{\"lord\": \"lord_b\", \"at\": \"castle_z\"}", "{\"lord\": \"lord_b\", \"do\": \"\", \"at\": \"castle_z\"}", "{\"lord\": \"lord_b\", \"do\": null, \"at\": \"castle_z\"}",
                "{\"lord\": \"lord_b\", \"do\": [\"besiege\"], \"at\": \"castle_z\"}", "{\"lord\": \"lord_b\", \"do\": {\"name\": \"besiege\"}, \"at\": \"castle_z\"}",
                "{\"lord\": [\"lord_b\"], \"do\": \"besiege\", \"at\": \"castle_z\"}", "{\"lord\": {\"id\": \"lord_b\"}, \"do\": \"besiege\", \"at\": \"castle_z\"}",
                "{\"lord\": \"lord_b\", \"do\": \"besiege\", \"at\": {\"id\": \"castle_z\"}}", "{\"lord\": \"lord_b\", \"do\": \"besiege\", \"at\": \"castle_z\", \"why\": [\"a\"]}",
                "{\"lord\": \"lord_b\", \"do\": \"besiege\", \"at\": \"castle_z\", \"why\": {\"a\": 1}}", "{\"lord\": \"lord_b\", \"do\": \"besiege\", \"at\": \"castle_z\", \"poke\": \"the last\"}",
                "{\"lord\": \"lord_b\", \"do\": \"besiege\", \"at\": \"castle_z\", \"target\": {\"id\": \"x\"}}", "{\"lord\": \"lord_b\", \"do\": \"besiege\", \"at\": \"castle_z\", \"place\": {\"id\": \"x\"}}",
                "{\"lord\": \"lord_b\", \"do\": \"besiege\", \"at\": \"castle_z\", \"lords\": [\"lord_c\", {\"id\": \"lord_d\"}]}", "{\"lord\": \"lord_b\", \"do\": \"besiege\", \"at\": \"castle_z\", \"places\": [{\"id\": \"x\"}]}",
                "{\"lord\": \"lord_b\", \"do\": \"besiege\", \"at\": [{\"id\": \"castle_z\"}]}", "{\"lord\": \"lord_b\", \"do\": \"besiege\", \"at\": \"castle_z\", \"lords\": 2}", "{\"lord\": \"lord_b\", \"do\": \"besiege\", \"at\": \"castle_z\", \"places\": {\"a\": 1}}",
                "{\"lord\": \"lord_b\", \"do\": \"besiege\", \"at\": \"castle_z\", \"settings\": \"until it falls\"}", "{\"lord\": \"lord_b\", \"do\": \"besiege\", \"at\": \"castle_z\", \"settings\": [1]}",
                "{\"lord\": \"lord_b\", \"do\": \"besiege\", \"at\": \"castle_z\", \"settings\": {\"caution\": \"much\"}}", "{\"lord\": \"lord_b\", \"do\": \"besiege\", \"at\": \"castle_z\", \"lords\": [[\"lord_c\"]]}"
            };
            foreach (string b in broken)
            {
                string first = Picks("[" + b + ", " + Siege + ", " + Relief + "]"), between = Picks("[" + Siege + ", " + b + ", " + Relief + "]"), last = Picks("[" + Siege + ", " + Relief + ", " + b + "]"), alone = Picks("[" + b + "]");
                Check(first == both && between == both && last == both, "orders.read-alone: an order that can't be read takes no map from a sound one [" + b + "]: first " + first + " / between " + between + " / last " + last);
                Check(alone == "", "orders.unreadable: it is no pick itself [" + b + "]: " + alone);
            }
            // a wrong number at the order's top counts as well: such an order gets no map and takes none from a sound one; a remark there doesn't matter, nor a number of another order's
            foreach (string wrong in new[] { "\"much\"", "[1]", "{\"a\": 1}", "true", "\"1,5\"" })
            {
                string b = "{\"lord\": \"lord_b\", \"do\": \"besiege\", \"at\": \"castle_z\", \"storm\": " + wrong + "}";
                string first = Picks("[" + b + ", " + Siege + ", " + Relief + "]"), alone = Picks("[" + b + "]"), next = Picks("[{\"lord\": \"lord_b\", \"do\": \"muster_at\", \"at\": \"village_x\", \"then\": {\"do\": \"relieve\", \"at\": \"castle_z\", \"strike_at\": " + wrong + "}}, " + Siege + "]");
                Check(first == both && alone == "" && next == "besiege castle_d by lord_k", "contract: a wrong number at the order's top: no pick, and it takes no map from a sound one, in a next order too [storm or strike_at " + wrong + "]: " + first + " / alone " + (alone == "" ? "none" : alone) + " / as a next order " + next);
            }
            foreach (string right in new[] { "\"storm\": 2", "\"storm\": \"2\"", "\"storm\": \"\"", "\"strike_at\": \"early\"", "\"remark\": \"3,000\"", "\"comment\": [\"a\"]" })
                Check(Picks("[{\"lord\": \"lord_b\", \"do\": \"besiege\", \"at\": \"castle_z\", " + right + "}]") == "besiege castle_z by lord_b", "contract: a number, one in quotes, an empty text, a remark or a number of another order's at the order's top: it is picked [" + right + "]: " + Picks("[{\"lord\": \"lord_b\", \"do\": \"besiege\", \"at\": \"castle_z\", " + right + "}]"));
            // each of our orders by its own number at the top, those that have no file in the order library too, and then a relief: with a wrong number the whole order can't be read, so nothing of it is picked
            foreach ((string order, string number, bool next) in new[]
            {
                ("\"do\": \"patrol\", \"at\": \"village_x\"", "radius", true), ("\"do\": \"recruit\", \"at\": \"village_x\"", "max_days", true), ("\"do\": \"gather\", \"at\": \"village_x\", \"lords\": [\"lord_c\"]", "wait_hours", true), ("\"do\": \"garrison\", \"at\": \"castle_d\"", "stay_inside", true),
                ("\"do\": \"watch\", \"at\": \"village_x\"", "watch_radius", true), ("\"do\": \"raid\", \"at\": \"village_x\"", "reach_hours", true), ("\"do\": \"screen\", \"at\": \"village_x\"", "reach_hours", true), ("\"do\": \"reserve\", \"target\": \"lord_c\"", "keep", true),
                ("\"do\": \"shadow\", \"target\": \"lord_c\"", "keep", true), ("\"do\": \"gift\", \"target\": \"lord_c\", \"keep\": 100", "amount", true), ("\"do\": \"gift\", \"target\": \"lord_c\", \"amount\": 100", "keep", true), ("\"do\": \"boost\"", "cohesion", true),
                ("\"do\": \"wages\"", "cap", false), ("\"do\": \"adjust\"", "radius", false)
            })
            {
                string With(string value) => Picks("[{\"lord\": \"lord_b\", " + order + ", \"" + number + "\": " + value + ", \"then\": {\"do\": \"relieve\", \"at\": \"castle_z\"}}, " + Siege + "]");
                string bad = string.Join(" / ", new[] { "\"much\"", "[1]", "true", "\"3,000\"" }.Select(With).Distinct()), good = With("5"), quoted = With("\"5\"");
                Check(bad == "besiege castle_d by lord_k", "contract: a wrong number at the top, " + number + " of {" + order + "}, and then a relief: nothing of that order is picked, and the sound siege is (" + bad + ")");
                if (next) Check(good.Contains(order.Contains("gather") ? "gather village_x by lord_b" : "relieve castle_z by lord_b") && good.Contains("besiege castle_d by lord_k") && quoted == good, "contract: the same with a number, or one in quotes: " + (order.Contains("gather") ? "the gathering is picked, a decision of its own" : "the relief is picked") + " (" + good + " / " + quoted + ")");
            }
            // an order of the agent's own: only the game knows its numbers, so nothing at its top keeps what follows it from being picked
            foreach (string top in new[] { "\"reach\": \"far\"", "\"caution\": \"much\"", "\"reach\": 20" })
                Check(Picks("[{\"lord\": \"lord_b\", \"do\": \"my_own_ride\", \"at\": \"village_x\", " + top + ", \"then\": {\"do\": \"relieve\", \"at\": \"castle_z\"}}]") == "relieve castle_z by lord_b after my_own_ride village_x", "contract: an order of the agent's own with something at its top, then a relief: the relief is picked [" + top + "]: " + Picks("[{\"lord\": \"lord_b\", \"do\": \"my_own_ride\", \"at\": \"village_x\", " + top + ", \"then\": {\"do\": \"relieve\", \"at\": \"castle_z\"}}]"));

            // a next order that can't be read is left out with what follows it; the lord's own order is picked all the same
            foreach (string then in new[] { "\"relieve castle_z\"", "7", "[{\"do\": \"relieve\", \"at\": \"castle_z\"}]", "{\"at\": \"castle_z\"}", "{\"do\": [\"relieve\"], \"at\": \"castle_z\"}", "{\"do\": \"relieve\", \"at\": {\"id\": \"castle_z\"}}", "{\"do\": \"relieve\", \"at\": \"castle_z\", \"why\": [\"a\"]}",
                                            "{}", "[]", "\"\"", "null" })
            {
                string own = Picks("[{\"lord\": \"lord_k\", \"do\": \"besiege\", \"at\": \"castle_d\", \"then\": " + then + "}, " + Relief + "]"), march = Picks("[{\"lord\": \"lord_b\", \"do\": \"muster_at\", \"at\": \"village_x\", \"then\": " + then + "}, " + Siege + "]");
                Check(own == both && march == "besiege castle_d by lord_k", "orders.next-unreadable: a next order that can't be read is no pick, and the lord's own order still is [then " + then + "]: " + own + " / after a muster: " + march);
            }

            // an answer with such orders is given back to the agent to write again, as before
            foreach (string b in new[] { "\"hold\"", "7", "null", "[" + Siege + "]", "{\"lord\": \"lord_b\"}", "{\"do\": \"hold\"}" })
                foreach (string orders in new[] { "[" + b + "]", "[" + Siege + ", " + b + "]" })
                {
                    string said;
                    JsonObject got = null;
                    try { said = Room.Extract("{\"poke\": 5, \"orders\": " + orders + "}", 5, out got); } catch (Exception e) { said = null; Check(false, "contract: Extract ended with " + e.GetType().Name + " " + orders); }
                    Check(!string.IsNullOrEmpty(said) && got == null, "contract: an answer with " + b + " among its orders is given back to be written again: " + (said ?? "taken"));
                }
            string fine = Room.Extract("{\"poke\": 5, \"orders\": [" + Siege + ", " + Relief + "]}", 5, out JsonObject taken);
            Check(fine == null && taken?["orders"] is JsonArray two && two.Count == 2, "contract: a sound answer is taken: " + (fine ?? "yes"));

            string lone = Room.Extract("{\"poke\": 5, \"orders\": " + Siege + "}", 5, out JsonObject withOne);
            Check(lone == null && withOne?["orders"] is JsonArray l1 && l1.Count == 1 && (string)l1[0]?["at"] == "castle_d", "contract: orders holding one order without the list is read as that one: " + (lone ?? withOne?["orders"]?.ToJsonString() ?? "nothing"));

            string straight = Room.Extract("{\"poke\": 5, " + Siege.Substring(1), 5, out JsonObject itself);
            Check(straight == null && (itself?["orders"] is JsonArray l2 && l2.Count == 1 && (string)l2[0]?["at"] == "castle_d" || itself?["orders"] == null && (string)itself?["lord"] == "lord_k" && (string)itself?["at"] == "castle_d"), "contract: an order written straight into the answer is read: " + (straight ?? itself?.ToJsonString() ?? "nothing"));

            // the same name twice in an object, however deep: of the two values one would be lost without a word
            foreach (string twice in new[]
            {
                "{\"poke\": 5, \"orders\": [" + Siege + "], \"orders\": []}",
                "{\"poke\": 5, \"orders\": [{\"lord\": \"lord_k\", \"do\": \"besiege\", \"at\": \"castle_d\", \"at\": \"castle_e\"}]}",
                "{\"poke\": 5, \"orders\": [{\"lord\": \"lord_k\", \"do\": \"besiege\", \"at\": \"castle_d\", \"at\": \"castle_d\"}]}",
                "{\"poke\": 5, \"orders\": [{\"lord\": \"lord_k\", \"do\": \"besiege\", \"at\": \"castle_d\", \"then\": {\"do\": \"hold\"}, \"then\": {\"do\": \"goto\", \"at\": \"castle_e\"}}]}",
                "{\"poke\": 5, \"orders\": [{\"lord\": \"lord_k\", \"do\": \"besiege\", \"at\": \"castle_d\", \"then\": {\"do\": \"hold\", \"then\": {\"do\": \"goto\", \"at\": \"castle_e\", \"at\": \"castle_d\"}}}]}",
                "{\"poke\": 5, \"orders\": [], \"letters\": [{\"to\": \"dg\", \"text\": \"a\", \"text\": \"b\"}]}",
                "{\"poke\": 5, \"orders\": [], \"diplomacy\": [{\"act\": \"propose_peace\", \"with\": \"dale\", \"with\": \"rohan\"}]}",
                "{\"poke\": 5, \"orders\": [], \"tools\": [{\"name\": \"t\", \"definition\": {\"start\": \"a\", \"states\": {\"a\": {\"do\": \"hold\"}, \"a\": {\"do\": \"patrol at\"}}}}]}",
                "{\"poke\": 5, \"orders\": [], \"watch\": [{\"name\": \"w\", \"check_every\": 12, \"check_every\": 6}]}"
            })
            {
                string said = null;
                JsonObject got = null;
                try { said = Room.Extract(twice, 5, out got); } catch (Exception e) { Check(false, "contract: Extract ended with " + e.GetType().Name + " " + twice); }
                Check(!string.IsNullOrEmpty(said) && got == null, "contract: an answer in which an object has the same name twice is given back to be written again " + twice + ": " + (said ?? "taken"));
            }
            string same = Room.Extract("{\"poke\": 5, \"orders\": [" + Siege + ", {\"lord\": \"lord_a\", \"do\": \"besiege\", \"at\": \"castle_d\", \"then\": {\"do\": \"hold\"}}]}", 5, out JsonObject apart);
            Check(same == null && apart != null, "contract: the same name in objects of their own is nothing amiss: " + (same ?? "taken"));

            // one written without its list goes on as a list of one
            string single = Room.Extract("{\"poke\": 5, \"orders\": [" + Siege + "], \"letters\": {\"to\": \"dg\", \"text\": \"Ride.\"}, \"diplomacy\": {\"act\": \"propose_peace\", \"with\": \"dale\"}, \"tools\": {\"name\": \"t\", \"retire\": true}, \"watch\": {\"name\": \"w\", \"check_every\": 12}}", 5, out JsonObject ones);
            foreach ((string list, string holds) in new[] { ("letters", "Ride."), ("diplomacy", "propose_peace"), ("tools", "retire"), ("watch", "check_every") })
                Check(single == null && ones?[list] is JsonArray a && a.Count == 1 && a[0].ToJsonString().Contains(holds), "contract: one of the " + list + " without the list goes on as a list of one: " + (single ?? ones?[list]?.ToJsonString() ?? "nothing"));

            // what the game refused reaches the agent, in each of the contract's forms
            string agent = Path.Combine(root, "broken-agent"), channel = Path.Combine(agent, "warroom");
            Directory.CreateDirectory(channel);
            string receipts = Path.Combine(channel, "receipts.log");
            File.WriteAllText(receipts, "");
            var c = new Config { AgentDir = agent, Channel = "warroom", MemoryMode = "continuous", Context = "files" };
            var room = new Room(c, Path.Combine(root, "broken-logs"));
            Memory mem = Memory.Open(c, "cbroken", _ => { });
            room.UseForTest(mem, new Talk { Started = true, SessionId = "sbroken", LastReviewHours = 1000, Path = Path.Combine(mem.Dir, "conversation.json") });
            room.TakeRefusals();
            var lines = new Dictionary<string, string>
            {
                ["an order"] = "poke #8, poke-8.json order 2 (lord_muz ?): REFUSED. reason one \"do\"",
                ["an order of which nothing can be read"] = "poke #8, poke-8.json order 3 (? ?): REFUSED. reason two",
                ["a next order"] = "poke #8, then order 1 (lord_bolg a list): REFUSED. reason three",
                ["a letter"] = "poke #8, poke-8.json letter 2 (to ?): REFUSED. reason four",
                ["an answer that broke off"] = "poke #9, poke-9.json: REFUSED. reason five"
            };
            File.AppendAllText(receipts, string.Join("", lines.Values.Select(l => "20:16:18  " + l + "\n")) + "20:16:18  poke #8, poke-8.json order 1 (lord_b hold): APPLIED. reason six\n");
            List<string> told = room.TakeRefusals();
            foreach (KeyValuePair<string, string> l in lines)
                Check(told.Count(t => t.Contains(l.Value.Substring(l.Value.IndexOf("reason", StringComparison.Ordinal)))) == 1, "orders.read-alone: the refusal of " + l.Key + " reaches the agent, once: " + string.Join(" | ", told));
            Check(!told.Any(t => t.Contains("reason six")) && room.TakeRefusals().Count == 0, "orders.read-alone: nothing else is told as refused, and nothing twice");
            LordsAskedAgain(root);
        }

        /// <summary>
        /// The question about lords with no order, when its answer can't be read (the contract: the agent is told with its next message, and the lords are asked about again), beside the same with an
        /// answer that can be read; and a handover in which an object has the same name twice, beside one that is no JSON at all. Claude Code isn't called.
        /// </summary>
        private static void LordsAskedAgain(string root)
        {
            string oldProjects = PastTalk.ProjectsRoot;
            PastTalk.ProjectsRoot = Path.Combine(root, "broken-projects");
            string agent = Path.Combine(root, "broken-lords"), channel = Path.Combine(agent, "warroom"), projects = Path.Combine(PastTalk.ProjectsRoot, "p");
            int stage = 0;
            var prompts = new List<string>();
            CallResult Says(string s, string text, long size = 151_000)
            {
                if (!string.IsNullOrEmpty(s)) File.WriteAllText(Path.Combine(projects, s + ".jsonl"), "{\"type\":\"user\",\"message\":{\"role\":\"user\",\"content\":\"x\"},\"uuid\":\"u1\"}\n");
                return new CallResult { Ok = true, Raw = "{\"type\":\"assistant\"}", LastContext = size, LastUuid = "u" + prompts.Count, Text = text };
            }
            void Poke(int n, double hours, string date)
            {
                File.WriteAllText(Path.Combine(channel, "poke.json"), "{\"number\":" + n + ",\"hours\":" + hours + ",\"date\":\"" + date + "\",\"campaign\":\"c9\",\"realm\":\"orcs\",\"load_id\":\"L1\",\"loaded_at\":990}");
                File.WriteAllText(Path.Combine(channel, "poke.txt"), "POKE #" + n + ", " + date + "\nAnswer.\n\nWHY YOU ARE ASKED NOW\n- Lasgalor is besieged by Lorgath.\n");
                File.AppendAllText(Path.Combine(channel, "pokes.log"), "#" + n + " | " + date + " | - Lasgalor is besieged by Lorgath.\n");
                File.WriteAllText(Path.Combine(channel, "book", "poke-" + n + ".json"), "{\"poke\":" + n + ",\"hours\":" + hours + ",\"date\":\"" + date + "\",\"realm\":\"orcs\",\"lists\":{\"lords\":[{\"t\": \"- Frar [lord_frar]: 271 men, strength 556; 7.9 from Angloss.\", \"ids\": [\"lord_frar\"]}]},\"pages\":{}}");
            }
            Room Fresh(long tokens)
            {
                try { Directory.Delete(agent, true); } catch (DirectoryNotFoundException) { }
                Directory.CreateDirectory(Path.Combine(channel, "book"));
                Directory.CreateDirectory(projects);
                File.WriteAllText(Path.Combine(agent, "warroom-system.md"), "# War council\n\n## How you are asked\n\nWakes.\n\n## Rules\n\nOnly your lords.\n");
                File.WriteAllText(Path.Combine(channel, "council.txt"), "COUNCIL BRIEFING FOR ORCS, Summer 1, 1087, 17:00\n");
                File.WriteAllText(Path.Combine(channel, "report.txt"), "SITUATION\n");
                var c = new Config { AgentDir = agent, Channel = "warroom", MemoryMode = "continuous", Context = "files", EveryLordOrdered = true };
                var room = new Room(c, Path.Combine(root, "broken-lords-logs"));
                Memory mem = Memory.Open(c, "c9", _ => { });
                mem.LoadId = "L1";
                mem.SessionId = "s-broken-" + ++stage;
                mem.SessionStarted = true;
                mem.Save();
                Talk talk = Talk.Load(mem.Dir);
                talk.Reset("test");
                talk.SessionId = mem.SessionId;
                talk.Started = true;
                talk.Tokens = tokens;
                talk.FirstTokens = 100_000;
                talk.Context = "files";
                talk.LastReviewHours = 1000;
                talk.NextReviewHours = 1100;
                talk.Messages = 5;
                talk.LastUuid = "u-last";
                talk.LastUuidAt = 5;
                talk.Save();
                Says(mem.SessionId, "");
                room.UseForTest(mem, talk);
                prompts.Clear();
                return room;
            }
            void Wakes(Room room, int n, string date)
            {
                try { room.Wake(n, date, File.ReadAllText(Path.Combine(channel, "poke.txt"))); }
                catch (Exception e) { Check(false, "contract: a wake ends well, whatever is answered: #" + n + " ended with " + e.GetType().Name); }
            }
            const string Asked = "LORDS WITH NO ORDER OF YOURS";

            (List<string> first, List<string> second) Two(string answerToLords)
            {
                Room room = Fresh(150_000);
                room.LastAnsweredForTest = 11;
                Claude.Fake = (p, s) => { prompts.Add(p); int n = p.Contains("\"poke\": 13") || p.Contains("WAKE #13") ? 13 : 12; return Says(s, prompts.Count == 1 || n == 13 || answerToLords == null ? "{\"poke\": " + n + ", \"orders\": []}" : answerToLords); };
                Poke(12, 1032, "Summer 3, 1087, 00:00");
                Wakes(room, 12, "Summer 3, 1087, 00:00");
                var first = prompts.ToList();
                prompts.Clear();
                Poke(13, 1034, "Summer 3, 1087, 02:00");
                Wakes(room, 13, "Summer 3, 1087, 02:00");
                return (first, prompts.ToList());
            }
            try
            {
                var read = Two(null);
                Check(read.first.Count >= 2 && read.first[1].Contains(Asked) && read.first[1].Contains("Frar [lord_frar]") && read.second.Count >= 1, "contract: the stage: after a wake's answer the lord with no order is asked about: " + string.Join(" || ", read.first.Select(p => p.Split('\n')[0])));
                foreach (string bad in new[] { "I leave them be.", "{\"poke\": 12, \"orders\": [", "{\"poke\": 12, \"orders\": [{\"lord\": \"lord_frar\", \"do\": \"hold\", \"do\": \"free\"}]}" })
                {
                    var broken = Two(bad);
                    var known = new HashSet<string>(read.second.SelectMany(p => p.Split('\n')).Select(l => l.Trim()));
                    string more = broken.second.Count == 0 ? "" : string.Join(" | ", broken.second[0].Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && !known.Contains(l)));
                    Check(more.IndexOf("lords", StringComparison.OrdinalIgnoreCase) >= 0, "contract: when the answer to the lords question can't be read, the next message tells the agent [" + bad + "]: " + (more.Length > 0 ? more : "nothing more than usual"));
                    Check(broken.second.Any(p => p.Contains(Asked) && p.Contains("Frar [lord_frar]")), "contract: and the lords are asked about again after it [" + bad + "]: " + string.Join(" || ", broken.second.Select(p => p.Split('\n')[0])));
                }

                // a second answer that can't be read either: they wait their day, as before
                {
                    Room room = Fresh(150_000);
                    room.LastAnsweredForTest = 11;
                    int at = 12;
                    Claude.Fake = (p, s) => { prompts.Add(p); return Says(s, p.Contains(Asked) ? "I leave them be." : "{\"poke\": " + at + ", \"orders\": []}"); };
                    var asked = new List<bool>();
                    for (; at <= 15; at++)
                    {
                        prompts.Clear();
                        string date = "Summer 3, 1087, 0" + (at - 12) * 2 + ":00";
                        Poke(at, 1008 + 2 * at, date);
                        Wakes(room, at, date);
                        asked.Add(prompts.Any(p => p.Contains(Asked)));
                    }
                    Check(asked.SequenceEqual(new[] { true, true, false, false }), "contract: after an answer that can't be read the lords are asked about once more, and after a second one not at every wake: asked at the four wakes: " + string.Join(", ", asked.Select(x => x ? "yes" : "no")));
                }

                // a handover: the same name twice counts as text that is no JSON
                string Handed(string text)
                {
                    Room room = Fresh(340_000);
                    Poke(9, 1010, "Summer 2, 1087, 02:00");
                    room.LastAnsweredForTest = 9;
                    Claude.Fake = (p, s) => { prompts.Add(p); return p.Contains("WRITE YOUR HANDOVER NOW") ? Says(s, text, 345_000) : Says(s, "{\"poke\": 9, \"orders\": []}", 70_000); };
                    Room.GameRunningForTest = true;
                    try { room.HandoverIfDueForTest(); } catch (Exception e) { return "it ended with " + e.GetType().Name; }
                    finally { Room.GameRunningForTest = null; }
                    return prompts.Count + " calls, " + prompts.Count(p => p.Contains("WRITE YOUR HANDOVER NOW")) + " for the handover, " + prompts.Count(p => p.StartsWith("A NEW CONVERSATION BEGINS", StringComparison.Ordinal) || p.Contains("STRATEGY REVIEW")) + " in a new conversation";
                }
                // short enough that two of them stay under the 400 characters from which any plain text counts as a handover
                string w = new string('w', 130), sound = Handed("{\"pages\": [], \"handover\": \"HANDOVER, Orcs, Summer 2 (" + w + ")\"}"), none = Handed("HANDOVER, Orcs, Summer 2 (" + w + ")"), twice = Handed("{\"pages\": [], \"handover\": \"HANDOVER, Orcs, Summer 1 (" + w + ")\", \"handover\": \"HANDOVER, Orcs, Summer 2 (" + w + ")\"}"),
                       deep = Handed("{\"pages\": [{\"id\": \"a\", \"text\": \"one\", \"text\": \"two\"}], \"handover\": \"HANDOVER, Orcs, Summer 2 (" + w + ")\"}");
                Check(sound != none && twice == none && deep == none, "contract: a handover in which an object has the same name twice goes the way of one that is no JSON: " + twice + " / deeper: " + deep + " / no JSON: " + none + " / a sound one: " + sound);
            }
            finally { Claude.Fake = null; Room.GameRunningForTest = null; PastTalk.ProjectsRoot = oldProjects; }
        }
    }
}
