using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using BannerlordAgents.Battle;
using BannerlordAgents.BattleRoom;
using BannerlordAgents.Common;
using BannerlordAgents.WarRoom;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Stj = System.Text.Json.Nodes;

namespace BattleTests
{
    /// <summary>
    /// The battle room's half of what my first battle against the agent changed (contract battle-first-battle; the entries that carry its note). Written from the contract and the
    /// entries alone, without seeing the code; each check begins with the id of the entry it tests, or with "contract".
    /// The worst fault of that battle was one no check could see: the map's folder was handed over as seen from the game's own folder. So the finished program itself runs here, started
    /// from other folders than its own, with a real map where the game is installed. In the place of Claude Code stands this program (StandsIn), so nothing is asked and nothing of mine
    /// is touched.
    /// </summary>
    internal static partial class FirstBattleChecks
    {
        private const string One = "20260101-100000", Two = "20260101-120000", Relative = "..\\..\\Modules\\MadeUp\\SceneObj\\made_up";

        private static string _root;
        private static int _folders;

        /// <summary>The folder everything lies in from now on: for the parts that use what is here.</summary>
        internal static void In(string root) => _root = root;

        internal static void Run(string root)
        {
            In(root);
            string was = Environment.GetEnvironmentVariable("BANNERLORD_AGENTS_ROOT"), here = Environment.CurrentDirectory;
            double grace = Room.OpeningGrace, delay = Room.SessionDelay;
            Room.OpeningGrace = 0.3;
            Room.SessionDelay = 0;
            try
            {
                Program.Part("battle-safety.full-paths: a real map, from another folder", RealMap);
                Program.Part("battle-safety.full-paths: a made-up map, from another folder", MadeUpMap);
                Program.Part("battle-safety.full-paths: the battles' folder as seen from here", RootAsSeenFromHere);
                Program.Part("battle-safety.missing-files: a map that can't be used", MapsThatFail);
                Program.Part("battle-spots.own-trouble: no map, and the game stands still", MapsThatFailInAPause);
                Program.Part("battle-safety.missing-files: a map that can be used in part", MapsInPart);
                Program.Part("battle-safety.missing-files: my lieutenant's room", LieutenantsMap);
                Program.Part("battle-safety.full-paths: every file the room writes", EveryPath);
                Program.Part("battle-safety.full-paths: the plan's file", PlanFile);
                Program.Part("battle-safety.full-paths: the program's other tools", OtherTools);
                Program.Part("battle-siege.place-facts: places found later", PlacesFoundLater);
                Program.Part("battle-siege.place-facts: a conversation begun anew", PlacesToldAnew);
                Program.Part("battle-siege.place-facts: messages that got no answer", PlacesUnanswered);
                Program.Part("battle-siege.place-facts: my lieutenant", PlacesForMyLieutenant);
                Program.Part("contract: every number in its own column", EachNumber);
                Program.Part("contract: numbers that aren't known", NumbersLeftOut);
                Program.Part("contract: where its men stand", MenStand);
                Program.Part("battle-talk.sure-numbers: clear shots", ClearShots);
                Program.Part("battle-siege.behind-only-marked", BehindOnlyMarked);
                Program.Part("battle-siege.side: gate as a side", Sides);
                Program.Part("battle-after.end-in-words: the session", EndInTheSession);
                Program.Part("battle-after.end-in-words: the page from my side", EndOnMyPage);
                Program.Part("battle-siege: what the instructions tell", Taught);
                Program.Part("battle-written: names", WrittenNames);
                Program.Part("battle-written.name-beside: in the room", WrittenInTheRoom);
                Program.Part("contract: older recordings", OlderRecordings);
                Later();
            }
            finally
            {
                Claude.Fake = null;
                Room.OpeningGrace = grace;
                Room.SessionDelay = delay;
                Environment.CurrentDirectory = here;
                Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", was);
            }
        }

        // ---------------------------------------------------------------- the finished program, started from another folder

        private const string Lost = @"^This field's files can't be used \((?<why>.+)\): no heights, woods or water are known, and find_spots and check_spot don't work here\.$",
                             NoWalking = @"^This field's walking ground can't be read \((?<why>.+)\): find_spots and check_spot don't work here\.$";

        /// <summary>The castle of that battle, from the game's own files, which are only read.</summary>
        private static void RealMap()
        {
            string game = Environment.GetEnvironmentVariable("BANNERLORD_DIR");
            if (string.IsNullOrWhiteSpace(game)) game = @"C:\Program Files (x86)\Steam\steamapps\common\Mount & Blade II Bannerlord";
            string folder = Path.Combine(game, "Modules", "SandBoxCore", "SceneObj", "empire_castle_g");
            if (!File.Exists(Path.Combine(folder, "navmesh.bin"))) { Console.WriteLine("  passed over: the game isn't installed here (" + folder + ")"); return; }
            string Listing() => string.Join("\n", Directory.GetFiles(folder, "*", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal).Select(f => f + " " + new FileInfo(f).Length + " " + File.GetLastWriteTimeUtc(f).Ticks));
            string before = Listing();
            JObject ground = JObject.Parse(@"{""scene"": ""empire_castle_g"", ""levels"": ""level_2 siege"", ""closed"": [342, 331, 341, 351, 242, 231, 241, 251], ""joined"": [372, 382, 362, 272, 282, 262], ""siege"": true,
                ""points"": [[1001.0, 788.7, 234.71], [848.4, 677.8, 236.16], [1037.0, 686.6, 236.24], [884.4, 575.7, 232.65], [978.7, 806.3, 240.61], [826.1, 695.4, 226.41], [920.5, 473.6, 233.11], [1014.8, 704.3, 235.59], [862.2, 593.3, 233.82], [956.5, 824.0, 244.82],
                    [1050.8, 602.2, 237.67], [898.2, 491.2, 234.55], [992.5, 721.9, 236.68], [839.9, 611.0, 241.14], [934.2, 841.7, 245.2], [1028.5, 619.8, 238.73], [875.9, 508.9, 241.39], [970.2, 739.6, 239.64], [817.6, 628.6, 241.14], [912.0, 859.3, 244.16]],
                ""edge"": [754.1, 617.6, 781.2, 454.2, 916.6, 447.1, 1056.3, 556.3, 1153.6, 821.5, 949.0, 899.6, 887.8, 869.4],
                ""things"": [{""name"": ""outer gate"", ""kind"": ""gate"", ""side"": ""left"", ""state"": ""shut"", ""x"": 973.7, ""y"": 566.6, ""z"": 239.5, ""width"": 10.0, ""hp"": 1.0}, {""name"": ""yard"", ""kind"": ""place"", ""x"": 855.0, ""y"": 618.1, ""z"": 241.2}]}");
            ground["folder"] = folder;
            JObject wake = Wake(1, "fight", ground);
            wake["frame"] = JObject.Parse("{\"x\": 929.8, \"y\": 755.5, \"ax\": -0.27336743474006653, \"ay\": -0.9619096517562866}");
            wake["about"]["siege"] = true;
            wake["moment"] = JObject.Parse(@"{""t"": 0.5, ""to_come"": 0, ""own"": [{""name"": ""archers"", ""slot"": 0, ""kind"": ""archers"", ""men"": 60, ""at"": [154.5, 30.9], ""map"": [944.7, 590.6], ""facing"": [-1, 0], ""width"": 19.0, ""depth"": 5.0, ""z"": 241.3, ""where"": ""inside""}],
                ""theirs"": [{""name"": ""their infantry"", ""slot"": 0, ""kind"": ""infantry"", ""men"": 709, ""at"": [2.6, 7.6], ""map"": [921.8, 755.1], ""facing"": [1, 0], ""width"": 78.3, ""depth"": 2.3, ""z"": 240.3, ""where"": ""outside""}]}");
            using (var r = new Real(Elsewhere(), Step(1, Tool("find_spots", "{\"around\": \"yard\", \"within\": 120, \"see\": [\"their infantry\"], \"for\": \"archers\"}"))))
            {
                r.Ask(1, wake);
                string message = r.Message(1), heights = Line(message, "THE GROUND", "^Heights: from ");
                double[] n = heights == null ? new double[0] : Numbers(heights.Split(';')[0]).ToArray();
                Check(n.Length == 2 && n[0] > 200 && n[0] < 233 && n[1] > 245 && n[1] < 400, "battle-safety.full-paths: started from another folder, the finished program reads the real castle's heights and tells them (" + Short(heights ?? Line(message, "THE GROUND", "known") ?? message) + ")");
                string told = r.Told(1, "find_spots").FirstOrDefault();
                Check(told != null && Regex.IsMatch(told, @"\bspot \d") && r.Kept.Count > 0, "battle-safety.full-paths: and find_spots answers with places in it (" + r.Kept.Count + " named; " + Short(told) + ")");
                Check(!r.Has("trouble.json") && Line(message, "THE GROUND", "can't be (used|read)") == null, "battle-safety.missing-files: a map that can be read brings no trouble.json and no line about it (" + Short(r.Read("trouble.json")) + ")");
            }
            Check(before == Listing(), "contract: nothing was written into the game's folder");
        }

        private static void MadeUpMap()
        {
            string folder = Path.Combine(New("map"), "Modules", "MadeUp", "SceneObj", "made_up"), away = Elsewhere();
            Hill.Write(folder);
            using (var r = new Real(away, Step(1, Spots(), Tool("check_spot", "{\"at\": [30, 0], \"see\": \"their infantry\", \"for\": \"archers\"}"), Tool("show_field", "{}")), Step(2)))
            {
                r.Ask(1, Wake(1, "fight", Ground(folder)));
                string message = r.Message(1);
                Check(Line(message, "THE GROUND", "^Heights: from 0 to 1[0-2] m") != null, "battle-safety.full-paths: the heights of a map named by its full path are told, whatever folder the program was started from (" + Short(Line(message, "THE GROUND", "eights")) + ")");
                string found = r.Told(1, "find_spots").FirstOrDefault(), one = r.Told(1, "check_spot").FirstOrDefault();
                Check(found != null && Regex.IsMatch(found, @"\bspot \d") && one != null && Regex.IsMatch(one, @"\bspot \d"), "battle-safety.full-paths: and both questions for spots are answered with places (" + Short(found) + " / " + Short(one) + ")");
                Check(!r.Has("trouble.json"), "battle-safety.missing-files: no trouble.json where there is none");
                r.Ask(2, Event(2));

                // everything Claude Code is started with, and everything that lies in the room's folder
                var faults = new List<string>();
                foreach (JObject call in r.Calls)
                {
                    foreach (string a in Js.Lines(call["args"])) faults.AddRange(Partial(a, true).Select(p => "handed to Claude Code: " + p));
                    foreach (string text in new[] { Js.Str(call["message"]), Js.Str(call["instructions"]), call["list"]?.ToString() }) faults.AddRange(Partial(text, false).Select(p => "told to Claude: " + p));
                }
                List<string> given = Js.Lines(r.Calls.FirstOrDefault()?["args"]);
                int at = given.IndexOf("--system-prompt-file");
                Check(at >= 0 && Path.IsPathFullyQualified(given[at + 1]) && (Js.Str(r.Calls[0]["instructions"]) ?? "").Length > 5000, "battle-safety.full-paths: the instructions are handed over by their full path, and can be read (" + (at < 0 ? "none" : given[at + 1].Replace(r.Dir, "...")) + ")");
                faults.AddRange(PathsIn(r.Dir, f => Path.GetFileName(f).StartsWith("wake-")));
                Check(r.Calls.Count == 2 && faults.Count == 0, "battle-safety.full-paths: every path the program hands on or writes down is a full one (" + Words(faults) + ")");
                Check(Directory.GetFileSystemEntries(away).Length == 0, "battle-safety.full-paths: and nothing lands in the folder it was started from (" + Words(Directory.GetFileSystemEntries(away).Select(Path.GetFileName)) + ")");
            }
        }

        /// <summary>The folder of all battles itself can be named as seen from where I stand (BANNERLORD_AGENTS_ROOT): Claude Code runs in another one.</summary>
        private static void RootAsSeenFromHere()
        {
            using var r = new Real(Elsewhere(), true, Step(1));
            r.Ask(1, Wake(1, "fight", Ground(null)));
            JObject call = r.Calls.FirstOrDefault();
            List<string> given = Js.Lines(call?["args"]);
            int at = given.IndexOf("--system-prompt-file");
            string file = Js.Str(Js.Parse(r.Read("talk.json"))?["SystemFile"]);
            Check(at >= 0 && Path.IsPathFullyQualified(given[at + 1]) && (Js.Str(call["instructions"]) ?? "").Length > 5000, "battle-safety.full-paths: also when the folder of all battles is named as seen from here, Claude Code gets the instructions by a full path and can read them (" + (at < 0 ? "none" : given[at + 1].Replace(_root, "...")) + "; " + (Js.Str(call?["instructions"]) ?? "").Length + " characters read)");
            Check(file != null && Path.IsPathFullyQualified(file), "battle-safety.full-paths: and talk.json holds the full path (" + Short(file) + ")");
        }

