using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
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
    /// The battle room's half of battle-lieutenant (ontology/entries/battle-lieutenant.yaml): one program for either side, the enemy's agent and my lieutenant, each with a folder and
    /// a conversation of its own. Written from the entries and the contract alone, without seeing the code; each check begins with the id of the entry it tests, or with "contract".
    /// Both rooms run side by side in a made-up folder, the game's side is played by hand, and Claude is a stand-in, so nothing is asked and nothing of mine is touched. What the
    /// lieutenant does with my words, and how its page reads, is for a reader.
    /// </summary>
    internal static class LieutenantChecks
    {
        private const string One = "20260101-100000", Two = "20260101-120000", Three = "20260101-140000";

        private static string _root;
        private static int _worlds;

        internal static void Run(string root)
        {
            _root = root;
            string was = Environment.GetEnvironmentVariable("BANNERLORD_AGENTS_ROOT");
            double grace = Room.OpeningGrace, delay = Room.SessionDelay, wait = BattleTools.WaitSeconds;
            Room.OpeningGrace = 0.3;
            Room.SessionDelay = 0;
            try
            {
                Program.Part("battle-lieutenant.apart: folders", Folders);
                Program.Part("battle-lieutenant.apart: the same battle on both sides", SideBySide);
                Program.Part("battle-lieutenant.apart: the lieutenant's folder inside the enemy's", FolderWithin);
                Program.Part("battle-lieutenant.apart: signs of life and settings", LifeAndSettings);
                Program.Part("battle-lieutenant.apart: two programs", TwoPrograms);
                Program.Part("battle-lieutenant.one-set: the enemy's agent as before", EnemyAsBefore);
                Program.Part("battle-lieutenant.one-set: the enemy's answers as before", EnemyAnswers);
                Program.Part("contract: what a wake brings to the lieutenant", WhatItIsTold);
                Program.Part("battle-lieutenant.told-changes: what has changed, in words", ChangesInWords);
                Program.Part("contract: what it is taught", WhatItIsTaught);
                Program.Part("contract: when the field can be looked at", WhenItCanLook);
                Program.Part("battle-lieutenant.one-set: a conversation begun anew", BegunAnew);
                Program.Part("contract: newer words", NewerWords);
                Program.Part("contract: the answer as it was written", AsWritten);
                Program.Part("battle-lieutenant.own-shelf: what it keeps", Shelf);
                Program.Part("contract: no session after a battle", NoSession);
                Program.Part("contract: earlier saves, campaigns, unfinished battles", SavesAndCampaigns);
                Program.Part("battle-lieutenant.by-key: spots without a call", FindsWithoutCall);
                Program.Part("contract: questions that can't be answered", FindsThatFail);
                Program.Part("battle-lieutenant.afterwards: a battle to be read", Review);
            }
            finally
            {
                Claude.Fake = null;
                Room.OpeningGrace = grace;
                Room.SessionDelay = delay;
                BattleTools.WaitSeconds = wait;
                Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", was);
            }
        }

        // ---------------------------------------------------------------- apart

        private static void Folders()
        {
            using (var w = new World())
            {
                string enemy = Role.Enemy.Root(), mine = Role.For("lieutenant").Root();
                Check(Same(enemy, Path.Combine(w.Dir, "battle")) && Same(enemy, Room.DefaultRoot()), "contract: the enemy's agent keeps the folder it had (" + enemy.Substring(w.Dir.Length) + ")");
                Check(Same(mine, Path.Combine(w.Dir, "battle", "lieutenant")), "battle-lieutenant.apart: my lieutenant has a folder of its own, lieutenant in the battles' folder (" + mine.Substring(w.Dir.Length) + ")");
                Role unknown = null;
                string threw = null;
                try { unknown = Role.For("nobody"); } catch (Exception e) { threw = e.GetType().Name; }
                Check(threw != null || unknown == null || !(unknown is LieutenantRole), "contract: a name nobody has never gives my lieutenant's role (" + (threw ?? (unknown == null ? "null" : "the enemy's")) + ")");
                Check(!(Role.For(null) is LieutenantRole), "contract: without a name it is the enemy's, as before");
            }
        }

        /// <summary>One battle, which both sides see under the same name. Everything the enemy's side brings holds ENEMY, everything of mine MINE.</summary>
        private static void SideBySide()
        {
            using (var w = new World())
            {
                w.Answer = m => m.Contains("MINE") ? Said(MineAnswer(m)) : Said(m.Contains("session after it") ? "{\"notes\": \"ENEMYNOTES\", \"summary\": \"ENEMYSUMMARY\", \"orders\": []}" : EnemyAnswer());
                foreach (string battle in new[] { One, Two })
                {
                    w.Enemy.Lay(battle, 1, EnemyWake(battle, 1, "opening"));
                    w.Mine.Lay(battle, 1, MineWake(battle, 1, "opening"));
                    w.Until(() => w.Enemy.Has(battle, 1) && w.Mine.Has(battle, 1));
                    w.Enemy.Lay(battle, 2, EnemyWake(battle, 2, "field"));
                    w.Until(() => w.Enemy.Has(battle, 2));
                    w.Steps();
                    Check(!w.Mine.Has(battle, 2), "battle-lieutenant.apart: a wake in the enemy's folder is answered there and not in mine");
                    w.Mine.Lay(battle, 2, MineWake(battle, 2, "words"));
                    w.Enemy.Lay(battle, 3, EnemyWake(battle, 3, "fight"));
                    w.Mine.Lay(battle, 3, MineWake(battle, 3, "words"));
                    w.Until(() => w.Enemy.Has(battle, 3) && w.Mine.Has(battle, 3));
                    w.Mine.Lay(battle, 4, MineWake(battle, 4, "words"));
                    w.Until(() => w.Mine.Has(battle, 4));
                    w.Steps();
                    Check(!w.Enemy.Has(battle, 4), "battle-lieutenant.apart: and one in mine not in the enemy's");
                    w.Enemy.End(battle);
                    w.Mine.End(battle);
                    w.Until(() => !w.Enemy.Room.Waits && !w.Enemy.Room.Busy && !w.Mine.Room.Busy);
                    w.Steps();
                }

                // every file of either side
                Dictionary<string, string> enemy = w.Enemy.Texts(), mine = w.Mine.Texts();
                string[] ofMine = enemy.Where(f => f.Value.Contains("MINE")).Select(f => f.Key).ToArray(), ofTheirs = mine.Where(f => f.Value.Contains("ENEMY")).Select(f => f.Key).ToArray();
                Check(enemy.Values.Any(t => t.Contains("ENEMYNOTE")) && mine.Values.Any(t => t.Contains("MINESAY")), "contract: both rooms did their work (" + enemy.Count + " and " + mine.Count + " files)");
                Check(ofMine.Length == 0, "battle-lieutenant.apart: nothing I said to my lieutenant, and nothing it answered, stands in any file of the enemy's side (" + Words(ofMine) + ")");
                Check(ofTheirs.Length == 0, "battle-lieutenant.apart: nothing of the enemy's questions, orders, answers and notes stands in any file of mine (" + Words(ofTheirs) + ")");
                string[] mixed = w.Messages.Where(m => m.Contains("MINE") && m.Contains("ENEMY")).ToArray();
                Check(w.Messages.Count > 8 && mixed.Length == 0, "battle-lieutenant.apart: no message to Claude holds words of both (" + w.Messages.Count + " messages, " + mixed.Length + " mixed)");
                Check(w.Messages.Where(m => m.Contains("MINE")).All(m => mine.Values.Contains(m)) && w.Messages.Where(m => m.Contains("ENEMY")).All(m => enemy.Values.Contains(m)), "contract: each side keeps its own messages");
                string[] sessions = w.Sessions(w.Mine).Intersect(w.Sessions(w.Enemy)).ToArray();
                Check(w.Sessions(w.Mine).Length == 2 && w.Sessions(w.Enemy).Length == 2 && sessions.Length == 0, "battle-lieutenant.apart: each has a conversation of its own for each battle (" + w.Sessions(w.Enemy).Length + " and " + w.Sessions(w.Mine).Length + ", " + sessions.Length + " in common)");
                foreach (string f in new[] { "calls.jsonl", "battleroom.txt", "log.txt", "memory" })
                    Check(Exists(w.Enemy.Dir, f) && Exists(w.Mine.Dir, f), "contract: each has a " + f + " of its own");
                int calls = Lines(w.Enemy.Dir, "calls.jsonl"), my = Lines(w.Mine.Dir, "calls.jsonl");
                Check(calls + my == w.Messages.Count && my == w.Messages.Count(m => m.Contains("MINE")), "contract: every call stands in the record of its own side (" + calls + " and " + my + " of " + w.Messages.Count + ")");
            }
        }

        private static void FolderWithin()
        {
            using (var w = new World(enemy: false))
            {
                // my lieutenant has had a battle, has another open, and keeps things; the enemy's room comes to it all
                w.Answer = m => Said(MineAnswer(m));
                w.Mine.Lay(One, 1, MineWake(One, 1, "opening"));
                w.Mine.Ask(One, 2, MineWake(One, 2, "words"));
                w.Mine.End(One);
                w.Steps();
                w.Mine.Lay(Three, 1, MineWake(Three, 1, "words"));      // newer than any of the enemy's, and waiting
                Dictionary<string, string> before = w.Mine.Texts();
                w.Messages.Clear();
                w.Answer = m => Said(m.Contains("session after it") ? "{\"summary\": \"S\"}" : EnemyAnswer());
                w.StartEnemy();
                w.StepsOf(w.Enemy, 30);
                Check(w.Messages.Count == 0 && !w.Enemy.Room.Busy, "battle-lieutenant.apart: with only my lieutenant's battles about, the enemy's room finds none (" + w.Messages.Count + " calls)");
                w.Enemy.Ask(Two, 1, EnemyWake(Two, 1, "field"));
                w.Enemy.End(Two);
                w.UntilOf(w.Enemy, () => !w.Enemy.Room.Waits && !w.Enemy.Room.Busy);
                w.StepsOf(w.Enemy, 10);
                w.StartEnemy();
                w.StepsOf(w.Enemy, 30);
                Check(w.Messages.Count == 2 && w.Messages.All(m => !m.Contains("MINE")), "battle-lieutenant.apart: it answers its own battle, looks back at it, and never takes the folder lieutenant for a battle (" + w.Messages.Count + " calls)");
                Dictionary<string, string> after = w.Mine.Texts();
                string[] changed = before.Keys.Union(after.Keys).Where(k => !before.TryGetValue(k, out string x) || !after.TryGetValue(k, out string y) || x != y).ToArray();
                Check(before.Count > 5 && changed.Length == 0, "battle-lieutenant.apart: nothing in my lieutenant's folder has changed by it (" + Words(changed) + ")");
                w.Enemy.Room.Beat();
                Check(!File.Exists(Path.Combine(w.Mine.Dir, "room.json")) && File.Exists(Path.Combine(w.Enemy.Dir, "room.json")), "contract: the enemy's sign of life is no sign of life of mine");
            }

            // and the other way round: my lieutenant's room with the enemy's battles above it
            using (var w = new World(enemy: false))
            {
                w.Answer = m => Said(MineAnswer(m));
                Directory.CreateDirectory(Path.Combine(w.Enemy.Dir, Three));
                File.WriteAllText(Path.Combine(w.Enemy.Dir, Three, "wake-001.json"), EnemyWake(Three, 1, "field").ToString());
                w.StepsOf(w.Mine, 30);
                Check(w.Messages.Count == 0 && !File.Exists(Path.Combine(w.Enemy.Dir, Three, "answer-001.json")), "battle-lieutenant.apart: my lieutenant's room doesn't look into the enemy's folder either (" + w.Messages.Count + " calls)");
            }
        }

        private static void LifeAndSettings()
        {
            using (var w = new World())
            {
                w.Enemy.Room.Beat();
                w.Mine.Room.Beat();
                bool both = File.Exists(Path.Combine(w.Enemy.Dir, "room.json")) && File.Exists(Path.Combine(w.Mine.Dir, "room.json"));
                w.Enemy.Room.Gone();
                Check(both && !File.Exists(Path.Combine(w.Enemy.Dir, "room.json")) && File.Exists(Path.Combine(w.Mine.Dir, "room.json")), "contract: each has a room.json of its own, and the end of one room leaves the other's");

                FileStream one = BannerlordAgents.BattleRoom.Program.Hold(w.Enemy.Dir), two = BannerlordAgents.BattleRoom.Program.Hold(w.Mine.Dir), again = BannerlordAgents.BattleRoom.Program.Hold(w.Mine.Dir);
                Check(one != null && two != null && again == null, "contract: each has a room.lock of its own, and each room can run only once");
                one?.Dispose();
                two?.Dispose();

                // settings of one don't reach the other
                File.WriteAllText(Path.Combine(w.Mine.Dir, Settings.FileName), "effort = low\nlooks_most = 1\n");
                Settings mine = Settings.Load(w.Mine.Dir), enemy = Settings.Load(w.Enemy.Dir);
                Check(mine.Effort == "low" && mine.LooksMost == 1 && enemy.Effort == new Settings().Effort && enemy.LooksMost == new Settings().LooksMost, "contract: each has a battleroom.txt of its own (" + mine.Effort + " and " + enemy.Effort + ")");
            }

            // and each side's calls are made with them; what I change counts from the next battle on, as before
            using (var w = new World(more: "effort = low\n"))
            {
                w.Answer = m => Said(m.Contains("MINE") ? MineAnswer(m) : m.Contains("session after it") ? "{\"summary\": \"S\"}" : EnemyAnswer());
                string[] Efforts(Side s) => (Js.ReadText(Path.Combine(s.Dir, "calls.jsonl")) ?? "").Split('\n').Where(l => l.Trim().Length > 0).Select(l => Js.Str(Js.Parse(l)["effort"])).ToArray();
                w.Mine.Ask(One, 1, MineWake(One, 1, "opening"));
                w.Enemy.Ask(One, 1, EnemyWake(One, 1, "opening"));
                File.WriteAllText(Path.Combine(w.Mine.Dir, Settings.FileName), "effort = medium\n");
                w.Mine.Ask(One, 2, MineWake(One, 2, "words"));
                w.Mine.End(One);
                w.Steps();
                w.Mine.Ask(Two, 1, MineWake(Two, 1, "opening"));
                w.Enemy.Ask(Two, 1, EnemyWake(Two, 1, "opening"));
                Check(Efforts(w.Mine).SequenceEqual(new[] { "low", "low", "medium" }) && Efforts(w.Enemy).All(e => e == new Settings().Effort) && Efforts(w.Enemy).Length == 2, "battle-lieutenant.apart: each side's calls are made with its own settings (" + Words(Efforts(w.Mine)) + " / " + Words(Efforts(w.Enemy)) + ")");
            }
        }

        /// <summary>The finished program itself: each room once, side by side.</summary>
        private static void TwoPrograms()
        {
            string exe = Path.Combine(AppContext.BaseDirectory, "BattleRoom.exe");
            if (!File.Exists(exe)) { Console.WriteLine("  passed over: BattleRoom.exe doesn't lie beside this program"); return; }
            string dir = Path.Combine(_root, "programs");
            Directory.CreateDirectory(dir);
            var started = new List<Process>();
            Process Start(string arguments)
            {
                var psi = new ProcessStartInfo(exe, arguments) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
                psi.Environment["BANNERLORD_AGENTS_ROOT"] = dir;
                Process p = Process.Start(psi);
                p.OutputDataReceived += (s, e) => { };
                p.ErrorDataReceived += (s, e) => { };
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();
                started.Add(p);
                return p;
            }
            string enemy = Path.Combine(dir, "battle"), mine = Path.Combine(dir, "battle", "lieutenant");
            bool Lives(string root) { for (int i = 0; i < 200; i++) { if (File.Exists(Path.Combine(root, "room.json"))) return true; Thread.Sleep(50); } return false; }
            try
            {
                Process first = Start("run --for lieutenant");
                Check(Lives(mine) && !File.Exists(Path.Combine(enemy, "room.json")), "contract: \"run --for lieutenant\" runs in my lieutenant's folder and not in the enemy's");
                Process second = Start("run --for lieutenant");
                Check(second.WaitForExit(15000) && !first.HasExited, "contract: a second one for my lieutenant ends at once, for room.lock is held, and the first goes on");
                Process other = Start("run");
                Check(Lives(enemy) && !other.HasExited && !first.HasExited, "battle-lieutenant.apart: the enemy's runs beside it");
                Process third = Start("run");
                Check(third.WaitForExit(15000) && !other.HasExited, "contract: and that one, too, only once");
                Process odd = Start("run --for nobody");
                bool ended = odd.WaitForExit(6000);
                Check(ended && odd.ExitCode != 0 || ended && !Directory.Exists(Path.Combine(dir, "battle", "nobody")), "contract: a room for nobody known doesn't run (" + (ended ? "it ended with " + odd.ExitCode : "it runs on") + ")");
            }
            finally
            {
                foreach (Process p in started) { try { if (!p.HasExited) p.Kill(true); p.WaitForExit(5000); } catch (InvalidOperationException) { } p.Dispose(); }
            }
        }

        // ---------------------------------------------------------------- the enemy's agent as before

        private static void EnemyAsBefore()
        {
            // a wake that holds what only my lieutenant's has reads like one without
            string Told(bool more)
            {
                using (var w = new World(mine: false))
                {
                    w.Answer = m => Said(EnemyAnswer());
                    w.Enemy.Ask(One, 1, EnemyWake(One, 1, "field"));
                    JObject wake = EnemyWake(One, 2, "fight");
                    if (more)
                    {
                        wake["said"] = "MINESAID"; wake["earlier"] = new JArray("MINEEARLIER"); wake["given"] = new JArray("infantry"); wake["fight"] = true; wake["level"] = "orders"; wake["war"] = "MINEWAR";
                    }
                    w.Enemy.Ask(One, 2, wake);
                    return w.Messages.Last();
                }
            }
            string plain = Told(false), full = Told(true);
            Check(plain == full, "battle-lieutenant.one-set: said, earlier, given, fight, level and war in a wake mean nothing to the enemy's agent (" + (plain == full ? "the same message" : Differs(plain, full)) + ")");

            // nothing of its room speaks of my lieutenant
            using (var w = new World(mine: false))
            {
                w.Answer = m => Said(m.Contains("session after it") ? "{\"summary\": \"S\"}" : EnemyAnswer());
                w.Enemy.Ask(One, 1, EnemyWake(One, 1, "opening"));
                w.Enemy.Ask(One, 2, EnemyWake(One, 2, "field"));
                w.Enemy.Ask(One, 3, EnemyWake(One, 3, "fight"));
                w.Enemy.End(One);
                w.UntilOf(w.Enemy, () => !w.Enemy.Room.Waits && !w.Enemy.Room.Busy);
                string tools = ToolList(w, Role.Enemy);
                var speaks = new List<string>();
                if (Speaks(Role.Enemy.Instructions("English"))) speaks.Add("its instructions");
                if (Speaks(tools)) speaks.Add("its tools");
                speaks.AddRange(w.Messages.Where(Speaks).Select(m => "a message: " + Near(m, "lieutenant")));
                Check(w.Messages.Count == 4 && tools.Length > 500 && speaks.Count == 0, "battle-lieutenant.apart: no instruction, tool or message of the enemy's room speaks of my lieutenant (" + Words(speaks) + ")");
                Check(Role.Enemy.Instructions("English") == Room.Instructions("English") && Role.Enemy.Instructions("English") != Role.For("lieutenant").Instructions("English"), "contract: the enemy's instructions are those it had, and my lieutenant has others");
                Check(w.Messages.Last().Contains("session after it"), "contract: the enemy's agent still looks back after a battle");
            }
            Check(new Settings().Text() == Role.Enemy.Fresh().Text(), "contract: the enemy's settings are those it had");
        }

        private static void EnemyAnswers()
        {
            const string more = ", \"take\": [\"infantry\"], \"give_back\": [\"archers\"], \"guards\": true, \"tell\": [{\"when\": \"battle_seconds > 5\", \"say\": \"now\"}], \"keep\": [], \"say\": \"SAY\", \"mark\": [\"spot 3\"], \"wrong\": {\"words\": \"w\", \"right\": false}, \"war\": \"W\"}";
            string plain = "{\"wake\": 1, \"orders\": [{\"formation\": \"infantry\", \"do\": \"go\", \"at\": [60, 0]}], \"men\": [{\"from\": \"infantry\", \"to\": \"archers\", \"men\": 5}], \"write\": [" + Written("first") + "], \"note\": \"n\"}", full = plain.Substring(0, plain.Length - 1) + more;
            string a = JsonConvert.SerializeObject(BattleAnswers.Read(plain)), b = JsonConvert.SerializeObject(BattleAnswers.Read(full)), c = JsonConvert.SerializeObject(Role.Enemy.Read(full));
            Check(a == b && a == c, "battle-lieutenant.one-set: an enemy's answer with take, give_back, guards, tell and the rest is read as if they weren't there (" + (a == b ? a == c ? "the same" : Differs(a, c) : Differs(a, b)) + ")");
            BattleAnswer mine = Role.For("lieutenant").Read(full);
            Check(mine.Take.SequenceEqual(new[] { "infantry" }) && mine.GiveBack.SequenceEqual(new[] { "archers" }) && mine.Guards && mine.Tell.Count == 1 && mine.Tell[0].Say == "now", "contract: my lieutenant's answer brings these four with it (" + Words(mine.Take) + ", " + Words(mine.GiveBack) + ", " + mine.Guards + ", " + mine.Tell.Count + ")");

            // keep means nothing to the enemy: what it wrote stays, as before
            using (var w = new World(mine: false))
            {
                w.Answer = m => Said(m.Contains("session after it") ? "{\"summary\": \"S\"}" : full);
                w.Enemy.Ask(One, 1, EnemyWake(One, 1, "fight"));
                Check(JToken.DeepEquals(w.Enemy.AnswerOf(One, 1)?["answer"], JObject.Parse(full)), "battle-lieutenant.one-set: and written down whole, as it was");
                w.Enemy.End(One);
                w.UntilOf(w.Enemy, () => !w.Enemy.Room.Waits && !w.Enemy.Room.Busy);
                Check(File.Exists(Path.Combine(w.Enemy.Dir, "memory", "camp", "orders", "first.json")), "battle-lieutenant.own-shelf: the enemy's agent keeps what it wrote, whatever 'keep' says");
            }
        }

        // ---------------------------------------------------------------- my lieutenant's room

        private static void WhatItIsTold()
        {
            string Told(Action<JObject> change)
            {
                using (var w = new World(enemy: false))
                {
                    w.Answer = m => Said(MineAnswer(m));
                    w.Mine.Ask(One, 1, MineWake(One, 1, "opening"));
                    JObject wake = MineWake(One, 2, "words");
                    change?.Invoke(wake);
                    w.Mine.Ask(One, 2, wake);
                    if (w.Messages.Count != 2 || !Js.Yes(w.Mine.AnswerOf(One, 2)?["ok"])) return "NO ANSWER: " + w.Mine.AnswerOf(One, 2);
                    return change == null ? w.Messages[0] + "\n=====\n" + w.Messages[1] : w.Messages[1];
                }
            }
            string all = Told(null), opening = all.Split(new[] { "\n=====\n" }, StringSplitOptions.None)[0], words = all.Substring(Math.Min(all.Length, opening.Length));
            Check(opening.Contains("MINEWAR"), "contract: with the battle's opening it is told how the war stands (" + Short(opening) + ")");
            Check(new[] { "MINEREALM", "MINELORD", "980", "1500" }.All(opening.Replace(",", "").Contains), "contract: and who fights: my realm, my lords and the men of both sides");
            Check(words.Contains("MINELAST2"), "contract: with my words it is told what became of its orders");
            Check(words.Contains("MINECHANGE2"), "battle-lieutenant.one-set: and what has changed on the field since the last wake");
            Check(words.Contains("MINESAID2"), "contract: my newest words come through to it (" + Short(words) + ")");
            Check(new[] { "infantry", "archers", "their infantry" }.All(words.Contains), "battle-lieutenant.sees-mine: with my words it sees both armies");
            string earlier = Told(w => w["earlier"] = new JArray("MINEFIRSTWORDS", "MINESECONDWORDS"));
            Check(earlier.Contains("MINEFIRSTWORDS") && earlier.Contains("MINESECONDWORDS") && earlier.Contains("MINESAID2") && earlier.IndexOf("MINEFIRSTWORDS", StringComparison.Ordinal) < earlier.IndexOf("MINESECONDWORDS", StringComparison.Ordinal), "contract: words of mine not answered yet come with them, all and in their order");
            Check(!words.Contains("MINEFIRSTWORDS"), "contract: and none when there are none");
            string plain = Told(w => { }), none = Told(w => w["given"] = new JArray()), before = Told(w => w["fight"] = false), talk = Told(w => w["level"] = "talk");
            Check(none != plain, "contract: which formations it has been given comes through");
            Check(before != plain, "contract: so does whether the fight has begun");
            Check(talk != plain, "contract: and whether it may order or only talk");
            string by = Told(w => { foreach (JObject r in w["moment"]["own"]) r["by"] = "you"; }), hand = Told(w => { foreach (JObject r in w["moment"]["own"]) r["by"] = "me"; });
            Check(by != hand, "battle-lieutenant.sees-mine: of each formation it sees whether the order is mine or its own");
            string guards = Told(w => ((JObject)w["moment"]["own"][1])["guards"] = true);
            Check(guards != plain, "contract: and which are my bodyguards");
            string hidden = Told(w => { w["fight"] = false; w["moment"]["theirs"] = new JArray(); });
            Check(hidden.Contains("MINESAID2") && hidden.Contains("archers") && !hidden.Contains("their infantry"), "contract: while the game hides the enemy from me my words are answered all the same, and it names no formation of theirs");
            string allied = Told(w => w["moment"]["allies"] = new JArray(Row("MINEALLIES", 4, 60, -40, 40, true)));
            Check(allied.Contains("MINEALLIES"), "contract: others on my side are shown to it");
        }

        /// <summary>The lines on what has changed stand under a heading of their own, and only there; a conversation that begins anew is told only how the field stands.</summary>
        private static void ChangesInWords()
        {
            const string Heading = "WHAT HAS CHANGED ON THE FIELD SINCE THE LAST MESSAGE YOU ANSWERED";
            FirstBattleChecks.In(_root);
            using var t = new FirstBattleChecks.Talking("lieutenant");
            string One(JObject w, params string[] lines) { w["changes"] = new JArray(lines.Cast<object>().ToArray()); return t.Ask(w); }
            string a = "infantry: 40 fell, by arrows and javelins 30, by weapons in the hand 10", b = "their cavalry is new: 90 men at [150, -60]";
            string first = One(FirstBattleChecks.Mine(1, FirstBattleChecks.Ground(null))), second = One(FirstBattleChecks.Mine(2, null), a, b), third = One(FirstBattleChecks.Mine(3, null));
            Check(!first.Contains("WHAT HAS CHANGED"), "contract, its battle room: with the first words nothing stands there, not even the heading (" + Short(first) + ")");
            string part = FirstBattleChecks.Part(second, Heading);
            Check(part != null && part.Split('\n').Select(l => l.Trim().TrimStart('-').Trim()).SequenceEqual(new[] { a, b }), "battle-lieutenant.told-changes: with the next ones what has changed stands under its heading, line by line (" + (part ?? "no such heading") + ")");
            Check(second.Split(new[] { b }, StringSplitOptions.None).Length == 2, "battle-lieutenant.told-changes: and only there");
            Check(!third.Contains("WHAT HAS CHANGED"), "contract, its battle room: nothing has changed: no heading");
            // the conversation grows too long and begins anew
            t.Tokens = 190000;
            One(FirstBattleChecks.Mine(4, null), a);
            t.Tokens = 5000;
            string anew = One(FirstBattleChecks.Mine(5, null), b);
            Check(!anew.Contains("WHAT HAS CHANGED") && !anew.Contains(b), "battle-lieutenant.told-changes: a conversation that begins anew in the middle of a battle is told only how the field stands (" + Short(FirstBattleChecks.Line(anew, null, "CHANGED") ?? "no word of it") + ")");
            string after = One(FirstBattleChecks.Mine(6, null), b);
            Check(FirstBattleChecks.Part(after, Heading)?.Contains(b) == true, "battle-lieutenant.told-changes: and from its second message on what has changed");
        }

        private static void WhatItIsTaught()
        {
            Role role = Role.For("lieutenant");
            string text = role.Instructions("English") ?? "";
            string[] fields = { "say", "take", "give_back", "guards", "tell", "keep", "mark", "wrong", "note", "war", "men", "place", "orders", "write" }, missing = fields.Where(f => !Regex.IsMatch(text, @"[""`]" + f + @"[""`]")).ToArray();
            Check(missing.Length == 0, "contract: my lieutenant is taught every part an answer of its may have (missing: " + Words(missing) + ")");
            Check(Regex.IsMatch(text, @"[""`]engines[""`]"), "battle-my-sieges.engines: and how it orders my engines");
            string[] unknown = BattleWritten.OurNames.Where(n => !text.Contains("\"" + n + "\"")).ToArray(), doings = new[] { "go", "charge", "advance", "fall back", "follow", "stop", "retreat", "rules" }.Where(d => !Regex.IsMatch(text, @"[""`]" + d + @"[""`]")).ToArray();
            Check(BattleWritten.OurNames.Any() && unknown.Length == 0 && doings.Length == 0, "battle-lieutenant.one-set: it is taught the same orders as the enemy's agent, the written ones too (missing: " + Words(unknown.Concat(doings)) + ")");
            string[] tools = new[] { "show_formation", "show_field", "find_spots", "check_spot" }.Where(t => !text.Contains(t)).ToArray();
            Check(tools.Length == 0, "battle-lieutenant.one-set: and the same tools (missing: " + Words(tools) + ")");
            string other = role.Instructions("Turkish") ?? "";
            Check(other != text && other.Contains("Turkish") && !text.Contains("Turkish"), "contract: in the language its settings name");
            using (var w = new World(enemy: false))
            {
                w.Answer = m => Said(MineAnswer(m));
                w.Mine.Ask(One, 1, MineWake(One, 1, "opening"));
                Check(text.Length > 1000 && w.Mine.Texts().Values.Any(t => t.Trim() == text.Trim()), "contract: just this is what its conversation is begun with");
            }
        }

        private static void WhenItCanLook()
        {
            foreach (Role role in new[] { Role.Enemy, Role.For("lieutenant") })
                using (var w = new World(enemy: false, mine: false))
                {
                    bool mine = role is LieutenantRole;
                    string whose = mine ? "my lieutenant" : "the enemy's agent", dir = Path.Combine(w.Dir, One);
                    Directory.CreateDirectory(dir);
                    var b = new Battle(dir);
                    JObject Wake(int n, string kind) => mine ? MineWake(One, n, kind) : EnemyWake(One, n, kind);
                    b.Take(1, Wake(1, "opening"));
                    string loading = role.NotNow("opening", b);
                    string fight = mine ? "words" : "fight";
                    b.Take(2, Wake(2, fight));
                    string now = role.NotNow(fight, b);
                    File.WriteAllText(Path.Combine(dir, "over.json"), "{}");
                    string over = role.NotNow(fight, b);
                    Check(!string.IsNullOrWhiteSpace(loading) && now == null && !string.IsNullOrWhiteSpace(over) && over != loading, "contract: " + whose + " can look at the field in the fight, and is told why not while it loads and when all is over (" + (loading ?? "null") + " / " + (now ?? "it can") + " / " + (over ?? "null") + ")");
                }
        }

        private static void BegunAnew()
        {
            // a conversation that has grown too long, and one that Claude Code can't carry on
            foreach (bool lost in new[] { false, true })
                using (var w = new World(enemy: false))
                {
                    bool once = false;
                    w.Answer = m =>
                    {
                        if (m.Contains("MINESAID4") && lost && !once) { once = true; return new CallResult { Error = "no answer: No conversation found", Died = true }; }
                        CallResult r = Said(m.Contains("MINESAID2") && !m.Contains("MINESAID4") ? "{\"say\": \"MINESAY2\", \"write\": [" + Written("first") + "]}" : "{\"say\": \"MINESAY\"}");
                        if (!lost && m.Contains("MINESAID3")) r.LastContext = 160000;
                        return r;
                    };
                    w.Mine.Ask(One, 1, MineWake(One, 1, "opening"));
                    string[] before = null;
                    for (int n = 2; n <= 4; n++) { if (n == 4) before = w.Sessions(w.Mine); w.Mine.Ask(One, n, MineWake(One, n, "words")); }
                    string told = w.Messages.Last(), why = lost ? "one that was lost" : "one that had grown too long";
                    string[] missing = new[] { "MINESAID4", "MINEWAR", "MINEREALM", "MINESAID2", "MINESAY2", "MINESAID3", "DOES-first", "infantry" }.Where(t => !told.Contains(t)).ToArray();
                    Check(Js.Yes(w.Mine.AnswerOf(One, 4)?["ok"]) && !w.Sessions(w.Mine).SequenceEqual(before) && missing.Length == 0, "battle-lieutenant.one-set: a conversation begun anew in the middle of a battle, after " + why + ", is told everything at once: the war, who fights, what I have said and it has answered, the orders it has written (missing: " + Words(missing) + ")");
                }
        }

        private static void NewerWords()
        {
            using (var w = new World(enemy: false, more: "fails_most = 2\n"))
            {
                var hold = new ManualResetEventSlim(false);
                w.Answer = m =>
                {
                    bool late = m.Contains("MINESAID2 now") || m.Contains("MINESAID3 now") || m.Contains("MINESAID4 now");
                    if (late && !hold.IsSet) hold.Wait(8000);
                    return Said(late ? "{\"say\": \"MINELATE\"}" : MineAnswer(m));
                };
                w.Mine.Ask(One, 1, MineWake(One, 1, "opening"));
                foreach (int n in new[] { 2, 3, 4 })
                {
                    w.Mine.Lay(One, n, MineWake(One, n, "words", "MINESAID" + n + " now", Enumerable.Range(2, n - 2).Select(k => "MINEOLD" + k).ToArray()));
                    w.UntilOf(w.Mine, () => w.Messages.Count == n);
                }
                w.Mine.Lay(One, 5, MineWake(One, 5, "words", "MINESAID5 now", "MINEOLD2", "MINEOLD3", "MINEOLD4"));
                bool soon = w.UntilOf(w.Mine, () => w.Messages.Count == 5, 6);
                Check(soon, "contract: newer words don't wait for the answer to older ones (" + w.Messages.Count + " calls)");
                string[] older = new[] { 2, 3, 4 }.Select(n => w.Mine.AnswerOf(One, n)).Select(a => a == null ? "none yet" : Js.Yes(a["ok"]) ? "answered" : Js.Str(a["why"]) + (a["last"] == null ? "" : " (and no further one)")).ToArray();
                Check(older.All(o => o == "overtaken"), "contract: the older ones are refused as overtaken (" + Words(older) + ")");
                w.UntilOf(w.Mine, () => w.Mine.Has(One, 5), 6);
                Check(Js.Yes(w.Mine.AnswerOf(One, 5)?["ok"]), "contract: being overtaken three times is no failure: with only two failures allowed the next is still answered (" + Short(w.Mine.AnswerOf(One, 5)?.ToString(Formatting.None)) + ")");
                hold.Set();
                w.StepsOf(w.Mine, 30);
                Thread.Sleep(200);
                w.StepsOf(w.Mine, 10);
                Check(new[] { 2, 3, 4 }.All(n => !Js.Yes(w.Mine.AnswerOf(One, n)["ok"])) && !w.Mine.Texts().Where(f => Regex.IsMatch(f.Key, @"answer-\d+\.json$")).Any(f => f.Value.Contains("MINELATE")), "contract: what the stopped answers bring later is thrown away");
                w.Mine.Ask(One, 6, MineWake(One, 6, "words", "MINESAID6 now"));
                Check(Js.Yes(w.Mine.AnswerOf(One, 6)?["ok"]), "contract: and the talk goes on");
            }

            // words don't wait for the opening either
            using (var w = new World(enemy: false))
            {
                var hold = new ManualResetEventSlim(false);
                w.Answer = m => { if (!m.Contains("MINESAID2")) { hold.Wait(8000); return Said("{\"say\": \"MINELATE\"}"); } return Said(MineAnswer(m)); };
                w.Mine.Lay(One, 1, MineWake(One, 1, "opening"));
                w.UntilOf(w.Mine, () => w.Messages.Count == 1);
                w.StepsOf(w.Mine, 5);
                bool under = !w.Mine.Has(One, 1);
                w.Mine.Lay(One, 2, MineWake(One, 2, "words"));
                bool soon = w.UntilOf(w.Mine, () => w.Mine.Has(One, 2), 5);
                JObject first = w.Mine.AnswerOf(One, 1);
                Check(under && soon && Js.Yes(w.Mine.AnswerOf(One, 2)?["ok"]) && first != null && !Js.Yes(first["ok"]) && Js.Str(first["why"]) == "overtaken" && first["last"] == null, "contract: words that come while the opening is still being answered stop it, and are answered without waiting for it (" + Short(first?.ToString(Formatting.None)) + ")");
                hold.Set();
                w.StepsOf(w.Mine, 20);
                Check(!w.Mine.AnswerOf(One, 1).ToString().Contains("MINELATE") && Js.Str(w.Mine.AnswerOf(One, 2)["answer"]?["say"]) == "MINESAY", "contract: and what the opening's answer brings later changes nothing");
            }

            // the enemy's rule stays its own: an event waits until the one before is answered
            using (var w = new World(mine: false))
            {
                var hold = new ManualResetEventSlim(false);
                w.Answer = m => { if (w.Messages.Count == 1) hold.Wait(8000); return Said(EnemyAnswer()); };
                w.Enemy.Lay(One, 1, EnemyWake(One, 1, "fight"));
                w.UntilOf(w.Enemy, () => w.Messages.Count == 1);
                w.Enemy.Lay(One, 2, EnemyWake(One, 2, "event"));
                w.StepsOf(w.Enemy, 30);
                bool waited = w.Messages.Count == 1 && !w.Enemy.Has(One, 1);
                hold.Set();
                w.UntilOf(w.Enemy, () => w.Enemy.Has(One, 2));
                Check(waited && Js.Yes(w.Enemy.AnswerOf(One, 1)["ok"]) && Js.Yes(w.Enemy.AnswerOf(One, 2)["ok"]), "battle-lieutenant.one-set: the enemy's agent still finishes one answer before the next wake, as before");
            }
        }

        private static void AsWritten()
        {
            using (var w = new World(enemy: false))
            {
                var answer = new JObject
                {
                    ["say"] = "MINESAY: archers to the hill, ç ğ \"now\"", ["take"] = new JArray("all"), ["give_back"] = new JArray("cavalry"), ["guards"] = true, ["tell"] = new JArray(new JObject { ["when"] = "distance(\"their cavalry\", \"archers\") < 120", ["say"] = "close" }),
                    ["keep"] = new JArray("first"), ["mark"] = new JArray("spot 3", "spot 4"), ["wrong"] = new JObject { ["words"] = "that hill is no hill", ["spot"] = "spot 2", ["right"] = false }, ["note"] = new JArray("he likes the left", "never the river"), ["war"] = "MINEWARWORDS",
                    ["orders"] = new JArray(new JObject { ["formation"] = "infantry", ["do"] = "go", ["at"] = new JArray(60.5, 0) }), ["write"] = new JArray(JObject.Parse(Written("first"))), ["else"] = new JObject { ["unknown"] = 5 }
                };
                w.Answer = m => Said(m.Contains("MINESAID3") ? "{\"say\": \"s\", \"mark\": []}" : "Here you are:\n" + answer.ToString());
                w.Mine.Ask(One, 2, MineWake(One, 2, "words"));
                JObject file = w.Mine.AnswerOf(One, 2);
                Check(JToken.DeepEquals(file?["answer"], answer) && file["answer"].Children<JProperty>().Select(p => p.Name).SequenceEqual(answer.Properties().Select(p => p.Name)), "contract: the answer's file holds everything as it was written, what only the talk reads, too (" + Short(file?["answer"]?.ToString(Formatting.None)) + ")");
                Check((int)file["n"] == 2 && Js.Yes(file["ok"]), "contract: in the shape every answer has");
                w.Mine.Ask(One, 3, MineWake(One, 3, "words"));
                Check(w.Mine.AnswerOf(One, 3)?["answer"]?["mark"] is JArray none && none.Count == 0 && w.Mine.AnswerOf(One, 3)["answer"]["note"] == null, "contract: no marks and nothing said of marks stay two different things");
            }
        }

        private static void Shelf()
        {
            using (var w = new World())
            {
                w.Answer = m => Said(!m.Contains("MINE") ? m.Contains("session after it") ? "{\"summary\": \"S\"}" : "{\"wake\": 1, \"write\": [" + Written("enemy order") + "]}"
                    : m.Contains("MINESAID2") ? "{\"say\": \"s\", \"write\": [" + Written("first") + ", " + Written("second") + "]}"
                    : m.Contains("MINESAID3") ? "{\"say\": \"s\", \"write\": [" + Written("third") + "], \"keep\": [\" First \", \"nobody wrote this\"]}" : "{\"say\": \"s\"}");
                w.Enemy.Ask(One, 1, EnemyWake(One, 1, "fight"));
                foreach (int n in new[] { 2, 3, 4 }) w.Mine.Ask(One, n, MineWake(One, n, "words"));
                w.Enemy.End(One);
                w.Mine.End(One);
                w.Until(() => !w.Enemy.Room.Waits && !w.Enemy.Room.Busy);
                w.Steps();
                string[] mine = w.Mine.Shelf("camp"), enemy = w.Enemy.Shelf("camp");
                Check(mine.SequenceEqual(new[] { "first" }), "battle-lieutenant.own-shelf: of three written orders only the one I had it keep stays after the battle (" + Words(mine) + ")");
                Check(enemy.SequenceEqual(new[] { "enemy order" }), "battle-lieutenant.own-shelf: and the enemy's lie apart from mine (" + Words(enemy) + ")");

                // the next battle begins with it, and only with it
                w.Messages.Clear();
                w.Mine.Ask(Two, 1, MineWake(Two, 1, "opening"));
                w.Mine.Ask(Two, 2, MineWake(Two, 2, "words"));
                string told = string.Join("\n", w.Messages.Where(m => m.Contains("MINE")));
                Check(told.Contains("DOES-first") && !told.Contains("DOES-second") && !told.Contains("DOES-third") && !told.Contains("DOES-enemy"), "battle-lieutenant.own-shelf: in the next battle it knows the order I had it keep, and no other");
                w.Enemy.Ask(Two, 1, EnemyWake(Two, 1, "field"));
                string other = w.Messages.Last(m => m.Contains("ENEMY"));
                Check(other.Contains("DOES-enemy order") && !other.Contains("DOES-first"), "battle-lieutenant.apart: the enemy's agent knows its own, not mine");
                w.Mine.End(Two);
                w.Steps();
                Check(w.Mine.Shelf("camp").SequenceEqual(new[] { "first" }), "battle-lieutenant.own-shelf: a battle in which nothing is kept leaves what lies there (" + Words(w.Mine.Shelf("camp")) + ")");
            }
        }

        private static void NoSession()
        {
            using (var w = new World())
            {
                w.Answer = m => Said(m.Contains("MINE") ? MineAnswer(m) : m.Contains("session after it") ? "{\"summary\": \"S\"}" : EnemyAnswer());
                w.Enemy.Ask(One, 1, EnemyWake(One, 1, "fight"));
                w.Mine.Ask(One, 1, MineWake(One, 1, "opening"));
                w.Mine.Ask(One, 2, MineWake(One, 2, "words"));
                w.Messages.Clear();
                w.Mine.End(One);
                w.StepsOf(w.Mine, 60);
                Check(w.Messages.Count == 0 && !w.Mine.Room.Waits && !w.Mine.Room.Busy, "contract: my lieutenant doesn't look back after a battle (" + w.Messages.Count + " calls)");
                w.NewMine();
                w.StepsOf(w.Mine, 40);
                Check(w.Messages.Count == 0, "contract: nor after a new start of its room (" + w.Messages.Count + " calls)");
                w.Enemy.End(One);
                w.UntilOf(w.Enemy, () => w.Messages.Count == 1 && !w.Enemy.Room.Busy);
                Check(w.Messages.Count == 1 && w.Messages[0].Contains("session after it"), "battle-lieutenant.one-set: the enemy's agent does");
            }
        }

        private static void SavesAndCampaigns()
        {
            using (var w = new World(enemy: false))
            {
                w.Answer = m => Said(m.Contains("MINESAID2") ? "{\"say\": \"s\", \"write\": [" + Written("first") + "], \"keep\": [\"first\"]}" : "{\"say\": \"s\"}");
                w.Mine.Ask(One, 1, MineWake(One, 1, "opening"));
                w.Mine.Ask(One, 2, MineWake(One, 2, "words"));
                w.Mine.End(One);
                w.Steps();
                Check(w.Mine.Shelf("camp").Length == 1, "battle-lieutenant.own-shelf: the order I had it keep is there");

                // another campaign of mine knows nothing of it
                JObject other = MineWake(Two, 1, "opening");
                other["about"]["campaign"] = "other";
                w.Messages.Clear();
                w.Mine.Ask(Two, 1, other);
                Check(!w.Messages.Last().Contains("DOES-first") && w.Mine.Shelf("other").Length == 0, "contract: its memory belongs to one campaign");
                w.Mine.End(Two);
                w.Steps();

                // a save from before the first battle is loaded
                w.Messages.Clear();
                w.Mine.Ask(Three, 1, MineUndone(Three, 1, One));
                Check(!w.Messages.Last().Contains("DOES-first") && w.Mine.Shelf("camp").Length == 0, "contract: a load that undoes the battle takes back what was kept in it (" + Words(w.Mine.Shelf("camp")) + ")");
            }

            // the battle ended while its room wasn't running
            using (var w = new World(enemy: false))
            {
                w.Answer = m => Said(m.Contains("MINESAID2") ? "{\"say\": \"s\", \"write\": [" + Written("first") + ", " + Written("second") + "], \"keep\": [\"first\"]}" : "{\"say\": \"s\"}");
                w.Mine.Ask(One, 1, MineWake(One, 1, "opening"));
                w.Mine.Ask(One, 2, MineWake(One, 2, "words"));
                w.Mine.End(One);
                w.NewMine();
                w.StepsOf(w.Mine, 10);
                w.Mine.Ask(Two, 1, MineWake(Two, 1, "opening"));
                Check(w.Messages.Last().Contains("DOES-first") && !w.Messages.Last().Contains("DOES-second"), "contract: what I had it keep is kept also when its room was closed at the battle's end (" + Words(w.Mine.Shelf("camp")) + ")");
            }

            // the same, and another battle has opened before the room runs again
            using (var w = new World(enemy: false))
            {
                w.Answer = m => Said(m.Contains("MINESAID2") ? "{\"say\": \"s\", \"write\": [" + Written("first") + ", " + Written("second") + "], \"keep\": [\"first\"]}" : "{\"say\": \"s\"}");
                w.Mine.Ask(One, 1, MineWake(One, 1, "opening"));
                w.Mine.Ask(One, 2, MineWake(One, 2, "words"));
                w.Mine.End(One);
                w.Mine.Lay(Two, 1, MineWake(Two, 1, "opening"));
                w.NewMine();
                w.UntilOf(w.Mine, () => w.Mine.Has(Two, 1));
                Check(w.Mine.Shelf("camp").SequenceEqual(new[] { "first" }) && w.Messages.Last().Contains("DOES-first"), "battle-lieutenant.own-shelf: nor is it lost when the next battle has opened before its room runs again (" + Words(w.Mine.Shelf("camp")) + ")");
            }

            // a battle the game never finished, with words left unanswered long ago
            using (var w = new World(enemy: false))
            {
                w.Answer = m => Said(MineAnswer(m));
                w.Mine.Lay(One, 1, MineWake(One, 1, "words"));
                foreach (string f in Directory.GetFiles(Path.Combine(w.Mine.Dir, One))) File.SetLastWriteTimeUtc(f, DateTime.UtcNow.AddHours(-2));
                w.StepsOf(w.Mine, 30);
                JObject old = w.Mine.AnswerOf(One, 1);
                Check(w.Messages.Count == 0 && old != null && !Js.Yes(old["ok"]), "contract: words of a battle long gone are refused at the start, without a call (" + Short(old?.ToString(Formatting.None)) + ")");
                w.Mine.Ask(Two, 1, MineWake(Two, 1, "opening"));
                Check(Js.Yes(w.Mine.AnswerOf(Two, 1)?["ok"]), "contract: and the next battle is answered");
            }
        }

        // ---------------------------------------------------------------- spots by a key

        private static JObject FindFile(string id, string what, JObject question, JArray point = null) => new JObject
        {
            ["id"] = id, [what] = question, ["point"] = point, ["about"] = About(new string[0]), ["frame"] = FrameOf(), ["ground"] = GroundOf(MapFolder()), ["moment"] = Moment(30, true)
        };

        private static JObject Question(string json) => JObject.Parse(json);

        private static void FindsWithoutCall()
        {
            using (var w = new World(enemy: false))
            {
                // at level marks there is no wake at all: the battle's folder holds nothing but the question
                w.Answer = m => Said(MineAnswer(m));
                w.Mine.Find(One, "k1", FindFile("k1", "find", Question("{\"around\": \"archers\", \"see\": \"their infantry\", \"hidden_from\": \"their archers\", \"for\": \"archers\"}")));
                bool came = w.UntilOf(w.Mine, () => w.Mine.Found(One, "k1") != null);
                JObject found = w.Mine.Found(One, "k1");
                Check(came && Js.Str(found["id"]) == "k1" && Regex.IsMatch(Js.Str(found["text"]) ?? "", @"spot \d"), "battle-lieutenant.by-key: my own question for spots is answered in words, also where no wake was ever written (" + Short(found?.ToString(Formatting.None)) + ")");
                Check(w.Messages.Count == 0, "battle-lieutenant.by-key: Claude isn't asked for it (" + w.Messages.Count + " calls)");
                List<JObject> looks = w.Mine.Looks(One);
                List<JObject> tried = looks.Where(l => Js.Rows(l["try"]).Any()).ToList();
                Check(looks.Count > 0 && looks.All(l => Js.Str(l["find"]) == "k1"), "contract: its look files carry the question's name (" + Words(looks.Select(l => Js.Str(l["find"]))) + ")");
                Check(tried.Count > 0 && tried.All(l => Js.Num(l["men"]) == 200 && l["one"]?.Type == JTokenType.Boolean && !Js.Yes(l["one"])), "contract: and how many shall stand there, and that no single place was asked about (" + Words(tried.Select(l => l["men"] + " " + l["one"])) + ")");
                Check(tried.SelectMany(l => Js.Rows(l["try"])).All(t => Js.Num(t["room"]) > 0 && Js.Num(t["room"]) <= 200), "contract: and for each place tried how many have ground under them");

                // the point I look at
                w.Mine.Forget();
                w.Mine.Find(One, "k2", FindFile("k2", "check", Question("{\"at\": \"the point\", \"see\": \"their infantry\", \"for\": \"archers\"}"), new JArray(330.0, 280.0, 0.0)));
                w.UntilOf(w.Mine, () => w.Mine.Found(One, "k2") != null);
                tried = w.Mine.Looks(One).Where(l => Js.Rows(l["try"]).Any()).ToList();
                Check(Regex.IsMatch(Js.Str(w.Mine.Found(One, "k2")?["text"]) ?? "", @"spot \d") && tried.Count > 0 && tried.All(l => Js.Yes(l["one"]) && Js.Str(l["find"]) == "k2"), "battle-lieutenant.marks-mine: a place I point at is looked at like the others (" + Short(w.Mine.Found(One, "k2")?.ToString(Formatting.None)) + ")");
                Check(tried.SelectMany(l => Js.Rows(l["try"])).All(t => Js.Pair(t["at"]) is double[] p && Math.Abs(p[0] - 330) < 3 && Math.Abs(p[1] - 280) < 3), "battle-lieutenant.marks-mine: just there (" + Words(tried.SelectMany(l => Js.Rows(l["try"])).Select(t => t["at"].ToString(Formatting.None))) + ")");

                // of several open ones the newest
                w.Mine.Forget();
                for (int i = 3; i <= 5; i++) w.Mine.Find(One, "k" + i, FindFile("k" + i, "check", Question("{\"at\": [" + 10 * i + ", 0], \"see\": \"their infantry\", \"men\": 40}")), DateTime.UtcNow.AddSeconds(i - 10));
                w.UntilOf(w.Mine, () => w.Mine.Found(One, "k5") != null);
                w.StepsOf(w.Mine, 30);
                string[] about = w.Mine.Looks(One).Select(l => Js.Str(l["find"])).Distinct().ToArray();
                Check(Regex.IsMatch(Js.Str(w.Mine.Found(One, "k5")?["text"]) ?? "", @"spot \d") && about.SequenceEqual(new[] { "k5" }), "contract: of several open questions only the newest is looked into (" + Words(about) + ")");
                Check(w.Messages.Count == 0, "battle-lieutenant.by-key: and still nobody was asked");

                // beside the talk
                w.Mine.Ask(One, 1, MineWake(One, 1, "words"));
                w.Mine.Find(One, "k6", FindFile("k6", "find", Question("{\"around\": \"archers\", \"see\": \"their infantry\", \"for\": \"archers\"}")));
                w.UntilOf(w.Mine, () => w.Mine.Found(One, "k6") != null);
                Check(w.Mine.Found(One, "k6") != null && w.Messages.Count == 1, "battle-lieutenant.by-key: a key works in the middle of a talk, too, and the one call was the talk's");

                // the next battle counts its questions from the beginning again
                w.Mine.End(One);
                w.StepsOf(w.Mine, 10);
                w.Mine.Find(Two, "k1", FindFile("k1", "find", Question("{\"around\": \"infantry\", \"see\": \"their infantry\", \"for\": \"infantry\"}")));
                w.UntilOf(w.Mine, () => w.Mine.Found(Two, "k1") != null, 12);
                Check(Regex.IsMatch(Js.Str(w.Mine.Found(Two, "k1")?["text"]) ?? "", @"spot \d"), "battle-lieutenant.by-key: the next battle's first question is answered though it is called as the last one's (" + Short(w.Mine.Found(Two, "k1")?.ToString(Formatting.None)) + ")");
            }
        }

        private static void FindsThatFail()
        {
            BattleTools.WaitSeconds = 0.6;
            (string what, Func<JObject> file, string text)[] all =
            {
                ("a file that can't be read", null, "{\"id\": \"k1\", \"find\": {\"aro"), ("a file with nothing in it", null, "{}"), ("a question without a question", null, "{\"id\": \"k1\"}"),
                ("a question without a formation or a number of men", () => FindFile("k1", "find", Question("{\"around\": [0, 0], \"see\": \"their infantry\"}")), null),
                ("a formation nobody has", () => FindFile("k1", "find", Question("{\"around\": \"archers\", \"see\": \"their infantry\", \"for\": \"nobody\"}")), null),
                ("the point, and none given", () => FindFile("k1", "check", Question("{\"at\": \"the point\", \"see\": \"their infantry\", \"for\": \"archers\"}")), null)
            };
            foreach (var c in all)
                using (var w = new World(enemy: false))
                {
                    w.Mine.FindText(One, "k1", c.text ?? c.file().ToString(Formatting.None));
                    Answered(w, c.what);
                }
            using (var w = new World(enemy: false))
            {
                JObject bare = FindFile("k1", "find", Question("{\"around\": \"archers\", \"see\": \"their infantry\", \"for\": \"archers\"}"));
                bare["ground"]["folder"] = null;
                w.Mine.Find(One, "k1", bare);
                Answered(w, "a field without the map's files");
            }
            using (var w = new World(enemy: false))
            {
                w.Mine.Silent = true;
                w.Mine.Find(One, "k1", FindFile("k1", "find", Question("{\"around\": \"archers\", \"see\": \"their infantry\", \"for\": \"archers\"}")));
                Answered(w, "a game that doesn't look");
                w.Mine.Silent = false;
                w.Mine.Find(One, "k2", FindFile("k2", "find", Question("{\"around\": \"archers\", \"see\": \"their infantry\", \"for\": \"archers\"}")));
                w.UntilOf(w.Mine, () => w.Mine.Found(One, "k2") != null, 12);
                Check(Regex.IsMatch(Js.Str(w.Mine.Found(One, "k2")?["text"]) ?? "", @"spot \d"), "contract: and the next question is answered as ever (" + Short(w.Mine.Found(One, "k2")?.ToString(Formatting.None)) + ")");
            }
        }

        private static void Answered(World w, string what)
        {
            w.UntilOf(w.Mine, () => w.Mine.Found(One, "k1") != null, 12);
            string text = Js.Str(w.Mine.Found(One, "k1")?["text"]);
            Check(!string.IsNullOrWhiteSpace(text) && !Regex.IsMatch(text, @"spot \d") && w.Messages.Count == 0, "contract: " + what + ": my question gets an answer with the reason, and nothing hangs (" + (text ?? "no answer") + ")");
            w.StepsOf(w.Mine, 5);
            Check(!w.Mine.Room.Busy, "contract: and the room is free again, " + what);
        }

        // ---------------------------------------------------------------- a battle that is over, to be read

        private static void Review()
        {
            string exe = Path.Combine(AppContext.BaseDirectory, "BattleRoom.exe");
            if (!File.Exists(exe)) { Console.WriteLine("  passed over: BattleRoom.exe doesn't lie beside this program"); return; }
            using (var w = new World())
            {
                // gives the page it wrote, or null; what it said and how it ended stand beside
                string Read(Side side, string arguments, out string said)
                {
                    string page = Path.Combine(side.Dir, One, "review.html");
                    File.Delete(page);
                    var psi = new ProcessStartInfo(exe, "review " + arguments) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
                    psi.Environment["BANNERLORD_AGENTS_ROOT"] = w.Dir;
                    using (Process p = Process.Start(psi))
                    {
                        string error = null;
                        var second = new Thread(() => error = p.StandardError.ReadToEnd()) { IsBackground = true };
                        second.Start();
                        said = p.StandardOutput.ReadToEnd();
                        if (!p.WaitForExit(20000)) { p.Kill(true); said += " (it had to be stopped)"; }
                        second.Join(2000);
                        said = (said + error).Trim() + " (ended with " + p.ExitCode + ")";
                    }
                    return File.Exists(page) ? File.ReadAllText(page) : null;
                }

                w.Answer = m => Said(m.Contains("MINE") ? MineAnswer(m) : m.Contains("session after it") ? "{\"notes\": \"ENEMYNOTES\", \"summary\": \"S\"}" : EnemyAnswer());
                w.Enemy.Ask(One, 1, EnemyWake(One, 1, "field"));
                w.Enemy.Ask(One, 2, EnemyWake(One, 2, "fight"));
                w.Mine.Ask(One, 1, MineWake(One, 1, "opening"));
                w.Mine.Ask(One, 2, MineWake(One, 2, "words"));

                // the battle goes on
                foreach ((Side side, string arguments, string whose) in new[] { (w.Enemy, "", "the enemy's agent's"), (w.Mine, "--for lieutenant", "my lieutenant's"), (w.Enemy, "--battle \"" + Path.Combine(w.Enemy.Dir, One) + "\"", "the enemy's agent's, its folder named"), (w.Mine, "--for lieutenant --battle \"" + Path.Combine(w.Mine.Dir, One) + "\"", "my lieutenant's, its folder named") })
                {
                    string page = Read(side, arguments, out string said);
                    Check(page == null && said.Length > 20, "battle-lieutenant.afterwards: while the battle goes on nothing of it can be read, " + whose + " (" + Short(said) + ")");
                }

                w.Enemy.End(One);
                w.Mine.End(One);
                w.Until(() => !w.Enemy.Room.Waits && !w.Enemy.Room.Busy && !w.Mine.Room.Busy);
                w.Steps();
                string enemy = Read(w.Enemy, "", out string first), mine = Read(w.Mine, "--for lieutenant", out string second);
                Check(enemy != null && enemy.Contains("ENEMYORDER") && enemy.Contains("ENEMYWHY2"), "battle-lieutenant.afterwards: once it is over I can read what the enemy's agent was told and ordered (" + Short(first) + ")");
                Check(mine != null && mine.Contains("MINESAID2") && mine.Contains("MINESAY"), "contract: and with --for lieutenant the talk with my lieutenant (" + Short(second) + ")");
                Check(enemy != null && !enemy.Contains("MINE"), "battle-lieutenant.apart: nothing of my lieutenant stands in the enemy's");
                Check(mine != null && !mine.Contains("ENEMY"), "battle-lieutenant.apart: and nothing of the enemy's agent in my lieutenant's");
            }
        }

        // ---------------------------------------------------------------- both rooms in one made-up folder

        private sealed class World : IDisposable
        {
            public readonly string Dir;
            public readonly Side Enemy, Mine;
            /// <summary>Every message Claude was given, whoever's.</summary>
            public readonly List<string> Messages = new List<string>();
            public Func<string, CallResult> Answer = m => Said("{\"wake\": 1}");
            private readonly string _more;

            public World(bool enemy = true, bool mine = true, string more = "")
            {
                Dir = Path.Combine(_root, "w" + _worlds++);
                Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", Dir);
                _more = more;
                Enemy = new Side(Role.Enemy, Path.Combine(Dir, "battle"));
                Mine = new Side(Role.For("lieutenant"), Path.Combine(Dir, "battle", "lieutenant"));
                Claude.Fake = (message, session) => { lock (Messages) Messages.Add(message); return Answer(message); };
                if (enemy) StartEnemy();
                if (mine) NewMine();
            }

            public void StartEnemy() => Enemy.Start("");
            public void NewMine() => Mine.Start(_more);

            public void Steps(int n = 12) { for (int i = 0; i < n; i++) { Enemy.Room?.Step(); Mine.Room?.Step(); Thread.Sleep(8); } }
            public void StepsOf(Side s, int n) { for (int i = 0; i < n; i++) { s.Room.Step(); Thread.Sleep(8); } }
            public bool Until(Func<bool> done, double seconds = 20) => Wait(() => { Enemy.Room?.Step(); Mine.Room?.Step(); }, done, seconds);
            public bool UntilOf(Side s, Func<bool> done, double seconds = 20) => Wait(() => s.Room.Step(), done, seconds);

            private static bool Wait(Action step, Func<bool> done, double seconds)
            {
                var sw = Stopwatch.StartNew();
                while (sw.Elapsed.TotalSeconds < seconds) { step(); if (done()) return true; Thread.Sleep(10); }
                return false;
            }

            /// <summary>The conversations one side has had, by its battles' own records.</summary>
            public string[] Sessions(Side s) => Directory.GetDirectories(s.Dir).Select(d => Path.Combine(d, "talk.json")).Where(File.Exists).Select(f => Js.Str(Js.ReadFile(f, out _)?["SessionId"])).Where(i => i != null).Distinct().ToArray();

            public void Dispose()
            {
                Enemy.Dispose();
                Mine.Dispose();
                Claude.Fake = null;
            }
        }

        /// <summary>One side: its folder, its room, and a stand-in for the module that answers its looks.</summary>
        private sealed class Side : IDisposable
        {
            public readonly string Dir;
            public Room Room;
            public volatile bool Silent;
            private readonly Role _role;
            private readonly Thread _module;
            private readonly List<JObject> _looks = new List<JObject>();
            private volatile bool _stop;

            public Side(Role role, string dir)
            {
                _role = role;
                Dir = dir;
                Directory.CreateDirectory(dir);
                _module = new Thread(Play) { IsBackground = true };
                _module.Start();
            }

            public void Start(string more)
            {
                string settings = Path.Combine(Dir, Settings.FileName);
                if (!File.Exists(settings)) File.WriteAllText(settings, "small_picture = 336\nlarge_picture = 504\n" + more);
                Room = new Room(Dir, Settings.Load(Dir), new GameWatch { Look = () => (true, DateTime.UtcNow.AddHours(-1)) }, l => { }, _role);
            }

            public void Lay(string battle, int n, JObject wake) { Directory.CreateDirectory(Path.Combine(Dir, battle)); Disk.Replace(Path.Combine(Dir, battle, "wake-" + n.ToString("000") + ".json"), wake.ToString(Formatting.None)); }
            public bool Has(string battle, int n) => File.Exists(Path.Combine(Dir, battle, "answer-" + n.ToString("000") + ".json"));
            public JObject AnswerOf(string battle, int n) => Js.ReadFile(Path.Combine(Dir, battle, "answer-" + n.ToString("000") + ".json"), out _);

            public void Ask(string battle, int n, JObject wake)
            {
                Lay(battle, n, wake);
                var sw = Stopwatch.StartNew();
                while (!Has(battle, n) && sw.Elapsed.TotalSeconds < 20) { Room.Step(); Thread.Sleep(10); }
                Room.Settle(10);
                Room.Step();
            }

            public void End(string battle)
            {
                Disk.Replace(Path.Combine(Dir, battle, "over.json"), "{\"t\": 400, \"result\": \"lost\", \"recording\": null}");
            }

            public void Find(string battle, string id, JObject file, DateTime? written = null)
            {
                FindText(battle, id, file.ToString(Formatting.None));
                if (written != null) File.SetLastWriteTimeUtc(Path.Combine(Dir, battle, "find-" + id + ".json"), written.Value);
            }
            public void FindText(string battle, string id, string text) { Directory.CreateDirectory(Path.Combine(Dir, battle)); Disk.Replace(Path.Combine(Dir, battle, "find-" + id + ".json"), text); }
            public JObject Found(string battle, string id) => Js.ReadFile(Path.Combine(Dir, battle, "find-" + id + ".out.json"), out _);

            public List<JObject> Looks(string battle) { lock (_looks) return _looks.ToList(); }
            public void Forget() { lock (_looks) _looks.Clear(); }

            public string[] Shelf(string campaign)
            {
                string d = Path.Combine(Dir, "memory", campaign, "orders");
                return Directory.Exists(d) ? Directory.GetFiles(d, "*.json").Select(Path.GetFileNameWithoutExtension).OrderBy(n => n, StringComparer.Ordinal).ToArray() : new string[0];
            }

            /// <summary>Every file of this side with its text, pictures aside; for the enemy's side without the folder that is my lieutenant's.</summary>
            public Dictionary<string, string> Texts()
            {
                string other = Path.Combine(Dir, "lieutenant") + Path.DirectorySeparatorChar;
                return Directory.EnumerateFiles(Dir, "*", SearchOption.AllDirectories).Where(f => !f.StartsWith(other, StringComparison.OrdinalIgnoreCase) && !f.EndsWith(".png")).ToDictionary(f => f.Substring(Dir.Length + 1), f => Js.ReadText(f) ?? "");
            }

            private void Play()
            {
                var done = new HashSet<string>();
                while (!_stop)
                {
                    try
                    {
                        foreach (string d in Directory.GetDirectories(Dir).Where(d => Regex.IsMatch(Path.GetFileName(d), @"^\d{8}-")))
                            foreach (string f in Directory.GetFiles(d, "look-*.json").Where(f => !f.EndsWith(".out.json") && !done.Contains(f)))
                            {
                                if (Js.ReadFile(f, out _) is not JObject q) continue;
                                done.Add(f);
                                lock (_looks) _looks.Add(q);
                                if (!Silent) Disk.Replace(f.Substring(0, f.Length - 5) + ".out.json", Seen(q).ToString(Formatting.None));
                            }
                    }
                    catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
                    Thread.Sleep(6);
                }
            }

            public void Dispose() { _stop = true; _module.Join(); }
        }

        /// <summary>What the module answers to a look, in the contracts' shapes.</summary>
        private static JObject Seen(JObject q)
        {
            var o = new JObject { ["id"] = q["id"], ["moment"] = Moment(90, true) };
            if (Js.Str(q["what"]) != "spots") return o;
            string who = Js.Str(q["for"]) ?? Js.Str(q["from"]);
            bool keep = Js.Yes(q["keep"]);
            int k = (int)(Js.Num(Regex.Match(Js.Str(q["id"]) ?? "0", @"\d+").Value) * 10);
            JObject numbers = who == null ? null : new JObject { ["men"] = 200, ["file"] = 1.5, ["rank"] = 1.5, ["range"] = 131, ["pace"] = 2.4, ["eye"] = 1.7, ["width"] = 46, ["at"] = new JArray(270.0, 280.0, 0.0) };
            o["for"] = Js.Str(q["for"]) == null ? null : numbers;
            o["from"] = Js.Str(q["for"]) == null ? numbers : null;
            o["reach"] = new JObject { ["their archers"] = 125 };
            o["why"] = null;
            o["spots"] = new JArray(Js.Rows(q["try"]).Select(t => new JObject
            {
                ["name"] = keep ? "spot " + ++k : null, ["at"] = t["at"] ?? new JArray(270.0, 280.0, 0.0), ["no"] = null, ["way"] = keep ? 140.2 : null, ["front"] = keep ? JArray.Parse("[[2.5, 0, 0, 1], [5, 0, 0, 1]]") : null,
                ["see"] = new JArray((q["see"] as JArray ?? new JArray()).Select(_ => new JObject { ["lines"] = 48, ["free"] = 41, ["near"] = 72, ["far"] = 118, ["above"] = 1.1, ["in_range"] = 41 })),
                ["hidden"] = new JArray((q["hidden"] as JArray ?? new JArray()).Select(_ => new JObject { ["lines"] = 48, ["free"] = 6, ["in_range"] = 4 }))
            }));
            return o;
        }

        // ---------------------------------------------------------------- what the game writes

        private static JObject Row(string name, int slot, int men, double ahead, double beside, bool own) => new JObject
        {
            ["name"] = name, ["slot"] = slot, ["kind"] = name.Contains("archers") ? "archers" : "infantry", ["men"] = men, ["had"] = men + 20, ["fallen"] = 15, ["fled"] = 5, ["at"] = new JArray(ahead, beside), ["map"] = new JArray(300 + ahead, 300 - beside),
            ["facing"] = new JArray(own ? 1.0 : -1.0, 0.0), ["width"] = 46.0, ["depth"] = 6.0, ["shape"] = "line", ["speed"] = 0.5, ["heading"] = new JArray(1.0, 0.0), ["order"] = own ? "go to [40, 0]" : null, ["morale"] = 71, ["arrows"] = 900, ["shields"] = 20
        };

        private static JObject Moment(double t, bool fight)
        {
            JObject Theirs(string name, int slot, int men, double ahead, double beside) { JObject r = Row(name, slot, men, ahead, beside, false); foreach (string f in new[] { "had", "fallen", "fled", "order", "morale", "arrows", "shields" }) r.Remove(f); if (!fight) foreach (string f in new[] { "at", "map", "facing", "width", "depth", "shape", "speed", "heading" }) r.Remove(f); return r; }
            return new JObject
            {
                ["t"] = t, ["to_come"] = 0, ["own"] = new JArray(Row("infantry", 0, 780, 0, 0, true), Row("archers", 1, 200, -30, 20, true)), ["theirs"] = new JArray(Theirs("their infantry", 0, 1200, 120, 10), Theirs("their archers", 1, 300, 140, 40)),
                ["general"] = new JObject { ["name"] = "General", ["at"] = new JArray(-20.0, 5.0), ["map"] = new JArray(280.0, 295.0) }
            };
        }

        private static JObject FrameOf() => new JObject { ["x"] = 300.0, ["y"] = 300.0, ["ax"] = 1.0, ["ay"] = 0.0 };
        private static JObject GroundOf(string folder = null) => new JObject { ["scene"] = "made_up", ["folder"] = folder, ["edge"] = new JArray(20, 20, 580, 20, 580, 580, 20, 580), ["zone"] = new JArray(40, 150, 320, 150, 320, 450, 40, 450), ["siege"] = false, ["things"] = new JArray() };
        private static JObject About(string[] undone) => new JObject
        {
            ["kind"] = "field battle", ["siege"] = false, ["side"] = "attacker", ["realm"] = "Realm", ["date"] = "Autumn 13", ["lords"] = new JArray(), ["their_lords"] = new JArray(), ["own_men"] = 980, ["their_men"] = 1500, ["campaign"] = "camp", ["hours"] = 100.5, ["load"] = "L1",
            ["undone"] = new JArray(undone.Cast<object>().ToArray())
        };

        private static JObject Bare(string battle, int n, string kind, string asks, string word)
        {
            var w = new JObject { ["n"] = n, ["battle"] = battle, ["kind"] = kind, ["t"] = n * 10.0, ["asks"] = asks, ["why"] = new JArray(word + "WHY" + n) };
            if (kind == "opening") return w;
            w["frame"] = FrameOf();
            w["ground"] = GroundOf();
            w["moment"] = Moment(n * 10.0, kind != "field");
            w["last"] = new JArray(word + "LAST" + n + ": given");
            w["changes"] = new JArray(word + "CHANGE" + n);
            return w;
        }

        private static JObject EnemyWake(string battle, int n, string kind)
        {
            JObject w = Bare(battle, n, kind, kind == "opening" ? "nothing" : kind == "field" ? "plan" : "orders", "ENEMY");
            if (kind == "opening" || kind == "field" || n == 1) { w["about"] = About(new string[0]); w["about"]["their_orders"] = new JArray("ENEMYREALM: guard"); }
            return w;
        }

        private static JObject MineWake(string battle, int n, string kind, string said = null, params string[] earlier) => MineWake(battle, n, kind, said, earlier, null);
        private static JObject MineUndone(string battle, int n, string undone) => MineWake(battle, n, "opening", null, new string[0], undone);

        private static JObject MineWake(string battle, int n, string kind, string said, string[] earlier, string undone)
        {
            JObject w = Bare(battle, n, kind, kind == "opening" ? "nothing" : "answer", "MINE");
            w["about"] = About(undone == null ? new string[0] : new[] { undone });
            w["about"]["realm"] = "MINEREALM";
            w["about"]["lords"] = new JArray(new JObject { ["name"] = "MINELORD", ["men"] = 300 });
            w["level"] = "orders";
            if (kind == "opening") { w["war"] = "MINEWAR: the war stands well"; return w; }
            w["said"] = said ?? "MINESAID" + n + " archers up the hill";
            if (earlier.Length > 0) w["earlier"] = new JArray(earlier.Cast<object>().ToArray());
            w["fight"] = true;
            w["given"] = new JArray("archers");
            return w;
        }

        /// <summary>A written order the module's reader takes; what it does names it.</summary>
        private static string Written(string name) => "{\"name\": \"" + name + "\", \"definition\": {\"name\": \"" + name + "\", \"does\": \"DOES-" + name + "\", \"needs\": [], \"settings\": {}, \"start\": \"wait\", \"steps\": {\"wait\": {\"order\": {\"do\": \"stop\"}, \"rules\": [{\"if\": \"seconds > 60\", \"end\": true}]}}}}";

        private static string EnemyAnswer() => "{\"wake\": 1, \"orders\": [{\"formation\": \"infantry\", \"do\": \"stop\", \"why\": \"ENEMYORDER\"}], \"note\": \"ENEMYNOTE\"}";
        private static string MineAnswer(string message) => "{\"say\": \"MINESAY\", \"take\": [\"archers\"], \"orders\": [{\"formation\": \"archers\", \"do\": \"go\", \"at\": [40, 0], \"why\": \"MINEORDER\"}], \"note\": [\"MINELIKES\"], \"war\": \"MINEWORDS\"}";
        private static CallResult Said(string text) => new CallResult { Ok = true, Text = text, Seconds = 1, LastUuid = Guid.NewGuid().ToString(), LastContext = 5000, Cost = 0.01 };

        private static string _map;

        /// <summary>Open, level ground of 600 by 600 m as a map's own files, written once: one piece to walk on, and the heights as a grey picture that is black all over.</summary>
        private static string MapFolder()
        {
            if (_map != null && Directory.Exists(_map)) return _map;
            _map = Path.Combine(_root, "map");
            Directory.CreateDirectory(_map);
            byte[] Block(Action<BinaryWriter> fill)
            {
                var d = new MemoryStream();
                using (var w = new BinaryWriter(d, Encoding.ASCII, true)) fill(w);
                var m = new MemoryStream();
                using (var w = new BinaryWriter(m, Encoding.ASCII, true)) { w.Write(0L); w.Write(d.Length); w.Write(d.Length + 40); w.Write(new byte[16]); w.Write(d.ToArray()); }
                return m.ToArray();
            }
            void File_(string name, Action<BinaryWriter> fill) { using (var w = new BinaryWriter(File.Create(Path.Combine(_map, name)))) fill(w); }
            File_("navmesh.bin", w =>
            {
                w.Write("RNM1".ToCharArray()); w.Write(0);
                w.Write(Block(b =>
                {
                    b.Write("NMG9".ToCharArray());
                    b.Write(4); foreach (float v in new float[] { 0, 0, 0, 600, 0, 0, 600, 600, 0, 0, 600, 0 }) b.Write(v);
                    b.Write(4); for (int i = 0; i < 4; i++) { b.Write(i); b.Write((i + 1) % 4); b.Write(new byte[16]); }
                    b.Write(1); b.Write(4); for (int i = 0; i < 4; i++) b.Write(i); for (int i = 0; i < 4; i++) b.Write(i); b.Write(new byte[16]); b.Write(0xFFFFFFFFu); b.Write((byte)0);
                }));
            });
            File_("flora.bin", w => { w.Write("FLR2".ToCharArray()); w.Write(0); w.Write(0); });
            File.WriteAllText(Path.Combine(_map, "scene.xscene"), "<scene><levels><level name=\"base\" mask=\"1\"/></levels><terrain node_dimension_x=\"1\" node_dimension_y=\"1\" node_size=\"600\" min_height=\"0\" max_height=\"10\"><layers/></terrain></scene>");
            var png = new MemoryStream();
            void Big(uint v) { for (int k = 24; k >= 0; k -= 8) png.WriteByte((byte)(v >> k)); }
            void Chunk(string mark, byte[] d) { Big((uint)d.Length); png.Write(Encoding.ASCII.GetBytes(mark)); png.Write(d); Big(0); }
            var rows = new MemoryStream();
            using (var z = new System.IO.Compression.DeflateStream(rows, System.IO.Compression.CompressionLevel.Fastest, true)) z.Write(new byte[61 * (1 + 2 * 61)]);
            Big(0x89504E47); Big(0x0D0A1A0A);
            Chunk("IHDR", new byte[] { 0, 0, 0, 61, 0, 0, 0, 61, 16, 0, 0, 0, 0 }); Chunk("IDAT", new byte[] { 0x78, 1 }.Concat(rows.ToArray()).Concat(new byte[4]).ToArray()); Chunk("IEND", new byte[0]);
            File_("terrain.bin", w =>
            {
                w.Write("ZGR6".ToCharArray()); w.Write(new byte[8]);
                foreach (string part in new[] { "HGHT", "PRT2", "PRT3", "PRT4", "PRT5" }) { w.Write(part.ToCharArray()); w.Write(0); w.Write(112u); w.Write(0L); }
                w.Write(0u); w.Write(Block(b => { b.Write((uint)png.Length); b.Write(png.ToArray()); }));
            });
            return _map;
        }

        // ---------------------------------------------------------------- helpers

        private static void Check(bool ok, string what) => Program.Check(ok, what);

        private static string ToolList(World w, Role role)
        {
            var b = new Battle(Path.Combine(w.Dir, "none"));
            return new BattleTools(b, role.Fresh(), () => null, () => null, null, default).Handle((Stj.JsonObject)Stj.JsonNode.Parse("{\"jsonrpc\": \"2.0\", \"id\": 1, \"method\": \"tools/list\"}")).ToJsonString();
        }

        private static bool Speaks(string text) => text.IndexOf("lieutenant", StringComparison.OrdinalIgnoreCase) >= 0;
        private static string Near(string text, string word) { int i = text.IndexOf(word, StringComparison.OrdinalIgnoreCase); return i < 0 ? "" : text.Substring(Math.Max(0, i - 40), Math.Min(text.Length - Math.Max(0, i - 40), 90)); }
        private static string Differs(string a, string b) { int i = 0; while (i < a.Length && i < b.Length && a[i] == b[i]) i++; return "from character " + i + ": '" + Short(a.Substring(i)) + "' and '" + Short(b.Substring(i)) + "'"; }
        private static bool Same(string a, string b) => string.Equals(Path.GetFullPath(a).TrimEnd('\\'), Path.GetFullPath(b).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
        private static bool Exists(string dir, string name) => File.Exists(Path.Combine(dir, name)) || Directory.Exists(Path.Combine(dir, name));
        private static int Lines(string dir, string name) => (Js.ReadText(Path.Combine(dir, name)) ?? "").Split('\n').Count(l => l.Trim().Length > 0);
        private static string Words(IEnumerable<string> all) => all == null ? "null" : all.Any() ? string.Join("; ", all.Take(8).Select(n => n ?? "null")) : "none";
        private static string Short(string text) => text == null ? "null" : text.Length <= 160 ? text : text.Substring(0, 160) + "...";
    }
}
