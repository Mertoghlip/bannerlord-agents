using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using BannerlordAgents.BattleRoom;
using BannerlordAgents.WarRoom;
using Newtonsoft.Json.Linq;
using static BattleTests.FirstBattleChecks;

namespace BattleTests
{
    /// <summary>
    /// The battle room's half of what the storm of Dale changed (contract battle-first-battle, 14): which wall a tower or ladders lead to, an engine that waits for somebody at the place
    /// it aims at, and what the agent reads when it holds a stormed castle or town. Written from the contract and the entries alone, without seeing the code; each check begins with the
    /// id of the entry it tests, or with "contract". How the instructions read is for a reader, so the sentences found are printed.
    /// </summary>
    internal static class DaleChecks
    {
        private const string Battle_ = "20260101-100000", Castle = "THE CASTLE AND THE ENGINES", Leads = "what leads there";

        internal static void Run(string root)
        {
            In(root);
            string was = Environment.GetEnvironmentVariable("BANNERLORD_AGENTS_ROOT");
            double grace = Room.OpeningGrace, delay = Room.SessionDelay;
            Room.OpeningGrace = 0.3;
            Room.SessionDelay = 0;
            try
            {
                Program.Part("battle-siege.led-wall-named: the castle's table", LedBy);
                Program.Part("battle-siege.empty-told: an engine that waits", Waits);
                Program.Part("battle-siege.no-retreat-there: what a garrison's agent reads", Garrison);
                Program.Part("contract: what is read when it storms", AsBefore);
                Program.Part("battle-siege.no-retreat-there: who gets which", WhoGetsWhich);
            }
            finally
            {
                Claude.Fake = null;
                Room.OpeningGrace = grace;
                Room.SessionDelay = delay;
                Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", was);
            }
        }

        private static readonly string[] Sides = { "enemy", "lieutenant" };
        private static string Whose(string side) => side == "enemy" ? "the agent" : "my lieutenant";

        // ---------------------------------------------------------------- walls and what leads to them

        private static JObject Wall(string name, string side, string state, string led, double y)
        {
            var w = new JObject { ["name"] = name, ["kind"] = "wall", ["side"] = side, ["state"] = state, ["x"] = 250.0, ["y"] = y, ["z"] = 12.0, ["width"] = 12.0 };
            if (led != null) w["led_by"] = led;
            return w;
        }

        private static JObject Engine(string name, string state, double y) => new JObject { ["name"] = name, ["kind"] = "engine", ["state"] = state, ["crew"] = "archers", ["x"] = 262.0, ["y"] = y, ["z"] = 3.0, ["hp"] = 0.75, ["shots"] = 19 };

        /// <summary>One side's wake of a siege with these things.</summary>
        private static JObject Siege(string side, int n, params JObject[] things)
        {
            JObject g = Ground(null);
            g["siege"] = true;
            g["things"] = new JArray(new[] { JObject.Parse("{\"name\": \"outer gate\", \"kind\": \"gate\", \"side\": \"middle\", \"state\": \"shut\", \"x\": 250.0, \"y\": 160.0, \"z\": 3.0, \"width\": 9.0, \"hp\": 0.5}") }.Concat(things));
            JObject w = side == "enemy" ? Wake(n, n == 1 ? "fight" : "event", g) : Mine(n, g);
            w["about"]["siege"] = true; w["about"]["kind"] = "storm of a castle or town";
            return w;
        }