        private static void MapsThatFail()
        {
            // the place from which that battle's path would even have been right: it is refused there, too, for nobody can know where a program is started from
            string install = New("install"), from = Path.Combine(install, "bin", "Win64");
            Directory.CreateDirectory(from);
            Hill.Write(Path.Combine(install, "Modules", "MadeUp", "SceneObj", "made_up"));
            string empty = New("empty"), broken = New("broken"), gone = Path.Combine(_root, "never_there"), rubbish = New("rubbish");
            Hill.Write(broken);
            File.WriteAllText(Path.Combine(broken, "terrain.bin"), "this is no map");
            foreach (string f in new[] { "terrain.bin", "navmesh.bin", "flora.bin", "scene.xscene" }) File.WriteAllText(Path.Combine(rubbish, f), "this is no map");
            foreach ((string what, string folder, string start, string names) in new[]
            {
                ("a path as seen from another folder", Relative, Elsewhere(), "made_up"), ("such a path that happens to lead somewhere", Relative, from, "made_up"), ("a path without a drive", "\\Modules\\MadeUp\\SceneObj\\made_up", Elsewhere(), "made_up"),
                ("a folder that isn't there", gone, Elsewhere(), "never_there"), ("a folder without the files", empty, Elsewhere(), Path.GetFileName(empty) + "|terrain.bin|navmesh.bin|scene.xscene"), ("a heights' file that is broken", broken, Elsewhere(), "terrain.bin|" + Path.GetFileName(broken)),
                ("files that are all broken", rubbish, Elsewhere(), "\\.bin|\\.xscene|" + Path.GetFileName(rubbish)), ("no folder at all", null, Elsewhere(), "folder")
            })
                Program.Part("battle-safety.missing-files: " + what, () =>
                {
                    using var r = new Real(start, Step(1, Enumerable.Repeat(Spots(), 8).Append(Tool("check_spot", "{\"at\": [30, 0], \"see\": \"their infantry\", \"for\": \"archers\"}")).ToArray()), Step(2, Spots()), Step(3));
                    r.Ask(1, Wake(1, "fight", Ground(folder)));
                    string why = InTrouble(r, "map", Lost, what, names);
                    // the spots: refused with the reason, as often as it asks
                    string[] told = r.Told(1, "find_spots").ToArray(), one = r.Told(1, "check_spot").ToArray();
                    Check(told.Length == 8 && why != null && told.Concat(one).All(t => Holds(t, why) && !Regex.IsMatch(t, @"\bspot \d")), "battle-spots.own-trouble: find_spots and check_spot are refused with that reason, " + what + " (" + Short(told.FirstOrDefault()) + ")");
                    Check(told.Length == 8 && told.Distinct().Count() == 1 && one.Length == 1, "battle-spots.own-trouble: and it doesn't count: the eighth time it is told the same as the first, " + what + " (" + Short(told.LastOrDefault()) + ")");
                    Check(Js.Yes(r.Answer(1)?["ok"]) && r.Answer(1)["answer"] is JObject, "battle-spots.own-trouble: and the battle goes on under the agent's command, " + what);
                    // once a battle: neither the next wake nor a new start of the program writes it anew
                    DateTime? first = r.Written("trouble.json");
                    r.Ask(2, Event(2));
                    DateTime? second = r.Written("trouble.json");
                    r.Start();
                    r.Ask(3, Event(3));
                    Thread.Sleep(100);
                    Check(first != null && second == first && r.Written("trouble.json") == first && Js.Yes(r.Answer(3)?["ok"]), "contract: trouble.json is written once a battle, " + what + " (" + (first == null ? "never" : second != first ? "again with the second wake" : r.Written("trouble.json") != first ? "again by a new start" : "once") + ")");
                    List<string> again = r.Told(2, "find_spots");
                    Check(why != null && again.Count == 1 && Holds(again[0], why), "battle-spots.own-trouble: the reason is told with the next wake's question, too, " + what + " (" + Short(again.FirstOrDefault()) + ")");
                });
        }

        /// <summary>The game stands still, as it did in the first seconds of that battle: what can't work is refused all the same, and not put down to the game.</summary>
        private static void MapsThatFailInAPause()
        {
            using var r = new Real(Elsewhere(), Step(1, Spots(), Spots())) { Silent = true };
            r.Ask(1, Wake(1, "fight", Ground(Path.Combine(_root, "never_there"))));
            List<string> told = r.Told(1, "find_spots");
            string why = Js.Str(Js.Parse(r.Read("trouble.json"))?["why"]);
            Check(told.Count == 2 && why != null && told.All(t => Holds(t, why)), "battle-spots.own-trouble: a question that can't be asked on this field is refused with that reason also while the game stands still (" + Short(told.FirstOrDefault()) + ")");
        }

        /// <summary>What has to be said about a map with a fault, in all three places. Gives the reason.</summary>
        private static string InTrouble(Real r, string kind, string pattern, string what, string names)
        {
            JObject trouble = Js.Parse(r.Read("trouble.json"));
            string line = Line(r.Message(1), "THE GROUND", pattern), told = line == null ? null : Regex.Match(line, pattern).Groups["why"].Value, why = Js.Str(trouble?["why"]) ?? told;
            Check(Js.Str(trouble?["what"]) == kind && !string.IsNullOrWhiteSpace(Js.Str(trouble["why"])), "battle-safety.missing-files: trouble.json says \"" + kind + "\" and why, " + what + " (" + Short(r.Read("trouble.json")) + ")");
            Check(told != null && (Holds(told, why) || Holds(why, told)), "battle-safety.missing-files: under THE GROUND the agent is told with the same reason what it has to do without, " + what + " (" + Short(line ?? Line(r.Message(1), "THE GROUND", "(?i)can't|not known") ?? "nothing") + ")");
            Check(why != null && Regex.IsMatch(why, names, RegexOptions.IgnoreCase), "contract: the reason names the file or folder, " + what + " (" + Short(why) + ")");
            string log = Js.ReadText(Path.Combine(r.Dir, "battle", "log.txt"));
            Check(why != null && Holds(log, why), "battle-safety.missing-files: and the log names it, " + what + " (" + Short((log ?? "").Split('\n').FirstOrDefault(l => l.Contains("map"))) + ")");
            return why;
        }

        /// <summary>A map of which one file is broken: what the others tell is still used.</summary>
        private static void MapsInPart()
        {
            string trees = New("trees"), walking = New("walking");
            Hill.Write(trees);
            File.WriteAllText(Path.Combine(trees, "flora.bin"), "this is no map");
            Hill.Write(walking);
            File.WriteAllText(Path.Combine(walking, "navmesh.bin"), "this is no map");
            using (var r = new Real(Elsewhere(), Step(1, Spots())))
            {
                r.Ask(1, Wake(1, "fight", Ground(trees)));
                string ground = Part(r.Message(1), "THE GROUND");
                Check(!r.Has("trouble.json") && Line(ground, null, "can't be (used|read)") == null, "contract: with only the trees' file broken nothing is in trouble (" + Short(r.Read("trouble.json")) + ")");
                Check(Line(ground, null, "^Heights: from") != null && Regex.IsMatch(Line(ground, null, "^Not known:") ?? "", @"\bwoods\b"), "battle-picture.not-known: the heights are told, and that the woods aren't known (" + Short(Line(ground, null, "^Not known:")) + ")");
                Check(Regex.IsMatch(r.Told(1, "find_spots").FirstOrDefault() ?? "", @"\bspot \d"), "contract: and spots are found (" + Short(r.Told(1, "find_spots").FirstOrDefault()) + ")");
            }
            using (var r = new Real(Elsewhere(), Step(1, Enumerable.Repeat(Spots(), 8).ToArray())))
            {
                r.Ask(1, Wake(1, "fight", Ground(walking)));
                string why = InTrouble(r, "spots", NoWalking, "a walking ground's file that is broken", "navmesh.bin|walking"), message = r.Message(1);
                Check(Line(message, "THE GROUND", "^Heights: from 0 to 1[0-2] m") != null && Line(message, "THE GROUND", "no heights") == null, "contract: the heights are told all the same (" + Short(Line(message, "THE GROUND", "eights")) + ")");
                List<string> told = r.Told(1, "find_spots");
                Check(told.Count == 8 && why != null && told.All(t => Holds(t, why)) && told.Distinct().Count() == 1, "battle-spots.own-trouble: find_spots is refused with that reason each time, and it doesn't count (" + Short(told.LastOrDefault()) + ")");
            }
        }

        private static void LieutenantsMap()
        {
            using (var t = new Talking("lieutenant"))
            {
                string message = t.Ask(Mine(1, Ground(Relative))), line = Line(message, "THE GROUND", Lost), file = Js.ReadText(Path.Combine(t.Folder, "trouble.json"));
                string why = Js.Str(Js.Parse(file)?["why"]);
                Check(line != null && why != null && Holds(line, why) && Js.Str(Js.Parse(file)["what"]) == "map", "battle-safety.missing-files: my lieutenant is told as well, and trouble.json lies in its battle's folder (" + Short(line) + " / " + Short(file) + ")");
                // spots asked for by my keys, without a call to Claude
                Disk.Replace(Path.Combine(t.Folder, "find-k1.json"), "{\"id\": \"k1\", \"find\": {\"around\": [30, 0], \"within\": 60, \"see\": [\"their infantry\"], \"for\": \"archers\"}}");
                string found = null, path = Path.Combine(t.Folder, "find-k1.out.json");
                for (var sw = Stopwatch.StartNew(); found == null && sw.Elapsed.TotalSeconds < 15; Thread.Sleep(20)) { t.Room.Step(); if (File.Exists(path)) found = Js.ReadText(path); }
                Check(found != null && why != null && Js.Parse(found) is JObject o && Strings(o).Any(s => Holds(s, why)), "battle-safety.missing-files: spots asked for by my keys come back with the reason, also while the game stands still (" + Short(found) + ")");
            }
        }

        // ---------------------------------------------------------------- every path

        /// <summary>Two battles of either side with everything that is written down in them, looked back at and read by me, while this program stands in a folder that has nothing to do with it.</summary>
        private static void EveryPath()
        {
            string map = New("map"), away = Elsewhere(), here = Environment.CurrentDirectory;
            Hill.Write(map);
            Environment.CurrentDirectory = away;
            try
            {
                foreach (string side in new[] { "enemy", "lieutenant" })
                    using (var t = new Talking(side))
                    {
                        JObject W(int n, string kind) => side == "enemy" ? Wake(n, kind, Ground(map)) : Mine(n, Ground(map));
                        t.Reply = m => m.Contains("session after it") ? "{\"notes\": \"N\", \"summary\": \"S\"}" : "{\"wake\": 1, \"say\": \"yes\", \"write\": [" + Order("hold here", "seconds > 60") + "], \"keep\": [\"hold here\"]}";
                        foreach (string battle in new[] { One, Two })
                        {
                            t.Battle = battle;
                            t.Ask(W(1, "field"));
                            t.Ask(W(2, "fight"));
                            t.Fails = 1;
                            t.Ask(W(3, "event"));
                            t.End("you won", Recorded(5));
                            Review.Write(t.Folder, out _);
                        }
                        t.Room.Beat();
                        string[] files = Directory.GetFiles(t.Dir, "*", SearchOption.AllDirectories).Select(f => Path.GetFileName(f)).ToArray();
                        string[] missing = new[] { "instructions.md", "talk.json", "battleroom.txt", "log.txt", "calls.jsonl", "review.html", "room.json", "001-message.txt", "001-picture.png" }.Except(files).ToArray();
                        List<string> faults = PathsIn(t.Dir, f => Path.GetFileName(f).StartsWith("wake-")).Concat(t.Messages.SelectMany(m => Partial(m, false))).ToList();
                        Check(missing.Length == 0 && faults.Count == 0, "battle-safety.full-paths: every path in the " + files.Length + " files of the " + (side == "enemy" ? "enemy's room" : "lieutenant's room") + " is a full one (" + Words(faults) + "; not there: " + Words(missing) + ")");
                    }
                Check(Directory.GetFileSystemEntries(away).Length == 0, "battle-safety.full-paths: nothing was written into the folder the program stood in (" + Words(Directory.GetFileSystemEntries(away).Select(Path.GetFileName)) + ")");
            }
            finally { Environment.CurrentDirectory = here; }
        }

        private static void PlanFile()
        {
            string plans = New("plans"), here = Environment.CurrentDirectory;
            File.WriteAllText(Path.Combine(plans, "notes.md"), "## Plan\nTHEPLAN: take the river\n");   // since Dec 30 the folder that file lies in is read, by the rules of battle-plan
            Environment.CurrentDirectory = plans;
            try
            {
                foreach (bool full in new[] { true, false })
                    using (var t = new Talking("enemy"))
                    {
                        JObject wake = Wake(1, "field", Ground(null));
                        wake["about"]["plan_file"] = full ? Path.Combine(plans, "notes.md") : "notes.md";
                        string message = t.Ask(wake);
                        if (full) { Check(message.Contains("THEPLAN"), "contract: the plan of the realm's agent is read by its full path"); continue; }
                        string log = Js.ReadText(Path.Combine(t.Dir, "log.txt"));
                        Check(!message.Contains("THEPLAN") && (log ?? "").Contains("notes.md"), "battle-safety.full-paths: one named without its folder isn't read, even where it happens to lie, and the log says so (" + (message.Contains("THEPLAN") ? "read" : "not read") + "; " + Short((log ?? "").Split('\n').FirstOrDefault(l => l.Contains("plan"))) + ")");
                    }
            }
            finally { Environment.CurrentDirectory = here; }
        }

        /// <summary>What I type myself may be short: it is meant as seen from where I stand, and all it becomes is written there.</summary>
        private static void OtherTools()
        {
            string stand = New("stand");
            Directory.CreateDirectory(Path.Combine(stand, "root", "battle"));
            File.Copy(Recorded(5), Path.Combine(stand, "rec.jsonl"));
            (int code, string said) = Exe(stand, Path.Combine(stand, "root"), "page", "--recording", "rec.jsonl", "--t", "39", "--out", "out");
            Check(code == 0 && File.Exists(Path.Combine(stand, "out", "page.txt")), "battle-safety.full-paths: a page of a recording, named as I see it from where I stand, is written there (" + code + "; " + Short(said) + ")");
            string battle = Path.Combine(stand, "root", "battle", One);
            Directory.CreateDirectory(battle);
            File.WriteAllText(Path.Combine(battle, "wake-001.json"), Wake(1, "field", Ground(null)).ToString());
            File.WriteAllText(Path.Combine(battle, "answer-001.json"), "{\"n\": 1, \"ok\": true, \"seconds\": 3, \"answer\": {\"wake\": 1}}");
            File.WriteAllText(Path.Combine(battle, "over.json"), "{\"t\": 90, \"result\": \"you won\", \"recording\": null}");
            (code, said) = Exe(stand, Path.Combine(stand, "root"), "review", "--battle", "root\\battle\\" + One);
            string page = said.Trim().Split('\n').Last().Trim();
            Check(code == 0 && Path.IsPathFullyQualified(page) && File.Exists(Path.Combine(battle, "review.html")), "battle-safety.full-paths: and the page after a battle is told by its full path (" + code + "; " + Short(page.Replace(stand, "...")) + ")");
        }

        // ---------------------------------------------------------------- places found later

        private const string Since = "NAMED PLACES FOUND SINCE";

        /// <summary>A place with everything that can be told of one, each number its own.</summary>
        private static JObject Place(string name, int k) => new JObject
        {
            ["name"] = name, ["kind"] = k % 2 == 0 ? "post" : "place", ["side"] = "right", ["state"] = "held", ["x"] = 100.0 + k, ["y"] = 150.0 - k, ["z"] = 9.5, ["width"] = 20 + k, ["deep"] = 40 + k, ["plug_men"] = 60 + k, ["line"] = 80 + k, ["room"] = 200 + k, ["says"] = "where it lies " + name
        };

