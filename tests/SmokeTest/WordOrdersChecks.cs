using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using BannerlordAgents;
using BannerlordAgents.Battle;
using BannerlordAgents.Tools;
using Newtonsoft.Json.Linq;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// The builder's own checks of Jan 1, 2027: a word that is too long is cut and its answer says so (battle-word.limits), and the answer to a word names the lords whose orders lead them at me
        /// (battle-word.moves-nobody, named-lords): the sentence, whom the orders in force name, and a whole answer through a realm's channel.
        /// </summary>
        private static void WordOrdersTests(string root, string agentDir)
        {
            CutWords();
            NamedLords();
            WholeAnswer(root, agentDir);
        }

        private static void CutWords()
        {
            BattleWordBook.Taken Give(BattleWordBook b, string say) => b.Take(new JObject { ["for"] = "realm", ["say"] = say, ["losses_men"] = 300 }, 1000, "L", "C", 1, id => null);
            const string mark = " (cut here)";
            string words = string.Concat(Enumerable.Repeat("hold the bridge ", 90)).Trim();
            foreach (int n in new[] { 1001, 1010, 1021, 1240 })
            {
                string text = words.Substring(0, n - 1) + "x";
                var book = new BattleWordBook();
                BattleWordBook.Taken t = Give(book, text);
                string say = book.Standing(1000).SingleOrDefault()?.Say ?? "";
                string head = say.EndsWith(mark, StringComparison.Ordinal) ? say.Substring(0, say.Length - mark.Length) : null;
                Check(t.Status == "kept" && head != null && say.Length <= 1000 && say.Length > 970 && text.StartsWith(head + " ", StringComparison.Ordinal), "battle-word.limits: a text of " + n + " characters is cut at a space and fits with the mark (" + say.Length + ")");
                Check(t.Reason.Contains("\"say\" had " + Text.N(n) + " characters, and 1,000 are the most: it was cut where \"(cut here)\" stands") && t.Reason.Contains("retreat once 300 men are lost"), "battle-word.limits: the answer says so, and the rest of the word holds: "
                      + t.Reason.Substring(Math.Max(0, t.Reason.Length - 190)));
            }
            var one = new BattleWordBook();
            Give(one, new string('a', 1500));
            Check(one.Standing(1000).Single().Say == new string('a', 1000 - mark.Length) + mark, "battle-word.limits: a text without a space is cut right at the end of what fits");
            var whole = new BattleWordBook();
            Check(!Give(whole, words.Substring(0, 999) + "x").Reason.Contains("cut") && whole.Standing(1000).Single().Say.Length == 1000, "battle-word.limits: one of 1,000 characters stays whole");
            Check(Give(one, "Take the bridge.").Status == "changed" && one.Standing(1000).Single().Say == "Take the bridge.", "battle-word.limits: a shorter one takes the place of one that was cut");
        }

        private static PartyRow WordOrc(string id, string name, float x, float y) => new PartyRow
        {
            Id = "p_" + id, Leader = "lord_" + id, Name = name, Faction = "orcs", Kind = "lord", Men = 250, SizeLimit = 300, Strength = 500, Speed = 5, FoodDays = 10, X = x, Y = y, Doing = "Hold", Spottable = true, Gold = 5000
        };

        private static PartyRow WordKing(float x, float y) => new PartyRow
        {
            Id = "main_party", Leader = "lord_aragorn", Name = "Aragorn", Faction = "player_k", Kind = "lord", Men = 400, Strength = 600, Speed = 5, X = x, Y = y, Doing = "Hold", Spottable = true
        };

        private static void NamedLords()
        {
            Action<int, Move> keptMove = Runner.MoveSink;
            double keptHours = Diag.Hours;
            Runner.MoveSink = (id, m) => { };
            Runner.Reset();
            try
            {
                PartyRow king = WordKing(120, 100), bolg = WordOrc("wo1", "Bolg", 140, 100), gorbag = WordOrc("wo2", "Gorbag", 142, 100), shagrat = WordOrc("wo3", "Shagrat", 144, 100), lugdush = WordOrc("wo4", "Lugdush", 146, 100),
                         snaga = WordOrc("wo5", "Snaga", 148, 100);
                double now = 68000;
                lugdush.RestsTill = now + 10;
                lugdush.RestsPoke = 7;
                ToolOrder Order(PartyRow r, string tool, string target, string at, int poke)
                {
                    var o = new ToolOrder { Tool = tool, Lord = r.Leader, LordName = r.Name, Party = r.Id, Target = target, At = at, Realm = "orcs", Poke = poke };
                    if (tool == "engage") { o.Settings["caution"] = 0; o.Settings["give_up_odds"] = 10; }
                    return o;
                }
                Snapshot Hour(double h) { Diag.Hours = h; Snapshot s = ToolWorld(h, bolg, gorbag, shagrat, lugdush, snaga, king); Brain.OnHour(s); return s; }
                string Said(Snapshot s, params string[] anew) => BattleWordBook.UnderOrders("?", Runner.AgainstHim(s, new HashSet<string>(anew, StringComparer.OrdinalIgnoreCase), out string _)) ?? "none";
                Snapshot s0 = Hour(now);
                Check(Said(s0) == "none" && BattleWordBook.UnderOrders("Aragorn", null) == null, "battle-word.moves-nobody: with no lord under orders against me nothing is said");
                Runner.Start(9981, Order(bolg, "engage", "main_party", null, 8));
                Runner.Start(9982, Order(gorbag, "defend", null, "castle_two", 8));
                Runner.Start(9983, Order(shagrat, "shadow", "main_party", null, 8));
                Runner.Start(9984, Order(lugdush, "engage", "main_party", null, 7));
                Snapshot s1 = Hour(now + 1);
                List<BattleWordOrder> under = Runner.AgainstHim(s1, new HashSet<string>(), out string him);
                Check(him == "Aragorn" && under.Select(x => x.Name).OrderBy(x => x).SequenceEqual(new[] { "Bolg", "Lugdush" }), "battle-word.named-lords: those whose orders lead them at me, neither one who only follows me nor one who guards, nor one without an order: " + Said(s1));
                Check(BattleWordBook.UnderOrders(him, under) == "A word moves nobody on the map. Under orders against Aragorn now: Bolg [lord_wo1] (engage), Lugdush [lord_wo4] (engage, resting until " + Text.When(now + 10) + ")",
                      "contract: the sentence, by their names, and until when one rests: " + BattleWordBook.UnderOrders(him, under));
                Check(!Said(s1, "lord_wo1").Contains("Bolg") && !Said(s1, "p_wo1").Contains("Bolg") && !Said(s1, "bolg").Contains("Bolg") && Said(s1, "lord_wo1").Contains("Lugdush"), "battle-word.named-lords: one who gets a new order in the same answer is left out, however it names him");
                s1.HumanPlays = false;
                Check(Runner.AgainstHim(s1, new HashSet<string>(), out string _).Count == 0, "battle-word.moves-nobody: where nobody plays in person nobody is named");
            }
            finally
            {
                Runner.Reset();
                Runner.MoveSink = keptMove;
                Diag.Hours = keptHours;
            }
        }

        /// <summary>An answer with words and an order through the realm's own channel: what stands in receipts.log.</summary>
        private static void WholeAnswer(string root, string agentDir)
        {
            string dir = Path.Combine(root, "word_orders");
            Action<int, Move> keptMove = Runner.MoveSink;
            double keptHours = Diag.Hours;
            Settings.AgentDir = dir;
            Settings.Agent = "live";
            Runner.MoveSink = (id, m) => { };
            try
            {
                Brain.Reset("smoketest-word-orders", double.NaN, new List<string> { "orcs" }, null);
                PartyRow king = WordKing(120, 100), bolg = WordOrc("wo1", "Bolg", 140, 100), gorbag = WordOrc("wo2", "Gorbag", 142, 100);
                void Hour(double h) { Diag.Hours = h; Brain.OnHour(ToolWorld(h, bolg, gorbag, king)); Files.FlushAll(); }
                Hour(68100);
                foreach ((int id, PartyRow r) in new[] { (9971, bolg), (9972, gorbag) })
                {
                    var o = new ToolOrder { Tool = "engage", Lord = r.Leader, LordName = r.Name, Party = r.Id, Target = "main_party", Realm = "orcs" };
                    o.Settings["caution"] = 0;
                    o.Settings["give_up_odds"] = 10;
                    Runner.Start(id, o);
                }
                Hour(68101);
                int poke = (int?)JObject.Parse(ReadIf(Path.Combine(dir, "poke.json")))["number"] ?? -1;
                string receipts = Path.Combine(dir, "receipts.log");
                string Answer(string name, string json)
                {
                    int before = ReadIf(receipts).Length;
                    File.WriteAllText(Path.Combine(dir, "orders", name), json.Replace("POKE", poke.ToString()));
                    Thread.Sleep(400);
                    AgentChannel.Scan();
                    Files.FlushAll();
                    return ReadIf(receipts).Substring(before);
                }
                string Line(string said, int n) => said.Split('\n').FirstOrDefault(l => l.Contains(" word " + n + " (")) ?? "no line";
                string one = Answer("poke-" + poke + ".json", "{\"poke\": POKE, \"battle_word\": [{\"for\": \"lord_wo2\", \"say\": \"Draw off.\"}, {\"for\": \"realm\", \"say\": \"Hold.\"}, {\"for\": \"castle_two\", \"at_all_costs\": true}, {\"for\": \"lord_nobody\", \"say\": \"x\"}, {\"for\": \"realm\", \"end\": true}]}");
                const string head = "A word moves nobody on the map. Under orders against Aragorn now: ";
                Check(Line(one, 1).Contains("KEPT. \"Draw off.\"") && Line(one, 1).TrimEnd().EndsWith(head + "Gorbag [lord_wo2] (engage)."), "battle-word.named-lords: with a word for a lord only he is named: " + Line(one, 1));
                Check(Line(one, 2).TrimEnd().EndsWith(head + "Bolg [lord_wo1] (engage), Gorbag [lord_wo2] (engage)."), "battle-word.named-lords: the first other word names them all: " + Line(one, 2));
                Check(Line(one, 3).Contains("KEPT") && !Line(one, 3).Contains("moves nobody") && Line(one, 4).Contains("REFUSED") && !Line(one, 4).Contains("moves nobody") && Line(one, 5).Contains("ENDED. ended, as you asked.") && !Line(one, 5).Contains("moves nobody"),
                      "battle-word.named-lords: once for each answer, and nothing of it with a word that is refused or ended: " + Line(one, 3) + " | " + Line(one, 4) + " | " + Line(one, 5));
                string two = Answer("poke-" + poke + "-more.json", "{\"poke\": POKE, \"orders\": [{\"lord\": \"lord_wo1\", \"do\": \"defend\", \"at\": \"castle_two\"}, {\"lord\": \"lord_wo2\", \"do\": \"adjust\", \"settings\": {\"caution\": 1}}], \"battle_word\": [{\"for\": \"realm\", \"say\": \"Hold.\"}]}");
                Check(Line(two, 1).TrimEnd().EndsWith(head + "Gorbag [lord_wo2] (engage)."), "battle-word.named-lords: one with another order in the same answer isn't named, one who only gets another number is: " + Line(two, 1));
                // that order waits for the game's clock, which nobody lets run here: the next answer, with no order in it, doesn't say that he still attacks
                string three = Answer("poke-" + poke + "-again.json", "{\"poke\": POKE, \"battle_word\": [{\"for\": \"realm\", \"say\": \"Hold on.\"}, {\"for\": \"lord_wo1\", \"say\": \"Draw off.\"}]}");
                Check(Line(three, 1).TrimEnd().EndsWith(head + "Gorbag [lord_wo2] (engage).") && Line(three, 2).Contains("KEPT") && !Line(three, 2).Contains("moves nobody"),
                      "battle-word.named-lords: one whose newer order still waits for the clock isn't named: " + Line(three, 1) + " | " + Line(three, 2));
            }
            finally
            {
                Runner.Reset();
                Runner.MoveSink = keptMove;
                Diag.Hours = keptHours;
                Settings.Agent = "shadow";
                Settings.AgentDir = agentDir;
            }
        }
    }
}
