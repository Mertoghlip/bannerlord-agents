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

        internal static void Run(string root, Action<bool, string> check)
        {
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
            string only = Message(4, talk, false);
            check(!only.Contains("THE GROUND") && only.Contains("In this battle you give no orders.") && !only.Contains("Yours now"), "the ground is told once; where it orders nothing, it is told so");
            Answered(4, "383.");
            string anew = Message(5, Wake("words", "and theirs?", 40, true), true);
            check(anew.Contains("At war with Mordor.") && anew.Contains("We are the army of Gondor") && anew.Contains("WHAT WE HAVE SAID IN THIS BATTLE SO FAR\n- 0 s, I: archers on the hill (no answer)\n- 12 s, I: no, on the left one / you: Archers to spot 2.\n- 30 s, I: how many are left? / you: 383.")
                  && anew.Contains("THE GROUND"), "a conversation that begins anew in the middle of a battle is told everything: " + anew);
            check(LieutenantRole.One.Fresh().LongestSeconds < new Settings().LongestSeconds && new Settings().CallsMost == LieutenantRole.One.Fresh().CallsMost && LieutenantRole.One.Fresh().UsageMost == 90, "it waits less long for an answer; the limits of calls and of my plan are the same");
        }
    }
}