        /// <summary>What is wrong with a place's row; null when it stands once in the message, and holds all of it.</summary>
        private static string Wrong(string message, JObject place)
        {
            string name = (string)place["name"];
            int rows = Rows(message, name);
            if (rows != 1) return name + " " + rows + " times";
            Table t = new[] { Since, "NAMED PLACES" }.Select(h => Table.Of(message, h)).FirstOrDefault(x => x?.Row(name) != null);
            if (t == null) return name + " in no table of places";
            var want = new Dictionary<string, string> { ["what"] = (string)place["kind"], ["side"] = "right", ["state"] = "held", ["wide, m"] = Js.N((double)place["width"]), ["deep, m"] = Js.N((double)place["deep"]), ["men in one rank"] = (string)place["line"], ["men who have ground there"] = (string)place["room"], ["where it lies"] = (string)place["says"] };
            want[t.Heads.FirstOrDefault(h => h.StartsWith("most men")) ?? "most men who can close it"] = (string)place["plug_men"];
            want["at"] = Js.At(new[] { (double)place["x"] - 60, 160 - (double)place["y"] });
            string[] bad = want.Where(w => t.Cell(name, w.Key) != w.Value).Select(w => w.Key + ": " + (t.Cell(name, w.Key) ?? "no such column")).ToArray();
            return bad.Length == 0 ? null : name + " (" + string.Join(", ", bad) + ")";
        }
        private static string Fine(string message, JObject place) => Wrong(message, place) ?? "as it should";

        private static JObject[] Some(string of, int from, int many) => Enumerable.Range(from, many).Select(k => Place(of + " place " + k, k)).ToArray();

        /// <summary>A wake whose ground names these things.</summary>
        private static JObject With(int n, string kind, params JObject[] things)
        {
            JObject g = Ground(null);
            g["siege"] = true;
            g["things"] = new JArray(things.Select(t => t.DeepClone()));
            JObject w = Wake(n, kind, g);
            if (kind == "event") w.Remove("about");
            return w;
        }

        private static void PlacesFoundLater()
        {
            JObject[] first = Some("first", 1, 2), start = Some("early", 5, 1), later = Some("later", 11, 3), last = Some("last", 17, 1), old = first.Concat(start).ToArray();
            using var t = new Talking("enemy");
            string one = t.Ask(With(1, "field", first)), two = t.Ask(With(2, "fight", old)), three = t.Ask(With(3, "event", old.Concat(later).ToArray())), four = t.Ask(With(4, "event", old.Concat(later).ToArray())), five = t.Ask(Event(5)), six = t.Ask(With(6, "event", last)), seven = t.Ask(Event(7));
            Check(first.All(p => Wrong(one, p) == null), "battle-siege.place-facts: with each named place its width, its room and the rest are told (" + Words(first.Select(p => Wrong(one, p)).Where(w => w != null)) + ")");
            Check(Wrong(two, start[0]) == null, "battle-siege.place-facts: one that is new when the fight begins is told once (" + Fine(two, start[0]) + ")");
            Check(later.All(p => Wrong(three, p) == null), "battle-siege.place-facts: places found in the fight come with the next wake, each once and with all that is known of it (" + Words(later.Select(p => Wrong(three, p)).Where(w => w != null)) + ")");
            Table since = Table.Of(three, Since), named = Table.Of(one, "NAMED PLACES");
            Check(since != null && named != null && since.Rows.Count == 3 && since.Heads.SequenceEqual(named.Heads), "contract: they stand in NAMED PLACES FOUND SINCE, with the columns of NAMED PLACES (" + (since == null ? "no such table" : string.Join(" | ", since.Heads)) + ")");
            Check(since != null && old.All(p => Rows(three, (string)p["name"]) == 0), "contract: and what an earlier message had isn't among them");
            Check(later.Concat(old).All(p => Rows(four, (string)p["name"]) + Rows(five, (string)p["name"]) == 0) && since != null && !four.Contains(Since) && !five.Contains(Since), "contract: each place comes once: the next messages have none, whether the wake lists them all again or none");
            Check(Wrong(six, last[0]) == null && later.Concat(old).All(p => Rows(six, (string)p["name"]) == 0) && Table.Of(six, Since)?.Rows.Count == 1, "contract: a wake that names only what is new brings that one (" + Fine(six, last[0]) + ")");
            Check(Rows(seven, "last place 17") == 0 && Rows(six, "last place 17") == 1, "contract: and once");
        }

        private static void PlacesToldAnew()
        {
            JObject[] first = Some("first", 1, 2), later = Some("later", 11, 3), last = Some("last", 17, 1);
            // the conversation has grown too long, and a new one begins
            using (var t = new Talking("enemy"))
            {
                t.Ask(With(1, "field", first));
                t.Ask(With(2, "fight", first));
                t.Tokens = 190000;
                t.Ask(With(3, "event", first.Concat(later).ToArray()));
                t.Tokens = 5000;
                string anew = t.Ask(With(4, "event", last)), after = t.Ask(Event(5)), more = t.Ask(With(6, "event", Some("sixth", 23, 1)));
                string[] wrong = first.Concat(later).Concat(last).Select(p => Wrong(anew, p)).Where(w => w != null).ToArray();
                Check(anew.Contains("THE BATTLE\n") && wrong.Length == 0, "battle-siege.place-facts: a conversation begun anew is told every place, each once (" + Words(wrong) + ")");
                Check(first.Concat(later).Concat(last).All(p => Rows(after, (string)p["name"]) + Rows(more, (string)p["name"]) == 0) && Rows(anew, "later place 11") == 1, "contract: and never again after it");
                Check(Wrong(more, Place("sixth place 23", 23)) == null, "contract: what is found after that comes once, too (" + Fine(more, Place("sixth place 23", 23)) + ")");
            }
            // the program was closed and started again: the conversation goes on, and so does what it has been told
            using (var t = new Talking("enemy"))
            {
                t.Ask(With(1, "field", first));
                t.Ask(With(2, "fight", first));
                t.Ask(With(3, "event", first.Concat(later).ToArray()));
                t.Start();
                string goes = t.Ask(With(4, "event", first.Concat(later).Concat(last).ToArray()));
                Check(!goes.Contains("THE BATTLE\n") && Wrong(goes, last[0]) == null && first.Concat(later).All(p => Rows(goes, (string)p["name"]) == 0), "contract: a new start of the program tells what is new and nothing twice (" + Fine(goes, last[0]) + "; again: " + Words(first.Concat(later).Select(p => (string)p["name"]).Where(n => Rows(goes, n) > 0)) + ")");
            }
        }

        private static void PlacesUnanswered()
        {
            JObject[] first = Some("first", 1, 2), later = Some("later", 11, 3);
            void Case(string what, Action<Talking> third)
            {
                using var t = new Talking("enemy");
                t.Ask(With(1, "field", first));
                t.Ask(With(2, "fight", first));
                third(t);
                string next = t.Ask(Event(4)), after = t.Ask(Event(5));
                string[] wrong = later.Select(p => Wrong(next, p)).Where(w => w != null).ToArray();
                Check(wrong.Length == 0 && first.All(p => Rows(next, (string)p["name"]) == 0), "battle-siege.place-facts: " + what + ": its places are told with the next one (" + Words(wrong) + ")");
                Check(wrong.Length == 0 && later.All(p => Rows(after, (string)p["name"]) == 0), "contract: " + what + ": and then not again");
            }
            // a message that got no answer isn't part of the conversation
            Case("a wake that was never answered", t => { t.Fails = 1; t.Slow = true; t.Ask(With(3, "event", later)); });
            Case("a wake that was overtaken by the next", t => t.Lay(With(3, "event", later)));
            // carried on in a new conversation within the same wake
            using (var t = new Talking("enemy"))
            {
                t.Ask(With(1, "field", first));
                t.Ask(With(2, "fight", first));
                t.Fails = 1;
                string again = t.Ask(With(3, "event", first.Concat(later).ToArray())), next = t.Ask(Event(4));
                string[] wrong = first.Concat(later).Select(p => Wrong(again, p)).Where(w => w != null).ToArray();
                Check(again.Contains("THE BATTLE\n") && wrong.Length == 0, "battle-siege.place-facts: when a conversation can't be carried on, the new one is told every place, each once (" + Words(wrong) + ")");
                Check(wrong.Length == 0 && first.Concat(later).All(p => Rows(next, (string)p["name"]) == 0), "contract: and never again after it");
            }
            // an answer that can't be read: the message did arrive
            using (var t = new Talking("enemy"))
            {
                t.Ask(With(1, "field", first));
                t.Ask(With(2, "fight", first));
                t.Reply = m => "these are no orders";
                t.Ask(With(3, "event", first.Concat(later).ToArray()));
                t.Reply = null;
                string next = t.Ask(Event(4));
                Check(t.Messages.Count(m => Rows(m, "later place 11") == 1) == 1 && Rows(next, "later place 11") == 0, "contract: a message whose answer couldn't be read has been told all the same (" + t.Messages.Count(m => Rows(m, "later place 11") > 0) + " messages with it)");
            }
        }

        private static void PlacesForMyLieutenant()
        {
            JObject[] first = Some("first", 1, 2), later = Some("later", 11, 3);
            JObject W(int n, params JObject[] things) { JObject g = Ground(null); g["siege"] = true; g["things"] = new JArray(things.Select(x => x.DeepClone())); return Mine(n, g); }
            using var t = new Talking("lieutenant");
            string one = t.Ask(W(1, first)), two = t.Ask(W(2, first)), three = t.Ask(W(3, first.Concat(later).ToArray())), four = t.Ask(W(4, first.Concat(later).ToArray()));
            Check(first.All(p => Wrong(one, p) == null && Rows(two, (string)p["name"]) == 0), "battle-siege.place-facts: my lieutenant is told each named place once (" + Words(first.Select(p => Wrong(one, p)).Where(w => w != null)) + ")");
            Check(later.All(p => Wrong(three, p) == null && Rows(four, (string)p["name"]) == 0), "battle-siege.place-facts: and those found later with my next words, once (" + Words(later.Select(p => Wrong(three, p)).Where(w => w != null)) + ")");
        }

        // ---------------------------------------------------------------- the numbers of the message

        /// <summary>One moment of a siege in which every number is another one, so that each can be found again.</summary>
        internal static JObject Siege()
        {
            JObject g = Ground(null);
            g["siege"] = true;
            g["gate_side"] = "left";
            g["things"] = new JArray(
                JObject.Parse("{\"name\": \"outer gate\", \"kind\": \"gate\", \"side\": \"left\", \"state\": \"shut\", \"x\": 250.0, \"y\": 230.0, \"z\": 3.0, \"width\": 9.0, \"hp\": 0.83}"),
                JObject.Parse("{\"name\": \"right wall\", \"kind\": \"wall\", \"side\": \"right\", \"state\": \"breached\", \"x\": 252.0, \"y\": 90.0, \"z\": 3.0, \"width\": 12.0}"),
                JObject.Parse("{\"name\": \"catapult\", \"kind\": \"engine\", \"state\": \"the game chooses\", \"crew\": \"archers\", \"x\": 262.0, \"y\": 180.0, \"z\": 3.0, \"hp\": 0.74, \"shots\": 19, \"can_hit\": [\"their archers 3\", \"their ram\"]}"),
                JObject.Parse("{\"name\": \"ballista\", \"kind\": \"engine\", \"state\": \"aims at their infantry\", \"x\": 264.0, \"y\": 140.0, \"z\": 3.0, \"hp\": 0.77, \"shots\": 28, \"can_hit\": []}"),
                JObject.Parse("{\"name\": \"their ram\", \"kind\": \"ram\", \"side\": \"left\", \"state\": \"on its way\", \"x\": 211.0, \"y\": 222.0, \"z\": 3.0, \"hp\": 0.91}"),
                JObject.Parse("{\"name\": \"wall stretch 1\", \"kind\": \"place\", \"side\": \"right\", \"x\": 253.0, \"y\": 109.0, \"z\": 9.0, \"width\": 27.0, \"deep\": 2.8, \"line\": 14, \"room\": 21, \"says\": \"a stretch of the way along the wall\"}"),
                JObject.Parse("{\"name\": \"stair 1\", \"kind\": \"place\", \"side\": \"right\", \"x\": 266.0, \"y\": 113.0, \"z\": 5.0, \"width\": 5.0, \"says\": \"a stair\"}"));
            JObject w = Wake(1, "fight", g);
            w["about"]["siege"] = true;
            w["changes"] = new JArray(Changed);
            w["moment"] = JObject.Parse(@"{""t"": 96.0, ""to_come"": 3017, ""fallen"": 1051, ""their_fallen"": 67, ""their_to_come"": 8900, ""to_engines"": 33, ""their_to_engines"": 58, ""new_men_at"": [226, -29], ""general"": null,
              ""own"": [
                {""name"": ""infantry"", ""slot"": 0, ""kind"": ""infantry"", ""men"": 367, ""had"": 983, ""fallen"": 131, ""fled"": 137, ""running"": 39, ""at"": [211, -23], ""map"": [271, 183], ""facing"": [-0.8, 0.6], ""width"": 47, ""depth"": 13, ""speed"": 0, ""shape"": ""line"", ""order"": ""holds its ground"",
                 ""morale"": 71, ""arrows"": 337, ""shields"": 167, ""spears"": 173, ""javelins"": 179, ""captain"": ""Rukhash"", ""where"": ""inside"",
                 ""there"": 113, ""on_wall"": 17, ""nearest"": ""their archers"", ""gap"": 37, ""contact"": [], ""centre"": [163, -36], ""block"": [24, 31], ""moved_on"": 353, ""felled"": {""arrows"": 307, ""engines"": 311, ""hand"": 313, ""other"": 317}},
                {""name"": ""archers"", ""slot"": 1, ""kind"": ""archers"", ""men"": 191, ""had"": 397, ""fallen"": 181, ""fled"": 197, ""running"": 41, ""at"": [193, 51], ""map"": [253, 109], ""facing"": [-0.8, 0.6], ""width"": 26, ""depth"": 7, ""speed"": 0, ""shape"": ""line"", ""order"": ""goes to wall stretch 1"",
                 ""morale"": 73, ""arrows"": 4271, ""shields"": 139, ""spears"": 149, ""javelins"": 127, ""captain"": ""Gorbag"", ""where"": ""inside"",
                 ""there"": 22, ""room"": 22, ""on_wall"": 11, ""nearest"": ""their infantry"", ""gap"": 43, ""contact"": []}],
              ""theirs"": [
                {""name"": ""their infantry"", ""slot"": 0, ""kind"": ""infantry"", ""men"": 1201, ""at"": [157, -31], ""map"": [217, 191], ""facing"": [0.6, -0.8], ""width"": 79, ""depth"": 8, ""speed"": 0, ""shape"": ""line"", ""where"": ""outside"", ""nearest"": ""archers"", ""gap"": 53},
                {""name"": ""their archers"", ""slot"": 1, ""kind"": ""archers"", ""men"": 401, ""at"": [103, 61], ""map"": [163, 99], ""facing"": [0.6, -0.8], ""width"": 85, ""depth"": 6, ""speed"": 0, ""shape"": ""loose"", ""where"": ""outside"", ""nearest"": ""infantry"", ""gap"": 59}]}");
            return w;
        }

