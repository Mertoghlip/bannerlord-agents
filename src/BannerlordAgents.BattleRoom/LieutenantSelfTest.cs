using BannerlordAgents.Battle;
using BannerlordAgents.WarRoom;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace BannerlordAgents.BattleRoom
{
    /// <summary>What my lieutenant is told in a battle and how its messages read (LieutenantRole). Part of BattleRoom selftest; no call is made.</summary>
    internal static class LieutenantSelfTest
    {
        private static JObject Row(string name, string kind, int men, double ahead, string order, string by = null) => new JObject
        {
            ["name"] = name, ["slot"] = 0, ["kind"] = kind, ["men"] = men, ["had"] = men + 5, ["fallen"] = 3, ["fled"] = 2, ["at"] = new JArray(ahead, 0), ["map"] = new JArray(ahead, 0), ["facing"] = new JArray(1.0, 0.0),
            ["width"] = 40.0, ["depth"] = 8.0, ["shape"] = "line", ["speed"] = 0.0, ["order"] = order, ["by"] = by, ["guards"] = name == "guards" ? true : null
        };

        /// <summary>As the module writes it: what it doesn't know is left out, never null.</summary>
        private static JObject Wake(string kind, string said, double t, bool fight, params string[] earlier)
        {
            var w = new JObject
            {
                ["kind"] = kind, ["asks"] = kind == "opening" ? "nothing" : "answer", ["t"] = t, ["level"] = "orders", ["said"] = said, ["fight"] = fight, ["given"] = new JArray("archers"),
                ["earlier"] = earlier.Length > 0 ? new JArray(earlier) : null, ["last"] = new JArray("archers: at spot 2"), ["marks"] = kind == "opening" ? null : new JArray("spot 2 at [40, -10]: 9 m higher"), ["look_from"] = new JArray(-20.0, 4.0), ["look_to"] = new JArray(0.8, 0.6),
                ["war"] = kind == "opening" ? "HOW THE WAR STANDS\nAt war with Mordor.\n\nHOW I LIKE MY BATTLES FOUGHT\n- riders last" : null,
                ["about"] = new JObject { ["kind"] = "field battle", ["side"] = "defender", ["realm"] = "Gondor", ["place"] = "Osgiliath", ["own_men"] = 900, ["their_men"] = 1500, ["lords"] = new JArray(new JObject { ["name"] = "Boromir", ["men"] = 300 }) },
                ["frame"] = kind == "opening" ? null : new JObject { ["x"] = 0, ["y"] = 0, ["ax"] = 1, ["ay"] = 0 },
                ["ground"] = kind == "opening" ? null : new JObject { ["edge"] = new JArray(-200, -200, 200, -200, 200, 200, -200, 200), ["things"] = new JArray() },
                ["moment"] = kind == "opening" ? null : new JObject { ["t"] = t, ["own"] = new JArray(Row("archers", "archers", 80, 0, "go to spot 2", "you"), Row("infantry", "infantry", 300, 20, "hold", "me"), Row("guards", "infantry", 40, -10, null, "me"), Row("cavalry", "cavalry", 50, -30, "charge", "another")), ["theirs"] = new JArray(Row("their infantry", "infantry", 900, 150, null)), ["allies"] = new JArray(Row("Faramir's infantry", "infantry", 200, 5, null)), ["general"] = new JObject { ["name"] = "Mert", ["at"] = new JArray(-10, 0) } }
            };
            foreach (JProperty p in w.Properties().Where(p => p.Value.Type == JTokenType.Null).ToList()) p.Remove();
            return w;
        }

        /// <summary>The question for a line: what can be asked, what the module gets, and the words that come of its answer (contract battle-lines, section 4).</summary>
        private static void Lines(string root, Action<bool, string> check)
        {
            JObject Q(string s) => JObject.Parse(s.Replace('\'', '"'));
            foreach ((string q, string says) in new[] { ("{}", "\"formation\" is needed"), ("{'formation': 'archers'}", "\"along\" is needed"), ("{'formation': 'archers', 'along': []}", "\"along\" is needed"), ("{'formation': 'archers', 'along': ['a'], 'see': [1, 2]}", "no part called \"see\"") })
                check(LineAsk.Read(Q(q), out string no) == null && no.Contains(says), "a line that can't be asked for: " + no);
            JObject ask = LineAsk.Read(Q("{'formation': 'archers 3', 'along': ['left wall', 'wall stretch 3'], 'shape': 'line'}"), out _);
            check(ask.ToString(Formatting.None) == "{\"what\":\"line\",\"order\":{\"do\":\"shape\",\"formation\":\"archers 3\",\"along\":[\"left wall\",\"wall stretch 3\"],\"shape\":\"line\"}}", "the module gets the order that would give the line: " + ask.ToString(Formatting.None));
            string said = LineAsk.Words(ask, Q("{'name': 'line 1', 'formation': 'archers 3', 'men': 108, 'places': 82, 'can_shoot': 64, 'waiting': 26, 'wait_at': 'yard', 'other_floors': 9, 'length': 60, 'held_by': 12, 'left_out': 4, 'thin': false}"));
            check(said == "archers 3 along left wall, wall stretch 3, line: 82 of its 108 men would have a place, 64 of them could shoot from there, 9 of them on other floors, 26 would wait at yard. It is 60 m long, the enemy holds 12 m of it, on 4 m nobody can stand. Nobody has moved. \"mark\": [\"line 1\"] shows the places on the field.", "the numbers in words: " + said);
            said = LineAsk.Words(LineAsk.Read(Q("{'formation': 'infantry', 'along': [[40, -10], [40, 30]]}"), out _), Q("{'men': 30, 'places': 52, 'length': 41, 'thin': true}"));
            check(said == "infantry along [40, -10], [40, 30]: all its 30 men would have a place. In this spacing it has room for 52. It is 41 m long. They would stand far apart. Not known: how many could shoot from there, how many would wait, how many would stand on other floors, how much of it the enemy holds, on how much of it nobody can stand. Nobody has moved.", "fewer men than places, and nothing known of shooting: " + said);
            // a number that is missing is not known; it is never none
            string Of(string numbers) => LineAsk.Words(ask, Q(numbers));
            said = Of("{'places': 82}");
            check(said.StartsWith("archers 3 along left wall, wall stretch 3, line: it has room for 82 men. Not known: how many men it has, how many could shoot from there") && !said.Contains("nobody would"), "only the places are known: " + said);
            said = Of("{'men': 108, 'waiting': 26, 'can_shoot': 64, 'length': 60}");
            check(said.Contains(": of its 108 men it isn't known how many would have a place, 64 of them could shoot from there, 26 would wait. It is 60 m long. Not known: how many would stand on other floors") && !said.Contains("for how many it has room"), "all but the places: " + said);
            said = Of("{}");
            check(said.Contains(": it isn't known how many would have a place. Not known: how many men it has, how many could shoot from there") && !said.Contains("nobody would"), "an empty answer: " + said);
            said = Of("{'men': 108, 'places': 0, 'can_shoot': 0, 'waiting': 108, 'wait_at': 'yard', 'other_floors': 0, 'length': 60, 'held_by': 60, 'left_out': 0}");
            check(said.Contains(": nobody would have a place, 108 would wait at yard. It is 60 m long, the enemy holds 60 m of it. Nobody has moved."), "no place at all is said when it is known: " + said);
            said = Of("{'men': 108, 'places': 82, 'can_shoot': 64, 'waiting': 26, 'other_floors': 0, 'held_by': 12, 'left_out': 4}");
            check(said.Contains("26 would wait. The enemy holds 12 m of it, on 4 m nobody can stand. Not known: how long it is. Nobody has moved."), "what the enemy holds is told without the length too: " + said);
            check(LineAsk.Words(ask, null).Contains("has not answered") && LineAsk.Words(ask, Q("{'why': 'there is no place of that name here'}")).StartsWith("That line can't be told: there is no place"), "no answer, and one that says why not");
            // the row of a formation that stands along a line
            JObject line = Wake("words", "how many can shoot?", 60, true);
            foreach ((string f, JToken v) in new (string, JToken)[] { ("there", 71), ("places", 75), ("can_shoot", 60), ("free_shots", 22), ("waiting", 5), ("wait_at", "yard") }) line["moment"]["own"][0][f] = v;
            string field = Path.Combine(root, "lines", "20261226-000001");
            Directory.CreateDirectory(field);
            var battle = new Battle(field);
            line["n"] = 1;
            battle.Take(1, line);
            string page = LieutenantRole.One.Compose(battle, 1, line, new Page.Extra { First = true });
            check(page.Contains("71 of 75 places taken, 60 can shoot from there, 22 have a free shot now, 5 wait at yard"), "the numbers of a line stand in the formation's row");
            // through the files, as in a battle
            string folder = Path.Combine(root, "lines", "20261226-000000");
            Directory.CreateDirectory(folder);
            var t = new BattleTools(new Battle(folder), new Settings { SpotsMost = 1 }, () => null, () => BattleTools.BeforeTheFight, null, default);
            var game = new Thread(() =>
            {
                string at = Path.Combine(folder, "look-a1.json");
                for (int i = 0; i < 200 && !File.Exists(at); i++) Thread.Sleep(10);
                Thread.Sleep(30);
                bool line = Js.Str(Js.ReadFile(at, out _)?["what"]) == "line";
                Disk.Replace(Path.Combine(folder, "look-a1.out.json"), line ? "{\"id\": \"a1\", \"men\": 20, \"places\": 20, \"can_shoot\": 0}" : "{\"why\": \"another question\"}");
            });
            // a game that is silent: six seconds, and the question isn't counted
            string mute = Path.Combine(root, "lines", "20261226-000002");
            Directory.CreateDirectory(mute);
            var none = new BattleTools(new Battle(mute), new Settings { SpotsMost = 1 }, () => null, () => BattleTools.BeforeTheFight, null, default);
            said = none.Line(Q("{'formation': 'archers', 'along': 'left wall'}"));
            check(said.Contains("has not answered in time") && none.Asked == 0, "a question the game doesn't answer in time costs nothing: " + said);
            var late = new Thread(() =>
            {
                string at = Path.Combine(mute, "look-a2.json");
                for (int i = 0; i < 200 && !File.Exists(at); i++) Thread.Sleep(10);
                Disk.Replace(Path.Combine(mute, "look-a2.out.json"), "{\"id\": \"a2\", \"men\": 20, \"places\": 20}");
            });
            late.Start();
            said = none.Line(Q("{'formation': 'archers', 'along': 'left wall'}"));
            late.Join();
            check(said.Contains("all its 20 men would have a place") && none.Asked == 1, "and the one question it has is still there: " + said);
            game.Start();
            check(t.Line(Q("{'formation': 'archers'}")).StartsWith("That can't be asked") && t.Asked == 0, "a question that can't be asked costs nothing");
            said = t.Line(Q("{'formation': 'archers', 'along': 'left wall'}"));
            game.Join();
            check(said.StartsWith("archers along left wall: all its 20 men would have a place, none of them could shoot from there.") && t.Asked == 1, "asked before the fight and answered by the game: " + said);
            check(t.Line(Q("{'formation': 'archers', 'along': 'left wall'}")).Contains("no further question is possible"), "it counts with the questions for spots");
        }

        internal static void Run(string root, Action<bool, string> check)
        {
            Lines(root, check);
            string text = LieutenantRole.One.Instructions("English"), theirs = Room.Instructions("English");
            check(!text.Contains("{{") && !text.Contains("}}\n#") && text.StartsWith("You are my lieutenant."), "my lieutenant's instructions have every part they name");
            foreach (string part in new[] { "Places and directions", "The orders", "Written orders", "Making formations and moving men", "Your message and the picture", "Asking for spots", "Sieges", "Engines in a siege" })
                check(text.Contains(LieutenantRole.Part(theirs, part)), "\"" + part + "\" stands in both agents' instructions word for word");
            bool none = false;
            try { LieutenantRole.Part(theirs, "Nothing of the kind"); } catch (InvalidDataException) { none = true; }
            check(none && LieutenantRole.Part("# A\nx\n\n# B\ny\n", "A") == "# A\nx" && LieutenantRole.Part("# A\nx\n\n# B\ny\n", "B") == "# B\ny", "a part that isn't there is an error, never a gap");
            check(!text.Contains(LieutenantRole.Part(theirs, "Orders for a siege").Split('\n').Last().Trim()), "the game's ready ways, which need its AI, aren't in my lieutenant's instructions");
            check(!BattleSiegeOrders.Faults.Any() && BattleSiegeOrders.Names.All(o => text.Contains("- \"" + o + "\"")), "its instructions name every order for a siege");
            foreach (string f in BattleSiegeSides.Functions.Keys) check(text.Contains(f + "("), "its instructions name the function \"" + f + "\"");
            foreach (string w in BattleSiegeSides.Words.Concat(BattleSiegeSides.OrderWords)) check(text.Contains(w), "its instructions name \"" + w + "\"");
            check(text.Length < 56000, "my lieutenant's instructions keep their length: " + text.Length);
            check(new[] { "crossing 1, near end", "crossing 1, far end", "\"the ford\"", "once I have crossed, my far end can be your near one", "bridge or a ford your message doesn't know" }.All(text.Contains), "it is told how I speak of a crossing, and how it speaks of one to me");
            check(text.Contains("In some battles I place nobody") && text.Contains("A \"place\" in such an answer becomes a march to that place"), "it is told that some battles have no time for placing, and what becomes of a place that comes too late");
            foreach (string field in new[] { "say", "take", "give_back", "guards", "men", "place", "orders", "engines", "write", "keep", "tell", "mark", "wrong", "note", "war" }) check(text.Contains("\"" + field + "\":"), "the form of an answer names \"" + field + "\"");
            check(LieutenantRole.One.Instructions("Turkish").Contains("in Turkish") && !text.Contains("Turkish"), "another language");

            string folder = Path.Combine(root, "20260101-000000");
            Directory.CreateDirectory(folder);
            var b = new Battle(folder);
            string Message(int n, JObject wake, bool first, string memory = null) { wake["n"] = n; b.Take(n, wake); return LieutenantRole.One.Compose(b, n, wake, new Page.Extra { First = first, Memory = memory }); }
            void Answered(int n, string say) => Disk.Replace(b.AnswerPath(n), new JObject { ["n"] = n, ["ok"] = say != null, ["why"] = say == null ? "overtaken" : null, ["answer"] = say == null ? null : new JObject { ["wake"] = n, ["say"] = say } }.ToString(Formatting.None));

            string open = Message(1, Wake("opening", null, 0, false), true, "YOUR OWN WRITTEN ORDERS\nthe anvil:\n{}");
            check(open.Contains("the anvil") && open.Contains("MESSAGE 1: a battle begins") && open.Contains("At war with Mordor.") && open.Contains("- riders last") && open.Contains("We are the army of Gondor, the defender.") && open.Contains("Our lords and their men: Boromir 300.")
                  && !open.Contains("FORMATIONS") && !open.Contains("You lead"), "the first message tells how the war stands, who fights and what I like: " + open);
            check(LieutenantRole.One.NotNow("opening", b) != null, "while the field loads nothing can be looked at");
            Answered(1, "");
            string place = Message(2, Wake("words", "archers on the hill", 0, false), false);
            check(place.Contains("MESSAGE 2: before the fight, I am placing my men") && place.Contains("MY WORDS NOW\narchers on the hill\n(I look from [-20, 4] towards [0.8, 0.6].)") && place.Contains("Yours now: archers.") && place.Contains("MARKED ON THE FIELD NOW, by you or by my keys\n- spot 2 at [40, -10]: 9 m higher\n") && place.Contains("- archers: at spot 2")
                  && place.Contains("- archers: go to spot 2 (your order)\n- infantry: hold (mine)\n- guards: holds its ground (mine)\n- cavalry: charge (another lord leads it, it takes no orders here)") && place.Contains("My bodyguards: guards.") && place.Contains("OTHERS ON OUR SIDE (they take no orders here, and the picture leaves them out)") && place.Contains("Faramir's infantry | infantry | 200")
                  && place.Contains("THE GROUND") && !place.Contains("At war with Mordor") && !place.Contains("WHAT I SAID JUST BEFORE") && place.TrimEnd().EndsWith("\"wake\": 2."), "my words stand in it with where I look, what is its own, and the ground: " + place);
            check(LieutenantRole.One.NotNow("words", b) == BattleTools.BeforeTheFight, "before the fight only spots can be asked for");
            JObject blind = Wake("words", "where are they?", 0, false);
            blind["moment"]["theirs"] = new JArray();
            check(LieutenantRole.One.Compose(b, 2, blind, new Page.Extra()).Contains("THEIR FORMATIONS (where they stand is not known before the fight begins)\nnot known\n"), "an enemy the game hides from me while I place my men is not called absent");
            Answered(2, null);
            string both = Message(3, Wake("words", "no, on the left one", 12, true, "archers on the hill"), false);
            check(both.Contains("MESSAGE 3, 12 s into the battle") && both.Contains("WHAT I SAID JUST BEFORE (nothing of it is done yet; answer it together with my words now)\n- archers on the hill\n") && both.IndexOf("archers on the hill") < both.IndexOf("MY WORDS NOW\nno, on the left one")
                  && both.Contains("THE GROUND"), "words not answered yet stand before the new ones, and what an overtaken message told is told again: " + both);
            check(LieutenantRole.One.NotNow("words", b) == null, "in the fight the field can be looked at");
            Answered(3, "Archers to spot 2.");
            JObject talk = Wake("words", "how many are left?", 30, true);
            talk["level"] = "talk";
            talk["changes"] = new JArray("archers: 12 men lost (12 fell, 0 fled), 80 left; brought down by arrows and javelins 12", "infantry and their infantry have met");
            string only = Message(4, talk, false);
            const string Changed = "WHAT HAS CHANGED ON THE FIELD SINCE THE LAST MESSAGE YOU ANSWERED";
            check(only.Contains("\n" + Changed + "\n- archers: 12 men lost (12 fell, 0 fled), 80 left; brought down by arrows and javelins 12\n- infantry and their infantry have met\n") && !both.Contains(Changed), "what has changed on the field stands in its message, and no empty heading when nothing has: " + only);
            check(!only.Contains("THE GROUND") && only.Contains("In this battle you give no orders.") && !only.Contains("Yours now"), "the ground is told once; where it orders nothing, it is told so");
            Answered(4, "383.");
            JObject again = Wake("words", "and theirs?", 40, true);
            again["changes"] = new JArray("infantry and their infantry are apart again");
            string anew = Message(5, again, true);
            check(!anew.Contains(Changed) && !anew.Contains("apart again"), "a conversation that begins anew isn't told what has changed since a field it never read");
            check(anew.Contains("At war with Mordor.") && anew.Contains("We are the army of Gondor") && anew.Contains("WHAT WE HAVE SAID IN THIS BATTLE SO FAR\n- 0 s, I: archers on the hill (no answer)\n- 12 s, I: no, on the left one / you: Archers to spot 2.\n- 30 s, I: how many are left? / you: 383.")
                  && anew.Contains("THE GROUND"), "a conversation that begins anew in the middle of a battle is told everything: " + anew);
            check(LieutenantRole.One.Fresh().LongestSeconds < new Settings().LongestSeconds && new Settings().CallsMost == LieutenantRole.One.Fresh().CallsMost && LieutenantRole.One.Fresh().UsageMost == 90, "it waits less long for an answer; the limits of calls and of my plan are the same");
        }
    }
}
