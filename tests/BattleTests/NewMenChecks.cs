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
    /// The battle room's half of battle-new-men (ontology/contracts/battle-new-men.md): what the enemy's commander and my lieutenant read of how new men come into this very battle, in their instructions and in their
    /// messages, in the old way and in the new one, and what the other side's formations have lost. Written from the contract and the entries alone, without seeing the code; each check begins with the id of the entry it
    /// tests, or with "contract". The sentences stand here as the contract has them; the texts as they were are held by marks and by the three lines that may change.
    /// </summary>
    internal static class NewMenChecks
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
                Program.Part("contract battle-new-men 2: the texts of the old way", OldTexts);
                Program.Part("battle-talk.new-men-told: the enemy commander's text", ItsText);
                Program.Part("battle-talk.new-men-told: my lieutenant's text", MineText);
                foreach (string side in new[] { "enemy", "lieutenant" })
                {
                    Program.Part("battle-talk.new-men-way: who gets which, " + side, () => WhoGetsWhich(side));
                    Program.Part("battle-talk.new-men-way: it stays for the battle, " + side, () => StaysForTheBattle(side));
                    Program.Part("contract battle-new-men 2: the messages of the old way, " + side, () => OldMessages(side));
                    Program.Part("battle-talk.their-losses: the messages of the new way, " + side, () => NewMessages(side));
                    Program.Part("battle-talk.where-new-men: " + side, () => WhereTheyArrive(side));
                }
                Program.Part("contract battle-new-men: the checks notice it", TheyNotice);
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

        // ---------------------------------------------------------------- the texts

        /// <summary>Room.Instructions, asked by the names of its parameters; null when it can't be asked so.</summary>
        private static string Text(string language, bool garrison, bool retreat, bool? newMen = null, JObject attack = null, bool storm = false)
        {
            foreach (MethodInfo m in typeof(Room).GetMethods(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public).Where(x => x.Name == "Instructions" && x.GetParameters().FirstOrDefault()?.ParameterType == typeof(string)))
            {
                ParameterInfo[] p = m.GetParameters();
                if (newMen != null && p.All(q => q.Name != "newMen") || attack != null && p.All(q => q.ParameterType != typeof(JObject)) || p.All(q => q.Name != "retreat") || storm && p.All(q => q.Name != "storm")) continue;
                return (string)m.Invoke(null, p.Select((q, i) => i == 0 ? language : q.Name == "garrison" ? garrison : q.Name == "retreat" ? retreat : q.Name == "newMen" ? newMen ?? false : q.Name == "storm" ? storm : q.ParameterType == typeof(JObject) ? attack : q.DefaultValue).ToArray());
            }
            return null;
        }
        private static readonly MethodInfo By = typeof(Role).GetMethods(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).FirstOrDefault(m => m.Name == "Instructions" && m.GetParameters().Length == 2 && m.GetParameters()[1].ParameterType == typeof(Battle));
        private static string By1(Role role, string language, Battle b) => By == null ? null : (string)By.Invoke(role, new object[] { language, b });

        /// <summary>A battle as its opening tells of it; way: about.new_men, not there at all when it is "missing".</summary>
        private static Battle Told(RetreatChecks.Case c, JToken way, bool missing = false)
        {
            JObject w = Wake(1, "opening", null);
            c.In((JObject)w["about"]);
            if (!missing) w["about"]["new_men"] = way;
            var b = new Battle(New("asked"));
            b.Take(1, w);
            return b;
        }
        private static RetreatChecks.Case Case(string text) => RetreatChecks.Cases().First(c => c.Text == text && c.Kind != null);

        private static readonly (string What, bool Garrison, bool Retreat, string Text)[] Texts = { ("where it may retreat", false, true, "may"), ("its own stormed walls", true, true, "walls"), ("to the death in the open", false, false, "open") };

        // The lines that may read otherwise now, as they were on Dec 30, 2026, on my main version, before this unit was built.
        private const string
            Functions = "- Functions; x is a formation, yours or theirs: men(x), speed(x), ahead(x), beside(x), kind(x), gone(x) (also true for none), distance(x) (block to block), coming(x) (metres a second by which x comes nearer), nearest_of(kind), near(x, metres) (the place on this formation's side of x, so far from it), not_behind(place, metres) (the place, moved ahead to that line if it lies behind it), min(a, b), max(a, b), abs(a).",
            Beaten = "  - beaten: 0.5 (0 to 0.95) the share of the men it had at the start at which the target counts as beaten",
            BeatenNow = "  - beaten: 0.5 (0 to 0.95) the share of the men it had at the start at which the target counts as beaten, counted by the men it has lost, not by those who have joined it",
            Tell = "- A condition in \"tell\" is written like the \"if\" of a written order, but has no formation of its own, so each function names whom it asks: distance('their cavalry', 'archers') < 120 (names in single quotes, 400 characters at most). Names in it: battle_seconds, seconds (since I asked), enemies, general_there, and the kinds infantry, archers, cavalry, horse_archers. In a siege also what the part about its orders names. Functions: men(f), had(f), fallen(f), fled(f), arrows(f), morale(f), running(f), speed(f), ahead(f), beside(f), kind(f), gone(f), in_contact(f), distance(a, b), coming(a, b) (how fast a comes towards b), nearest(f) (the name of the enemy's formation nearest to f), min, max, abs. It is told once, when it comes true.";
        private static bool IsFunctions(string l) => l.StartsWith("- Functions; x is a formation");
        private static bool IsBeaten(string l) => l.StartsWith("  - beaten:");
        private static bool IsTell(string l) => l.StartsWith("- A condition in \"tell\"");
        private static bool MayChange(string l) => IsFunctions(l) || IsBeaten(l) || IsTell(l);

        // Marks of all the other lines, taken on Dec 30, 2026, from what the two read on my main version before this unit was built; the commander's anew in the same night, when the word of its realm's agent came in, and nothing else (compared sentence by sentence). Whoever changes one of these texts on purpose puts the new mark here, which the failed check names.
        private static readonly Dictionary<string, string> Marks = new Dictionary<string, string>
        {
            ["where it may retreat, English"] = "76fa9970684567467a4f34b0", ["where it may retreat, German"] = "2931621697707c746bf0cc52", ["its own stormed walls, English"] = "aceef3781f02a58fbd2773b3", ["its own stormed walls, German"] = "a78cc4bc3215d782d367f387", ["to the death in the open, English"] = "126801155426dd30dfa2416a", ["to the death in the open, German"] = "897e0ad1b1b17a6ae3cc6060",
            ["my lieutenant, English"] = "78d557b982ebb32a723f391f", ["my lieutenant, German"] = "914b3311f68c1c7cd717406e", ["messages, enemy"] = "407b01766be18e88d5b9ba36", ["messages, lieutenant"] = "1d163bbd619fcb0341503cc5"
        };
        private const string NewMark = ". If it was changed on purpose, this mark takes the old one's place in this file: ";

        private static string[] Split(string text) => RetreatChecks.Lines(text).Split('\n');
        private static string Rest(string text) => string.Join("\n", Split(text).Where(l => !MayChange(l)));

        /// <summary>What was put into a line, when nothing else was done to it; null when something was.</summary>
        private static string PutIn(string old, string now)
        {
            if (now == null || now.Length <= old.Length) return null;
            int a = 0, b = 0;
            while (a < old.Length && old[a] == now[a]) a++;
            while (b < old.Length && old[old.Length - 1 - b] == now[now.Length - 1 - b]) b++;
            return a + b < old.Length ? null : now.Substring(Math.Max(0, old.Length - b), now.Length - old.Length);
        }

        /// <summary>A text of the old way: word for word what it was, but for losses(x) and the strike's setting.</summary>
        private static void Old(string text, string of, bool mine)
        {
            if (!mine && !of.StartsWith("where it may")) text = RetreatChecks.BeforeTheWiderRule(text);
            Check(text != null && RetreatChecks.Mark(Rest(text)) == Marks[of], "battle-talk.new-men-way: the old way, " + of + ": every line but those of the functions and of the strike is word for word what it was" + NewMark + RetreatChecks.Mark(Rest(text)));
            string[] f = Split(text).Where(IsFunctions).ToArray(), b = Split(text).Where(IsBeaten).ToArray(), t = Split(text).Where(IsTell).ToArray();
            string put = f.Length == 1 ? PutIn(Functions, f[0]) : null;
            Check(put != null && put.Contains("losses("), "contract battle-new-men 3: the old way, " + of + ": the line on the functions names losses(x), and is otherwise word for word what it was (put in: " + (put ?? "nothing, or more was changed: " + Words(f)) + ")");
            Check(b.Length == 1 && b[0].TrimEnd().TrimEnd('.') == BeatenNow, "battle-written.strike-beaten: the old way, " + of + ": the strike's setting reads as the contract has it, the rest of the line as before (" + Words(b) + ")");
            if (!mine) { Check(t.Length == 0, "contract battle-new-men 3: the old way, " + of + ": it still has nothing of \"tell\""); return; }
            put = t.Length == 1 ? PutIn(Tell, t[0]) : null;
            Check(put != null && put.Contains("losses("), "battle-written.lost-of-theirs: the old way, " + of + ": among the functions of \"tell\" losses is named, too, and the line is otherwise word for word what it was (put in: " + (put ?? "nothing, or more was changed: " + Words(t.Select(l => l.Substring(Math.Max(0, l.IndexOf("Functions:", StringComparison.Ordinal)))))) + ")");
        }

        private static void OldTexts()
        {
            Role mine = Role.For("lieutenant");
            foreach (string language in new[] { "English", "German" })
            {
                foreach (var (what, garrison, retreat, _) in Texts)
                {
                    string of = what + ", " + language, text = RetreatChecks.Text(language, garrison, retreat);
                    Old(text, of, false);
                    Check(text != null && Text(language, garrison, retreat, false) == text, "contract battle-new-men 2: " + of + ": without a word on it, it is the old way");
                }
                Old(mine.Instructions(language), "my lieutenant, " + language, true);
            }
        }

        // ---------------------------------------------------------------- the new way

        private const string
            Takes = "- A man who arrives during the battle takes the place of one who fell or ran off, in that man's formation and by his kind: foot, archer, rider or horse archer. So each formation is filled up again as long as men of its kind are still to come. When none of that kind are left, it shrinks, and the next man joins a formation of his own kind, which can grow by it. When you move men to another formation, their open places go with them. A formation that has lost its last man is gone; its open places go to the nearest one of its kind. When none of that kind is left, fewer than ten of its new men join the nearest of their kin (foot and archers, riders and horse archers); ten or more form up anew behind the nearest formation of their side, as a new formation without an order, and you are woken. Only when nobody of a side stands on the field any more, or no defender inside the walls, do its next men come where the army, or the castle, had its place at the start.",
            Nobody = " One on a \"retreat\" gets nobody.",
            Stacks = "- A man who joins a formation follows its order at once. New men come in stacks of up to about 40, some seconds after the others fell, close behind the last rank of their formation, wherever it stands by then. In a storm that holds for the defenders alone, and never outside the ground they still hold. The stormers' new men always come at their siege camp and walk to their formation; they count as its men while they are still on their way.",
            Hardly = "- While new men come, a formation hardly sinks however many it loses: men(x) shows who stands there, losses(x) who is gone.",
            Fixed = "New men arrive at places the map fixes.", InAStorm = "The defenders' new men come behind their formation, the stormers' at the siege camp.";

        /// <summary>What my lieutenant is told that he sees of the enemy. The contract doesn't name this line; battle-lieutenant.sees-their-losses makes it say more in the new way.</summary>
        private const string OfThem = "- Of the enemy you know what I can see:";

        /// <summary>The text of the new way made of the old one, as the contract says.</summary>
        private static string Made(string old, bool mine, bool retreat)
        {
            var made = new List<string>();
            foreach (string l in Split(old))
            {
                if (!mine && (l.StartsWith("- A man who joins a formation follows its order at once. New men come") || l.StartsWith("- New men come in a trickle"))) continue;
                if (!mine && l.StartsWith("- Men who arrive during the battle join")) { made.Add(Takes + (retreat ? Nobody : "")); made.Add(Stacks); continue; }
                if (mine && l.StartsWith("- They join a formation that holds their kind")) { made.Add(Takes.Replace("When you move men", "When I or you move men").Replace(", and you are woken", "") + Nobody); made.Add(Stacks); continue; }
                string now = l.Replace(Fixed, InAStorm);
                if (mine && l.StartsWith(OfThem)) now = now.Replace("kind and men, its place", "kind and men, how many it has lost, its place");
                if (mine) now = Regex.Replace(now, @" New men come in a trickle,.*once the first have come\.", "");
                made.Add(now);
                if (IsFunctions(l)) made.Add(Hardly);
            }
            return string.Join("\n", made);
        }

        private static readonly (string What, string Pattern)[] OfTheOldWay =
        {
            ("a trickle", @"\btrickle"), ("eight a second", @"\beight a second|\ba second for each side"), ("one place on the field", @"onto the field at one place|at one place, which"), ("a place the message names", "names once the first have come"), ("places the map fixes", "places the map fixes"),
            ("a small formation near the start", @"rather a small one"), ("an empty formation that is filled", "fill an empty one"), ("archers split off who get nobody", "may get no new men"), ("whom they join", "join a formation that holds their kind")
        };

        /// <summary>A text of the new way: every sentence of the contract, nothing of the old way, and nothing else touched.</summary>
        private static void New1(string text, string old, string of, bool mine, bool retreat)
        {
            Check(text != null, "contract battle-new-men 2: " + of + ": there is a text of the new way");
            if (text == null || old == null) return;
            string[] lines = Split(text).Select(l => l.TrimEnd()).ToArray();
            string takes = mine ? Takes.Replace("When you move men", "When I or you move men").Replace(", and you are woken", "") : Takes;
            string first = lines.FirstOrDefault(l => l.StartsWith("- A man who arrives during the battle")), second = lines.FirstOrDefault(l => l.StartsWith("- A man who joins a formation"));
            Check(first != null && first.StartsWith(takes), "battle-talk.new-men-told: " + of + ": a new man takes the place of one who fell, by his kind; what becomes of open places (" + (first ?? "no such point") + ")");
            Check(first != null && first.EndsWith(Nobody.Trim()) == retreat && Regex.IsMatch(first, "retreat") == retreat, "battle-talk.new-men-told: " + of + ": " + (retreat ? "one that retreats gets nobody" : "where there is no retreat, no word of one") + " (" + (first == null ? "no such point" : first.Substring(Math.Max(0, first.Length - 90))) + ")");
            Check(second == Stacks, "battle-talk.new-men-told: " + of + ": they come in stacks behind their formation, a stormer's at the siege camp (" + (second ?? "no such point") + ")");
            Check(lines.Count(l => l.Contains(InAStorm)) == 1, "battle-talk.new-men-told: " + of + ": the part on sieges says where either side's new men come (" + Words(lines.Where(l => l.StartsWith("- Everyone fights on foot"))) + ")");
            int at = Array.FindIndex(lines, IsFunctions);
            Check(at >= 0 && at + 1 < lines.Length && lines[at + 1] == Hardly, "contract battle-new-men 2: " + of + ": below the line on the functions it reads that a formation hardly sinks (" + (at < 0 ? "no such line" : lines[Math.Min(at + 1, lines.Length - 1)]) + ")");
            foreach (var (what, pattern) in OfTheOldWay)
            {
                string left = lines.FirstOrDefault(l => Regex.IsMatch(l, pattern, RegexOptions.IgnoreCase));
                Check(left == null, "battle-talk.new-men-told: " + of + ": nothing is left of the old way: " + what + " (" + (left ?? "nothing") + ")");
            }
            string gap = Regex.Match(text, @"\{\{[^{}""]+\}\}").Value;
            Check(gap.Length == 0, "contract battle-new-men 2: " + of + ": no gap is left unfilled (" + gap + ")");
            string[] want = Split(Made(old, mine, retreat)).Select(l => l.TrimEnd()).ToArray(), more = lines.Except(want).ToArray(), less = want.Except(lines).ToArray();
            Check(string.Join("\n", want).Trim() == string.Join("\n", lines).Trim(), "contract battle-new-men 2: " + of + ": and all the rest is the text of the old way, line for line (more: " + Words(more.Select(Short)) + "; lacking: " + Words(less.Select(Short)) + ")");
        }

        private static JObject Asks() => new JObject { ["idle_after"] = 211, ["idle_losses"] = 7, ["enough_men"] = 31, ["retreat_men"] = 83, ["nearer"] = 23, ["wait_most"] = 143, ["waits_most"] = 4, ["asks_again"] = 67 };

        private static void ItsText()
        {
            foreach (string language in new[] { "English", "German" })
                foreach (var (what, garrison, retreat, _) in Texts)
                    foreach (JObject attack in garrison ? new JObject[] { null } : new[] { null, Asks() })
                    {
                        string of = what + (attack == null ? "" : ", and it is the attacker") + ", " + language, old = Text(language, garrison, retreat, null, attack);
                        if (attack != null && old == null) { Check(false, "contract battle-new-men 2: " + of + ": there is such a text at all"); continue; }
                        New1(Text(language, garrison, retreat, true, attack), old, of, false, retreat && !garrison);
                    }
            foreach (string language in new[] { "English", "German" })
                foreach (JObject attack in new[] { null, Asks() })
                    New1(Text(language, false, false, true, attack, true), Text(language, false, false, null, attack, true), "a storm it leads" + (attack == null ? "" : ", and it is the attacker") + ", " + language, false, false);
        }

        private static void MineText()
        {
            Role mine = Role.For("lieutenant");
            Check(By != null, "contract battle-new-men 2: a role chooses its text by the battle");
            foreach (string language in new[] { "English", "German" })
                foreach (RetreatChecks.Case c in new[] { Case("open"), Case("may"), Case("walls") })
                    New1(By1(mine, language, Told(c, "behind")), mine.Instructions(language), "my lieutenant, " + c.What + ", " + language, true, true);
        }

        // ---------------------------------------------------------------- who gets which

        private static string Given(Talking t) { string file = Path.Combine(t.Folder, "instructions.md"); return File.Exists(file) ? File.ReadAllText(file) : null; }
        private static string Lines(string text) => text == null ? null : string.Join("\n", Split(text).Select(l => l.TrimEnd())).Trim();
        private static bool NewWay(string text) => text != null && text.Contains("- A man who arrives during the battle takes the place");
        private static string Which(string text) => text == null ? "none" : (NewWay(text) ? "the new way's" : "the old way's") + ", " + text.Length + " characters";

        /// <summary>The text this side has to be given in this battle.</summary>
        private static string Wanted(string side, RetreatChecks.Case c, bool behind, string language = "English")
        {
            if (side == "lieutenant") { string old = Role.For("lieutenant").Instructions(language); return behind ? Made(old, true, true) : old; }
            string was = c.Text == "may" ? RetreatChecks.Text(language, false, true) : c.Text == "walls" ? RetreatChecks.Text(language, true) : RetreatChecks.Text(language, false, false, null, c.Text == "storm");
            return behind ? Made(was, false, c.Text == "may") : was;
        }

        private const string Missing = "it is left out";
        /// <summary>A wake of this kind of battle, with that word on the new men.</summary>
        private static JObject A(RetreatChecks.Case c, string side, int n, string kind, JToken way, bool missing = false)
        {
            JObject g = Ground(null);
            g["siege"] = c.Siege;
            JObject w = side == "enemy" ? kind == "event" ? Event(n) : Wake(n, kind, g) : kind == "opening" ? Wake(n, kind, null) : Mine(n, g);
            if (side == "lieutenant" && kind == "opening") w["war"] = "the war stands well";
            if (side == "lieutenant" && kind == "event") w.Remove("about");
            if (w["about"] is JObject about) { c.In(about); if (!missing) about["new_men"] = way; }
            return w;
        }
        private static Talking Talks(string side) => new Talking(side) { Reply = m => side == "enemy" ? null : "{\"say\": \"yes\", \"note\": \"n\"}" };

        private static void WhoGetsWhich(string side)
        {
            Role role = side == "enemy" ? Role.Enemy : Role.For(side);
            foreach (RetreatChecks.Case c in RetreatChecks.All())
                foreach (var (what, way, missing) in new (string, JToken, bool)[] { ("behind", "behind", false), (Missing, null, true), ("it is null", JValue.CreateNull(), false) })
                {
                    bool behind = what == "behind";
                    string so = side + ", " + c.What + ", new_men: " + what;
                    using (Talking t = Talks(side))
                    {
                        t.Ask(A(c, side, 1, "opening", way, missing));
                        if (side == "lieutenant" && Given(t) == null) t.Ask(A(c, side, 2, "words", way, missing));
                        Check(Lines(Given(t)) == Lines(Wanted(side, c, behind)), "battle-talk.new-men-way: " + so + ": as the battle opens it is given the text of the " + (behind ? "new" : "old") + " way (" + Which(Given(t)) + ")");
                    }
                    Battle b = Told(c, way, missing);
                    PropertyInfo p = typeof(Battle).GetProperty("NewMenBehind", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    FieldInfo f = typeof(Battle).GetField("NewMenBehind", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    object says = p?.GetValue(b) ?? f?.GetValue(b);
                    Check(says is bool yes && yes == behind, "contract battle-new-men 2: " + so + ": Battle.NewMenBehind is " + behind + " (" + (says ?? "not there") + ")");
                    foreach (string language in new[] { "English", "German" })
                        Check(Lines(By1(role, language, b)) == Lines(Wanted(side, c, behind, language)), "contract battle-new-men 2: " + so + ", " + language + ": asked for this battle its role gives that text (" + Which(By1(role, language, b)) + ")");
                }
        }

        /// <summary>The word stands in the opening alone, or in the first message that comes; it holds for the whole battle, and not for the next.</summary>
        private static void StaysForTheBattle(string side)
        {
            RetreatChecks.Case c = Case("open");
            using (Talking t = Talks(side))
            {
                t.Ask(A(c, side, 1, "fight", "behind"));
                Check(Lines(Given(t)) == Lines(Wanted(side, c, true)), "battle-talk.new-men-way: " + side + ": the opening was lost, and the first message tells of it: the text of the new way (" + Which(Given(t)) + ")");
            }
            using (Talking t = Talks(side))
            {
                t.Ask(A(c, side, 1, "opening", "behind"));
                t.Ask(A(c, side, 2, "event", null, true));
                t.Tokens = 190000;
                t.Ask(A(c, side, 3, "event", null, true));
                t.Tokens = 5000;
                t.Ask(A(c, side, 4, "event", null, true));
                Check(Lines(Given(t)) == Lines(Wanted(side, c, true)), "battle-talk.new-men-way: " + side + ": a conversation that begins anew in the battle has the same way (" + Which(Given(t)) + ")");
                t.Start();
                t.Tokens = 190000;
                t.Ask(A(c, side, 5, "event", null, true));
                t.Tokens = 5000;
                t.Ask(A(c, side, 6, "event", null, true));
                Check(Lines(Given(t)) == Lines(Wanted(side, c, true)), "battle-talk.new-men-way: " + side + ": also after the program was closed and started again (" + Which(Given(t)) + ")");
                t.Battle = "20260101-120000";
                t.Ask(A(c, side, 1, "opening", null, true));
                t.Ask(A(c, side, 2, "field", null, true));
                Check(Lines(Given(t)) == Lines(Wanted(side, c, false)), "battle-talk.new-men-way: " + side + ": the next battle has it switched off: the text of the old way there (" + Which(Given(t)) + ")");
            }
            using (Talking t = Talks(side))
            {
                t.Ask(A(c, side, 1, "opening", null, true));
                t.Ask(A(c, side, 2, "field", null, true));
                t.Battle = "20260101-120000";
                t.Ask(A(c, side, 1, "opening", "behind"));
                t.Ask(A(c, side, 2, "field", "behind"));
                Check(Lines(Given(t)) == Lines(Wanted(side, c, true)), "battle-talk.new-men-way: " + side + ": and the other way round (" + Which(Given(t)) + ")");
            }
        }

        // ---------------------------------------------------------------- the messages

        private const string Theirs = "THEIR FORMATIONS", Own = "YOUR FORMATIONS", LostSoFar = "lost so far";
        private const int InfantryLost = 1409, ArchersLost = 643;

        /// <summary>One siege with a number for each thing, told in three messages; of: whether this side storms.</summary>
        private static List<string> Said(string side, string of, bool behind, bool losses, bool arrive = true, Action<JObject> change = null)
        {
            using Talking t = Talks(side);
            JObject one = Siege();
            one["about"]["side"] = of; one["about"]["kind"] = "storm of a castle or town";
            if (behind) one["about"]["new_men"] = "behind";
            if (side == "lieutenant") { one["kind"] = "words"; one["asks"] = "answer"; one["said"] = "what do you see"; one["level"] = "orders"; one["fight"] = true; one["given"] = new JArray("archers", "infantry"); }
            var said = new List<string>();
            for (int n = 1; n <= 3; n++)
            {
                JObject w = (JObject)one.DeepClone();
                w["n"] = n;
                w["t"] = 10.0 * n;
                if (n > 1) { w.Remove("about"); w["changes"] = new JArray(); if (side == "enemy") w["kind"] = "event"; }
                if (losses) { w["moment"]["theirs"][0]["losses"] = InfantryLost; w["moment"]["theirs"][1]["losses"] = ArchersLost; w["moment"]["own"][0]["losses"] = 268; w["moment"]["own"][1]["losses"] = 378; }
                if (!arrive) { ((JObject)w["moment"]).Remove("new_men_at"); w["changes"] = new JArray(((JArray)w["changes"]).Where(l => !((string)l).Contains("arrive at"))); }
                change?.Invoke(w);
                said.Add(RetreatChecks.Lines(t.Ask(w)));
            }
            return said;
        }
        private static string Joined(IEnumerable<string> messages) => string.Join("\n=====\n", messages);
        private static string First(string a, string b)
        {
            string[] x = Split(a), y = Split(b);
            int i = Enumerable.Range(0, Math.Max(x.Length, y.Length)).FirstOrDefault(k => k >= x.Length || k >= y.Length || x[k] != y[k]);
            return a == b ? "the same" : "line " + (i + 1) + ": " + Short(i < x.Length ? x[i] : "none") + " / " + Short(i < y.Length ? y[i] : "none");
        }

        private static void OldMessages(string side)
        {
            string plain = Joined(new[] { "attacker", "defender" }.SelectMany(of => Said(side, of, false, false))), with = Joined(new[] { "attacker", "defender" }.SelectMany(of => Said(side, of, false, true)));
            if (side == "enemy") { plain = RetreatChecks.AsItWas(plain); with = RetreatChecks.AsItWas(with); }   // what running and losing bring there is another since Jan 2, 2027
            Check(RetreatChecks.Mark(plain) == Marks["messages, " + side], "contract battle-new-men 2: the old way: " + side + ": six messages of a storm are word for word what they were" + NewMark + RetreatChecks.Mark(plain));
            Check(with == plain, "contract battle-new-men 2: the old way: " + side + ": and they are the same when the game tells what each formation has lost (" + First(plain, with) + ")");
            Check(!with.Contains(LostSoFar) && !with.Contains("" + InfantryLost), "contract battle-new-men 2: the old way: " + side + ": their table has no such column");
        }

        /// <summary>The message without that column of their table.</summary>
        private static string WithoutColumn(string message)
        {
            string[] lines = Split(message);
            int at = Array.FindIndex(lines, l => l == Theirs || l.StartsWith(Theirs + " (")), col = at < 0 || at + 1 >= lines.Length ? -1 : Array.IndexOf(lines[at + 1].Split(new[] { " | " }, StringSplitOptions.None), LostSoFar);
            if (col < 0) return message;
            for (int i = at + 1; i < lines.Length && lines[i].Contains(" | "); i++) lines[i] = string.Join(" | ", lines[i].Split(new[] { " | " }, StringSplitOptions.None).Where((_, k) => k != col));
            return string.Join("\n", lines);
        }

        private static void NewMessages(string side)
        {
            string id = side == "enemy" ? "battle-talk.their-losses" : "battle-lieutenant.sees-their-losses";
            foreach (string of in new[] { "attacker", "defender" })
            {
                List<string> now = Said(side, of, true, true), was = Said(side, of, false, true);
                for (int n = 0; n < now.Count; n++)
                {
                    string so = side + ", it is the " + of + ", message " + (n + 1);
                    Table t = Table.Of(now[n], Theirs), own = Table.Of(now[n], Own);
                    int col = t == null ? -1 : Array.IndexOf(t.Heads, LostSoFar);
                    Check(col > 0 && t.Heads[col - 1] == "men", id + ": " + so + ": the table of their formations has the column \"" + LostSoFar + "\" after \"men\" (" + (t == null ? "no table" : string.Join(" | ", t.Heads.Take(4))) + ")");
                    Check(t?.Cell("their infantry", LostSoFar) == "" + InfantryLost && t.Cell("their archers", LostSoFar) == "" + ArchersLost, id + ": " + so + ": and in it what each has lost (" + t?.Cell("their infantry", LostSoFar) + ", " + t?.Cell("their archers", LostSoFar) + ")");
                    Check(t?.Cell("their infantry", "men") == "1201" && t.Cell("their archers", "men") == "401", "contract battle-new-men 2: " + so + ": how many stand there is still told (" + t?.Cell("their infantry", "men") + ", " + t?.Cell("their archers", "men") + ")");
                    Check(own != null && !own.Heads.Contains(LostSoFar) && own.Cell("infantry", "fallen") == "131" && own.Cell("infantry", "fled") == "137", "contract battle-new-men 2: " + so + ": the table of its own formations is as it was, with the fallen and the fled");
                    Check(WithoutColumn(now[n]) == was[n], "contract battle-new-men 2: " + so + ": and nothing else in the message is another than in the old way (" + First(was[n], WithoutColumn(now[n])) + ")");
                }
            }
            List<string> odd = Said(side, "defender", true, true, false, w => { w["moment"]["theirs"][0]["losses"] = 0; ((JObject)w["moment"]["theirs"][1]).Remove("losses"); });
            Table o = Table.Of(odd[0], Theirs);
            Check(o?.Cell("their infantry", LostSoFar) == "0", id + ": " + side + ": one that has lost nobody: 0 (" + o?.Cell("their infantry", LostSoFar) + ")");
            string none = o?.Cell("their archers", LostSoFar);
            Check(none != null && !Regex.IsMatch(none, @"\d|null") && none.Length > 0, id + ": " + side + ": one of which it isn't known: no number, and no word of the code (" + (none ?? "no such cell") + ")");
        }

        private static void WhereTheyArrive(string side)
        {
            const string id = "battle-talk.where-new-men";
            foreach (string of in new[] { "attacker", "defender" })
            {
                List<string> none = Said(side, of, true, true, false);
                Check(!none.Any(m => m.IndexOf("arrive at", StringComparison.OrdinalIgnoreCase) >= 0), id + ": " + side + ", the new way, it is the " + of + " and no place is known: nothing is said of one (" + Words(none.SelectMany(Split).Where(l => l.IndexOf("arrive at", StringComparison.OrdinalIgnoreCase) >= 0)) + ")");
            }
            List<string> camp = Said(side, "attacker", true, true);
            Check(camp.All(m => m.Contains("Your new men arrive at [226, -29]")), id + ": " + side + ", the new way, it storms: where they arrive, at the siege camp, is told as before (" + Words(camp.SelectMany(Split).Where(l => l.Contains("arrive at"))) + ")");
            List<string> old = Said(side, "defender", false, true);
            Check(old.All(m => m.Contains("Your new men arrive at [226, -29]")), id + ": " + side + ", the old way: told as before");
        }

        // ---------------------------------------------------------------- the checks notice it

        private static void TheyNotice()
        {
            Check(PutIn(Functions, Functions.Replace("men(x), ", "men(x), losses(x) (how many it has lost), ")) == "losses(x) (how many it has lost), " || PutIn(Functions, Functions.Replace("men(x), ", "men(x), losses(x) (how many it has lost), "))?.Contains("losses(") == true, "contract battle-new-men: one thing put into a line is found");
            Check(PutIn(Functions, Functions) == null && PutIn(Functions, Functions.Replace("speed(x)", "pace(x), losses(x)")) == null && PutIn(Functions, Functions.Replace("men(x), ", "")) == null, "contract battle-new-men: but not when nothing was, when a word was changed as well, or when something is lacking");
            string old = RetreatChecks.Text("English", false, true), made = Made(old, false, true);
            Check(made != RetreatChecks.Lines(old) && !OfTheOldWay.Any(o => Regex.IsMatch(made, o.Pattern, RegexOptions.IgnoreCase)) && OfTheOldWay.All(o => Regex.IsMatch(old, o.Pattern, RegexOptions.IgnoreCase)), "contract battle-new-men: what is looked for of the old way stands in the old text, and in the new one made by the contract nowhere (" + Words(OfTheOldWay.Where(o => !Regex.IsMatch(old, o.Pattern, RegexOptions.IgnoreCase)).Select(o => o.What)) + ")");
            string mine = Role.For("lieutenant").Instructions("English"), mineMade = Made(mine, true, true);
            string[] left = OfTheOldWay.Where(o => Regex.IsMatch(mineMade, o.Pattern, RegexOptions.IgnoreCase)).Select(o => o.What).ToArray();
            Check(left.Length == 0 && mineMade.Contains("When I or you move men") && mineMade.Contains(InAStorm) && mineMade.Contains(Hardly), "contract battle-new-men: the same for my lieutenant's (" + Words(left) + ")");
        }
    }
}