        /// <summary>What the module says has changed: the room hands it on word for word.</summary>
        private static readonly string[] Changed =
        {
            "infantry has lost 128 of its 383 men since the last wake; brought down by arrows and javelins 110, engines 35, weapons in the hand 8, something else 2", "infantry has lost its captain, Dramthak", "archers has arrived: 20 of its 178 men stand at its place, there is no ground for more",
            "your new men arrive at [226, -29]", "gate guard is gone: of the 618 men it has had 3 fell, 122 fled and 493 had gone to other formations"
        };
        private static string WithoutChanged(string message) => Changed.Aggregate(message, (m, l) => m.Replace(l, ""));

        private const string Own = "YOUR FORMATIONS", Theirs = "THEIR FORMATIONS", Castle = "THE CASTLE AND THE ENGINES", Named = "NAMED PLACES";

        private static void EachNumber()
        {
            using var t = new Talking("enemy");
            string message = t.Ask(Siege()), rest = WithoutChanged(message);
            string[] gone = Changed.Where(l => !message.Contains(l)).ToArray();
            Check(gone.Length == 0, "battle-talk.what-felled-them: what has changed is handed on word for word: by what they fell, the captain, the arrival, the new men, where the others went (" + Words(gone) + ")");

            // each number stands in its own cell, and nowhere else in the whole message
            void Only(string id, double number, params (string heading, string row, string head)[] cells)
            {
                int all = Numbers(rest).Count(v => v == number);
                string[] missing = cells.Where(c => Table.Of(rest, c.heading)?.Cell(c.row, c.head) is not string cell || !Numbers(cell).Contains(number)).Select(c => c.row + ", " + c.head + ": " + (Table.Of(rest, c.heading)?.Cell(c.row, c.head) ?? "no such column")).ToArray();
                Check(missing.Length == 0 && all == cells.Length, id + ": " + Js.N(number) + " stands under \"" + cells[0].head + "\" of " + cells[0].row + " and nowhere else (" + (missing.Length > 0 ? Words(missing) : all + " times in the message, " + cells.Length + " expected") + ")");
            }
            Only("contract", 367, (Own, "infantry", "men"), (Own, "infantry", "at its place"));
            Only("contract", 191, (Own, "archers", "men"), (Own, "archers", "at its place"));
            foreach ((string row, string head, double n) in new[]
            {
                ("infantry", "has had", 983.0), ("infantry", "fallen", 131), ("infantry", "fled", 137), ("infantry", "running now", 39), ("infantry", "morale", 71), ("infantry", "arrows left", 337), ("infantry", "men with shields", 167), ("infantry", "men with spears", 173), ("infantry", "javelins left", 179),
                ("archers", "has had", 397), ("archers", "fallen", 181), ("archers", "fled", 197), ("archers", "running now", 41), ("archers", "morale", 73), ("archers", "arrows left", 4271), ("archers", "men with shields", 139), ("archers", "men with spears", 149), ("archers", "javelins left", 127)
            }) Only("contract", n, (Own, row, head));
            Only("battle-talk.arrived", 113, (Own, "infantry", "at its place"));
            Only("battle-talk.on-the-wall", 17, (Own, "infantry", "on the wall"));
            Only("battle-talk.on-the-wall", 11, (Own, "archers", "on the wall"));
            Only("battle-words.block", 37, (Own, "infantry", "nearest of theirs"));
            Only("battle-words.block", 43, (Own, "archers", "nearest of theirs"));
            Only("battle-words.block", 53, (Theirs, "their infantry", "nearest of yours"));
            Only("battle-words.block", 59, (Theirs, "their archers", "nearest of yours"));
            Only("battle-words.block", 24, (Own, "infantry", "its men stand"));
            Only("battle-words.block", 163, (Own, "infantry", "its men stand"));
            Only("contract", 1201, (Theirs, "their infantry", "men"));
            Only("contract", 401, (Theirs, "their archers", "men"));
            Only("battle-siege.place-facts", 21, (Named, "wall stretch 1", "men who have ground there"));
            Only("contract", 14, (Named, "wall stretch 1", "men in one rank"));
            Only("contract", 27, (Named, "wall stretch 1", "wide, m"));
            Only("contract", 19, (Castle, "catapult", "shots left"));
            Only("contract", 28, (Castle, "ballista", "shots left"));
            foreach ((string what, double n) in new[] { ("moved on", 353.0), ("felled by arrows", 307), ("felled by engines", 311), ("felled in hand", 313), ("felled by something else", 317) })
                Check(Numbers(rest).All(v => v != n), "contract: the count \"" + what + "\" stands only in the lines on what has changed (" + Js.N(n) + ")");

            // and the cells themselves
            string Cell(string heading, string row, string head) => Table.Of(message, heading)?.Cell(row, head) ?? "no such column";
            Check(Cell(Own, "infantry", "at its place") == "113 of 367", "battle-talk.arrived: where nothing is known of too little ground, the cell says how many of how many (" + Cell(Own, "infantry", "at its place") + ")");
            Check(Cell(Own, "archers", "at its place") == "22 of 191, ground for 22", "battle-siege.too-many-men: when fewer have ground there than it has men, it says how many (" + Cell(Own, "archers", "at its place") + ")");
            Check(Cell(Own, "infantry", "its men stand") == "24 x 31 m about [163, -36]", "contract: where its men stand is told as it is (" + Cell(Own, "infantry", "its men stand") + ")");
            Check(Cell(Own, "infantry", "nearest of theirs") == "their archers, 37 m" && Cell(Theirs, "their infantry", "nearest of yours") == "archers, 53 m", "contract: the nearest is the one the game names, not the one the places in the table would give (" + Cell(Own, "infantry", "nearest of theirs") + " / " + Cell(Theirs, "their infantry", "nearest of yours") + ")");
            string hit = Cell(Castle, "catapult", "could hit now");
            Check(hit == "their archers 3, their ram", "battle-talk.engines-told: what an engine could hit is told (" + hit + ")");
            Check(hit != "no such column" && new[] { "ballista", "outer gate", "their ram" }.All(n => !Regex.IsMatch(Cell(Castle, n, "could hit now"), "their|column|null|\\[")), "battle-talk.engines-told: and none where it could hit nothing or is no engine (" + Cell(Castle, "ballista", "could hit now") + ")");
            Check(Cell(Castle, "catapult", "state") == "the game chooses", "battle-talk.engines-told: an engine in the game's hands is told as such (" + Cell(Castle, "catapult", "state") + ")");
            Check(Whole(message, "Fallen so far: yours 1051 (33 to engines), theirs 67 (58 to engines)"), "battle-talk.the-score: the fallen of both armies are told, and how many of them the engines brought down (" + Short(Line(message, null, "(?i)fallen so far")) + ")");
            Check(Whole(message, "Still to come: yours 3017, theirs 8900"), "battle-talk.the-score: and who is still to come (" + Short(Line(message, null, "(?i)still to come")) + ")");
            foreach (double n in new[] { 1051.0, 67, 33, 58, 3017, 8900 }) Check(Numbers(rest).Count(v => v == n) == 1, "contract: " + Js.N(n) + " stands once in the message (" + Numbers(rest).Count(v => v == n) + ")");
            Check(message.Contains("Your general: not on the field"), "battle-safety.really-lives: a general who has fallen is told as gone (" + Short(Line(message, null, "general")) + ")");

            // few there, though more would have ground
            using var few = new Talking("enemy");
            JObject w = Siege();
            w["moment"]["own"][1]["there"] = 9;
            string cell = Table.Of(few.Ask(w), Own)?.Cell("archers", "at its place");
            Check(cell == "9 of 191, ground for 22", "contract: the cell gives the numbers and no judgement, also when more would have ground (" + (cell ?? "no such column") + ")");
            w = Siege();
            w["moment"]["own"][1]["room"] = 191;
            cell = Table.Of(few.Ask(Renumbered(w, 2)), Own)?.Cell("archers", "at its place");
            Check(cell == "22 of 191", "contract: with ground for all of them it isn't mentioned (" + (cell ?? "no such column") + ")");
        }
        private static JObject Renumbered(JObject wake, int n) { wake["n"] = n; return wake; }

        private static void NumbersLeftOut()
        {
            string Told(Action<JObject> change) { using var t = new Talking("enemy"); JObject w = Siege(); change(w); return t.Ask(w); }
            const string minusOne = @"(?<![\d.])-1(?![\d.])", nothingKnown = @"\bnull\b|\bNaN\b|\bundefined\b";
            string whole = Told(w => { });
            int minus = Regex.Matches(whole, minusOne).Count;
            JObject F(JObject w, int i, string side = "own") => (JObject)w["moment"][side][i];
            void Out(string id, string what, Action<JObject> change, string heading, string row, string head, params double[] numbers)
            {
                string m = Told(change), cell = Table.Of(m, heading)?.Cell(row, head);
                bool was = numbers.All(n => Numbers(WithoutChanged(whole)).Contains(n)) && Table.Of(whole, heading)?.Cell(row, head) != null;
                string odd = Regex.Match(m, nothingKnown).Value;
                bool clean = Regex.Matches(m, minusOne).Count == minus && odd.Length == 0 && numbers.All(n => !Numbers(WithoutChanged(m)).Contains(n));
                bool nothing = cell == null || Regex.IsMatch(cell, @"^[-?]?$");
                Check(was && clean && nothing && Table.Of(m, Own)?.Rows.Count == 2, id + ": " + what + " isn't known: nothing stands there, no -1, no 0, no null (" + (cell ?? "no such column") + (was ? "" : "; it wasn't told when known either") + (clean ? "" : "; " + odd + " -1 or the number is still there") + ")");
            }
            Out("battle-talk.arrived", "how many are at their place", w => F(w, 0).Remove("there"), Own, "infantry", "at its place", 113);
            Out("battle-talk.arrived", "how many are at their place, though not how many have ground there", w => F(w, 1).Remove("there"), Own, "archers", "at its place", 22);
            Out("battle-talk.arrived", "how many are at their place (null)", w => F(w, 0)["there"] = null, Own, "infantry", "at its place", 113);
            Out("battle-talk.on-the-wall", "how many are on the wall", w => F(w, 0).Remove("on_wall"), Own, "infantry", "on the wall", 17);
            Out("battle-talk.on-the-wall", "how many are on the wall, of any formation", w => { F(w, 0).Remove("on_wall"); F(w, 1).Remove("on_wall"); }, Own, "infantry", "on the wall", 17);
            Out("battle-words.block", "the men's own ground", w => { F(w, 0).Remove("centre"); F(w, 0).Remove("block"); }, Own, "infantry", "its men stand", 24, 163);
            Out("battle-words.block", "the size of the men's own ground", w => F(w, 0).Remove("block"), Own, "infantry", "its men stand", 24, 163);
            Out("battle-words.block", "the middle of the men's own ground", w => F(w, 0).Remove("centre"), Own, "infantry", "its men stand", 24, 163);
            Out("battle-siege.place-facts", "how many have ground at a place", w => ((JObject)w["ground"]["things"][5]).Remove("room"), Named, "wall stretch 1", "men who have ground there", 21);
            Out("battle-talk.engines-told", "what an engine could hit", w => { ((JObject)w["ground"]["things"][2]).Remove("can_hit"); ((JObject)w["ground"]["things"][3]).Remove("can_hit"); }, Castle, "catapult", "could hit now");

            // the armies' numbers: -1 or left out
            foreach (bool gone in new[] { false, true })
            {
                (string what, string[] names, string[] stays, string never)[] cases =
                {
                    ("the fallen on both sides", new[] { "fallen", "their_fallen", "to_engines", "their_to_engines" }, new string[0], "(?i)fallen so far.*\\d"), ("their fallen", new[] { "their_fallen", "their_to_engines" }, new[] { "yours 1051 (33 to engines)" }, "(?i)fallen so far.*theirs \\d"),
                    ("whom the engines brought down", new[] { "to_engines", "their_to_engines" }, new[] { "yours 1051", "theirs 67" }, "(?i)fallen so far.*engines"), ("whom of theirs the engines brought down", new[] { "their_to_engines" }, new[] { "yours 1051 (33 to engines)", "theirs 67" }, "(?i)fallen so far.*theirs 67 \\("),
                    ("who of theirs is still to come", new[] { "their_to_come" }, new[] { "3017" }, "(?i)still to come.*theirs \\d"), ("who is still to come at all", new[] { "to_come", "their_to_come" }, new string[0], "(?i)still to come.*\\d")
                };
                foreach ((string what, string[] names, string[] stays, string never) in cases)
                {
                    string m = Told(w => { foreach (string n in names) if (gone) ((JObject)w["moment"]).Remove(n); else w["moment"][n] = -1; });
                    bool clean = Regex.Matches(m, minusOne).Count == minus && !Regex.IsMatch(m, nothingKnown);
                    string lines = string.Join(" / ", new[] { Line(m, null, "(?i)fallen so far"), Line(m, null, "(?i)still to come") }.Select(Short));
                    Check(clean && stays.All(m.Contains) && Line(m, null, never) == null, "battle-talk.the-score: " + what + " isn't known (" + (gone ? "left out" : "-1") + "): nothing stands for it, and the rest stays (" + lines + ")");
                }
            }
            // in an open field nobody speaks of walls
            string field = Told(w => { w["ground"]["siege"] = false; w["about"]["siege"] = false; w["ground"]["things"] = new JArray(); foreach (JObject f in w["moment"]["own"]) f.Remove("on_wall"); });
            Check(!Regex.IsMatch(field, @"\| on the wall|could hit now|to wait is marked", RegexOptions.IgnoreCase), "contract: in the open field there is no word of walls, engines and waiting places (" + Short(Line(field, null, @"(?i)\| on the wall|could hit now|marked")) + ")");
        }

