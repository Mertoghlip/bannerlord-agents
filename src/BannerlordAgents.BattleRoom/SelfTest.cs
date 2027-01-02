using System.Text;
using BannerlordAgents.Battle;
using BannerlordAgents.Common;
using BannerlordAgents.WarRoom;
using Newtonsoft.Json.Linq;
using Stj = System.Text.Json.Nodes;

namespace BannerlordAgents.BattleRoom
{
    /// <summary>The battle room's own checks (BattleRoom selftest): the module's side is played by hand in a scratch folder, and Claude Code by a stand-in, so no real call is made.</summary>
    internal static class SelfTest
    {
        private static int _bad, _good;
        private static string _root;
        private static readonly List<string> Log = new List<string>();

        private static void Check(bool ok, string what)
        {
            if (ok) { _good++; return; }
            _bad++;
            Console.WriteLine("FAILED: " + what);
        }

        internal static int Run()
        {
            _root = Path.Combine(Path.GetTempPath(), "battle-room-selftest-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(_root);
            try
            {
                foreach (Action test in new Action[] { Replies, Directions, SettingsFile, Memories, Pages, Pictures, NarrowWays, FieldBeforehand, CrossingsLate, NobodySetDown, WholeBattle, OpeningCut, Unreadable, NoClaude, LostConversation, SessionBroken, Undone, ForTheRealm, Tools, Spots, OneAtATime, Strikers, WrittenOrders, StartedLate, CallsMost, FailsMost, Barred, SessionAttempts, OddOrders, EndsForCertain, MyLieutenant, LieutenantSays, Plans, PlanArrives, Words })
                {
                    try { test(); }
                    catch (Exception e) { Check(false, test.Method.Name + " broke off: " + e); }
                    Claude.Fake = null;
                }
            }
            finally { try { Directory.Delete(_root, true); } catch (Exception e) when (Disk.Refused(e)) { } }
            Console.WriteLine(_bad == 0 ? "all " + _good + " checks passed" : _bad + " of " + (_good + _bad) + " checks failed");
            return _bad == 0 ? 0 : 1;
        }

        /// <summary>What my lieutenant is told and how its messages read (LieutenantSelfTest.cs).</summary>
        private static void LieutenantSays() => LieutenantSelfTest.Run(NewRoot("lieutenant-says"), Check);

        /// <summary>Crossings, on made-up ground (CrossingSelfTest.cs).</summary>
        private static void NarrowWays() => CrossingSelfTest.Run(Check);

        /// <summary>A field that comes in a file of its own is measured before anybody is asked (battle-picture.crossing-room).</summary>
        private static void FieldBeforehand()
        {
            string root = NewRoot("field-beforehand"), folder = Path.Combine(root, "20260101-000003");
            var said = new List<string>();
            var room = new Room(root, new Settings(), new GameWatch { Look = () => (true, null) }, l => { lock (said) said.Add(l); }, LieutenantRole.One);
            Directory.CreateDirectory(folder);
            JObject w = Wake("20260101-000003", 1, "field");
            Disk.Replace(Path.Combine(folder, "field.json"), new JObject { ["frame"] = w["frame"], ["ground"] = w["ground"] }.ToString(Newtonsoft.Json.Formatting.None));
            bool Has() { lock (said) return said.Any(l => l.Contains("the crossings of 20260101-000003 aren't known: the walking ground isn't known")); }
            for (int i = 0; i < 400 && !Has(); i++) { room.Step(); Thread.Sleep(10); }
            for (int i = 0; i < 5; i++) { room.Step(); Thread.Sleep(10); }
            lock (said) Check(Has() && said.Count(l => l.Contains("the crossings of")) == 1 && said.Count(l => l.Contains("the map of")) == 1 && !File.Exists(Path.Combine(folder, "crossings.json")), "the crossings are looked for once, before the first wake: " + string.Join(" / ", said));
            var b = new Battle(folder);
            b.Learn(w);
            lock (typeof(Battle).GetField("_searching", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(b))
                Check(Task.Run(() => { b.Map(); b.Beside(500, 500, 1, 0); b.Standing(500, 500); }).Wait(5000), "who only wants the map doesn't wait for the search");
        }

        /// <summary>A message waits for the search for a while only; what is found later is told once, with the next message (battle-picture.crossing-late).</summary>
        private static void CrossingsLate()
        {
            const string yet = "not known yet. They are still being looked for", since = "CROSSINGS FOUND SINCE", name = "- crossing 1: near end";
            FieldCrossings found = new() { Told = { new FieldCrossing { Name = "crossing 1", Near = new[] { 500.0, 540 }, Far = new[] { 500.0, 570 }, Middle = new[] { 500.0, 555 }, Narrow = new[] { 500.0, 555 }, Length = 30, Width = 9 } } };
            foreach (bool comes in new[] { true, false })
            {
                string root = NewRoot("crossings-late-" + comes), battle = "20260102-00000" + (comes ? 1 : 2), file = Path.Combine(root, battle, "crossings.json");
                var search = new TaskCompletionSource<FieldCrossings>();
                var asked = new List<string>();
                Claude.Fake = (p, s) => { lock (asked) asked.Add(p); return Said("{\"wake\": 0}"); };
                Battle.Fake = () => search.Task;
                try
                {
                    Room room = NewRoom(root, out _, new Settings { CrossingSeconds = 1 });
                    Lay(root, battle, 1, Wake(battle, 1, "opening"));
                    Until(room, () => Answer(root, battle, 1) != null);
                    Lay(root, battle, 2, Wake(battle, 2, "field"));
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    Check(Until(room, () => Answer(root, battle, 2) != null) && sw.Elapsed.TotalSeconds > 0.8 && asked[1].Contains(yet) && !asked[1].Contains("where men can walk, crossings") && !File.Exists(file), "the plan waits a second for them and goes without: " + sw.Elapsed.TotalSeconds.ToString("0.0") + " s");
                    Lay(root, battle, 3, Wake(battle, 3, "event", 5));
                    sw.Restart();
                    Check(Until(room, () => Answer(root, battle, 3) != null) && sw.Elapsed.TotalSeconds < 3 && !asked[2].Contains(since) && !asked[2].Contains(yet), "the next one doesn't wait again, and says nothing of them");
                    search.SetResult(comes ? found : null);
                    Check(!comes || Until(room, () => File.Exists(file)), "the game gets them as soon as they are found");
                    foreach (int n in new[] { 4, 5 }) { Lay(root, battle, n, Wake(battle, n, "event", 5 + n)); Until(room, () => Answer(root, battle, n) != null); }
                    Check(asked[3].Contains("\n" + since + "\n") && asked[3].Contains(name) == comes && asked[3].Contains("so they stay not known") == !comes && !asked[4].Contains(since), "they are told once, with the next message: " + comes);
                }
                finally { Battle.Fake = null; }
            }
            // my lieutenant, and a conversation that begins anew
            var b = new Battle(Path.Combine(_root, "20260102-000003"));
            b.Take(1, Wake(b.Name, 1, "field"));
            JObject words = Wake(b.Name, 2, "words", 5);
            string Tells(bool owed, bool first, CrossingsNow now, out bool owes) { var x = new Page.Extra { First = first, Owed = owed, Crossings = now }; string p = LieutenantRole.One.Compose(b, 2, words, x); owes = x.Owes; return p; }
            bool still;
            Check(Tells(false, true, new CrossingsNow { Searching = true }, out still).Contains(yet) && still, "my lieutenant reads that they are looked for");
            Check(Tells(false, true, new CrossingsNow { Found = found }, out still).Contains(name) && !still, "or what they are");
        }

        /// <summary>Where nobody is set down the message says so, and offers neither a zone nor "place" (battle-placing.none-told).</summary>
        private static void NobodySetDown()
        {
            var b = new Battle(Path.Combine(_root, "20260101-000002"));
            JObject w = Wake(b.Name, 1, "field"), no = (JObject)w.DeepClone();
            no["sets_down"] = false;
            b.Take(1, w);
            string with = Page.Compose(b, 1, w, new Page.Extra { First = true }), without = Page.Compose(b, 1, no, new Page.Extra { First = true });
            Check(with.Contains("Your zone, corner by corner") && with.Contains("\"place\" are carried out now"), "where men are set down all is as it was");
            Check(!without.Contains("Your zone") && without.Contains("Nobody is set down in this battle") && without.Contains("\"place\" can't be used") && !without.Contains("places become marches") && without.Contains("(where they stand is not known before the fight begins)"), "where nobody is set down it is told so");
            Check(with.Contains("Not known: the field's edge, heights, woods, water, crossings, where men can walk.") || with.Contains("crossings"), "crossings that can't be measured are not known");
        }

        // ---------- the module's side, by hand ----------

        private static JObject Formation(string name, int slot, string kind, int men, double ahead, double beside, bool mine) => new JObject
        {
            ["name"] = name, ["slot"] = slot, ["kind"] = kind, ["men"] = men, ["had"] = men + 20, ["fallen"] = 15, ["fled"] = 5, ["at"] = new JArray(ahead, beside), ["map"] = new JArray(500 + ahead, 500 - beside),
            ["facing"] = new JArray(mine ? 1.0 : -1.0, 0.0), ["width"] = 60.0, ["depth"] = 10.0, ["shape"] = "line", ["speed"] = 1.2, ["heading"] = new JArray(1.0, 0.0), ["order"] = mine ? "go to [40, 0]" : null, ["morale"] = 71, ["running"] = 0,
            ["shooting"] = true, ["arrows"] = kind == "archers" ? 900 : 0, ["shields"] = 200, ["spears"] = -1, ["javelins"] = 40, ["mounted"] = 0, ["captain"] = "Zaya", ["contact"] = new JArray()
        };

        private static JObject Moment(double t, bool blind)
        {
            JObject theirs = blind ? new JObject { ["name"] = "their infantry", ["slot"] = 0, ["kind"] = "infantry", ["men"] = 1200 } : Formation("their infantry", 0, "infantry", 1200, 150, 10, false);
            return new JObject
            {
                ["t"] = t, ["to_come"] = 0, ["own"] = new JArray(Formation("infantry", 0, "infantry", 780, 0, 0, true), Formation("archers", 1, "archers", 200, -30, 20, true)), ["theirs"] = new JArray(theirs),
                ["general"] = new JObject { ["name"] = "Zaya", ["at"] = new JArray(-20.0, 5.0), ["map"] = new JArray(480.0, 495.0) }
            };
        }

        private static JObject Wake(string battle, int n, string kind, double t = 0, string[] undone = null)
        {
            var w = new JObject { ["n"] = n, ["battle"] = battle, ["kind"] = kind, ["t"] = t, ["asks"] = kind == "opening" ? "nothing" : kind == "field" ? "plan" : "orders", ["why"] = new JArray("reason " + n) };
            if (kind == "opening" || kind == "field")
                w["about"] = new JObject
                {
                    ["kind"] = "field battle", ["siege"] = false, ["side"] = "defender", ["realm"] = "Rhûn", ["date"] = "Autumn 13, 1089, 18:00", ["lords"] = new JArray(new JObject { ["name"] = "Zaya", ["men"] = 310 }),
                    ["their_lords"] = new JArray(new JObject { ["name"] = "Aragorn", ["men"] = 900 }), ["own_men"] = 966, ["their_men"] = 2357, ["campaign"] = "camp", ["hours"] = 100.0 + n, ["load"] = "L1", ["undone"] = new JArray(undone ?? Array.Empty<string>()),
                    ["their_orders"] = kind == "field" ? new JArray("Zaya: guard Umbar") : new JArray()
                };
            if (kind == "opening") return w;
            w["frame"] = new JObject { ["x"] = 500.0, ["y"] = 500.0, ["ax"] = 1.0, ["ay"] = 0.0 };
            if (kind == "field") w["ground"] = new JObject { ["scene"] = "s", ["folder"] = null, ["edge"] = new JArray(300, 300, 800, 300, 800, 700, 300, 700), ["zone"] = new JArray(320, 400, 490, 400, 490, 600, 320, 600), ["siege"] = false, ["things"] = new JArray() };
            w["moment"] = Moment(t, kind == "field");
            w["last"] = new JArray("infantry: go to [40, 0]: given " + n);
            w["changes"] = new JArray("infantry lost " + n + " men");
            return w;
        }

        private static void Lay(string root, string battle, int n, JObject wake)
        {
            string dir = Path.Combine(root, battle);
            Directory.CreateDirectory(dir);
            Disk.Replace(Path.Combine(dir, "wake-" + n.ToString("000") + ".json"), wake.ToString());
        }

        private static JObject Answer(string root, string battle, int n) => Js.ReadFile(Path.Combine(root, battle, "answer-" + n.ToString("000") + ".json"), out _);

        private static string NewRoot(string name) { string r = Path.Combine(_root, name); Directory.CreateDirectory(r); return r; }

        private static Room NewRoom(string root, out GameWatch game, Settings c = null)
        {
            game = new GameWatch { Look = () => (true, DateTime.UtcNow.AddHours(-1)) };
            var room = new Room(root, c ?? new Settings(), game, l => { lock (Log) Log.Add(l); });
            return room;
        }

        private static void End(string root, string battle) => Disk.Replace(Path.Combine(root, battle, "over.json"), "{\"t\": 100, \"result\": \"lost\", \"recording\": null}");

        /// <summary>A few more looks into the folder, for what must not happen.</summary>
        private static void Steps(Room room, int n = 25) { for (int i = 0; i < n; i++) { room.Step(); Thread.Sleep(10); } }

        private static bool Until(Room room, Func<bool> done, double seconds = 20)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (sw.Elapsed.TotalSeconds < seconds) { room.Step(); if (done()) return true; Thread.Sleep(15); }
            return false;
        }

        private static CallResult Said(string text) => new CallResult { Ok = true, Text = text, Seconds = 1, LastUuid = Guid.NewGuid().ToString(), LastContext = 5000, Cost = 0.1 };

        // ---------- the checks ----------

        private static void Replies()
        {
            Check(Js.Str(Reply.Read("{\"wake\": 2}", out _)?["wake"]) == "2", "a bare object is read");
            Check(Js.Str(Reply.Read("```json\n{\"wake\": 3}\n```", out _)?["wake"]) == "3", "an object in a fence is read");
            Check(Js.Str(Reply.Read("I think {this} is it: {\"wake\": 1} no, better {\"wake\": 4, \"orders\": [{\"do\": \"go\", \"why\": \"a } in a text\"}]} done", out _)?["wake"]) == "4", "the last object that can be read counts");
            Check(Reply.Read("no object", out string f) == null && f != null, "no object is a fault");
            Check(Reply.Read("{\"wake\": ", out f) == null && f != null, "half an object is a fault");
            Check(Reply.Read("{\"wake\": 2, \"orders\": [{\"formation\": \"infantry\", \"do\": \"charge\"}, {\"do\": go}]}", out f) == null && f != null, "a plan with a slip in it is no answer, not one of its orders");
            Check(Reply.Read("Here it is: {\"wake\": 2, \"orders\": [{\"formation\": \"infantry\", \"do\": \"charge\"}", out f) == null && f != null, "nor is a plan that breaks off");
        }

        private static void Directions()
        {
            var f = new Frame(10, 20, 0, 2);
            double[] m = f.ToMap(5, 3), b = f.FromMap(m[0], m[1]);
            Check(Math.Abs(m[0] - 13) < 1e-9 && Math.Abs(m[1] - 25) < 1e-9, "ahead north, beside to the east");
            Check(Math.Abs(b[0] - 5) < 1e-9 && Math.Abs(b[1] - 3) < 1e-9, "there and back");
        }

        private static void SettingsFile()
        {
            string root = NewRoot("settings");
            Settings c = Settings.Load(root);
            Check(File.Exists(Path.Combine(root, Settings.FileName)), "the settings are written the first time");
            Check(c.Model == "claude-opus-5-5" && c.Effort == "high" && c.ThinkingCap == 3000 && c.PlanThinkingCap == 8000 && c.StallSeconds == 45, "the defaults");
            File.WriteAllText(Path.Combine(root, Settings.FileName), "model = other\nthinking_cap = 5x\nstall_seconds = 30\n");
            c = Settings.Load(root);
            Check(c.Model == "other" && c.ThinkingCap == 3000 && c.StallSeconds == 30, "settings are read, and what isn't understood leaves its default");
        }

        private static void Memories()
        {
            string dir = Path.Combine(NewRoot("memory"), "c");
            var m = new BattleMemory(dir);
            Check(m.Opening() == "" && m.Waiting.Count == 0, "an empty memory");
            m.BattleBegins("a", 10, "L1");
            m.BattleOver("a");
            m.BattleOver("a");
            Check(m.Waiting.Count == 1, "a battle waits once");
            List<string> lines = m.SessionDone(new[] { "a" }, JObject.Parse("{\"notes\": \"n1\", \"summary\": \"s1\", \"orders\": [{\"name\": \"Hold it\", \"definition\": {\"x\": 1}}, {\"name\": \"../bad\", \"definition\": {\"x\": 1}}, 5]}"), t => null);
            Check(lines.Count == 3 && lines[0].EndsWith("kept") && lines[1].Contains("refused") && lines[2].Contains("refused"), "one line for each order: " + string.Join(" | ", lines));
            Check(m.Waiting.Count == 0 && m.Opening().Contains("s1") && m.Opening().Contains("Hold it") && !m.Opening().Contains("n1"), "the opening has orders and summary, never the notes");
            m.BattleOver("a");
            Check(m.Waiting.Count == 0, "after its session it never waits again");
            m.BattleBegins("b", 20, "L1");
            m.BattleOver("b");
            m.SessionDone(new[] { "b" }, JObject.Parse("{\"notes\": \"n2\", \"summary\": \"s2\", \"orders\": [{\"name\": \"hold IT \", \"definition\": {\"x\": 2}}]}"), t => null);
            Check(Directory.GetFiles(Path.Combine(dir, "orders")).Length == 1 && m.Opening().Contains("\"x\": 2"), "the same name in other capitals replaces the order");
            m.BattleBegins("c", 30, "L1");
            m.BattleOver("c");
            m.Undone(new[] { "nobody", "c", "b" });
            Check(m.Opening().Contains("s1") && m.Opening().Contains("\"x\": 1") && m.Waiting.Count == 0 && !File.Exists(Path.Combine(dir, "notes", "b.md")) && File.Exists(Path.Combine(dir, "notes", "a.md")), "undone battles take the folder back to before the earliest");
            File.WriteAllText(Path.Combine(dir, "state.json"), "{broken");
            Check(m.Waiting.Count == 0 && m.Opening().Contains("s1"), "a broken state leaves the rest");
            Directory.CreateDirectory(Path.Combine(dir, "was", "d", "orders"));
            File.WriteAllText(Path.Combine(dir, "was", "d", "orders", "from a crash.json"), "{}");
            m.BattleBegins("d", 40, null);
            Check(!File.Exists(Path.Combine(dir, "was", "d", "orders", "from a crash.json")) && File.Exists(Path.Combine(dir, "was", "d", "summary.md")), "a copy broken off in a crash is made anew");
            m.BattleOver("d");
            Check(m.Waiting.Count == 1 && m.SessionDone(new[] { "d" }, null, null).Count == 0 && m.Waiting.Count == 1, "no answer: it keeps waiting");
            m.SessionDone(new[] { "d" }, new JObject(), null);
            Check(m.Waiting.Count == 0 && m.Opening().Contains("s1"), "an empty answer ends the waiting and leaves the summary");
            m.BattleOver("20260201-101500");
            m.BattleOver("20260201-091500");
            Check(m.Waiting.SequenceEqual(new[] { "20260201-091500", "20260201-101500" }), "the oldest battle comes first, whichever end is told first");
        }

        private static void Pages()
        {
            var b = new Battle(Path.Combine(_root, "20260101-000000"));
            JObject o = Wake(b.Name, 1, "opening"), f = Wake(b.Name, 2, "field"), e = Wake(b.Name, 3, "event", 80);
            b.Take(1, o);
            string p = Page.Compose(b, 1, o, new Page.Extra { First = true, Memory = "MEMORY", Plan = "PLAN" });
            Check(p.StartsWith("MEMORY") && p.Contains("PLAN") && p.Contains("Rhûn") && p.Contains("Aragorn 900") && p.Contains("without orders"), "the opening's words");
            b.Take(2, f);
            p = Page.Compose(b, 2, f, new Page.Extra());
            Check(p.Contains("Zaya: guard Umbar") && p.Contains("Your zone") && p.Contains("not known before the fight begins") && !p.Contains("Aragorn"), "the field's words");
            Check(p.Contains("not known: men with spears"), "a number that couldn't be had is named as not known");
            b.Take(3, e);
            p = Page.Compose(b, 3, e, new Page.Extra { Missed = b.Between(1, 3) });
            Check(p.Contains("80 s into the battle") && p.Contains("infantry: go to [40, 0]: given 3") && p.Contains("FROM WAKE 2") && p.Contains("their infantry") && p.Contains("[150, 10]") && p.Contains("150 m"), "an event's words: " + p);
        }

        private static void Pictures()
        {
            var b = new Battle(Path.Combine(_root, "20260101-000001"));
            JObject f = Wake(b.Name, 2, "field"), e = Wake(b.Name, 3, "event", 80);
            b.Take(2, f);
            b.Take(3, e);
            Picture p = BattlePictures.Field(b.Whole(f), (JObject)f["moment"], null, 1008);
            Check(p.Side == 1008 && p.Png.Length > 5000 && p.NotKnown.SequenceEqual(new[] { "heights", "woods", "water", "crossings", "where men can walk", "where their formations stand" }), "what isn't known without a map: " + string.Join(", ", p.NotKnown));
            Check(!p.Marks.Any(m => m.Kind == "theirs") && p.Marks.Count(m => m.Kind == "own") == 2 && p.Marks.Count(m => m.Kind == "zone") == 1 && p.Marks.Count(m => m.Kind == "edge") == 1, "the marks before the fight");
            p = BattlePictures.Field(b.Whole(e), (JObject)e["moment"], null, 680);
            PictureMark mark = p.Marks.First(m => m.Kind == "own" && m.Name == "archers");
            double[] at = p.ToPicture(-30, 20), z = p.ToPicture(0, 0);
            Check(p.Side == 672 && Math.Abs(mark.X - at[0]) < 1 && Math.Abs(mark.Y - at[1]) < 1 && mark.Text == "archers 200" && at[1] > z[1] && at[0] > z[0], "a formation's mark stands at its place, ahead is up, right is right");
            Check(p.Marks.Any(m => m.Kind == "theirs" && m.Text == "their infantry 1200"), "theirs are drawn in the fight");
            // a siege's things, as the module names them
            var siege = (JObject)b.Whole(e).DeepClone();
            siege["ground"]["siege"] = true;
            siege["ground"]["things"] = JArray.Parse("[{\"name\": \"outer gate\", \"kind\": \"gate\", \"side\": \"gate\", \"state\": \"shut\", \"x\": 700, \"y\": 500, \"facing\": [-1, 0], \"width\": 5, \"hp\": 0.8}, {\"name\": \"left wall\", \"kind\": \"wall\", \"side\": \"left\", \"state\": \"breached\", \"x\": 700, \"y\": 540}, "
                + "{\"name\": \"ladder 1\", \"kind\": \"ladder\", \"state\": \"standing\", \"x\": 695, \"y\": 520}, {\"name\": \"their catapult 1\", \"kind\": \"engine\", \"state\": null, \"x\": 710, \"y\": 480}, {\"name\": \"catapult 1\", \"kind\": \"engine\", \"state\": \"aim at their infantry\", \"x\": 520, \"y\": 480, \"shots\": 12}, "
                + "{\"name\": \"stones 1\", \"kind\": \"stones\", \"x\": 705, \"y\": 505}, {\"name\": \"yard\", \"kind\": \"place\", \"x\": 740, \"y\": 500}, {\"name\": \"stair 1\", \"kind\": \"place\", \"x\": 720, \"y\": 530, \"width\": 3.2, \"deep\": 6, \"plug_men\": 24, \"says\": \"between the yard and the left wall\"}]");
            b.Ground["siege"] = true;
            b.Ground["things"] = siege["ground"]["things"].DeepClone();
            string words = Page.Compose(b, 3, e, new Page.Extra { First = true });
            Check(words.Contains("outer gate | gate | gate | shut") && words.Contains("stair 1 | place") && words.Contains("| 24 |") && words.Contains("between the yard and the left wall") && words.Contains("catapult 1") && words.Contains("aim at their infantry | [20, 20] | - | - | 12"), "a siege's things and places in words: " + words);
            f["ground"]["things"] = siege["ground"]["things"].DeepClone();
            Check(!Page.Compose(b, 3, e, new Page.Extra()).Contains("stair 1"), "places that don't change are told once");
            var late = (JObject)siege["ground"].DeepClone();
            ((JArray)late["things"]).Add(JObject.Parse("{\"name\": \"wall stretch 2 in the middle\", \"kind\": \"place\", \"side\": \"middle\", \"x\": 725, \"y\": 520, \"width\": 16, \"deep\": 2.8, \"line\": 11, \"room\": 22, \"says\": \"8 m above the ground outside\"}"));
            e["ground"] = late;
            b.Ground["things"] = late["things"].DeepClone();
            words = Page.Compose(b, 3, e, new Page.Extra());
            Check(words.Contains("NAMED PLACES FOUND SINCE") && words.Contains("wall stretch 2 in the middle") && words.Contains("| 22 |") && !words.Contains("stair 1"), "a place found while the fight goes on is told once, with its room: " + words);
            e.Remove("ground");
            b.Ground["siege"] = false;
            b.Ground["things"] = new JArray();
            Picture castle = BattlePictures.Field(siege, (JObject)e["moment"], null, 672);
            string marks = string.Join(" | ", castle.Marks.Select(m => m.Kind + ":" + m.Text));
            foreach (string want in new[] { "gate:outer gate, shut 80%", "breach:left wall, breached", "ladder:ladder 1, standing", "engine:their catapult 1", "engine:catapult 1", "place:stones 1", "place:yard" }) Check(marks.Contains(want), "in a siege \"" + want + "\" is drawn: " + marks);
            Check(!castle.Marks.Any(m => m.Kind == "wall"), "a breached wall is no wall as well");
            // nothing of a formation is drawn beyond its front, whichever way it moves
            foreach (double[] go in new[] { new[] { 1.0, 0 }, new[] { 0.7, 0.7 }, new[] { 0.0, 1 }, new[] { -1.0, 0 } })
            {
                var lone = new JObject { ["t"] = 5, ["own"] = new JArray(Formation("infantry", 0, "infantry", 780, 0, 0, true)), ["theirs"] = new JArray() };
                lone["own"][0]["heading"] = new JArray(go[0], go[1]);
                lone["own"][0]["speed"] = 3;
                Picture f1 = BattlePictures.Field(b.Whole(e), lone, null, 1008);
                using var ms = new MemoryStream(f1.Png);
                using var bmp = new System.Drawing.Bitmap(ms);
                double[] front = f1.ToPicture(0, 0);
                int blue = 0, inside = 0;
                for (int dx = -40; dx <= 40; dx++)
                {
                    for (int dy = 3; dy <= 14; dy++) if (Blue(bmp.GetPixel((int)front[0] + dx, (int)front[1] - dy))) blue++;
                    if (Blue(bmp.GetPixel((int)front[0] + dx, (int)front[1] + 1))) inside++;
                }
                Check(blue == 0 && inside > 40, "nothing beyond the front, moving to [" + go[0] + ", " + go[1] + "]: " + blue + " points beyond, " + inside + " on it");
            }
            foreach (PictureMark r in p.Marks.Where(m => m.Kind == "ruler"))
            {
                double v = double.Parse(r.Text, System.Globalization.CultureInfo.InvariantCulture);
                Check(Math.Abs(p.ToPicture(v, 0)[1] - r.Y) < 2 || Math.Abs(p.ToPicture(0, v)[0] - r.X) < 2, "the ruler's " + r.Text + " stands at its metre");
            }
            var map = new FieldMap { X0 = 300, Y0 = 300, Step = 2, Nx = 251, Ny = 201, Walk = Enumerable.Repeat((byte)1, 251 * 201).ToArray(), TreesListed = true, Trees = new List<double[]>() };
            for (int i = 0; i < 400; i++) map.Trees.Add(new[] { 600 + i % 20 * 5.0, 350 + i / 20 * 5.0 });   // 400 trees on 100 by 100 m
            for (int y = 100; y < 120; y++) for (int x = 180; x < 200; x++) map.Walk[y * 251 + x] = 0;
            p = BattlePictures.Field(b.Whole(e), (JObject)e["moment"], map, 672);
            double[] wood = p.ToPicture(150, 100), stone = p.ToPicture(180, -18);
            Check(p.Marks.Any(m => m.Kind == "wood" && Math.Abs(m.X - wood[0]) < 40 && Math.Abs(m.Y - wood[1]) < 40), "the wood is where its trees are");
            Check(p.Marks.Any(m => m.Kind == "blocked" && Math.Abs(m.X - stone[0]) < 20 && Math.Abs(m.Y - stone[1]) < 20), "ground nobody can cross is marked");
            Check(p.NotKnown.SequenceEqual(new[] { "heights", "water", "crossings" }), "what a map without heights leaves open");
            p = BattlePictures.Formation(b.Whole(e), (JObject)e["moment"], "infantry", new List<double[]> { new[] { 500.0, 500, 0, 0 }, new[] { 498.0, 503, 1.5, 1 } }, map, 672);
            Check(p != null && p.Marks.Any(m => m.Kind == "words" && m.Text.Contains("60 m wide")) && !p.NotKnown.Contains("its single men"), "a formation from close by");
            p = BattlePictures.Formation(b.Whole(e), (JObject)e["moment"], "their infantry", new List<double[]> { new[] { 650.0, 490, 0, 0 } }, null, 672);
            Check(p.NotKnown.Contains("its single men"), "the single men of the other side aren't shown");
            Check(BattlePictures.Formation(b.Whole(e), (JObject)e["moment"], "nobody", null, null, 672) == null, "an unknown name has no picture");
            p = BattlePictures.Field(new JObject(), Moment(5, false), null, 672);
            Check(p.NotKnown.Contains("the field's edge") && p.Marks.Any(m => m.Kind == "own"), "a picture without a ground");
        }

        private static bool Blue(System.Drawing.Color c) => c.B > 90 && c.B > c.R + 50 && c.B > c.G + 30;

        private static void WholeBattle()
        {
            string root = NewRoot("whole"), battle = "20260102-000000";
            Room room = NewRoom(root, out _);
            var asked = new List<(string prompt, string session)>();
            Claude.Fake = (p, s) => { lock (asked) asked.Add((p, s)); return Said(p.Contains("session after it") ? "{\"notes\": \"N\", \"summary\": \"SUM\"}" : "Here: {\"wake\": 0, \"orders\": [{\"formation\": \"infantry\", \"do\": \"stop\"}]}"); };
            Room.SessionDelay = 0;
            Lay(root, battle, 1, Wake(battle, 1, "opening"));
            Check(Until(room, () => Answer(root, battle, 1) != null), "the opening is answered");
            Lay(root, battle, 2, Wake(battle, 2, "field"));
            Check(Until(room, () => Answer(root, battle, 2) != null), "the plan is answered");
            JObject a = Answer(root, battle, 2);
            Check(Js.Yes(a["ok"]) && Js.Str(a["n"]) == "2" && a["answer"]["orders"] is JArray && Js.Num(a["seconds"]) >= 0, "the answer's shape: " + a);
            Lay(root, battle, 3, Wake(battle, 3, "fight", 0));
            Check(Until(room, () => Answer(root, battle, 3) != null), "a wake in the fight is answered");
            Check(asked.Count == 3 && asked.Select(x => x.session).Distinct().Count() == 1, "one conversation for the battle");
            Check(File.Exists(Path.Combine(root, battle, "talk", "002-picture.png")) && File.Exists(Path.Combine(root, "calls.jsonl")), "what was said is kept");
            Check(new BattleMemory(Path.Combine(root, "memory", "camp")).Waiting.Count == 0, "no session waits during the battle");
            Disk.Replace(Path.Combine(root, battle, "over.json"), new JObject { ["t"] = 300, ["result"] = "the enemy won", ["recording"] = null, ["moment"] = Moment(300, false), ["last"] = new JArray("infantry: stop: given") }.ToString());
            var memory = new BattleMemory(Path.Combine(root, "memory", "camp"));
            Check(Until(room, () => memory.Opening().Contains("SUM")), "the session is held after the battle");
            Check(asked.Count == 4 && asked[3].session == asked[0].session && asked[3].prompt.Contains("the enemy won"), "in the battle's own conversation");
            Check(memory.Waiting.Count == 0 && File.ReadAllText(Path.Combine(root, "memory", "camp", "notes", battle + ".md")) == "N", "the notes are written");
            Until(room, () => !room.Busy);
            string next = "20260102-010000";
            Lay(root, next, 1, Wake(next, 1, "opening"));
            Check(Until(room, () => Answer(root, next, 1) != null) && asked[4].session != asked[0].session && asked[4].prompt.Contains("SUM"), "the next battle has its own conversation, begun with the summary");
        }

        private static void OpeningCut()
        {
            string root = NewRoot("cut"), battle = "20260103-000000";
            Room room = NewRoom(root, out _);
            Room.OpeningGrace = 0.3;
            var hold = new ManualResetEventSlim(false);
            string first = null, second = null, plan = null;
            Claude.Fake = (p, s) =>
            {
                if (p.Contains(": a battle opens")) { first = s; hold.Wait(10000); return Said("{\"wake\": 1, \"note\": \"late\"}"); }
                second = s; plan = p;
                return Said("{\"wake\": 2}");
            };
            Lay(root, battle, 1, Wake(battle, 1, "opening"));
            Until(room, () => first != null);
            Lay(root, battle, 2, Wake(battle, 2, "field"));
            var sw = System.Diagnostics.Stopwatch.StartNew();
            Check(Until(room, () => Answer(root, battle, 2) != null) && sw.Elapsed.TotalSeconds < 8, "the plan doesn't wait for a slow opening");
            Check(!Js.Yes(Answer(root, battle, 1)?["ok"]) && Js.Str(Answer(root, battle, 1)["why"]) == "overtaken", "the opening is answered as overtaken");
            Check(second != first && plan.Contains("Aragorn 900") && plan.Contains("Rhûn"), "the plan is asked in a new conversation that is told everything");
            hold.Set();
            Thread.Sleep(100);
            Check(!Js.Yes(Answer(root, battle, 1)["ok"]), "the late opening changes nothing");
            Room.OpeningGrace = 3;
        }

        private static void Unreadable()
        {
            string root = NewRoot("unreadable"), battle = "20260104-000000";
            Room room = NewRoom(root, out _);
            int calls = 0;
            Claude.Fake = (p, s) => { calls++; return Said(calls == 1 ? "I would attack." : calls == 2 ? "{\"wake\": 1, \"orders\": []}" : "never"); };
            Lay(root, battle, 1, Wake(battle, 1, "field"));
            Check(Until(room, () => Answer(root, battle, 1) != null) && Js.Yes(Answer(root, battle, 1)["ok"]) && calls == 2, "an answer that can't be read is asked for once more");
            Lay(root, battle, 2, Wake(battle, 2, "event", 50));
            Check(Until(room, () => Answer(root, battle, 2) != null) && !Js.Yes(Answer(root, battle, 2)["ok"]) && calls == 4, "twice unreadable is no answer");
            // a broken wake file
            File.WriteAllText(Path.Combine(root, battle, "wake-003.json"), "{\"n\": 3, ");
            Check(Until(room, () => Answer(root, battle, 3) != null) && !Js.Yes(Answer(root, battle, 3)["ok"]), "a wake that can't be read is answered");
        }

        private static void NoClaude()
        {
            string root = NewRoot("none"), battle = "20260105-000000";
            var game = new GameWatch { Look = () => (true, DateTime.UtcNow.AddHours(-1)) };
            string exe = Path.Combine(root, "claude.exe");
            File.WriteAllText(exe, "no program");
            var room = new Room(root, new Settings { ClaudePath = exe }, game, l => { lock (Log) Log.Add(l); });
            Lay(root, battle, 1, Wake(battle, 1, "field"));
            var sw = System.Diagnostics.Stopwatch.StartNew();
            Check(Until(room, () => Answer(root, battle, 1) != null) && !Js.Yes(Answer(root, battle, 1)["ok"]) && sw.Elapsed.TotalSeconds < 10, "without Claude Code the wake is refused at once: " + Answer(root, battle, 1)?["why"]);
        }

        private static void LostConversation()
        {
            string root = NewRoot("lost"), battle = "20260106-000000";
            Room room = NewRoom(root, out _);
            var prompts = new List<(string p, string s)>();
            bool fail = false;
            Claude.Fake = (p, s) => { prompts.Add((p, s)); if (fail) { fail = false; return new CallResult { Error = "no answer: No conversation found", Died = true }; } return Said("{\"wake\": 1}"); };
            Lay(root, battle, 1, Wake(battle, 1, "field"));
            Until(room, () => Answer(root, battle, 1) != null);
            fail = true;
            Lay(root, battle, 2, Wake(battle, 2, "event", 40));
            Check(Until(room, () => Answer(root, battle, 2) != null) && Js.Yes(Answer(root, battle, 2)["ok"]), "a conversation that is gone is begun anew");
            Check(prompts.Count == 3 && prompts[2].s != prompts[1].s && prompts[2].p.Contains("Aragorn 900"), "and told everything");
            // one that has grown past its limit is not carried on either
            string grown = "20260106-010000";
            prompts.Clear();
            Claude.Fake = (p, s) => { prompts.Add((p, s)); CallResult r = Said("{\"wake\": 1, \"note\": \"NOTE " + prompts.Count + "\"}"); r.LastContext = 151000; return r; };
            for (int n = 1; n <= 2; n++) { Lay(root, grown, n, Wake(grown, n, n == 1 ? "field" : "event", n * 40)); Until(room, () => Answer(root, grown, n) != null); }
            Check(prompts.Count == 2 && prompts[1].s != prompts[0].s && prompts[1].p.Contains("Aragorn 900") && prompts[1].p.Contains("wake 1: NOTE 1") && !prompts[1].p.Contains("FROM WAKE 1"), "a conversation that has grown too long gives way to a new one, told everything and its own notes");
            battle = "20260106-020000";
            // a call that stalls: the wake is refused, the next one tells what was missed
            Claude.Fake = (p, s) => new CallResult { Error = "stalled: nothing came for 45 s", Stalled = true, Seconds = 45 };
            Lay(root, battle, 3, Wake(battle, 3, "event", 80));
            Check(Until(room, () => Answer(root, battle, 3) != null) && Js.Str(Answer(root, battle, 3)["why"]) == "nothing came for 45 s", "a stalled call: " + Answer(root, battle, 3)?["why"]);
            string last = null;
            Claude.Fake = (p, s) => { last = p; return Said("{\"wake\": 4}"); };
            Lay(root, battle, 4, Wake(battle, 4, "event", 120));
            Check(Until(room, () => Answer(root, battle, 4) != null) && last.Contains("FROM WAKE 3"), "the next wake tells what the lost one held");
        }

        private static void SessionBroken()
        {
            string root = NewRoot("broken"), battle = "20260107-000000", next = "20260107-010000";
            Room room = NewRoom(root, out _);
            var hold = new ManualResetEventSlim(false);
            bool sitting = false;
            Claude.Fake = (p, s) => { if (!p.StartsWith("WAKE") && !p.Contains("\nWAKE ")) { sitting = true; hold.Wait(10000); return Said("{\"summary\": \"LATE\"}"); } return Said("{\"wake\": 1}"); };
            Lay(root, battle, 1, Wake(battle, 1, "field"));
            Until(room, () => Answer(root, battle, 1) != null);
            Disk.Replace(Path.Combine(root, battle, "over.json"), "{\"t\": 100, \"result\": \"lost\", \"recording\": null}");
            Check(Until(room, () => sitting), "the session begins");
            Lay(root, next, 1, Wake(next, 1, "opening"));
            Check(Until(room, () => Answer(root, next, 1) != null, 6), "a battle that opens doesn't wait for the session");
            hold.Set();
            Thread.Sleep(150);
            var m = new BattleMemory(Path.Combine(root, "memory", "camp"));
            Check(m.Waiting.Count == 1 && m.Waiting[0] == battle && !m.Opening().Contains("LATE"), "the session broken off is held later");
        }

        private static void Undone()
        {
            string root = NewRoot("undone"), one = "20260108-000000", two = "20260108-010000";
            Room room = NewRoom(root, out _);
            Claude.Fake = (p, s) => Said(p.StartsWith("WAKE") || p.Contains("\nWAKE ") ? "{\"wake\": 1}" : "{\"notes\": \"n\", \"summary\": \"OF ONE\"}");
            Lay(root, one, 1, Wake(one, 1, "field"));
            Until(room, () => Answer(root, one, 1) != null);
            Disk.Replace(Path.Combine(root, one, "over.json"), "{\"t\": 100, \"result\": \"lost\", \"recording\": null}");
            var m = new BattleMemory(Path.Combine(root, "memory", "camp"));
            Until(room, () => m.Opening().Contains("OF ONE"));
            string told = null;
            Claude.Fake = (p, s) => { told ??= p; return Said("{\"wake\": 1}"); };
            Lay(root, two, 1, Wake(two, 1, "opening", 0, new[] { one }));
            Check(Until(room, () => Answer(root, two, 1) != null) && !told.Contains("OF ONE") && m.Opening() == "", "a battle undone by an earlier save leaves nothing behind");
        }

        /// <summary>The commander's words to its realm's agent (contract battle-report, section 6): asked for in the look back, and laid into each battle's own folder.</summary>
        private static void ForTheRealm()
        {
            const string A = "20260114-000000", B = "20260114-010000", C = "20260114-020000";
            // what is asked, and what an answer gives
            Check(Reports.Ask(new string[0]) == "" && Reports.Ask(null) == "" && Reports.Ask(new[] { A }) == "\"reports\" is read by your realm's agent. It leads the war on the campaign map and has not seen this field. Tell it for each battle by itself, in \"why\", why it went as it did, and in \"next\", "
                + "what it would take next time. At most 600 characters each. Battles: " + A + "." && Reports.Ask(new[] { A, B }).EndsWith("Battles: " + A + ", " + B + "."), "what the look back asks for");
            string Got(string answer, params string[] of) => string.Join(" | ", Reports.Read(answer == null ? null : Js.Parse(answer), of).Select(w => w.Battle.Substring(9, 2) + " " + (w.Why ?? "-") + " " + (w.Next ?? "-")));
            Check(Got("{\"reports\": [{\"battle\": \"" + A + "\", \"why\": \" a\\nb \", \"next\": \"c\"}]}", A) == "00 a b c", "a report is read");
            Check(Got("{\"reports\": {\"why\": \"a\"}}", A) == "00 a -" && Got("{\"reports\": [{\"next\": \"c\"}]}", A) == "00 - c", "one object is a list of one, and the only battle needn't be named");
            Check(Got("{\"reports\": [{\"why\": \"a\"}, {\"battle\": \"" + C + "\", \"why\": \"x\"}, {\"battle\": \"" + B + "\", \"why\": \"b\"}, {\"battle\": \"" + B + "\", \"next\": \"last\"}, 7]}", A, B) == "01 - last", "of several battles one without a name, or with another's, is passed over, and the last of two counts");
            Check(Got("{\"reports\": [{\"battle\": \"" + A + "\", \"why\": \"a\"}, {\"battle\": \"" + A + "\", \"why\": \" \", \"next\": 5}]}", A) == "00 a -", "one without words is passed over");
            Check(Got("{}", A) == "" && Got(null, A) == "" && Got("{\"reports\": \"text\"}", A) == "" && Got("{\"reports\": {\"why\": \"a\"}}") == "", "nothing is read out of nothing, nor where nothing was asked");
            string cut = Reports.Read(new JObject { ["reports"] = new JObject { ["why"] = string.Join(" ", Enumerable.Repeat("word", 300)) } }, new[] { A })[0].Why;
            Check(cut.EndsWith("word (cut here)") && cut.Length <= 611, "too long an answer is cut at the end of a word: " + cut.Length);

            // a whole look back, for two battles of a realm that has an agent and one of a realm that has none
            foreach (bool agent in new[] { true, false })
            {
                string root = NewRoot(agent ? "realm" : "no-realm"), told = null;
                Room room = NewRoom(root, out _);
                Room.SessionDelay = 0;
                JObject Fought(string battle) { JObject w = Wake(battle, 1, "field"); if (agent && battle != B) w["about"]["realm_agent"] = true; return w; }
                int sat = 0;
                var hold = new ManualResetEventSlim(false);
                Claude.Fake = (p, s) =>
                {
                    if (p.StartsWith("WAKE") || p.Contains("\nWAKE ")) return Said("{\"wake\": 1}");
                    if (++sat < 3) { if (sat == 2) hold.Wait(10000); return new CallResult { Error = "made up", Seconds = 1 }; }
                    told = p;
                    return Said("{\"reports\": [{\"battle\": \"" + A + "\", \"why\": \"because\"}, {\"battle\": \"" + B + "\", \"why\": \"not asked\"}, {\"battle\": \"" + C + "\", \"why\": \"w\", \"next\": \"n\"}], \"notes\": \"n\", \"summary\": \"SUM\"}");
                };
                var m = new BattleMemory(Path.Combine(root, "memory", "camp"));
                foreach (string battle in new[] { A, B, C })
                {
                    Lay(root, battle, 1, Fought(battle));
                    Until(room, () => Answer(root, battle, 1) != null);
                    End(root, battle);
                    // the look back after the first one fails, and that after the second is broken off by the third: so the last one is for all three
                    Until(room, () => battle == C ? m.Waiting.Count == 0 : battle == A ? sat == 1 && !room.Busy : sat == 2);
                }
                hold.Set();
                string Words(string battle) => Js.ReadText(Path.Combine(root, battle, "report.json"));
                Check(told != null && m.Opening().Contains("SUM"), "the look back is held for what waits: " + string.Join(", ", m.Waiting));
                if (!agent) { Check(!told.Contains("report") && Words(A) == null && Words(B) == null && Words(C) == null && told.Contains("\n{\"notes\": \"what you write down about "), "without an agent of that realm nothing is asked for and nothing laid down"); continue; }
                Check(told.Contains("(nobody reads words outside it):\n{\"reports\": [{\"battle\": \"" + A + "\", \"why\": \"...\", \"next\": \"...\"}, {\"battle\": \"" + C + "\", \"why\": \"...\", \"next\": \"...\"}], \"notes\": \"what you write down about ")
                    && told.Contains("under 6,000 characters.\n" + Reports.Ask(new[] { A, C }) + "\nThe written orders in your folder"), "each battle of a realm that has one is asked for by itself, before all else: " + told.Substring(Math.Max(0, told.Length - 1500)));
                JObject a = Js.Parse(Words(A) ?? ""), c = Js.Parse(Words(C) ?? "");
                Check(Words(B) == null && Js.Str(a?["battle"]) == A && Js.Str(a["why"]) == "because" && a["next"] == null && Js.Str(c?["next"]) == "n" && Words(C).Contains("\"at\":\"20"), "and has its words in its own folder: " + Words(A) + Words(C));
            }
            // with no realm that asks, the message is word for word what it was
            string both = NewRoot("said");
            Battle One(bool agent) { JObject w = Wake(A, 1, "field"); if (agent) w["about"]["realm_agent"] = true; var b = new Battle(Path.Combine(both, A)); b.Take(1, w); return b; }
            Battle with = One(true), without = One(false);
            string more = After.Compose(new List<Battle> { with }, with, null, true), asEver = After.Compose(new List<Battle> { without }, without, null, true);
            Check(more != asEver && more.Replace(Reports.Example(new[] { A }), "").Replace(Reports.Ask(new[] { A }) + "\n", "") == asEver, "only what is asked for is added to the message");
        }

        private static void Tools()
        {
            string root = NewRoot("tools"), battle = "20260109-000000";
            var b = new Battle(Path.Combine(root, battle));
            Directory.CreateDirectory(b.Folder);
            b.Take(2, Wake(battle, 2, "field"));
            var t = new BattleTools(b, new Settings { LooksMost = 10 }, () => null, () => null, null, default);
            BattleTools.WaitSeconds = 0.3;
            (string text, List<byte[]> png) = t.Ask(BattleTools.ShowField, null);
            Check(png.Count == 0 && text.Contains("not answered") && Directory.GetFiles(b.Folder, "look-*.json").Length == 0, "a module that doesn't answer is said in words");
            Disk.Replace(Path.Combine(b.Folder, "look-a1.out.json"), "{\"id\": \"a1\", \"why\": \"LATE\"}");
            Check(t.Ask(BattleTools.ShowField, null).text.Contains("not answered") && File.Exists(Path.Combine(b.Folder, "look-a2.json.late")), "an answer that comes late is not taken for the next question's");
            File.Delete(Path.Combine(b.Folder, "look-a1.out.json"));
            Check(t.Ask(BattleTools.ShowField, null).text.Contains("not answered") && File.Exists(Path.Combine(b.Folder, "look-a3.json.late")), "and no number is used twice");
            BattleTools.WaitSeconds = 4;
            bool stop = false;
            var module = new Thread(() =>
            {
                while (!Volatile.Read(ref stop))
                {
                    foreach (string q in Directory.GetFiles(b.Folder, "look-*.json").Where(f => !f.EndsWith(".out.json") && !File.Exists(f.Replace(".json", ".out.json"))))
                    {
                        JObject o = Js.ReadFile(q, out _);
                        var a = new JObject { ["id"] = o["id"], ["moment"] = Moment(90, false) };
                        if (Js.Str(o["what"]) == "formation") a["men"] = new JArray(new JArray(500.0, 500.0, 0.0, 0), new JArray(499.0, 504.0, 0.1, 1));
                        Disk.Replace(q.Replace(".json", ".out.json"), a.ToString());
                    }
                    Thread.Sleep(10);
                }
            }) { IsBackground = true };
            module.Start();
            (text, png) = t.Ask(BattleTools.ShowField, null);
            Check(png.Count == 1 && text.Contains("their infantry") && text.Contains("90 s"), "the whole field as it is now");
            (text, png) = t.Ask(BattleTools.ShowFormation, "Infantry ");
            Check(png.Count == 1 && text.Contains("Its order: go to [40, 0]") && !text.Contains("archers |"), "one formation as it is now: " + text);
            (text, png) = t.Ask(BattleTools.ShowFormation, "nobody");
            Check(png.Count == 0 && text.Contains("There are: infantry, archers, their infantry"), "an unknown formation is said in words");
            var r = (Stj.JsonObject)t.Handle((Stj.JsonObject)Stj.JsonNode.Parse("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/call\",\"params\":{\"name\":\"show_formation\",\"arguments\":{\"name\":\"archers\"}}}"));
            Check((string)r["result"]["content"][0]["type"] == "image" && (string)r["result"]["content"][1]["type"] == "text", "the tool's answer has the picture and the words");
            Volatile.Write(ref stop, true);
            module.Join();
        }

        // ---------- the question for spots ----------

        /// <summary>Ground of squares, each given by its corner, its size and its height.</summary>
        private static FieldMap Squares(params (double x, double y, double w, double h, double z)[] squares)
        {
            var v = new List<float>();
            var faces = new List<int[]>();
            foreach ((double x, double y, double w, double h, double z) in squares)
                for (double a = 0; a < w; a += 5)
                    for (double b = 0; b < h; b += 5)
                    {
                        int n = v.Count / 3;
                        foreach ((double p, double q) in new[] { (a, b), (Math.Min(w, a + 5), b), (Math.Min(w, a + 5), Math.Min(h, b + 5)), (a, Math.Min(h, b + 5)) }) { v.Add((float)(x + p)); v.Add((float)(y + q)); v.Add((float)z); }
                        faces.Add(new[] { n, n + 1, n + 2, n + 3 });
                    }
            bool[] good = MapReach.Of(v.ToArray(), faces, faces.Select(_ => 0).ToList(), null, out double shut);
            return new FieldMap { Faces = new MapFaces(v.ToArray(), faces.Where((_, i) => good[i]).ToList()), Shut = shut };
        }

        private static void Spots()
        {
            // the ground: a piece apart is closed, a second large one is not
            FieldMap map = Squares((300, 300, 400, 400, 0), (800, 300, 20, 20, 5), (100, 100, 150, 150, 0));
            Check(map.Shut == 400 && map.StandAt(810, 310).Count == 0 && map.StandAt(150, 150).Count == 1 && map.StandAt(500, 500).SequenceEqual(new[] { 0.0 }), "ground that no way leads to is closed, a large second piece isn't: " + map.Shut);
            Candidate c = SpotFinder.At(map, 500, 500, null, new[] { 1.0, 0 }, 120, 45, 1.52, 1.56);
            Check(c.Room == 120 && c.Stands.Count == 6 && c.Stands.All(p => p[0] <= 500 && p[0] > 490 && Math.Abs(p[1] - 500) < 23), "a block of 120 has room on open ground");
            FieldMap ledge = Squares((300, 300, 8, 6, 0));
            c = SpotFinder.At(ledge, 304, 303, null, new[] { 0.0, 1 }, 120, 45, 1.52, 1.56);
            Check(c.Room is > 5 and < 20, "on a ledge of 8 by 6 m only some of them: " + c.Room);
            foreach (int men in new[] { 30, 120, 144, 150, 600 })
            {
                c = SpotFinder.At(map, 500, 500, null, new[] { 1.0, 0 }, men, 33, 1.52, 1.56);
                double left = c.Stands.Max(p => p[1]) - 500, right = 500 - c.Stands.Min(p => p[1]), deep = 500 - c.Stands.Min(p => p[0]);
                Check(left > 12 && right > 12 && c.Stands.Count(p => p[0] > 499.9) >= 2 && deep >= (men / 22 - 1) * 1.56 - 0.1, men + " men are looked from both sides, front and rear: " + left + ", " + right + ", " + deep);
            }
            c = SpotFinder.At(map, 500, 500, null, new[] { 1.0, 0 }, 120, 45, 1.52, 1.56, (x, y) => y <= 500);
            Check(c.Room is > 50 and < 75 && SpotFinder.At(map, 500, 501, null, new[] { 1.0, 0 }, 120, 45, 1.52, 1.56, (x, y) => y <= 500) == null, "beyond the field's edge nobody has room: " + c.Room);
            // on open ground what lies in reach comes first, and nothing beyond the edge
            List<Candidate> l = SpotFinder.Find(map, new[] { 500.0, 500 }, 100, new List<List<double[]>> { new List<double[]> { new[] { 640.0, 500, 0 } } }, new List<List<double[]>>(), 60, 30, 1.52, 1.56, 8, out int looked, new SpotLimits { Range = 90, Field = (x, y) => y < 520 });
            Check(l.Count == 8 && l.Take(3).All(x => x.At[0] > 550) && l.All(x => x.At[1] < 520), "in reach before out of reach: " + string.Join(" ", l.Select(x => Js.N(x.At[0]) + "," + Js.N(x.At[1]))));
            // a wall walk of 4 m that runs aslant to the target: the men line up along it
            FieldMap wall = Squares((300, 300, 100, 4, 0));
            List<List<double[]>> aslant = new List<List<double[]>> { new List<double[]> { new[] { 390.0, 420, 0 } } };
            Candidate straight = SpotFinder.Find(wall, new[] { 350.0, 302 }, 10, aslant, new List<List<double[]>>(), 40, 30, 1.52, 1.56, 1, out _, new SpotLimits { Range = 200 })[0], along = SpotFinder.Find(wall, new[] { 350.0, 302 }, 10, aslant, new List<List<double[]>>(), 40, 30, 1.52, 1.56, 1, out _, new SpotLimits { Range = 200, Walls = true })[0];
            Check(along.Room > straight.Room && along.Face[1] > straight.Face[1], "on a wall the block turns to find room: " + straight.Room + " men, turned " + along.Room);
            // exposed but in reach comes before hidden but out of reach
            l = SpotFinder.Find(map, new[] { 500.0, 500 }, 150, new List<List<double[]>> { new List<double[]> { new[] { 660.0, 500, 0 } } }, new List<List<double[]>> { new List<double[]> { new[] { 660.0, 510, 0 } } }, 60, 30, 1.52, 1.56, 8, out looked, new SpotLimits { Range = 90, Reach = new List<double> { 90 } });
            Check(l.All(x => x.InReach), "in reach comes first, however exposed: " + string.Join(" ", l.Select(x => Js.N(x.At[0]))));
            // a walk of 3 m, 8 m up, with a stair down to the yard inside the block: only those up there have room
            var v = new List<float>();
            var faces = new List<int[]>();
            void Flat(double x0, double y0, double w, double h, double z) { int n = v.Count / 3; foreach ((double p, double q) in new[] { (0.0, 0.0), (w, 0.0), (w, h), (0.0, h) }) { v.Add((float)(x0 + p)); v.Add((float)(y0 + q)); v.Add((float)z); } faces.Add(new[] { n, n + 1, n + 2, n + 3 }); }
            Flat(300, 300, 40, 3, 8);
            for (int i = 0; i < 16; i++) Flat(317, 299 - i, 6, 1, 7.5 - 0.5 * i);
            Flat(280, 250, 80, 34, 0);
            var stair = new FieldMap { Faces = new MapFaces(v.ToArray(), faces) };
            Candidate open = SpotFinder.At(stair, 320, 302.5, 8, new[] { 0.0, 1 }, 400, 30, 1.52, 1.56), up = SpotFinder.At(stair, 320, 302.5, 8, new[] { 0.0, 1 }, 400, 30, 1.52, 1.56, null, true);
            Check(open.Room > 2 * up.Room && open.Stands.Any(p => p[2] < 1) && up.Room is >= 38 and < 60 && up.Stands.All(p => p[2] >= 6), "on a wall nobody in the yard counts: " + open.Room + ", " + up.Room);
            Check(SpotFinder.At(map, 900, 900, null, new[] { 1.0, 0 }, 10, 5, 1.52, 1.56) == null, "and none where nobody can stand");

            string root = NewRoot("spots"), battle = "20260110-000000";
            var b = new Battle(Path.Combine(root, battle));
            Directory.CreateDirectory(b.Folder);
            b.Take(2, Wake(battle, 2, "field"));
            string notNow = null;
            var t = new BattleTools(b, new Settings { SpotsMost = 4 }, () => map, () => notNow, null, default);
            var asked = new List<JObject>();
            bool stop = false, blind = false;
            var module = new Thread(() =>
            {
                int name = 0;
                while (!Volatile.Read(ref stop))
                {
                    foreach (string q in Directory.GetFiles(b.Folder, "look-*.json").Where(f => !f.EndsWith(".out.json") && !File.Exists(f.Replace(".json", ".out.json"))))
                    {
                        JObject o = Js.ReadFile(q, out _);
                        lock (asked) asked.Add(o);
                        var a = new JObject { ["id"] = o["id"], ["moment"] = Moment(90, false), ["for"] = o["for"] == null || o["for"].Type == JTokenType.Null ? null : new JObject { ["men"] = 120, ["file"] = 1.52, ["rank"] = 1.56, ["range"] = 131, ["pace"] = 2.4, ["eye"] = 1.7, ["width"] = 45 }, ["reach"] = new JObject { ["archers"] = 131 } };
                        var rows = new JArray();
                        foreach (JObject s in Js.Rows(o["try"]))
                        {
                            JObject Seen(double free) => new JObject { ["lines"] = 48, ["free"] = blind ? 0 : free, ["near"] = 72, ["far"] = 118, ["above"] = 9.1, ["in_range"] = blind ? 0 : free };
                            double x = Js.Num((s["at"] as JArray)?[0]), free = Math.Round(Math.Max(1, Math.Min(48, double.IsNaN(x) ? 20 : x % 48)));
                            var row = new JObject { ["at"] = s["at"], ["see"] = new JArray(Js.Rows(o["see"]).Select(_ => Seen(free))), ["hidden"] = new JArray(Js.Rows(o["hidden"]).Select(_ => Seen(6))) };
                            if (Js.Str(s["of"]) != null) { row["name"] = s["of"]; row["at"] = new JArray(500, 500, 0); }
                            else if (Js.Yes(o["keep"])) { row["name"] = "spot " + ++name; row["way"] = 140; row["front"] = new JArray(new JArray(2.5, -0.2, 0, 1), new JArray(5, -4, 0, 1), new JArray(7.5, -5, 1.2, 1), new JArray(10, -5, 0, 0)); }
                            rows.Add(row);
                        }
                        a["spots"] = rows;
                        Disk.Replace(q.Replace(".json", ".out.json"), a.ToString());
                    }
                    Thread.Sleep(5);
                }
            }) { IsBackground = true };
            module.Start();
            JObject Q(string s) => Js.Parse(s);
            string text = t.Spots(false, Q("{\"around\": \"archers\", \"see\": \"their infantry\", \"hidden_from\": [[60, 0]], \"for\": \"archers\"}"));
            Check(text.Contains("spot 1") && text.Contains("of 48 sight lines are free") && text.Contains("Room for all 120 men") && text.Contains("about 58 s in line") && text.Contains("water up to 1.2 m deep") && text.Contains("not counted") && text.Contains("Bows of archers reach 131 m"), "the best spots with their numbers: " + text);
            Check(b.Spots.Count == 5 && asked.Count == 3 && Js.Rows(asked[1]["try"]).Count() == 24 && Js.Rows(asked[2]["try"]).Count() == 5 && Js.Yes(asked[2]["keep"]) && !Js.Yes(asked[1]["keep"]), "24 are looked at, 5 told by name: " + asked.Count);
            text = t.Spots(true, Q("{\"at\": \"spot 2\", \"see\": [\"their infantry\"], \"men\": 30}"));
            Check(text.StartsWith("spot 2, looked at") && text.Contains("Room for all 30 men") && text.Contains("the nearest of your formations") && Js.Str(asked[^1]["from"]) is "infantry" or "archers", "a spot can be named in the next question: " + text);
            // a question of my own keys: the same search without Claude, of several the newest, and a point I look at
            Claude.Fake = (p, _) => { Check(false, "Claude was asked"); return Said("{}"); };
            var finds = new Finds(_ => { }) { Map = _ => map };
            JObject Found(string id) { finds.Look(b, new Settings(), default); for (int i = 0; i < 400 && finds.Busy; i++) Thread.Sleep(10); return Js.ReadFile(Path.Combine(b.Folder, "find-" + id + ".out.json"), out _); }
            string find = "\"find\": {\"around\": \"archers\", \"see\": \"their infantry\", \"for\": \"archers\"}, \"moment\": " + Moment(95, false).ToString(Newtonsoft.Json.Formatting.None) + "}";
            Disk.Replace(Path.Combine(b.Folder, "find-k1.json"), "{\"id\": \"k1\", " + find);
            File.SetLastWriteTimeUtc(Path.Combine(b.Folder, "find-k1.json"), DateTime.UtcNow.AddSeconds(-2));
            Disk.Replace(Path.Combine(b.Folder, "find-k2.json"), "{\"id\": \"k2\", " + find);
            JObject told = Found("k2");
            Check(Js.Str(told?["text"])?.Contains("sight lines are free") == true && !File.Exists(Path.Combine(b.Folder, "find-k1.out.json")) && Js.Str(asked[^1]["find"]) == "k2" && Js.Num(asked[^1]["men"]) == 120 && Js.Rows(asked[^1]["try"]).All(r => Js.Num(r["room"]) > 0) && !Js.Yes(asked[^1]["one"]), "my own question is answered, the newest one: " + told);
            Disk.Replace(Path.Combine(b.Folder, "find-k3.json"), "{\"id\": \"k3\", \"check\": {\"at\": \"the point\", \"see\": \"their infantry\", \"for\": \"archers\"}, \"point\": [500, 500, 0]}");
            told = Found("k3");
            Check(Js.Str(told?["text"])?.StartsWith("the point, looked at") == true && Js.Yes(asked[^1]["one"]), "and the point I look at is measured: " + told);
            Claude.Fake = null;
            text = t.Spots(true, Q("{\"at\": \"archers\", \"see\": [\"their infantry\"]}"));
            Check(text.StartsWith("archers as it stands now") && text.Contains("20 of 48"), "a formation as it stands: " + text);
            blind = true;
            text = t.Spots(false, Q("{\"around\": [0, 0], \"see\": [\"their infantry\"], \"men\": 30}"));
            Check(text.StartsWith("None of the 24 places"), "nothing to be seen is said: " + text);
            Check(t.Spots(false, Q("{\"around\": [0, 0], \"see\": [\"their infantry\"], \"men\": 30}")).Contains("no further question"), "questions for one answer have their limit");
            Check(new Battle(b.Folder).Spots.Count == b.Spots.Count, "the spots' names outlive a new start");
            Check(t.Ask(BattleTools.ShowField, null).png.Count == 1, "questions for spots don't use up the looks");
            t = new BattleTools(b, new Settings { SpotsMost = 1 }, () => map, () => notNow, null, default);
            foreach ((string q, string says) in new[] { ("{}", "\"around\" is needed"), ("{\"around\": [0, 0]}", "\"see\" is needed"), ("{\"around\": [0, 0], \"see\": [[9, 9]]}", "who shall stand there"), ("{\"around\": \"nowhere\", \"see\": [[9, 9]], \"men\": 5}", "nothing called \"nowhere\"") })
                Check(t.Spots(false, Q(q)) is string no && no.Contains("That can't be asked") && no.Contains(says), "refused with the reason: " + t.Spots(false, Q(q)));
            t = new BattleTools(b, new Settings(), () => map, () => notNow, null, default);
            notNow = BattleTools.BeforeTheFight;
            blind = false;
            Check(t.Spots(false, Q("{\"around\": [0, 0], \"see\": [[60, 0]], \"men\": 30}")).Contains("spot "), "before the fight a place can be asked about");
            text = t.Spots(true, Q("{\"at\": \"crossing 1\", \"see\": [\"their infantry\"], \"men\": 30}"));
            Check(text.Contains("the crossings of this field aren't known"), "a crossing where none are known: " + text);
            b.Knows(new FieldCrossings { Told = { new FieldCrossing { Name = "crossing 1", Near = new[] { 520.0, 500 }, Far = new[] { 560.0, 500 }, Middle = new[] { 540.0, 500 }, Narrow = new[] { 540.0, 500 }, Length = 40, Width = 9 } } });
            text = t.Spots(true, Q("{\"at\": \"Crossing 1, near end\", \"see\": [\"crossing 1, far end\"], \"men\": 30}"));
            Check(text.StartsWith("Crossing 1, near end, looked at") && Js.Num((Js.Rows(asked[^1]["try"]).First()["at"] as JArray)?[0]) == 520, "an end of a crossing can be asked about: " + text);
            text = t.Spots(true, Q("{\"at\": \"crossing 7\", \"see\": [\"their infantry\"], \"men\": 30}"));
            Check(text.Contains("there is nothing called \"crossing 7\""), "one that isn't there: " + text);
            notNow = "The battle is over.";
            Check(t.Spots(false, Q("{\"around\": [0, 0], \"see\": [[60, 0]], \"men\": 30}")) == notNow, "and nothing after it");
            var r = (Stj.JsonObject)t.Handle((Stj.JsonObject)Stj.JsonNode.Parse("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/list\"}"));
            Check(((Stj.JsonArray)r["result"]["tools"]).Count == 5, "the three tools are offered with the others");
            Volatile.Write(ref stop, true);
            module.Join();
            double wait = BattleTools.SpotSeconds;
            BattleTools.SpotSeconds = 0.1;
            notNow = null;
            t = new BattleTools(b, new Settings { SpotsMost = 1 }, () => map, () => notNow, null, default);
            text = t.Spots(false, Q("{\"around\": [0, 0], \"see\": [[60, 0]], \"men\": 30}"));
            Check(text.Contains("has not answered") && !text.Contains("can't be asked") && t.Spots(false, Q("{\"around\": [0, 0], \"see\": [[60, 0]], \"men\": 30}")).Contains("has not answered"), "a game that stands still is told as such, and doesn't count: " + text);
            BattleTools.SpotSeconds = wait;
        }

        // ---------- nothing may run away ----------

        private static void CallsMost()
        {
            Check(new Settings().CallsMost == 100 && new Settings().FailsMost == 4 && new Settings().LooksMost == 3 && new Settings().TokensMost == 150000 && new Settings().Text().Contains("calls_most = 100") && new Settings().Text().Contains("fails_most = 4"), "the limits' defaults, and that they are written down");
            string root = NewRoot("calls"), battle = "20260114-000000";
            var c = new Settings { CallsMost = 3 };
            Room room = NewRoom(root, out _, c);
            int calls = 0;
            Claude.Fake = (p, s) => { Interlocked.Increment(ref calls); return Said(p.Contains("session after it") ? "{\"summary\": \"S\"}" : "{\"wake\": 1}"); };
            for (int n = 1; n <= 4; n++)
            {
                Lay(root, battle, n, Wake(battle, n, n == 1 ? "field" : "event", n * 30));
                Until(room, () => Answer(root, battle, n) != null);
            }
            Check(calls == 3 && Js.Yes(Answer(root, battle, 3)["ok"]) && !Js.Yes(Answer(root, battle, 4)["ok"]) && Js.Str(Answer(root, battle, 4)["why"]) == "the limit of calls for one battle is reached", "after the most calls the next wake is refused without one: " + Answer(root, battle, 4)?["why"]);
            room = NewRoom(root, out _, c);
            Lay(root, battle, 5, Wake(battle, 5, "event", 200));
            Check(Until(room, () => Answer(root, battle, 5) != null) && calls == 3 && !Js.Yes(Answer(root, battle, 5)["ok"]), "a new start of the program doesn't begin to count again");
            End(root, battle);
            Check(Until(room, () => new BattleMemory(Path.Combine(root, "memory", "camp")).Opening().Contains("S")) && calls == 4, "the session is counted apart");
            var b = new Battle(Path.Combine(root, battle));
            var t = new BattleTools(b, new Settings { LooksMost = 2 }, () => null, () => null, null, default);
            double wait = BattleTools.WaitSeconds;
            BattleTools.WaitSeconds = 0.05;
            t.Ask(BattleTools.ShowField, null);
            t.Ask(BattleTools.ShowField, null);
            Check(t.Ask(BattleTools.ShowField, null).text.Contains("no further look"), "looks for one answer have their limit");
            BattleTools.WaitSeconds = wait;
        }

        private static void FailsMost()
        {
            string root = NewRoot("fails"), battle = "20260115-000000";
            Room room = NewRoom(root, out _);
            int calls = 0;
            Claude.Fake = (p, s) => { Interlocked.Increment(ref calls); return new CallResult { Error = "stalled: nothing came for 45 s", Stalled = true, Seconds = 45 }; };
            for (int n = 1; n <= 6; n++)
            {
                Lay(root, battle, n, Wake(battle, n, n == 1 ? "field" : "event", n * 30));
                Until(room, () => Answer(root, battle, n) != null);
            }
            Check(calls == 4 && Js.Str(Answer(root, battle, 6)["why"]).Contains("the limit of failed calls in a row is reached") && !Js.Yes(Answer(root, battle, 6)["ok"]), "after four failures in a row no further call: " + calls + ", " + Answer(root, battle, 6)?["why"]);
            // an answer in between begins the count anew, and a wake never costs more than two calls
            string other = "20260115-010000";
            calls = 0;
            Claude.Fake = (p, s) => { int k = Interlocked.Increment(ref calls); return k % 3 == 0 ? Said("{\"wake\": 1}") : Said("no object at all"); };
            for (int n = 1; n <= 6; n++)
            {
                int before = calls;
                Lay(root, other, n, Wake(other, n, n == 1 ? "field" : "event", n * 30));
                Until(room, () => Answer(root, other, n) != null);
                Check(calls - before is 1 or 2, "a wake costs one call or two: " + (calls - before));
            }
            Check(Js.ReadFile(Path.Combine(root, other, "talk.json"), out _)["Stopped"].Type == JTokenType.Null, "failures that don't follow one another stop nothing");
        }

        private static void Barred()
        {
            CallResult Said2(string error) => new CallResult { Error = "Claude Code reported an error: " + error, Reported = true, Raw = "{\"type\":\"assistant\"}", Seconds = 2 };
            foreach (string words in new[] { "You've hit your session limit · resets 10:50pm (Europe/Berlin)", "You've hit your weekly limit · resets Mon 9am", "Claude AI usage limit reached|1766700000", "5-hour limit reached ∙ resets 3am", "Credit balance is too low" })
                Check(Room.Barred(Said2(words))?.StartsWith("the usage limit of the Claude subscription is reached") == true && Room.Barred(Said2(words)).Contains(words.Substring(0, 12)), "known as a usage limit: " + words);
            foreach (string words in new[] { "Invalid API key · Please run /login", "OAuth token has expired. Please obtain a new token or refresh your existing token.", "Not logged in · Please run /login", "Failed to authenticate. API Error: 401" })
                Check(Room.Barred(Said2(words))?.StartsWith("Claude Code is signed out") == true, "known as a lost sign-in: " + words);
            Check(Room.Barred(new CallResult { Error = "stalled: nothing came for 45 s" }) == null && Room.Barred(Said("{\"wake\": 2, \"note\": \"we hit our session limit\"}")) == null, "neither a stalled call nor an answer is taken for one");
            Check(Room.Barred(Said("You've hit your session limit · resets 3am")) != null, "also when Claude Code gives it out as an answer");
            // as Claude Code reports it (taken from the records of the war rooms' calls)
            string Usage(string status, string type, double five, double week, bool over) => "{\"type\":\"system\"}\n{\"type\":\"rate_limit_event\",\"rate_limit_info\":{\"status\":\"" + status + "\",\"resetsAt\":1793563200,\"rateLimitType\":\"" + type + "\",\"isUsingOverage\":" + (over ? "true" : "false")
                + ",\"unifiedWindows\":{\"five_hour\":{\"utilization\":" + five.ToString(System.Globalization.CultureInfo.InvariantCulture) + ",\"resetsAt\":1793013600},\"seven_day\":{\"utilization\":" + week.ToString(System.Globalization.CultureInfo.InvariantCulture) + ",\"resetsAt\":1793563200}}},\"uuid\":\"x\"}\n{\"type\":\"assistant\"}\n";
            Check(Room.Near(Usage("allowed", "seven_day", 0.1, 0.41, false), 90) == null && Room.Near(Usage("allowed_warning", "seven_day", 0.04, 0.3, false), 90) == null && Room.Near(null, 90) == null && Room.Near("{\"type\":\"rate_limit_event\"}", 90) == null, "a plan with room left is no reason to stop, also when Claude Code warns early in the week");
            Check(Room.Near(Usage("allowed_warning", "five_hour", 0.94, 0.28, false), 90)?.Contains("94 percent (its five hours)") == true && Room.Near(Usage("allowed", "five_hour", 0.1, 0.9, false), 90)?.Contains("its week") == true, "a plan nearly used up is: " + Room.Near(Usage("allowed_warning", "five_hour", 0.94, 0.28, false), 90));
            Check(Room.Near(Usage("allowed", "five_hour", 0.2, 0.2, true), 100)?.Contains("extra usage") == true && Room.Near(Usage("rejected", "five_hour", 1, 0.29, false), 100)?.Contains("limit") == true, "extra usage and a refusal always are");

            string root = NewRoot("barred"), battle = "20260116-000000";
            Room room = NewRoom(root, out _);
            int calls = 0;
            Claude.Fake = (p, s) => Interlocked.Increment(ref calls) == 1 ? Said("{\"wake\": 1}") : Said2("You've hit your session limit · resets 10:50pm (Europe/Berlin)");
            for (int n = 1; n <= 4; n++)
            {
                Lay(root, battle, n, Wake(battle, n, n == 1 ? "field" : "event", n * 30));
                Until(room, () => Answer(root, battle, n) != null);
            }
            Check(calls == 2 && Js.Str(Answer(root, battle, 2)["why"]).Contains("10:50pm") && Js.Str(Answer(root, battle, 4)["why"]).Contains("usage limit"), "a usage limit: one call meets it, none follows: " + calls + ", " + Answer(root, battle, 4)?["why"]);
            End(root, battle);
            Steps(room);
            var m = new BattleMemory(Path.Combine(root, "memory", "camp"));
            Check(calls == 2 && m.Waiting.Count == 1 && !room.Busy && !room.Waits, "no session in this run, but the battle waits for one");
            Claude.Fake = (p, s) => { Interlocked.Increment(ref calls); return Said("{\"summary\": \"LATER\"}"); };
            room = NewRoom(root, out _);
            Check(Until(room, () => m.Opening().Contains("LATER")) && calls == 3 && m.Waiting.Count == 0, "at the next start it is held");

            // nearly used up: the answer that came is used, and no further call is made, nor a session held
            string near = "20260116-010000";
            calls = 0;
            Claude.Fake = (p, s) => { Interlocked.Increment(ref calls); CallResult r = Said("{\"wake\": 1}"); r.Raw = Usage("allowed_warning", "five_hour", 0.95, 0.3, false); return r; };
            for (int n = 1; n <= 2; n++)
            {
                Lay(root, near, n, Wake(near, n, n == 1 ? "field" : "event", n * 30));
                Until(room, () => Answer(root, near, n) != null);
            }
            Check(calls == 1 && Js.Yes(Answer(root, near, 1)["ok"]) && !Js.Yes(Answer(root, near, 2)["ok"]) && Js.Yes(Answer(root, near, 2)["last"]) && Js.Str(Answer(root, near, 2)["why"]).Contains("95 percent"), "nearly used up: the answer counts, no call follows, and the module is told that none will: " + Answer(root, near, 2));
            End(root, near);
            Steps(room);
            Check(calls == 1 && m.Waiting.Count == 1, "and its session waits");
        }

        private static void SessionAttempts()
        {
            string root = NewRoot("attempts"), battle = "20260117-000000";
            Room room = NewRoom(root, out _);
            int sessions = 0;
            Claude.Fake = (p, s) => { if (!p.Contains("Asked: what you want to know")) return Said("{\"wake\": 1}"); Interlocked.Increment(ref sessions); return new CallResult { Error = "the call took over 300 s and was stopped", Seconds = 300 }; };
            Lay(root, battle, 1, Wake(battle, 1, "field"));
            Until(room, () => Answer(root, battle, 1) != null);
            End(root, battle);
            Until(room, () => sessions == 1);
            Steps(room);
            var m = new BattleMemory(Path.Combine(root, "memory", "camp"));
            Check(sessions == 1 && m.Waiting.Count == 1, "a session that fails is tried once in a run");
            room = NewRoom(root, out _);
            Until(room, () => sessions == 2);
            Check(Until(room, () => m.Waiting.Count == 0) && sessions == 2, "and once more at a later start; then the battle stays without one");
            room = NewRoom(root, out _);
            Steps(room);
            Check(sessions == 2, "and never again");

            // broken off again and again by the next battle: four are begun for one battle, no more
            root = NewRoot("broken4");
            room = NewRoom(root, out _);
            var on = new ManualResetEventSlim(false);
            sessions = 0;
            string first = "20260119-000000";
            Claude.Fake = (p, s) => { if (!p.Contains("Asked: what you want to know")) return Said("{\"wake\": 1}"); if (p.Contains(first) || !p.Contains("SESSION FOR")) Interlocked.Increment(ref sessions); on.Wait(15000); return Said("{}"); };
            for (int i = 0; i < 6; i++)
            {
                string one = "20260119-0" + i + "0000";
                Lay(root, one, 1, Wake(one, 1, "field"));
                Until(room, () => Answer(root, one, 1) != null);
                End(root, one);
                int had = sessions;
                Until(room, () => sessions > had || i > 3, 5);
            }
            Check(sessions == 4 && Talk.Load(Path.Combine(root, first)).SessionBegun == 4, "a session broken off is begun four times at most: " + sessions);
            on.Set();
            Steps(room);
        }

        /// <summary>The clock was set back between two battles, a battle was left while it was loading, and the program's sign of life goes with it.</summary>
        private static void OddOrders()
        {
            string root = NewRoot("clock"), one = "20260120-120000", two = "20260120-030000";
            Room room = NewRoom(root, out _);
            string told = null;
            Claude.Fake = (p, s) => { told = p; return Said(p.Contains("Asked: what you want to know") ? "{\"summary\": \"S\"}" : "{\"wake\": 1}"); };
            Lay(root, one, 1, Wake(one, 1, "field"));
            Until(room, () => Answer(root, one, 1) != null);
            End(root, one);
            Steps(room);
            Thread.Sleep(20);
            Lay(root, two, 1, Wake(two, 1, "field"));
            Check(Until(room, () => Answer(root, two, 1) != null, 6) && Js.Yes(Answer(root, two, 1)["ok"]), "a battle with an earlier name than the last one's is seen all the same");
            End(root, two);
            Steps(room);
            string left = "20260120-130000";
            Lay(root, left, 1, Wake(left, 1, "opening"));
            Until(room, () => Answer(root, left, 1) != null);
            told = null;
            Disk.Replace(Path.Combine(root, left, "over.json"), "{\"t\": 0, \"result\": \"it was left while it was loading\", \"recording\": null}");
            Steps(room);
            Check(!new BattleMemory(Path.Combine(root, "memory", "camp")).Waiting.Contains(left) && (told == null || !told.Contains(left)), "a battle left while it was loading gets no session");
            room.Beat();
            bool there = File.Exists(Path.Combine(root, "room.json"));
            room.Gone();
            room.Beat();
            Check(there && !File.Exists(Path.Combine(root, "room.json")), "the sign of life goes with the program");
            // a conversation that begins anew in the middle of a battle is told the orders it wrote in it
            string page = Page.Compose(new Battle(Path.Combine(root, two)), 3, Wake(two, 3, "field"), new Page.Extra { First = true, Written = { "my wall: {\"name\": \"my wall\"}" } });
            Check(page.Contains("WRITTEN ORDERS YOU MADE IN THIS BATTLE") && page.Contains("my wall") && page.Contains("If the fight has begun when your answer arrives, places become marches."), "the orders it wrote in this battle are told anew");
        }

        private static void EndsForCertain()
        {
            string root = NewRoot("ends"), battle = "20260118-000000";
            Room room = NewRoom(root, out _);
            Claude.Fake = (p, s) => Said("{\"wake\": 1}");
            Lay(root, battle, 1, Wake(battle, 1, "field"));
            Until(room, () => Answer(root, battle, 1) != null);
            Room.EndAfterMinutes = 0;
            Check(room.Step(), "a battle that is on keeps the program, however quiet it is");
            Room.EndHours = 0;
            Check(!room.Step(), "but not beyond the hours without a new file");
            Room.EndHours = 3;
            Room.EndAfterMinutes = 20;
        }

        private static void OneAtATime()
        {
            string root = NewRoot("one"), battle = "20260110-000000";
            Room room = NewRoom(root, out GameWatch game);
            using (FileStream a = Program.Hold(root)) { Check(a != null, "the first battle room holds the lock"); Check(Program.Hold(root) == null, "a second one gets none"); }
            using (FileStream a = Program.Hold(root)) Check(a != null, "the lock is free again");
            room.Beat();
            JObject alive = Js.ReadFile(Path.Combine(root, "room.json"), out _);
            Check(alive != null && Js.Str(alive["version"]) == Program.Version && !Js.Yes(alive["busy"]) && DateTimeOffset.TryParse(Js.Str(alive["at"]), out _), "room.json says that it is alive");
            // three wakes at once: the newest is answered, the others are overtaken
            Claude.Fake = (p, s) => Said("{\"wake\": 3}");
            Lay(root, battle, 1, Wake(battle, 1, "field"));
            Lay(root, battle, 2, Wake(battle, 2, "fight"));
            Lay(root, battle, 3, Wake(battle, 3, "event", 30));
            Check(Until(room, () => Answer(root, battle, 3) != null) && Js.Yes(Answer(root, battle, 3)["ok"]) && Js.Str(Answer(root, battle, 1)["why"]) == "overtaken" && Js.Str(Answer(root, battle, 2)["why"]) == "overtaken", "older wakes are overtaken");
            Lay(root, battle, 4, Wake(battle, 4, "event", 60));
            Disk.Replace(Path.Combine(root, battle, "over.json"), "{\"t\": 61, \"result\": \"x\", \"recording\": null}");
            Check(Until(room, () => Answer(root, battle, 4) != null) && !Js.Yes(Answer(root, battle, 4)["ok"]), "a wake of a battle that is over is refused");
            Until(room, () => !room.Busy && new BattleMemory(Path.Combine(root, "memory", "camp")).Waiting.Count == 0);
            Room.EndAfterMinutes = 0;
            Check(!room.Step(), "with nothing left to do it may end");
            Room.EndAfterMinutes = 20;
            Room.GameEvery = 0;
            Check(room.Step(), "but not before its time is up");
            game.Look = () => (false, null);
            Check(!room.Step(), "when the game has closed it ends at once");
            var alone = new Room(NewRoot("alone"), new Settings(), new GameWatch { Look = () => (false, null) });
            Check(alone.Step() && alone.Step(), "where the game never ran, nothing ends by it");
            Room.GameEvery = 60;
        }

        /// <summary>The one JSON object in a text that follows this beginning.</summary>
        private static string ObjectAt(string text, string begins)
        {
            int at = text.IndexOf(begins, StringComparison.Ordinal), depth = 0;
            for (int i = at; at >= 0 && i < text.Length; i++) { if (text[i] == '{') depth++; else if (text[i] == '}' && --depth == 0) return text.Substring(at, i - at + 1); }
            return null;
        }

        private static void WrittenOrders()
        {
            string text = Room.Instructions("English");
            Check(!BattleWritten.OurFaults.Any() && BattleWritten.OurNames.Count() >= 4 && BattleWritten.OurNames.All(n => text.Contains("- \"" + n + "\"")) && !text.Contains("{{"), "the instructions name every order that is always there");
            Check(text.Length < 36200, "the instructions keep their length: " + text.Length);   // 0.45.0: from 35,200 (its realm's word, 542; the function losses(x) and what counts as beaten in a strike)
            string example = ObjectAt(text, "{\"name\": \"go and wait\"");
            BattleWritten w = BattleWritten.Read(example, out List<string> faults);
            Check(w != null, "the example of a written order is one: " + string.Join("; ", faults));
            foreach (string n in BattleWritten.Names) Check(text.Contains(n), "the instructions name \"" + n + "\"");
            foreach (string n in BattleWritten.Functions.Keys) Check(text.Contains(n + "("), "the instructions name the function \"" + n + "\"");
            foreach (string d in new[] { "go", "charge", "advance", "fall back", "follow", "stop", "retreat", "storm", "hold side", "take back", "shoot from", "strike", "work", "leave", "rules" }) Check(text.Contains("\"" + d + "\""), "the instructions name the order \"" + d + "\"");
            // only an attacker in the open is offered a retreat (battle-retreat.where-allowed); a stormed garrison, whoever storms one and the others in the open read that they fight to the end
            string garrison = Room.Instructions("English", true);
            Check(!text.Contains("fights to the end") && text.Contains("- \"retreat\": the men run") && text.Contains("reach the keep only by running away"), "an attacker in the open is offered \"retreat\"");
            Check(text.Contains("Once the battle is declared lost nothing calls such a retreat off: your men run on, and nobody comes in any more."), "and reads that it can't be called off after the result");
            // the paragraph on its realm's word is the same for all: a word is given on the campaign map, where nobody knows yet which battle comes, and it can name losses at which to retreat
            bool Word(string l) => l.StartsWith("The agent that leads your realm on the campaign map can give you a word for a battle.");
            string[] says = garrison.Split('\n').Where(l => l.Contains("retreat", StringComparison.OrdinalIgnoreCase) && !Word(l)).ToArray();
            Check(says.Length == 1 && says[0].Contains("a garrison fights to the end. There is no \"retreat\" here") && !garrison.Contains("the keep") && !garrison.Contains("{{") && !garrison.Contains("garrison:"), "a garrison is offered no \"retreat\": " + string.Join(" / ", says));
            Check(garrison.Contains("In a charge no shape limits the speed.") && garrison.Contains("stop: nothing.") && garrison.Contains("\"stop\" never ends by itself.") && garrison.Contains("Only \"leave\" takes these men off the machine again."), "what a garrison reads is whole sentences");
            string open = Room.Instructions("English", false, false);
            says = open.Split('\n').Where(l => l.Contains("retreat", StringComparison.OrdinalIgnoreCase) && !Word(l)).ToArray();
            Check(says.Length == 1 && says[0] == "- This battle is fought to the end: there is no \"retreat\" here. It isn't given, neither as an order nor as a next one nor in a written order. Men who panic still run by themselves."
                && !open.Contains("garrison") && !open.Contains("the keep") && !open.Contains("{{"), "in the open there is no \"retreat\" either: " + string.Join(" / ", says));
            Check(open.Contains("In a charge no shape limits the speed.") && open.Contains("stop: nothing.") && open.Contains("\"stop\" never ends by itself.") && Room.Instructions("English", true, true) == garrison, "what is read there is whole sentences too, and a garrison never may");
            string stormer = Room.Instructions("English", storm: true);
            says = stormer.Split('\n').Where(l => l.Contains("retreat", StringComparison.OrdinalIgnoreCase) && !Word(l)).ToArray();
            Check(says.Length == 1 && says[0] == "- You lead the storm of a castle or town, and a storm is fought to the end. There is no \"retreat\" here: it isn't given, neither as an order nor as a next one nor in a written order, and the game's own AI gives a storm up neither. Men who panic still run by themselves."
                && stormer.Contains("reach the keep only by running away") && !stormer.Contains("You command the garrison") && !stormer.Contains("{{") && stormer.Contains("In a charge no shape limits the speed.") && stormer.Contains("stop: nothing.") && Room.Instructions("English", true, storm: true) == garrison
                && Room.Instructions("English", false, true, storm: true) == stormer, "who storms a castle or town has no \"retreat\" either: " + string.Join(" / ", says));
            Battle Of(string side, bool siege) => new Battle(NewRoot("side")) { About = new JObject { ["side"] = side, ["siege"] = siege } };
            Check(Role.Enemy.Instructions("English", Of("defender", true)) == garrison && Role.Enemy.Instructions("English", Of("attacker", true)) == stormer && !Of("attacker", true).MayRetreat && Role.Enemy.Instructions("English", Of("defender", false)) == open && Role.Enemy.Instructions("English", Of("attacker", false)) == open
                && LieutenantRole.One.Instructions("English", Of("defender", true)) == LieutenantRole.One.Instructions("English"), "each reads what holds in its battle, and my lieutenant what he always did");
            Retreats();
            LeftOnTheMap();
            Attacks();
            NewMen();
            NotForMe();
            // written in a battle: into the folder only when it is over
            string root = NewRoot("written"), battle = "20260112-000000";
            Room room = NewRoom(root, out _);
            Claude.Fake = (p, s) => Said(p.Contains("session after it") ? "{\"summary\": \"S\"}" : "{\"wake\": 1, \"write\": [{\"name\": \"Go and Wait\", \"definition\": " + example + "}, {\"name\": \"strike\", \"definition\": " + example + "}]}");
            Lay(root, battle, 1, Wake(battle, 1, "field"));
            Until(room, () => Answer(root, battle, 1) != null);
            var m = new BattleMemory(Path.Combine(root, "memory", "camp"));
            Check(m.Opening() == "", "during a battle nothing is written into the folder");
            Disk.Replace(Path.Combine(root, battle, "over.json"), "{\"t\": 10, \"result\": \"x\", \"recording\": null}");
            Check(Until(room, () => m.Opening().Contains("SUMMARY")) && m.Opening().Contains("go and wait") && Directory.GetFiles(Path.Combine(root, "memory", "camp", "orders")).Length == 1, "after it the orders it wrote are kept, those with a fault aside: " + m.Opening() + string.Join("\n", Log.TakeLast(6)));
        }

        /// <summary>Which battles allow a retreat, what is told of it at the start and afterwards, and when the whole army retreats (contract battle-retreat).</summary>
        private static void Retreats()
        {
            Check(BattleRetreat.Not(BattleKinds.Storm, "attacker", true) == BattleRetreat.InAStorm && BattleRetreat.Not(null, "Attacker", true) == BattleRetreat.InAStorm && BattleRetreat.Not(BattleKinds.Storm, "attacker", true, false) == BattleRetreat.InAStorm
                && BattleRetreat.Not(BattleKinds.Storm, "defender", true) == BattleGarrison.NoRetreat && BattleRetreat.Not(null, null, true) == BattleGarrison.NoRetreat, "a storm is fought to the end by both sides");
            Check(new[] { BattleKinds.Field, BattleKinds.Village, BattleKinds.Camp }.All(k => BattleRetreat.Not(k, "Attacker", false, true) == null && BattleRetreat.Not(k, "defender", false, true) == BattleRetreat.InTheOpen && BattleRetreat.Not(k, "attacker", false) == BattleRetreat.InTheOpen)
                && BattleRetreat.Not(BattleKinds.Sally, "attacker", false, true) == BattleRetreat.WithAGarrison && BattleRetreat.Not(BattleKinds.Sally, "attacker", false) == BattleRetreat.InTheOpen && BattleRetreat.Not(BattleKinds.Sally, "defender", false) == BattleRetreat.InTheOpen
                && BattleRetreat.Not("something", "attacker", false) == BattleRetreat.InTheOpen && BattleRetreat.Not(null, null, false) == BattleRetreat.InTheOpen, "no battle allows a retreat; only where a check opens one may an attacker in the open, but not beside a garrison, nor where it isn't known");
            var chain = new BattleOrder { Do = "go", Then = new BattleOrder { Do = "stop", Then = new BattleOrder { Do = "Retreat", Then = new BattleOrder { Do = "stop" } } } };
            Check(!BattleRetreat.Cut(chain, null) && BattleRetreat.Cut(chain, BattleRetreat.InTheOpen) && chain.Then.Then == null && !BattleRetreat.Cut(chain, BattleRetreat.InTheOpen), "a retreat that was to follow is left out with all behind it, and only where there is none");
            string storm = BattleRetreat.Means(BattleKinds.Storm, "attacker", true), held = BattleRetreat.Means(BattleKinds.Storm, "defender", true), field = BattleRetreat.Means(BattleKinds.Field, "defender", false);
            const string you = "You are the attacker: your side came to fight, and the other side needn't come to you. Waiting takes no field.", either = you + " You attack and try to take the field, or you retreat. ", only = you + " You attack and try to take the field. ";
            Check(storm == only + "This battle is fought to the end: a storm has no \"retreat\", and the game's own AI gives it up neither. " + BattleRetreat.StormLost && held.StartsWith("This battle is fought to the end: a garrison has no \"retreat\".") && field.StartsWith("This battle is fought to the end: there is no \"retreat\" here."), "what is told by the kind of battle");
            string open = BattleRetreat.Means(BattleKinds.Field, "attacker", false, true);
            Check(open.StartsWith(either + "Take the field, and it is yours: the beaten army is gone from the map, and its lords are caught or without a party. Here you may retreat. When your whole army has retreated, the battle is lost") && BattleRetreat.Means(BattleKinds.Field, "attacker", false, true, false) == open.Substring(either.Length)
                && BattleRetreat.Means(BattleKinds.Field, "attacker", false) == only + field && BattleRetreat.Means(BattleKinds.Field, "attacker", false, false, false) == field, "the attacker in the open, where a check allows a retreat and where not");
            Check(BattleRetreat.Means(BattleKinds.Sally, "attacker", false) == only + field + " Men of a besieged castle or town fight on your side, and it falls with this battle." && BattleRetreat.Means(BattleKinds.Sally, "defender", false) == field + " Your siege is over then."
                && BattleRetreat.Means(BattleKinds.Camp, "defender", false) == field + " Your siege is over then." && BattleRetreat.Means(BattleKinds.Camp, "attacker", false) == only + field + " If the siege there is yours, it is over then." && BattleRetreat.Means(BattleKinds.Camp, "attacker", false, true) == open + " If the siege there is yours, it is over either way." && BattleRetreat.Means(BattleKinds.Village, "defender", false) == field && BattleRetreat.Means(null, null, false) == field, "and what else is lost with it");
            // in the first message of a battle, in the first of a new conversation, in none between them, and never for my lieutenant
            Battle b = new Battle(NewRoot("means")) { About = new JObject { ["kind"] = BattleKinds.Camp, ["side"] = "defender", ["siege"] = false, ["realm"] = "Rhûn" } };
            string all = field + " Your siege is over then.", first = Page.Compose(b, 1, Wake("x", 1, "opening"), new Page.Extra()), later = Page.Compose(b, 5, Wake("x", 5, "event"), new Page.Extra { First = true }), other = Page.Compose(b, 6, Wake("x", 6, "event"), new Page.Extra());
            Check(first.Contains("\n" + all + "\n") && later.Contains("\n" + all + "\n") && !other.Contains(field) && !LieutenantRole.One.Compose(b, 1, Wake("x", 1, "opening"), new Page.Extra { First = true }).Contains("fought to the end"), "it stands in the first message, and my lieutenant isn't told it");
            // the full retreat
            var r = new BattleFullRetreat();
            Check(!r.Look(0, 0, 1, 900) && !r.Look(3, 2, 2, 900) && r.Told(5) == null, "two of three formations are no full retreat, and nobody at all is none");
            r.Gone(true);
            Check(r.Look(3, 3, 741.2, 1271) && r.Since == 741.2 && r.Fell == 0, "all of them are one, and it counts from then on");
            r.Gone(false); r.Gone(false); r.Gone(true);
            Check(r.Look(0, 0, 745, 1270) && r.Off == 2 && r.Fell == 1 && r.Told(0) == "Your whole army was on a retreat from 741 s on. The battle was left before it was decided. 2 of them got off the field, 1 fell on the way and 0 were still on it at the end. 1270 never came in.", "it stands on when the last of them is gone: " + r.Told(0));
            Check(!r.Look(2, 1, 750, -1) && r.Look(2, 2, 752, -1) && r.Off == 0, "another order calls it off, and a new one counts anew");
            r.Declare(753); r.Gone(false);
            Check(r.Declared && r.Look(3, 0, 760, 0) && r.Told(3) == "Your whole army was on a retreat from 752 s on. The battle was declared lost at 753 s; your men ran on, and nobody came in any more. 1 of them got off the field, 0 fell on the way and 3 were still on it at the end.", "after the result nothing calls it off: " + r.Told(3));
            r = new BattleFullRetreat();
            r.Look(3, 2, 5, 9); r.Declare(6);
            Check(!r.Declared && !r.Look(3, 2, 7, 9), "a result without one changes nothing");
            string root = NewRoot("ran");
            Disk.Replace(Path.Combine(root, "over.json"), "{\"t\": 794.3, \"result\": \"they won\", \"recording\": null, \"retreat\": \"Your whole army was on a retreat from 741 s on.\"}");
            string back = After.Compose(new List<Battle> { new Battle(root) { About = b.About } }, null, null, false);
            Check(back.Contains("they won, 794 s into the battle.\nYour whole army was on a retreat from 741 s on.\n") && back.Contains(all), "the look back has it under how it ended");
        }

        /// <summary>What is left on the map of an army that retreated from me in the open (contract battle-retreat, section 5).</summary>
        private static void LeftOnTheMap()
        {
            // whether one was made: the first reason that holds
            Check(BattleSaved.NotMade(null, false, true, true, true) == null, "a full retreat that stood when the battle was declared won for me, in the open, is made");
            Check(BattleSaved.NotMade("why", true, false, false, false) == "a storm called off is the game's own" && BattleSaved.NotMade(BattleRetreat.InTheOpen, false, false, false, false) == BattleRetreat.InTheOpen
                && BattleSaved.NotMade(null, false, false, false, false) == "I left before it was decided" && BattleSaved.NotMade(null, false, false, true, false) == "the battle wasn't won for me"
                && BattleSaved.NotMade(null, false, false, true, true) == "no full retreat stood", "else the first reason in their order is given");

            // one party: its lord well, down, dead; nobody healthy
            var well = new SavedParty { Name = "Zaya", Fit = 300, Down = 40, HurtBefore = 12, HasLord = true };
            Check(!BattleSaved.Beaten(well) && BattleSaved.Prisoners(well) == 40 && BattleSaved.LordStays(well) && BattleSaved.Stay(well) == 312, "who was hurt before stays, who was knocked down is a prisoner, and a healthy lord is among the healthy");
            var down = new SavedParty { Name = "Temun", Fit = 1, Down = 5, HurtBefore = 3, HasLord = true, LordDown = true };
            Check(BattleSaved.LordStays(down) && BattleSaved.Stay(down) == 5 && BattleSaved.Prisoners(down) == 5, "a lord who is down stays as long as one man is healthy");
            var beaten = new SavedParty { Name = "Rhia", Down = 7, HurtBefore = 4, HasLord = true, LordDown = true };
            Check(BattleSaved.Beaten(beaten) && !BattleSaved.LordStays(beaten) && BattleSaved.Stay(beaten) == 0 && BattleSaved.Prisoners(beaten) == 11, "with nobody healthy left he and all of his go the way of the beaten");
            var dead = new SavedParty { Name = "Grisha", Fit = 90, Down = 2, HurtBefore = 6, HasLord = true, LordDead = true };
            Check(BattleSaved.BreaksUp(dead) && !BattleSaved.LordStays(dead) && BattleSaved.Stay(dead) == 0 && BattleSaved.Prisoners(dead) == 2, "a dead lord's party breaks up, and only those knocked down are caught");
            var heir = new SavedParty { Name = "Grasha", Fit = 50, Down = 1, HurtBefore = 4, HasLord = true, LordDead = true, TakesOver = true, LedArmy = true };
            Check(!BattleSaved.BreaksUp(heir) && !BattleSaved.LordStays(heir) && BattleSaved.Stay(heir) == 54, "unless another leads it on");
            var both = new SavedParty { Name = "Sevin", HasLord = true, LordDead = true, Down = 3 };
            Check(BattleSaved.Beaten(both) && !BattleSaved.BreaksUp(both) && BattleSaved.Prisoners(both) == 3, "a beaten one doesn't break up as well");
            var band = new SavedParty { Name = "Looters", Fit = 8, Down = 2 };
            Check(!BattleSaved.LordStays(band) && BattleSaved.Stay(band) == 8 && !BattleSaved.BreaksUp(band), "a band without a lord goes on without one");

            // what is told
            Check(BattleSaved.Told(new[] { well }) == "Your army is left on the map: 312 men in 1 party. 40 of its men are prisoners.", "one party: " + BattleSaved.Told(new[] { well }));
            Check(BattleSaved.Told(new[] { new SavedParty { Name = "Zaya", Fit = 20, HasLord = true }, new SavedParty { Name = "Gara", Fit = 10, Down = 1, HasLord = true } }) == "Your army is left on the map: 30 men in 2 parties. 1 of its men is a prisoner.", "a single prisoner");
            string all = BattleSaved.Told(new[] { well, down, beaten, dead, heir, both });
            Check(all == "Your army is left on the map: 371 men in 3 parties. 62 of its men are prisoners. Nothing is left of the parties of Rhia and Sevin. The party of Grisha breaks up, for its lord is dead. "
                + "Grasha is dead, and somebody else leads that party now. The army breaks up, for its leader is dead.", "all six sentences, in their order: " + all);
            dead.LedArmy = true;
            var third = new SavedParty { Name = "Temun", Fit = 3, HasLord = true, LordDead = true };
            Check(BattleSaved.Told(new[] { beaten, both, down, dead, third, new SavedParty { Name = "Uta" } }) == "Your army is left on the map: 5 men in 1 party. 21 of its men are prisoners. Nothing is left of the parties of Rhia, Sevin and Uta. "
                + "The parties of Grisha and Temun break up, for their lords are dead. The army breaks up, for its leader is dead.", "three beaten ones, and two that break up");
            Check(BattleSaved.Told(new[] { new SavedParty { Name = "Rhia" } }) == "Nothing is left of your army on the map. Nothing is left of the party of Rhia." && BattleSaved.Told(null) == "Nothing is left of your army on the map.", "nobody left");

            // the look back has it after the retreat, and only when there is one
            string root = NewRoot("left"), ran = "Your whole army was on a retreat from 741 s on.", left = "Your army is left on the map: 312 men in 1 party.";
            var about = new JObject { ["kind"] = BattleKinds.Field, ["side"] = "attacker", ["siege"] = false };
            string Back(string saved)
            {
                Disk.Replace(Path.Combine(root, "over.json"), new JObject { ["t"] = 794.3, ["result"] = "they won", ["retreat"] = ran, ["saved"] = saved }.ToString());
                return After.Compose(new List<Battle> { new Battle(root) { About = about } }, null, null, false);
            }
            Check(Back(left).Contains("they won, 794 s into the battle.\n" + ran + "\n" + left + "\n") && Back(null).Contains(ran + "\n\nYOUR ORDERS"), "the look back has what is left of the army under how it ended");
        }

        /// <summary>As the attacker it attacks or retreats: what an attack is, when it stands idle, what it is asked and what follows (contract battle-attack).</summary>
        private static void Attacks()
        {
            Check(BattleAttack.Attacker(BattleKinds.Field, "attacker", false) && BattleAttack.Attacker(BattleKinds.Sally, "attacker", false) && BattleAttack.Attacker(null, "attacker", true) && !BattleAttack.Attacker(BattleKinds.Field, "defender", false)
                && !BattleAttack.Attacker(BattleKinds.Ambush, "attacker", false) && !BattleAttack.Attacker(null, "attacker", false) && !BattleAttack.Attacker(BattleKinds.Field, null, false), "who is the attacker");
            Check(BattleAttack.UnderWay(true, "stop", false) && BattleAttack.UnderWay(false, "Charge", false) && BattleAttack.UnderWay(false, "work", true) && !BattleAttack.UnderWay(false, "work", false) && !BattleAttack.UnderWay(false, "go", false) && !BattleAttack.UnderWay(false, null, false), "what an attack is");
            Check(BattleAttack.Marches("go", 20) && !BattleAttack.Marches("go", 19.9) && !BattleAttack.Marches("go", null) && !BattleAttack.Marches("charge", 50) && !BattleAttack.Marches(null, 50), "what a march nearer is");
            BattleActing f(int men, string what) => new BattleActing { Men = men, Attacks = what == "a", Marches = what == "m", Retreats = what == "r" };
            Check(BattleAttack.Of(new[] { f(25, "a"), f(75, "") }) == BattleActs.Attacks && BattleAttack.Of(new[] { f(24, "a"), f(76, "") }) == BattleActs.Neither && BattleAttack.Of(new[] { f(10, "a"), f(15, "m"), f(75, "") }) == BattleActs.Marches
                && BattleAttack.Of(new[] { f(75, "r"), f(25, "a") }) == BattleActs.Retreats && BattleAttack.Of(new[] { f(74, "r"), f(26, "") }) == BattleActs.Neither && BattleAttack.Of(null) == BattleActs.Neither, "what an answer comes to");

            var i = new BattleIdle(180);
            for (int t = 0; t < 180; t++) i.Look(t, 1000, 0, 0, 0, 4000, 0);
            Check(i.Stand == BattleStanding.Stands && i.Look(180, 1000, 0, 0, 0, 4000, 0) == BattleStanding.Idle && i.For == 180, "after three minutes it stands idle");
            Check(i.Look(181, 1000, 0, 300, 0, 4000, 0) == BattleStanding.Moves && i.For == 180 && i.Look(182, 1000, 0, 0, 750, 4000, 0) == BattleStanding.Moves && i.Look(183, 1000, 200, 60, 0, 4000, 0) == BattleStanding.Moves && i.Look(184, 1000, 0, 0, 0, 4000, 0) == BattleStanding.Idle && i.For == 181, "a march and a retreat only stop the clock");
            Check(i.Look(190, 1000, 0, 0, 0, 4000, 80) == BattleStanding.Fights && i.Look(369, 1000, 0, 0, 0, 4000, 80) == BattleStanding.Fights && i.Look(370, 1000, 0, 0, 0, 4000, 80) == BattleStanding.Idle, "eighty of my four thousand down count for as long as they are recent");
            Check(i.Look(372, 1000, 250, 0, 0, 4000, 80) == BattleStanding.Fights && i.For == 0 && i.Look(400, 1000, 0, 0, 0, -1, -1) == BattleStanding.Stands && i.Look(552, 1000, 0, 0, 0, -1, -1) == BattleStanding.Idle && i.Look(553, 0, 0, 0, 0, 1, 1) == BattleStanding.Stands && i.For == 0, "an attack sets it back, and so does an empty field");

            const string a = "you are the attacker, and for 180 s there was no attack: attack, or retreat", c = "still no attack and no retreat: if this answer brings neither, the game's own AI takes your army over",
                told = "you are the attacker, and this was neither an attack nor a retreat. In 60 s you are asked again; if that answer brings neither, the game's own AI takes your army over";
            const BattleStanding idle = BattleStanding.Idle, fights = BattleStanding.Fights, moves = BattleStanding.Moves;
            BattleWaits w(double s) => new BattleWaits { For = "the new men", Seconds = s };
            var q = new BattleAsking(true, 180, 2);
            Check(q.Look(0, BattleStanding.Stands, false, 5) == null && q.Look(1, idle, true, 180) == null && q.Look(2, idle, false, 180) == a && q.Look(3, idle, false, 181) == null, "asked once");
            Check(q.Answered(10, BattleActs.Neither, w(120), true) == BattleAsked.Waits && q.Waited == 1 && q.Told == null && q.Look(129, idle, false, 300) == null && q.Look(130, moves, false, 300) == null && q.Look(131, idle, false, 300) == "your wait is over (\"the new men\"): attack, or retreat", "a wait, and the question when it is over");
            Check(q.Answered(140, BattleActs.Marches, null, true) == BattleAsked.Marches && q.Waited == 2 && q.Look(150, idle, false, 180) == a, "a march on a question is a wait too");
            Check(q.Answered(160, BattleActs.Marches, w(999), true) == BattleAsked.ToldAgain && q.Told == "you have waited 2 times since your last attack, and that is all there is; " + told && q.Look(219, idle, false, 300) == null && q.Look(221, moves, false, 300) == null && q.Look(230, idle, false, 300) == c, "with none left it is asked once more, and a march only puts that off");
            q.Unheard();
            Check(q.Look(231, idle, false, 300) == c && q.Look(232, idle, false, 300) == null && q.Answered(240, BattleActs.Neither, w(60), true) == BattleAsked.HandOver && !q.Stands, "an answer that never came is asked for again, and then the game's AI takes over");
            Check(q.Look(300, fights, false, 0) == null && q.Waited == 0 && q.Look(301, idle, false, 180) == a && q.Look(302, fights, false, 0) == null && q.Answered(303, BattleActs.Neither, null, true) == BattleAsked.NotAsked, "a fight sets the waits back, and an answer after it has no consequence");
            Check(q.Look(304, idle, false, 180) == a && q.Answered(305, BattleActs.Neither, new BattleWaits { For = " ", Seconds = 5 }, true) == BattleAsked.ToldAgain && q.Told == "a wait needs \"for\" and \"seconds\"; " + told && q.Answered(306, BattleActs.Retreats, null, false) == BattleAsked.Acts && !q.Stands, "half a wait is none, and a retreat closes the question whenever it comes");
            q = new BattleAsking(false, 180, 0);
            Check(q.Look(0, idle, false, 180) == "you are the attacker, and for 180 s there was no attack: attack" && q.Answered(1, BattleActs.Neither, w(10), true) == BattleAsked.ToldAgain
                && q.Told == "you have waited 0 times since your last attack, and that is all there is; you are the attacker, and this was no attack. In 60 s you are asked again; if that answer brings none, the game's own AI takes your army over"
                && q.Look(61, idle, false, 240) == "still no attack: if this answer brings none, the game's own AI takes your army over", "without a retreat it is asked for an attack alone");
            q = new BattleAsking(true, 180, 2);
            q.Look(0, idle, false, 180);
            Check(q.Answered(0, BattleActs.Neither, w(500), true) == BattleAsked.Waits && q.Told == "you may wait 180 s at most: you are asked again then" && q.Look(180, idle, false, 360) != null, "a longer wait is cut");

            // what it writes, and what it reads
            BattleAnswer x = BattleAnswers.Read("{\"wake\": 5, \"waits\": {\"for\": \"the new men\", \"seconds\": 120}}"), y = BattleAnswers.Read("{\"waits\": 5, \"orders\": [{\"formation\": \"infantry\", \"do\": \"charge\"}]}"), z = BattleAnswers.Read("{\"waits\": {\"for\": \"x\", \"seconds\": \"soon\"}, \"note\": \"n\"}"), z2 = BattleAnswers.Read("{\"waits\": {\"for\": \"x\", \"seconds\": \"90\"}}");
            Check(x.Waits.For == "the new men" && x.Waits.Seconds == 120 && x.Faults.Count == 0 && !x.Leads && y.Waits == null && y.Faults.Count == 1 && y.Orders.Count == 1 && z.Waits == null && z.Faults.Count == 1 && z.Note == "n" && z2.Waits.Seconds == 90 && z2.Faults.Count == 0 && BattleAnswers.Read("{}").Waits == null, "a wait in an answer");
            var n = JObject.FromObject(new BattleAttackNumbers(), new Newtonsoft.Json.JsonSerializer { ContractResolver = new Newtonsoft.Json.Serialization.DefaultContractResolver { NamingStrategy = new Newtonsoft.Json.Serialization.SnakeCaseNamingStrategy() } });
            string plain = Room.Instructions("English", false, true), with = Room.Instructions("English", false, true, n), sally = Room.Instructions("English", false, false, n);
            Check(!plain.Contains("{{") && !with.Contains("{{") && !sally.Contains("{{") && !plain.Contains("\"waits\"") && !plain.Contains("You are the attacker") && with.Contains("\n\nYou are the attacker\n- ") && with.Contains(" \"waits\": {\"for\": \"<what you wait for>\""), "the attacker's part, and none for others");
            Check(with.Contains("for 60 s no attack was under way with at least 25% of your men") && with.Contains("less than 2% of all its men") && with.Contains("at least 20 m nearer") && with.Contains("60 at most") && with.Contains("There can be one such wait") && with.Contains("60 s later"), "with the numbers");
            string part = sally.Substring(sally.IndexOf("You are the attacker"), sally.IndexOf("# The orders") - sally.IndexOf("You are the attacker"));
            Check(!part.Contains("retreat") && Room.Instructions("English", true, true, null) == Room.Instructions("English", true), "and without a retreat it names none");
            Battle b = new Battle(NewRoot("attacks")) { About = new JObject { ["kind"] = BattleKinds.Field, ["side"] = "attacker", ["siege"] = false, ["attack"] = n, ["open_retreat"] = true } };
            Check(Role.Enemy.Instructions("English", b) == with && b.MayRetreat && Page.Compose(b, 1, Wake("x", 1, "opening"), new Page.Extra()).Contains("Waiting takes no field."), "the battle chooses its text");
            b.About["open_retreat"] = false; b.About.Remove("attack");
            Check(Role.Enemy.Instructions("English", b) == Room.Instructions("English", false, false) && !b.MayRetreat, "with both switched off it is the text for a fight to the death");
        }

        /// <summary>The page of a battle that is over leaves out what the two agents say to each other, and says the same line whether there was anything or not (battle-word.not-for-me).</summary>
        private static void NotForMe()
        {
            const string message = "THE BATTLE\nField battle.\nYou lead the army of Rhûn, the attacker.\n\nTHE WORD OF YOUR REALM'S AGENT FOR THIS BATTLE\n- For the whole realm, given D: \"Secret one.\"\n\nWHAT YOUR REALM'S AGENT HAD THESE LORDS DOING\n- Zaya: secret two\n\nTHE PLAN OF YOUR REALM'S AGENT FOR THE CAMPAIGN\n[the-plan, written D]\nSecret three.\nSecret four.\n\nYOUR FORMATIONS\n| infantry | 800 |\n\nWhy: the armies meet\nThe losses in your realm's word are passed since 90 s.\n";
            string hidden = Review.Hide(message, false);
            Check(!hidden.Contains("Secret", StringComparison.OrdinalIgnoreCase) && !hidden.Contains("realm") && hidden.Contains("the attacker.") && hidden.Contains("| infantry | 800 |") && hidden.Contains("Why: the armies meet") && Review.Hide(message, true) == message, "what is left of a message: " + hidden);
            foreach (string word in new[] { null, "For the whole realm: secret." })
            {
                var b = new Battle(NewRoot("review" + (word == null ? "-none" : "")));
                JObject w = Wake("x", 1, "opening");
                if (word != null) { w["word"] = new JArray(word); w["why"] = new JArray("the losses in your realm's word are reached", "the armies meet"); }
                b.Take(1, w);
                string page = Review.Compose(b, false);
                Check(page.Contains("isn&#39;t shown here (-All shows it).") && !page.Contains("realm&#39;s word"), "the same line, whether there was a word or not");
            }
        }

        public static class WithTheWord { public static bool BehindFormations => true; public static bool StormDefenders = true; }
        public static class WithoutIt { public static bool Other => true; }
        public static class Off { public static bool BehindFormations => false; }

        /// <summary>How new men come is told as it is in this battle, and a strike counts the fallen (contract battle-new-men).</summary>
        private static void NewMen()
        {
            Check(BattleNewMen.Way(typeof(WithTheWord)) == "behind" && BattleNewMen.Way(typeof(WithoutIt)) == null && BattleNewMen.Way(typeof(Off)) == null && BattleNewMen.Way((Type)null) == null && BattleNewMen.Way(false) == null, "which way it is");
            WithTheWord.StormDefenders = false;
            Check(BattleNewMen.Way(typeof(WithTheWord), true) == null && BattleNewMen.Way(typeof(WithTheWord), false) == "behind", "storms have a switch of their own");
            WithTheWord.StormDefenders = true;
            Check(BattleNewMen.Way(typeof(WithTheWord), true) == "behind", "and it is on");
            foreach (Role role in new[] { Role.Enemy, LieutenantRole.One })
            {
                Battle Of(string way) { var b = new Battle(NewRoot("men")) { About = new JObject { ["kind"] = BattleKinds.Field, ["side"] = "defender", ["siege"] = false } }; if (way != null) b.About["new_men"] = way; return b; }
                string old = role.Instructions("English", Of(null)), now = role.Instructions("English", Of("behind"));
                Check(old.Contains("at most eight a second") && old.Contains("New men arrive at places the map fixes.") && !old.Contains("in stacks") && !old.Contains("{{"), role.Name + ": the old way, word for word");
                Check(!now.Contains("at most eight a second") && !now.Contains("places the map fixes") && now.Contains("New men come in stacks of up to about 40") && now.Contains("One on a \"retreat\" gets nobody.") == (role != Role.Enemy) && !now.Contains("{{"), role.Name + ": the new way");
                Check(old.Contains("losses(") && now.Contains("men(x) shows who stands there"), role.Name + ": what a formation has lost can be asked");
            }
            Check(Room.Instructions("English", false, true, null, true).Contains("One on a \"retreat\" gets nobody."), "a commander who may retreat reads that too");
            // the change line and the table
            BattleMoment At(int men, int lost) => new BattleMoment { Theirs = { new BattleFormation { Name = "their cavalry", Men = men, Losses = lost } } };
            Check(BattleDesk.Changes(At(100, 10), At(98, 70), true).Single() == "their cavalry: 60 men lost, 58 joined (98 now)" && BattleDesk.Changes(At(100, 10), At(40, 70), true).Single() == "their cavalry: 60 men lost (40 now)"
                && BattleDesk.Changes(At(100, 10), At(98, 70)).Single() == "their cavalry: 2 men fewer (98 left)" && BattleDesk.Changes(At(100, 10), At(120, 10), true).Single() == "their cavalry: 20 men more (120 now)", "what a refilled formation has lost");
            // the strike that is always there
            BattleWritten strike = BattleWritten.Ours("strike");
            var order = new BattleOrder { Do = "rules", Rules = "strike", Formation = "foot", Target = "their foot" };
            BattleMoment Now(double t, int men, int lost) => new BattleMoment { T = t, Own = { new BattleFormation { Name = "foot", Men = 100, At = new double[] { 0, 0 } } }, Theirs = { new BattleFormation { Name = "their foot", Men = men, Losses = lost, At = new double[] { 50, 0 } } } };
            BattleMoment Unknown(double t, int men) { BattleMoment m = Now(t, men, 0); m.Theirs[0].Losses = null; return m; }
            BattleRunner run = BattleRunner.Start(strike, order, Now(0, 100, 20), out string refused);
            Check(refused == null && run != null, "a strike begins: " + refused);
            run.Look(Now(1, 100, 20), false); run.Look(Now(5, 100, 69), false);
            string still = run.Step;
            run.Look(Now(6, 100, 70), false);
            BattleRunner blind = BattleRunner.Start(strike, order, Unknown(0, 100), out _);
            blind.Look(Unknown(1, 100), false); blind.Look(Unknown(5, 51), false);
            string on = blind.Step;
            blind.Look(Unknown(6, 50), false);
            Check(on == "charge" && blind.Step == "gather", "where it isn't known, those who stand there count: " + on + ", " + blind.Step);
            Check(still == "charge" && run.Step == "gather", "it ends once half as many have fallen as stood there, however many have joined: " + still + ", " + run.Step);
        }

        // ---------- the plan and the word of its realm's agent (contract battle-word) ----------

        private static string PageOf(string text, string date = null, double? hours = null) => new JObject { ["text"] = text, ["date"] = date ?? "", ["why"] = "x", ["by"] = "you", ["hours"] = hours }.ToString(Newtonsoft.Json.Formatting.None);
        /// <summary>A memory folder of a realm's agent: its pages (null: no such file), its notes, and the load they belong to.</summary>
        private static string MemoryOf(string name, (string page, string json)[] pages, string notes = null, string load = null)
        {
            string dir = Path.Combine(NewRoot("plan-" + name), "memory", "camp");
            Directory.CreateDirectory(dir);
            if (pages != null) File.WriteAllText(Path.Combine(dir, "pages.json"), "{" + string.Join(", ", pages.Select(p => "\"" + p.page + "\": " + p.json)) + "}");
            if (notes != null) File.WriteAllText(Path.Combine(dir, "notes.md"), notes);
            if (load != null) File.WriteAllText(Path.Combine(dir, "state.json"), "{\"load_id\": \"" + load + "\", \"x\": 1}");
            return dir;
        }

        private const string EmptyNotes = "# What you have written down\n\n## Plan\n(not set yet)\n\n## Enemies\n(none noted yet)\n\n## Lessons\n(none yet)\n";

        /// <summary>The plan out of the folder of the realm's agent: what is read, in which order, what is left out, and that there is always something to read (section 1).</summary>
        private static void Plans()
        {
            string Read(string dir, double hours = 100, string load = "L1", string[] near = null, Dictionary<string, string> names = null) => BattlePlan.Read(dir, hours, load, near, names);
            const string first = "Autumn 3, 1089, 14:00", second = "Autumn 2, 1089, 09:00";
            // the fault of Dec 30, 2026: a written page beside the empty form in the notes
            string dir = MemoryOf("written", new[] { ("notes/lessons", PageOf("Nothing for you.", first, 90)), ("plan/harad", PageOf("Hold the south.")), ("plan/front-south", PageOf("Take the bridge.\nThen wait.", second, 80)), ("plan/the-plan", PageOf("Win.", first, 60)), ("plan/late", PageOf("Later.", second, 100.02)),
                ("plan/same-hour", PageOf("Now.", first, 100.01)), ("plan/empty", PageOf(" (Not  set yet)\n", first, 90)), ("intelligence/x", PageOf("No.", first, 90)), (".chronicle_through", PageOf("1", first, 90)) }, EmptyNotes, "L1");
            string p = Read(dir);
            Check(p == "[the-plan, written " + first + "]\nWin.\n\n[same-hour, written " + first + "]\nNow.\n\n[front-south, written " + second + "]\nTake the bridge.\nThen wait.\n\n[harad, not known when it was written]\nHold the south.",
                "the plan is all pages of the plan, the main one first, then the newest first, and nothing else: " + p);
            Check(Read(dir, 100, "L2") == BattlePlan.BeforeTheLoad + "\n" + p && Read(dir, 100, null) == p, "after a load it is told that the plan may be from before");
            Check(Read(MemoryOf("only", new[] { ("plan/front-south", PageOf("A.", first, 50)) }, EmptyNotes, "L1")) == "[front-south, written " + first + "]\nA.", "a plan on another page than the main one is found");
            Check(Read(MemoryOf("form", new[] { ("plan/the-plan", PageOf("(not set yet)", first, 50)) }, EmptyNotes, "L2")) == BattlePlan.None && Read(MemoryOf("nothing", null)) == BattlePlan.None && Read(Path.Combine(_root, "nowhere")) == BattlePlan.None && Read(null) == BattlePlan.None,
                "an empty form is no plan, on a page and in the notes, and a folder that isn't there has none");
            string notes = "# Title\n\n## Plan\r\nHold the river.\r\nWait.\n\n## Enemies\n- Aragorn: strong\n";
            Check(Read(MemoryOf("notes", null, notes, "L1")) == "[its notes, not known when they were written]\nHold the river.\nWait.", "an agent that keeps its plan in its notes: that part alone");
            Check(Read(MemoryOf("notes-late", new[] { ("plan/the-plan", PageOf("After.", first, 101)) }, notes, "L1")) == BattlePlan.None, "where a page came later than the battle the notes don't bring it back");
            string broken = MemoryOf("broken", null, notes);
            File.WriteAllText(Path.Combine(broken, "pages.json"), "{\"plan/the-plan\": {\"text\": \"Hold");
            Check(Read(broken) == BattlePlan.Unreadable, "one that can't be understood isn't called none");
            using (new FileStream(Path.Combine(dir, "pages.json"), FileMode.Open, FileAccess.ReadWrite, FileShare.None)) Check(Read(dir) == BattlePlan.Unreadable, "nor one that another program holds");
            Check(Read(dir) == p, "and once it is let go it is read");

            // too long: cut at the end of a line, the pages that name this battle go before the others, and what finds no room is named
            string line = new string('x', 98) + ".";
            string Lines(int n) => string.Join("\n", Enumerable.Repeat(line, n));
            string Whole(string name, string text) => "[" + name + ", written " + first + "]\n" + text;
            dir = MemoryOf("long", new[] { ("plan/the-plan", PageOf(Lines(30), first, 50)), ("plan/newest", PageOf(Lines(40), first, 90)), ("plan/here", PageOf("At castle_V9.\n" + Lines(30), first, 40)), ("plan/old", PageOf("Old.", null, null)) }, null, "L1");
            p = Read(dir, near: new[] { null, "", "CASTLE_V9" });
            string[] cut = p.Split('\n');
            Check(p.StartsWith(Whole("the-plan", Lines(30)) + "\n\n" + Whole("here", "At castle_V9.\n" + Lines(30)) + "\n\n[newest, written") && cut[^2] == "(cut here)" && cut[^1] == "Left out for their length: old" && cut[^3] == line
                && p.Length - cut[^2].Length - cut[^1].Length - 2 <= BattlePlan.Most && p.Length > BattlePlan.Most - 100, "too long a plan: " + p.Length + " / " + string.Join(" / ", cut.TakeLast(3)));
            p = Read(MemoryOf("long2", new[] { ("plan/the-plan", PageOf(Lines(79), first, 50)), ("plan/wide", PageOf(new string('y', 90), first, 90)), ("plan/small", PageOf("s", first, 40)) }));
            Check(p == Whole("the-plan", Lines(79)) + "\nLeft out for their length: wide (" + first + "), small (" + first + ")", "a page of which not even one line fits is left out, and none comes after it: " + p.Substring(p.Length - 120));
            string words = string.Join(" ", Enumerable.Repeat("word", 2000));
            p = Read(MemoryOf("long3", new[] { ("plan/the-plan", PageOf(words, first, 50)) }));
            Check(p.EndsWith(" word\n(cut here)") && p.Length <= BattlePlan.Most + 11 && p.Length > BattlePlan.Most, "only a first line longer than all of it is cut inside, at a space: " + p.Length);

            // names beside ids
            var names = new Dictionary<string, string> { ["lord_3_1"] = "Khamûl", ["castle_B"] = "Caras", ["town-x"] = "Dale", ["p412_388"] = "the place of this battle" };
            foreach ((string was, string now) in new[] { ("lord_3_1 holds [castle_B]", "Khamûl [lord_3_1] holds Caras [castle_B]"), ("Khamûl [lord_3_1], khamûl (lord_3_1) and Khamûl lord_3_1", "Khamûl [lord_3_1], khamûl (lord_3_1) and Khamûl lord_3_1"), ("xlord_3_1 lord_3_10 lord_3_1_2", "xlord_3_1 lord_3_10 lord_3_1_2"),
                ("[lord_3_1, castle_B]", "[Khamûl [lord_3_1], Caras [castle_B]]"), ("town-x.", "Dale [town-x]."), ("lord_9_9 at p412_388", "lord_9_9 at the place of this battle [p412_388]"), ("", ""), ("no id", "no id") })
                Check(BattlePlan.Named(was, names) == now, "the names beside the ids: " + BattlePlan.Named(was, names));
            Check(BattlePlan.Named("castle_B", null) == "castle_B" && Read(MemoryOf("named", new[] { ("plan/the-plan", PageOf("Send lord_3_1.", first, 50)) }), names: names).EndsWith("\nSend Khamûl [lord_3_1]."), "and in the plan");
        }

        /// <summary>The plan on its way through the room: with the first message, from the folder the wake names, and from a wake of before; and my lieutenant's stay as they were.</summary>
        private static void PlanArrives()
        {
            string dir = MemoryOf("way", new[] { ("plan/the-plan", PageOf("Send lord_3_1 over the bridge.", "Autumn 3", 50)) }, EmptyNotes, "L0");
            foreach (string old in new[] { "", "before " })
            {
                string root = NewRoot("plan-way"), battle = "20260104-0000" + (old == "" ? "00" : "01");
                Room room = NewRoom(root, out _);
                var asked = new List<string>();
                Claude.Fake = (p, s) => { lock (asked) asked.Add(p); return Said("{\"wake\": 1, \"note\": \"n\"}"); };
                JObject one = Wake(battle, 1, "opening"), two = Wake(battle, 2, "field");
                foreach (JObject w in new[] { one, two })
                {
                    if (old == "") { w["about"]["plan_folder"] = dir; w["about"]["names"] = new JObject { ["lord_3_1"] = "Khamûl" }; }
                    else w["about"]["plan_file"] = Path.Combine(dir, "notes.md");
                }
                Lay(root, battle, 1, one);
                Until(room, () => Answer(root, battle, 1) != null);
                Lay(root, battle, 2, two);
                Until(room, () => Answer(root, battle, 2) != null);
                string head = "\nTHE PLAN OF YOUR REALM'S AGENT FOR THE CAMPAIGN\n" + BattlePlan.BeforeTheLoad + "\n[the-plan, written Autumn 3]\nSend " + (old == "" ? "Khamûl [lord_3_1]" : "lord_3_1") + " over the bridge.\n";
                Check(asked.Count == 2 && asked[0].Contains(head) && !asked[1].Contains("THE PLAN OF"), old + "the commander reads what its realm's agent has written, once: " + asked.FirstOrDefault());
            }
            string none = NewRoot("plan-none"), other = "20260104-000002";
            Room without = NewRoom(none, out _);
            string message = null;
            Claude.Fake = (p, s) => { message = p; return Said("{\"wake\": 1}"); };
            Lay(none, other, 1, Wake(other, 1, "opening"));
            Until(without, () => Answer(none, other, 1) != null);
            Check(message != null && !message.Contains("THE PLAN OF") && !message.Contains("THE WORD OF"), "a realm without an agent has neither a plan nor a word");
        }

        /// <summary>The word in the messages: where it stands, who gets it again, and its answer's own part (sections 5 and 6).</summary>
        private static void Words()
        {
            const string head = "THE WORD OF YOUR REALM'S AGENT FOR THIS BATTLE\n";
            var b = new Battle(NewRoot("words"));
            JObject one = Wake("x", 1, "opening"), two = Wake("x", 2, "field"), three = Wake("x", 3, "fight"), four = Wake("x", 4, "event", 80), five = Wake("x", 5, "event", 120);
            one["about"]["their_orders"] = new JArray("Zaya: guard Umbar");
            one["word"] = new JArray("For the whole realm, given D.", "It binds you like an order.");
            b.Take(1, one);
            string p = Page.Compose(b, 1, one, new Page.Extra { First = true, Plan = "PLAN" });
            Check(p.Contains("\n" + head + "- For the whole realm, given D.\n- It binds you like an order.\n\nWHAT YOUR REALM'S AGENT HAD") && p.IndexOf("THE BATTLE\n") < p.IndexOf(head) && p.IndexOf(head) < p.IndexOf("THE PLAN OF"), "the word stands after who fights, before the orders and the plan: " + p);
            b.Take(2, two);
            p = Page.Compose(b, 2, two, new Page.Extra { LastTold = 1 });
            Check(!p.Contains(head), "what it has read it isn't told again");
            Check(Page.Compose(b, 2, two, new Page.Extra { LastTold = 0 }).Contains(head + "- For the whole realm") && Page.Compose(b, 2, two, new Page.Extra { First = true }).Contains(head + "- For the whole realm"), "but it is when the message that held it got no answer, and in a new conversation");
            three["word"] = new JArray("This changed while the field was loading, and is what holds now.", "For the whole realm, given E.");
            three["changes"] = new JArray("infantry moved");
            b.Take(3, three);
            p = Page.Compose(b, 3, three, new Page.Extra { LastTold = 2 });
            Check(p.Contains("WHAT HAS CHANGED SINCE THE LAST WAKE\n- infantry moved\n\n" + head + "- This changed while"), "a change stands after what has changed on the field: " + p);
            b.Take(4, four);
            five["word_passed"] = "The losses in your realm's word are passed since 90 s; 40 of your men are lost by now.";
            b.Take(5, five);
            p = Page.Compose(b, 5, five, new Page.Extra { LastTold = 2, Missed = b.Between(2, 5) });
            Check(p.Contains("\nWhy: reason 5\nThe losses in your realm's word are passed since 90 s; 40 of your men are lost by now.\n") && p.Contains(head + "- This changed while"), "since when the losses are passed stands below the cause: " + p);
            Check(!Page.Compose(b, 4, four, new Page.Extra { LastTold = 3 }).Contains("passed since") && Page.Compose(b, 5, five, new Page.Extra { First = true }).Contains(head + "- This changed while"), "a later conversation gets the newest one");

            BattleAnswer a = BattleAnswers.Read("{\"against_word\": \" The bridge is lost. \"}"), c = BattleAnswers.Read("{\"against_word\": \" \", \"orders\": [{\"formation\": \"infantry\", \"do\": \"stop\"}]}");
            Check(a.AgainstWord == "The bridge is lost." && !a.Leads && a.Faults.Count == 0 && c.AgainstWord == null && c.Leads && BattleAnswers.Read("{\"against_word\": \"x\"}", true).AgainstWord == null, "why it goes against the word, which gives no order, and which my lieutenant hasn't");
            // the three that are read in the game, and the one behind a check
            string may = Room.Instructions("English"), garrison = Room.Instructions("English", true), open = Room.Instructions("English", false, false), storms = Room.Instructions("English", storm: true), mine = LieutenantRole.One.Instructions("English");
            foreach (string text in new[] { may, garrison, open, storms })
                Check(text.Contains(text == may ? "your general fallen, the losses that your realm's word names, an order that ended" : "your general fallen, an order that ended") && text.Contains("summary.\n\nThe agent that leads your realm on the campaign map can give you a word for a battle.") && text.Contains("\n \"against_word\": \"<only when you go against your realm's word: why>\",\n \"note\""),
                    "every commander's instructions speak of it");
            const string end = ", and this one is fought to the end", late = "unless men of yours are still to come";
            foreach (string text in new[] { garrison, open, storms })
                Check(text.Contains("It binds you like an order. There is no \"retreat\" in this battle: where the word speaks of one, that doesn't hold. Whenever you go") && !text.Contains("losses at which to retreat")
                      && text.Contains("for as long as the order stands. Before the field's edge the order ends, and right at the edge it isn't given.\n") && text.Contains("the battle is lost at once, " + late + ": then it waits for them, until for a minute none of yours has come or left. Only")
                      && text.Contains("A storm isn't given up by itself" + (text == storms ? end : "") + ".") && !text.Contains("{{"), "no word brings a retreat, falling back ends before the field's edge, and the battle waits for its men");
            foreach (string text in new[] { may, mine, LieutenantRole.One.Instructions("English", true) })
                Check(text.Contains("for as long as the order stands. At the field's edge this can turn into flight.\n") && text.Contains("A storm isn't given up by itself.") && !text.Contains(late) && !text.Contains("{{"), "my lieutenant's text stays as it was");
            Check(!LieutenantRole.One.Instructions("English").Contains("against_word") && !LieutenantRole.One.Instructions("English").Contains("your realm's word"), "my lieutenant's don't");
        }

        /// <summary>The same room for my lieutenant: a folder of its own, no session after a battle, and an order it wrote stays only when I said so.</summary>
        private static void MyLieutenant()
        {
            Check(Role.For(null) == Role.Enemy && Role.For("enemy") == Role.Enemy && Role.For("Lieutenant") == LieutenantRole.One && Role.For("somebody") == null, "whom the program is started for");
            Check(LieutenantRole.One.Root() == Path.Combine(Role.Enemy.Root(), "lieutenant") && Role.Of(LieutenantRole.One.Root()) == LieutenantRole.One && Role.Of(Role.Enemy.Root()) == Role.Enemy, "each has its folder");
            string example = ObjectAt(Room.Instructions("English"), "{\"name\": \"go and wait\""), other = example.Replace("go and wait", "the anvil");
            string root = NewRoot("both"), mine = Path.Combine(root, "lieutenant"), battle = "20260120-000000";
            Directory.CreateDirectory(mine);
            Room his = NewRoom(root, out GameWatch game), my = new Room(mine, new Settings(), game, l => { lock (Log) Log.Add(l); }, LieutenantRole.One);
            var asked = new List<string>();
            Claude.Fake = (p, s) => { lock (asked) asked.Add(p); return Said("{\"wake\": 1, \"say\": \"yes\", \"keep\": [\"The Anvil\"], \"write\": [{\"name\": \"go and wait\", \"definition\": " + example + "}, {\"name\": \"the anvil\", \"definition\": " + other + "}]}"); };
            Room.SessionDelay = 0;
            Lay(mine, battle, 1, Wake(battle, 1, "field"));
            Steps(his);
            Check(asked.Count == 0 && Answer(mine, battle, 1) == null, "the enemy's room doesn't look into my lieutenant's folder");
            Check(Until(my, () => Answer(mine, battle, 1) != null) && Js.Yes(Answer(mine, battle, 1)["ok"]), "my lieutenant's room answers there");
            End(mine, battle);
            var m = new BattleMemory(Path.Combine(mine, "memory", "camp"));
            Check(Until(my, () => m.Opening().Contains("the anvil")) && !m.Opening().Contains("go and wait"), "only the order I asked it to keep stays: " + m.Opening());
            Steps(my);
            string page = Review.Write(Path.Combine(mine, battle), out string why);
            Check(page != null && File.ReadAllText(page).Contains("wrote the order &quot;the anvil&quot;") && File.ReadAllText(page).Contains("Everything it was told"), "a battle that is over can be read: " + why);
            Check(Review.Write(Path.Combine(root, "nowhere"), out why) == null && why != null, "one that isn't there can't");
            Check(asked.Count == 1 && m.Waiting.Count == 0 && !my.Waits && !Directory.Exists(Path.Combine(root, "memory")), "and no session is held after the battle");
        }

        private static void StartedLate()
        {
            // a battle is under way when the program starts: the newest wake that asks something is answered, older ones are passed over
            string root = NewRoot("late"), old = "20260113-000000", battle = "20260113-010000", over = "20260113-020000";
            Lay(root, old, 1, Wake(old, 1, "field"));
            Lay(root, battle, 1, Wake(battle, 1, "opening"));
            JObject fight = Wake(battle, 4, "field", 70);   // a wake of the fight that brings everything
            fight["kind"] = "fight"; fight["asks"] = "orders"; fight["moment"] = Moment(70, false);
            Lay(root, battle, 3, Wake(battle, 3, "event", 50));
            Lay(root, battle, 4, fight);
            Lay(root, over, 1, Wake(over, 1, "field"));
            Disk.Replace(Path.Combine(root, over, "over.json"), "{\"t\": 1, \"result\": \"x\", \"recording\": null}");
            Room room = NewRoom(root, out _);
            string told = null;
            Claude.Fake = (p, s) => { told ??= p; return Said("{\"wake\": 4}"); };
            // "over" is newer, but it is over
            Check(Until(room, () => Answer(root, battle, 4) != null) && Js.Yes(Answer(root, battle, 4)["ok"]) && !Js.Yes(Answer(root, battle, 3)["ok"]) && !Js.Yes(Answer(root, battle, 1)["ok"]), "started late, it answers the newest wake");
            Check(told.Contains("Aragorn 900") && told.Contains("THE GROUND") && told.Contains("the fight begins"), "with the whole picture, in a new conversation");
        }

        private static void Strikers()
        {
            string rec = Path.Combine(_root, "rec.jsonl");
            File.WriteAllLines(rec, new[]
            {
                "{\"k\":\"header\",\"version\":3,\"teams\":[{\"team\":0,\"side\":\"defender\",\"role\":\"enemy\"},{\"team\":1,\"side\":\"attacker\",\"role\":\"player\"}]}",
                "{\"k\":\"frame\",\"n\":1,\"t\":1,\"f\":[{\"id\":\"t0f0\",\"team\":0,\"slot\":0,\"killed\":3,\"wounded\":1,\"by\":{\"t1f0\":3,\"me\":1}},{\"id\":\"t1f0\",\"team\":1,\"slot\":0,\"killed\":2,\"fled\":4,\"by\":{\"t0f1\":2}}]}",
                "{\"k\":\"end\",\"t\":2}"
            });
            var b = new Battle(Path.Combine(_root, "20260111-000000"));
            b.Take(3, Wake(b.Name, 3, "event", 1));
            var sb = new StringBuilder();
            After.Strikers(sb, b, rec);
            string s = sb.ToString();
            Check(s.Contains("struck down by their infantry: infantry 3") && s.Contains("struck down by archers: their infantry 2") && s.Contains("their infantry 2 and 4 fled") && s.Contains("struck down by their leader, his guards"), "who struck down whose men: " + s);
        }
    }
}