        private static void LedBy()
        {
            JObject[] walls = { Wall("left wall", "left", "whole", null, 260), Wall("left wall 2", "left", "whole", "the left tower or the left ladders", 230), Wall("right wall", "right", "breached", "the right ladders", 90), Wall("right wall 2", "right", "whole", "the right tower", 60) };
            foreach (string side in Sides)
            {
                using var t = new Talking(side);
                string one = t.Ask(Siege(side, 1, walls));
                Table castle = Table.Of(one, Castle);
                foreach (JObject w in walls.Where(w => w["led_by"] != null))
                    Check(castle?.Cell((string)w["name"], Leads) == (string)w["led_by"], "battle-siege.led-wall-named: " + Whose(side) + " is told of " + (string)w["name"] + " what leads there, word for word (" + (castle?.Cell((string)w["name"], Leads) ?? "no such column") + ")");
                Check(castle?.Cell("left wall", Leads) is "" or "-" && castle.Cell("outer gate", Leads) is "" or "-", "contract: and nothing where nothing does, nor at a gate, " + Whose(side) + " (" + (castle?.Cell("left wall", Leads) ?? "no such column") + " / " + (castle?.Cell("outer gate", Leads) ?? "no such column") + ")");
                // a machine was destroyed: another wall is led to now
                string two = t.Ask(Siege(side, 2, Wall("left wall", "left", "whole", "the left ladders", 260), Wall("left wall 2", "left", "whole", null, 230)));
                Check(Table.Of(two, Castle)?.Cell("left wall", Leads) == "the left ladders", "battle-siege.led-wall-named: " + Whose(side) + " is told anew when that changes (" + (Table.Of(two, Castle)?.Cell("left wall", Leads) ?? "no such column") + ")");
                Check(!Regex.IsMatch(one + two, @"led_by|\bnull\b"), "contract: and nothing of how the file writes it, " + Whose(side));
            }
            using (var t = new Talking("enemy"))
            {
                string none = t.Ask(Siege("enemy", 1, walls.Select(w => { var x = (JObject)w.DeepClone(); x.Remove("led_by"); return x; }).ToArray()));
                Check(Table.Of(none, Castle)?.Row("left wall 2") != null && !Regex.IsMatch(none, @"\bthe (left|right) (tower|ladders)\b"), "contract: an older module, which doesn't tell it, gives no such words (" + (Table.Of(none, Castle)?.Cell("left wall 2", Leads) ?? "no such column") + ")");
            }
            // when it looks at the whole field
            using var r = new Real(Elsewhere(), Step(1, Tool("show_field", "{}")));
            r.Ask(1, Siege("enemy", 1, walls));
            string field = r.Told(1, "show_field").FirstOrDefault();
            Check(Table.Of(field, Castle)?.Cell("right wall", Leads) == "the right ladders", "battle-siege.led-wall-named: it stands in the field the agent asks for as well (" + (Table.Of(field, Castle)?.Cell("right wall", Leads) ?? (field == null ? "no answer" : "no such column")) + ")");
        }

        // ---------------------------------------------------------------- an engine that waits

        private static void Waits()
        {
            const string waits = "aims at [40, 10] (waits: nobody is there)", goes = "aims at [40, 10]";
            foreach (string side in Sides)
            {
                string who = side == "enemy" ? "nobody of theirs is within 10 m of it" : "nobody of the enemy's is within 10 m of it", some = side == "enemy" ? "some of theirs are there" : "some of the enemy's men are there";
                string[] lines = { "catapult 2 aims at [40, 10] and waits with its shots: " + who + ". It goes on by itself when somebody is", "catapult 2 aims at [40, 10] and shoots now: " + some };
                using var t = new Talking(side);
                string one = t.Ask(Siege(side, 1, Engine("catapult 2", waits, 180), Engine("ballista", "the game chooses", 140)));
                JObject w = Siege(side, 2, Engine("catapult 2", goes, 180));
                w["why"] = new JArray(lines[0]); w["changes"] = new JArray(lines);
                string two = t.Ask(w);
                Check(Table.Of(one, Castle)?.Cell("catapult 2", "state") == waits, "battle-siege.empty-told: " + Whose(side) + " reads in the engine's own line that it waits (" + (Table.Of(one, Castle)?.Cell("catapult 2", "state") ?? "no such row") + ")");
                Check(Table.Of(two, Castle)?.Cell("catapult 2", "state") == goes, "contract: and that it doesn't any more once somebody is there, " + Whose(side) + " (" + (Table.Of(two, Castle)?.Cell("catapult 2", "state") ?? "no such row") + ")");
                Check(lines.All(l => two.Split('\n').Any(x => x.Trim() == "- " + l)), "battle-siege.empty-told: what is told of it once reaches " + Whose(side) + " word for word (" + Short(Line(two, null, "and shoots now")) + ")");
            }
        }