        /// <summary>"its men stand" is told only when they stand elsewhere than their ranks are planned: front at [200, 0], 20 wide and 10 deep, facing ahead, so the ranks' middle is [195, 0].</summary>
        private static void MenStand()
        {
            string Cell(double ahead, double beside, double wide, double deep)
            {
                using var t = new Talking("enemy");
                JObject w = Siege(), f = (JObject)w["moment"]["own"][0];
                f["at"] = new JArray(200.0, 0.0); f["map"] = new JArray(260.0, 160.0); f["facing"] = new JArray(1.0, 0.0); f["width"] = 20.0; f["depth"] = 10.0;
                f["centre"] = new JArray(ahead, beside); f["block"] = new JArray(wide, deep);
                Table own = Table.Of(t.Ask(w), Own);
                return own?.Row("infantry") == null ? "no row" : own.Cell("infantry", "its men stand");
            }
            foreach ((string what, double a, double b, double wide, double deep) in new[] { ("just as planned", 195.0, 0.0, 20.0, 10.0), ("7 m beside it", 195.0, 7.0, 20.0, 10.0), ("7 m behind it", 188.0, 0.0, 20.0, 10.0), ("a little wider and deeper", 195.0, 0.0, 29.0, 14.0), ("much narrower", 195.0, 0.0, 6.0, 4.0) })
            { string c = Cell(a, b, wide, deep); Check(c == null || Regex.IsMatch(c, @"^[-?]?$"), "contract: men who stand " + what + " get no word of it (" + (c ?? "no such column") + ")"); }
            foreach ((string what, double a, double b, double wide, double deep, string text) in new[] { ("9 m beside it", 195.0, 9.0, 20.0, 10.0, "20 x 10 m about [195, 9]"), ("9 m behind it", 186.0, 0.0, 20.0, 10.0, "20 x 10 m about [186, 0]"), ("more than half as wide again", 195.0, 0.0, 31.0, 10.0, "31 x 10 m about [195, 0]"), ("more than half as deep again", 195.0, 0.0, 20.0, 16.0, "20 x 16 m about [195, 0]"), ("in a narrow column", 195.0, 0.0, 5.0, 92.0, "5 x 92 m about [195, 0]") })
            { string c = Cell(a, b, wide, deep); Check(c == text, "contract: of men who stand " + what + " it is told, " + text + " (" + (c ?? "no such column") + ")"); }
        }

        private static void ClearShots()
        {
            const string shots = @"clear[ _]shots?|own men in the way|friend_in_way";
            using var t = new Talking("enemy");
            JObject w = Siege();
            // an older module may still write them
            foreach (JObject f in w["moment"]["own"]) { f["clear_shot"] = 87; f["friend_in_way"] = 89; }
            string message = t.Ask(w);
            Check(Table.Of(message, Own)?.Rows.Count == 2 && !Regex.IsMatch(message, shots, RegexOptions.IgnoreCase) && Numbers(message).All(n => n != 87 && n != 89), "battle-talk.sure-numbers: the message has no word and no number on clear shots (" + Short(Regex.Match(message, "(?i)" + shots).Value) + ")");
            foreach ((string whose, string text) in new[] { ("the agent's instructions", Role.Enemy.Instructions("English")), ("my lieutenant's instructions", Role.For("lieutenant").Instructions("English")), ("the tools", ToolList()) })
            { Match m = Regex.Match(text, shots, RegexOptions.IgnoreCase); Check(text.Length > 500 && !m.Success, "battle-talk.sure-numbers: nor have " + whose + " (" + (m.Success ? text.Substring(Math.Max(0, m.Index - 60), 100).Replace("\n", " ") : "none") + ")"); }
        }

        // ---------------------------------------------------------------- a castle's places and sides

        private static void BehindOnlyMarked()
        {
            const string pattern = @"^No place to wait is marked behind: (?<which>.+?)\. The place of a gate or wall is the opening itself\.$";
            foreach ((string[] marked, string[] without) in new[] { (new string[0], new[] { "outer gate", "right wall", "left wall" }), (new[] { "outer gate" }, new[] { "right wall", "left wall" }), (new[] { "right wall", "left wall" }, new[] { "outer gate" }), (new[] { "outer gate", "right wall", "left wall" }, new string[0]) })
            {
                using var t = new Talking("enemy");
                JObject w = Siege();
                var things = (JArray)w["ground"]["things"];
                things.Add(JObject.Parse("{\"name\": \"left wall\", \"kind\": \"wall\", \"side\": \"left\", \"state\": \"whole\", \"x\": 250.0, \"y\": 260.0, \"z\": 9.0, \"width\": 14.0}"));
                foreach (string name in marked) things.Add(new JObject { ["name"] = "behind the " + name, ["kind"] = "place", ["side"] = "left", ["x"] = 275.0, ["y"] = 240.0, ["z"] = 3.0, ["width"] = 8.0 });
                string message = t.Ask(w), line = Line(message, null, pattern), how = marked.Length == 0 ? "none marked" : "marked behind " + string.Join(", ", marked);
                string[] told = line == null ? new string[0] : Regex.Match(line, pattern).Groups["which"].Value.Split(new[] { ", " }, StringSplitOptions.None);
                Check(told.OrderBy(n => n).SequenceEqual(without.OrderBy(n => n)) && (line != null || without.Length == 0 && !Regex.IsMatch(message, "to wait is marked", RegexOptions.IgnoreCase)), "battle-siege.behind-only-marked: every gate and wall without a waiting place is named, " + how + " (" + (line ?? Line(message, null, "(?i)to wait") ?? "nothing said") + ")");
                string[] invented = without.Where(n => Regex.IsMatch(message, "behind the " + n, RegexOptions.IgnoreCase)).ToArray();
                Check(invented.Length == 0 && marked.All(n => Rows(message, "behind the " + n) == 1), "battle-siege.behind-only-marked: only the marked ones have a name, " + how + " (invented: " + Words(invented) + ")");
            }
            // and the name is unknown in a question as well
            string folder = New("map");
            Hill.Write(folder);
            JObject wake = Wake(1, "fight", Ground(folder));
            wake["ground"]["things"] = new JArray(JObject.Parse("{\"name\": \"outer gate\", \"kind\": \"gate\", \"side\": \"left\", \"state\": \"shut\", \"x\": 250.0, \"y\": 230.0, \"z\": 0.0, \"width\": 9.0}"));
            using var r = new Real(Elsewhere(), Step(1, Tool("check_spot", "{\"at\": \"behind the outer gate\", \"see\": [[100, 0]], \"for\": \"archers\"}"), Tool("check_spot", "{\"at\": \"outer gate\", \"see\": [[100, 0]], \"for\": \"archers\"}")));
            r.Ask(1, wake);
            List<string> asked = r.Told(1, "check_spot");
            Check(asked.Count == 2 && asked[0].Contains("behind the outer gate") && !Regex.IsMatch(asked[0], @"\bspot \d") && Regex.IsMatch(asked[1], @"\bspot \d"), "battle-siege.behind-only-marked: a question about a place nobody marked is refused by its name, and one about the gate itself is answered (" + Short(asked.FirstOrDefault()) + " / " + Short(asked.LastOrDefault()) + ")");
        }

        private static void Sides()
        {
            foreach (string order in new[] { "storm", "hold side", "take back" })
                foreach (string side in new[] { "left", "middle", "right", "gate" })
                {
                    BattleAnswer a = BattleAnswers.Read("{\"wake\": 1, \"orders\": [{\"formation\": \"infantry\", \"do\": \"" + order + "\", \"side\": \"" + side + "\"}]}");
                    Check(a.Orders.Count == 1 && a.Faults.Count == 0 && a.Orders[0].Side == side, "battle-siege.side: \"" + order + "\" at \"" + side + "\" is understood (" + (a.Orders.Count == 0 ? "no order" : a.Orders[0].Side) + "; " + Words(a.Faults) + ")");
                }
            foreach ((string whose, string text) in new[] { ("agent", Role.Enemy.Instructions("English")), ("lieutenant", Role.For("lieutenant").Instructions("English")) })
            {
                string about = Sentences(text).FirstOrDefault(s => Regex.IsMatch(s, "\\bleft\\b.*\\bmiddle\\b.*\\bright\\b"));
                Check(about != null && !Regex.IsMatch(text, "\"left\", \"gate\" (and|or) \"right\""), "battle-siege.side: the " + whose + " is told that the sides are the left, the middle and the right (" + Short(about ?? Sentences(text).FirstOrDefault(s => s.Contains("its sides"))) + ")");
                string gate = Sentences(text).FirstOrDefault(s => Regex.IsMatch(s, "\"gate\"") && Regex.IsMatch(s, "\\bside\\b") && !Regex.IsMatch(s, "\"left\", \"gate\"") && !s.Contains("\"kind\""));
                Check(gate != null, "battle-siege.gate-any-side: and that \"gate\" means the side on which the gate lies (" + Short(gate) + ")");
            }
        }

        // ---------------------------------------------------------------- the end

        private const string LostWalls = "the walls are lost, and enough of your men got away to the keep: a fight there follows, which you don't command", WonWalls = "the walls are won, and enough of theirs got away to the keep: a fight there follows, which you don't command", Undecided = "it was left before it was decided", NoVictor = "it ended undecided";
        /// <summary>The game's own words for an end that an older battle's over.json can hold.</summary>
        private static readonly string[] Raw = { "DefenderPullBack", "None" };

        private static void EndInTheSession()
        {
            foreach (string end in new[] { "you won", "they won", "you retreated", "they retreated", LostWalls, WonWalls, Undecided, NoVictor }.Concat(Raw))
                using (var t = new Talking("enemy"))
                {
                    t.Reply = m => m.Contains("session after it") ? "{\"notes\": \"it is over\", \"summary\": \"S\"}" : null;
                    t.Ask(Wake(1, "fight", Ground(null)));
                    t.End(end);
                    Review.Write(t.Folder, out _);
                    string message = t.Messages.LastOrDefault(m => m.Contains("session after it")), told = Line(message, "HOW IT ENDED", ".");
                    if (!Raw.Contains(end)) { Check(told != null && told.Contains(end), "battle-after.end-in-words: the agent looks back at \"" + Short(end) + "\" (" + Short(told) + ")"); continue; }
                    string[] files = Directory.GetFiles(t.Dir, "*", SearchOption.AllDirectories).Where(f => !f.EndsWith("over.json") && !f.EndsWith(".png") && Regex.IsMatch(Js.ReadText(f) ?? "", "\\b" + end + "\\b[.,:]")).Select(Path.GetFileName).ToArray();
                    Check(told != null && !Regex.IsMatch(told, "\\b" + end + "\\b") && files.Length == 0, "battle-after.end-in-words: an older battle's \"" + end + "\" reaches no message, page or note (" + Short(told) + "; in: " + Words(files) + ")");
                    if (end == "DefenderPullBack") Check(told != null && told.Contains("keep"), "battle-after.end-in-words: it says that men drew back to the keep (" + Short(told) + ")");
                }
        }

        private static void EndOnMyPage()
        {
            string Head(string side, string end, string army)
            {
                string folder = Path.Combine(New("page"), One);
                Directory.CreateDirectory(folder);
                JObject wake = side == "enemy" ? Wake(1, "fight", Ground(null)) : Mine(1, Ground(null));
                wake["about"]["siege"] = true; wake["about"]["side"] = army;
                File.WriteAllText(Path.Combine(folder, "wake-001.json"), wake.ToString());
                File.WriteAllText(Path.Combine(folder, "answer-001.json"), "{\"n\": 1, \"ok\": true, \"seconds\": 3, \"answer\": {\"wake\": 1, \"say\": \"yes\"}}");
                File.WriteAllText(Path.Combine(folder, "over.json"), new JObject { ["t"] = 912.7, ["result"] = end, ["recording"] = null }.ToString());
                string path = Review.Write(folder, out string fault);
                if (path == null) return "no page: " + fault;
                string page = File.ReadAllText(path);
                int from = Math.Max(0, page.IndexOf("<main>", StringComparison.Ordinal)), to = page.IndexOf("<section", StringComparison.Ordinal);
                return WebUtility.HtmlDecode(Regex.Replace(page.Substring(from, to - from), "<[^>]+>", " ")).Trim();
            }
            void Reads(string side, string end, string should, string never, string army = "defender")
            {
                string head = Head(side, end, army), ended = Regex.Match(head, "(?s)It ended.*").Value;
                Check(Regex.IsMatch(head, should, RegexOptions.IgnoreCase) && !Regex.IsMatch(head, never, RegexOptions.IgnoreCase), "battle-after.end-in-words: the page on " + (side == "enemy" ? "the enemy's agent" : "my lieutenant") + " says from my side how it ended, \"" + end + "\", " + army + " (" + Short(ended.Length > 0 ? ended : head) + ")");
            }
            // the enemy's agent: its "you" is my enemy
            Reads("enemy", "they won", @"\bI won\b", @"they won|you won");
            Reads("enemy", "you won", @"agent won|\bI lost\b|enemy won|they won", @"\bI won\b|you won");
            Reads("enemy", "they retreated", @"\bI retreated\b", @"they retreated|you retreated");
            Reads("enemy", "you retreated", @"agent retreated|enemy retreated|they retreated", @"\bI retreated\b|you retreated");
            Reads("enemy", LostWalls, @"\bkeep\b", @"walls are lost|your men|you don't command");
            Reads("enemy", WonWalls, @"\bkeep\b", @"walls are won|enough of theirs|you don't command", "attacker");
            Reads("enemy", Undecided, @"before it was decided", @"\bI won\b|you won|agent won");
            Reads("enemy", NoVictor, @"undecided", @"\bI won\b|you won|agent won");
            Reads("enemy", "DefenderPullBack", @"\bkeep\b", @"pull ?back|your men");
            Reads("enemy", "None", @"It ended", @"\bNone\b|\bwon\b|\blost\b");
            // my lieutenant: its "you" is me
            Reads("lieutenant", "you won", @"\b(I|you|we) won\b", @"they won|enemy won|lieutenant won");
            Reads("lieutenant", "they won", @"they won|enemy won|\b(I|we) lost\b", @"\bI won\b|you won|we won");
            Reads("lieutenant", "you retreated", @"\b(I|you|we) retreated\b", @"they retreated|enemy retreated|lieutenant retreated");
            Reads("lieutenant", LostWalls, @"\bkeep\b", @"walls are won|lieutenant's men");
            Reads("lieutenant", WonWalls, @"\bkeep\b", @"walls are lost|enough of (my|your|our) men", "attacker");
            Reads("lieutenant", "DefenderPullBack", @"\bkeep\b", @"pull ?back");
        }

