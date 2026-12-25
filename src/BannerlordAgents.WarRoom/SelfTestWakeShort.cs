using System.Text.Json.Nodes;

namespace BannerlordAgents.WarRoom
{
    internal static partial class SelfTest
    {
        /// <summary>
        /// The entry lieutenant.wake-short (ontology/contracts/lieutenant-wakes.md): of the realm's report, a message without words of mine holds only where I am, the fights going on and
        /// what has to do with what woke it, and it names the other parts. And lieutenant.refused as far as the war room has a part in it: what the game refused reaches the lieutenant.
        /// Written from the entries and the contract alone. No real call.
        /// </summary>
        private static void WakeShortChecks(string root)
        {
            string oldRootEnv = Environment.GetEnvironmentVariable("BANNERLORD_AGENTS_ROOT"), oldRoot = Room.RootOverride, oldProjects = PastTalk.ProjectsRoot;
            Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", Path.Combine(root, "wake-short-data"));
            Room.RootOverride = Path.Combine(root, "wake-short-data");
            PastTalk.ProjectsRoot = Path.Combine(root, "wake-short-projects");
            try
            {
                WakeShortFirst(root);
                WakeShortWatch(root);
                WakeShortWhatWoke(root);
                WakeShortAfterwards(root);
                WakeShortRefused(root);
            }
            finally
            {
                Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", oldRootEnv);
                Room.RootOverride = oldRoot;
                PastTalk.ProjectsRoot = oldProjects;
                Claude.Fake = null;
            }
        }

        /// <summary>The realm's report, each line with the hour in it, so that no part is as it was in the message before.</summary>
        private static string WakeReport(int hour)
        {
            string h = " (hour " + hour + ")";
            return "SITUATION AT Summer " + hour / 24 + ", 1089, 09:00 (refreshed every in-game hour)\n\n"
                 + "YOUR RULER\n- Thorongil [main_hero]: at Dale [town_dale], 310 men" + h + ".\n\n"
                 + "SIEGES AND BATTLES\n- Erebor [town_erebor] of your realm: besieged by Rhun, 2,400 men" + h + ".\n- Minas Ithil [town_ithil] of Gondor: stormed by Mordor, 3,100 men" + h + ".\n\n"
                 + "YOUR LORDS AND ARMIES (3, 1,400 men)\n- Luda [lord_luda]: 500 men, marching" + h + ".\n- Girion [lord_girion]: 480 men, recruiting" + h + ".\n- Elrohir [lord_elrohir]: 420 men, guarding" + h + ".\n\n"
                 + "YOUR HOLDINGS (3)\n- Ashurz [castle_ash]: food for 9 days" + h + ".\n- Ashenford [castle_ashen]: food for 30 days" + h + ".\n- Bree [town_bree]: food for 41 days" + h + ".\n\n"
                 + "YOUR GARRISONS (3)\n- Ashurz [castle_ash]: 212 men in the walls" + h + ".\n- Ashenford [castle_ashen]: 95 men in the walls" + h + ".\n- Bree [town_bree]: 330 men in the walls" + h + ".\n\n"
                 + "ENEMY REALMS\n- Mordor [mordor]: 14,000 men" + h + ".\n- Rhun [rhun]: 9,000 men" + h + ".\n\n"
                 + "RECENT HISTORY, LAST TWO DAYS (from your chronicle)\n- Hour " + hour + ": a band raided Hollin.\n";
        }

        private const string WakeRuler = "Thorongil [main_hero]: at Dale [town_dale], 310 men", WakeOurs = "Erebor [town_erebor] of your realm: besieged", WakeTheirs = "Minas Ithil [town_ithil] of Gondor: stormed";
        private const string WakeLuda = "Luda [lord_luda]: 500 men", WakeGirion = "Girion [lord_girion]: 480 men", WakeElrohir = "Elrohir [lord_elrohir]: 420 men";
        private const string WakeAshFood = "Ashurz [castle_ash]: food", WakeAshMen = "Ashurz [castle_ash]: 212", WakeAshenFood = "Ashenford [castle_ashen]: food", WakeAshenMen = "Ashenford [castle_ashen]: 95";
        private const string WakeBreeFood = "Bree [town_bree]: food", WakeBreeMen = "Bree [town_bree]: 330", WakeMordor = "Mordor [mordor]: 14,000", WakeRaid = "a band raided Hollin";
        private static readonly string[] WakeAll = { WakeRuler, WakeOurs, WakeTheirs, WakeLuda, WakeGirion, WakeElrohir, WakeAshFood, WakeAshMen, WakeAshenFood, WakeAshenMen, WakeBreeFood, WakeBreeMen, WakeMordor, WakeRaid };
        private static readonly string[] WakeAlways = { WakeRuler, WakeOurs, WakeTheirs };
        private static readonly string[] WakeParts = { "YOUR RULER", "SIEGES AND BATTLES", "YOUR LORDS AND ARMIES", "YOUR HOLDINGS", "YOUR GARRISONS", "ENEMY REALMS", "RECENT HISTORY" };

