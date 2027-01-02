using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using BannerlordAgents;
using BannerlordAgents.Battle;
using BannerlordAgents.Common;
using Newtonsoft.Json.Linq;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// The unit battle-word (ontology/contracts/battle-word.md, sections 2 to 7) as far as it needs no game: a realm's agent gives its commander a word for battles against me. How it is taken and refused, which one
        /// counts, what the commander reads of it, the reckoning of its losses, and how it is kept. Written from the entries and the contract alone; each check begins with the id of the entry it tests, or with "contract"
        /// and its section.
        /// </summary>
        private static void BattleWordUnitTests()
        {
            CultureInfo was = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("de-DE");
                var bench = new BattleWordBench();
                foreach (Action part in new Action[]
                {
                    bench.Kept, bench.ForWhom, bench.Changed, bench.Ended, bench.Refused, bench.SeveralFaults, bench.RefusedChangesNothing, bench.InQuotes, bench.TheText, bench.TooLong, bench.WhomItIsFor, bench.UnderOrders, bench.Most, bench.UnknownParts, bench.GoesBefore, bench.TimeUp, bench.FinishedLists, bench.Rubbish,
                    bench.WithTheSave, bench.OddSaves, bench.ThePage,
                    bench.Counts, bench.CountsNear, bench.Same, bench.Told, bench.ToldLosses, bench.ToldChanged, bench.Reached, bench.ReachedByShare, bench.NotCounted, bench.CountByChance, bench.AtAllCosts, bench.Became, bench.AgainstWord
                })
                {
                    try { part(); }
                    catch (Exception e) { Check(false, "contract: nothing in it throws, but " + part.Method.Name + " ended with " + e.GetType().Name + ": " + e.Message + " " + (e.StackTrace ?? "").Split('\n').FirstOrDefault()?.Trim()); }
                }
            }
            finally { CultureInfo.CurrentCulture = was; }
        }

        private sealed class BattleWordBench
        {
            private const double Now = 2192540.4;
            private const string NotHeld = ", which doesn't hold: no battle against him has a retreat", CostsNothing = "at all costs, which changes nothing: no battle against him has a retreat", ToldCosts = "It says to win at all costs. That changes nothing: there is no \"retreat\" in this battle.", TextDoesntHold = "There is no \"retreat\" in this battle: should the text tell you to draw off the field, that doesn't hold.";
            private const string Load = "20261230-205811-112", Camp = "Ah2auppicLLJ", Khamul = "Khamûl [lord_3_1]", Whole = "the whole realm";
            private static string Q(string s) => s == null ? "nothing" : "\"" + s + "\"";

            private static BattleWordWho Who(string id)
            {
                switch (id)
                {
                    case "lord_3_1": case "p_3_1": return new BattleWordWho { Id = "lord_3_1", Kind = "lord", Name = "Khamûl" };
                    case "lord_3_2": return new BattleWordWho { Id = "lord_3_2", Kind = "lord", Name = "Uvatha" };
                    case "town_V2": return new BattleWordWho { Id = "town_V2", Kind = "place", Name = "Osgiliath", X = 300, Y = 300 };
                    case "castle_B": return new BattleWordWho { Id = "castle_B", Kind = "place", Name = "Caras", X = 310, Y = 300 };
                    case "p412_388": return new BattleWordWho { Id = "p412_388", Kind = "place", Name = "the spot 4 west of Osgiliath", X = 412, Y = 388 };
                }
                return id != null && id.StartsWith("v_", StringComparison.Ordinal) ? new BattleWordWho { Id = id, Kind = "place", Name = "Village " + id.Substring(2), X = 1000, Y = 1000 } : null;
            }

            private static JToken J(string json) => JToken.Parse(json.Replace('\'', '"'));
            private static BattleWordBook.Taken Take(BattleWordBook b, string json, double hours = Now, int poke = 12, Func<string, BattleWordWho> who = null) => b.Take(J(json), hours, Load, Camp, poke, who ?? Who);
            private static string Say(BattleWordBook.Taken t) => t == null ? "nothing" : (t.Who ?? "null") + ": " + t.Status + ", " + t.Reason;
            private static bool Is(BattleWordBook.Taken t, string who, string status, string reason) => t != null && t.Who == who && t.Status == status && (t.Reason ?? "").TrimEnd('.') == reason.TrimEnd('.');
            private static string In(double hours) => Text.When(hours);
            private static string Shows(BattleWord w) => w == null ? "none" : w.For + "/" + w.Kind + "/" + w.Name + "/" + (w.Say ?? "-") + "/" + w.LossesMen + "/" + w.LossesPercent?.ToString(CultureInfo.InvariantCulture) + "/" + w.AtAllCosts + "/" + w.Until?.ToString("0.0", CultureInfo.InvariantCulture);
            private static string Shows(BattleWordBook b, double hours = Now) => string.Join(" | ", b.Standing(hours).Select(Shows));

            // ---------- 2 and 3. taken, refused, answered ----------

            private const string Bridge = "{'for': 'lord_3_1', 'say': 'Take the bridge.', 'losses_men': 3000, 'losses_percent': 40, 'until': 48}";

            public void Kept()
            {
                var b = new BattleWordBook();
                BattleWordBook.Taken t = Take(b, Bridge);
                Check(Is(t, Khamul, "kept", "\"Take the bridge.\"; retreat once 3,000 men or 40 percent are lost" + NotHeld + "; until " + In(Now + 48)), "battle-word.answered: a word for a lord with all its parts: it is kept, and the answer says what stands now (" + Say(t) + ")");
                BattleWord w = b.Standing(Now).SingleOrDefault();
                Check(w != null && w.For == "lord_3_1" && w.Kind == "lord" && w.Name == "Khamûl" && w.Say == "Take the bridge." && w.LossesMen == 3000 && w.LossesPercent == 40 && !w.AtAllCosts && Math.Abs(w.Until.Value - Now - 48) < 1e-6, "battle-word.word: it stands with all it says (" + Shows(w) + ")");
                Check(w != null && Math.Abs(w.Hours - Now) < 1e-6 && w.Load == Load && w.Campaign == Camp && w.Poke == 12, "contract 4: and with when it was given, in which load of which campaign, in the answer to which wake");
                foreach (var (what, json, reason) in new[]
                {
                    ("free text alone", "{'for': 'realm', 'say': 'Hold back.'}", "\"Hold back.\"; until you change or end it"),
                    ("a number of men alone", "{'for': 'realm', 'losses_men': 1}", "retreat once 1 men are lost" + NotHeld + "; until you change or end it"),
                    ("three thousand men alone", "{'for': 'realm', 'losses_men': 3000}", "retreat once 3,000 men are lost" + NotHeld + "; until you change or end it"),
                    ("a share alone", "{'for': 'realm', 'losses_percent': 40}", "retreat once 40 percent of the men are lost" + NotHeld + "; until you change or end it"),
                    ("at all costs alone", "{'for': 'realm', 'at_all_costs': true}", CostsNothing + "; until you change or end it"),
                    ("at all costs with a text", "{'for': 'realm', 'say': 'Take it.', 'at_all_costs': true, 'until': 1}", "\"Take it.\"; " + CostsNothing + "; until " + In(Now + 1)),
                    ("not at all costs, with losses", "{'for': 'realm', 'at_all_costs': false, 'losses_men': 20}", "retreat once 20 men are lost" + NotHeld + "; until you change or end it")
                })
                {
                    var c = new BattleWordBook();
                    t = Take(c, json);
                    bool one = json.Contains("'losses_men': 1}") && (t?.Reason ?? "").Contains("1 man ");
                    Check(one && t.Status == "kept" || Is(t, Whole, "kept", reason), "battle-word.word: " + what + " is enough (" + Say(t) + ")");
                }
            }

            public void ForWhom()
            {
                foreach (var (what, id, forId, kind, who) in new[]
                {
                    ("the realm", "realm", "realm", "realm", Whole), ("a lord", "lord_3_1", "lord_3_1", "lord", Khamul), ("a lord in brackets", "[lord_3_1]", "lord_3_1", "lord", Khamul), ("a lord by his party", "p_3_1", "lord_3_1", "lord", Khamul),
                    ("a town", "town_V2", "town_V2", "place", "Osgiliath [town_V2]"), ("a town in brackets", "[town_V2]", "town_V2", "place", "Osgiliath [town_V2]"), ("a spot", "p412_388", "p412_388", "place", "the spot 4 west of Osgiliath [p412_388]")
                })
                {
                    var b = new BattleWordBook();
                    BattleWordBook.Taken t = Take(b, "{'for': '" + id + "', 'say': 'Go.'}");
                    BattleWord w = b.Standing(Now).SingleOrDefault();
                    Check(t?.Status == "kept" && t.Who == who && w?.For == forId && w.Kind == kind, "battle-word.whom-for: a word for " + what + ", written " + Q(id) + " (" + Say(t) + "; " + Shows(w) + ")");
                }
                var s = new BattleWordBook();
                Take(s, "{'for': 'p412_388', 'say': 'Go.'}");
                Check(s.Standing(Now).Single().X == 412 && s.Standing(Now).Single().Y == 388, "contract 4: a place keeps where it lies");
            }

            public void Changed()
            {
                var b = new BattleWordBook();
                Take(b, Bridge);
                BattleWordBook.Taken t = Take(b, "{'for': '[p_3_1]', 'at_all_costs': true}", Now + 5, 13);
                BattleWord w = b.Standing(Now + 5).SingleOrDefault();
                Check(Is(t, Khamul, "changed", CostsNothing + "; until you change or end it"), "battle-word.stands: a second word for the same lord, named by his party: it is changed (" + Say(t) + ")");
                Check(w != null && w.Say == null && w.LossesMen == null && w.LossesPercent == null && w.Until == null && w.AtAllCosts && w.Poke == 13, "battle-word.stands: all of the old one is gone, its text, its losses and its time (" + Shows(b, Now + 5) + ")");
                Take(b, "{'for': 'town_V2', 'say': 'Go.'}");
                Take(b, "{'for': 'realm', 'say': 'Stay.'}");
                t = Take(b, "{'for': 'town_V2', 'say': 'Go now.'}");
                Check(b.Standing(Now).Count == 3 && t.Status == "changed", "battle-word.stands: words for others stand beside it (" + Shows(b) + ")");
            }

            public void Ended()
            {
                var b = new BattleWordBook();
                Take(b, Bridge);
                Take(b, "{'for': 'realm', 'say': 'Stay.'}");
                BattleWordBook.Taken t = Take(b, "{'for': 'lord_3_1', 'end': true, 'say': 7, 'losses_men': -4}");
                Check(Is(t, Khamul, "ended", "ended, as you asked") && b.Standing(Now).Count == 1, "battle-word.stands: it is ended, and whatever else stands there counts for nothing (" + Say(t) + "; " + Shows(b) + ")");
                t = Take(b, "{'for': 'lord_3_1', 'end': true}");
                Check(Is(t, Khamul, "refused", "no word of yours is in force for " + Khamul), "contract 2: ended a second time: none is in force (" + Say(t) + ")");
                t = Take(b, "{'for': 'realm', 'end': 'true'}");
                Check(t?.Status == "ended" && b.Standing(Now).Count == 0, "contract 2: a true in quotes ends it too (" + Say(t) + ")");
                t = Take(b, "{'for': 'realm', 'end': false, 'say': 'Go.'}");
                Check(t?.Status == "kept", "contract 2: \"end\": false is as if it weren't there (" + Say(t) + ")");
                // he is dead, or the place unknown by now
                Take(b, Bridge);
                t = Take(b, "{'for': 'lord_3_1', 'end': true}", Now + 1, 14, id => null);
                Check(t?.Status == "ended" && !b.Standing(Now + 1).Any(w => w.For == "lord_3_1"), "contract 2: a word can be ended when the realm no longer knows whom it was for (" + Say(t) + ")");
                // its time is up already
                Take(b, "{'for': 'lord_3_2', 'say': 'Go.', 'until': 2}");
                t = Take(b, "{'for': 'lord_3_2', 'end': true}", Now + 3);
                Check(t?.Status == "refused", "contract 2: one whose time is up no longer stands, so there is nothing to end (" + Say(t) + ")");
            }

            public void Refused()
            {
                const string missing = "\"for\" is missing: write \"realm\", the id of a lord of yours, or the id of a castle, a town, a village or a spot [pX_Y]", costs = "\"at_all_costs\" and losses don't go together: give one of them",
                             nothing = "it says nothing: give \"say\", \"losses_men\", \"losses_percent\" or \"at_all_costs\"", noObject = "write each word as an object, for example {\"for\": \"realm\", \"say\": \"Take the bridge.\"}";
                const string men = "\"losses_men\" must be a whole number, 1 or more", share = "\"losses_percent\" must be a number from 1 to 99", until = "\"until\" must be a number of hours from now, above 0";
                foreach (var (rule, what, json, reason) in new[]
                {
                    ("contract 2", "a bare text", "'Take the bridge.'", noObject), ("contract 2", "a number", "7", noObject), ("contract 2", "a list", "['realm']", noObject), ("contract 2", "null", "null", noObject),
                    ("battle-word.whom-for", "for nobody", "{'say': 'Go.'}", missing), ("battle-word.whom-for", "for an empty name", "{'for': '', 'say': 'Go.'}", missing), ("battle-word.whom-for", "for a number", "{'for': 7, 'say': 'Go.'}", missing), ("battle-word.whom-for", "for null", "{'for': null, 'say': 'Go.'}", missing),
                    ("battle-word.whom-for", "for a lord of another realm", "{'for': 'lord_9_9', 'say': 'Go.'}", "\"for\": lord_9_9 is no lord of yours and no castle, town, village or spot your realm knows"),
                    ("contract 2", "a text that is a number", "{'for': 'realm', 'say': 7}", "\"say\" must be text"), ("contract 2", "a text that is a list", "{'for': 'realm', 'say': ['Go.']}", "\"say\" must be text"),
                    ("battle-word.losses", "no men", "{'for': 'realm', 'losses_men': 0}", men), ("battle-word.losses", "fewer than none", "{'for': 'realm', 'losses_men': -5}", men), ("battle-word.losses", "half a man", "{'for': 'realm', 'losses_men': 3000.5}", men), ("battle-word.losses", "many men", "{'for': 'realm', 'losses_men': 'many'}", men),
                    ("battle-word.losses", "0 percent", "{'for': 'realm', 'losses_percent': 0}", share), ("battle-word.losses", "100 percent", "{'for': 'realm', 'losses_percent': 100}", share), ("battle-word.losses", "half of them", "{'for': 'realm', 'losses_percent': 'half'}", share),
                    ("contract 2", "at some costs", "{'for': 'realm', 'say': 'Go.', 'at_all_costs': 'some'}", "\"at_all_costs\" must be true or false"),
                    ("battle-word.not-both", "at all costs and a number of men", "{'for': 'realm', 'at_all_costs': true, 'losses_men': 3000}", costs), ("battle-word.not-both", "at all costs and a share", "{'for': 'realm', 'at_all_costs': true, 'losses_percent': 40}", costs),
                    ("battle-word.not-both", "at all costs and both, with a text", "{'for': 'realm', 'say': 'Go.', 'at_all_costs': true, 'losses_men': 3000, 'losses_percent': 40}", costs),
                    ("contract 2", "for no hours", "{'for': 'realm', 'say': 'Go.', 'until': 0}", until), ("contract 2", "until yesterday", "{'for': 'realm', 'say': 'Go.', 'until': -24}", until), ("contract 2", "until spring", "{'for': 'realm', 'say': 'Go.', 'until': 'spring'}", until),
                    ("battle-word.word", "nothing at all", "{'for': 'realm'}", nothing), ("battle-word.word", "only a time", "{'for': 'realm', 'until': 48}", nothing), ("battle-word.word", "an empty text", "{'for': 'realm', 'say': '  '}", nothing), ("battle-word.word", "all of it null", "{'for': 'realm', 'say': null, 'losses_men': null, 'losses_percent': null, 'at_all_costs': null}", nothing)
                })
                {
                    var b = new BattleWordBook();
                    BattleWordBook.Taken t = Take(b, json);
                    Check(t?.Status == "refused" && (t.Reason ?? "").TrimEnd('.') == reason.TrimEnd('.') && b.Standing(Now).Count == 0, rule + ": " + what + ": refused, with the reason (" + Say(t) + ")");
                }
                var c = new BattleWordBook();
                BattleWordBook.Taken u = Take(c, "{'for': 'lord_9_9', 'say': 'Go.'}"), v = Take(c, "{'say': 'Go.'}");
                Check(u?.Who == "lord_9_9" && v?.Who == "?", "contract 2, Who: the id as it was written when nobody knows it, a question mark without one (" + Say(u) + "; " + Say(v) + ")");
            }

            public void SeveralFaults()
            {
                var b = new BattleWordBook();
                BattleWordBook.Taken t = Take(b, "{'for': 'lord_9_9', 'say': 7, 'losses_men': 0, 'losses_percent': 200, 'at_all_costs': 'x', 'until': -1}");
                string[] want = { "\"for\": lord_9_9 is no lord of yours", "\"say\" must be text", "\"losses_men\" must be", "\"losses_percent\" must be", "\"at_all_costs\" must be", "\"until\" must be" };
                int[] at = want.Select(w => (t?.Reason ?? "").IndexOf(w, StringComparison.Ordinal)).ToArray();
                Check(t?.Status == "refused" && at.All(i => i >= 0) && at.SequenceEqual(at.OrderBy(i => i)) && !t.Reason.Contains("it says nothing"), "battle-word.refused: six faults at once: every one is named, in the contract's order (" + Say(t) + ")");
                Check((t?.Reason ?? "").Split(new[] { "; " }, StringSplitOptions.None).Length == 6, "contract 2: joined by \"; \"");
            }

            public void RefusedChangesNothing()
            {
                var b = new BattleWordBook();
                Take(b, Bridge);
                string was = Shows(b);
                foreach (string bad in new[] { "{'for': 'lord_3_1', 'say': 'Go.', 'losses_men': 0}", "{'for': 'lord_3_1'}", "{'for': 'lord_3_1', 'at_all_costs': true, 'losses_men': 5}", "{'for': 'lord_9_9', 'say': 'Go.'}" })
                    Take(b, bad, Now + 1);
                Check(Shows(b, Now + 1) == was && b.Standing(Now + 1)[0].Poke == 12, "battle-word.refused: four words with faults: what stood for the same lord stands on, all of it (" + Shows(b, Now + 1) + ")");
            }

            public void InQuotes()
            {
                var b = new BattleWordBook();
                BattleWordBook.Taken t = Take(b, "{'for': 'realm', 'losses_men': '3000', 'losses_percent': '12.5', 'at_all_costs': 'false', 'until': '48'}");
                BattleWord w = b.Standing(Now).SingleOrDefault();
                Check(t?.Status == "kept" && w.LossesMen == 3000 && w.LossesPercent == 12.5 && !w.AtAllCosts && Math.Abs(w.Until.Value - Now - 48) < 1e-6, "contract 2: numbers and a false in quotes count as what they are (" + Say(t) + ")");
                b = new BattleWordBook();
                t = Take(b, "{'for': 'realm', 'say': 'Go.', 'losses_men': null, 'until': null, 'end': null}");
                Check(t?.Status == "kept" && b.Standing(Now)[0].LossesMen == null && b.Standing(Now)[0].Until == null, "contract 2: null counts as left out (" + Say(t) + ")");
                b = new BattleWordBook();
                t = Take(b, "{'for': 'realm', 'losses_men': 3000.0}");
                Check(t?.Status == "kept" && b.Standing(Now)[0].LossesMen == 3000, "contract 2: 3000.0 is a whole number (" + Say(t) + ")");
            }

            public void TheText()
            {
                var b = new BattleWordBook();
                b.Take(new JObject { ["for"] = "realm", ["say"] = "  Take the bridge,\r\nthen\nwait.  " }, Now, Load, Camp, 1, Who);
                string say = b.Standing(Now).Single().Say;
                Check(say == "Take the bridge, then wait." || say.Replace("  ", " ") == "Take the bridge, then wait.", "contract 2: line breaks become spaces, and it is trimmed (" + Q(say) + ")");
                string long1 = string.Concat(Enumerable.Repeat("bridge ", 200)).Substring(0, 999) + "x";
                b = new BattleWordBook();
                BattleWordBook.Taken k = b.Take(new JObject { ["for"] = "realm", ["say"] = "\n" + long1 + "  " }, Now, Load, Camp, 1, Who);
                Check(k?.Status == "kept" && b.Standing(Now).Single().Say == long1 && !k.Reason.Contains("it was cut"), "battle-word.longest: a text of 1,000 characters is kept whole, the space around it apart, and nothing is said of a cut (" + b.Standing(Now).FirstOrDefault()?.Say?.Length + ")");
            }

            private const string Cut = " (cut here)";
            private static string WasCut(int had) => "\"say\" had " + had.ToString("#,0", CultureInfo.InvariantCulture) + " characters, and 1,000 are the most: it was cut where \"(cut here)\" stands";

            /// <summary>One that is longer is cut at a space, stands, and the answer says so. What is left of it with its mark has 1,000 characters at most.</summary>
            public void TooLong()
            {
                string Of(params string[] words) => string.Join(" ", words);
                string a = string.Concat(Enumerable.Repeat("bridge ", 200));   // a space at 6, 13, 20, ... of which 986 is the last that fits
                foreach (var (what, text, stays) in new[]
                {
                    ("one character too many", a.Substring(0, 1000) + "x", a.Substring(0, 986)), ("1,240 characters", a.Substring(0, 1239) + "x", a.Substring(0, 986)), ("20,000 characters", string.Concat(Enumerable.Repeat("bridge ", 2858)).Substring(0, 19999) + "x", a.Substring(0, 986)),
                    ("a space right where the mark still fits", new string('a', 989) + " " + new string('b', 300), new string('a', 989)), ("a space one later", new string('a', 600) + " " + new string('b', 389) + " " + new string('c', 300), new string('a', 600)),
                    ("no space at all", new string('a', 1300), new string('a', 989)), ("a space only near its beginning", "Go " + new string('a', 1300), ("Go " + new string('a', 1300)).Substring(0, 989)), ("a space well in its second half", new string('a', 700) + " " + new string('b', 800), new string('a', 700))
                })
                {
                    var b = new BattleWordBook();
                    BattleWordBook.Taken t = b.Take(new JObject { ["for"] = "realm", ["say"] = "\n" + text + "  ", ["losses_men"] = 20 }, Now, Load, Camp, 1, Who);
                    string say = b.Standing(Now).SingleOrDefault()?.Say;
                    Check(t?.Status == "kept" && say == stays + Cut && say.Length <= 1000, "battle-word.limits: " + what + ": it stands, cut at a space, with its mark behind it (" + t?.Status + ", " + say?.Length + " characters, ends with " + Q(say?.Substring(Math.Max(0, say.Length - 30))) + ")");
                    Check(b.Standing(Now).SingleOrDefault()?.LossesMen == 20, "battle-word.limits: " + what + ": the rest of the word holds");
                    string want = Q(stays + Cut) + "; retreat once 20 men are lost" + NotHeld + "; until you change or end it. " + WasCut(text.Length);
                    Check((t?.Reason ?? "").TrimEnd('.') == want, "battle-word.limits: " + what + ": the answer says that it was cut, how long it was and how long one may be, right after what stands (" + (t?.Reason == null ? "nothing" : "..." + t.Reason.Substring(Math.Max(0, t.Reason.Length - 230))) + ")");
                }
                // how long it is counts as it is taken: line breaks as spaces, the ends trimmed
                var c = new BattleWordBook();
                string lines = string.Join("\r\n", Enumerable.Repeat("Take the bridge.", 62));
                BattleWordBook.Taken u = c.Take(new JObject { ["for"] = "realm", ["say"] = lines }, Now, Load, Camp, 1, Who);
                int had = Of(Enumerable.Repeat("Take the bridge.", 62).ToArray()).Length;
                Check(u?.Status == "kept" && (u.Reason.Contains(WasCut(had)) || u.Reason.Contains(WasCut(had + 61))) && System.Text.RegularExpressions.Regex.IsMatch(c.Standing(Now).Single().Say, @"Take the bridge\. +\(cut here\)$"), "contract 2: a text of 62 lines: its length is what is left once line breaks are spaces (" + had + "; " + u?.Reason?.Substring(Math.Max(0, u.Reason.Length - 130)) + ")");

                // before the parts nobody knows, and those before what goes before what
                c = new BattleWordBook();
                Take(c, "{'for': 'lord_3_1', 'say': 'Go.'}");
                u = c.Take(new JObject { ["for"] = "realm", ["say"] = a + "x", ["odd"] = 1 }, Now, Load, Camp, 1, Who);
                string r = u?.Reason ?? "";
                int i1 = r.IndexOf(". \"say\" had ", StringComparison.Ordinal), i2 = r.IndexOf(Knows, StringComparison.Ordinal), i3 = r.IndexOf(Before, StringComparison.Ordinal);
                Check(i1 > 0 && i2 > i1 && i3 > i2, "contract 3: in the answer the cut comes first, then the parts nobody knows, then which word counts before which (" + i1 + ", " + i2 + ", " + i3 + ")");
                // changed by one that is too long; and one with another fault is refused all the same
                u = c.Take(new JObject { ["for"] = "lord_3_1", ["say"] = a + "x" }, Now, Load, Camp, 2, Who);
                Check(u?.Status == "changed" && c.Standing(Now).Single(w => w.For == "lord_3_1").Say.EndsWith(Cut, StringComparison.Ordinal), "battle-word.limits: a word is changed by one that is too long, too (" + u?.Status + ")");
                u = c.Take(new JObject { ["for"] = "lord_3_1", ["say"] = a + "x", ["until"] = -1 }, Now, Load, Camp, 3, Who);
                Check(u?.Status == "refused" && !u.Reason.Contains("characters"), "contract 2: too long is no fault; beside a real one only that is named (" + Say(u) + ")");
                // kept with the save and shown on the page as it stands, and not cut a second time
                JArray kept = Through(c.Export(Now));
                var d = new BattleWordBook();
                d.Import(kept, Camp);
                Check(d.Standing(Now).Select(w => w.Say).SequenceEqual(c.Standing(Now).Select(w => w.Say)) && d.Standing(Now).All(w => w.Say.IndexOf(Cut, StringComparison.Ordinal) == w.Say.Length - Cut.Length), "battle-word.with-the-save: over a save it stands as it was cut, with one mark (" + Shows(d).Length + " characters)");
                u = d.Take(new JObject { ["for"] = "realm", ["say"] = d.Standing(Now).First().Say }, Now, Load, Camp, 4, Who);
                Check(u != null && !u.Reason.Contains("it was cut where"), "battle-word.limits: given back as it stands, with the mark in it, it is short enough and not cut again (" + Say(u).Length + ")");
            }

            public void WhomItIsFor()
            {
                var b = new BattleWordBook();
                foreach (var (json, kind, id, status) in new[] { ("{'for': 'p_3_1', 'say': 'Go.'}", "lord", "lord_3_1", "kept"), ("{'for': '[town_V2]', 'say': 'Go.'}", "place", "town_V2", "kept"), ("{'for': 'realm', 'say': 'Go.'}", "realm", "realm", "kept"), ("{'for': 'lord_3_1', 'say': 'Stay.'}", "lord", "lord_3_1", "changed") })
                {
                    BattleWordBook.Taken t = Take(b, json);
                    Check(t?.Status == status && t.Kind == kind && t.For == id, "contract 2: with a word that is " + status + " comes whom it is for: " + id + " (" + t?.Status + ", " + t?.Kind + ", " + t?.For + ")");
                }
            }

            /// <summary>The sentence on the lords whose orders lead them at me.</summary>
            public void UnderOrders()
            {
                BattleWordOrder O(string id, string name, string does, double until = double.NaN) => new BattleWordOrder { Lord = id, Name = name, Do = does, Until = until };
                Check(string.IsNullOrEmpty(BattleWordBook.UnderOrders("Aragorn", new BattleWordOrder[0])) && string.IsNullOrEmpty(BattleWordBook.UnderOrders("Aragorn", null)), "battle-word.moves-nobody: nobody is under orders against me: it says nothing of this");
                string one = BattleWordBook.UnderOrders("Aragorn", new[] { O("lord_3_1", "Khamûl", "engage") }), two = BattleWordBook.UnderOrders("Aragorn", new[] { O("lord_3_4", "Uvatha", "hunt", Now + 9), O("lord_3_1", "Khamûl", "engage") });
                string Bare(string s) => (s ?? "").Trim(' ', '.');
                Check(Bare(one) == "A word moves nobody on the map. Under orders against Aragorn now: Khamûl [lord_3_1] (engage)", "battle-word.moves-nobody: one lord, in the contract's words (" + Q(one) + ")");
                Check(Bare(two) == "A word moves nobody on the map. Under orders against Aragorn now: Khamûl [lord_3_1] (engage), Uvatha [lord_3_4] (hunt, resting until " + In(Now + 9) + ")", "battle-word.named-lords: two, in the order of their names, the one who rests with the hour until which he does (" + Q(two) + ")");
                string many = BattleWordBook.UnderOrders("Aragorn", new[] { "Zagdush", "Azog", "Ölund", "Bolg", "Mauhur", "Émile" }.Select((n, i) => O("lord_" + i, n, "engage")));
                int[] at = new[] { "Azog", "Bolg", "Mauhur", "Zagdush" }.Select(n => many.IndexOf(n, StringComparison.Ordinal)).ToArray();
                Check(at.All(x => x > 0) && at.SequenceEqual(at.OrderBy(x => x)) && many.Contains("Ölund [lord_2]") && many.Contains("Émile [lord_5]"), "battle-word.named-lords: six of them, all named, in the order of their names (" + many + ")");
            }

            public void Most()
            {
                var b = new BattleWordBook();
                for (int i = 0; i < 12; i++) Take(b, "{'for': 'v_" + i + "', 'say': 'Go.'" + (i == 5 ? ", 'until': 10" : "") + "}");
                BattleWordBook.Taken t = Take(b, "{'for': 'realm', 'say': 'Go.'}");
                Check(b.Standing(Now).Count == 12 && t?.Status == "refused" && t.Reason.TrimEnd('.') == "12 words of yours are in force, and that is the most: end one first (\"end\": true)", "battle-word.limits: a thirteenth is refused (" + Say(t) + ")");
                t = Take(b, "{'for': 'v_3', 'say': 'Wait.'}");
                Check(t?.Status == "changed" && b.Standing(Now).Count == 12, "battle-word.limits: one of the twelve can still be changed (" + Say(t) + ")");
                t = Take(b, "{'for': 'realm', 'say': 'Go.'}", Now + 10);
                Check(t?.Status == "kept" && b.Standing(Now + 10).Count == 12, "contract 2: one whose time is up doesn't count any more (" + Say(t) + ")");
                Take(b, "{'for': 'v_0', 'end': true}", Now + 10);
                t = Take(b, "{'for': 'lord_3_1', 'say': 'Go.'}", Now + 10);
                Check(t?.Status == "kept", "battle-word.most: one is ended: there is room again (" + Say(t) + ")");
                Check(BattleWordBook.Most == 12 && BattleWordBook.Longest == 1000, "battle-word.most: twelve words, of 1,000 characters each");
            }

            private const string Knows = "Nobody knows these parts, and they are left out: ", Before = "Of several that fit a battle the one for its leading lord counts, then the one for its place, then the one for the realm";

            public void UnknownParts()
            {
                var b = new BattleWordBook();
                BattleWordBook.Taken t = Take(b, "{'for': 'realm', 'say': 'Go.', 'losses': 40, 'why': 'x'}");
                Check(Is(t, Whole, "kept", "\"Go.\"; until you change or end it. " + Knows + "\"losses\", \"why\""), "battle-word.answered: parts nobody knows are named and left out, and the rest is kept (" + Say(t) + ")");
                t = Take(b, "{'for': 'realm', 'losses': 40}");
                Check(t?.Status == "refused" && b.Standing(Now).Single().Say == "Go.", "battle-word.answered: a word that has nothing else says nothing (" + Say(t) + ")");
            }

            public void GoesBefore()
            {
                var b = new BattleWordBook();
                BattleWordBook.Taken a = Take(b, "{'for': 'lord_3_1', 'say': 'Go.'}"), c = Take(b, "{'for': 'lord_3_2', 'say': 'Go.'}"), d = Take(b, "{'for': 'town_V2', 'say': 'Go.'}"), e = Take(b, "{'for': 'lord_3_1', 'say': 'Go on.'}"), f = Take(b, "{'for': 'lord_3_2', 'end': true}");
                Check(!a.Reason.Contains(Before) && !c.Reason.Contains(Before), "battle-word.goes-before: words for two lords: none goes before the other, and nothing is said of it (" + Say(c) + ")");
                Check((d.Reason ?? "").TrimEnd('.').EndsWith(". " + Before, StringComparison.Ordinal) && (e.Reason ?? "").TrimEnd('.').EndsWith(". " + Before, StringComparison.Ordinal), "battle-word.goes-before: one for a place beside them, and one for a lord changed while that stands: each answer says which counts first (" + Say(d) + "; " + Say(e) + ")");
                Check(f.Reason.TrimEnd('.') == "ended, as you asked", "contract 3: nothing of that when one is ended (" + Say(f) + ")");
                BattleWordBook.Taken g = Take(b, "{'for': 'realm', 'say': 'Go.', 'odd': 1}");
                Check(g.Reason.IndexOf(Knows, StringComparison.Ordinal) is int k && k > 0 && g.Reason.IndexOf(Before, StringComparison.Ordinal) > k, "contract 3: with parts nobody knows, that comes first (" + Say(g) + ")");
                b = new BattleWordBook();
                Take(b, "{'for': 'realm', 'say': 'Go.', 'until': 5}");
                a = Take(b, "{'for': 'lord_3_1', 'say': 'Go.'}", Now + 6);
                Check(!a.Reason.Contains(Before), "contract 3: only words in force now count for it (" + Say(a) + ")");
            }

            public void TimeUp()
            {
                var b = new BattleWordBook();
                Take(b, "{'for': 'realm', 'say': 'Go.', 'until': 48}");
                Check(b.Standing(Now + 47.99).Count == 1 && b.Standing(Now + 48).Count == 0 && b.Standing(Now + 500).Count == 0, "battle-word.stands: given for 48 hours it stands until they are up, and no longer");
                BattleWordBook.Taken t = Take(b, "{'for': 'realm', 'say': 'Go again.'}", Now + 60);
                Check(t?.Status == "kept", "battle-word.stands: a new one after that is a new one (" + Say(t) + ")");
            }

            public void FinishedLists()
            {
                var b = new BattleWordBook();
                Take(b, "{'for': 'realm', 'say': 'Go.'}");
                IReadOnlyList<BattleWord> was = b.Standing(Now);
                Take(b, "{'for': 'realm', 'say': 'Stay.'}"); Take(b, "{'for': 'lord_3_1', 'say': 'Go.'}");
                Check(was.Count == 1 && was[0].Say == "Go.", "contract 2: a list of the words in force doesn't change any more once it was given");
                Exception wrong = null; bool stop = false;
                Task reads = Task.Run(() => { try { while (!Volatile.Read(ref stop)) foreach (BattleWord w in b.Standing(Now)) if (w.For == null) throw new Exception("half a word"); } catch (Exception e) { wrong = e; } });
                for (int i = 0; i < 3000; i++) Take(b, "{'for': 'v_" + i % 11 + "', " + (i % 3 == 2 ? "'end': true" : "'say': 'Go " + i + ".'") + "}");
                Volatile.Write(ref stop, true);
                Check(reads.Wait(10000) && wrong == null, "contract 2: the game's thread reads them while the helper takes others (" + (wrong == null ? "three thousand words" : wrong.GetType().Name + ": " + wrong.Message) + ")");
            }

            public void Rubbish()
            {
                var rnd = new Random(26); string first = null; int threw = 0, odd = 0;
                string[] keys = { "for", "say", "losses_men", "losses_percent", "at_all_costs", "until", "end", "why" };
                JToken Any(int deep) { switch (rnd.Next(deep > 2 ? 8 : 10)) { case 0: return "realm"; case 1: return "lord_3_1"; case 2: return rnd.Next(-5, 5000); case 3: return rnd.NextDouble() * 200 - 20; case 4: return true; case 5: return JValue.CreateNull(); case 6: return "1e400"; case 7: return "\u0000 ¿"; case 8: return new JArray(Any(deep + 1)); default: return new JObject { ["for"] = Any(deep + 1) }; } }
                var b = new BattleWordBook();
                for (int i = 0; i < 4000; i++)
                {
                    var w = new JObject(); foreach (string k in keys) if (rnd.Next(2) == 0) w[k] = Any(0);
                    try { BattleWordBook.Taken t = b.Take(w, Now, Load, Camp, i, Who); if (t == null || !new[] { "kept", "changed", "ended", "refused" }.Contains(t.Status) || string.IsNullOrEmpty(t.Reason) || t.Who == null || b.Standing(Now).Count > 12 || b.Standing(Now).Any(x => x.AtAllCosts && (x.LossesMen != null || x.LossesPercent != null) || x.LossesMen < 1 || x.LossesPercent < 1 || x.LossesPercent > 99)) { odd++; first = first ?? w.ToString(Newtonsoft.Json.Formatting.None) + " gave " + Say(t); } }
                    catch (Exception e) { threw++; first = first ?? e.GetType().Name + " for " + w.ToString(Newtonsoft.Json.Formatting.None); }
                }
                Check(threw == 0 && odd == 0, "battle-word.nobody-waits: four thousand words by chance, most of them rubbish: each has an answer, and what stands is always sound (" + threw + " threw, " + odd + " odd" + (first == null ? "" : "; " + first) + ")");
            }

            // ---------- 7. kept, and read by the realm's agent ----------

            private static BattleWordBook Three()
            {
                var b = new BattleWordBook();
                Take(b, "{'for': 'realm', 'at_all_costs': true}", Now - 53, 9);
                Take(b, "{'for': 'p412_388', 'losses_percent': 12.5, 'until': 24}", Now - 2, 11);
                Take(b, Bridge, Now, 12);
                return b;
            }
            private static JArray Through(JArray a) => a == null ? null : JArray.Parse(a.ToString());

            public void WithTheSave()
            {
                BattleWordBook b = Three();
                JArray kept = Through(b.Export(Now));
                JToken k = kept?.FirstOrDefault(w => (string)w["for"] == "lord_3_1"), p = kept?.FirstOrDefault(w => (string)w["for"] == "p412_388"), r = kept?.FirstOrDefault(w => (string)w["for"] == "realm");
                Check(k != null && (string)k["kind"] == "lord" && (string)k["name"] == "Khamûl" && (string)k["say"] == "Take the bridge." && (int)k["losses_men"] == 3000 && (double)k["losses_percent"] == 40 && Math.Abs((double)k["until"] - Now - 48) < 1e-6 && Math.Abs((double)k["hours"] - Now) < 1e-6
                      && (string)k["load"] == Load && (string)k["campaign"] == Camp && (int)k["poke"] == 12 && k["at_all_costs"] == null && k["x"] == null, "contract 7: a word as the save has it, with what it has and without what it hasn't (" + k?.ToString(Newtonsoft.Json.Formatting.None) + ")");
                Check(p != null && (double)p["x"] == 412 && (double)p["y"] == 388 && (string)p["kind"] == "place" && r != null && (bool)r["at_all_costs"] && r["say"] == null && r["until"] == null, "contract 7: a spot has where it lies, and one for the realm is there too");
                // the load: later ones are gone, one ended later stands again
                string was = Shows(b);
                Take(b, "{'for': 'lord_3_2', 'say': 'After the save.'}", Now + 3); Take(b, "{'for': 'lord_3_1', 'end': true}", Now + 3); Take(b, "{'for': 'realm', 'say': 'Something else.'}", Now + 3);
                b.Import(kept, Camp);
                Check(new HashSet<string>(Shows(b).Split(new[] { " | " }, StringSplitOptions.None)).SetEquals(was.Split(new[] { " | " }, StringSplitOptions.None)), "battle-word.with-the-save: a load brings back exactly the words of the save: none given later, and one that was ended later stands again (" + Shows(b) + ")");
                Check(b.Standing(Now).First(w => w.For == "lord_3_1").Poke == 12 && Math.Abs(b.Standing(Now).First(w => w.For == "p412_388").Hours - (Now - 2)) < 1e-6, "contract 7: with when each was given");
                Check(b.Standing(Now + 22).Count == 2, "battle-word.with-the-save: and their time runs on from when they were given (" + Shows(b, Now + 22) + ")");
                b.Import(null, Camp);
                Check(b.Standing(Now).Count == 0, "battle-word.no-file: a save without them: none is in force, also not those from before the load (" + Shows(b) + ")");
                kept = Three().Export(Now + 30);
                Check(kept.Count == 2 && !kept.Any(w => (string)w["for"] == "p412_388"), "contract 7: one whose time is up at the save's hour isn't written");
                JArray none = new BattleWordBook().Export(Now);
                Check(none == null || none.Count == 0, "contract 7: without a word there is nothing to keep");
            }

            public void OddSaves()
            {
                JArray kept = Through(Three().Export(Now));
                var other = (JObject)kept[0].DeepClone(); other["for"] = "lord_3_2"; other["campaign"] = "another";
                var broken = (JObject)kept[0].DeepClone(); broken.Remove("for");
                var b = new BattleWordBook();
                b.Import(new JArray(new JToken[] { other, "rubbish", 7, kept[0], JValue.CreateNull(), new JArray(), kept[1], new JObject(), broken, kept[2] }), Camp);   // the sound ones among the others
                Check(b.Standing(Now).Count == 3 && !b.Standing(Now).Any(w => w.For == "lord_3_2"), "contract 7: a word of another campaign and entries that can't be read are passed over, the others come (" + Shows(b) + ")");
            }

            public void ThePage()
            {
                Check(new BattleWordBook().Page(Now) == null, "contract 7: without a word there is no page");
                var b = new BattleWordBook();
                Take(b, "{'for': 'realm', 'at_all_costs': true}", Now - 53, 9);
                Take(b, Bridge, Now, 12);
                string page = (b.Page(Now) ?? "").Replace("\r", "").TrimEnd();
                string want = "YOUR WORDS TO THE COMMANDER WHO LEADS YOUR ARMIES AGAINST THE HUMAN PLAYER (2 of 12)\n- Khamûl [lord_3_1]: \"Take the bridge.\"; retreat once 3,000 men or 40 percent are lost" + NotHeld + "; until " + In(Now + 48) + ". Given " + In(Now) + ".\n- the whole realm: " + CostsNothing + "; until you change or end it. Given " + In(Now - 53) + ".";
                Check(page == want, "battle-word.page: the words in force, each with whom it is for, when it was given and how long it holds (" + page.Replace("\n", " / ") + ")");
                Take(b, "{'for': 'town_V2', 'say': 'B.'}", Now - 1); Take(b, "{'for': 'lord_3_2', 'say': 'A.'}", Now - 4); Take(b, "{'for': 'castle_B', 'say': 'C.', 'until': 3}", Now - 9);
                string[] heads = (b.Page(Now - 8) ?? "").Replace("\r", "").Split('\n').Where(l => l.StartsWith("- ")).Select(l => l.Split(':')[0]).ToArray();
                Check(heads.SequenceEqual(new[] { "- Uvatha [lord_3_2]", "- " + Khamul, "- Caras [castle_B]", "- Osgiliath [town_V2]", "- the whole realm" }), "contract 7: lords first, then places, then the realm, the oldest first within each (" + string.Join(", ", heads) + ")");
                page = b.Page(Now) ?? "";
                Check(page.Contains("(4 of 12)") && !page.Contains("Caras"), "battle-word.page: one whose time is up is gone from it (" + page.Split('\n')[0] + ")");
            }

            // ---------- 4. which one counts ----------

            private static BattleWord W(string of, string kind, string say = "Go.", double? until = null, double? x = null, double? y = null, int? men = null, double? percent = null, bool costs = false, string name = null) =>
                new BattleWord { For = of, Kind = kind, Name = name ?? (kind == "realm" ? null : "N " + of), Say = say, Until = until, X = x, Y = y, LossesMen = men, LossesPercent = percent, AtAllCosts = costs, Hours = Now, Load = Load, Campaign = Camp, Poke = 1 };

            public void Counts()
            {
                BattleWord realm = W("realm", "realm"), lord = W("lord_3_1", "lord"), other = W("lord_3_2", "lord"), town = W("town_V2", "place", x: 300, y: 300), far = W("castle_B", "place", x: 310, y: 300);
                BattleWord[] all = { realm, far, town, other, lord };
                Check(BattleWord.Counts(all, Now, "lord_3_1", "town_V2", 300, 300) == lord, "battle-word.one-counts: of several that fit the one for the leading lord counts");
                Check(BattleWord.Counts(all, Now, "lord_7", "town_V2", 300, 300) == town, "battle-word.one-counts: without one for him that for the place");
                Check(BattleWord.Counts(all, Now, "lord_7", null, 500, 500) == realm && BattleWord.Counts(all, Now, null, null, 500, 500) == realm, "battle-word.one-counts: without either that for the realm, also where no lord leads");
                Check(BattleWord.Counts(new[] { other, town }, Now, "lord_7", null, 500, 500) == null, "battle-word.one-counts: none fits: none counts");
                Check(BattleWord.Counts(new BattleWord[0], Now, "lord_3_1", "town_V2", 300, 300) == null, "battle-word.one-counts: there is none at all");
                Check(BattleWord.Counts(new[] { W("lord_3_1", "lord", until: Now), realm }, Now, "lord_3_1", null, 0, 0) == realm, "battle-word.stands: his word's time is up in this very hour: the next that fits counts");
                Check(BattleWord.Counts(new[] { far, town }, Now, "lord_7", "castle_B", 300.5, 300) == far, "contract 4: the battle is at Caras, though Osgiliath lies nearer to it: the one for Caras counts");
                Check(BattleWord.Counts(all.Reverse(), Now, "lord_3_1", "town_V2", 300, 300) == lord, "contract 4: whatever their order in the list");
            }

            public void CountsNear()
            {
                BattleWord a = W("p1", "place", x: 100, y: 100), b = W("p2", "place", x: 108, y: 100), realm = W("realm", "realm");
                BattleWord[] all = { realm, a, b };
                Check(BattleWord.Near == 6, "battle-word.place-near: within 6 of the place");
                Check(BattleWord.Counts(all, Now, null, null, 94, 100) == a && BattleWord.Counts(all, Now, null, null, 93.9, 100) == realm, "battle-word.place-fits: a battle in the open exactly 6 from it is at it, one 6.1 away isn't");
                Check(BattleWord.Counts(all, Now, null, null, 103.9, 100) == a && BattleWord.Counts(all, Now, null, null, 104.1, 100) == b, "battle-word.place-fits: between two the nearest one's word counts");
                Check(BattleWord.Counts(all, Now, null, null, 95.8, 104.2) == a && BattleWord.Counts(all, Now, null, null, 95.7, 104.3) == realm, "battle-word.place-fits: as the crow flies, not by each side");
                Check(BattleWord.Counts(new[] { W("town_V2", "place"), realm }, Now, null, null, 100, 100) == realm, "contract 4: a place nobody knows the spot of counts only for a battle at it");
                Check(BattleWord.Counts(all, Now, null, "town_Q", 100, 100) == a, "contract 4: a battle at a town without a word of its own, close to a place with one: that one counts");
            }

            // ---------- 5. what the commander reads ----------

            private static readonly Dictionary<string, string> Names = new Dictionary<string, string> { ["lord_3_1"] = "Khamûl", ["castle_B"] = "Caras", ["town_V2"] = "Osgiliath" };
            private const string Binds = "It binds you like an order. If you go against it, say why in \"against_word\": your realm's agent reads that after the battle.",
                                 Are = " Lost are the fallen and those who panic and run off the field, not men who leave it on a \"retreat\". You are woken when it has come to that.", AllMen = " All your men are those on the field and those still to come.",
                                 NoWord = "Your realm's agent has given no word for this battle. You go by your own judgement.";

            public void Same()
            {
                BattleWord a = W("realm", "realm", men: 3000);
                Check(BattleWord.Same(null, null) && !BattleWord.Same(a, null) && !BattleWord.Same(null, a), "contract 4, Same: none and none are the same, one and none aren't");
                BattleWord b = W("realm", "realm", men: 3000); b.Hours = Now + 5; b.Poke = 7;
                Check(BattleWord.Same(a, b), "contract 4, Same: only their dates differ");
                foreach (var (what, c) in new[] { ("its text", W("realm", "realm", "Stay.", men: 3000)), ("its number", W("realm", "realm", men: 3001)), ("a share beside it", W("realm", "realm", men: 3000, percent: 40)),  ("whom it is for", W("lord_3_1", "lord", men: 3000)), ("no text", W("realm", "realm", null, men: 3000)) })
                    Check(!BattleWord.Same(a, c), "contract 4, Same: another one in " + what);
                Check(!BattleWord.Same(W("realm", "realm"), W("realm", "realm", costs: true)), "contract 4, Same: another one in at all costs");
            }

            private static void Reads(string rule, string what, List<string> got, params string[] want) => Check(got != null && got.SequenceEqual(want), rule + ": " + what + " (" + (got == null ? "nothing" : string.Join(" / ", got)) + (got != null && got.SequenceEqual(want) ? "" : ", and not " + string.Join(" / ", want)) + ")");

            public void Told()
            {
                Reads("battle-word.told", "there is none: it is told so, and goes by its own judgement", BattleWord.Told(null, true, Names), NoWord);
                Reads("battle-word.told", "a text for the whole realm", BattleWord.Told(W("realm", "realm", "Hold back."), true, Names), "For the whole realm, given " + In(Now) + ": \"Hold back.\"", Binds);
                Reads("battle-word.told", "one for a lord, with an id in it", BattleWord.Told(W("lord_3_1", "lord", "Take [castle_B] first.", name: "Khamûl"), true, Names), "For every army that Khamûl leads, given " + In(Now) + ": \"Take Caras [castle_B] first.\"", Binds);
                Reads("battle-word.told", "one for a place, without a text, at all costs", BattleWord.Told(W("town_V2", "place", null, costs: true, name: "Osgiliath"), true, Names), "For battles at or near Osgiliath, given " + In(Now) + ".", "At all costs: in this battle you have no \"retreat\".", Binds);
                List<string> bare = BattleWord.Told(W("realm", "realm", "Go."), true, null);
                Check(bare != null && bare.Count == 2, "contract: without names it reads it all the same (" + (bare == null ? "nothing" : bare[0]) + ")");
            }

            public void ToldLosses()
            {
                string head = "For the whole realm, given " + In(Now) + ".";
                Reads("battle-word.losses", "a number of men", BattleWord.Told(W("realm", "realm", null, men: 3000), true, Names), head, "You are to retreat once 3000 of your men are lost." + Are, Binds);
                Reads("battle-word.losses", "a share", BattleWord.Told(W("realm", "realm", null, percent: 40), true, Names), head, "You are to retreat once 40 percent of all your men are lost." + AllMen + Are, Binds);
                Reads("battle-word.losses", "both", BattleWord.Told(W("realm", "realm", null, men: 3000, percent: 12.5), true, Names), head, "You are to retreat once 3000 of your men or 12.5 percent of them all are lost, whichever comes first." + AllMen + Are, Binds);
                foreach (var (w, s) in new[] { (W("realm", "realm", null, men: 3000), "3000 men"), (W("realm", "realm", null, percent: 40), "40 percent"), (W("realm", "realm", null, men: 3000, percent: 40), "3000 men or 40 percent") })
                    Reads("battle-word.no-retreat-there", "losses where the battle allows no retreat", BattleWord.Told(w, false, Names), head, "It names losses at which to retreat (" + s + "), but in this battle there is no \"retreat\", so that doesn't hold.", Binds);
                // 0.45.1: a text can say it too
                Reads("battle-word.no-retreat-there", "a text, where the battle allows no retreat", BattleWord.Told(W("realm", "realm", "Draw off when it gets hard."), false, Names), "For the whole realm, given " + In(Now) + ": \"Draw off when it gets hard.\"", TextDoesntHold, Binds);
                Reads("battle-word.no-retreat-there", "a text that says nothing of a retreat: the same, nobody reads its meaning", BattleWord.Told(W("lord_3_1", "lord", "Take [castle_B] first.", name: "Khamûl"), false, Names), "For every army that Khamûl leads, given " + In(Now) + ": \"Take Caras [castle_B] first.\"", TextDoesntHold, Binds);
                Reads("battle-word.no-retreat-there", "a text and losses, where the battle allows no retreat", BattleWord.Told(W("realm", "realm", "Draw off when it gets hard.", men: 3000), false, Names), "For the whole realm, given " + In(Now) + ": \"Draw off when it gets hard.\"", "It names losses at which to retreat (3000 men), but in this battle there is no \"retreat\", so that doesn't hold.", TextDoesntHold, Binds);
                Reads("contract 5", "a text and at all costs, where the battle allows no retreat: that says it already", BattleWord.Told(W("realm", "realm", "Take it.", costs: true), false, Names), "For the whole realm, given " + In(Now) + ": \"Take it.\"", ToldCosts, Binds);
                Reads("battle-word.no-retreat-there", "at all costs alone: nothing changes", BattleWord.Told(W("town_V2", "place", null, costs: true, name: "Osgiliath"), false, Names), "For battles at or near Osgiliath, given " + In(Now) + ".", ToldCosts, Binds);
                Reads("contract 5", "no word, where the battle allows no retreat", BattleWord.Told(null, false, Names), NoWord);
                foreach (BattleWord w in new[] { W("realm", "realm", "Hold."), W("realm", "realm", "Hold.", men: 10), W("realm", "realm", null, men: 10), W("realm", "realm", "Hold.", costs: true) })
                    Check(!BattleWord.Told(w, true, Names).Any(l => l.Contains("There is no \"retreat\" in this battle")), "contract 5: where the battle allows a retreat nothing of that is said (" + string.Join(" / ", BattleWord.Told(w, true, Names)) + ")");
                Reads("battle-word.told-changed", "a text that came while the field was loading, and the battle allows no retreat", BattleWord.Changed(null, W("realm", "realm", "Draw off."), false, Names), "This changed while the field was loading, and is what holds now.", "For the whole realm, given " + In(Now) + ": \"Draw off.\"", TextDoesntHold, Binds);
            }

            public void ToldChanged()
            {
                BattleWord a = W("realm", "realm", "Go."), b = W("lord_3_1", "lord", "Stay.", name: "Khamûl");
                Check(BattleWord.Changed(a, W("realm", "realm", "Go."), true, Names) == null && BattleWord.Changed(null, null, true, Names) == null, "battle-word.told-changed: nothing has changed: nothing is said");
                const string changed = "This changed while the field was loading, and is what holds now.";
                Reads("battle-word.told-changed", "another word holds now: the whole of it", BattleWord.Changed(a, b, true, Names), new[] { changed }.Concat(BattleWord.Told(b, true, Names)).ToArray());
                Reads("battle-word.told-changed", "there was none before", BattleWord.Changed(null, b, true, Names), new[] { changed }.Concat(BattleWord.Told(b, true, Names)).ToArray());
                Reads("battle-word.told-changed", "it was taken back", BattleWord.Changed(a, null, true, Names), "Your realm's agent has taken its word back while the field was loading. You go by your own judgement.");
            }

            // ---------- 6. in the fight ----------

            public void Reached()
            {
                var c = new BattleWordCount(W("realm", "realm", men: 3000, percent: 40), true, 11772);
                Check(c.At == 3000 && !c.Reached && c.Passed() == null, "battle-word.losses: 3,000 men or 40 percent of 11,772: the number comes first (" + c.At + ")");
                Check(c.Look(2500, 499, 400) == null && !c.Reached && c.Lost == 2999 && c.Passed() == null, "battle-word.lost-men: 2,500 fell and 499 ran off in panic: one short of it (" + c.Lost + ")");
                string cause = c.Look(2512, 500, 412.4);
                Check(cause == "the losses in your realm's word are reached: 3012 of your 11772 men are lost, and it named 3000 men or 40 percent" && c.Reached && Math.Abs(c.Since - 412.4) < 1e-6, "battle-word.reached: it is woken for that, with the numbers (" + Q(cause) + ")");
                Check(c.Look(2600, 500, 413) == null && c.Look(3000, 600, 500) == null, "battle-word.reached: once");
                c.Look(2800, 550, 520);
                string passed = c.Passed();
                Check(passed == "The losses in your realm's word are passed since 412 s; 3350 of your 11772 men are lost by now.", "battle-word.reached: from then on each wake says since when, and how many are lost by now (" + Q(passed) + ")");
                c.Look(-1, 550, 530); c.Look(2800, -1, 531);
                Check(c.Lost == 3350 && c.Reached, "contract 6: a look at which a number isn't known changes nothing (" + c.Lost + ")");
            }

            public void ReachedByShare()
            {
                foreach (var (share, all, men, at) in new (double, int, int?, int)[] { (40, 11772, null, 4709), (40, 11772, 6000, 4709), (25, 1000, null, 250), (1, 10, null, 1), (99, 3, null, 3), (12.5, 1000, null, 125), (33, 100, null, 33), (7, 100, null, 7), (40, 0, 500, 500), (40, -1, 500, 500), (40, -1, null, -1), (40, 0, null, -1) })
                {
                    var c = new BattleWordCount(W("realm", "realm", men: men, percent: share), true, all);
                    Check(c.At == at, "battle-word.losses: " + share.ToString(CultureInfo.InvariantCulture) + " percent of " + all + (men == null ? "" : ", or " + men + " men") + ": at " + at + " (" + c.At + ")");
                }
                var d = new BattleWordCount(W("realm", "realm", men: 500, percent: 40), true, -1);
                string cause = d.Look(500, 0, 10);
                Check(cause == "the losses in your realm's word are reached: 500 of your men are lost, and it named 500 men or 40 percent", "contract 6: how many men it has isn't known: the number counts, and that is left out (" + Q(cause) + ")");
            }

            public void NotCounted()
            {
                foreach (var (rule, what, w, may) in new[]
                {
                    ("contract 6", "there is no word", null, true), ("contract 6", "it names no losses", W("realm", "realm"), true), ("battle-word.at-all-costs", "at all costs", W("realm", "realm", costs: true), true),
                    ("battle-word.no-retreat-there", "it names losses, and the battle allows no retreat", W("realm", "realm", men: 10), false), ("battle-word.no-retreat-there", "a share, in a storm", W("realm", "realm", percent: 1), BattleRetreat.Not("storm of a castle or town", "attacker", true) == null), ("battle-word.no-retreat-there", "three thousand men, and it attacks in the open", W("realm", "realm", men: 3000), BattleRetreat.Not("field battle", "attacker", false) == null)
                })
                {
                    var c = new BattleWordCount(w, may, 1000);
                    Check(c.At == -1 && c.Look(900, 50, 100) == null && !c.Reached && c.Passed() == null, rule + ": " + what + ": nothing is counted, and it isn't woken for losses (" + c.At + ")");
                }
            }

            public void CountByChance()
            {
                var rnd = new Random(3012); int wrong = 0; string first = null;
                for (int k = 0; k < 2000; k++)
                {
                    int all = rnd.Next(5) == 0 ? -1 : rnd.Next(1, 12000); int? men = rnd.Next(3) == 0 ? (int?)null : rnd.Next(1, 6000); double? share = men == null || rnd.Next(2) == 0 ? rnd.Next(1, 100) : (double?)null;
                    var c = new BattleWordCount(W("realm", "realm", men: men, percent: share), true, all);
                    int at = Math.Min(men ?? int.MaxValue, share != null && all > 0 ? (int)((share.Value * all + 99) / 100) : int.MaxValue), fell = 0, ran = 0, causes = 0; double since = -1;
                    if (at == int.MaxValue) at = -1;
                    for (double t = 0; t < 100; t += 1) { fell += rnd.Next(150); ran += rnd.Next(20); bool now = at > 0 && fell + ran >= at; if (now && since < 0) since = t; if (c.Look(fell, ran, t) != null) { causes++; if (since != t) causes = 99; } if (c.Reached != now || (c.Passed() != null) != now) causes = 99; }
                    if (c.At == at && causes == (since < 0 ? 0 : 1)) continue;
                    wrong++; first = first ?? men + " men, " + share + " percent of " + all + ": at " + c.At + " and not " + at + ", " + causes + " causes";
                }
                Check(wrong == 0, "battle-word.reached: two thousand battles by chance: woken once, at the look at which it is reached (" + wrong + " otherwise" + (first == null ? "" : ", first " + first) + ")");
            }

            public void AtAllCosts()
            {
                const string no = "your realm's word is to win here at all costs, so there is no \"retreat\"";
                Check(BattleWord.NoRetreat == no, "contract 4: the reason has the contract's words (" + Q(BattleWord.NoRetreat) + ")");
                var o = new BattleOrder { Formation = "infantry", Do = "go", Then = new BattleOrder { Do = "retreat" } };
                Check(BattleRetreat.Not(new BattleOrder { Formation = "infantry", Do = "retreat" }, BattleWord.NoRetreat) == no && BattleRetreat.Cut(o, BattleWord.NoRetreat) && o.Then == null, "battle-word.at-all-costs: a retreat is refused with that reason, as an order and as a next one");
                BattleWritten w = BattleWritten.Read("{\"name\": \"away\", \"start\": \"a\", \"steps\": {\"a\": {\"order\": {\"do\": \"retreat\"}, \"rules\": [{\"if\": \"false\", \"end\": true}]}}}", out _);
                string step = w == null ? null : BattleRetreat.Not(w, BattleWord.NoRetreat);
                Check(step == "its step \"a\" gives \"retreat\", and " + no, "battle-word.at-all-costs: and as a step of a written order (" + Q(step) + ")");
            }

            // ---------- what became of it ----------

            private static BattleWordCount C(BattleWord w, int fallen, int ran, double t, int all = 11772, bool may = true) { var c = new BattleWordCount(w, may, all); c.Look(fallen, ran, t); return c; }

            public void Became()
            {
                void Is(string rule, string what, string got, string want) => Check(got == want, rule + ": " + what + " (" + Q(got) + (got == want ? "" : ", and not " + Q(want)) + ")");
                BattleWord text = W("realm", "realm", "Hold back."), both = W("lord_3_1", "lord", "Take the bridge.", men: 3000, percent: 40, name: "Khamûl"), costs = W("town_V2", "place", null, costs: true, name: "Osgiliath");
                Check(BattleWord.Became(null, true, null, 0, null, null) == null, "battle-report.word-kept: no word counted: nothing is said of one");
                Is("battle-report.word-kept", "a text alone", BattleWord.Became(text, true, C(text, 10, 0, 5), 0, null, null), "Your word for the whole realm counted in it: \"Hold back.\".");
                Is("battle-report.word-kept", "it went against it", BattleWord.Became(text, true, C(text, 10, 0, 5), 0, null, "They came to us."), "Your word for the whole realm counted in it: \"Hold back.\". Why it went against your word: \"They came to us.\"");
                Is("battle-report.word-kept", "at all costs, without a text", BattleWord.Became(costs, true, C(costs, 10, 0, 5), 0, null, null), "Your word for Osgiliath counted in it. It was to be won at all costs.");
                Is("battle-report.word-kept", "at all costs, and a retreat was refused once", BattleWord.Became(costs, true, C(costs, 10, 0, 5), 1, null, null), "Your word for Osgiliath counted in it. It was to be won at all costs. Your commander asked for a retreat once and was refused.");
                Is("battle-report.word-kept", "twice, and it said why", BattleWord.Became(costs, true, C(costs, 10, 0, 5), 2, null, "We were beaten."), "Your word for Osgiliath counted in it. It was to be won at all costs. Your commander asked for a retreat 2 times and was refused. Why it went against your word: \"We were beaten.\"");
                const string head = "Your word for Khamûl counted in it: \"Take the bridge.\". ";
                Is("battle-word.no-retreat-there", "losses where no retreat was allowed", BattleWord.Became(both, false, C(both, 5000, 0, 5, may: false), 0, null, null), head + "It named losses at which to retreat (3,000 men or 40 percent), but this battle allowed no retreat, so that didn't hold.");
                Is("battle-word.no-retreat-there", "a text where no retreat was allowed", BattleWord.Became(text, false, C(text, 10, 0, 5, may: false), 0, null, null), "Your word for the whole realm counted in it: \"Hold back.\". This battle allowed no retreat.");
                Is("battle-word.no-retreat-there", "the same, and it went against it", BattleWord.Became(text, false, C(text, 10, 0, 5, may: false), 0, null, "It could not."), "Your word for the whole realm counted in it: \"Hold back.\". This battle allowed no retreat. Why it went against your word: \"It could not.\"");
                Is("contract battle-report 3", "at all costs where no retreat was allowed: as before", BattleWord.Became(costs, false, C(costs, 10, 0, 5, may: false), 0, null, null), "Your word for Osgiliath counted in it. It was to be won at all costs.");
                Is("battle-report.word-kept", "losses that weren't reached", BattleWord.Became(both, true, C(both, 2000, 210, 5), 0, null, null), head + "The losses it named (3,000 men or 40 percent) weren't reached: 2,210 men were lost.");
                Is("battle-report.word-kept", "not reached, and it retreated all the same", BattleWord.Became(both, true, C(both, 2000, 210, 5), 0, 431.2, null), head + "The losses it named (3,000 men or 40 percent) weren't reached: 2,210 men were lost. Your commander's whole army retreated from 431 s on.");
                BattleWordCount c = C(both, 2900, 112, 412.3); c.Look(3200, 150, 600);
                Is("battle-report.word-kept", "reached, and it retreated", BattleWord.Became(both, true, c, 0, 431, null), head + "The losses it named (3,000 men or 40 percent) were reached after 412 s, and 3,350 men were lost in the end. Your commander's whole army retreated from 431 s on.");
                Is("battle-word.binds", "reached, it went on and said why", BattleWord.Became(both, true, c, 0, null, "They were nearly broken."), head + "The losses it named (3,000 men or 40 percent) were reached after 412 s, and 3,350 men were lost in the end. Your commander went on. Why it went against your word: \"They were nearly broken.\"");
                Is("battle-word.binds", "reached, it went on without a word", BattleWord.Became(both, true, c, 0, null, null), head + "The losses it named (3,000 men or 40 percent) were reached after 412 s, and 3,350 men were lost in the end. Your commander went on. It gave no reason.");
                Is("contract battle-report 3", "the fight never began: nothing is said of losses", BattleWord.Became(both, true, null, 0, null, null), head.TrimEnd());
                string longer = string.Concat(Enumerable.Repeat("bridge ", 60)).Trim(), got = BattleWord.Became(W("realm", "realm", longer), true, null, 0, null, null) ?? "";
                int a = got.IndexOf('"'), z = got.LastIndexOf('"'); string cut = a >= 0 && z > a ? got.Substring(a + 1, z - a - 1) : "";
                Check(cut.EndsWith("...") && cut.Length <= 204 && cut.Length > 180 && longer.StartsWith(cut.Substring(0, cut.Length - 3).TrimEnd()) && cut.Substring(0, cut.Length - 3).TrimEnd().EndsWith("bridge"), "contract battle-report 3: a text of over 200 characters is cut at a space, with three points (" + cut.Length + ": " + Q(cut) + ")");
            }

            public void AgainstWord()
            {
                BattleAnswer a = BattleAnswers.Read("{\"wake\": 4, \"against_word\": \" They were nearly broken. \", \"orders\": [{\"formation\": \"infantry\", \"do\": \"charge\"}]}");
                Check(a.AgainstWord != null && a.AgainstWord.Trim() == "They were nearly broken." && a.Orders.Count == 1 && a.Faults.Count == 0, "battle-word.binds: why it goes against the word stands beside its orders (" + Q(a.AgainstWord) + "; " + string.Join("; ", a.Faults) + ")");
                a = BattleAnswers.Read("{\"wake\": 4, \"against_word\": \"No.\"}");
                Check(a.AgainstWord == "No." && !a.Leads, "contract 6: alone it doesn't make the commander lead (" + Q(a.AgainstWord) + ", " + a.Leads + ")");
                Check(BattleAnswers.Read("{\"wake\": 4}").AgainstWord == null && BattleAnswers.Read("{\"wake\": 4, \"against_word\": \"\"}").AgainstWord == null && BattleAnswers.Read("{\"wake\": 4, \"against_word\": null}").AgainstWord == null, "contract 6: without one, or with an empty one, there is none");
            }
        }

        // ---------- on its way in the answer of a realm's agent ----------

        /// <summary>The word in the answer itself: laid into the folder of a realm's agent, read by the module, and answered in its receipts.</summary>
        private static void BattleWordChannelTests(string root)
        {
            var bench = new BattleWordChannel(root);
            try { bench.Run(); }
            catch (Exception e) { Check(false, "contract 9: the word on its way ended early: " + e.ToString().Replace("\r\n", " | ")); }
        }

        private sealed class BattleWordChannel
        {
            private readonly string _dir;
            private double _hours = 260000;
            private int _poke = 91000;
            public BattleWordChannel(string root) { _dir = Path.Combine(root, "word_orcs"); }

            private void Stage(string mode)
            {
                while (Background.ToMain.TryDequeue(out _)) { }
                Brain.Reset("smoketest-word-" + mode, double.NaN, new List<AgentConfig> { AgentConfig.FromSettings("orcs", _dir, mode, "all") }, null);
                _hours += 24;
                PartyRow Lord(string id, string name, float x, string faction = "orcs") => new PartyRow { Id = "p_" + id, Leader = "lord_" + id, Name = name, Faction = faction, Kind = "lord", Men = 300, SizeLimit = 400, Strength = 400, Speed = 5, FoodDays = 20, X = x, Y = 100, Doing = "Hold", Spottable = true };
                Brain.OnHour(ToolWorld(_hours, Lord("bolg", "Bolg", 104), Lord("azog", "Azog", 130), Lord("hal", "Halbarad", 300, "player_k")));
                Files.FlushAll();
                Thread.Sleep(1500);   // an answer written before the session began is set aside unread
            }

            private string Receipts => ReadIf(Path.Combine(_dir, "receipts.log"));

            /// <summary>One answer with this in it; what the receipts say of it, a line each.</summary>
            private (int N, string[] Said, bool Done) Give(string body)
            {
                int n = ++_poke, before = Receipts.Length;
                AgentChannel.For("orcs").OnPoke(n, _hours, new List<Trigger> { new Trigger { Hours = _hours, Kind = "quiet_day", Text = "A full day." } }, "report");
                string file = "poke-" + n + ".json", path = Path.Combine(_dir, "orders", file);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, "{\"poke\": " + n + ", " + body.Replace('\'', '"') + "}");
                File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddSeconds(-0.8));
                Files.FlushAll();
                AgentChannel.Scan();
                Files.FlushAll();
                string all = Receipts;
                return (n, all.Substring(Math.Min(before, all.Length)).Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToArray(), !File.Exists(path));
            }
            private static string Show(string[] said) => said.Length == 0 ? "no line" : string.Join(" / ", said);
            private static bool Line(string[] said, int n, int i, string who, string rest) => said.Any(l => l.EndsWith("poke #" + n + ", poke-" + n + ".json word " + i + " (" + who + "): " + rest, StringComparison.Ordinal));

            public void Run()
            {
                foreach (string mode in new[] { "live", "shadow" })
                {
                    Stage(mode);
                    var t = Give("'battle_word': [{'for': 'lord_bolg', 'say': 'Take the bridge.', 'losses_men': 3000}, {'for': 'castle_orc', 'at_all_costs': true}, {'for': 'lord_hal', 'say': 'Go.'}]");
                    Check(t.Done && Line(t.Said, t.N, 1, "Bolg [lord_bolg]", "KEPT. \"Take the bridge.\"; retreat once 3,000 men are lost, which doesn't hold: no battle against him has a retreat; until you change or end it."), "battle-word.at-once: " + mode + ": an answer with nothing but words is read, and its first word kept (" + Show(t.Said) + ")");
                    Check(t.Said.Any(l => l.Contains("word 2 (Orc Castle [castle_orc]): KEPT. at all costs, which changes nothing: no battle against him has a retreat; until you change or end it. Of several that fit a battle")), "battle-word.answered: " + mode + ": the second for a castle, with what goes before what (" + Show(t.Said) + ")");
                    Check(t.Said.Any(l => l.Contains("word 3 (lord_hal): REFUSED. \"for\": lord_hal is no lord of yours")), "battle-word.only-realms: " + mode + ": the third is for a lord of mine: refused, and the others count all the same (" + Show(t.Said) + ")");
                    t = Give("'orders': [{'lord': 'lord_azog', 'do': 'hold'}], 'battle_word': {'for': 'realm', 'say': 'Hold back.', 'losses': 3}");
                    Check(t.Said.Any(l => l.Contains("word 1 (the whole realm): KEPT. \"Hold back.\"; until you change or end it. Nobody knows these parts, and they are left out: \"losses\".")), "contract 2: " + mode + ": one object where the list belongs, beside an order (" + Show(t.Said) + ")");
                    t = Give("'battle_word': [{'for': 'p_bolg', 'say': 'Wait.'}, {'for': 'realm', 'end': true}]");
                    Check(t.Said.Any(l => l.Contains("word 1 (Bolg [lord_bolg]): CHANGED. \"Wait.\"")) && Line(t.Said, t.N, 2, "the whole realm", "ENDED. ended, as you asked."), "battle-word.answered: " + mode + ": changed by his party's id, and one ended (" + Show(t.Said) + ")");
                }
            }
        }
    }
}
