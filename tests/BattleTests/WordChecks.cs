using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using BannerlordAgents.Battle;
using BannerlordAgents.BattleRoom;
using BannerlordAgents.WarRoom;
using Newtonsoft.Json.Linq;
using static BattleTests.FirstBattleChecks;

namespace BattleTests
{
    /// <summary>
    /// The enemy commander and its realm's agent, in the battle room: the plan it reads (unit battle-plan), the word in its messages (battle-word) and what its look back tells upward (battle-report). Contracts battle-word,
    /// sections 1, 5, 6, and battle-report, section 6. Written from the contracts and the entries alone, without seeing the code; each check begins with the id of the entry it tests, or with "contract".
    /// </summary>
    internal static class WordChecks
    {
        internal static void Run(string root)
        {
            In(root);
            string was = Environment.GetEnvironmentVariable("BANNERLORD_AGENTS_ROOT");
            double grace = Room.OpeningGrace, delay = Room.SessionDelay;
            Room.OpeningGrace = 0.3;
            Room.SessionDelay = 0;
            try
            {
                Program.Part("battle-talk.plan-pages: which pages, in which order", Pages);
                Program.Part("battle-talk.plan-none: empty forms", Nothing);
                Program.Part("battle-talk.plan-notes: the notes", Notes);
                Program.Part("battle-talk.plan-hour: later pages, and a load", Hours);
                Program.Part("contract 1: files that can't be read", Unread);
                Program.Part("battle-talk.plan-cut: a plan that is too long", TooLong);
                Program.Part("battle-talk.plan-most: by chance", CutByChance);
                Program.Part("battle-talk.ids-named: names beside ids", Named);
                Program.Part("battle-talk.whom-it-plays: the plan in the message", PlanInTheMessage);
                Program.Part("battle-word.told: the word in the message", WordInTheMessage);
                Program.Part("battle-word.told-changed: in a conversation under way", WordChanged);
                Program.Part("contract 5: a conversation that begins later", WordAnew);
                Program.Part("battle-word.reached: the line on the losses", Passed);
                Program.Part("contract 6: what the commander is taught", Taught);
                Program.Part("battle-report.asked: the question in the look back", Asked);
                Program.Part("contract battle-report 6: what its answer gives", ReadsWords);
                Program.Part("battle-report.asked: the look back itself", LooksBack);
                Program.Part("contract: my lieutenant", MyLieutenant);
                Program.Part("battle-word.instructions: what the realms' agents read", RealmsRead);
            }
            finally
            {
                Claude.Fake = null;
                Room.OpeningGrace = grace;
                Room.SessionDelay = delay;
                Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", was);
            }
        }

        private static void Check(bool ok, string what) => Program.Check(ok, what);
        private static string N(string s) => (s ?? "").Replace("\r", "");
        private static string Flat(string s) => s == null ? "nothing" : N(s).Replace("\n", " / ");

        // ---------------------------------------------------------------- 1. the plan

        private const double Now = 2192540.4;
        private const string Load = "20261230-205811-112", NoPlan = "Your realm's agent has written no plan yet.", CantRead = "The plan of your realm's agent can't be read just now.", Loaded = "The game has been loaded since your realm's agent last wrote: this may be the plan from before that.", Form = "(not set yet)";

        private static JObject Page(string text, string date = "Autumn 3, 1089, 14:00", double? hours = Now - 5) => new JObject { ["text"] = text, ["date"] = date, ["why"] = "w", ["by"] = "you", ["hours"] = hours };
        private static string Folder(JObject pages, string notes = null, string load = Load)
        {
            string d = New("memory");
            if (pages != null) File.WriteAllText(Path.Combine(d, "pages.json"), pages.ToString());
            if (notes != null) File.WriteAllText(Path.Combine(d, "notes.md"), notes);
            if (load != null) File.WriteAllText(Path.Combine(d, "state.json"), new JObject { ["load_id"] = load, ["else"] = 7 }.ToString());
            return d;
        }
        private static string Read(string folder, double hours = Now, string load = Load, string[] near = null, Dictionary<string, string> names = null) => N(BattlePlan.Read(folder, hours, load, near, names ?? new Dictionary<string, string>()));
        private static void Is(string rule, string what, string got, string want) => Check(N(got).TrimEnd() == want, rule + ": " + what + " (" + Flat(got) + (N(got).TrimEnd() == want ? "" : ", and not " + Flat(want)) + ")");

        private static void Pages()
        {
            var pages = new JObject
            {
                ["plan/harad"] = Page("Harad waits.", "", null), ["plan/old"] = Page("The old one.", "Autumn 1, 1089, 14:00", Now - 50), ["plan/the-plan"] = Page("Take the river.\nThen wait.", "Autumn 2, 1089, 14:00", Now - 30), ["plan/new"] = Page("The new one.", "Autumn 3, 1089, 12:00", Now - 2),
                ["notes/plan"] = Page("SECRET notes"), ["intelligence/enemy"] = Page("SECRET intelligence"), ["chronicle/x"] = Page("SECRET chronicle"), [".plan/the-plan"] = Page("SECRET hidden"), ["planning"] = Page("SECRET other")
            };
            string got = Read(Folder(pages));
            Is("battle-talk.plan-pages", "all pages of the plan, each under its name and date: the main one first, then the newest first, one without an hour last", got,
               "[the-plan, written Autumn 2, 1089, 14:00]\nTake the river.\nThen wait.\n\n[new, written Autumn 3, 1089, 12:00]\nThe new one.\n\n[old, written Autumn 1, 1089, 14:00]\nThe old one.\n\n[harad, not known when it was written]\nHarad waits.");
            Check(!got.Contains("SECRET"), "battle-talk.plan-pages: nothing else of what it keeps goes along");
            Is("battle-talk.plan-pages", "without a main page the others come", Read(Folder(new JObject { ["plan/front-south"] = Page("Hold.") })), "[front-south, written Autumn 3, 1089, 14:00]\nHold.");
        }