        // ---------------------------------------------------------------- a garrison fights to the end

        /// <summary>What the agent reads: for a stormed garrison, or when nothing is said of one. Whether a retreat is offered in the open is battle-retreat's (RetreatChecks).</summary>
        private static string Reads(string language, bool garrison)
        {
            MethodInfo two = typeof(Room).GetMethods(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public).FirstOrDefault(m => m.Name == "Instructions" && m.GetParameters().Length >= 2 && m.GetParameters().Skip(2).All(p => p.HasDefaultValue));
            return two == null ? garrison ? null : Room.Instructions(language) : (string)two.Invoke(null, new object[] { language, garrison }.Concat(two.GetParameters().Skip(2).Select(p => p.DefaultValue)).ToArray());
        }

        private static readonly Regex Keep = new Regex(@"\b(the|a|their|your|its|to) keep\b(?! \w+ing)|lords' hall|\bkeep, ", RegexOptions.IgnoreCase), Denies = new Regex("\\b(no|not|never|none|isn't|doesn't|without|refused|nor)\\b", RegexOptions.IgnoreCase);

        /// <summary>The sentences that offer an order to retreat: those that name it and don't say that there is none.</summary>
        private static string[] Offers(string text) => Sentences(text).Where(s => s.Contains("\"retreat\"") && !Regex.IsMatch(s, "(there is|has|have|is|with) no( order)? \"retreat\"|\"retreat\" (is refused|isn't|doesn't exist|is not)", RegexOptions.IgnoreCase) || Regex.IsMatch(s, @"\bretreat\b[^.""]*: nothing")).ToArray();
        /// <summary>The plain rule.</summary>
        private static string ToTheEnd(string text) => Sentences(text ?? "").Where(s => Regex.IsMatch(s, @"\b(garrison|castle|town|defend\w*|walls?)\b", RegexOptions.IgnoreCase) && Regex.IsMatch(s, @"\bto the (end|death|last)\b", RegexOptions.IgnoreCase)).OrderBy(s => s.Length).FirstOrDefault();

        private static void Garrison()
        {
            foreach (string language in new[] { "English", "German" })
            {
                string text = Reads(language, true);
                Check(text != null && text.Length > 10000, "contract: there is a text for the agent that holds a stormed castle or town, " + language + " (" + (text == null ? "none" : text.Length + " characters") + ")");
                if (text == null) continue;
                string[] offers = Offers(text);
                Check(offers.Length == 0, "battle-siege.no-retreat-there: it is offered no \"retreat\", neither in the list of orders nor among what each needs, " + language + " (" + Words(offers.Select(Short)) + ")");
                string keep = Sentences(text).FirstOrDefault(s => Keep.IsMatch(s));
                Check(keep == null, "battle-siege.told-to-the-end: nothing is said of the keep and of a fight there, " + language + " (" + (keep ?? "nothing") + ")");
                string rule = ToTheEnd(text);
                Check(rule != null, "battle-siege.told-to-the-end: it says as a plain rule that a garrison fights to the end, " + language + " (" + (rule ?? "not found") + ")");
                string gap = Regex.Match(text, @"\{\{[^{}""]+\}\}").Value;
                Check(gap.Length == 0, "contract: nothing in it is left unfilled, " + language + " (" + (gap.Length == 0 ? "nothing" : gap) + ")");
                Check(text.Contains("in German.") == (language == "German"), "contract: the rule on the language it writes in stays, " + language);
            }
            // it is the same text otherwise
            string garrison = RetreatChecks.BeforeTheWiderRule(Reads("English", true)) ?? "", other = Reads("English", false);
            string[] lost = Sentences(other).Except(Sentences(garrison)).Where(s => !Regex.IsMatch(s, @"\bretreat\w*\b|\bkeep\b|lords' hall|\brun(s|ning)?\b", RegexOptions.IgnoreCase)).ToArray();
            Check(garrison.Length > 0 && lost.Length <= 3, "contract: it lacks nothing else that is said for other battles (" + lost.Length + " sentences: " + Words(lost.Select(Short)) + ")");
        }