        // ---------------------------------------------------------------- the instructions

        /// <summary>Facts, and as facts. Whether they read well is for a reader; so the sentence that was found is printed.</summary>
        private static void Taught()
        {
            foreach ((string whose, string text) in new[] { ("the agent", Role.Enemy.Instructions("English")), ("my lieutenant", Role.For("lieutenant").Instructions("English")) })
            {
                string[] all = Sentences(text).ToArray();
                void Fact(string id, string what, params string[] words)
                {
                    // in one sentence, or in two that follow each other
                    bool Has(string s) => words.All(w => Regex.IsMatch(s, w, RegexOptions.IgnoreCase));
                    string found = all.Where(Has).OrderBy(s => s.Length).FirstOrDefault() ?? all.Zip(all.Skip(1), (a, b) => a + " " + b).Where(Has).OrderBy(s => s.Length).FirstOrDefault();
                    Check(found != null, id + ": " + whose + " is told " + what + " (" + (found ?? "not found") + ")");
                    Match advice = Regex.Match(found ?? "", @"\b(should|ought|better|best to|avoid|beware|never (stand|put|send|place)|don't (stand|put|send|place|let)|do not|make sure|keep your|you must|must not|wise|advisable)\b", RegexOptions.IgnoreCase);
                    if (found != null) Check(!advice.Success, id + ": as a fact, not as advice, " + whose + " (" + (advice.Success ? advice.Value : "no word of it") + ")");
                }
                Fact("battle-siege.breach-open", "that men in a breach can be shot from outside", @"\bbreach", @"\bshot\b|\bshoot|\barrows\b", @"\boutside\b|\binto\b|\bthrough\b|both ways");
                Fact("battle-siege.no-waiting-mark", "that many castles mark no place to wait behind a gate or wall", @"\bmark(s|ed)?\b", @"\bwait", @"\bno\b|\bnone\b|\bnot\b", @"\bgate\b|\bwall\b");
                Fact("battle-siege.ram-stops", "that the ram stops at the outer gate", @"\bram\b", @"outer gate", @"inner (gate|one)");
                Fact("battle-siege.up-a-wall", "that men are up a wall in about half a minute", @"half a minute|30 seconds|thirty seconds", @"\bwall\b");
                Fact("battle-game.field-full", "that both sides are filled up again", @"both (sides|armies)|either (side|army)|each (side|army)", @"\brefill|filled up|fill up|new men|replac|\bcome as men fall", @"\bfield\b|\bfixed\b|\bnumber\b|\bfull\b");
                Fact("battle-siege.gate-any-side", "that the gate can lie on any side", @"\bgate\b", @"\b(any|each|either|whichever)\b[^.]*\bsides?\b|\bside\b[^.]*\bgate (lies|is|stands)\b|\blies on one of them, not always in the middle");
                Match behind = Regex.Match(text, "\"behind the <gate or wall>\"[^.]*\\.[^.]*\\.");
                Check(!behind.Success || Regex.IsMatch(behind.Value, @"\bmark(s|ed)?\b", RegexOptions.IgnoreCase), "battle-siege.behind-only-marked: and nowhere that every gate and wall has a place behind it, " + whose + " (" + (behind.Success ? behind.Value : "not said") + ")");
            }
        }

        // ---------------------------------------------------------------- written orders

        /// <summary>The reader as it is, with the name beside the definition where it takes one.</summary>
        private static BattleWritten Reads(string json, string name, out List<string> faults)
        {
            MethodInfo read = typeof(BattleWritten).GetMethods(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public).Where(m => m.Name == "Read" && m.GetParameters().Length >= 2 && m.GetParameters()[0].ParameterType == typeof(string)).OrderByDescending(m => m.GetParameters().Count(p => p.ParameterType == typeof(string))).First();
            object[] given = read.GetParameters().Select((p, i) => i == 0 ? json : i == 1 ? null : p.ParameterType == typeof(string) ? name : p.HasDefaultValue ? p.DefaultValue : null).ToArray();
            var w = (BattleWritten)read.Invoke(null, given);
            faults = (List<string>)given[1] ?? new List<string>();
            return w;
        }

        private static string Definition(string name, string settings, string rule) => "{" + (name == null ? "" : "\"name\": \"" + name + "\", ") + "\"does\": \"holds here\", \"needs\": [" + (rule.Contains("target") ? "\"target\"" : "") + "], \"settings\": {" + settings + "}, \"start\": \"wait\", \"steps\": {\"wait\": {\"order\": {\"do\": \"stop\"}, \"rules\": [{\"if\": \"" + rule + "\", \"end\": true}]}}}";
        private static string Setting(string name) => "\"" + name + "\": {\"value\": 20, \"min\": 1, \"max\": 300, \"says\": \"a number\"}";
        /// <summary>One order as it stands in an answer, its name only beside the definition.</summary>
        private static string Order(string name, string rule, string settings = "") => "{\"name\": \"" + name + "\", \"definition\": " + Definition(null, settings, rule) + "}";

        private static void WrittenNames()
        {
            void Taken(string id, string what, string json, string name, string called)
            {
                BattleWritten w = Reads(json, name, out List<string> faults);
                Check(w != null && faults.Count == 0 && w.Name == called, id + ": " + what + " is taken (" + (w == null ? "refused" : w.Name) + "; " + Words(faults) + ")");
            }
            void Refused(string id, string what, string json, string name, string word)
            {
                BattleWritten w = Reads(json, name, out List<string> faults);
                Check(w == null && faults.Any(f => f.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0), id + ": " + what + " is refused, and the fault names it (" + (w == null ? "refused" : "taken") + "; " + Words(faults) + ")");
            }
            const string plain = "seconds > 20";
            Taken("battle-written.name-beside", "a name that stands only beside the definition", Definition(null, "", plain), "hold the breach", "hold the breach");
            Taken("battle-written.name-beside", "a name that stands only in it", Definition("hold the breach", "", plain), null, "hold the breach");
            Taken("battle-written.name-beside", "the same name in both places", Definition("hold the breach", "", plain), "hold the breach", "hold the breach");
            Refused("battle-written.name-beside", "an order without a name in either place", Definition(null, "", plain), null, "name");

            foreach ((string name, string use) in new[] { ("near", "distance(target) < near"), ("distance", "distance(target) < distance"), ("min", "seconds > min"), ("abs", "abs(seconds - 5) > abs"), ("coming", "coming(target) > coming"), ("gone", "gone(target) or seconds > gone") })
                Taken("battle-written.every-word", "a setting called like the function \"" + name + "\"", Definition("o", Setting(name), use), null, "o");
            Taken("battle-written.every-word", "something remembered that is called like a function", "{\"name\": \"o\", \"does\": \"d\", \"needs\": [], \"settings\": {}, \"init\": {\"near\": \"men\"}, \"start\": \"wait\", \"steps\": {\"wait\": {\"order\": {\"do\": \"stop\"}, \"rules\": [{\"if\": \"men < near / 2\", \"end\": true}]}}}", null, "o");
            foreach (string word in new[] { "seconds", "nearest", "infantry", "in_contact" })
                Refused("battle-written.every-word", "a setting called like the name \"" + word + "\"", Definition("o", Setting(word), plain), null, word);
            // what stands before a bracket is a function, and one nobody knows is a fault
            Refused("battle-written.every-word", "a setting used as if it were a function", Definition("o", Setting("patience"), "patience(target) > 2"), null, "patience");
        }

        private static void WrittenInTheRoom()
        {
            using var t = new Talking("enemy");
            t.Reply = m => m.Contains("session after it") ? "{\"notes\": \"N\", \"summary\": \"S\"}" : m.Contains("WAKE 1") ? "{\"wake\": 1, \"write\": [" + Order("hold the breach", "seconds > near", Setting("near")) + "]}" : null;
            t.Ask(Wake(1, "fight", Ground(null)));
            t.Tokens = 190000;
            t.Ask(Event(2));
            t.Tokens = 5000;
            string anew = t.Ask(Event(3));
            Check(anew.Contains("hold the breach") && anew.Contains("holds here"), "battle-written.name-beside: a conversation begun anew still has the order that was named only beside its definition (" + Short(Line(anew, null, "hold the breach")) + ")");
            t.End("you won");
            string kept = Js.ReadText(Path.Combine(t.Dir, "memory", "camp", "orders", "hold the breach.json"));
            BattleWritten w = kept == null ? null : Reads(kept, "hold the breach", out _);
            Check(w != null && w.Settings.ContainsKey("near"), "battle-written.name-beside: after the battle it lies in the agent's folder, with its setting \"near\" (" + Short(kept) + ")");
            // what has two names, or one of ours, isn't kept
            using (var other = new Talking("enemy"))
            {
                string ours = BattleWritten.OurNames.First();
                other.Reply = m => m.Contains("session after it") ? "{\"notes\": \"N\", \"summary\": \"S\"}" : "{\"wake\": 1, \"write\": [{\"name\": \"hold the gate\", \"definition\": " + Definition("hold the breach", "", "seconds > 5") + "}, {\"name\": \"" + ours + "\", \"definition\": " + Definition(null, "", "seconds > 5") + "}, " + Order("good one", "seconds > 5") + "]}";
                other.Ask(Wake(1, "fight", Ground(null)));
                other.End("you won");
                string orders = Path.Combine(other.Dir, "memory", "camp", "orders");
                string[] lie = Directory.Exists(orders) ? Directory.GetFiles(orders).Select(Path.GetFileNameWithoutExtension).ToArray() : new string[0];
                Check(lie.SequenceEqual(new[] { "good one" }), "battle-written.name-beside: an order with another name beside it than in it isn't kept, nor one that is called like one of ours; the good one beside them is (" + Words(lie) + ")");
            }
            using var after = new Talking("enemy", t);
            after.Battle = Two;
            string next = after.Ask(Wake(1, "opening", null));
            Check(next.Contains("hold the breach") && next.Contains("holds here"), "battle-after.folder: and the next battle begins with it (" + Short(Line(next, null, "hold the breach")) + ")");
        }

        // ---------------------------------------------------------------- recordings

        /// <summary>A short made-up battle as my recorder of that version writes it.</summary>
        private static string Recorded(int version)
        {
            string path = Path.Combine(New("rec" + version + "-"), "battle.jsonl");
            var sb = new StringBuilder();
            void Put(JObject o) => sb.Append(o.ToString(Formatting.None)).Append('\n');
            Put(JObject.Parse("{\"k\": \"header\", \"version\": " + version + ", \"date\": \"Winter 12, 1089, 23:00\", \"kind\": \"storm\", \"place\": \"Made up\", \"scene\": \"made_up\", \"load\": \"L\", \"hours\": 100.0, \"siege\": true, \"hz\": 2.0, \"teams\": [{\"team\": 0, \"side\": \"defender\", \"role\": \"enemy\", \"realm\": \"R\", \"general\": \"G\", \"men\": 300}, {\"team\": 1, \"side\": \"attacker\", \"role\": \"player\", \"realm\": \"M\", \"general\": \"P\", \"men\": 400}], \"boundary\": [10, 10, 310, 10, 310, 310, 10, 310]}"));
            for (int i = 0; i <= 80; i++)
            {
                JObject Row(int team, int slot, string kind, int men, double x, double y, double dx, int down)
                {
                    var r = new JObject { ["id"] = "t" + team + "f" + slot, ["team"] = team, ["slot"] = slot, ["class"] = kind, ["men"] = men, ["x"] = x, ["y"] = y, ["dx"] = dx, ["dy"] = 0.0, ["w"] = 30.0, ["d"] = 6.0, ["arrangement"] = "Line", ["move"] = "Move", ["facing"] = "LookAtDirection", ["firing"] = "FireAtWill", ["tx"] = x + 10, ["ty"] = y, ["ai"] = false, ["morale"] = 90.0, ["routing"] = 0, ["killed"] = down, ["wounded"] = 0, ["fled"] = 0 };
                    if (version >= 3 && down > 0) r["by"] = new JObject { [team == 0 ? "t1f0" : "t0f1"] = down };
                    if (version >= 5) { r["z"] = 7.25; r["up"] = 13; }
                    return r;
                }
                var f = new JObject { ["k"] = "frame", ["n"] = i + 1, ["t"] = i * 0.5, ["f"] = new JArray(Row(0, 0, "Infantry", 200 - i, 100, 160, 1, i > 0 ? 1 : 0), Row(0, 1, "Ranged", 90, 80, 150, 1, 0), Row(1, 0, "Infantry", 300 - i, 220 - i, 160, -1, i > 0 ? 1 : 0)) };
                if (version >= 4) f["to_come"] = new JObject { ["attacker"] = 4100, ["defender"] = 700 };
                if (version >= 4 && i % 20 == 10)
                {
                    f["count"] = JObject.Parse("{\"from\": 5.0, \"to\": 5.1, \"known\": true, \"f\": {\"t0f1\": {\"arrows\": 900, \"archers\": 90, \"dry\": 0, \"shields\": 0, \"spears\": 0, \"javelins\": 0, \"throwers\": 0, \"mounted\": 0, \"steps\": [0, 0, 10, 20, 30, 20, 10, 0]}}}");
                    if (version >= 5) f["count"]["f"]["t0f1"]["sight"] = new JArray(6101, 6102, 6103, 6104, 6105);
                }
                if (version >= 5) { f["a"] = new JArray(0, 100.0, 160.0, 0, 101.0, 160.0); f["az"] = new JArray(7.2, 7.3); f["gc"] = i == 7; }
                Put(f);
                if (i == 40) Put(JObject.Parse("{\"k\": \"event\", \"t\": 20.0, \"n\": 41, \"what\": \"order\", \"team\": 0, \"formations\": [\"t0f0\"], \"order\": \"Charge\", \"path\": \"p\"}"));
            }
            Put(JObject.Parse("{\"k\": \"end\", \"t\": 40.0, \"result\": \"DefenderPullBack\"}"));
            File.WriteAllText(path, sb.ToString());
            return path;
        }