        private static void Nothing()
        {
            const string form = "# Notes\n\n## Goals\n(not set yet)\n\n## Plan\n(not set yet)\n\n## Lessons\nMany.\n";   // what the commander of my battle at the bridge was given: an empty form of a hundred letters
            foreach (var (what, folder) in new[]
            {
                ("the folder has only the empty form of the notes, as at the bridge", Folder(null, form)), ("an empty form on the page", Folder(new JObject { ["plan/the-plan"] = Page(Form) })), ("the same with spaces and capitals", Folder(new JObject { ["plan/the-plan"] = Page("  (Not Set Yet)\n") })),
                ("an empty page", Folder(new JObject { ["plan/the-plan"] = Page("") })), ("a page of spaces", Folder(new JObject { ["plan/the-plan"] = Page(" \n ") })), ("no page of the plan at all", Folder(new JObject { ["notes/x"] = Page("y") }, form)), ("an empty folder", Folder(null, null, null)), ("no such folder", Path.Combine(New("none"), "not there"))
            })
                Is("battle-talk.plan-none", what, Read(folder), NoPlan);
            string mixed = Read(Folder(new JObject { ["plan/the-plan"] = Page(Form), ["plan/front"] = Page("Hold.") }));
            Is("battle-talk.plan-none", "the main page is an empty form, another isn't: only that one", mixed, "[front, written Autumn 3, 1089, 14:00]\nHold.");
        }

        private static void Notes()
        {
            const string notes = "# Notes\n\n## Goals\nWin.\n\n## Plan\nCross at Osgiliath.\nThen south.\n\n## Lessons\nNever again.\n";
            Is("battle-talk.plan-notes", "no pages: the plan in the notes, and only that part", Read(Folder(null, notes)), "[its notes, not known when they were written]\nCross at Osgiliath.\nThen south.");
            Is("battle-talk.plan-notes", "pages with nothing in them: the same", Read(Folder(new JObject { ["plan/the-plan"] = Page(Form) }, notes)), "[its notes, not known when they were written]\nCross at Osgiliath.\nThen south.");
            Is("battle-talk.plan-notes", "a page that holds something: the notes stay out", Read(Folder(new JObject { ["plan/the-plan"] = Page("River.") }, notes)), "[the-plan, written Autumn 3, 1089, 14:00]\nRiver.");
            Is("battle-talk.plan-notes", "the plan is the last part of the notes, with Windows' line ends", Read(Folder(null, "## Plan\r\nCross.\r\n")), "[its notes, not known when they were written]\nCross.");
            Is("battle-talk.plan-none", "notes without a plan", Read(Folder(null, "# Notes\n## Goals\nWin.\n")), NoPlan);
        }

        private static void Hours()
        {
            var pages = new JObject { ["plan/the-plan"] = Page("From before.", hours: Now), ["plan/later"] = Page("From after.", hours: Now + 0.02), ["plan/same"] = Page("Of the same moment.", hours: Now + 0.005) };
            string got = Read(Folder(pages));
            Check(got.Contains("From before.") && got.Contains("Of the same moment.") && !got.Contains("From after."), "battle-talk.plan-hour: a page written later than the battle's hour is left out, one of that very hour isn't (" + Flat(got) + ")");
            Is("contract 1", "all pages are later ones: the notes aren't taken in their place", Read(Folder(new JObject { ["plan/the-plan"] = Page("From after.", hours: Now + 3) }, "## Plan\nThe notes of later.\n")), NoPlan);
            var one = new JObject { ["plan/the-plan"] = Page("River.") };
            const string read = "[the-plan, written Autumn 3, 1089, 14:00]\nRiver.";
            Is("battle-talk.plan-hour", "the game was loaded since it last wrote: it is told so, first of all", Read(Folder(one, load: "20261230-120000-1")), Loaded + "\n" + read);
            Is("contract 1", "nothing is known of the load", Read(Folder(one, load: null)), read);
            string broken = Folder(one); File.WriteAllText(Path.Combine(broken, "state.json"), "{\"load_id\": ");
            Is("contract 1", "nor when that file can't be read", Read(broken), read);
            Is("contract 1", "another load, but there is no plan: no such line", Read(Folder(new JObject { ["plan/the-plan"] = Page(Form) }, load: "20261230-120000-1")), NoPlan);
        }