        /// <summary>A lieutenant's war room of its own, and the game's side of it: the report and the message, both written by the test.</summary>
        private sealed class WakeBench
        {
            private readonly string _channel;
            private readonly LieutenantRoom _room;
            private readonly List<string> _prompts = new List<string>();
            private int _n;
            public string Watches = "YOUR WATCHES (1 of 12)\n- ash_report (ash = Ashurz [castle_ash]): checks in every 10 hours.";

            public WakeBench(string root, string name)
            {
                string dir = Path.Combine(root, "wake-" + name);
                _channel = Path.Combine(dir, "warroom");
                Directory.CreateDirectory(_channel);
                _room = new LieutenantRoom(new Config { AgentDir = dir, Channel = "warroom", MemoryMode = "continuous" }, Path.Combine(dir, "logs"));
            }

            /// <summary>The message the lieutenant gets at this hour: my words (said), or none and what woke it.</summary>
            public string Message(int hour, string said = null, string[] news = null, string[] refused = null)
            {
                Claude.Fake = (prompt, session) =>
                {
                    _prompts.Add(prompt);
                    // Claude Code's own record of the conversation, without which the war room begins a new one
                    Directory.CreateDirectory(KeptTalk.ProjectFolder(_channel));
                    File.AppendAllText(Path.Combine(KeptTalk.ProjectFolder(_channel), session + ".jsonl"), "{\"type\":\"assistant\"}\n");
                    return new CallResult { Ok = true, Text = "{\"say\": \"So it stands.\"}", Raw = "{\"type\":\"assistant\"}", LastUuid = "m" + _prompts.Count, LastContext = 1000 };
                };
                File.WriteAllText(Path.Combine(_channel, "report.txt"), WakeReport(hour));
                File.WriteAllText(Path.Combine(_channel, "receipts.log"), "09:00:00  order ended: an older order ended.\n");
                JsonArray List(string[] of) => new JsonArray((of ?? new string[0]).Select(x => (JsonNode)x).ToArray());
                File.WriteAllText(Path.Combine(_channel, "chat.json"), new JsonObject
                {
                    ["number"] = ++_n, ["said"] = said ?? "", ["earlier"] = new JsonArray(), ["notes"] = new JsonArray(), ["hours"] = hour, ["loaded_at"] = 24, ["date"] = "Summer " + hour / 24 + ", 1089, 09:00",
                    ["campaign"] = "camp", ["realm"] = "player", ["load_id"] = "L1", ["history"] = new JsonArray(), ["history_total"] = 0, ["orders_waiting"] = 0, ["answers_waiting"] = 0,
                    ["answer_taken"] = _n - 1, ["kind"] = said != null ? "words" : "watch", ["watch_news"] = List(news), ["refused"] = List(refused), ["watches"] = Watches
                }.ToJsonString());
                int before = _prompts.Count;
                _room.Answer(LieutenantRoom.ReadChat(_channel));
                return _prompts.Count > before ? _prompts[before].Replace("\r", "") : "(the lieutenant was not asked)";
            }
        }

        private static string WakeMissing(string text, IEnumerable<string> of) => string.Join("; ", of.Where(x => !text.Contains(x)));
        private static string WakeFound(string text, IEnumerable<string> of) => string.Join("; ", of.Where(text.Contains));

        /// <summary>The message holds these lines of the report and none of its others.</summary>
        private static void WakeHolds(string text, string[] lines, string what, string[] leave = null)
        {
            string missing = WakeMissing(text, lines), more = WakeFound(text, WakeAll.Except(lines).Except(leave ?? new string[0]));
            Check(missing == "" && more == "", "lieutenant.wake-short: " + what + (missing != "" ? " (missing: " + missing + ")" : "") + (more != "" ? " (too much: " + more + ")" : ""));
        }