        private static void OlderRecordings()
        {
            var losses = new Dictionary<int, string>();
            foreach (int version in new[] { 2, 3, 4, 5 })
            {
                string rec = Recorded(version), dir = New("out");
                (int code, string said) = Exe(dir, dir, "page", "--recording", rec, "--t", "29.5", "--out", Path.Combine(dir, "page"));
                string page = Js.ReadText(Path.Combine(dir, "page", "page.txt")) ?? "";
                Table own = Table.Of(page, Own);
                Check(code == 0 && own?.Cell("infantry", "men") == "140" && File.Exists(Path.Combine(dir, "page", "field.png")), "contract: a moment of a recording of version " + version + " is still shown (" + code + "; " + (own?.Cell("infantry", "men") ?? Short(said)) + " men)");
                Check(own != null && !Regex.IsMatch(page, @"\bnull\b|\bNaN\b|DefenderPullBack|(?<![\d.])610[1-5]\b") && own.Rows.All(r => r.All(c => c != "-1")) && !Regex.IsMatch(page, @"(yours|theirs|come:) -1"), "contract: with nothing in it for what version " + version + " doesn't tell (" + Short(Regex.Match(page, @".*(\bnull\b|\bNaN\b|PullBack|(yours|theirs|come:) -1).*").Value) + ")");
                if (version < 5) Check(own != null && own.Cell("infantry", "on the wall") is null or "?" or "-", "contract: nobody is said to stand on the wall by a recording that doesn't know it, version " + version + " (" + (own?.Cell("infantry", "on the wall") ?? "no such column") + ")");
                (code, said) = Exe(dir, dir, "rehearse", "--recording", rec, "--out", Path.Combine(dir, "again"), "--every", "10", "--wakes", "3");
                int messages = Directory.Exists(Path.Combine(dir, "again")) ? Directory.GetFiles(Path.Combine(dir, "again"), "*-message.txt", SearchOption.AllDirectories).Length : 0;
                Check(code == 0 && messages >= 3, "contract: and can be gone through again, version " + version + " (" + code + "; " + messages + " messages; " + Short(said) + ")");
                using var t = new Talking("enemy");
                t.Ask(Wake(1, "fight", Ground(null)));
                t.End("they won", rec);
                losses[version] = Part(t.Messages.Last(), "LOSSES, AND WHO STRUCK THEM DOWN") ?? "none";
                Check(losses[version].Contains("80") && losses[version].Contains("struck down by") == (version >= 3), "battle-after.look-back: the session's losses come out of it, version " + version + " (" + Short(losses[version]) + ")");
            }
            Check(losses.Count == 4 && losses[3] == losses[4] && losses[4] == losses[5], "contract: and are the same whichever version wrote them down");
        }

        // ---------------------------------------------------------------- the finished program with a stand-in for Claude Code

        private const string StandIn = "BATTLETESTS_STANDS_IN";

        /// <summary>
        /// The battle room under test starts this program where it would start Claude Code. It writes down what it was given, uses the tools its script names, and answers. No network and
        /// no model. False when this program was started for its checks.
        /// </summary>
        internal static bool StandsIn(string[] args)
        {
            string dir = Environment.GetEnvironmentVariable(StandIn);
            if (string.IsNullOrEmpty(dir) || !args.Contains("--system-prompt-file")) return false;
            using var input = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
            using var output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
            void Out(JObject o) => output.WriteLine(o.ToString(Formatting.None));
            string sys = args[Array.IndexOf(args, "--system-prompt-file") + 1];
            int n = 1 + Directory.GetFiles(dir, "call-*.json").Length;
            input.ReadLine();
            Out(JObject.Parse("{\"type\": \"control_response\", \"response\": {\"subtype\": \"success\", \"request_id\": \"warroom-init\", \"response\": {}}}"));
            JToken content = Js.Parse(input.ReadLine())?["message"]?["content"];
            string message = Js.Str(content) ?? Js.Str(Js.Rows(content).FirstOrDefault(c => Js.Str(c["type"]) == "text")?["text"]);
            int id = 0;
            JObject Use(string method, JObject p)
            {
                id++;
                Out(new JObject { ["type"] = "control_request", ["request_id"] = "t" + id, ["request"] = new JObject { ["subtype"] = "mcp_message", ["server_name"] = "battle", ["message"] = new JObject { ["jsonrpc"] = "2.0", ["id"] = id, ["method"] = method, ["params"] = p } } });
                return Js.Parse(input.ReadLine())?.SelectToken("response.response.mcp_response.result") as JObject;
            }
            Use("initialize", new JObject { ["protocolVersion"] = "2025-06-18" });
            JObject list = Use("tools/list", new JObject());
            var used = new JArray();
            JObject step = Js.Rows(JArray.Parse(File.ReadAllText(Path.Combine(dir, "script.json")))).FirstOrDefault(s => (int)s["n"] == n);
            foreach (JObject t in Js.Rows(step?["tools"]))
            {
                JObject r = Use("tools/call", new JObject { ["name"] = t["name"], ["arguments"] = t["arguments"]?.DeepClone() });
                used.Add(new JObject { ["name"] = t["name"], ["text"] = string.Join("\n", Js.Rows(r?["content"]).Where(c => Js.Str(c["type"]) == "text").Select(c => Js.Str(c["text"]))), ["pictures"] = new JArray(Js.Rows(r?["content"]).Where(c => Js.Str(c["type"]) == "image").Select(c => Seen(Convert.FromBase64String(Js.Str(c["data"]))))) });
            }
            File.WriteAllText(Path.Combine(dir, "call-" + n.ToString("000") + ".json"), new JObject { ["args"] = new JArray(args), ["from"] = Environment.CurrentDirectory, ["instructions"] = File.Exists(sys) ? File.ReadAllText(sys) : null, ["message"] = message, ["list"] = list, ["used"] = used }.ToString());
            string say = Js.Str(step?["error"]) ?? "{\"wake\": " + n + ", \"note\": \"n\"}";
            Out(new JObject { ["type"] = "assistant", ["uuid"] = Guid.NewGuid().ToString(), ["message"] = new JObject { ["role"] = "assistant", ["content"] = new JArray(new JObject { ["type"] = "text", ["text"] = say }), ["usage"] = new JObject { ["input_tokens"] = 5000, ["output_tokens"] = 10 } } });
            if (step?["news"] is JObject news) Out(news);
            Out(new JObject { ["type"] = "result", ["is_error"] = step?["error"] != null, ["result"] = say, ["duration_api_ms"] = 10, ["num_turns"] = 1, ["total_cost_usd"] = 0.01, ["usage"] = new JObject { ["input_tokens"] = 1, ["output_tokens"] = 10 } });
            return true;
        }

        /// <summary>A picture in few words: how many points wide it is, and a sum that changes with any of them.</summary>
        private static string Seen(byte[] png) => ((png[16] << 24) | (png[17] << 16) | (png[18] << 8) | png[19]) + " " + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(png)).Substring(0, 16);

        internal static JObject Tool(string name, string arguments) => new JObject { ["name"] = name, ["arguments"] = JObject.Parse(arguments) };
        private static JObject Spots() => Tool("find_spots", "{\"around\": [60, 0], \"within\": 60, \"see\": [\"their infantry\"], \"for\": \"archers\"}");
        internal static JObject Step(int n, params JObject[] tools) => new JObject { ["n"] = n, ["tools"] = new JArray(tools.Select(t => t.DeepClone())) };

        private static string Beside(string name)
        {
            string path = Path.Combine(AppContext.BaseDirectory, name);
            // without its stand-in the program would look for the real Claude Code
            if (!File.Exists(path)) throw new FileNotFoundException(name + " must lie beside this program: the whole project has to be built");
            return path;
        }