        private static void Unread()
        {
            foreach (var (what, set) in new (string, Action<string>)[]
            {
                ("half a file of pages", d => File.WriteAllText(Path.Combine(d, "pages.json"), "{\"plan/the-plan\": {\"text\": \"Riv")), ("a list in place of the pages", d => File.WriteAllText(Path.Combine(d, "pages.json"), "[1]")), ("an empty file of pages", d => File.WriteAllText(Path.Combine(d, "pages.json"), ""))
            })
            {
                string d = Folder(null, "## Plan\nThe notes.\n");
                set(d);
                Is("contract 1", what + ": it is told that it can't be read, and not that there is none", Read(d), CantRead);
            }
            string held = Folder(new JObject { ["plan/the-plan"] = Page("River.") });
            using (new FileStream(Path.Combine(held, "pages.json"), FileMode.Open, FileAccess.Read, FileShare.None)) Is("contract 1", "somebody else holds the file", Read(held), CantRead);
            string odd = Read(Folder(new JObject { ["plan/a"] = 7, ["plan/b"] = new JArray(1), ["plan/c"] = new JObject { ["text"] = 7 }, ["plan/d"] = JValue.CreateNull(), ["plan/the-plan"] = Page("River.") }));
            Check(odd.Contains("River."), "contract 1: odd pages beside a sound one don't keep it from being read (" + Flat(odd) + ")");
            foreach (string none in new[] { null, "" }) Check(Read(none).Length > 0, "contract 1: without a folder there is something to read all the same (" + Flat(Read(none)) + ")");
        }

        /// <summary>So many letters, in lines of fifty.</summary>
        private static string Lines(string of, int letters) => string.Join("\n", Enumerable.Range(0, (letters + 1) / 51).Select(i => (of + i.ToString("0000") + " ").PadRight(50, '.')));

        private static void TooLong()
        {
            Check(BattlePlan.Most == 8000, "battle-talk.plan-most: 8,000 characters (" + BattlePlan.Most + ")");
            string big = Lines("big", 5000), mid = Lines("mid", 4000), small = Lines("small", 1500);
            var pages = new JObject { ["plan/the-plan"] = Page(big), ["plan/newest"] = Page(mid, "Autumn 3, 1089, 13:00", Now - 1), ["plan/harad"] = Page(small, "", null), ["plan/river"] = Page("At OSGILIATH we cross.\n" + small, "Autumn 1, 1089, 09:00", Now - 90) };
            string got = Read(Folder(pages), near: new[] { "Osgiliath", "lord_3_1" });
            string[] heads = got.Split('\n').Where(l => l.StartsWith("[")).ToArray(), lines = got.TrimEnd().Split('\n');
            Check(heads.Length >= 2 && heads[0].StartsWith("[the-plan,") && heads[1].StartsWith("[river,"), "battle-talk.plan-cut: too long: after the main page comes the one that names the battle's place, though it is the oldest (" + string.Join(" ", heads) + ")");
            Check(got.Contains(big) && got.Contains("At OSGILIATH we cross.") && lines.Contains("(cut here)"), "battle-talk.plan-cut: the main page is whole, and that it was cut is said");
            int cut = Array.IndexOf(lines, "(cut here)");
            Check(cut > 0 && lines[cut - 1].Length == 50 && heads.Length == 3 && heads[2].StartsWith("[newest,"), "battle-talk.plan-cut: at the end of a line, in the first page that finds no room whole (" + (cut > 0 ? lines[cut - 1] : "no cut") + ")");
            Check(lines.Last() == "Left out for their length: harad", "battle-talk.plan-cut: the page that found none is named, without a date for it has none (" + lines.Last() + ")");
            int counted = string.Join("\n", lines.Where(l => l != "(cut here)" && !l.StartsWith("Left out for"))).TrimEnd().Length;
            Check(counted <= 8000 && counted > 7900, "battle-talk.plan-most: heads, texts and blank lines together have at most 8,000 characters, and use the room (" + counted + ")");
            // as a whole word only
            pages["plan/river"] = Page("At Osgiliathan we cross.\n" + small, "Autumn 1, 1089, 09:00", Now - 90);
            heads = Read(Folder(pages), near: new[] { "Osgiliath" }).Split('\n').Where(l => l.StartsWith("[")).ToArray();
            Check(heads.Length > 1 && heads[1].StartsWith("[newest,"), "contract 1: a word that only begins with the place's name doesn't name it (" + string.Join(" ", heads) + ")");
            got = Read(Folder(new JObject { ["plan/the-plan"] = Page(Lines("a", 7950)), ["plan/b"] = Page(Lines("b", 3000), "Autumn 3, 1089, 14:00", Now - 1), ["plan/c"] = Page(Lines("c", 3000), "Autumn 2, 1089, 14:00", Now - 9) }), near: null);
            Check(got.TrimEnd().EndsWith("Left out for their length: b (Autumn 3, 1089, 14:00), c (Autumn 2, 1089, 14:00)") && !got.Contains("[b,") && !got.Contains("(cut here)"), "contract 1: not even its first line finds room: it is left out whole, and named with its date (" + Flat(got.Substring(Math.Max(0, got.Length - 160))) + ")");
            string one = string.Concat(Enumerable.Repeat("bridge ", 2000));
            got = Read(Folder(new JObject { ["plan/the-plan"] = Page(one) }));
            lines = got.TrimEnd().Split('\n');
            Check(lines.Length == 3 && lines[1].Length > 7800 && lines[1].Length <= 8000 && lines[1].TrimEnd().EndsWith("bridge") && lines[2] == "(cut here)", "contract 1: one endless line is cut inside, at a space (" + lines.Length + " lines, " + (lines.Length > 1 ? lines[1].Length : 0) + " letters)");
            string just = Lines("x", 7900);
            got = Read(Folder(new JObject { ["plan/the-plan"] = Page(just) }, load: "another"));
            Check(got.StartsWith(Loaded + "\n") && got.Contains(just) && !got.Contains("(cut here)"), "contract 1: the line on the load doesn't count for the length");
        }