        // ---------- the first message of a conversation ----------

        private static void WakeShortFirst(string root)
        {
            string words = new WakeBench(root, "first-words").Message(100, "How do we stand?");
            Check(WakeMissing(words, WakeAll) == "", "lieutenant.wake-short: the first message of a conversation has the whole report (missing: " + WakeMissing(words, WakeAll) + ")");
            string watch = new WakeBench(root, "first-watch").Message(100, news: new[] { "Your watch \"ash_report\": Ashurz [castle_ash] has food for 9 days." });
            Check(WakeMissing(watch, WakeAll) == "", "lieutenant.wake-short: also when no words of mine began it (missing: " + WakeMissing(watch, WakeAll) + ")");
        }

        // ---------- a later one, from its watches ----------

        private static void WakeShortWatch(string root)
        {
            var b = new WakeBench(root, "watch");
            b.Message(100, "Watch Ashurz for me.");
            string text = b.Message(150, news: new[] { "Your watch \"ash_report\": Ashurz [castle_ash] has food for 9 days." });
            Check(WakeMissing(text, new[] { WakeRuler }) == "", "lieutenant.wake-short: woken by a watch, it is told where I am");
            Check(WakeMissing(text, new[] { WakeOurs, WakeTheirs }) == "", "lieutenant.wake-short: and of the fights going on, ours and the others' (missing: " + WakeMissing(text, new[] { WakeOurs, WakeTheirs }) + ")");
            Check(WakeMissing(text, new[] { WakeAshFood, WakeAshMen }) == "", "lieutenant.wake-short: and all the report has on the castle its watch turned up (missing: " + WakeMissing(text, new[] { WakeAshFood, WakeAshMen }) + ")");
            string more = WakeFound(text, WakeAll.Except(WakeAlways).Except(new[] { WakeAshFood, WakeAshMen }));
            Check(more == "", "lieutenant.wake-short: and nothing else of the report (too much: " + more + ")");
            Check(WakeMissing(text, WakeParts) == "", "lieutenant.wake-short: it names the parts it leaves out (missing: " + WakeMissing(text, WakeParts) + ")");
            Check(text.Contains("report.txt"), "lieutenant.wake-short: and says where it can read them");
            Check(text.Contains("has food for 9 days."), "lieutenant.wake-short: what woke it is in the message");

            // the next one is as short, whatever the one before left out
            text = b.Message(200, news: new[] { "Your watch \"girion_road\": Girion [lord_girion] has arrived." });
            WakeHolds(text, WakeAlways.Concat(new[] { WakeGirion }).ToArray(), "the next one, about a lord, has him and nothing of the castle");
            Check(WakeMissing(text, WakeParts) == "", "lieutenant.wake-short: and names the other parts again (missing: " + WakeMissing(text, WakeParts) + ")");
        }

        // ---------- what has to do with what woke it ----------

        private static void WakeShortWhatWoke(string root)
        {
            var b = new WakeBench(root, "what-woke");
            b.Message(100, "Keep an eye on things.");
            b.Watches = "YOUR WATCHES (2 of 12)\n- ash_report (ash = Ashurz [castle_ash]): checks in every 10 hours.\n- bree_report (bree = Bree [town_bree]): checks in every 24 hours.";
            WakeHolds(b.Message(150, news: new[] { "Check-in on your watch \"ash_report\" (every 10 hours): it has no conditions; this is the look you asked for." }),
                      WakeAlways.Concat(new[] { WakeAshFood, WakeAshMen }).ToArray(), "a check-in that names nothing: what its watch is about, and not what another watch is about");
            WakeHolds(b.Message(200, news: new[] { "Your watch \"ash_report\": Ashurz [castle_ash] has food for 9 days.", "Your watch \"girion_road\": Girion [lord_girion] has arrived." }),
                      WakeAlways.Concat(new[] { WakeAshFood, WakeAshMen, WakeGirion }).ToArray(), "two watches at once: what both are about");
            WakeHolds(b.Message(250, refused: new[] { "Luda [lord_luda]: besiege Ashurz was refused: he is a prisoner." }), WakeAlways.Concat(new[] { WakeLuda }).ToArray(), "woken by a refused order: the lord it was for",
                      new[] { WakeAshFood, WakeAshMen });
            WakeHolds(b.Message(300, news: new[] { "Your watch \"far_road\": strangers near Umbar [town_umbar]." }), WakeAlways, "woken by a place the report doesn't know: only where I am and the fights");
        }