        private static void AsBefore()
        {
            string plain = Room.Instructions("English"), said = Reads("English", false), mine = Role.For("lieutenant").Instructions("English");
            Check(plain == said && plain == Role.Enemy.Instructions("English"), "contract: what the agent reads when it storms is what it reads when nothing is said of a garrison");
            foreach ((string whose, string text) in new[] { ("the agent", said), ("my lieutenant", mine) })
            {
                Check(Offers(text).Length > 0, "contract: " + (text == mine ? "in any battle " : "when it storms a castle or town ") + whose + " still has \"retreat\" (" + Short(Offers(text).FirstOrDefault()) + ")");
                Check(Sentences(text).Any(s => Keep.IsMatch(s)), "contract: and still reads of the keep, " + whose + " (" + Short(Sentences(text).FirstOrDefault(s => Keep.IsMatch(s))) + ")");
                Check(ToTheEnd(text) == null, "battle-siege.to-the-death: but nothing of fighting to the end, " + whose + " (" + (ToTheEnd(text) ?? "nothing") + ")");
            }
        }

        /// <summary>What lies as instructions.md beside the battle is what the agent was given.</summary>
        private static void WhoGetsWhich()
        {
            string Given(string side, Action<JObject> change, bool opening = true)
            {
                using var t = new Talking(side);
                JObject first = opening ? Wake(1, "opening", null) : Siege(side, 1);
                if (side == "lieutenant") first["war"] = "the war stands well";
                change((JObject)first["about"]);
                t.Ask(first);
                string file = Path.Combine(t.Folder, "instructions.md");
                return File.Exists(file) ? File.ReadAllText(file) : null;
            }
            void Storm(JObject about, string army) { about["siege"] = true; about["kind"] = "storm of a castle or town"; about["side"] = army; }
            foreach (bool opening in new[] { true, false })
            {
                string text = Given("enemy", a => Storm(a, "defender"), opening);
                Check(text != null && ToTheEnd(text) != null && Offers(text).Length == 0, "battle-siege.no-retreat-there: when its castle or town is stormed the agent is given the garrison's text, " + (opening ? "already as the battle opens" : "also when the opening's wake was lost") + " (" + Short(ToTheEnd(text) ?? Offers(text ?? "").FirstOrDefault()) + ")");
            }
            string plain = Room.Instructions("English");
            Check(Given("enemy", a => Storm(a, "attacker")) is string storm && storm != plain && storm != RetreatChecks.Text("English", true) && storm.Contains("You lead the storm of a castle or town"), "battle-retreat.storm-to-the-death: when it storms the agent reads a text of its own, not the garrison's");
            // in the open it reads a text of its own since battle-retreat: no garrison's, and none that offers a retreat
            foreach ((string what, string side, Action<JObject> change) in new (string, string, Action<JObject>)[]
            {
                ("in the open, though it defends", "enemy", a => { a["side"] = "defender"; }), ("at a siege camp or a sally", "enemy", a => { a["side"] = "defender"; a["kind"] = "battle at a siege camp"; })
            })
            {
                string text = Given(side, change);
                Check(text != null && text != Reads("English", true) && ToTheEnd(text) == null && Offers(text).Length == 0, "battle-retreat.none-there: " + what + " the agent reads neither the garrison's text nor one that offers \"retreat\" (" + Short(ToTheEnd(text) ?? Offers(text ?? "").FirstOrDefault()) + ")");
            }
            Check(Given("lieutenant", a => Storm(a, "defender")) == Role.For("lieutenant").Instructions("English"), "contract: my lieutenant's text is the same when my own castle is stormed");
        }

        private static void Check(bool ok, string what) => Program.Check(ok, what);
    }
}