        private static void CutByChance()
        {
            var rnd = new Random(8000); int wrong = 0; string first = null;
            for (int k = 0; k < 300; k++)
            {
                var pages = new JObject(); int n = 1 + rnd.Next(7);
                for (int i = 0; i < n; i++) pages["plan/" + (i == 0 ? "the-plan" : "p" + i)] = Page(string.Join("\n", Enumerable.Range(0, 1 + rnd.Next(60)).Select(l => "p" + i + "l" + l + " x" + new string('x', rnd.Next(120)))), "Autumn " + (1 + i) + ", 1089, 14:00", Now - i);
                string got = Read(Folder(pages)).TrimEnd(); string[] lines = got.Split('\n');
                int cuts = lines.Count(l => l == "(cut here)"), counted = string.Join("\n", lines.Where(l => l != "(cut here)" && !l.StartsWith("Left out for"))).TrimEnd().Length;
                string[] shown = lines.Where(l => l.StartsWith("[")).Select(l => l.Substring(1, l.IndexOf(',') - 1)).ToArray(), left = lines.Last().StartsWith("Left out for their length: ") ? Regex.Matches(lines.Last(), @"\b(the-plan|p\d+)\b").Select(m => m.Value).ToArray() : new string[0];
                string[] all = pages.Properties().Select(p => p.Name.Substring(5)).ToArray();
                bool whole = all.All(a => got.Contains(N((string)pages["plan/" + a]["text"])));
                bool right = counted <= 8000 && cuts <= 1 && shown.Concat(left).OrderBy(x => x).SequenceEqual(all.OrderBy(x => x)) && (whole == (cuts == 0 && left.Length == 0)) && lines.Where(l => l.StartsWith("p")).All(l => all.Any(a => N((string)pages["plan/" + a]["text"]).Split('\n').Contains(l)));
                if (!right) { wrong++; first = first ?? "plan " + k + ": " + counted + " letters, " + cuts + " cuts, shown " + string.Join(",", shown) + ", left out " + string.Join(",", left) + " of " + n; }
            }
            Check(wrong == 0, "battle-talk.plan-cut: three hundred plans by chance: never longer than allowed, cut once at most, only whole lines, and every page is either there or named (" + wrong + " otherwise" + (first == null ? "" : ", first " + first) + ")");
        }

        private static readonly Dictionary<string, string> Names = new Dictionary<string, string> { ["lord_3_1"] = "Khamûl", ["castle_B"] = "Caras", ["town_V2"] = "Osgiliath", ["lord_3_11"] = "Uvatha", ["p412_388"] = "the place of this battle" };

        private static void Named()
        {
            foreach (var (what, text, want) in new[]
            {
                ("ids with and without brackets", "lord_3_1 holds [castle_B]", "Khamûl [lord_3_1] holds Caras [castle_B]"), ("the name stands there already", "Khamûl [lord_3_1] holds Caras (castle_B).", "Khamûl [lord_3_1] holds Caras (castle_B)."), ("in other capitals", "KHAMÛL lord_3_1", "KHAMÛL lord_3_1"),
                ("an id within another", "lord_3_11 and lord_3_1", "Uvatha [lord_3_11] and Khamûl [lord_3_1]"), ("one inside a longer word", "xlord_3_1 lord_3_1x lord_3_1_b", "xlord_3_1 lord_3_1x lord_3_1_b"), ("one nobody knows", "lord_9_9 and [castle_Z]", "lord_9_9 and [castle_Z]"),
                ("at the beginning, the end and beside marks", "town_V2, then \"castle_B\"; lord_3_1", "Osgiliath [town_V2], then \"Caras [castle_B]\"; Khamûl [lord_3_1]"), ("another's name before it", "Uvatha [lord_3_1]", "Uvatha Khamûl [lord_3_1]"), ("nothing in it", "Take the river.", "Take the river."), ("an empty text", "", ""),
                ("the spot of the battle", "Hold p412_388.", "Hold the place of this battle [p412_388].")
            })
            {
                string got = BattlePlan.Named(text, Names);
                Check(got == want, "battle-talk.ids-named: " + what + " (" + got + (got == want ? "" : ", and not " + want) + ")");
            }
            string page = Read(Folder(new JObject { ["plan/the-plan"] = Page("lord_3_1 takes town_V2.") }), names: Names);
            Check(page.Contains("Khamûl [lord_3_1] takes Osgiliath [town_V2]."), "battle-talk.ids-named: and so in the plan it reads (" + Flat(page) + ")");
            Check(BattlePlan.Named("lord_3_1", null) == "lord_3_1" && BattlePlan.Named(null, Names) is var n && string.IsNullOrEmpty(n), "contract 1: without names, or without a text, nothing happens");
        }

        // ---------------------------------------------------------------- the messages

        private const string PlanHead = "THE PLAN OF YOUR REALM'S AGENT FOR THE CAMPAIGN", WordHead = "THE WORD OF YOUR REALM'S AGENT FOR THIS BATTLE";
        private static readonly string[] Word1 = { "For the whole realm, given Autumn 3, 1089, 14:00: \"Take the bridge.\"", "At all costs: in this battle you have no \"retreat\".", "It binds you like an order." };