        /// <summary>One run of the finished program for a verb of its own.</summary>
        private static (int, string) Exe(string from, string root, params string[] args)
        {
            var psi = new ProcessStartInfo(Beside("BattleRoom.exe")) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = from, StandardOutputEncoding = Encoding.UTF8 };
            foreach (string a in args) psi.ArgumentList.Add(a);
            psi.Environment["BANNERLORD_AGENTS_ROOT"] = root;
            using Process p = Process.Start(psi);
            var said = new StringBuilder();
            p.OutputDataReceived += (s, e) => { if (e.Data != null) lock (said) said.AppendLine(e.Data); };
            p.ErrorDataReceived += (s, e) => { if (e.Data != null) lock (said) said.AppendLine(e.Data); };
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            if (!p.WaitForExit(90000)) { p.Kill(true); return (-99, "it didn't end"); }
            p.WaitForExit();
            lock (said) return (p.ExitCode, said.ToString());
        }

        /// <summary>The finished program, waiting for battles as in the game: started from a folder that isn't its own, with this program in Claude Code's place and a thread in the module's.</summary>
        internal sealed class Real : IDisposable
        {
            public readonly string Dir = New("real");
            /// <summary>The spots the game gave a name.</summary>
            public readonly List<string> Kept = new List<string>();
            private readonly string _battle, _stand;
            /// <summary>The game answers nothing.</summary>
            public volatile bool Silent;
            private readonly string _from, _named, _whom;
            private Process _p;
            private readonly Thread _module;
            private volatile bool _stop;
            private volatile JObject _moment;

            public Real(string from, params JObject[] script) : this(from, false, script) { }
            /// <summary>My lieutenant's room.</summary>
            public Real(string from, string whom, params JObject[] script) : this(from, false, script, whom) { }

            /// <summary>seen: the folder of all battles is named as seen from where the program is started.</summary>
            public Real(string from, bool seen, params JObject[] script) : this(from, seen, script, null) { }

            private Real(string from, bool seen, JObject[] script, string whom)
            {
                _whom = whom;
                _named = seen ? Path.GetRelativePath(from, Dir) : Dir;
                string room = whom == null ? Path.Combine(Dir, "battle") : Path.Combine(Dir, "battle", whom), standIn = Beside("BattleTests.exe");
                _battle = Path.Combine(room, One);
                _stand = Path.Combine(Dir, "stand");
                Directory.CreateDirectory(_battle);
                Directory.CreateDirectory(_stand);
                File.WriteAllText(Path.Combine(_stand, "script.json"), new JArray(script.Cast<object>().ToArray()).ToString());
                File.WriteAllText(Path.Combine(room, Settings.FileName), "claude_path = " + standIn + "\nsmall_picture = 336\nlarge_picture = 504\n");
                if (Settings.Load(room).ClaudePath != standIn) throw new InvalidDataException("the stand-in for Claude Code isn't taken");
                _from = from;
                Start();
                _module = new Thread(Play) { IsBackground = true };
                _module.Start();
            }

            /// <summary>The program begins, or is closed and begins again.</summary>
            public void Start()
            {
                Stop();
                var psi = new ProcessStartInfo(Beside("BattleRoom.exe"), _whom == null ? "run" : "run --for " + _whom) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = _from };
                psi.Environment["BANNERLORD_AGENTS_ROOT"] = _named;
                psi.Environment[StandIn] = _stand;
                _p = Process.Start(psi);
                _p.OutputDataReceived += (s, e) => { };
                _p.ErrorDataReceived += (s, e) => { };
                _p.BeginOutputReadLine();
                _p.BeginErrorReadLine();
            }

            private void Stop()
            {
                if (_p == null) return;
                try { if (!_p.HasExited) _p.Kill(true); _p.WaitForExit(5000); } catch (InvalidOperationException) { }
                _p.Dispose();
            }

            public void Ask(int n, JObject wake)
            {
                if (wake["moment"] is JObject m) _moment = m;
                Disk.Replace(Path.Combine(_battle, "wake-" + n.ToString("000") + ".json"), wake.ToString(Formatting.None));
                for (var sw = Stopwatch.StartNew(); Answer(n) == null && sw.Elapsed.TotalSeconds < 60 && !_p.HasExited;) Thread.Sleep(30);
            }

            public JObject Answer(int n) => Js.Parse(Read("answer-" + n.ToString("000") + ".json"));
            public bool Has(string file) => File.Exists(Path.Combine(_battle, file));
            public string Read(string file) => Has(file) ? Js.ReadText(Path.Combine(_battle, file)) : null;
            public DateTime? Written(string file) => Has(file) ? File.GetLastWriteTimeUtc(Path.Combine(_battle, file)) : null;
            public List<JObject> Calls => Directory.GetFiles(_stand, "call-*.json").OrderBy(f => f, StringComparer.Ordinal).Select(f => Js.Parse(File.ReadAllText(f))).ToList();
            public string Message(int n) => Js.Str(Calls.ElementAtOrDefault(n - 1)?["message"]) ?? "no message";
            public List<string> Told(int n, string tool) => Js.Rows(Calls.ElementAtOrDefault(n - 1)?["used"]).Where(u => Js.Str(u["name"]) == tool).Select(u => Js.Str(u["text"]) ?? "").ToList();

            /// <summary>The game's side: every look is answered at once, and every place that is tried can be stood on and sees its target.</summary>
            private void Play()
            {
                var done = new HashSet<string>();
                while (!_stop)
                {
                    try
                    {
                        foreach (string f in Directory.GetFiles(_battle, "look-*.json").Where(f => !f.EndsWith(".out.json") && !done.Contains(f)))
                        {
                            if (Js.ReadFile(f, out _) is not JObject q) continue;
                            done.Add(f);
                            if (Silent) continue;
                            var o = new JObject { ["id"] = q["id"], ["moment"] = _moment?.DeepClone() };
                            if (Js.Str(q["what"]) == "spots")
                            {
                                bool keep = Js.Yes(q["keep"]);
                                JObject row = Js.Rows(_moment["own"]).First();
                                o["why"] = null; o["from"] = null; o["reach"] = new JObject();
                                o["for"] = new JObject { ["men"] = row["men"], ["file"] = 1.5, ["rank"] = 1.5, ["range"] = 131, ["pace"] = 2.4, ["eye"] = 1.7, ["width"] = row["width"], ["at"] = new JArray(row["map"][0], row["map"][1], 0.0) };
                                o["spots"] = new JArray(Js.Rows(q["try"]).Select(t =>
                                {
                                    if (keep) Kept.Add("spot " + (Kept.Count + 1));
                                    return new JObject
                                    {
                                        ["name"] = keep ? Kept.Last() : null, ["at"] = t["at"]?.DeepClone(), ["no"] = null, ["way"] = keep ? 40.0 : null, ["inside"] = true, ["front"] = keep ? JArray.Parse("[[2.5, 0, 0, 1], [5, 0, 0, 1]]") : null, ["hidden"] = new JArray(),
                                        ["see"] = new JArray((q["see"] as JArray ?? new JArray()).Select(_ => new JObject { ["lines"] = 48, ["free"] = 41, ["near"] = 72, ["far"] = 118, ["above"] = 1.1, ["in_range"] = 41 }))
                                    };
                                }).ToList());
                            }
                            Disk.Replace(f.Substring(0, f.Length - 5) + ".out.json", o.ToString(Formatting.None));
                        }
                    }
                    catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
                    Thread.Sleep(6);
                }
            }

            public void Dispose()
            {
                _stop = true;
                _module.Join();
                Stop();
            }
        }

        // ---------------------------------------------------------------- a room of its own, with made-up answers

        internal sealed class Talking : IDisposable
        {
            public readonly string Dir;
            public Room Room;
            public string Battle = One;
            /// <summary>Every message Claude was given.</summary>
            public readonly List<string> Messages = new List<string>();
            /// <summary>What Claude answers; null: an answer without orders.</summary>
            public Func<string, string> Reply;
            /// <summary>All that a call brings, by its message; null: what Reply, Fails and Tokens say.</summary>
            public Func<string, CallResult> Brings;
            /// <summary>How many of the next calls bring nothing, after a minute or at once, and how long the conversation is after each.</summary>
            public int Fails;
            public bool Slow;
            public long Tokens = 5000;
            private readonly Role _role;
            private readonly string _folder;

            /// <summary>before: a room whose folder is taken over, with all that lies in it.</summary>
            public Talking(string side, Talking before = null)
            {
                string root = before?._folder ?? New("talk");
                _folder = root;
                Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", root);
                _role = side == "enemy" ? Role.Enemy : Role.For(side);
                Dir = _role.Root();
                Directory.CreateDirectory(Dir);
                File.WriteAllText(Path.Combine(Dir, Settings.FileName), "small_picture = 336\nlarge_picture = 504\n");
                Claude.Fake = (message, session) =>
                {
                    lock (Messages) Messages.Add(message);
                    if (Brings?.Invoke(message) is CallResult brought) return brought;
                    if (Fails > 0) { Fails--; return new CallResult { Error = "nothing came", Seconds = Slow ? 60 : 1 }; }
                    return new CallResult { Ok = true, Text = Reply?.Invoke(message) ?? "{\"wake\": 1, \"note\": \"n\"}", Seconds = 1, LastUuid = Guid.NewGuid().ToString(), LastContext = Tokens, Cost = 0.01 };
                };
                Start();
            }

            /// <summary>The program begins, or was closed and begins again.</summary>
            public void Start() => Room = new Room(Dir, Settings.Load(Dir), new GameWatch { Look = () => (true, DateTime.UtcNow.AddHours(-1)) }, l => { }, _role);

            public string Folder => Path.Combine(Dir, Battle);

            public void Lay(JObject wake)
            {
                wake["battle"] = Battle;
                Directory.CreateDirectory(Folder);
                Disk.Replace(Path.Combine(Folder, "wake-" + ((int)wake["n"]).ToString("000") + ".json"), wake.ToString(Formatting.None));
            }

            /// <summary>The message this wake became, the last one if there were several.</summary>
            public string Ask(JObject wake)
            {
                int had = Messages.Count;
                Lay(wake);
                string answer = Path.Combine(Folder, "answer-" + ((int)wake["n"]).ToString("000") + ".json");
                for (var sw = Stopwatch.StartNew(); !File.Exists(answer) && sw.Elapsed.TotalSeconds < 20; Thread.Sleep(5)) Room.Step();
                Settle();
                return Messages.Count > had ? Messages[Messages.Count - 1] : "no message";
            }

            public void Settle()
            {
                for (var sw = Stopwatch.StartNew(); sw.Elapsed.TotalSeconds < 20; Thread.Sleep(5)) { Room.Step(); if (!Room.Busy && !Room.Waits) break; }
                Room.Settle(10);
                Room.Step();
            }

            public void End(string result, string recording = null)
            {
                Disk.Replace(Path.Combine(Folder, "over.json"), new JObject { ["t"] = 400, ["result"] = result, ["recording"] = recording }.ToString());
                for (int i = 0; i < 3; i++) Settle();
            }

            public void Dispose() => Claude.Fake = null;
        }

        // ---------------------------------------------------------------- what the game writes

        /// <summary>320 by 320 m with a hill of 12 m, all of it to be walked on.</summary>
        private static readonly SpotChecks.Land Hill = new SpotChecks.Land { Height = HillAt };
        private static double HillAt(double x, double y) { double d = Math.Max(Math.Abs(x - 120), Math.Abs(y - 160)); return d <= 16 ? 12 : d >= 56 ? 0 : 12 * (56 - d) / 40; }

        internal static JObject Ground(string folder) => new JObject
        {
            ["scene"] = "made_up", ["folder"] = folder, ["edge"] = new JArray(10.0, 10.0, 310.0, 10.0, 310.0, 310.0, 10.0, 310.0), ["siege"] = false, ["things"] = new JArray(),
            ["points"] = new JArray(new[] { (120, 160), (30, 40), (150, 160), (120, 130), (280, 200), (90, 170), (200, 60), (60, 250) }.Select(p => new JArray { (double)p.Item1, (double)p.Item2, HillAt(p.Item1, p.Item2) }))
        };

        internal static JObject Wake(int n, string kind, JObject ground)
        {
            JObject F(string name, string of, int men, double ahead, double width, double facing) => new JObject { ["name"] = name, ["slot"] = of == "archers" ? 1 : 0, ["kind"] = of, ["men"] = men, ["at"] = new JArray(ahead, 0.0), ["map"] = new JArray(60 + ahead, 160.0), ["facing"] = new JArray(facing, 0.0), ["width"] = width, ["depth"] = 6.0, ["shape"] = "line", ["speed"] = 0.0 };
            var w = new JObject
            {
                ["n"] = n, ["battle"] = One, ["kind"] = kind, ["t"] = n * 10.0, ["asks"] = kind == "opening" ? "nothing" : kind == "field" ? "plan" : "orders", ["why"] = new JArray("something happened"), ["last"] = new JArray(), ["changes"] = new JArray(),
                ["about"] = new JObject { ["kind"] = "field battle", ["siege"] = false, ["side"] = "defender", ["realm"] = "Realm", ["lords"] = new JArray(), ["their_lords"] = new JArray(), ["campaign"] = "camp", ["hours"] = 100.5, ["load"] = "L1", ["undone"] = new JArray() }
            };
            if (kind == "opening") return w;
            w["frame"] = new JObject { ["x"] = 60.0, ["y"] = 160.0, ["ax"] = 1.0, ["ay"] = 0.0 };
            if (ground != null) w["ground"] = ground.DeepClone();
            w["moment"] = new JObject { ["t"] = n * 10.0, ["to_come"] = 0, ["general"] = null, ["own"] = new JArray(F("archers", "archers", 40, 0, 30, 1), F("infantry", "infantry", 90, 20, 40, 1)), ["theirs"] = new JArray(F("their infantry", "infantry", 200, 160, 60, -1)) };
            return w;
        }

        /// <summary>A later wake: neither who fights nor the ground, which it had already.</summary>
        internal static JObject Event(int n) { JObject w = Wake(n, "event", null); w.Remove("about"); w.Remove("frame"); return w; }

        /// <summary>One of my lieutenant's wakes: my words.</summary>
        internal static JObject Mine(int n, JObject ground)
        {
            JObject w = Wake(n, "words", ground);
            w["asks"] = "answer"; w["said"] = "what do you see"; w["level"] = "orders"; w["fight"] = true; w["given"] = new JArray("archers", "infantry");
            return w;
        }

        // ---------------------------------------------------------------- reading a message

        /// <summary>A table of the message: its heading, a line with the columns' heads, and a line for each row.</summary>
        internal sealed class Table
        {
            public string[] Heads;
            public readonly List<string[]> Rows = new List<string[]>();

            public static Table Of(string message, string heading)
            {
                string[] lines = (message ?? "").Replace("\r", "").Split('\n');
                int at = Array.FindIndex(lines, l => l == heading || l.StartsWith(heading + " ("));
                if (at < 0 || at + 1 >= lines.Length || !lines[at + 1].Contains(" | ")) return null;
                var t = new Table { Heads = Cells(lines[at + 1]) };
                for (int i = at + 2; i < lines.Length && Cells(lines[i]).Length == t.Heads.Length; i++) t.Rows.Add(Cells(lines[i]));
                return t;
            }

            private static string[] Cells(string line) => line.Split(new[] { " | " }, StringSplitOptions.None).Select(c => c.Trim()).ToArray();
            public string[] Row(string name) => Rows.FirstOrDefault(r => string.Equals(r[0], name, StringComparison.OrdinalIgnoreCase));
            /// <summary>Null when there is no such row or column.</summary>
            public string Cell(string row, string head) { int c = Array.FindIndex(Heads, h => string.Equals(h, head, StringComparison.OrdinalIgnoreCase)); return c < 0 ? null : Row(row)?[c]; }
        }

        /// <summary>How many rows of any table are this thing's.</summary>
        private static int Rows(string message, string name) => (message ?? "").Split('\n').Count(l => l.StartsWith(name + " | ", StringComparison.OrdinalIgnoreCase));

        /// <summary>The lines under a heading, up to the next empty one; null without that heading.</summary>
        internal static string Part(string message, string heading)
        {
            string[] lines = (message ?? "").Replace("\r", "").Split('\n');
            int at = Array.IndexOf(lines, heading);
            return at < 0 ? null : string.Join("\n", lines.Skip(at + 1).TakeWhile(l => l.Trim().Length > 0));
        }

        /// <summary>The first line under a heading, or anywhere, that fits.</summary>
        internal static string Line(string message, string heading, string pattern) => ((heading == null ? message : Part(message, heading)) ?? "").Replace("\r", "").Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0 && Regex.IsMatch(l, pattern));

        /// <summary>The message holds these words as a line of their own, a full stop aside.</summary>
        private static bool Whole(string message, string line) => message.Split('\n').Any(l => l.Trim().TrimEnd('.') == line);

        private static List<double> Numbers(string text) => Regex.Matches(text ?? "", @"(?<![\w.])\d+(?:\.\d+)?(?![\w])").Select(m => double.Parse(m.Value, CultureInfo.InvariantCulture)).ToList();

        internal static IEnumerable<string> Sentences(string text) => text.Split('\n').SelectMany(l => Regex.Split(l.Trim().TrimStart('-').Trim(), @"(?<=[.:;])\s+(?=[""A-Z])")).Where(s => s.Length > 0);

        /// <summary>Whether a text holds these words, whatever its spaces and capitals are.</summary>
        private static bool Holds(string text, string words)
        {
            string F(string s) => Regex.Replace(s ?? "", @"\s+", " ").Trim().TrimEnd('.').ToLowerInvariant();
            return F(words).Length > 0 && F(text).Contains(F(words));
        }

        private static IEnumerable<string> Strings(JToken t) => t is JContainer c ? c.Descendants().OfType<JValue>().Where(v => v.Type == JTokenType.String).Select(v => (string)v) : t is JValue { Type: JTokenType.String } one ? new[] { (string)one } : new string[0];

        // ---------------------------------------------------------------- paths

        /// <summary>The paths in a text that mean something only from one folder: "..\x", ".\x", "a\b" and "\x". whole: the text is one value, and may itself be a file's name.</summary>
        private static IEnumerable<string> Partial(string text, bool whole)
        {
            if (string.IsNullOrEmpty(text)) yield break;
            // the two folders everything lies in here are full ones, whatever stands in their names
            text = text.Replace(_root, "C:").Replace(AppContext.BaseDirectory, "C:\\");
            if (whole && !text.Contains('"') && text.Contains('\\') && !Path.IsPathFullyQualified(text)) { yield return text; yield break; }
            if (whole && Regex.IsMatch(text, @"^[\w-]+\.(json|jsonl|md|txt|png|html)$")) { yield return text; yield break; }
            foreach (Match m in Regex.Matches(text, @"(?<![\w:\\/.-])(?:\.{1,2}[\\/][\w.-]+|[\w-]+\\[\w-]+[\w.\\-]*|\\[\w-]+\\[\w.\\-]+)")) yield return m.Value;
        }

        /// <summary>The same in every file under a folder, pictures aside.</summary>
        private static List<string> PathsIn(string dir, Func<string, bool> without)
        {
            var faults = new List<string>();
            foreach (string f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Where(f => !f.EndsWith(".png") && !f.EndsWith(".lock") && !without(f)))
            {
                string text = Js.ReadText(f) ?? "";
                // in JSON each value by itself, for there every backslash is written twice
                IEnumerable<string> found = f.EndsWith(".json") && Js.Parse(text) is JObject o ? Strings(o).SelectMany(s => Partial(s, false)) : f.EndsWith(".jsonl") ? text.Split('\n').Select(Js.Parse).Where(l => l != null).SelectMany(Strings).SelectMany(s => Partial(s, false)) : Partial(text, false);
                faults.AddRange(found.Select(p => Path.GetFileName(f) + ": " + p));
            }
            return faults;
        }

        // ---------------------------------------------------------------- helpers

        private static void Check(bool ok, string what) => Program.Check(ok, what);

        internal static string New(string name) { string d = Path.Combine(_root, name + _folders++); Directory.CreateDirectory(d); return d; }
        /// <summary>A folder that has nothing to do with the program, the game or the battle.</summary>
        internal static string Elsewhere() => Directory.CreateDirectory(Path.Combine(New("elsewhere"), "deep", "down")).FullName;

        private static string ToolList() => new BattleTools(new Battle(New("none")), new Settings(), () => null, () => null, null, default).Handle((Stj.JsonObject)Stj.JsonNode.Parse("{\"jsonrpc\": \"2.0\", \"id\": 1, \"method\": \"tools/list\"}")).ToJsonString();

        internal static string Words(IEnumerable<string> all) => all == null ? "null" : all.Any() ? string.Join("; ", all.Take(6).Select(n => n ?? "null")) : "none";
        internal static string Short(string text) => text == null ? "null" : text.Length <= 200 ? text : text.Substring(0, 200) + "...";
    }
}
