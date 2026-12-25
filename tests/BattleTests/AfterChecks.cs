using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using BannerlordAgents.BattleRoom;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace BattleTests
{
    /// <summary>
    /// The unit battle-after (ontology/units.yaml): what the agent keeps from its battles. Written from the unit's entries and its contract alone, without seeing the code; each
    /// check begins with the id of the entry it tests, or with "contract". All of it happens in made-up folders. That the session runs beside the game and is broken off when a
    /// battle opens (battle-after.session, battle-after.battle-first), and what the agent is shown for it (battle-after.sees), needs the running room and is for a reader.
    /// </summary>
    internal static class AfterChecks
    {
        private const string A = "20261225-091500", B = "20261225-101500", C = "20261225-111500", D = "20261225-121500", E = "20261225-131500";
        private const string Line = "hold the line", Feint = "feint", Late = "late charge";

        private static string _root;
        private static int _folders;

        internal static void Run(string root)
        {
            _root = root;
            Program.Part("battle-after.kept: what a new conversation begins with", WhatAConversationBeginsWith);
            Program.Part("battle-after.battle-first: who waits for a session", WhoWaits);
            Program.Part("battle-after.writes: a session is written down", ASession);
            Program.Part("battle-after.writes: orders kept, changed, refused, thrown away", Orders);
            Program.Part("contract: names of orders", Names);
            Program.Part("contract: an answer with nothing or nonsense in it", Nonsense);
            Program.Part("battle-talk.earlier-save: an answer for battles that aren't waiting", NotWaiting);
            Program.Part("battle-talk.earlier-save: battles undone by a load", EarlierSave);
            Program.Part("contract: a broken state.json", BrokenState);
            Program.Part("contract: broken off between two steps", BrokenOff);
        }

        // ---------- what a new conversation begins with ----------

        private static void WhatAConversationBeginsWith()
        {
            string dir = Folder();
            Check(Open(dir).Opening() == "" && Open(dir).Waiting.Count == 0, "battle-after.kept: a test that has just begun has no orders, no summary and nobody waiting, also when its folder isn't there yet");

            JObject line = Def("stand in two ranks"), feint = Def("run and turn, by Rhûn's \"old\" way");
            string summary = "First line, with ç, ğ and û.\n\nHis archers stand behind; \"never\" chase them.\n- last line";
            Fight(dir, A, 100);
            Session(dir, new[] { A }, Answer("only-in-the-notes: his cavalry came late", summary, Make(Line, line), Make(Feint, feint)));
            string opening = Open(dir).Opening();
            Check(Holds(opening, line) && Holds(opening, feint), "contract: Opening holds every own order whole (" + Short(opening) + ")");
            Check(opening.Contains(Line) && opening.Contains(Feint), "contract: Opening names every own order");
            Check(Flat(opening).Contains(Flat(summary)), "contract: Opening holds the summary whole, with all its lines and letters");
            Check(!opening.Contains("only-in-the-notes"), "contract: Opening never holds the notes");

            dir = Folder();
            Fight(dir, A, 100);
            Session(dir, new[] { A }, Answer("only notes here", null));
            Check(Open(dir).Opening() == "", "contract: with notes alone there is nothing to begin with (" + Short(Open(dir).Opening()) + ")");
            Fight(dir, B, 110);
            Session(dir, new[] { B }, Answer(null, "a summary alone"));
            Check(Open(dir).Opening().Contains("a summary alone"), "contract: a summary without any order is given");

            dir = Folder();
            Fight(dir, A, 100);
            Session(dir, new[] { A }, Answer(null, null, Make(Line, line)));
            Check(Holds(Open(dir).Opening(), line), "contract: an order without any summary is given");
            Fight(dir, B, 110);
            Session(dir, new[] { B }, Answer(null, null, Drop(Line)));
            Check(Open(dir).Opening() == "", "contract: once the only order is thrown away there is nothing left (" + Short(Open(dir).Opening()) + ")");

            // many and long
            dir = Folder();
            var many = Enumerable.Range(1, 40).ToDictionary(i => "order " + i, i => Def("way " + i + " " + new string((char)('a' + i % 26), 1500)));
            string longSummary = string.Join("\n", Enumerable.Range(1, 400).Select(i => "lesson " + i + ": " + new string('x', 60)));
            Fight(dir, A, 100);
            Session(dir, new[] { A }, Answer(null, longSummary, many.Select(m => (JToken)Make(m.Key, m.Value)).ToArray()));
            opening = Open(dir).Opening();
            int whole = many.Count(m => Holds(opening, m.Value));
            Check(whole == 40, "contract: forty long orders all stand there whole (" + whole + ")");
            Check(Flat(opening).Contains(Flat(longSummary)), "contract: a long summary isn't cut");

            // a file that can't be read, and what a crash left lying about
            dir = Folder();
            Fight(dir, A, 100);
            Session(dir, new[] { A }, Answer("notes", summary, Make(Line, line), Make(Feint, feint)));
            Write(dir, "{\"about\": \"cut off he", "orders", "broken.json");
            Write(dir, "", "orders", "empty.json");
            Write(dir, "{\"about\": \"half-written-left-over\"}", "orders", "left.json.tmp");
            Write(dir, "half-written-left-over", "summary.md.tmp");
            opening = Open(dir).Opening();
            Check(Holds(opening, line) && Holds(opening, feint) && Flat(opening).Contains(Flat(summary)), "contract: an order file that can't be read doesn't take the others or the summary with it");
            Check(!opening.Contains("half-written-left-over"), "contract: files left over from a crash aren't shown");

            // two campaigns
            string other = Folder();
            Fight(other, A, 100);
            Session(other, new[] { A }, Answer(null, "of the other campaign"));
            Check(!Open(dir).Opening().Contains("of the other campaign") && !Open(other).Opening().Contains("ranks"), "battle-after.kept: two campaigns know nothing of each other");
        }

        // ---------- who waits ----------

        private static void WhoWaits()
        {
            string dir = Folder();
            var m = Open(dir);
            m.BattleBegins(A, 100, "load 1");
            Check(Waits(dir, m), "battle-after.session: a battle that is still going on doesn't wait for a session (" + Words(m.Waiting) + ")");
            m.BattleOver(A);
            Check(Waits(dir, m, A), "battle-after.session: once it is over it waits, also after the room was started anew (" + Words(m.Waiting) + ")");
            m.BattleOver(A);
            Check(Waits(dir, m, A), "battle-after.session: told twice that it is over, it still waits once (" + Words(m.Waiting) + ")");
            m.BattleBegins(B, 110.5, "load 2");
            Check(Waits(dir, m, A), "battle-after.battle-first: a battle without a session still waits when the next one begins (" + Words(m.Waiting) + ")");
            m.BattleOver(B);
            m.BattleBegins(C, 120, "load 2");
            m.BattleOver(C);
            Check(Waits(dir, m, A, B, C), "battle-after.battle-first: three battles without a session wait, the oldest first (" + Words(m.Waiting) + ")");

            m.SessionDone(new[] { A }, new JObject(), NoFaults);
            Check(Waits(dir, m, B, C), "battle-after.battle-first: a session for one of them leaves the others waiting (" + Words(m.Waiting) + ")");
            JObject state = Parse(Read(dir, "state.json")) as JObject;
            Check(state?["waiting"] is JArray w && Same(w, new JArray(B, C)), "contract: state.json lists those that wait (" + Read(dir, "state.json") + ")");
            var rows = ((state?["battles"] as JArray) ?? new JArray()).OfType<JObject>().Select(r => r["battle"] + " " + Num((double?)r["hours"] ?? -1) + " " + r["load"] + " " + r["session"]).OrderBy(r => r, StringComparer.Ordinal).ToArray();
            Check(rows.SequenceEqual(new[] { A + " 100 load 1 True", B + " 110.5 load 2 False", C + " 120 load 2 False" }), "contract: state.json holds each battle once with its hour, its load and whether it had its session, from which the module tells what was undone (" + Words(rows) + ")");

            m.SessionDone(m.Waiting, Answer("for both", null), NoFaults);
            Check(Waits(dir, m), "battle-after.battle-first: one session for all that wait, given just as Waiting gives them, leaves nobody (" + Words(m.Waiting) + ")");
            Check(NotesStand(dir, "for both", B, C) && !File.Exists(Path.Combine(dir, "notes", A + ".md")), "contract: the text of a session for two battles goes whole into the file of each, and into no other");
            m.BattleOver(B);
            Check(Waits(dir, m), "contract: a battle that had its session never waits again (" + Words(m.Waiting) + ")");
            m.BattleBegins(C, 120, "load 2");
            m.BattleOver(C);
            Check(Waits(dir, m), "contract: nor when all of it is told once more (" + Words(m.Waiting) + ")");

            // broken off, and the room closed in a battle
            dir = Folder();
            Open(dir).BattleBegins(A, 100, "load 1");
            Fight(dir, B, 110);
            Check(Waits(dir, null, B), "contract: a battle whose end nobody saw doesn't wait (" + Words(Open(dir).Waiting) + ")");
            Open(dir).BattleOver(A);
            Check(Waits(dir, null, A, B), "contract: the oldest battle comes first, also when its end is told last (" + Words(Open(dir).Waiting) + ")");

            dir = Folder();
            Open(dir).BattleOver(A);
            Check(Waits(dir, null, A), "contract: a battle whose beginning the room missed waits all the same (" + Words(Open(dir).Waiting) + ")");
            Session(dir, new[] { A }, Answer("missed its beginning", "from it"));
            Check(Waits(dir, null) && NotesStand(dir, "missed its beginning", A) && Open(dir).Opening().Contains("from it"), "contract: and has its session like any other");
            Open(dir).BattleOver(A);
            Check(Waits(dir, null), "contract: but only one (" + Words(Open(dir).Waiting) + ")");

            // written by hand in the contract's shape
            dir = Folder();
            Write(dir, "{\"waiting\": [\"" + A + "\", \"" + B + "\"], \"battles\": [{\"battle\": \"" + A + "\", \"hours\": 100, \"load\": \"x\", \"session\": false}, {\"battle\": \"" + B + "\", \"hours\": 1234.5, \"load\": \"x\", \"session\": false}]}", "state.json");
            Check(Waits(dir, null, A, B), "contract: a state.json of the agreed shape is understood (" + Words(Open(dir).Waiting) + ")");
        }

        // ---------- a session ----------

        private static void ASession()
        {
            string dir = Folder();
            Fight(dir, A, 100);
            string notes = "His riders came late.\nLine two: ç ğ û \"quoted\" \\ back.";
            List<string> said = Session(dir, new[] { A }, Answer(notes, "summary one"));
            Check(said != null && said.Count == 0, "contract: a session without orders gives no line (" + Words(said) + ")");
            Check(NotesStand(dir, notes, A), "battle-after.writes: the notes stand whole in notes\\<battle>.md (" + Short(Read(dir, "notes", A + ".md")) + ")");
            Check(Summary(dir) == "summary one", "contract: the summary stands in summary.md (" + Summary(dir) + ")");

            Fight(dir, B, 110);
            Session(dir, new[] { B }, Answer("notes of the second", null));
            Check(Summary(dir) == "summary one", "contract: a summary left out leaves the old one (" + Summary(dir) + ")");
            Check(NotesStand(dir, notes, A) && NotesStand(dir, "notes of the second", B), "battle-after.kept: a later session leaves the notes of earlier battles alone");

            Fight(dir, C, 120);
            Session(dir, new[] { C }, Answer(null, "summary two"));
            Check(Summary(dir) == "summary two", "contract: a new summary takes the place of the old one, it isn't added to it (" + Summary(dir) + ")");

            foreach ((string what, JToken value) in new (string, JToken)[] { ("empty", ""), ("blank", " \n "), ("null", JValue.CreateNull()), ("a number", 7), ("a list", new JArray("x")), ("an object", new JObject { ["a"] = "x" }) })
            {
                string id = NewBattle();
                Fight(dir, id, 130);
                Session(dir, new[] { id }, new JObject { ["notes"] = "n", ["summary"] = value });
                Check(Summary(dir) == "summary two" && Waits(dir, null), "contract: a summary that is " + what + " leaves the old one, and the session counts (" + Summary(dir) + ")");
            }
        }

        // ---------- orders ----------

        private static void Orders()
        {
            string dir = Folder();
            JObject one = Def("one"), two = Def("two"), three = Def("three"), bad = Def("bad");
            var asked = new List<string>();
            Fight(dir, A, 100);
            List<string> said = Session(dir, new[] { A }, Answer(null, null, Make(Line, one), Make(Feint, two)), t => { asked.Add(t); return null; });
            Check(said.Count == 2 && said[0].Contains(Line) && said[1].Contains(Feint), "contract: one line for each order, in their order, with its name (" + Words(said) + ")");
            Check(asked.Count == 2 && Same(Parse(asked[0]), one) && Same(Parse(asked[1]), two), "battle-after.writes: each order goes through the check, which gets the text of its definition alone (" + Short(string.Join("; ", asked)) + ")");
            Check(Stands(dir, Line, one) && Stands(dir, Feint, two), "contract: each stands whole in orders\\<name>.json, the definition alone (" + Short(Read(dir, "orders", Line + ".json")) + ")");

            // changed
            Fight(dir, B, 110);
            said = Session(dir, new[] { B }, Answer(null, null, Make(Line, three)));
            string opening = Open(dir).Opening();
            Check(said.Count == 1 && said[0].Contains(Line), "contract: a changed order gives its line (" + Words(said) + ")");
            Check(Holds(opening, three) && !Holds(opening, one) && Holds(opening, two), "battle-after.writes: a changed order takes the place of the old one, the others stay");

            // refused while an older one stands
            string before = Read(dir, "orders", Line + ".json");
            Fight(dir, C, 120);
            said = Session(dir, new[] { C }, Answer(null, "after the refusal", Make(Line, bad), Make("brand new", bad), Make(Late, one)), t => t.Contains("\"bad") ? "step 2 leads nowhere" : null);
            opening = Open(dir).Opening();
            Check(said.Count == 3 && said[0].Contains(Line) && said[0].Contains("step 2 leads nowhere") && said[1].Contains("brand new") && said[1].Contains("step 2 leads nowhere") && !said[2].Contains("step 2"),
                  "battle-after.writes: a refused order's line has its name and its faults (" + Words(said) + ")");
            Check(Read(dir, "orders", Line + ".json") == before && Holds(opening, three), "contract: a refused order leaves the older one of its name as it was");
            Check(!Holds(opening, bad) && Count(dir) == 3, "battle-after.writes: what is refused isn't kept (" + Count(dir) + " orders)");
            Check(Holds(opening, one) && opening.Contains("after the refusal"), "battle-after.writes: the orders beside it and the summary count all the same");

            // thrown away
            Fight(dir, D, 130);
            int others = 0;
            said = Session(dir, new[] { D }, Answer(null, null, Drop(Feint), Drop("never was"), Make("after it", two)), t => { if (!Same(Parse(t), two)) others++; return null; });
            opening = Open(dir).Opening();
            Check(!opening.Contains(Feint) && !File.Exists(Path.Combine(dir, "orders", Feint + ".json")), "battle-after.writes: an order thrown away is gone");
            Check(said.Count == 3 && said[0].Contains(Feint) && said[1].Contains("never was"), "contract: throwing away one that isn't there gives its line and does no harm (" + Words(said) + ")");
            Check(Holds(opening, two) && Holds(opening, three) && Holds(opening, one), "battle-after.writes: the orders beside a thrown away one stay, also the one after an order that isn't there");
            Check(others == 0, "contract: nothing is checked for an order that is thrown away");

            // the same name twice in one answer
            dir = Folder();
            Fight(dir, A, 100);
            said = Session(dir, new[] { A }, Answer(null, null, Make("twice", one), Make("twice", two), Make("made then dropped", three), Drop("made then dropped"), Drop("dropped then made"), Make("dropped then made", three)));
            opening = Open(dir).Opening();
            Check(said.Count == 6 && Stands(dir, "twice", two), "contract: of two orders of one name in an answer the later counts (" + Words(said) + ")");
            Check(!opening.Contains("made then dropped") && Stands(dir, "dropped then made", three) && Count(dir) == 2, "contract: made and thrown away, thrown away and made: what is said last holds");
            Fight(dir, B, 110);
            Session(dir, new[] { B }, Answer(null, null, Make("twice", three), Make("twice", bad)), t => t.Contains("\"bad") ? "no" : null);
            Check(Stands(dir, "twice", three), "contract: a refused one doesn't undo the good one of the same name before it");
            Fight(dir, C, 120);
            said = Session(dir, new[] { C }, Answer("kept", null, Make("twice", bad), Make(Late, one)), t => t.Contains("\"bad") ? throw new InvalidOperationException("the check broke") : (string)null);
            Check(said.Count == 2 && said[0].Contains("twice") && Stands(dir, "twice", three) && Stands(dir, Late, one) && NotesStand(dir, "kept", C) && Waits(dir, null),
                  "battle-after.writes: an order whose check breaks isn't kept, and the rest of the answer counts (" + Words(said) + ")");
        }

        // ---------- names ----------

        private static void Names()
        {
            JObject one = Def("one"), two = Def("two");

            // capitals and spaces at the ends make no other name, in Turkish either, where a capital i keeps its dot
            CultureInfo was = CultureInfo.CurrentCulture;
            foreach (string culture in new[] { "en-US", "tr-TR" })
                try
                {
                    CultureInfo.CurrentCulture = new CultureInfo(culture);
                    string d = Folder();
                    Fight(d, A, 100);
                    Session(d, new[] { A }, Answer(null, null, Make("Fight in line", one)));
                    Fight(d, B, 110.5);
                    List<string> l = Session(d, new[] { B }, Answer(null, null, Make("  FIGHT IN LINE ", two)));
                    string shown = Open(d).Opening();
                    Check(l.Count == 1 && Count(d) == 1 && Holds(shown, two) && !Holds(shown, one), "contract: a name in other capitals or with spaces at its ends is the same order, " + culture + " (" + Words(l) + "; " + Count(d) + " orders)");
                    Fight(d, C, 120);
                    Session(d, new[] { C }, Answer(null, null, Drop("fight in Line ")));
                    Check(Open(d).Opening() == "" && Count(d) == 0, "contract: and thrown away by either, " + culture + " (" + Count(d) + " orders)");
                }
                finally { CultureInfo.CurrentCulture = was; }

            // names that may be: letters, digits, spaces, hyphens, up to 40, also those that only look like a device's
            string dir = Folder();
            string forty = "forty " + new string('n', 34);
            string[] good = { "a", "7", "Left-wing 2", forty, "console", "com10", "null", "con-1", "lpt", "auxiliary" };
            var defs = good.ToDictionary(n => n, n => Def("good " + Array.IndexOf(good, n)));
            Fight(dir, A, 100);
            List<string> said = Session(dir, new[] { A }, Answer(null, null, good.Select(n => (JToken)Make(n, defs[n])).ToArray()));
            string opening = Open(dir).Opening();
            string[] lost = good.Where(n => !Stands(dir, n, defs[n]) || !Holds(opening, defs[n])).ToArray();
            Check(said.Count == good.Length && lost.Length == 0 && opening.Contains(forty), "contract: names of letters, digits, spaces and hyphens are kept, up to 40 of them (not kept: " + Words(lost) + ")");

            // names that may not be; the folder stands deep in a box, so that whatever gets out is seen, and something stands outside that could be hit
            string box = Folder();
            dir = Path.Combine(box, "memory", "test");
            Fight(dir, A, 100);
            Session(dir, new[] { A }, Answer(null, null, Make(Line, two)));
            Write(box, "not an order", "memory", "up.json");
            Write(box, "not an order", "elsewhere", "x.json");
            string stateBefore = Read(dir, "summary.md");
            string[] bad = { "hold: the/line", @"..\..\up", "../../up", @"..\summary", "in/side", @"in\side", "a:b", "what?", "star*", "<this>", "a|b", "say \"so\"", "a dot.", "with.dot", "..", ".", "under_score", "comma, too", "tab\there", "two\nlines",
                             "CON", "nul", "Aux", "prn", "com1", "LPT9", " con ", "", "   ", "f" + forty, new string('n', 400), Path.Combine(box, "elsewhere", "x"), Path.Combine(box, "elsewhere", "y") };
            Fight(dir, B, 110);
            said = Session(dir, new[] { B }, Answer("beside them", null, bad.Select(n => (JToken)Make(n, one)).Append(Make("after them", two)).ToArray()));
            opening = Open(dir).Opening();
            Check(said.Count == bad.Length + 1 && said.All(l => !string.IsNullOrWhiteSpace(l)) && said[0].Contains("hold: the/line"), "contract: every order with a name that can't be is refused with a line (" + said.Count + " lines for " + (bad.Length + 1) + " orders; " + Short(said.FirstOrDefault()) + ")");
            Check(Count(dir) == 2 && !Holds(opening, one), "contract: and none of them is kept (" + Words(Snap(dir).Keys) + ")");
            Check(Stands(dir, "after them", two) && NotesStand(dir, "beside them", B) && Waits(dir, null), "contract: the order after them and the notes count");
            Check(Outside(box, dir) == "", "contract: nothing is written outside the folder (" + Outside(box, dir) + ")");
            Fight(dir, C, 120);
            Program.Part("contract: throwing away orders with names that can't be", () => said = Session(dir, new[] { C }, Answer(null, null, bad.Select(n => (JToken)Drop(n)).Append(Drop("after them")).ToArray())));
            Check(said.Count == bad.Length + 1 && Outside(box, dir) == "" && Read(dir, "summary.md") == stateBefore && Stands(dir, Line, two) && Count(dir) == 1, "contract: thrown away by such a name, nothing outside orders\\ is lost, and no other order (" + Outside(box, dir) + "; " + Words(Snap(dir).Keys) + ")");

            // letters of other tongues and a line's end behind the name: kept or refused, but with a line, and the rest counts
            foreach (string name in new[] { "Rhûn çığ", "hold\n", "hold\t", "Лук 1" })
            {
                dir = Folder();
                Fight(dir, A, 100);
                said = Session(dir, new[] { A }, Answer("n", null, Make(name, one), Make(Late, two)));
                opening = Open(dir).Opening();
                bool kept = Holds(opening, one);
                Check(said.Count == 2 && Stands(dir, Late, two) && Waits(dir, null) && Count(dir) == (kept ? 2 : 1), "contract: an order named " + JsonConvert.ToString(name) + " is " + (kept ? "kept" : "refused") + " with a line, and the one after it counts (" + Words(said) + ")");
            }

            // no name at all
            dir = Folder();
            Fight(dir, A, 100);
            said = Session(dir, new[] { A }, Answer(null, null, new JObject { ["definition"] = one.DeepClone() }, new JObject { ["name"] = null, ["definition"] = one.DeepClone() }, new JObject { ["drop"] = true }, Make(Line, two)));
            Check(said.Count == 4 && Count(dir) == 1 && Stands(dir, Line, two), "contract: an order without a name is refused with a line, the one after it is kept (" + Words(said) + ")");
        }

        // ---------- nothing or nonsense ----------

        private static void Nonsense()
        {
            JObject one = Def("one"), two = Def("two");
            string dir = Folder();
            Fight(dir, A, 100);
            Session(dir, new[] { A }, Answer("n", "old summary", Make(Line, one), Make(Feint, two)));
            Dictionary<string, string> before = Snap(dir);

            Fight(dir, B, 110);
            List<string> said = Session(dir, new[] { B }, new JObject());
            Check(said != null && said.Count == 0 && Waits(dir, null) && Differs(before, Snap(dir), "notes") == "", "contract: an answer with nothing in it is a session all the same, and changes nothing (" + Differs(before, Snap(dir), "notes") + ")");

            Fight(dir, C, 120);
            said = Session(dir, new[] { C }, null);
            Check(said != null && Waits(dir, null, C) && Differs(before, Snap(dir), "notes") == "", "contract: without any answer the battle goes on waiting, and nothing changes (waiting: " + Words(Open(dir).Waiting) + ")");

            var odd = new List<string>();
            string[] kinds = { "{\"notes\": 5}", "{\"notes\": [\"a\", 1]}", "{\"notes\": {\"a\": 1}}", "{\"notes\": null}", "{\"orders\": null}", "{\"orders\": 5}", "{\"orders\": \"text\"}", "{\"orders\": []}", "{\"orders\": {}}",
                               "{\"orders\": [null, 5, \"x\", [], {}, true]}", "{\"order\": 1, \"else\": {\"summary\": \"not this one\"}}" };
            foreach (string text in kinds)
            {
                string id = NewBattle();
                try
                {
                    Fight(dir, id, 130);
                    said = Session(dir, new[] { id }, JObject.Parse(text));
                    if (said == null || !Waits(dir, null, C) || Differs(before, Snap(dir), "notes") != "") odd.Add(text + " -> waiting " + Words(Open(dir).Waiting) + "; " + Differs(before, Snap(dir), "notes"));
                }
                catch (Exception e) { odd.Add(text + " -> threw " + e.GetType().Name); }
            }
            Check(odd.Count == 0, "contract: nonsense in an answer changes no order and no summary, and the session counts (" + (odd.Count == 0 ? kinds.Length + " kinds" : string.Join("; ", odd)) + ")");

            // bad entries among good ones; each of them names an order that already stands, and none may touch it
            string[] entries = { "{\"name\": \"feint\"}", "{\"name\": \"feint\", \"definition\": null}", "{\"name\": \"feint\", \"definition\": 5}", "{\"name\": \"feint\", \"definition\": [1]}", "{\"name\": \"feint\", \"definition\": \"go there\"}", "{\"name\": \"feint\", \"drop\": false}" };
            var orders = new List<JToken> { Make("before them", Def("three")) };
            orders.AddRange(entries.Select(JObject.Parse));
            orders.Add(Make("after them", Def("four")));
            Fight(dir, D, 140);
            said = Session(dir, new[] { D }, Answer("still kept", "new summary", orders.ToArray()));
            Check(said.Count == entries.Length + 2 && said.Skip(1).Take(entries.Length).All(l => l.Contains(Feint)), "contract: an entry without a usable definition gets its line, with its name (" + Words(said) + ")");
            Check(Stands(dir, Feint, two), "contract: an entry without a usable definition leaves the order of that name as it was (" + Short(Read(dir, "orders", Feint + ".json")) + ")");
            Check(Stands(dir, "before them", Def("three")) && Stands(dir, "after them", Def("four")) && Summary(dir) == "new summary" && NotesStand(dir, "still kept", D), "contract: bad entries take nothing else of the answer with them");
            Fight(dir, E, 150);
            said = Session(dir, new[] { E }, Answer(null, null, new JObject { ["name"] = Late, ["definition"] = one.DeepClone(), ["drop"] = false }));
            Check(Stands(dir, Late, one), "contract: \"drop\": false beside a definition throws nothing away (" + Words(said) + ")");
        }

        // ---------- answers that come too late ----------

        private static void NotWaiting()
        {
            string dir = Folder();
            Fight(dir, A, 100);
            Session(dir, new[] { A }, Answer("first notes", "first summary", Make(Line, Def("one"))));
            Dictionary<string, string> before = Snap(dir);
            JObject late = Answer("late notes", "late summary", Make(Line, Def("late")), Make("late one", Def("late")));
            Session(dir, new[] { A }, late);
            Check(Differs(before, Snap(dir)) == "", "contract: a second answer for a battle that had its session changes nothing (" + Differs(before, Snap(dir)) + ")");
            Session(dir, new[] { "20261225-235959" }, late);
            Session(dir, new string[0], late);
            Check(Differs(before, Snap(dir)) == "" && Waits(dir, null), "contract: an answer for a battle nobody knows, or for none, changes nothing (" + Differs(before, Snap(dir)) + ")");
            Open(dir).BattleBegins(B, 110, "load 1");
            Session(dir, new[] { B }, late);
            Check(Differs(before, Snap(dir)) == "", "contract: nor does one for a battle that isn't over (" + Differs(before, Snap(dir)) + ")");

            Open(dir).BattleOver(B);
            Open(dir).Undone(new[] { B });
            Open(dir).BattleBegins(C, 105, "load 2");
            Session(dir, new[] { B }, late);
            Check(Differs(before, Snap(dir)) == "" && Waits(dir, null), "battle-talk.earlier-save: the answer of a session for a battle that was undone meanwhile changes nothing (" + Differs(before, Snap(dir)) + ")");

            Open(dir).BattleOver(C);
            Session(dir, new[] { B, C, A }, late);
            Check(Waits(dir, null) && Summary(dir) == "late summary" && NotesStand(dir, "late notes", C), "contract: an answer for several counts for those that still wait");
            Check(!File.Exists(Path.Combine(dir, "notes", B + ".md")) && NotesStand(dir, "first notes", A), "contract: the others in the call get nothing, neither the undone one nor the one that had its session");
        }

        // ---------- an earlier save ----------

        /// <summary>Three battles, each with its session: orders made, changed and thrown away. Gives the folder as it stood before each of them, and at the end.</summary>
        private static Dictionary<string, string>[] Campaign(string dir, double a = 100, double b = 110, double c = 120)
        {
            var stood = new List<Dictionary<string, string>> { Snap(dir) };
            Fight(dir, A, a);
            Session(dir, new[] { A }, Answer("notes A", "summary A", Make(Line, Def("line 1")), Make(Feint, Def("feint 1"))));
            stood.Add(Snap(dir));
            Fight(dir, B, b);
            Session(dir, new[] { B }, Answer("notes B", "summary B", Make(Line, Def("line 2")), Make(Late, Def("late 1"))));
            stood.Add(Snap(dir));
            Fight(dir, C, c);
            Session(dir, new[] { C }, Answer("notes C", "summary C", Drop(Line), Make(Feint, Def("feint 2"))));
            stood.Add(Snap(dir));
            return stood.ToArray();
        }

        private static void EarlierSave()
        {
            const string nobody = "20261224-000000";
            foreach ((string[] undone, int left) in new[] { (new[] { C }, 2), (new[] { B, C }, 1), (new[] { C, B }, 1), (new[] { B }, 1), (new[] { A, B, C }, 0), (new[] { C, A }, 0), (new[] { nobody, C, C }, 2), (new[] { nobody }, 3), (new string[0], 3) })
                foreach (bool oneHour in new[] { false, true })
                {
                    string d = Folder();
                    Dictionary<string, string>[] stood = oneHour ? Campaign(d, 100, 100, 100) : Campaign(d);
                    var m = Open(d);
                    m.Undone(undone);
                    string differs = Differs(stood[left], Snap(d)), names = Words(undone.Select(Letter));
                    string[] kept = new[] { A, B, C }.Take(left).ToArray();
                    Check(differs == "" && Waits(d, m) && Listed(d).SequenceEqual(kept), "battle-talk.earlier-save: battles A, B, C" + (oneHour ? " in one hour" : "") + ", undone are " + names + ": the folder is as after the first " + left + " (" + (differs == "" ? "the same" : differs) + "; still listed: " + Words(Listed(d).Select(Letter)) + ")");
                    m.BattleBegins(D, 105, "load 2");
                    m.BattleOver(D);
                    Check(Waits(d, m, D) && Differs(stood[left], Snap(d)) == "", "battle-talk.earlier-save: and only the next battle waits, undone " + names + " (" + Words(m.Waiting) + ")");
                }

            // an hour undoes nothing by itself
            string dir = Folder();
            Dictionary<string, string>[] was = Campaign(dir);
            Fight(dir, E, 130);
            Open(dir).BattleBegins(D, 50, "load 2");
            Check(Differs(was[3], Snap(dir)) == "" && Waits(dir, null, E), "contract: a battle of an earlier hour undoes nothing by itself (" + Differs(was[3], Snap(dir)) + "; waiting " + Words(Open(dir).Waiting) + ")");

            // back twice, and all the way
            dir = Folder();
            was = Campaign(dir);
            Open(dir).Undone(new[] { B, C });
            Check(Holds(Open(dir).Opening(), Def("line 1")) && Holds(Open(dir).Opening(), Def("feint 1")) && !Holds(Open(dir).Opening(), Def("late 1")), "battle-talk.earlier-save: orders changed, made or thrown away since are as they were");
            Fight(dir, D, 105);
            Session(dir, new[] { D }, Answer("notes D", "summary D", Make(Line, Def("line D")), Drop(Feint)));
            Open(dir).Undone(new[] { D });
            Fight(dir, E, 104);
            Check(Differs(was[1], Snap(dir)) == "" && Waits(dir, null, E), "battle-talk.earlier-save: loaded a second time, the battle fought since the first load is undone too (" + Differs(was[1], Snap(dir)) + ")");
            Open(dir).Undone(new[] { E, A });
            Check(Differs(was[0], Snap(dir)) == "" && Open(dir).Opening() == "" && Waits(dir, null), "battle-talk.earlier-save: loaded from before the first battle, nothing is left (" + Differs(was[0], Snap(dir)) + ")");

            // without a session, and not yet over
            dir = Folder();
            Fight(dir, A, 100);
            Fight(dir, B, 110);
            Open(dir).BattleBegins(C, 120, "load 1");
            Open(dir).Undone(new[] { C });
            Open(dir).Undone(new[] { B });
            Check(Waits(dir, null, A), "battle-talk.earlier-save: a battle that is undone gets no session any more, an earlier one still does (" + Words(Open(dir).Waiting) + ")");
            var room = Open(dir);
            room.Undone(room.Waiting);
            Check(Waits(dir, room), "contract: undone just as Waiting gives them, nobody waits (" + Words(room.Waiting) + ")");

            // one session for two battles, the later of them undone
            dir = Folder();
            Fight(dir, A, 100);
            Fight(dir, B, 110);
            Session(dir, new[] { A, B }, Answer("of both", "of both", Make(Line, Def("of both"))));
            Open(dir).Undone(new[] { B });
            Check(Waits(dir, null, A), "contract: a session for two battles goes with the later one, so the earlier waits again (" + Words(Open(dir).Waiting) + ")");
            Check(Snap(dir).Count == 0, "contract: and what was written in that session is gone (" + Words(Snap(dir).Keys) + ")");
            Session(dir, new[] { A }, Answer("again", "again"));
            Check(Waits(dir, null) && NotesStand(dir, "again", A), "contract: and that new session counts (" + Words(Open(dir).Waiting) + ")");

            // told of the same battle twice: the first copy stays
            dir = Folder();
            Fight(dir, A, 100);
            Open(dir).BattleBegins(B, 110, "load 1");
            Session(dir, new[] { A }, Answer("came late", "came late", Make(Line, Def("came late"))));
            Open(dir).BattleBegins(B, 110, "load 1");
            Check(Listed(dir).SequenceEqual(new[] { A, B }) && Summary(dir) == "came late", "contract: a battle that begins twice stands in state.json once, and nothing is lost by it (" + Words(Listed(dir).Select(Letter)) + ")");
            Open(dir).Undone(new[] { B });
            Check(Snap(dir).Count == 0 && Waits(dir, null, A), "contract: it is undone to where the folder stood when it first began (" + Words(Snap(dir).Keys) + "; waiting " + Words(Open(dir).Waiting) + ")");

            // what is kept for this doesn't grow with itself
            dir = Folder();
            Campaign(dir);
            string within = Path.Combine(dir, "was") + Path.DirectorySeparatorChar;
            int nested = Directory.EnumerateDirectories(dir, "was", SearchOption.AllDirectories).Count(p => p.StartsWith(within));
            Check(Directory.Exists(Path.Combine(dir, "was", B)) && nested == 0, "contract: was\\<battle> holds the folder as it stood, without the older copies in it (" + nested + " in one another)");

            // nothing to go back to
            dir = Folder();
            Open(dir).Undone(new[] { A });
            Check(Open(dir).Opening() == "" && Waits(dir, null), "contract: an empty folder has nothing to undo");
            Campaign(dir);
            Fight(dir, D, 130);
            Directory.Delete(Path.Combine(dir, "was"), true);
            Open(dir).Undone(new[] { D });
            Fight(dir, E, 125);
            Check(Waits(dir, null, E), "contract: with the copies gone, an undone battle still gets no session (" + Words(Open(dir).Waiting) + ")");
        }

        // ---------- crashes ----------

        private static void BrokenState()
        {
            foreach ((string what, string text) in new[] { ("missing", null), ("empty", ""), ("cut off", "{\"waiting\": [\"2026"), ("a list", "[]"), ("null", "null"), ("of wrong kinds", "{\"waiting\": 5, \"battles\": \"x\"}"),
                                                           ("full of zeros", new string('\0', 200)), ("with bad rows", "{\"waiting\": [null, 5, {}], \"battles\": [null, 5, {}, {\"battle\": null}, {\"battle\": \"x\", \"hours\": \"soon\"}]}") })
                Program.Part("contract: state.json " + what, () =>
                {
                    string dir = Folder();
                    Campaign(dir);
                    Fight(dir, D, 130);
                    Dictionary<string, string> before = Snap(dir);
                    if (text == null) File.Delete(Path.Combine(dir, "state.json")); else Write(dir, text, "state.json");
                    var m = Open(dir);
                    Check((m.Waiting.Count == 0 || what == "with bad rows" && !m.Waiting.Intersect(new[] { A, B, C, D, null }).Any()) && Holds(m.Opening(), Def("feint 2")) && m.Opening().Contains("summary C") && Differs(before, Snap(dir)) == "",
                          "contract: with a state.json " + what + " the orders, notes and summary are still there and nobody waits (" + Differs(before, Snap(dir)) + "; waiting " + Words(m.Waiting) + ")");
                    Fight(dir, E, 140);
                    Check(Open(dir).Waiting.Contains(E) && Differs(before, Snap(dir)) == "", "contract: and the next battle waits as ever, state.json " + what + " (" + Words(Open(dir).Waiting) + ")");
                    Session(dir, Open(dir).Waiting.ToArray(), Answer("notes E", "summary E", Make("new one", Def("new"))));
                    Check(Waits(dir, null) && Stands(dir, Feint, Def("feint 2")) && Stands(dir, "new one", Def("new")) && Summary(dir) == "summary E", "contract: and has its session, state.json " + what);
                    Open(dir).Undone(new[] { E });
                    Check(Differs(before, Snap(dir)) == "" && !Open(dir).Waiting.Contains(E), "contract: and can be undone, state.json " + what + " (" + Differs(before, Snap(dir)) + ")");
                });
        }

        private static void BrokenOff()
        {
            // a copy half made when the room was closed: state.json doesn't know that battle yet
            string dir = Folder();
            Fight(dir, A, 100);
            Session(dir, new[] { A }, Answer("notes A", "summary A", Make(Line, Def("line 1"))));
            Dictionary<string, string> before = Snap(dir);
            Write(dir, "{\"about\": \"cut", "was", B, "orders", "from the crash.json");
            Write(dir, "half a su", "was", B, "summary.md");
            Fight(dir, B, 110);
            Session(dir, new[] { B }, Answer("notes B", "summary B", Drop(Line)));
            Open(dir).Undone(new[] { B });
            Check(Differs(before, Snap(dir)) == "", "battle-talk.earlier-save: a copy half made in a crash is made anew when the battle is told again (" + Differs(before, Snap(dir)) + ")");

            // the same, with a file that can't be read while the copy is made
            foreach (string[] file in new[] { new[] { "summary.md" }, new[] { "orders", Line + ".json" }, new[] { "orders", Feint + ".json" }, new[] { "notes", A + ".md" } })
                Program.Part("contract: " + string.Join("\\", file) + " can't be copied", () =>
                {
                    string d = Folder();
                    Fight(d, A, 100);
                    Session(d, new[] { A }, Answer("notes A", "summary A", Make(Line, Def("line 1")), Make(Feint, Def("feint 1"))));
                    Dictionary<string, string> stood = Snap(d);
                    using (new FileStream(Path.Combine(d, Path.Combine(file)), FileMode.Open, FileAccess.Read, FileShare.None))
                        try { Open(d).BattleBegins(B, 110, "load 1"); } catch (Exception) { }
                    Fight(d, B, 110);
                    Session(d, new[] { B }, Answer("notes B", "summary B", Drop(Line), Drop(Feint)));
                    Open(d).Undone(new[] { B });
                    Check(Differs(stood, Snap(d)) == "", "battle-talk.earlier-save: a copy that couldn't be made whole because of " + string.Join("\\", file) + " is made whole when the battle is told again (" + Differs(stood, Snap(d)) + ")");
                });

            // closed in the middle of an answer: the folder as it is each time an order is checked, opened by a new room
            dir = Folder();
            SecondBattle(dir);
            var photos = new List<string>();
            Session(dir, new[] { B }, Rich(), t => { string p = Folder(); CopyAll(dir, p); photos.Add(p); return null; });
            Check(photos.Count == 3 && Everything(dir) == "", "battle-after.writes: the whole answer is written down (" + Everything(dir) + ")");
            string[] wrong = photos.Select((p, i) => (i, r: AfterBreak(p))).Where(x => x.r != "").Select(x => "at order " + (x.i + 1) + ": " + x.r).ToArray();
            Check(wrong.Length == 0, "battle-after.battle-first: a session broken off while its orders are checked is held again, and nothing old is lost (" + string.Join("; ", wrong) + ")");

            // written whole under another name and then renamed: a second link to the old file still holds the old text, which writing into it would have changed
            dir = Folder();
            SecondBattle(dir);
            string[] rewritten = { "summary.md", Path.Combine("orders", Line + ".json"), "state.json" };
            string[] old = rewritten.Select(f => Read(dir, f)).ToArray();
            bool[] linked = rewritten.Select((f, i) => CreateHardLink(Path.Combine(dir, "link" + i), Path.Combine(dir, f), IntPtr.Zero)).ToArray();
            Session(dir, new[] { B }, Rich());
            if (linked.All(l => l))
            {
                string[] into = rewritten.Where((f, i) => Read(dir, "link" + i) != old[i]).ToArray();
                Check(into.Length == 0, "contract: files are written whole under another name and renamed, so that a crash leaves no half of one (written into: " + Words(into) + ")");
            }
            else Console.WriteLine("  passed over: this disk makes no second link to a file, so how files are written can't be seen");

            // a step that fails: one file can't be written
            foreach (string[] file in new[] { new[] { "summary.md" }, new[] { "orders", Line + ".json" }, new[] { "orders", Feint + ".json" }, new[] { "orders", Late + ".json" }, new[] { "notes", B + ".md" }, new[] { "state.json" } })
                Program.Part("contract: " + string.Join("\\", file) + " can't be written", () =>
                {
                    string d = Folder();
                    SecondBattle(d);
                    string path = Path.Combine(d, Path.Combine(file)), threw = "it threw nothing";
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    bool made = !File.Exists(path);
                    using (new FileStream(path, FileMode.OpenOrCreate, FileAccess.Read, FileShare.Read))
                        try { Session(d, new[] { B }, Rich()); } catch (Exception e) { threw = "it threw " + e.GetType().Name; }
                    if (made && File.Exists(path) && new FileInfo(path).Length == 0) File.Delete(path);
                    string r = AfterBreak(d);
                    Check(r == "", "contract: a session that couldn't write " + string.Join("\\", file) + " either counts with all of it or is held again (" + (r == "" ? threw : r) + ")");
                });

            // broken off while it goes back to an earlier save. The module then names again what state.json still lists
            foreach (string[] file in new[] { new[] { "summary.md" }, new[] { "orders", Late + ".json" }, new[] { "orders", Feint + ".json" }, new[] { "notes", C + ".md" }, new[] { "state.json" } })
                Program.Part("contract: " + string.Join("\\", file) + " can't be put back", () =>
                {
                    string d = Folder();
                    Dictionary<string, string>[] stood = Campaign(d);
                    using (new FileStream(Path.Combine(d, Path.Combine(file)), FileMode.Open, FileAccess.Read, FileShare.Read))
                        try { Open(d).Undone(new[] { B, C }); } catch (Exception) { }
                    Open(d).Undone(Listed(d).Intersect(new[] { B, C }).ToArray());
                    Check(Differs(stood[1], Snap(d)) == "" && Waits(d, null) && Listed(d).SequenceEqual(new[] { A }), "battle-talk.earlier-save: going back is finished at the next start when " + string.Join("\\", file) + " couldn't be changed at first (" + Differs(stood[1], Snap(d)) + ")");
                });
            foreach (string gone in new[] { "orders", "notes" })
            {
                dir = Folder();
                Dictionary<string, string>[] stood = Campaign(dir);
                Directory.Delete(Path.Combine(dir, gone), true);
                Open(dir).Undone(new[] { B, C });
                Check(Differs(stood[1], Snap(dir)) == "", "battle-talk.earlier-save: closed with " + gone + "\\ already emptied, it is put back all the same (" + Differs(stood[1], Snap(dir)) + ")");
            }
        }

        /// <summary>One battle with its session and orders, and a second that waits for its own.</summary>
        private static void SecondBattle(string dir)
        {
            Fight(dir, A, 100);
            Session(dir, new[] { A }, Answer("notes A", "old summary", Make(Line, Def("old line")), Make(Feint, Def("old feint")), Make("untouched", Def("untouched"))));
            Fight(dir, B, 110);
        }

        private static JObject Rich() => Answer("notes of the second", "new summary", Make(Line, Def("new line")), Drop(Feint), Make(Late, Def("late")), Make("one more", Def("one more")));

        /// <summary>What is missing of Rich once its session has counted, "" when nothing is.</summary>
        private static string Everything(string dir)
        {
            string opening = Open(dir).Opening();
            var missing = new List<string>();
            foreach (string mark in new[] { "new line", "late", "one more", "untouched" }) if (!Holds(opening, Def(mark))) missing.Add("no order '" + mark + "'");
            foreach (string mark in new[] { "old line", "old feint" }) if (Holds(opening, Def(mark))) missing.Add("still the order '" + mark + "'");
            if (Summary(dir) != "new summary") missing.Add("summary '" + Short(Summary(dir)) + "'");
            if (!NotesStand(dir, "notes of the second", B)) missing.Add("no notes");
            if (!NotesStand(dir, "notes A", A)) missing.Add("the first battle's notes are gone");
            return string.Join(", ", missing);
        }

        /// <summary>What is wrong with a folder whose session was broken off, "" when nothing is: either all of the answer counts, or the battle waits, nothing old is lost, and a second session puts all of it there.</summary>
        private static string AfterBreak(string dir)
        {
            IReadOnlyList<string> waiting = Open(dir).Waiting;
            string all = Everything(dir), opening = Open(dir).Opening();
            if (!waiting.Contains(B)) return all == "" ? "" : "it counts as held, but: " + all;
            var wrong = new List<string>();
            if (waiting.Count != 1) wrong.Add("waiting " + Words(waiting));
            if (!Holds(opening, Def("old line")) && !Holds(opening, Def("new line"))) wrong.Add("the order '" + Line + "' is lost");
            if (!Holds(opening, Def("untouched"))) wrong.Add("the order 'untouched' is lost");
            if (Summary(dir) != "old summary" && Summary(dir) != "new summary") wrong.Add("the summary is '" + Short(Summary(dir)) + "'");
            if (!NotesStand(dir, "notes A", A)) wrong.Add("the first battle's notes are gone");
            Session(dir, new[] { B }, Rich());
            all = Everything(dir);
            if (all != "") wrong.Add("after a second session: " + all);
            if (Open(dir).Waiting.Count != 0) wrong.Add("still waiting after a second session");
            return string.Join(", ", wrong);
        }

        // ---------- helpers ----------

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool CreateHardLink(string link, string file, IntPtr security);

        private static void Check(bool ok, string what) => Program.Check(ok, what);

        private static string Folder() => Path.Combine(_root, "f" + _folders++);

        private static string NewBattle() => "20261227-" + (100000 + _folders++);

        private static string Letter(string battle) => battle == A ? "A" : battle == B ? "B" : battle == C ? "C" : battle == D ? "D" : battle == E ? "E" : "an unknown one";

        private static BattleMemory Open(string dir) => new BattleMemory(dir);

        private static string NoFaults(string order) => null;

        /// <summary>A battle begins and is over, each told to a room started anew.</summary>
        private static void Fight(string dir, string battle, double hours)
        {
            Open(dir).BattleBegins(battle, hours, "load 1");
            Open(dir).BattleOver(battle);
        }

        private static List<string> Session(string dir, IEnumerable<string> battles, JObject answer, Func<string, string> check = null) => Open(dir).SessionDone(battles, (JObject)answer?.DeepClone(), check ?? NoFaults);

        private static JObject Answer(string notes, string summary, params JToken[] orders)
        {
            var a = new JObject();
            if (notes != null) a["notes"] = notes;
            if (summary != null) a["summary"] = summary;
            if (orders.Length > 0) a["orders"] = new JArray(orders);
            return a;
        }

        private static JObject Make(string name, JObject definition) => new JObject { ["name"] = name, ["definition"] = definition.DeepClone() };

        private static JObject Drop(string name) => new JObject { ["name"] = name, ["drop"] = true };

        /// <summary>A definition with steps, numbers, quotes and foreign letters in it; only the mark differs. What an order must look like is another unit's matter.</summary>
        private static JObject Def(string mark) => new JObject
        {
            ["about"] = mark,
            ["settings"] = new JObject { ["near"] = 40.5, ["far"] = 120, ["note"] = "a \"quoted\" word, Rhûn, a \\ and\na new line" },
            ["steps"] = new JArray(
                new JObject { ["step"] = "wait", ["do"] = "stop", ["rules"] = new JArray(new JObject { ["if"] = "enemy < near", ["go on"] = "strike" }) },
                new JObject { ["step"] = "strike", ["do"] = "charge", ["shoot"] = false, ["then"] = null, ["rules"] = new JArray() })
        };

        /// <summary>Whether exactly these battles wait, in this order: for the room itself (when given) and for one started anew.</summary>
        private static bool Waits(string dir, BattleMemory room, params string[] battles) => (room == null || room.Waiting.SequenceEqual(battles)) && Open(dir).Waiting.SequenceEqual(battles);

        /// <summary>The battles state.json lists, which is what the module asks the campaign's history about.</summary>
        private static string[] Listed(string dir) => ((Parse(Read(dir, "state.json")) as JObject)?["battles"] as JArray)?.OfType<JObject>().Select(r => (string)r["battle"]).OrderBy(b => b, StringComparer.Ordinal).ToArray() ?? new string[0];

        private static bool Stands(string dir, string name, JObject definition) => Same(Parse(Read(dir, "orders", name + ".json")), definition);

        private static bool NotesStand(string dir, string text, params string[] battles) => battles.All(b => Flat(Read(dir, "notes", b + ".md")).Contains(Flat(text)));

        private static string Summary(string dir) => Flat(Read(dir, "summary.md")).Trim();

        /// <summary>Whether this order stands whole somewhere in the text, however it is laid out.</summary>
        private static bool Holds(string text, JObject definition)
        {
            if (!text.Contains(JsonConvert.ToString((string)definition["about"])) && !text.Contains("\\u")) return false;
            int most = 4 * definition.ToString().Length + 1000;
            for (int i = text.IndexOf('{'); i >= 0; i = text.IndexOf('{', i + 1))
                try
                {
                    using (var r = new JsonTextReader(new StringReader(text.Substring(i, Math.Min(most, text.Length - i)))) { DateParseHandling = DateParseHandling.None })
                        if (Same(JToken.ReadFrom(r), definition)) return true;
                }
                catch (JsonException) { }
            return false;
        }

        private static bool Same(JToken a, JToken b) => a != null && b != null && JToken.DeepEquals(a, b);

        private static JToken Parse(string text)
        {
            try { return JsonConvert.DeserializeObject<JToken>(text, new JsonSerializerSettings { DateParseHandling = DateParseHandling.None }); }
            catch (JsonException) { return null; }
        }

        /// <summary>The orders, notes and the summary as they stand, without the copies, state.json and files left over.</summary>
        private static Dictionary<string, string> Snap(string dir)
        {
            var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string sub in new[] { "orders", "notes" })
                if (Directory.Exists(Path.Combine(dir, sub)))
                    foreach (string f in Directory.EnumerateFiles(Path.Combine(dir, sub), "*", SearchOption.AllDirectories).Where(f => f.EndsWith(".json") || f.EndsWith(".md")))
                        files[Path.GetRelativePath(dir, f)] = File.ReadAllText(f);
            if (File.Exists(Path.Combine(dir, "summary.md"))) files["summary.md"] = File.ReadAllText(Path.Combine(dir, "summary.md"));
            return files;
        }

        /// <summary>How the folder differs from what it should be, "" when it doesn't.</summary>
        private static string Differs(Dictionary<string, string> should, Dictionary<string, string> now, string without = null)
        {
            bool Counts(string k) => without == null || !k.StartsWith(without);
            return string.Join(", ", should.Keys.Where(k => Counts(k) && !now.ContainsKey(k)).Select(k => "no " + k)
                .Concat(now.Keys.Where(k => Counts(k) && !should.ContainsKey(k)).Select(k => k + " too much"))
                .Concat(should.Keys.Where(k => Counts(k) && now.ContainsKey(k) && now[k] != should[k]).Select(k => k + " changed")));
        }

        private static int Count(string dir) => Snap(dir).Keys.Count(k => k.StartsWith("orders"));

        /// <summary>What differs outside the folder: files in the box that weren't put there, and those that were and are gone or changed.</summary>
        private static string Outside(string box, string dir)
        {
            string[] put = { Path.Combine("memory", "up.json"), Path.Combine("elsewhere", "x.json") };
            var found = Directory.EnumerateFiles(box, "*", SearchOption.AllDirectories).Where(f => !f.StartsWith(dir + Path.DirectorySeparatorChar)).Select(f => Path.GetRelativePath(box, f)).ToList();
            return string.Join(", ", found.Except(put).Select(f => f + " too much").Concat(put.Where(p => Read(box, p) != "not an order").Select(p => p + " touched")));
        }

        private static string Read(string dir, params string[] parts)
        {
            string p = Path.Combine(dir, Path.Combine(parts));
            return File.Exists(p) ? File.ReadAllText(p) : "";
        }

        private static void Write(string dir, string text, params string[] parts)
        {
            string p = Path.Combine(dir, Path.Combine(parts));
            Directory.CreateDirectory(Path.GetDirectoryName(p));
            File.WriteAllText(p, text, new UTF8Encoding(false));
        }

        private static void CopyAll(string from, string to)
        {
            foreach (string f in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
            {
                string p = Path.Combine(to, Path.GetRelativePath(from, f));
                Directory.CreateDirectory(Path.GetDirectoryName(p));
                File.Copy(f, p);
            }
        }

        private static string Flat(string text) => (text ?? "").Replace("\r\n", "\n");

        private static string Short(string text) => text == null ? "null" : text.Length <= 120 ? text : text.Substring(0, 120) + "...";

        private static string Words(IEnumerable<string> names) => names == null ? "null" : names.Any() ? string.Join("; ", names.Select(n => n ?? "null")) : "none";

        private static string Num(double d) => d.ToString(CultureInfo.InvariantCulture);
    }
}