        private static JObject A(int n, string kind, string folder = null, string[] word = null, string passed = null, bool agent = true)
        {
            JObject w = kind == "event" ? Event(n) : Wake(n, kind, Ground(null));
            if (w["about"] is JObject about)
            {
                about["load"] = Load; about["hours"] = Now;
                if (folder != null) about["plan_folder"] = folder;
                about["names"] = JObject.FromObject(Names); about["leader"] = "Khamûl"; about["leader_id"] = "lord_3_1"; about["place_id"] = "town_V2"; about["place"] = "Osgiliath";
                if (agent) about["realm_agent"] = true;
            }
            if (word != null) w["word"] = new JArray(word);
            if (passed != null) w["word_passed"] = passed;
            return w;
        }

        private static void PlanInTheMessage()
        {
            string folder = Folder(new JObject { ["plan/the-plan"] = Page("lord_3_1 takes town_V2.") });
            using (var t = new Talking("enemy"))
            {
                string one = t.Ask(A(1, "opening", folder)), two = t.Ask(A(2, "field", folder)), three = t.Ask(A(3, "event"));
                string part = Part(one, PlanHead);
                Check(part != null && N(part).Contains("[the-plan, written Autumn 3, 1089, 14:00]\nKhamûl [lord_3_1] takes Osgiliath [town_V2]."), "battle-talk.whom-it-plays: the first message has the plan its realm's agent has really written (" + Flat(part) + ")");
                Check(!two.Contains(PlanHead) && !three.Contains(PlanHead), "contract 1: and no later one of that conversation");
            }
            using (var t = new Talking("enemy"))
            {
                string one = t.Ask(A(1, "opening", Folder(null, "# Notes\n\n## Plan\n(not set yet)\n")));
                Check(N(Part(one, PlanHead)).Contains(NoPlan) && !one.Contains(Form), "battle-talk.plan-none: an empty form, as at the bridge: it is told that there is no plan yet (" + Flat(Part(one, PlanHead)) + ")");
            }
            using (var t = new Talking("enemy"))
            {
                string one = t.Ask(A(1, "opening"));
                Check(!one.Contains(PlanHead) && !one.Contains("no plan yet"), "contract 1: a realm without an agent: there is no such part");
            }
            using (var t = new Talking("enemy"))
            {
                JObject w = A(1, "opening"); w["about"]["plan_file"] = Path.Combine(folder, "notes.md");
                Check(N(Part(t.Ask(w), PlanHead)).Contains("takes Osgiliath [town_V2]."), "contract 1: a wake from before names a file: the pages beside it are read");
            }
            string longer = Folder(new JObject { ["plan/the-plan"] = Page(Lines("a", 6000)), ["plan/b"] = Page(Lines("b", 6000), hours: Now - 1), ["plan/c"] = Page("At Osgiliath.\n" + Lines("c", 1000), hours: Now - 70) });
            using (var t = new Talking("enemy"))
            {
                string part = N(t.Ask(A(1, "opening", longer)));   // the pages have blank lines between them, so the whole message is looked at
                Check(part.IndexOf("[c,", StringComparison.Ordinal) is int c && c > 0 && (part.IndexOf("[b,", StringComparison.Ordinal) is int b && (b < 0 || b > c)), "battle-talk.plan-cut: too long a plan: the page that names the battle's place comes before a newer one (" + string.Join(" ", part.Split('\n').Where(l => l.StartsWith("["))) + ")");
            }
        }

        private static bool Under(string message, string[] word) => Part(message, WordHead) is string p && N(p).Split('\n').Where(l => l.StartsWith("- ")).Select(l => l.Substring(2)).SequenceEqual(word);

        private static void WordInTheMessage()
        {
            string folder = Folder(new JObject { ["plan/the-plan"] = Page("River.") });
            using (var t = new Talking("enemy"))
            {
                string one = N(t.Ask(A(1, "opening", folder, Word1))), two = t.Ask(A(2, "field")), three = t.Ask(A(3, "event"));
                Check(Under(one, Word1), "battle-word.told: the first message has the word, a line each, marked as its realm's (" + Flat(Part(one, WordHead)) + ")");
                int battle = one.IndexOf("THE BATTLE\n", StringComparison.Ordinal), word = one.IndexOf(WordHead, StringComparison.Ordinal), plan = one.IndexOf(PlanHead, StringComparison.Ordinal);
                Check(battle >= 0 && word > battle && plan > word, "contract 5: after who fights, and before the plan (" + battle + ", " + word + ", " + plan + ")");
                Check(!two.Contains(WordHead) && !three.Contains(WordHead), "contract 5: a wake without it says nothing of it");
            }
            using (var t = new Talking("enemy")) { string one = t.Ask(A(1, "opening", folder)); Check(!one.Contains(WordHead), "contract 5: a wake that has none, from a realm without an agent: no such part"); }
        }

        private static readonly string[] Word2 = { "This changed while the field was loading, and is what holds now.", "For every army that Khamûl leads, given Autumn 3, 1089, 15:00: \"Wait.\"", "It binds you like an order." };

        private static void WordChanged()
        {
            using var t = new Talking("enemy");
            t.Ask(A(1, "opening", null, Word1));
            string two = N(t.Ask(A(2, "field", null, Word2)));
            Check(Under(two, Word2), "battle-word.told-changed: with the wake for its plan it gets the whole new one (" + Flat(Part(two, WordHead)) + ")");
            t.Ask(A(3, "event"));
            string four = N(t.Ask(A(4, "event", null, new[] { "Your realm's agent has taken its word back while the field was loading. You go by your own judgement." })));
            int changed = four.IndexOf("WHAT HAS CHANGED SINCE THE LAST WAKE", StringComparison.Ordinal), word = four.IndexOf(WordHead, StringComparison.Ordinal);
            Check(word > 0 && four.Contains("has taken its word back") && (changed < 0 || word > changed), "contract 5: in a conversation under way, after what has changed (" + changed + ", " + word + ")");
        }

