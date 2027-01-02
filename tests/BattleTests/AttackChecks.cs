using System;
using System.Collections.Generic;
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
    /// The battle room's half of battle-attack (ontology/contracts/battle-attack.md, 4 to 6): what the enemy's agent reads when it is the attacker, in its instructions, as a battle opens and in a conversation that begins
    /// later, and that a wait it answers with reaches the game. Written from the contract and the entries alone, without seeing the code; each check begins with the id of the entry it tests, or with "contract".
    /// </summary>
    internal static class AttackChecks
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
                Program.Part("contract battle-attack 5: without the attacker's part", Without);
                Program.Part("battle-attack.told: the attacker's part", ThePart);
                Program.Part("battle-attack.told: who gets it", WhoGetsIt);
                foreach (Fight f in Fights()) Program.Part("battle-attack.told: " + f.What, () => ToldAtStart(f));
                Program.Part("contract battle-retreat 1: no retreat in the open", SwitchedOff);
                Program.Part("contract battle-attack 4: the wait in its answer", TheWait);
                Program.Part("contract battle-attack 5: my lieutenant", MyLieutenant);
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

        /// <summary>Numbers nobody would write by himself, so that each can be told from the others and from those that stand in the code.</summary>
        private static JObject Odd() => new JObject { ["idle_after"] = 211, ["idle_losses"] = 7, ["enough_men"] = 31, ["retreat_men"] = 83, ["nearer"] = 23, ["wait_most"] = 143, ["waits_most"] = 4, ["asks_again"] = 67 };
        private static JObject Usual() => new JObject { ["idle_after"] = 60, ["idle_losses"] = 2, ["enough_men"] = 25, ["retreat_men"] = 75, ["nearer"] = 20, ["wait_most"] = 60, ["waits_most"] = 1, ["asks_again"] = 60 };

        private const string Begins = "You are the attacker: your side came to fight, and the other side needn't come to you. Waiting takes no field.", OrRetreat = " You attack and try to take the field, or you retreat. ", OnlyAttack = " You attack and try to take the field. ";

        /// <summary>A battle in which it attacks: what it is told of the retreat is the same as without this unit (RetreatChecks).</summary>
        private sealed class Fight
        {
            public string What; public RetreatChecks.Case Case;
            public bool May => Case.Text == "may";
            public string Means => Begins + (May ? OrRetreat : OnlyAttack) + Case.Means;
            public string Text(string language, JObject attack) => RetreatChecks.Text(language, false, May, attack, Case.Text == "storm");
        }
        private static List<Fight> Fights() => RetreatChecks.All().Where(c => c.Side == "attacker" && c.Kind != null && c.Kind != "something else").Select(c => new Fight { What = c.What, Case = c }).ToList();

        // ---------------------------------------------------------------- the texts

        private static readonly (string What, bool Garrison, bool Retreat)[] Texts = { ("where it may retreat", false, true), ("to the death in the open", false, false), ("its own stormed walls", true, true) };
        private const string InAStorm = "in a storm it leads";
        private static string Text(string what, string language, bool garrison, bool retreat, JObject attack = null) => RetreatChecks.Text(language, garrison, retreat, attack, what == InAStorm);

        // Taken on Dec 30, 2026: what the agent read before this unit was built, and with it what the same night changed on purpose (the word of its realm's agent, losses(x), what a strike counts), compared sentence by sentence. Whoever changes one of these texts on purpose puts the new mark here, which the failed check names.
        private static readonly Dictionary<string, string> Marks = new Dictionary<string, string>
        {
            ["where it may retreat, English"] = "2651f077612d8ebedfccfeb9", ["where it may retreat, German"] = "2bd61cadf2024c265bac427a", ["to the death in the open, English"] = "9a1afa248d32ccbca84fae50", ["to the death in the open, German"] = "578269e9624d4e8249a4a879",
            ["its own stormed walls, English"] = "a59083338af675e992aff7c7", ["its own stormed walls, German"] = "723ea143c5da1364c7fca089"
        };

        private static void Without()
        {
            foreach (string language in new[] { "English", "German" })
                foreach (var (what, garrison, retreat) in Texts)
                {
                    string text = RetreatChecks.Text(language, garrison, retreat), mark = RetreatChecks.Mark(retreat && !garrison ? text : RetreatChecks.BeforeTheWiderRule(text)), of = what + ", " + language;
                    Check(mark == Marks[of], "contract battle-attack 5: " + of + ": without the attacker's part the text is word for word what it was. If it was changed on purpose, this mark takes the old one's place in this file: " + mark);
                    Check(!Part1(text).Any(), "contract battle-attack 5: " + of + ": and has no such part");
                }
        }

        private const string Head = "You are the attacker";
        /// <summary>The attacker's part of a text: from its first line to the next heading.</summary>
        private static string[] Part1(string text)
        {
            string[] all = RetreatChecks.Lines(text).Split('\n');
            int at = Array.FindIndex(all, l => l.Trim().TrimStart('#', ' ', '*').StartsWith(Head, StringComparison.Ordinal) && !l.TrimStart().StartsWith("- "));
            return at < 0 ? new string[0] : new[] { all[at] }.Concat(all.Skip(at + 1).TakeWhile(l => !l.StartsWith("#"))).ToArray();
        }
        private static bool Says(string part, params string[] words) => words.All(w => Regex.IsMatch(part, w, RegexOptions.IgnoreCase | RegexOptions.Singleline));
        private static bool Has(string part, int n) => Regex.IsMatch(part, @"(?<![\w.])" + n + @"(?![\w])");

        private static void ThePart()
        {
            foreach (string language in new[] { "English", "German" })
                foreach (var (what, garrison, retreat) in Texts.Where(t => !t.Garrison).Append((InAStorm, false, false)))
                {
                    string text = Text(what, language, garrison, retreat, Odd()), plain = Text(what, language, garrison, retreat), of = what + ", " + language;
                    string[] lines = Part1(text);
                    string part = string.Join("\n", lines);
                    Check(lines.Length > 1 && lines[0].Trim().TrimStart('#', ' ').TrimEnd('.', ':') == Head, "contract battle-attack 5: " + of + ": it has a part that begins with the line \"" + Head + "\" (" + (lines.FirstOrDefault() ?? "none") + ")");
                    if (lines.Length == 0) continue;
                    Check(Says(part, @"needn't come|need not come|doesn't have to come", @"takes no field"), "battle-attack.told: " + of + ": it reads that the other side needn't come, and that waiting takes no field");
                    var numbers = new List<(string, int)> { ("after how many seconds without an attack it is asked", 211), ("the share of my men that must be lost", 7), ("how many of its men an attack needs", 31), ("how much nearer a march must lead", 23), ("how long a wait may last", 143), ("how soon it is asked again", 67) };
                    if (retreat) numbers.Add(("how many of its men must be on a retreat", 83));
                    foreach (var (of1, n) in numbers) Check(Has(part, n), "contract battle-attack 5: " + of + ": it reads " + of1 + ", with the number of this battle, " + n);
                    Check(Has(part, 4) || Says(part, @"\bfour\b"), "contract battle-attack 5: " + of + ": and how many waits there are, 4");
                    Check(Says(part, "\"waits\"") && Regex.IsMatch(text, "\"waits\":\\s*\\{\\s*\"for\":[^}]*\"seconds\":"), "contract battle-attack 5: " + of + ": and the field for a wait; how it is written stands in the text, too (" + Words(RetreatChecks.Lines(text).Split('\n').Where(l => l.Contains("\"waits\""))) + ")");
                    Check(Sentences(part).Any(s => Says(s, @"\bmarch\w*\b|\bnearer\b", @"\b(counts?|uses?)\b", @"\bwaits?\b|\bone of (them|these)\b")), "battle-attack.march-is-wait: " + of + ": and that an answer which only marches nearer counts as a wait (" + Words(Sentences(part).Where(s => Regex.IsMatch(s, @"\bmarch|\bnearer", RegexOptions.IgnoreCase))) + ")");
                    Check(Says(part, @"\b(the game's own AI|the game's AI)\b"), "battle-attack.handed-over: " + of + ": and that the game's own AI takes the army over, from the start");
                    Check(Says(part, "\\bcontact\\b", "\"charge\"|\\bcharge", "\"advance\"|\\badvance", "\"storm\"|\\bstorm"), "battle-attack.under-way: " + of + ": and what counts as an attack");
                    Match advice = Regex.Match(part, @"\b(should|ought to|better to|best to|avoid|beware|make sure|wise|advisable|it pays|recommend\w*)\b", RegexOptions.IgnoreCase);
                    Check(!advice.Success, "battle-attack.told: " + of + ": facts and the rule, no advice (" + (advice.Success ? advice.Value : "no word of it") + ")");
                    if (retreat) Check(Says(part, @"\bretreat"), "battle-attack.asked: " + of + ": it is asked for an attack or a retreat");
                    else
                    {
                        string[] offers = RetreatChecks.Offers(text);
                        Check(offers.Length == 0, "battle-retreat.none-there: " + of + ": nothing in the text offers a retreat (" + Words(offers.Select(Short)) + ")");
                        string[] bare = Sentences(part).Where(s => Regex.IsMatch(s, @"\bretreat", RegexOptions.IgnoreCase) && !Regex.IsMatch(s, @"\bno\b[^.]*\bretreat|isn't|not\b", RegexOptions.IgnoreCase)).ToArray();
                        Check(bare.Length == 0, "battle-attack.asked: " + of + ": and its part doesn't speak of one as if there were one (" + Words(bare.Select(Short)) + ")");
                    }
                    string gap = Regex.Match(text, @"\{\{[^{}""]+\}\}").Value;
                    Check(gap.Length == 0, "contract battle-attack 5: " + of + ": no gap is left unfilled (" + gap + ")");
                    string[] lost = Sentences(RetreatChecks.Lines(plain)).Except(Sentences(RetreatChecks.Lines(text))).ToArray();
                    Check(lost.Length == 0, "contract battle-attack 5: " + of + ": all that it reads without the part it reads with it, too (" + Words(lost.Select(Short)) + ")");
                    string usual = string.Join("\n", Part1(Text(what, language, garrison, retreat, Usual())));
                    Check(usual != part && Has(usual, 60) && !Has(usual, 211) && !Has(usual, 143), "contract battle-attack 5: " + of + ": other numbers give another text");

                    // standing back until I come, and how many waits there are, word for word
                    const string Luring = "Pulling back and standing until they come counts as standing idle, not as preparing an attack.";
                    int at = Array.FindIndex(lines, l => l.Contains(Luring)), one = Array.FindIndex(lines, l => l.TrimStart().StartsWith("- ", StringComparison.Ordinal));
                    Check(Regex.Matches(part, Regex.Escape(Luring)).Count == 1, "battle-attack.luring-idle: " + of + ": it reads, once and word for word, that standing back until they come is standing idle (" + Words(Sentences(part).Where(s => s.Contains("ulling back")).Select(Short)) + ")");
                    Check(at > 0 && (one < 0 || at == one || at == one + 1), "contract battle-attack: " + of + ": right after the part's first point (line " + at + ", the first point in line " + one + ")");
                    Check(part.Contains("There can be 4 such waits until you attack again, ") && usual.Contains("There can be one such wait until you attack again, ") && !usual.Contains("such waits"), "contract battle-attack: " + of + ": four waits, or one, each in its own words (" + Words(Sentences(usual).Where(s => s.Contains("such wait")).Select(Short)) + ")");
                }
        }

        // ---------------------------------------------------------------- who gets it

        private static JObject Wakes(RetreatChecks.Case c, int n, string kind, JObject attack, bool? open = null)
        {
            JObject g = Ground(null);
            g["siege"] = c.Siege;
            JObject w = kind == "event" ? Event(n) : Wake(n, kind, g);
            if (w["about"] is JObject about) { c.In(about); about["attack"] = attack; if (open != null) about["open_retreat"] = open; }
            return w;
        }
        private static string Given(Talking t) { string file = Path.Combine(t.Folder, "instructions.md"); return File.Exists(file) ? File.ReadAllText(file) : null; }
        private static bool Same(string a, string b) => a != null && b != null && RetreatChecks.Lines(a) == RetreatChecks.Lines(b);
        private static string Which(string text) => text == null ? "none" : (Part1(text).Any() ? "with" : "without") + " the attacker's part, " + (RetreatChecks.Offers(text).Any() ? "it offers a retreat" : "it offers none") + ", " + text.Length + " characters";

        private static void WhoGetsIt()
        {
            MethodInfo by = typeof(Role).GetMethods(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).FirstOrDefault(m => m.Name == "Instructions" && m.GetParameters().Length == 2 && m.GetParameters()[1].ParameterType == typeof(Battle));
            foreach (Fight f in Fights())
                foreach (JObject attack in new[] { Odd(), null })
                {
                    string how = attack == null ? "and nothing is asked (battle_attack is off, or an older module)" : "with this battle's numbers";
                    using var t = new Talking("enemy");
                    t.Ask(Wakes(f.Case, 1, "opening", attack));
                    Check(Same(Given(t), f.Text("English", attack)), "battle-attack.told: " + f.What + ", " + how + ": the agent is given " + (attack == null ? "the text it always had there" : "the attacker's text") + " (" + Which(Given(t)) + ")");
                    if (by == null) continue;
                    var b = new Battle(New("asked"));
                    b.Take(1, Wakes(f.Case, 1, "opening", attack));
                    foreach (string language in new[] { "English", "German" })
                        Check(Same((string)by.Invoke(Role.Enemy, new object[] { language, b }), f.Text(language, attack)), "contract battle-attack 5: asked for this battle its role gives that text, " + f.What + ", " + how + ", " + language);
                }
        }

        private static void ToldAtStart(Fight f)
        {
            using (var t = new Talking("enemy"))
            {
                string one = t.Ask(Wakes(f.Case, 1, "opening", Odd())), two = t.Ask(Wakes(f.Case, 2, "field", Odd())), three = t.Ask(Wakes(f.Case, 3, "event", Odd()));
                Check(RetreatChecks.Wrong(one, f.Means) == null, "battle-attack.told: " + f.What + ": as the battle opens it is told that it is the attacker, and what it does (" + RetreatChecks.Fine(one, f.Means) + ")");
                Check(!two.Contains(Begins) && !three.Contains(Begins), "battle-attack.told: " + f.What + ": and in no later message of that conversation");
                t.Tokens = 190000;
                t.Ask(Wakes(f.Case, 4, "event", Odd()));
                t.Tokens = 5000;
                string anew = t.Ask(Wakes(f.Case, 5, "event", Odd()));
                Check(anew.Contains("THE BATTLE\n") && RetreatChecks.Wrong(anew, f.Means) == null, "battle-attack.told: " + f.What + ": a conversation that begins later is told, too (" + RetreatChecks.Fine(anew, f.Means) + ")");
                Check(Same(Given(t), f.Text("English", Odd())), "battle-attack.told: " + f.What + ": and has the attacker's text (" + Which(Given(t)) + ")");
            }
            using (var t = new Talking("enemy"))
            {
                string one = t.Ask(Wakes(f.Case, 1, "fight", Odd()));
                Check(RetreatChecks.Wrong(one, f.Means) == null, "battle-attack.told: " + f.What + ": the first message comes only with the fight: it has it (" + RetreatChecks.Fine(one, f.Means) + ")");
            }
            using (var t = new Talking("enemy"))
            {
                string one = t.Ask(Wakes(f.Case, 1, "opening", null));
                Check(RetreatChecks.Wrong(one, f.Case.Means) == null, "contract battle-attack 5: " + f.What + ", and battle_attack is off: only what stood there before (" + RetreatChecks.Fine(one, f.Case.Means) + ")");
            }
        }

        // ---------------------------------------------------------------- the switch, the wait, my lieutenant

        private static void SwitchedOff()
        {
            RetreatChecks.Case death = RetreatChecks.Cases().First(c => c.What == "in the open, it defends"), storm = RetreatChecks.Cases()[0];
            foreach (Fight f in Fights().Where(f => f.May && !f.Case.Siege))
                foreach (JObject attack in new[] { null, Odd() })
                {
                    using var t = new Talking("enemy");
                    string one = t.Ask(Wakes(f.Case, 1, "opening", attack, false)), want = (attack == null ? "" : Begins + OnlyAttack) + death.Means + (f.Case.Kind == "battle at a siege camp" ? " If the siege there is yours, it is over then." : "");
                    Check(RetreatChecks.Wrong(one, want) == null, "battle-retreat.every-battle: about.open_retreat is false: " + f.What + ": it is told of a fight to the death (" + RetreatChecks.Fine(one, want) + ")");
                    Check(Same(Given(t), RetreatChecks.Text("English", false, false, attack)), "contract battle-retreat 1: " + f.What + ": and its text offers no retreat (" + Which(Given(t)) + ")");
                }
            using (var t = new Talking("enemy"))
            {
                string one = t.Ask(Wakes(storm, 1, "opening", null, true));
                Check(Same(Given(t), RetreatChecks.Text("English", false, false, null, true)), "contract battle-retreat 1: and has the stormer's text (" + Which(Given(t)) + ")");
                Check(RetreatChecks.Wrong(one, storm.Means) == null, "contract battle-retreat 1: a storm has no retreat either where a check allows one in the open: it is told the same (" + RetreatChecks.Fine(one, storm.Means) + ")");
            }
            using (var t = new Talking("enemy"))
            {
                Fight f = Fights().First(x => x.Case.Kind == "field battle" && x.May);
                string one = t.Ask(Wakes(f.Case, 1, "opening", null, true));
                Check(RetreatChecks.Wrong(one, f.Case.Means) == null, "battle-retreat.lies-still: where a check allows one it is told of it (" + RetreatChecks.Fine(one, f.Case.Means) + ")");
            }
        }

        private static void TheWait()
        {
            Fight f = Fights().First(x => x.Case.Kind == "field battle");
            foreach (var (what, waits, orders) in new[] { ("beside an order", "{\"for\": \"the new men & Mûmak's\", \"seconds\": 120}", "\"orders\": [{\"formation\": \"infantry\", \"do\": \"stop\"}], "), ("alone", "{\"for\": \"the ram\", \"seconds\": 45}", "") })
            {
                using var t = new Talking("enemy") { Reply = m => "{\"wake\": 1, " + orders + "\"waits\": " + waits + ", \"note\": \"n\"}" };
                t.Ask(Wakes(f.Case, 1, "fight", Odd()));
                string file = Path.Combine(t.Folder, "answer-001.json");
                JObject answer = File.Exists(file) ? JObject.Parse(File.ReadAllText(file)) : null;
                Check((bool?)answer?["ok"] == true && JToken.DeepEquals(answer["answer"]?["waits"], JObject.Parse(waits)), "contract battle-attack 4: a wait in its answer, " + what + ", goes to the game as it stands (" + (answer?["answer"]?["waits"]?.ToString(Newtonsoft.Json.Formatting.None) ?? "nothing of it") + ")");
            }
        }

        private static void MyLieutenant()
        {
            string text = Role.For("lieutenant").Instructions("English");
            Check(!Part1(text).Any() && !text.Contains("\"waits\""), "contract battle-attack: my lieutenant's instructions have no such part");
            foreach (Fight f in Fights())
            {
                using var t = new Talking("lieutenant") { Reply = m => "{\"say\": \"yes\"}" };
                JObject w = Mine(1, Ground(null));
                if (w["about"] is JObject about) { f.Case.In(about); about["attack"] = Odd(); }
                string one = t.Ask(w);
                Check(Same(Given(t), text) && !one.Contains("You are the attacker") && !one.Contains("Waiting takes no field"), "contract battle-attack: " + f.What + ", on my side: he is told nothing of it");
            }
        }
    }
}