        // ---------- my words, and what comes after a short message ----------

        private static void WakeShortAfterwards(string root)
        {
            var b = new WakeBench(root, "words");
            b.Message(100, "Watch Ashurz for me.");
            string text = b.Message(150, "And now?", news: new[] { "Your watch \"ash_report\": Ashurz [castle_ash] has food for 9 days." });
            Check(WakeMissing(text, WakeAll) == "", "lieutenant.wake-short: a message with words of mine isn't cut short, though a watch turned something up (missing: " + WakeMissing(text, WakeAll) + ")");

            // what a short message left out, the conversation doesn't hold: my next words bring it, at the same hour of the game too
            b = new WakeBench(root, "after");
            b.Message(100, "Watch Ashurz for me.");
            string shortOne = b.Message(150, news: new[] { "Your watch \"ash_report\": Ashurz [castle_ash] has food for 9 days." });
            text = b.Message(150, "And the others?");
            string[] left = WakeAll.Except(WakeAlways).Except(new[] { WakeAshFood, WakeAshMen }).Where(x => !shortOne.Contains(x)).ToArray();
            Check(left.Length > 0 && WakeMissing(text, left) == "" && text.Contains("(hour 150)"),
                  "lieutenant.wake-short: what a short message left out was not shown, so my next words bring it (missing: " + WakeMissing(text, left) + ")");
            Check(text.Contains("Hour 150: a band raided Hollin"), "lieutenant.wake-short: the news of the chronicle too");

            // within a long list's own hours it needn't come whole again, but it never passes for one the conversation holds
            b = new WakeBench(root, "after-soon");
            b.Message(100, "Watch Ashurz for me.");
            b.Message(103, news: new[] { "Your watch \"ash_report\": Ashurz [castle_ash] has food for 9 days." });
            text = b.Message(103, "And the others?");
            string[] passes = new[] { "YOUR LORDS AND ARMIES (3, 1,400 men)", "YOUR HOLDINGS (3)", "YOUR GARRISONS (3)", "ENEMY REALMS" }.Where(x => text.Contains(x + ": as in your last message that showed it")).ToArray();
            Check(passes.Length == 0, "lieutenant.wake-short: three hours after my last words, a part that a short message left out doesn't pass for one already shown (" + string.Join("; ", passes) + ")");
            Check(text.Contains(WakeGirion) || text.Contains("report.txt"), "lieutenant.wake-short: it comes, or the message says where to read it");

            // and at a later hour
            b = new WakeBench(root, "after-later");
            b.Message(100, "Watch Ashurz for me.");
            b.Message(150, news: new[] { "Your watch \"ash_report\": Ashurz [castle_ash] has food for 9 days." });
            text = b.Message(152, "And the others?");
            Check(WakeMissing(text, WakeAll) == "" && WakeFound(text, new[] { "(hour 150)" }) == "", "lieutenant.wake-short: two hours later as well, as it stands then (missing: " + WakeMissing(text, WakeAll) + ")");
        }

        // ---------- the orders the game refused ----------

        private static void WakeShortRefused(string root)
        {
            var b = new WakeBench(root, "refused");
            b.Message(100, "Send Luda to Ashurz.");
            string text = b.Message(150, refused: new[] { "Luda [lord_luda]: besiege was refused: he is a prisoner.", "Elrohir [lord_elrohir]: defend was refused: he leads no party." });
            Check(text.Contains("he is a prisoner") && text.Contains("he leads no party"), "lieutenant.refused: woken by refused orders, the lieutenant is told each of them");
            WakeHolds(text, WakeAlways.Concat(new[] { WakeLuda, WakeElrohir }).ToArray(), "and gets both lords' lines, nobody else's, and nothing of what its watches are about");
            Check(!text.Contains("YOUR RULER SAYS"), "lieutenant.refused: and isn't told that I said anything");
            b = new WakeBench(root, "refused-words");
            b.Message(100, "Send Luda to Ashurz.");
            text = b.Message(150, "Well?", refused: new[] { "Luda [lord_luda]: besiege was refused: he is a prisoner." });
            Check(text.Contains("he is a prisoner") && text.Contains("\"Well?\"") && text.Contains("YOUR RULER SAYS"), "lieutenant.refused: with my next words it is told of them too");
        }
    }
}