        private static void WordAnew()
        {
            using (var t = new Talking("enemy"))
            {
                t.Ask(A(1, "opening", null, Word1)); t.Ask(A(2, "field", null, Word2));
                t.Tokens = 190000; t.Ask(A(3, "event")); t.Tokens = 5000;
                string anew = N(t.Ask(A(4, "event"))), after = t.Ask(A(5, "event"));
                Check(anew.Contains("THE BATTLE\n") && Under(anew, Word2), "contract 5: a conversation that begins later gets the newest word there was (" + Flat(Part(anew, WordHead)) + ")");
                Check(!after.Contains(WordHead), "contract 5: once");
            }
            using (var t = new Talking("enemy"))
            {
                t.Ask(A(1, "opening", null, Word1));
                t.Fails = 1;
                string retry = N(t.Ask(A(2, "field", null, Word2))), next = N(t.Ask(A(3, "event")));
                Check(Under(retry, Word2) || Under(next, Word2), "contract 5: the message that held a new word got no answer, and the room asks once more by itself: that one has it (" + Flat(Part(retry, WordHead)) + ")");
            }
            using (var t = new Talking("enemy"))
            {
                t.Ask(A(1, "opening", null, Word1));
                t.Fails = 6;
                int had = t.Messages.Count;
                t.Ask(A(2, "field", null, Word2));
                t.Fails = 0;
                string next = N(t.Ask(A(3, "event")));
                Check(Under(next, Word2), "contract 5: nothing came at all: the next message has it (" + (t.Messages.Count - had) + " messages; " + Flat(Part(next, WordHead)) + ")");
            }
            using (var t = new Talking("enemy"))
            {
                t.Ask(A(1, "opening", null, Word1));
                t.Start();
                string goes = N(t.Ask(A(2, "event")));
                Check(goes.Contains("THE BATTLE\n") ? Under(goes, Word1) : !goes.Contains(WordHead), "contract 5: the program was closed and started again: it has it if the battle is told anew, and else not a second time");
            }
        }

        private static void Passed()
        {
            const string line = "The losses in your realm's word are passed since 412 s; 3350 of your 11772 men are lost by now.";
            using var t = new Talking("enemy");
            t.Ask(A(1, "opening", null, Word1)); t.Ask(A(2, "fight"));
            string[] lines = N(t.Ask(A(3, "event", null, null, line))).Split('\n').Where(l => l.Trim().Length > 0).ToArray();
            int why = Array.FindIndex(lines, l => l.StartsWith("Why:")), at = Array.FindIndex(lines, l => l.Trim() == line);
            Check(why >= 0 && at == why + 1, "battle-word.reached: since when the losses are passed stands on a line of its own right below why it is woken (" + why + ", " + at + ")");
            Check(!t.Ask(A(4, "event")).Contains("are passed since"), "contract 6: a wake without it says nothing of it");
        }

        private static void Taught()
        {
            const string paragraph = "The agent that leads your realm on the campaign map can give you a word for a battle. If there is one, your first message has it. It binds you like an order, and it can name losses at which to retreat. When they are reached you are woken once, and each later message says since when they are passed; what you do then is yours to order. Whenever you go against the word, say why in \"against_word\". After the battle that agent reads what the game counted, and what you tell it in your look back.";
            string text = N(Room.Instructions("English"));
            string[] lines = text.Split('\n');
            int own = Array.FindIndex(lines, l => l.Trim().TrimStart('-', ' ') == paragraph), session = Array.FindIndex(lines, l => l.Trim().TrimStart('-', ' ').StartsWith("After the battle there is one session"));
            Check(own > 0 && session >= 0 && own > session && lines.Skip(session + 1).Take(own - session - 1).All(l => l.Trim().Length == 0), "contract 6: it is taught of the word, in the paragraph after the one on the session (" + session + ", " + own + ")");
            Check(text.Contains("your general fallen, the losses that your realm's word names,"), "battle-word.reached: and that these losses wake it");
            // where there is no retreat, and that is every battle in the game
            const string none = "The agent that leads your realm on the campaign map can give you a word for a battle. If there is one, your first message has it. It binds you like an order. There is no \"retreat\" in this battle: where the word speaks of one, that doesn't hold. Whenever you go against the word, say why in \"against_word\". After the battle that agent reads what the game counted, and what you tell it in your look back.";
            foreach (var (what, t) in new[] { ("in the open", RetreatChecks.Text("English", false, false)), ("on its own walls", RetreatChecks.Text("English", true)), ("in a storm", RetreatChecks.Text("English", false, false, null, true)) })
            {
                string[] l1 = N(t).Split('\n');
                int at = Array.FindIndex(l1, l => l.Trim().TrimStart('-', ' ') == none), after = Array.FindIndex(l1, l => l.Trim().TrimStart('-', ' ').StartsWith("After the battle there is one session"));
                Check(at > after && after >= 0 && !l1.Any(l => l.Contains("losses that your realm's word names") || l.Contains("losses at which to retreat")), "battle-word.no-retreat-there: " + what + ": it is taught that no word brings a retreat, and nothing of losses in one (" + after + ", " + at + ")");
                Check(N(t).Contains("\"against_word\": \"<only when you go against your realm's word: why>\","), "battle-word.binds: " + what + ": and where it writes why it goes against it");
            }
            Check(text.Contains("\"against_word\": \"<only when you go against your realm's word: why>\",") && text.IndexOf("\"against_word\": \"<", StringComparison.Ordinal) < text.IndexOf("\"note\":", StringComparison.Ordinal), "battle-word.binds: and where it writes why it goes against it, before \"note\"");
        }

        // ---------------------------------------------------------------- the look back

        private const string One = "20260101-100000", Two = "20260101-120000";

        private static void Asked()
        {
            Check(Reports.Ask(new string[0]) == "", "contract battle-report 6: for no battle nothing is asked");
            foreach (string[] battles in new[] { new[] { One }, new[] { One, Two } })
            {
                string ask = N(Reports.Ask(battles));
                Check(ask.Contains("\"reports\" is read by your realm's agent. It leads the war on the campaign map and has not seen this field. Tell it for each battle by itself, in \"why\", why it went as it did, and in \"next\", what it would take next time. At most 600 characters each. Battles: " + string.Join(", ", battles) + "."), "battle-report.asked: " + battles.Length + ": it is asked for each battle by itself (" + Flat(ask) + ")");
            }
        }

        private static string Show(List<ReportWords> w) => w == null ? "null" : w.Count == 0 ? "none" : string.Join("; ", w.Select(x => x.Battle + ": " + (x.Why ?? "-") + " / " + (x.Next ?? "-")));

        private static void ReadsWords()
        {
            void Is(string what, string answer, string[] battles, string want) { string got = Show(Reports.Read(JObject.Parse(answer.Replace('\'', '"')), battles)); Check(got == want, "contract battle-report 6: " + what + " (" + got + (got == want ? "" : ", and not " + want) + ")"); }
            string[] one = { One }, two = { One, Two };
            Is("a list with one", "{'reports': [{'battle': '" + One + "', 'why': 'Narrow.', 'next': 'Boats.'}]}", one, One + ": Narrow. / Boats.");
            Is("one object in place of the list", "{'reports': {'battle': '" + One + "', 'why': 'Narrow.'}}", one, One + ": Narrow. / -");
            Is("without the battle's name, when only one was asked for", "{'reports': [{'next': 'Boats.'}]}", one, One + ": - / Boats.");
            Is("without it, when two were", "{'reports': [{'next': 'Boats.'}, {'battle': '" + Two + "', 'why': 'x'}]}", two, Two + ": x / -");
            Is("a battle nobody asked for", "{'reports': [{'battle': '20250101-000000', 'why': 'x'}]}", one, "none");
            Is("two for the same battle: the last counts", "{'reports': [{'battle': '" + One + "', 'why': 'a'}, {'battle': '" + One + "', 'why': 'b'}]}", one, One + ": b / -");
            Is("nothing in it", "{'reports': [{'battle': '" + One + "', 'why': '', 'next': 7}]}", one, "none");
            Is("no reports at all", "{'notes': 'x'}", one, "none");
            Is("rubbish in their place", "{'reports': 'x'}", one, "none");
            Is("rubbish among them", "{'reports': [7, null, 'x', {'battle': '" + One + "', 'why': 'a'}]}", one, One + ": a / -");
            Check(Reports.Read(null, one)?.Count == 0, "contract battle-report 6: no answer gives no words");
            string longer = string.Concat(Enumerable.Repeat("bridge ", 200));
            string cut = Reports.Read(new JObject { ["reports"] = new JArray(new JObject { ["battle"] = One, ["why"] = longer }) }, one).Single().Why;
            Check(cut.Length <= 611 && cut.EndsWith("bridge (cut here)"), "battle-report.words-cut: too long an answer is cut at the end of a word, and marked (" + cut.Length + ")");
        }

        private static void Fight(Talking t, bool agent) { t.Ask(A(1, "opening", agent: agent)); t.Ask(A(2, "field", agent: agent)); t.Ask(A(3, "event")); }
        private static JObject Report(Talking t, string battle) { string f = Path.Combine(t.Dir, battle, "report.json"); return File.Exists(f) ? JObject.Parse(File.ReadAllText(f)) : null; }
        private const string Speaks = "{\"reports\": [{\"battle\": \"" + One + "\", \"why\": \"The bridge was narrow.\", \"next\": \"Boats.\"}], \"notes\": \"it is over\", \"summary\": \"S\"}";

        private static void LooksBack()
        {
            using (var t = new Talking("enemy") { Reply = m => RetreatChecks.Session(m) ? Speaks : null })
            {
                Fight(t, true);
                string message = N(RetreatChecks.LookBack(t, "they won", null));
                Check(message.Contains("Battles: " + One + ".") && message.Contains("\"reports\": [{\"battle\": \"" + One + "\""), "battle-report.asked: the look back asks for its words to its realm's agent, and shows how they are written");
                JObject r = Report(t, One);
                Check((string)r?["battle"] == One && (string)r["why"] == "The bridge was narrow." && (string)r["next"] == "Boats." && r["at"] != null, "contract battle-report 6: they lie in that battle's folder (" + (r?.ToString(Newtonsoft.Json.Formatting.None) ?? "nothing") + ")");
            }
            string without;
            using (var t = new Talking("enemy") { Reply = m => RetreatChecks.Session(m) ? Speaks : null })
            {
                Fight(t, false);
                without = N(RetreatChecks.LookBack(t, "they won", null));
                Check(!without.Contains("\"reports\"") && !without.Contains("realm's agent. It leads") && Report(t, One) == null, "battle-report.no-report: a realm without an agent: nothing is asked for, and nothing written");
            }
            using (var t = new Talking("enemy") { Reply = m => RetreatChecks.Session(m) ? "{\"notes\": \"n\", \"summary\": \"S\"}" : null })
            {
                Fight(t, true);
                RetreatChecks.LookBack(t, "they won", null);
                Check(Report(t, One) == null, "battle-report.nobody-waits: it writes no words: there is no file, and the look back is done all the same");
            }
            // the look back fails; it is held after the next battle, for both
            using (var t = new Talking("enemy"))
            {
                bool failed = false;
                t.Brings = m => { if (!RetreatChecks.Session(m) || failed) return null; failed = true; return new CallResult { Error = "nothing came", Seconds = 1 }; };
                t.Reply = m => RetreatChecks.Session(m) ? "{\"reports\": [{\"battle\": \"" + One + "\", \"why\": \"First.\"}, {\"battle\": \"" + Two + "\", \"why\": \"Second.\"}], \"notes\": \"n\", \"summary\": \"S\"}" : null;
                Fight(t, true);
                RetreatChecks.LookBack(t, "they won", null);
                bool early = Report(t, One) != null && !failed;
                t.Battle = Two;
                Fight(t, true);
                RetreatChecks.LookBack(t, "you won", null);
                Check(!early && (string)Report(t, One)?["why"] == "First." && ((string)Report(t, Two)?["why"] == "Second." || Report(t, Two) == null), "battle-report.asked: one look back that failed and was held later: each battle's words lie in its own folder (" + (string)Report(t, One)?["why"] + " / " + (string)Report(t, Two)?["why"] + ")");
            }
        }

        // ---------------------------------------------------------------- my lieutenant, and the realms' agents

        private static void MyLieutenant()
        {
            Role mine = Role.For("lieutenant");
            string text = N(mine.Instructions("English"));
            Check(!text.Contains("against_word") && !text.Contains("realm's word") && !text.Contains("\"reports\""), "battle-word.not-for-me: my lieutenant isn't taught anything of a word or a report");
            using var t = new Talking("lieutenant") { Reply = m => "{\"say\": \"yes\"}" };
            JObject w = Mine(1, Ground(null)); w["word"] = new JArray(Word1); w["word_passed"] = "PASSED";
            string one = t.Ask(w);
            Check(!one.Contains(WordHead) && !one.Contains("Take the bridge.") && !one.Contains("PASSED"), "battle-word.not-for-me: and reads none, even if one stood in his wake");
        }

        /// <summary>What both sets of instructions say of the commander and the word (contract battle-word, 8).</summary>
        private const string TheLine = "- When a lord of yours leads the army he meets in person, another agent, its commander, leads on the field. It reads your plan pages and your word for the battle, in any answer: `\"battle_word\": [{\"for\": \"lord_A\", \"say\": \"Take the bridge.\", \"until\": 48}]`. `for` is a lord, a castle, town, village or spot (battles within 6) or \"realm\"; a lord's word goes before a place's, that before the realm's. No battle against him has a retreat: each is fought to the end, and a word to draw off, or at what losses to, doesn't hold. An army that loses in the open is gone from the map, and its lords are caught or get away without a party. So is one that loses a storm, unless men of it never came in: with them the siege goes on. A word stands for `until` hours, else until you change it or send `\"end\": true`; a fight goes by the one in force at its start (plan/battle-words). Its report wakes you unless you won (intelligence/commander-reports).";

        private static void RealmsRead()
        {
            string dir = AppContext.BaseDirectory;
            while (dir != null && !Directory.Exists(Path.Combine(dir, "agent", "facts-only"))) dir = Path.GetDirectoryName(dir.TrimEnd('\\'));
            if (dir == null) { Check(false, "contract 8: the instructions of the realms' agents are found"); return; }
            string line = null;
            foreach (string f in new[] { "agent/facts-only/warroom-system.template.md", "agent/warroom-system.template.md", "agent/warroom-continuous.template.md" })
            {
                string text = N(File.ReadAllText(Path.Combine(dir, f)));
                string[] mine = text.Split('\n').Where(l => l.Contains("\"battle_word\"")).ToArray();
                Check(mine.Length == 1 && mine[0].StartsWith("- When a lord of yours leads the army he meets in person,"), "battle-word.instructions: " + f + ": one line on the commander and the word (" + mine.Length + ")");
                if (mine.Length != 1) continue;
                Check(mine[0].TrimEnd() == TheLine, "battle-word.instructions: " + f + ": word for word the contract's line (" + (mine[0].TrimEnd() == TheLine ? "as it should be" : "it is another") + ")");
                line ??= mine[0];
                Check(mine[0] == line, "battle-word.instructions: " + f + ": in the same words as the others");
                int at = text.IndexOf(mine[0], StringComparison.Ordinal), head = text.LastIndexOf("\n## ", at, StringComparison.Ordinal);
                Check(head >= 0 && text.Substring(head + 1).StartsWith("## The human player"), "contract 8: " + f + ": in the part on me, which is left out where nobody plays in person");
            }
            Match advice = Regex.Match(line ?? "", @"\b(should|ought|better|best to|avoid|make sure|wise|advisable|consider)\b", RegexOptions.IgnoreCase);
            Check(line != null && !advice.Success, "battle-word.instructions: facts, and never when to use one (" + (advice.Success ? advice.Value : "no advice") + ")");
        }
    }
}
