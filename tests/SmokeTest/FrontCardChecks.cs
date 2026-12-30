using System;
using System.Collections.Generic;
using System.Linq;
using BannerlordAgents;
using BannerlordAgents.Tools;
using Newtonsoft.Json.Linq;

namespace SmokeTest
{
    internal static partial class Program
    {
        // the orc front: Imladris Gate and Hollin are held, Nanduhirion may be taken, Caradhras is 41 from it as on the real map
        private static readonly Dictionary<string, double[]> FrontPlaces = new Dictionary<string, double[]>
        {
            ["town_R1"] = new double[] { 100, 100 }, ["castle_R2"] = new double[] { 130, 100 }, ["town_MM3"] = new double[] { 160, 100 }, ["castle_CA"] = new double[] { 201, 100 },
            ["village_R1_1"] = new double[] { 105, 104 }, ["town_FAR"] = new double[] { 600, 600 }, ["castle_HOME"] = new double[] { 300, 100 }, ["castle_FOE"] = new double[] { 310, 100 }, ["village_OUT"] = new double[] { 305, 100 }, ["castle_ORC"] = new double[] { 150, 90 }
        };
        private static readonly Dictionary<string, string> FrontNames = new Dictionary<string, string>
        {
            ["town_R1"] = "Imladris Gate", ["castle_R2"] = "Hollin", ["town_MM3"] = "Nanduhirion", ["castle_CA"] = "Caradhras", ["town_FAR"] = "Dale", ["castle_HOME"] = "Imnagath", ["castle_ORC"] = "Sirannon",
            ["lord_1"] = "Osven", ["lord_2"] = "Berelach", ["lord_3"] = "Górli", ["lord_4"] = "Halbarad", ["lord_5"] = "Beleg", ["lord_9"] = "Elrohir", ["lord_c"] = "Ioreth", ["me"] = "Mert",
            ["orc_near"] = "Vugra", ["orc_far"] = "Kisha"
        };

        private static FrontWorld FrontMade()
        {
            var ours = new HashSet<string> { "town_R1", "castle_R2", "village_R1_1", "castle_HOME", "town_FAR", "village_OUT" };
            var parties = new Dictionary<string, double[]> { ["orc_near"] = new double[] { 170, 110 }, ["orc_far"] = new double[] { 500, 100 } };
            var lords = new Dictionary<string, double[]> { ["lord_1"] = new double[] { 100, 100 }, ["lord_2"] = new double[] { 100, 101 }, ["lord_3"] = new double[] { 290, 100 }, ["lord_9"] = new double[] { 101, 100 } };
            double[] At(Dictionary<string, double[]> d, string id) => id != null && d.TryGetValue(id, out double[] p) ? p : null;
            return new FrontWorld
            {
                Player = "me", ClanLords = new HashSet<string> { "lord_c" }, IsLord = l => FrontNames.ContainsKey(l) && l.StartsWith("lord_"), LeadsNow = l => l != "lord_5", IsPlace = FrontPlaces.ContainsKey, Ours = ours.Contains,
                PlaceAt = p => At(FrontPlaces, p), LordAt = l => At(lords, l), PartyAt = p => At(parties, p), Name = id => FrontNames.TryGetValue(id, out string n) ? n : id
            };
        }

        /// <summary>The same world as the game fills it: a place or lord however it was written, and who marches in whose army. lord_1 leads lord_2 and lord_9, who isn't of the task; lord_3 leads lord_4; lord_c marches in mine.</summary>
        private static FrontWorld FrontKnown()
        {
            FrontWorld w = FrontMade();
            w.Id = word =>
            {
                List<string> all = FrontPlaces.Keys.Concat(FrontNames.Keys).Distinct().Where(id => string.Equals(id, word, StringComparison.OrdinalIgnoreCase) || (FrontNames.TryGetValue(id, out string n) && Text.Plain(n) == Text.Plain(word))).ToList();
                return all.Count == 1 ? all[0] : null;
            };
            w.NearestOurs = at => new[] { "town_R1", "castle_R2", "castle_HOME" }.OrderBy(p => Math.Abs(FrontPlaces[p][0] - at[0]) + Math.Abs(FrontPlaces[p][1] - at[1])).First();
            var armies = new[] { new[] { "lord_1", "lord_2", "lord_9" }, new[] { "lord_3", "lord_4" }, new[] { "me", "lord_c" } };
            w.ArmyOf = l => armies.FirstOrDefault(a => a.Contains(l));
            return w;
        }

        private const string FrontWritten = "{\"name\": \"orc front\", \"goal\": \"hold the pass and take Nanduhirion\", \"hold\": [\"town_R1\", \"castle_R2\"], \"take\": [\"town_MM3\"], \"places\": [], "
                                            + "\"lords\": [\"lord_1\", \"lord_2\", \"lord_3\", \"lord_4\", \"lord_5\"], \"clan_lords\": false, \"pull_back\": 0.8, \"stay\": 2, \"report_days\": 2, \"ends_when\": \"Nanduhirion is ours\"}";

        private static FrontCard FrontOf(string json) => FrontCard.Read(JObject.Parse(json), FrontMade(), out _);

        private static int FrontOwnAlone()
        {
            Library.SwapForTest("defend", ToolDef.FromJson(System.IO.File.ReadAllText(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Fixtures", "defend-0.15.json")), "defend"));
            FrontCardChecks();
            Console.WriteLine(_failures == 0 ? "\nALL OF THESE CHECKS PASSED" : "\n" + _failures + " CHECK(S) FAILED");
            return _failures == 0 ? 0 : 1;
        }

        /// <summary>The card of a task I hand over, how it begins, changes and ends, and which orders it allows (unit front-card).</summary>
        private static void FrontCardChecks()
        {
            FrontCardReadChecks();
            FrontCardIdChecks();
            FrontCardSettingsChecks();
            FrontBookChecks();
            FrontRulesWhomWhere();
            FrontRulesVerbs();
            FrontRulesLimit();
            FrontRulesGuards();
            FrontRulesIds();
            FrontRulesFields();
            FrontRulesNumbers();
            FrontRulesArmies();
        }

        private static void FrontCardReadChecks()
        {
            FrontWorld w = FrontMade();
            FrontCard c = FrontCard.Read(JObject.Parse(FrontWritten), w, out List<string> faults);
            Check(faults.Count == 0 && c.Hold.SequenceEqual(new[] { "town_R1", "castle_R2" }) && c.Take.Single() == "town_MM3" && c.Lords.Count == 5 && c.PullBack == 0.8 && c.Stay == 2 && c.ReportDays == 2 && !c.ClanLords,
                  "front card: what an answer writes is on it (" + string.Join("; ", faults) + ")");
            FrontCard few = FrontCard.Read(JObject.Parse("{\"name\": \"x\", \"goal\": \"y\", \"hold\": \"town_R1, [castle_R2]\", \"lords\": \"lord_1,lord_2, LORD_1\", \"pull_back\": \"0.5\"}"), w, out faults);
            Check(faults.Count == 0 && few.PullBack == 0.5 && few.Stay == 3 && few.ReportDays == 3 && few.Hold.Count == 2 && few.Lords.Count == 2, "front card: what is left out has the setting's value; a list may be one string, a number stand in quotes ("
                  + string.Join("; ", faults) + ")");
            // what can't stand, each by the name it is about
            string Faults(string change) { JObject o = JObject.Parse(FrontWritten); foreach (JProperty p in JObject.Parse(change).Properties()) o[p.Name] = p.Value; FrontCard.Read(o, w, out List<string> f); return string.Join("; ", f); }
            Check(Faults("{\"hold\": [\"town_X\"]}").Contains("town_X") && Faults("{\"hold\": [\"castle_ORC\"]}").Contains("Sirannon") && Faults("{\"lords\": [\"lord_77\"]}").Contains("lord_77") && Faults("{\"lords\": [\"me\"]}").Contains("your own party"),
                  "front card: a place or lord that doesn't exist, a place held that isn't ours, and my own party can't stand on it");
            Check(Faults("{\"lords\": [\"lord_c\"]}") == "" && Faults("{\"lords\": [\"lord_c\"], \"clan_lords\": true}") == "" && Faults("{\"lords\": [\"lord_5\"]}") == "",
                  "front card: a lord of my own clan may stand on it by name, whatever it says of my clan's lords; one who leads no party now too");
            string Lines(string change) { JObject o = JObject.Parse(FrontWritten); foreach (JProperty p in JObject.Parse(change).Properties()) o[p.Name] = p.Value; return string.Join("\n", FrontCard.Read(o, w, out _).Words(w)); }
            Check(Lines("{\"lords\": [\"lord_1\", \"lord_c\"]}").Contains("Osven and Ioreth (of your own clan)") && Lines("{\"lords\": [\"lord_1\", \"lord_c\"]}").Contains("own clan: no others") && Lines("{\"clan_lords\": true}").Contains("own clan: may be used")
                  && !Lines("{\"clan_lords\": true}").Contains("(of your own clan)"), "front card: its lines name a lord of my own clan as one, and say whether others of them may be used");
            Check(new[] { "name", "goal" }.All(k => Faults("{\"" + k + "\": null}").Contains(k)) && FrontCard.Read(JObject.Parse(FrontWritten.Replace("Nanduhirion is ours", " ")), w, out faults).Words(w).Last() == "Ends: " + FrontCard.EndsUsual && faults.Count == 0,
                  "front card: without a name or a goal there is no card; without an end it has the usual one");
            Check(Faults("{\"stay\": 2.5}").Contains("\"stay\"") && Faults("{\"stay\": 21}").Contains("20") && Faults("{\"pull_back\": 75}").Contains("\"pull_back\"") && Faults("{\"report_days\": \"often\"}").Contains("often") && Faults("{\"stay\": 0}") == ""
                  && Faults("{\"lords\": [], \"hold\": [], \"take\": [], \"goal\": \"\"}").Split(';').Length == 3, "front card: a number outside its setting's limits is named, not bent into them; without a goal, a place or a lord there is no card");
            string both = Faults("{\"hold\": [\"town_R1\", \"castle_ORC\"], \"take\": [\"castle_R2\", \"castle_HOME\", \"town_MM3\"]}");
            Check(both.Split(';').Length == 3 && both.Contains("Sirannon isn't ours") && both.Contains("Hollin is ours") && both.Contains("Imnagath is ours"), "front card: a place of ours can't be taken, and each that can't stand is named by itself (" + both + ")");
            FrontCard.Read(null, null, out faults);
            Check(faults.Count == 1, "front card: no card at all is a fault, not a crash");

            FrontCard again = FrontCard.Read(JObject.Parse(c.ToJson().ToString()), w, out _);
            again.Given = 9; again.Since = 99; again.Lords.Reverse();
            bool all = true;
            foreach (string change in new[] { "{\"name\": \"a\"}", "{\"goal\": \"a\"}", "{\"ends_when\": \"a\"}", "{\"hold\": [\"town_R1\"]}", "{\"take\": []}", "{\"places\": [\"castle_CA\"]}", "{\"lords\": [\"lord_1\"]}", "{\"clan_lords\": true}",
                                              "{\"pull_back\": 0.9}", "{\"stay\": 1}", "{\"report_days\": 5}" }) all &= !c.With(JObject.Parse(change), w, out List<string> f).Same(c) && f.Count == 0;
            Check(c.Same(again) && all && !c.Same(null), "front card: the same card written out again is the same; one that differs in any field isn't");

            string words = string.Join("\n", c.Words(w));
            Check(new[] { "orc front", "hold the pass", "Imladris Gate and Hollin", "at least 2 lords", "Nanduhirion", "Osven", "Górli", "80%", "every 2 days", "Nanduhirion is ours", "Beleg (leads no party now)", "own clan: not used" }.All(words.Contains)
                  && !words.Contains("_"), "front card: its lines say all it decides, with names (" + words.Replace("\n", " | ") + ")");
            Check(new FrontCard().Words(null).Count > 5, "front card: an empty one has lines too");
            FrontCard eight = FrontOf(FrontWritten.Replace("[\"town_R1\", \"castle_R2\"]", "[]").Replace("\"stay\": 2", "\"stay\": 8")), nine = FrontOf(FrontWritten.Replace("[\"town_R1\", \"castle_R2\"]", "[]").Replace("\"stay\": 2", "\"stay\": 9")), nobody = FrontOf(FrontWritten.Replace("[\"town_R1\", \"castle_R2\"]", "[]").Replace("\"stay\": 2", "\"stay\": 0"));
            Check(!eight.Same(nine) && eight.Words(w)[2].Contains("8 lords") && nine.Words(w)[2].Contains("9 lords") && nobody.Words(w)[2].Contains("no lord has to stay"), "front card: how many lords stay is read also on a card that holds no place yet (" + eight.Words(w)[2] + ")");
        }

        private static void FrontBookChecks()
        {
            FrontWorld w = FrontMade();
            FrontCard card = FrontOf(FrontWritten), other = FrontOf(FrontWritten.Replace("\"stay\": 2", "\"stay\": 1"));
            var b = new FrontBook { Name = w.Name };
            Check(b.Begin(null, 4, true, 3, 10) != null && b.Running == null && b.Shown == null, "front book: without a card nothing begins");
            Check(b.Begin(card, 5, true, 4, 10) != null && b.Running == null && card.Same(b.Shown), "front book: a card I haven't seen is shown, and waits");
            Check(b.Begin(card, 5, true, 5, 10) != null && b.Begin(null, 6, true, 4, 10) != null && b.Begin(null, 6, false, 5, 10) != null && b.Running == null, "front book: no yes from the answer that showed it, from words written before I could read it, or from what I didn't type");
            Check(b.Begin(other, 7, true, 6, 10) != null && b.Running == null && other.Same(b.Shown) && b.Begin(null, 8, true, 6, 10) != null, "front book: a card that differs from the one shown is shown first, and only a yes to that one counts");
            b.Show(other, 12);   // shown again, the same: I could read it since message 7
            Check(b.Begin(other, 9, true, 7, 11.5) == null && b.Running.Stay == 1 && b.Running.Given == 9 && b.Running.Since == 11.5 && b.Shown == null, "front book: my typed yes begins it as it was shown");
            b.Show(card, 10);
            string more = b.Begin(null, 11, true, 10, 12);
            Check(more != null && more.Contains("orc front") && more.Contains("end first") && b.Running.Stay == 1 && b.Shown != null, "front book: a second one isn't begun, and the answer names the one that runs (" + more + ")");

            // changes: mine at once, its own only on my yes
            b = new FrontBook { Name = w.Name };
            b.Show(card, 1);
            b.Begin(null, 2, true, 1, 5);
            Check(b.Change(JObject.Parse("{\"stay\": 4}"), 3, true, w) == null && b.Running.Stay == 4 && b.Running.Given == 3 && b.Running.Since == 5 && b.Running.Lords.Count == 5, "front book: what I change in typed words holds at once, and the rest of the card stays");
            Check(b.Change(JObject.Parse("{\"take\": [\"castle_ORC\"]}"), 4, false, w) != null && b.Running.Take.Single() == "town_MM3" && b.Shown.Take.Single() == "castle_ORC" && b.Shown.Stay == 4, "front book: a change of its own is shown and waits");
            Check(b.Begin(null, 5, true, 4, 50) == null && b.Running.Take.Single() == "castle_ORC" && b.Running.Since == 5 && b.Running.Given == 5 && b.Shown == null, "front book: my yes to a changed card changes the task that runs");
            string bad = b.Change(JObject.Parse("{\"lords\": [\"lord_1\", \"lord_77\"], \"stay\": 1}"), 6, true, w);
            Check(bad != null && bad.Contains("lord_77") && b.Running.Stay == 4 && b.Running.Lords.Count == 5 && b.Change(JObject.Parse("{\"holds\": []}"), 6, true, w) != null, "front book: a change that can't stand changes nothing (" + bad + ")");
            FrontWorld lost = FrontMade();
            lost.Ours = p => p != "town_R1";
            lost.IsLord = l => l != "lord_2";
            Check(b.Change(JObject.Parse("{\"report_days\": 6}"), 7, true, lost) == null && b.Running.ReportDays == 6 && b.Change(JObject.Parse("{\"take\": [], \"hold\": [\"castle_R2\", \"castle_ORC\"]}"), 8, true, FrontMade())?.Contains("Sirannon") == true,
                  "front book: a place lost since is no reason to refuse another change; a place to be held from now on is weighed");
            FrontWorld won = FrontMade();   // the task has taken Nanduhirion
            won.Ours = p => p == "town_MM3" || FrontMade().Ours(p);
            Check(b.Change(JObject.Parse("{\"take\": [\"castle_ORC\", \"castle_HOME\"]}"), 8, true, FrontMade())?.Contains("Imnagath is ours") == true && b.Running.Take.Single() == "castle_ORC" && b.Change(JObject.Parse("{\"take\": [\"town_MM3\"]}"), 8, true, FrontMade()) == null
                  && b.Change(JObject.Parse("{\"take\": [\"town_MM3\", \"castle_ORC\"], \"stay\": 3}"), 8, true, won) == null && b.Change(JObject.Parse("{\"hold\": [\"castle_R2\", \"town_MM3\"], \"take\": [\"castle_ORC\"]}"), 8, true, won) == null && b.Running.Hold.Contains("town_MM3")
                  && b.Change(JObject.Parse("{\"hold\": [\"town_R1\", \"castle_R2\"], \"stay\": 4}"), 8, true, FrontMade()) == null, "front book: no change adds a place of ours to those it may take; one it has taken since is no reason to refuse");
            Check(b.Change(JObject.Parse("{\"clan_lords\": true, \"lords\": [\"lord_1\", \"lord_c\"]}"), 9, true, w) == null && b.Change(JObject.Parse("{\"clan_lords\": false}"), 10, true, w) == null && b.Running.Lords.Contains("lord_c") && !b.Running.ClanLords,
                  "front book: my clan's lords no longer to be used: one I named stays on the card");
            // a field that is null stays as it was; an empty list empties it
            JObject cardWas = b.Running.ToJson();
            string nothing = b.Change(JObject.Parse("{\"name\": null, \"hold\": null, \"lords\": null, \"stay\": null}"), 11, true, w);
            Check(nothing != null && JToken.DeepEquals(b.Running.ToJson(), cardWas), "front book: a change in which every field is null names nothing to change (" + nothing + ")");
            cardWas["stay"] = 1;
            Check(b.Change(JObject.Parse("{\"name\": null, \"goal\": null, \"hold\": null, \"take\": null, \"places\": null, \"lords\": null, \"clan_lords\": null, \"pull_back\": null, \"stay\": 1, \"report_days\": null, \"ends_when\": null}"), 12, true, w) == null
                  && JToken.DeepEquals(b.Running.ToJson(), cardWas), "front book: fields that are null stay as they were, lists and texts too");
            Check(b.Change(JObject.Parse("{\"take\": [], \"ends_when\": \"\"}"), 13, true, w) == null && b.Running.Take.Count == 0 && b.Running.Hold.Count == 2 && b.Running.EndsWhen == FrontCard.EndsUsual && b.Change(JObject.Parse("{\"lords\": []}"), 14, true, w)?.Contains("no lord") == true,
                  "front book: an empty list empties it, as far as a card may stand without it");

            // lords who leave
            b = new FrontBook { Name = w.Name };
            b.Show(card, 1);
            b.Begin(null, 2, true, 1, 5);
            b.Change(JObject.Parse("{\"stay\": 1}"), 3, false, w);
            foreach (string l in b.Running.Lords) if (l == "lord_1") b.Leaves(l, "you called him into your army");
            b.Struck("lord_2", "he has died");
            b.Leaves("lord_9", "not of this task");
            List<string> news = b.News();
            Check(!b.Running.Lords.Contains("lord_1") && b.Running.Lords.Count == 3 && news.Count == 2 && news[0].Contains("Osven") && news[0].Contains("your army") && news[1].Contains("Berelach") && news[1].Contains("struck off") && b.News().Count == 0,
                  "front book: lords who leave are off the card at once, and told of once (" + string.Join(" | ", news) + ")");
            Check(b.Begin(null, 5, true, 4, 6) == null && b.Running.Lords.Count == 3 && b.Running.Stay == 1, "front book: my yes to a change shown before he left doesn't bring him back");
            Check(!FrontRules.Judge(JObject.Parse("{\"do\": \"defend\", \"lord\": \"lord_1\", \"at\": \"town_R1\"}"), b.Running, w).Allowed, "front book: no order of the task reaches a lord who has left it");

            // one I order away while a card waits: my yes brings the others only
            foreach (bool written in new[] { false, true })
                foreach (bool load in new[] { false, true })
                {
                    var away = new FrontBook { Name = w.Name };
                    away.Show(card, 1);
                    away.Leaves("lord_1", "you called him into your army");
                    if (load) { JObject kept = JObject.Parse(away.KeepForSave().ToString()); away = new FrontBook { Name = w.Name }; away.AtLoad(kept); }
                    int early = away.News().Count;
                    string begun = away.Begin(written ? card : null, 3, true, 2, 5);
                    List<string> told = away.News();
                    Check(early == 0 && begun == null && away.Running.Lords.SequenceEqual(new[] { "lord_2", "lord_3", "lord_4", "lord_5" }) && away.Running.Stay == 2 && told.Count == 1 && told[0].Contains("Osven") && told[0].Contains("a word of yours")
                          && away.Change(JObject.Parse("{\"lords\": [\"lord_1\", \"lord_2\"]}"), 4, true, w) == null && away.Running.Lords.Contains("lord_1"), "front book: a lord I ordered away after its card was shown doesn't come with my yes" + (written ? ", nor with the card written out again" : "") + (load ? ", over a load too" : "") + " (" + (begun ?? string.Join(" | ", told)) + ")");
                }
            var gone = new FrontBook { Name = w.Name };
            gone.Show(FrontOf(FrontWritten.Replace("\"lord_1\", \"lord_2\", \"lord_3\", \"lord_4\", \"lord_5\"", "\"lord_1\"")), 1);
            gone.Leaves("lord_1", null);
            string nobody = gone.Begin(null, 3, true, 2, 5);
            Check(nobody != null && nobody.Contains("nobody is left") && gone.Running == null, "front book: when I ordered all of them away, nothing begins (" + nobody + ")");
            gone.Show(card, 1);
            gone.Leaves("lord_1", null);
            gone.Show(card, 4);
            Check(gone.Begin(null, 5, true, 2, 5) != null && gone.Begin(null, 6, true, 4, 5) == null && gone.Running.Lords.Count == 5, "front book: the same card shown after I ordered him away: a yes to that one covers him, one written before doesn't");
            gone.Change(JObject.Parse("{\"lords\": [\"lord_1\", \"lord_9\"], \"stay\": 1}"), 7, false, w);
            gone.Leaves("lord_9", "you ordered him in the panel");
            gone.Leaves("lord_1", null);
            gone.News();
            Check(gone.Begin(null, 8, true, 7, 6) != null && gone.Running.Lords.SequenceEqual(new[] { "lord_2", "lord_3", "lord_4", "lord_5" }) && gone.Running.Stay == 2, "front book: a change that would leave nobody doesn't hold");
            gone.Change(JObject.Parse("{\"lords\": [\"lord_9\", \"lord_2\"], \"stay\": 1}"), 9, false, w);
            gone.Leaves("lord_9", "you ordered him in the panel");
            string last = gone.Begin(null, 10, true, 9, 6);
            Check(last == null && gone.Running.Lords.Single() == "lord_2" && gone.Running.Stay == 1 && gone.News().Single().Contains("Elrohir"), "front book: nor does one whom a change would have brought in come with my yes once I ordered him away (" + last + ")");

            // the save
            b.Struck("lord_3", "he left your realm");
            b.Change(JObject.Parse("{\"goal\": \"another\"}"), 8, false, w);
            JObject saved = JObject.Parse(b.KeepForSave().ToString());
            var l2 = new FrontBook { Name = w.Name };
            l2.AtLoad(saved);
            Check(l2.Running.Same(b.Running) && l2.Running.Given == 5 && l2.Running.Since == 5 && l2.Shown.Goal == "another" && l2.Begin(null, 8, true, 8, 9) != null && l2.News().Single().Contains("Górli") && l2.Begin(null, 9, true, 8, 9) == null && l2.Running.Goal == "another",
                  "front book: a load brings all of it back, the card that waits and since when too");
            b.End("its goal is reached");
            string over = b.Change(JObject.Parse("{\"stay\": 2}"), 12, true, w);
            Check(b.Running == null && b.Shown == null && over.Contains("orc front") && over.Contains("its goal is reached"), "front book: an ended task takes the change that waited along, and is named with why (" + over + ")");
            bool held = true;
            foreach (string junk in new[] { "{}", "{\"running\": 5, \"shown\": [], \"gone\": \"x\", \"new\": {\"a\": 1}}", "{\"running\": [null, 3, {}, {\"card\": 7}]}", "{\"shown\": {\"card\": {}, \"changes\": true}}", "{\"gone\": [{}, {\"lord\": 5}], \"ended\": 3}" })
            {
                l2.AtLoad(JObject.Parse(junk));
                held &= l2.Running == null && l2.Shown == null && l2.News().Count == 0;
            }
            l2.AtLoad(JObject.Parse("{\"running\": [{\"card\": {\"name\": \"n\", \"stay\": \"many\", \"lords\": {\"a\": 1}, \"hold\": [\"town_R1\"], \"colour\": \"red\"}}, {\"card\": {\"name\": \"second\"}}], \"shown\": {\"card\": {\"name\": \"s\"}}}"));
            held &= l2.Running.Name == "n" && l2.Running.Stay == 3 && l2.Running.PullBack == 0.75 && l2.Running.Hold.Count == 1 && l2.Shown.Name == "s";
            l2.End(null);
            held &= l2.Begin(null, 90, true, 89, 1) != null;   // nobody knows when that card was shown
            l2.AtLoad(null);
            Check(held && l2.Running == null && l2.Shown == null, "front book: a save with missing, strange or later fields is read as far as it goes");
        }

        /// <summary>Every place and lord on a card has its id, however it was written: whoever watches a task compares ids letter by letter.</summary>
        private static void FrontCardIdChecks()
        {
            FrontWorld w = FrontKnown();
            FrontCard c = FrontCard.Read(JObject.Parse("{\"name\": \"x\", \"goal\": \"y\", \"hold\": [\"Imladris gate\", \"CASTLE_R2\", \"town_R1\"], \"take\": \"nanduhirion\", \"places\": [\"hollin\", \"Caradhras\"], \"lords\": [\"Gorli\", \"LORD_1\", \"Osven\", \"Ioreth\"]}"), w, out List<string> faults);
            Check(faults.Count == 0 && c.Hold.SequenceEqual(new[] { "town_R1", "castle_R2" }) && c.Take.Single() == "town_MM3" && c.Places.Single() == "castle_CA" && c.Lords.SequenceEqual(new[] { "lord_3", "lord_1", "lord_c" }),
                  "front card: names and other letters stand on it as ids, each once (" + c.ToJson().ToString(Newtonsoft.Json.Formatting.None) + "; " + string.Join("; ", faults) + ")");
            FrontCard.Read(JObject.Parse(FrontWritten.Replace("\"castle_R2\"", "\"Minas Nowhere\"").Replace("\"lord_3\"", "\"Nobody\"").Replace("\"lord_4\"", "\"mert\"").Replace("\"lord_5\"", "\"Vugra\"")), w, out faults);
            Check(faults.Count == 4 && faults.Any(f => f.Contains("Minas Nowhere")) && faults.Any(f => f.Contains("Nobody")) && faults.Any(f => f.Contains("your own party")) && faults.Any(f => f.Contains("orc_near") || f.Contains("Vugra")),
                  "front card: what has no id is a fault, and so are my own party by its name and a lord who isn't ours (" + string.Join("; ", faults) + ")");
            var b = new FrontBook();
            b.Show(FrontCard.Read(JObject.Parse(FrontWritten), w, out _), 1);
            b.Begin(null, 2, true, 1, 5);
            FrontWorld lost = FrontKnown();   // the Gate has fallen, and nobody knows lord_2 any more
            lost.Ours = p => p != "town_R1" && FrontMade().Ours(p);
            Func<string, string> knows = lost.Id;
            lost.Id = x => x == "lord_2" ? null : knows(x);
            string held = b.Change(JObject.Parse("{\"hold\": [\"Imladris Gate\", \"hollin\"], \"places\": [\"caradhras\"], \"lords\": [\"Lord_1\", \"lord_2\", \"halbarad\"]}"), 3, true, lost);
            Check(held == null && b.Running.Hold.SequenceEqual(new[] { "town_R1", "castle_R2" }) && b.Running.Places.Single() == "castle_CA" && b.Running.Lords.SequenceEqual(new[] { "lord_1", "lord_2", "lord_4" }),
                  "front book: a change has ids too; a place that has fallen and a lord who is gone are no reason to refuse it (" + held + ")");
        }

        /// <summary>The numbers of my settings can be set by a check, and all go by them.</summary>
        private static void FrontCardSettingsChecks()
        {
            double around = FrontRules.Around, back = FrontCard.UsualPullBack, days = FrontCard.UsualReportDays, near = FrontRules.NearHours;
            int stay = FrontCard.UsualStay, most = FrontBook.Most;
            string plain = "{\"name\": \"x\", \"goal\": \"y\", \"hold\": [\"town_R1\"], \"take\": [\"town_MM3\"], \"lords\": [\"lord_1\"]}", caradhras = "{\"do\": \"patrol\", \"lord\": \"lord_1\", \"at\": \"castle_CA\"}", siege = "{\"do\": \"besiege\", \"lord\": \"lord_1\", \"at\": \"town_MM3\", \"near_hours\": 1}";
            try
            {
                FrontRules.Around = 40; FrontCard.UsualPullBack = 0.6; FrontCard.UsualReportDays = 5; FrontCard.UsualStay = 7; FrontRules.NearHours = 30; FrontBook.Most = 2;
                FrontCard c = FrontOf(plain);
                var b = new FrontBook();
                b.Show(c, 1);
                bool first = b.Begin(null, 2, true, 1, 1) == null;
                b.Show(FrontOf(plain.Replace("\"x\"", "\"z\"")), 3);
                JObject o = FrontJudged(siege, c).Order;
                Check(!FrontJudged(caradhras, c).Allowed && c.PullBack == 0.6 && c.ReportDays == 5 && c.Stay == 7 && (double)o["near_hours"] == 30 && (double)o["pull_back"] == 0.6 && first && b.Begin(null, 4, true, 3, 1) == null, "front settings: a check sets the area, the usual limit, the lords who stay, the days between reports and how many tasks run");
            }
            finally { FrontRules.Around = around; FrontCard.UsualPullBack = back; FrontCard.UsualReportDays = days; FrontCard.UsualStay = stay; FrontRules.NearHours = near; FrontBook.Most = most; }
            Check(FrontJudged(caradhras, FrontOf(plain)).Allowed && FrontOf(plain).Stay == 3 && FrontOf(plain).PullBack == 0.75 && FrontOf(plain).ReportDays == 3, "front settings: put back, they are as my rules have them");
        }

        private static FrontVerdict FrontJudged(string order, FrontCard card = null, FrontWorld w = null, FrontSent sent = null) => FrontRules.Judge(JObject.Parse(order), card ?? FrontOf(FrontWritten), w ?? FrontMade(), sent);

        private static bool FrontGives(string order, FrontWorld w = null) => FrontJudged(order, null, w).Allowed;

        /// <summary>Not given, and the reason holds these words and no id.</summary>
        private static bool FrontKeeps(string order, params string[] words)
        {
            FrontVerdict v = FrontJudged(order);
            bool ok = !v.Allowed && v.Order != null && words.All(x => v.Why.Contains(x)) && !System.Text.RegularExpressions.Regex.IsMatch(v.Why, "(lord|town|castle)_");
            if (!ok) Console.WriteLine("    " + order + " -> " + (v.Allowed ? "allowed" : v.Why));
            return ok;
        }

        private static void FrontRulesWhomWhere()
        {
            Check(FrontGives("{\"do\": \"defend\", \"lord\": \"lord_1\", \"at\": \"town_R1\"}") && FrontKeeps("{\"do\": \"defend\", \"lord\": \"lord_9\", \"at\": \"town_R1\"}", "Elrohir", "card") && FrontKeeps("{\"do\": \"defend\", \"lord\": \"me\", \"at\": \"town_R1\"}", "your own party")
                  && FrontKeeps("{\"do\": \"defend\", \"lord\": \"lord_5\", \"at\": \"town_R1\"}", "Beleg", "no party") && FrontKeeps("{\"do\": \"defend\", \"at\": \"town_R1\"}", "no lord"), "front rules: only lords on the card, never my own party, and only one who leads a party");
            FrontCard clans = FrontOf(FrontWritten.Replace("\"lord_5\"", "\"lord_c\""));
            bool without = FrontRules.Judge(JObject.Parse("{\"do\": \"defend\", \"lord\": \"lord_c\", \"at\": \"town_R1\"}"), clans, FrontMade()).Allowed;
            FrontCard others = FrontOf(FrontWritten.Replace("\"clan_lords\": false", "\"clan_lords\": true"));
            Check(without && !FrontRules.Judge(JObject.Parse("{\"do\": \"defend\", \"lord\": \"lord_c\", \"at\": \"town_R1\"}"), others, FrontMade()).Allowed, "front rules: a lord of my own clan by his name on the card, and by nothing else");

            // names, brackets, a party's id, and "at" and "target" for one another
            FrontVerdict named = FrontJudged("{\"order\": \"Defend\", \"lord\": \"gorli\", \"place\": \"[Imladris gate]\", \"lords\": \"Osven, [lord_2]\"}");
            Check(named.Allowed && (string)named.Order["lord"] == "lord_3" && (string)named.Order["at"] == "town_R1" && named.Order["place"] == null && (string)named.Order["do"] == "defend" && named.Order["order"] == null && named.Order["lords"].Select(x => (string)x).SequenceEqual(new[] { "lord_1", "lord_2" }),
                  "front rules: names stand for ids, also in a list written as one string, and the order goes out with the ids (" + named.Why + ")");
            Check(FrontGives("{\"do\": \"follow\", \"lord\": \"lord_1\", \"target\": \"lord_2_party_1\"}") && FrontGives("{\"do\": \"goto\", \"lord\": \"lord_1\", \"target\": \"castle_R2\"}") && FrontKeeps("{\"do\": \"goto\", \"lord\": \"lord_1\", \"target\": \"town_FAR\"}", "Dale", "outside")
                  && FrontGives("{\"do\": \"engage\", \"lord\": \"lord_1\", \"at\": \"orc_near\"}") && FrontKeeps("{\"do\": \"engage\", \"lord\": \"lord_1\", \"at\": \"orc_far\"}", "Kisha", "outside"), "front rules: a place under \"target\" and an enemy under \"at\" are looked at as such");
            FrontWorld same = FrontMade();
            same.Name = id => id.StartsWith("lord_") ? "Dushgar" : id;
            Check(!FrontGives("{\"do\": \"defend\", \"lord\": \"Dushgar\", \"at\": \"town_R1\"}", same), "front rules: a name that two of its lords have names nobody");

            Check(FrontGives("{\"do\": \"patrol\", \"lord\": \"lord_1\", \"at\": \"castle_CA\"}") && FrontKeeps("{\"do\": \"patrol\", \"lord\": \"lord_1\", \"at\": \"castle_HOME\"}", "Imnagath", "outside") && FrontGives("{\"do\": \"watch\", \"lord\": \"lord_1\", \"at\": \"[p160_145]\"}")
                  && FrontKeeps("{\"do\": \"watch\", \"lord\": \"lord_1\", \"at\": \"p160_146\"}", "outside") && FrontKeeps("{\"do\": \"patrol\", \"lord\": \"lord_1\", \"at\": \"Minas Nowhere\"}", "Minas Nowhere"), "front rules: places and spots within 45 of a place on the card, 41 to Caradhras among them");
            Check(FrontKeeps("{\"do\": \"defend\", \"lord\": \"lord_1\", \"at\": \"town_R1\", \"places\": [\"town_R1\", \"town_FAR\"]}", "Dale") && FrontKeeps("{\"do\": \"defend\", \"lord\": \"lord_1\", \"at\": \"town_R1\", \"places\": \"town_R1, town_FAR\"}", "Dale")
                  && FrontKeeps("{\"do\": \"defend\", \"lord\": \"lord_1\", \"at\": \"town_R1\", \"lords\": [\"lord_2\", \"lord_9\"]}", "Elrohir") && FrontKeeps("{\"do\": \"hold\", \"lord\": \"lord_1\", \"target\": \"lord_9\"}", "Elrohir") && FrontKeeps("{\"do\": \"hold\", \"lord\": \"lord_1\", \"at\": \"orc_far\"}", "Kisha")
                  && FrontKeeps("{\"do\": \"goto\", \"lord\": \"lord_1\", \"at\": [\"town_R1\", \"town_FAR\"]}", "Dale") && FrontKeeps("{\"do\": \"goto\", \"lord\": \"lord_1\", \"at\": \"town_R1\", \"place\": \"town_FAR\"}", "Dale"), "front rules: every lord, place and target in it is looked at, also where the order has no use for it");
            Check(FrontKeeps("{\"do\": \"follow\", \"lord\": \"lord_1\", \"target\": \"lord_9\"}", "Elrohir") && FrontKeeps("{\"do\": \"join\", \"lord\": \"lord_1\", \"target\": \"me\"}", "your own party") && FrontKeeps("{\"do\": \"reserve\", \"lord\": \"lord_1\", \"target\": \"Mert\"}", "your own party"),
                  "front rules: he follows, backs and joins only lords of the task");

            // next orders to any depth
            string deep = "{\"do\": \"goto\", \"lord\": \"lord_1\", \"at\": \"town_R1\"";
            for (int i = 0; i < 40; i++) deep += ", \"then\": {\"do\": \"goto\", \"at\": \"castle_R2\"";
            string end = new string('}', 41);
            Check(FrontGives(deep + end) && FrontKeeps(deep + ", \"then\": {\"do\": \"goto\", \"at\": \"town_FAR\"}" + end, "next", "Dale") && FrontKeeps(deep + ", \"then\": {\"do\": \"gift\", \"target\": \"lord_2\", \"amount\": 5}" + end, "gold")
                  && FrontKeeps(deep + ", \"then\": {\"do\": \"goto\", \"lord\": \"lord_9\", \"at\": \"town_R1\"}" + end, "Elrohir") && FrontKeeps(deep + ", \"then\": [{\"do\": \"goto\", \"at\": \"town_R1\"}, {\"do\": \"wages\", \"cap\": 5}]" + end, "one order"),
                  "front rules: what is to come next is looked at to any depth");

            // back to the nearest place of ours, wherever it is
            FrontWorld near = FrontMade();
            near.NearestOurs = at => at[0] > 250 ? "castle_HOME" : "town_R1";
            string Home(string verb, string lord = "lord_3", string at = "castle_HOME", string more = "") => "{\"do\": \"" + verb + "\", \"lord\": \"" + lord + "\", \"at\": \"" + at + "\"" + more + "}";
            string[] back = { "goto", "garrison", "rest" };
            Check(back.All(v => FrontGives(Home(v), near) && !FrontGives(Home(v, at: "town_FAR"), near) && !FrontGives(Home(v, "lord_1"), near) && !FrontGives(Home(v))) && new[] { "defend", "patrol", "sell", "recruit", "supply", "gather" }.All(v => !FrontGives(Home(v), near) && !FrontGives(Home("goto", more: ", \"then\": {\"do\": \"" + v + "\", \"at\": \"castle_HOME\"}"), near))
                  && FrontGives(Home("goto", more: ", \"then\": {\"do\": \"garrison\", \"at\": \"castle_HOME\"}"), near) && FrontJudged(Home("goto"), null, near).Note == null, "front rules: a lord out there may go inside the nearest castle of ours, also as his next order, and nowhere else outside; nowhere while nobody says which it is");
            near.NearestOurs = at => at[0] > 250 ? "town_FAR" : "town_R1";   // Imnagath is besieged
            Check(back.All(v => FrontGives(Home(v, at: "town_FAR"), near) && !FrontGives(Home(v), near)), "front rules: when that one is besieged, the nearest that isn't");
            near.NearestOurs = at => null;   // all are
            FrontVerdict none = FrontJudged("{\"do\": \"hold\", \"lord\": \"lord_3\", \"then\": " + Home("garrison") + "}", null, near);
            Check(back.All(v => FrontGives(Home(v), near) && FrontGives(Home(v, at: "town_FAR"), near) && !FrontGives(Home(v, at: "castle_FOE"), near) && !FrontGives(Home(v, at: "village_OUT"), near)) && !FrontGives(Home("defend"), near) && none.Allowed && none.Note.Contains("Imnagath")
                  && FrontJudged("{\"do\": \"goto\", \"lord\": \"lord_3\", \"at\": \"town_R1\"}", null, near).Note == null && FrontJudged(Home("goto", more: ", \"then\": {\"do\": \"gift\"}"), null, near).Note == null, "front rules: when none is free, he may pull back to any castle or town of ours, and it is said (" + none.Note + ")");
            // a next order under another word, one more behind it (by chance, Dec 30)
            Check(!FrontGives("{\"lord\": \"lord_1\", \"order\": \"raid\", \"at\": \"castle_ORC\", \"then\": {\"verb\": \"garrison\", \"at\": \"castle_HOME\", \"then\": {\"do\": \"goto\", \"at\": \"town_R1\"}}}") && !FrontGives("{\"lord\": \"lord_1\", \"verb\": \"hold\", \"then\": {\"order\": \"defend\", \"place\": \"town_FAR\", \"then\": {\"verb\": \"hold\"}}}")
                  && !FrontGives("{\"lord\": \"lord_1\", \"verb\": \"hold\", \"then\": {\"verb\": \"hold\", \"then\": {\"order\": \"goto\", \"target\": \"town_FAR\"}}}"), "front rules: a next order is looked at whatever word it stands under, and wherever the place");
            Check(!FrontRules.Judge(null, FrontOf(FrontWritten), FrontMade()).Allowed && !FrontRules.Judge(new JObject(), FrontOf(FrontWritten), null).Allowed && !FrontRules.Judge(JObject.Parse("{\"do\": \"hold\", \"lord\": \"lord_1\"}"), null, FrontMade()).Allowed,
                  "front rules: no order, an empty one, or no card: nothing is given");
        }

        private static void FrontRulesVerbs()
        {
            // every order there is, so that one that comes later is noticed here
            var place = new Dictionary<string, string> { ["enemy_fort"] = "town_MM3", ["enemy_village"] = "castle_ORC", ["enemy_lord"] = "orc_near", ["own_lord"] = "lord_2" };
            var not = new List<string>();
            foreach (ToolDef d in Library.All.Values)
            {
                var o = new JObject { ["do"] = d.Name, ["lord"] = "lord_1" };
                if (d.At != null) o["at"] = place.TryGetValue(d.At, out string p) ? p : "town_R1";
                if (d.Target != null) o["target"] = place[d.Target];
                if (d.Lords) o["lords"] = new JArray("lord_2");
                if (!FrontRules.Judge(o, FrontOf(FrontWritten), FrontMade()).Allowed) not.Add(d.Name);
            }
            Check(not.Count == 0, "front rules: every move, guard, attack, recruiting, food and army order of the library may be given inside the card (" + string.Join(", ", not) + ")");
            string[] army = { "add", "release", "disband", "free", "boost", "adjust", "then" };
            var given = ToolDef.Reserved.Except(army, StringComparer.OrdinalIgnoreCase).Concat(new[] { "gift", "grain", "wages", "my_army", "party_ai", "projects", "garrison_plan", "garrison_template", "garrison_defaults", "garrison_party", "declare_war", "dance" })
                                         .Where(v => FrontGives("{\"do\": \"" + v + "\", \"lord\": \"lord_1\", \"at\": \"town_R1\", \"amount\": 1}")).ToList();
            Check(given.Count == 0, "front rules: gold, grain, wages, my army, garrisons, buildings, the panel and what nobody knows are never given (" + string.Join(", ", given) + ")");
            Check(FrontGives("{\"do\": \"add\", \"lord\": \"lord_1\", \"lords\": [\"lord_2\"]}") && FrontKeeps("{\"do\": \"add\", \"lord\": \"lord_1\", \"lords\": [\"lord_9\"]}", "Elrohir") && FrontGives("{\"do\": \"release\", \"lord\": \"lord_1\", \"lords\": \"lord_2\"}")
                  && FrontGives("{\"do\": \"free\", \"lord\": \"lord_1\"}") && FrontKeeps("{\"do\": \"free\", \"lord\": \"lord_9\"}", "Elrohir") && FrontGives("{\"do\": \"release\", \"lord\": \"lord_1\"}") && FrontGives("{\"do\": \"boost\", \"lord\": \"lord_1\", \"cohesion\": 20}")
                  && FrontGives("{\"do\": \"gather\", \"lord\": \"lord_1\", \"at\": \"town_R1\", \"lords\": [\"lord_2\"], \"then\": {\"do\": \"besiege\", \"at\": \"town_MM3\"}}") && FrontKeeps("{\"do\": \"gather\", \"lord\": \"lord_1\", \"at\": \"town_R1\", \"lords\": [\"me\"]}", "your own party"),
                  "front rules: an army under a lord of the task, out of lords of the task; one of them may be let go");
            Check(FrontKeeps("{\"do\": \"besiege\", \"lord\": \"lord_1\", \"at\": \"castle_ORC\"}", "Sirannon", "taken") && FrontKeeps("{\"do\": \"hold\", \"lord\": \"lord_1\", \"then\": {\"do\": \"besiege\", \"at\": \"castle_ORC\"}}", "Sirannon", "taken") && FrontKeeps("{\"do\": \"besiege\", \"lord\": \"lord_1\"}", "which place")
                  && FrontGives("{\"do\": \"besiege\", \"lord\": \"lord_1\", \"at\": \"nanduhirion\"}"), "front rules: a siege only of what the card says may be taken");
            Check(FrontGives("{\"do\": \"raid\", \"lord\": \"lord_1\", \"at\": \"castle_ORC\", \"settings\": {\"reach_hours\": 20}}") && FrontGives("{\"do\": \"screen\", \"lord\": \"lord_1\", \"at\": \"town_R1\", \"reach_hours\": 20}"), "front rules: a reach in hours isn't judged");

            // orders my lieutenant wrote itself: by their name, and by the fingerprint the war room gives them
            ToolDef own = ToolDef.FromJson("{\"tool\": \"watch_loop\", \"about\": \"x\", \"takes\": {\"at\": \"own_holding: x\"}, \"start\": \"a\", \"states\": {\"a\": {\"about\": \"x\", \"do\": \"defend at\", \"when\": [{\"if\": \"hours_running > 40\", \"go\": \"b\", \"poke\": \"over\"}]}, \"b\": {\"about\": \"x\", \"end\": \"free\"}}}", "watch_loop", "player_k");
            FrontWorld w = FrontMade();
            w.OwnOrder = n => n == "watch_loop" ? own : null;
            string loop = "{\"do\": \"watch_loop\", \"lord\": \"lord_1\", \"at\": \"town_R1\"}", hashed = "{\"do\": \"defend\", \"tool_hash\": \"ab12\", \"lord\": \"lord_1\", \"at\": \"town_R1\"}";
            Check(own.Valid && !FrontGives(loop) && !FrontGives(loop, w) && FrontJudged(loop, null, w).Why.Contains("wrote itself") && FrontKeeps(hashed, "wrote itself") && FrontKeeps("{\"do\": \"hold\", \"lord\": \"lord_1\", \"then\": " + hashed + "}", "next", "wrote itself"),
                  "front rules: no order my lieutenant wrote itself is given, whatever name it goes by");
        }

        private static void FrontRulesLimit()
        {
            // the option each order has for it (contract safer-orders)
            var option = new Dictionary<string, string> { ["besiege"] = "pull_back", ["relieve"] = "pull_back", ["gather"] = "pull_back", ["engage"] = "give_up_odds", ["hunt"] = "bigger_ratio", ["harass"] = "withdraw_at", ["raid"] = "avoid_ratio" };
            var at = new Dictionary<string, string> { ["besiege"] = "town_MM3", ["relieve"] = "town_R1", ["gather"] = "town_R1", ["engage"] = "orc_near", ["hunt"] = "orc_near", ["harass"] = "castle_ORC", ["raid"] = "castle_ORC" };
            double? Of(JToken o, string name = "pull_back") => (double?)(o?[name] ?? o?["settings"]?[name]);
            JObject Judged(string verb, string more = "") => FrontJudged("{\"do\": \"" + verb + "\", \"lord\": \"lord_1\", \"at\": \"" + at[verb] + "\"" + more + "}").Order;
            bool Each(string written, double comes) => option.All(k => Of(Judged(k.Key, written.Length == 0 ? "" : ", \"" + k.Value + "\": " + written), k.Value) == comes);
            Check(Each("", 0.8) && Each("2", 0.8) && Each("0.5", 0.5) && Each("0", 0.8), "front limit: every order to besiege, relieve, gather or attack has the card's, under its own option; a looser one and 0 (never) are brought down to it, a stricter one stays");
            Check(new[] { "engage", "hunt", "harass", "raid" }.All(v => { JObject o = Judged(v, ", \"pull_back\": 0.4"); return Of(o, option[v]) == 0.4 && Of(o) == null; })
                  && option.Keys.Where(v => option[v] != "pull_back").All(v => AgentChannel.OrderFrom(Judged(v), null, -1, "x").Settings.Keys.All(Library.Get(v).Settings.ContainsKey)), "front limit: a pull_back written on an attack goes into the option it has, so that the door doesn't refuse it");
            JObject S(string more) => Judged("besiege", more);
            Check(Of(S(", \"settings\": {\"pull_back\": 0.4}")) == 0.4 && Of(S(", \"settings\": {\"pull_back\": 1.4, \"storm\": 2}")) == 0.8 && Of(S(", \"settings\": {\"Pull_Back\": 1.4}"), "Pull_Back") == 0.8 && Of(S(", \"pull_back\": -1")) == 0.8
                  && Of(S(", \"pull_back\": \"never\"")) == 0.8 && S(", \"pull_back\": \"0.6\"")["pull_back"].Type == JTokenType.Float && Of(S(", \"pull_back\": 3, \"settings\": {\"pull_back\": 0.4}")) == 0.8
                  && AgentChannel.OrderFrom(S(", \"settings\": {\"near_hours\": 6, \"food_home\": 2, \"PULL_BACK\": 9}"), null, -1, "x").Settings is Dictionary<string, double> set && set["near_hours"] == 24 && set["food_home"] == 2 && set["pull_back"] == 0.8 && set.Count == 3,
                  "front limit: also under \"settings\", in other letters, in quotes or as a word; the other options are free, but for how far ahead it looks");
            JObject two = FrontJudged("{\"do\": \"goto\", \"lord\": \"lord_1\", \"at\": \"town_R1\", \"then\": {\"do\": \"besiege\", \"at\": \"town_MM3\", \"pull_back\": 3, \"then\": {\"do\": \"engage\", \"target\": \"orc_near\"}}}").Order;
            JObject proposed = FrontJudged("{\"do\": \"besiege\", \"lord\": \"lord_1\", \"at\": \"castle_ORC\"}").Order;
            Check(Of(two) == null && Of(two["then"]) == 0.8 && Of(two["then"]["then"], "give_up_odds") == 0.8 && Of(proposed) == 0.8 && Of(FrontJudged("{\"do\": \"defend\", \"lord\": \"lord_1\", \"at\": \"town_R1\"}").Order) == null, "front limit: in the next orders too, and in one that is only proposed; none where nobody attacks");
            JObject New(string set1) => FrontJudged("{\"do\": \"adjust\", \"lord\": \"lord_1\", " + set1 + "}").Order;
            Check(Of(New("\"pull_back\": 3")) == 0.8 && Of(New("\"settings\": {\"give_up_odds\": 10}"), "give_up_odds") == 0.8 && Of(New("\"pull_back\": 0.6")) == 0.6 && New("\"storm\": 2").Count == 3, "front limit: new numbers for an order under way can't loosen it");
            // the odds at which a guard or a harasser strikes or raids out of his order: named, or the usual ones where the card is stricter
            FrontCard strict = FrontOf(FrontWritten.Replace("\"pull_back\": 0.8", "\"pull_back\": 0.4"));
            JObject Strikes(string verb, string more = "", FrontCard c = null) => FrontJudged("{\"do\": \"" + verb + "\", \"lord\": \"lord_1\"" + (verb == "adjust" ? "" : ", \"at\": \"" + (verb == "defend" ? "town_R1" : at[verb]) + "\"") + more + "}", c).Order;
            Check(Of(Strikes("defend", ", \"strike_below\": 2"), "strike_below") == 0.8 && Of(Strikes("harass", ", \"settings\": {\"raid_below\": 1.5}"), "raid_below") == 0.8 && Of(Strikes("adjust", ", \"strike_below\": 1, \"raid_below\": 1"), "raid_below") == 0.8
                  && Of(Strikes("defend", ", \"strike_below\": 0.3"), "strike_below") == 0.3 && Of(Strikes("defend"), "strike_below") == null && Of(Strikes("harass"), "raid_below") == null && Of(Strikes("defend", ", \"shelter_at\": 3"), "shelter_at") == 3,
                  "front limit: the odds of a strike or a raid out of another order come down to it; stricter ones and shelter_at stay, and nothing is written where the usual ones are strict enough");
            Check(Of(Strikes("defend", "", strict), "strike_below") == 0.4 && Of(Strikes("harass", "", strict), "strike_below") == 0.4 && Of(Strikes("harass", "", strict), "raid_below") == 0.4 && Of(Strikes("adjust", ", \"storm\": 2", strict), "strike_below") == null
                  && Of(Strikes("defend", ", \"strike_below\": \"always\"", strict), "strike_below") == 0.4 && Of(FrontJudged("{\"do\": \"goto\", \"lord\": \"lord_1\", \"at\": \"town_R1\", \"then\": {\"do\": \"defend\", \"at\": \"town_R1\"}}", strict).Order["then"], "strike_below") == 0.4,
                  "front limit: with a card stricter than the usual odds they are written, in a next order too; new numbers for an order under way only where they are named");
            // out of the module itself: in the whole test the library holds an older guard order by now, whose usual odds are 0.7 (Fixtures/defend-0.15.json)
            ToolDef Shipped(string verb)
            {
                System.Reflection.Assembly module = typeof(Library).Assembly;
                using (var r = new System.IO.StreamReader(module.GetManifestResourceStream(module.GetManifestResourceNames().Single(x => x.EndsWith(".Tools.Library." + verb + ".json", StringComparison.OrdinalIgnoreCase))))) return ToolDef.FromJson(r.ReadToEnd(), verb);
            }
            Check(new[] { "defend", "harass" }.All(v => Shipped(v).Settings["strike_below"].Default == FrontRules.StrikeBelow) && Shipped("harass").Settings["raid_below"].Default == FrontRules.RaidBelow, "front limit: the usual odds are those of the order library");
            JObject asked = JObject.Parse("{\"do\": \"besiege\", \"lord\": \"Osven\", \"at\": \"town_MM3\", \"pull_back\": 3}");
            string was = asked.ToString();
            FrontRules.Judge(asked, FrontOf(FrontWritten), FrontMade());
            Check(asked.ToString() == was, "front limit: the order as it was written isn't touched");
        }

        private static void FrontRulesGuards()
        {
            // three guard the Gate, the card keeps two there; an enemy host is near it, none near Hollin
            var guards = new Dictionary<string, string> { ["lord_1"] = "town_R1", ["lord_2"] = "town_R1", ["lord_3"] = "town_R1", ["lord_4"] = "castle_R2" };
            FrontWorld Gate(bool host = true) { FrontWorld w = FrontMade(); w.HostNear = p => host && p == "town_R1"; w.GuardOf = l => guards.TryGetValue(l, out string p) ? p : null; w.Guarding = p => guards.Values.Count(x => x == p); return w; }
            string Away(string lord, string more = "") => "{\"do\": \"patrol\", \"lord\": \"" + lord + "\", \"at\": \"castle_CA\"" + more + "}";
            FrontCard c = FrontOf(FrontWritten);
            FrontWorld g = Gate();
            var sent = new FrontSent();
            FrontVerdict one = FrontJudged(Away("lord_1"), c, g, sent), two = FrontJudged(Away("lord_2"), c, g, sent), hollin = FrontJudged(Away("lord_4"), c, g, sent);
            Check(one.Allowed && !two.Allowed && two.Why.Contains("Imladris Gate") && two.Why.Contains("only one lord") && hollin.Allowed && FrontJudged(Away("lord_2"), c, g).Allowed,
                  "front guards: of one answer's orders the first lets a guard go, the next would leave too few (" + two.Why + "); a place with no host near is no reason");
            Check(FrontJudged(Away("lord_1"), c, Gate(false)).Allowed && FrontJudged(Away("lord_2"), c, Gate(false), sent).Allowed, "front guards: without a host near nobody has to stay");
            sent = new FrontSent();
            FrontJudged(Away("lord_1"), c, g, sent);
            guards["lord_1"] = "castle_CA";   // the game has moved him meanwhile: he isn't taken off a second time
            guards["lord_5"] = "town_R1";
            Check(FrontJudged(Away("lord_2"), c, g, sent).Allowed && !FrontJudged(Away("lord_3"), c, g, sent).Allowed, "front guards: counted by who guards now and who was sent away since");
            guards.Remove("lord_5");
            guards.Remove("lord_3");
            guards["lord_1"] = "town_R1";   // two left, both needed
            bool Goes(string order) => FrontJudged(order, c, g).Allowed;
            Check(!Goes(Away("lord_1")) && Goes("{\"do\": \"defend\", \"lord\": \"lord_1\", \"at\": \"town_R1\"}") && Goes("{\"do\": \"garrison\", \"lord\": \"lord_1\", \"at\": \"Imladris Gate\"}") && Goes("{\"do\": \"adjust\", \"lord\": \"lord_1\", \"days\": 5}") && !Goes("{\"do\": \"defend\", \"lord\": \"lord_1\", \"at\": \"castle_R2\"}")
                  && !Goes("{\"do\": \"defend\", \"lord\": \"lord_1\", \"at\": \"town_R1\", \"then\": " + Away("lord_1") + "}"), "front guards: an order that keeps him there may be given; one that leads him away afterwards may not");
            Check(!Goes("{\"do\": \"gather\", \"lord\": \"lord_4\", \"at\": \"castle_R2\", \"lords\": [\"lord_1\"]}") && !Goes("{\"do\": \"add\", \"lord\": \"lord_4\", \"lords\": [\"lord_1\"]}") && Goes("{\"do\": \"defend\", \"lord\": \"lord_4\", \"at\": \"castle_R2\", \"lords\": [\"lord_1\"]}")
                  && Goes("{\"do\": \"gather\", \"lord\": \"lord_4\", \"at\": \"town_R1\", \"lords\": [\"lord_1\"]}") && !Goes("{\"do\": \"gather\", \"lord\": \"lord_4\", \"at\": \"town_R1\", \"lords\": [\"lord_1\"], \"then\": {\"do\": \"besiege\", \"at\": \"town_MM3\"}}"),
                  "front guards: who is called into an army is led away too, and marches on with it; who is only waited for isn't");
            c.Stay = 0;
            Check(Goes(Away("lord_1")), "front guards: a card that keeps nobody there lets them all go");
        }

        // ---------- ways round the card, each found by a reader or by trying ----------

        private static FrontVerdict FrontJudgedKnown(string order, FrontCard card = null) => FrontJudged(order, card, FrontKnown());

        /// <summary>Not given in the world the game fills, and the reason holds these words.</summary>
        private static bool FrontKeepsKnown(string order, params string[] words)
        {
            FrontVerdict v = FrontJudgedKnown(order);
            bool ok = !v.Allowed && words.All(x => v.Why.Contains(x));
            if (!ok) Console.WriteLine("    " + order + " -> " + (v.Allowed ? "allowed" : v.Why));
            return ok;
        }

        /// <summary>What the door reads of an order.</summary>
        private static AgentChannel.AgentOrder FrontRead(JObject o) => AgentChannel.OrderFrom(o, null, -1, "x");

        private static void FrontRulesIds()
        {
            FrontVerdict v = FrontJudgedKnown("{\"do\": \"defend\", \"lord\": \"OSVEN\", \"at\": \"TOWN_r1\", \"places\": [\"Imladris gate\", \"VILLAGE_r1_1\"], \"lords\": [\"gorli\"], \"then\": {\"do\": \"patrol\", \"lord\": \"Halbarad\", \"at\": \"caradhras\"}}");
            var next = v.Order["then"] as JObject;
            Check(v.Allowed && (string)v.Order["lord"] == "lord_1" && (string)v.Order["at"] == "town_R1" && v.Order["places"].Select(x => (string)x).SequenceEqual(new[] { "town_R1", "village_R1_1" }) && (string)v.Order["lords"][0] == "lord_3"
                  && (string)next["lord"] == "lord_4" && (string)next["at"] == "castle_CA", "front ids: an order goes out with ids, however it was written, its next ones too (" + v.Why + ")");
            // a card that still has names on it
            var old = new FrontCard { Name = "x", Hold = { "Imladris Gate" }, Take = { "NANDUHIRION" }, Lords = { "Osven" } };
            FrontWorld g = FrontKnown();
            g.HostNear = p => p == "town_R1"; g.GuardOf = l => l == "lord_1" ? "town_R1" : null; g.Guarding = p => 1;
            Check(FrontJudged("{\"do\": \"besiege\", \"lord\": \"lord_1\", \"at\": \"town_MM3\"}", old, FrontKnown()).Allowed && FrontJudged("{\"do\": \"patrol\", \"lord\": \"lord_1\", \"at\": \"castle_R2\"}", old, g).Why?.Contains("Imladris Gate") == true, "front ids: a card with names on it is judged by their ids");
            Check(FrontKeepsKnown("{\"do\": \"defend\", \"lord\": \"elrohir\", \"at\": \"town_R1\"}", "Elrohir", "card") && FrontKeepsKnown("{\"do\": \"goto\", \"lord\": \"lord_1\", \"at\": \"dale\"}", "Dale", "outside") && FrontKeepsKnown("{\"do\": \"goto\", \"lord\": \"lord_1\", \"at\": \"Minas Nowhere\"}", "Minas Nowhere")
                  && FrontKeepsKnown("{\"do\": \"defend\", \"lord\": \"ME\", \"at\": \"town_R1\"}", "your own party"), "front ids: names of others are known for who they are");
            FrontWorld twins = FrontKnown(), left = FrontKnown();
            twins.Id = x => x == "Osven" || x == "Hollin" ? null : FrontKnown().Id(x);   // two are called so, one of each on the card
            left.IsLord = l => l != "lord_1" && FrontMade().IsLord(l);
            Check(!FrontGives("{\"do\": \"hold\", \"lord\": \"Osven\"}", twins) && !FrontGives("{\"do\": \"goto\", \"lord\": \"lord_1\", \"at\": \"Hollin\"}", twins) && !FrontGives("{\"do\": \"gather\", \"lord\": \"lord_2\", \"at\": \"town_R1\", \"lords\": [\"Osven\"]}", twins) && FrontGives("{\"do\": \"goto\", \"lord\": \"lord_1\", \"at\": \"castle_R2\"}", twins),
                  "front ids: a name that two have is nobody's, though one of them is of the task");
            Check(!FrontGives("{\"do\": \"hold\", \"lord\": \"lord_1\"}", left) && !FrontGives("{\"do\": \"gather\", \"lord\": \"lord_2\", \"at\": \"town_R1\", \"lords\": [\"lord_1\"]}", left) && FrontGives("{\"do\": \"hold\", \"lord\": \"lord_2\"}", left), "front rules: a lord who has left my realm gets no order, though he still stands on the card");
            FrontVerdict foe = FrontJudgedKnown("{\"do\": \"engage\", \"lord\": \"lord_3\", \"target\": \"vugra\"}");
            Check(foe.Allowed && (string)foe.Order["target"] == "orc_near" && FrontJudgedKnown("{\"do\": \"goto\", \"lord\": \"lord_3\", \"at\": \"IMNAGATH\"}").Allowed, "front ids: an enemy too, and the castle he pulls back to (" + foe.Why + ")");
        }

        private static void FrontRulesFields()
        {
            // the door reads "at", else "place", and an "at" that is null or an empty list hides the place
            string[] ways = { "\"at\": null, \"place\": \"town_R1\"", "\"at\": [], \"place\": \"town_R1\"", "\"at\": \"\", \"place\": [\"town_R1\"]", "\"target\": \"town_R1\"", "\"at\": \"town_R1\", \"place\": \"Imladris Gate\", \"target\": \"TOWN_R1\"", "\"at\": [\"town_R1\", \"imladris gate\"]" };
            var not = new List<string>();
            foreach (string way in ways)
                foreach (bool after in new[] { false, true })
                {
                    string one = "\"do\": \"defend\", " + way;
                    FrontVerdict v = FrontJudgedKnown(after ? "{\"do\": \"hold\", \"lord\": \"lord_1\", \"then\": {" + one + "}}" : "{\"lord\": \"lord_1\", " + one + "}");
                    JObject o = after ? (JObject)v.Order["then"] : v.Order;
                    AgentChannel.AgentOrder a = FrontRead(o);
                    if (!v.Allowed || a.At != "town_R1" || a.Target != null || o["place"] != null || o["target"] != null) not.Add(way + " -> " + v.Why + " " + o.ToString(Newtonsoft.Json.Formatting.None));
                }
            Check(not.Count == 0, "front fields: the place that was judged goes out once, where the door looks first (" + string.Join(" | ", not) + ")");
            JObject party = FrontJudgedKnown("{\"do\": \"engage\", \"lord\": \"lord_3\", \"at\": \"orc_near\", \"place\": null}").Order;
            AgentChannel.AgentOrder held = FrontRead(FrontJudgedKnown("{\"lord\": [\"lord_3\"], \"verb\": \" Hold \", \"at\": \"town_R1\"}").Order);
            Check(FrontRead(party).Target == "orc_near" && party["at"] == null && held.Do == "hold" && held.At == null && held.Lord == "lord_3", "front fields: an enemy goes out as the target; what an order has no use for is left out; a lord in a list and a verb with blanks as one word");
            Check(FrontKeepsKnown("{\"do\": \"defend\", \"lord\": \"lord_1\", \"at\": \"town_R1\", \"place\": \"castle_R2\"}", "Imladris Gate", "Hollin") && FrontKeepsKnown("{\"do\": \"besiege\", \"lord\": \"lord_1\", \"at\": \"town_MM3\", \"target\": \"castle_ORC\"}", "Nanduhirion", "Sirannon")
                  && FrontKeepsKnown("{\"do\": \"goto\", \"lord\": \"lord_1\", \"at\": [\"town_R1\", \"castle_R2\"]}", "both") && FrontKeepsKnown("{\"do\": \"hold\", \"lord\": \"lord_1\", \"then\": {\"do\": \"goto\", \"at\": \"town_R1\", \"target\": \"p120_100\"}}", "next", "both"), "front fields: two that name different places keep the order back");
            Check(FrontKeepsKnown("{\"do\": \"hold\", \"lord\": [\"lord_1\", \"lord_2\"]}", "several") && FrontKeepsKnown("{\"do\": \"hold\", \"lord\": \"lord_1, lord_2\"}", "card") && FrontKeepsKnown("{\"do\": \"hold\", \"lord\": \"\", \"lords\": [\"lord_1\"]}", "no lord") && FrontKeepsKnown("{\"do\": \"hold\", \"lord\": {\"id\": \"lord_1\"}}", "card")
                  && FrontKeepsKnown("{\"do\": \"defend\", \"lord\": \"lord_1\", \"at\": \"town_R1\", \"lords\": {\"a\": \"lord_9\"}}", "card") && FrontKeepsKnown("{\"do\": \"goto\", \"lord\": \"lord_1\", \"at\": {\"id\": \"town_R1\"}}", "nobody knows"), "front fields: a list or an object where one word belongs names nobody");
            Check(FrontKeepsKnown("{\"do\": \"GIFT \", \"lord\": \"lord_1\"}", "gold") && FrontKeepsKnown("{\"do\": \"[grain]\", \"lord\": \"lord_1\"}", "grain") && FrontKeepsKnown("{\"do\": null, \"order\": \"defend\", \"lord\": \"lord_1\"}", "what to do") && FrontKeepsKnown("{\"do\": [\"defend\"], \"lord\": \"lord_1\"}", "what to do"),
                  "front fields: an order's name in capitals, with blanks or in a list");
            // fields nobody knows, at the top, among the numbers and further in
            Check(FrontKeepsKnown("{\"do\": \"hold\", \"lord\": \"lord_1\", \"near\": \"Dale\"}", "Dale", "outside") && FrontKeepsKnown("{\"do\": \"hold\", \"lord\": \"lord_1\", \"At\": [\"town_FAR\"]}", "Dale") && FrontKeepsKnown("{\"do\": \"hold\", \"lord\": \"lord_1\", \"with\": \"lord_2, lord_9\"}", "Elrohir")
                  && FrontKeepsKnown("{\"do\": \"hold\", \"lord\": \"lord_1\", \"settings\": {\"to\": \"town_FAR\"}}", "Dale") && FrontKeepsKnown("{\"do\": \"hold\", \"lord\": \"lord_1\", \"Then\": {\"do\": \"goto\", \"at\": \"town_FAR\"}}", "Dale") && FrontKeepsKnown("{\"do\": \"hold\", \"lord\": \"lord_1\", \"chase\": \"orc_far\"}", "Kisha")
                  && FrontJudgedKnown("{\"do\": \"hold\", \"lord\": \"lord_1\", \"near\": \"Hollin\", \"with\": \"lord_4\", \"note\": \"wait there, then we see\", \"why\": \"Dale is lost\", \"days\": \"5\"}").Allowed, "front fields: a place or lord that isn't the task's keeps an order back under any name; a remark doesn't");
            // next orders that nobody reads: in a list or as a text, and orders under any other field
            string[] gifts = { "\"then\": \"{\\\"lord\\\": \\\"ruler\\\", \\\"do\\\": \\\"gift\\\", \\\"target\\\": \\\"lord_1\\\", \\\"amount\\\": 5000}\"", "\"then\": \"gift\"", "\"then\": [{\"do\": \"goto\", \"at\": \"town_R1\"}]", "\"then\": 5", "\"next\": {\"do\": \"goto\", \"at\": \"town_R1\"}", "\"orders\": [[{\"Verb\": \"gift\"}]]",
                               "\"next\": \"{\\\"order\\\": \\\"gift\\\"}\"", "\"settings\": {\"then\": {\"do\": \"gift\"}}", "\"why\": \"[{\\\"do\\\": \\\"gift\\\"}]\"", "\"note\": \"{\\\"at\\\": \\\"town_FAR\\\"}\"" };
            List<string> passed = gifts.Where(g => FrontJudgedKnown("{\"do\": \"hold\", \"lord\": \"lord_1\", " + g + "}").Allowed || FrontJudgedKnown("{\"do\": \"hold\", \"lord\": \"lord_1\", \"then\": {\"do\": \"hold\", " + g + "}}").Allowed).ToList();
            JObject none = FrontJudgedKnown("{\"do\": \"hold\", \"lord\": \"lord_1\", \"then\": {\"do\": \"hold\", \"then\": []}}").Order;
            Check(passed.Count == 0 && none["then"]["then"] == null && new[] { "null", "\"\"", "[]", "{}" }.All(x => FrontJudgedKnown("{\"do\": \"hold\", \"lord\": \"lord_1\", \"then\": " + x + "}").Allowed), "front fields: an order written where the door reads none keeps the whole back; nothing there is nothing (" + string.Join(" | ", passed) + ")");
            // the same with one that is far away
            Check(FrontKeepsKnown("{\"do\": \"hold\", \"lord\": \"lord_1\", \"then\": [[{\"do\": \"goto\", \"at\": \"town_FAR\"}]]}", "one order") && FrontKeepsKnown("{\"do\": \"hold\", \"lord\": \"lord_1\", \"then\": {\"do\": \"hold\", \"then\": [{\"do\": \"hold\"}, {\"do\": \"gift\"}]}}", "one order"), "front fields: so do next orders in a list, or in a list in a list");
            // whom he attacks: one of ours who isn't of the task has no business in its orders
            Check(new[] { "engage", "hunt", "shadow" }.All(v => FrontKeepsKnown("{\"do\": \"" + v + "\", \"lord\": \"lord_1\", \"target\": \"lord_9\"}", "Elrohir", "card") && FrontKeepsKnown("{\"do\": \"" + v + "\", \"lord\": \"lord_1\", \"at\": \"osven\"}", "no enemy") && FrontKeepsKnown("{\"do\": \"" + v + "\", \"lord\": \"lord_1\", \"target\": \"me\"}", "your own party")), "front fields: nobody of ours is attacked, hunted or shadowed");
            // back to the nearest place of ours: nearest to the lord who is ordered, not to where the order before ends
            Check(FrontKeepsKnown("{\"do\": \"goto\", \"lord\": \"lord_3\", \"at\": \"castle_HOME\", \"then\": {\"do\": \"goto\", \"lord\": \"lord_1\", \"at\": \"castle_HOME\"}}", "next", "Imnagath"), "front fields: another lord's next order doesn't start where the first one ended");
        }

        private static void FrontRulesNumbers()
        {
            double? Of(JToken o, string name) => FrontRead((JObject)o).Settings.TryGetValue(name, out double d) ? d : (double?)null;
            string At(string verb) => verb == "adjust" ? "" : "\"at\": \"" + (verb == "besiege" ? "town_MM3" : verb == "raid" || verb == "harass" ? "castle_ORC" : verb == "engage" || verb == "hunt" ? "orc_near" : "town_R1") + "\", ";
            JObject One(string verb, string more) => FrontJudgedKnown("{\"do\": \"" + verb + "\", \"lord\": \"lord_3\", " + At(verb) + more + "}").Order;
            bool Up(string verb, string name, double usual) => new[] { "0", "-3", "\"0\"", "NaN", "-Infinity" }.All(v => new[] { "\"" + name + "\": " + v, "\"settings\": {\"" + name.ToUpperInvariant() + "\": " + v + "}" }.All(m => (Of(One(verb, m), name) ?? usual) == usual))
                                                               && Of(One(verb, "\"" + name + "\": 40"), name) == 40 && Of(One("hold", "\"then\": {\"do\": \"" + verb + "\", " + At(verb) + "\"" + name + "\": 0}")["then"], name) == usual;
            Check(new[] { "besiege", "relieve", "gather", "adjust" }.All(v => Up(v, "near_hours", 24)) && new[] { "raid", "adjust" }.All(v => Up(v, "avoid_hours", 3)) && new[] { "engage", "hunt", "adjust" }.All(v => Up(v, "join_hours", 8)),
                  "front numbers: how far ahead a limit looks is never less than by itself, in next orders and in new numbers too; more stays");
            Check(Of(One("harass", "\"withdraw_hours\": 96"), "withdraw_hours") == 12 && Of(One("adjust", "\"withdraw_hours\": \"96\""), "withdraw_hours") == 12 && Of(One("harass", "\"withdraw_hours\": 4"), "withdraw_hours") == 4, "front numbers: nor must the enemies be so strong for longer than by itself");
            // they are the library's own
            double Usual(string order, string name) => Library.Get(order).Settings.TryGetValue(name, out SettingDef s) ? s.Default : double.NaN;
            Check(Usual("raid", "avoid_hours") == FrontRules.AvoidHours && Usual("harass", "withdraw_hours") == FrontRules.WithdrawHours && Library.JoinHours.Default == FrontRules.JoinHours && new[] { "besiege", "relieve", "gather" }.All(o => double.IsNaN(Usual(o, "near_hours")) || Usual(o, "near_hours") == FrontRules.NearHours),
                  "front numbers: they are the values these options have in the library");
            double around = FrontRules.Around;
            try
            {
                bool usual = FrontJudgedKnown("{\"do\": \"patrol\", \"lord\": \"lord_1\", \"at\": \"town_R1\"}").Allowed;
                FrontRules.Around = 30;
                Check(usual && FrontKeepsKnown("{\"do\": \"patrol\", \"lord\": \"lord_1\", \"at\": \"town_R1\"}", "40", "30") && FrontJudgedKnown("{\"do\": \"patrol\", \"lord\": \"lord_1\", \"at\": \"town_R1\", \"radius\": 30}").Allowed,
                      "front numbers: a patrol that names no radius has the usual one, and that one has to lie in the area too");
            }
            finally { FrontRules.Around = around; }
            Check(FrontJudgedKnown("{\"do\": \"patrol\", \"lord\": \"lord_1\", \"at\": \"town_R1\", \"radius\": 45}").Allowed && FrontKeepsKnown("{\"do\": \"patrol\", \"lord\": \"lord_1\", \"at\": \"town_R1\", \"radius\": 46}", "46", "45") && FrontKeepsKnown("{\"do\": \"patrol\", \"lord\": \"lord_1\", \"at\": \"town_R1\", \"settings\": {\"Radius\": \"80\"}}", "80")
                  && FrontKeepsKnown("{\"do\": \"patrol\", \"lord\": \"lord_1\", \"at\": \"town_R1\", \"radius\": 0}", "nothing holds him") && FrontKeepsKnown("{\"do\": \"patrol\", \"lord\": \"lord_1\", \"at\": \"town_R1\", \"radius\": -5}", "nothing holds him") && FrontKeepsKnown("{\"do\": \"adjust\", \"lord\": \"lord_1\", \"radius\": 60}", "60")
                  && FrontKeepsKnown("{\"do\": \"hold\", \"lord\": \"lord_1\", \"then\": {\"do\": \"patrol\", \"at\": \"town_R1\", \"radius\": 60}}", "next", "60"), "front numbers: no patrol wider than the area, and none that the game may range as it likes (0)");
            Check(FrontKeepsKnown("{\"do\": \"recruit\", \"lord\": \"lord_1\", \"at\": \"town_R1\", \"garrison_floor\": 500}", "garrisons") && FrontKeepsKnown("{\"do\": \"adjust\", \"lord\": \"lord_1\", \"settings\": {\"garrison_floor\": \"1\"}}", "garrisons") && FrontJudgedKnown("{\"do\": \"recruit\", \"lord\": \"lord_1\", \"at\": \"town_R1\"}").Allowed,
                  "front numbers: nobody takes men out of a garrison");
            // the last one written counts, as at the door
            JObject twice = One("besiege", "\"pull_back\": 0.5, \"Pull_Back\": 0.6, \"settings\": {\"pull_back\": 9, \"near_hours\": 30, \"NEAR_HOURS\": 2}");
            Check(Of(twice, "pull_back") == 0.6 && Of(twice, "near_hours") == 24 && Of(One("besiege", "\"pull_back\": NaN"), "pull_back") == 0.8 && Of(One("engage", "\"give_up_odds\": Infinity"), "give_up_odds") == 0.8, "front numbers: written twice, or as what is no number, a limit still holds");
        }

        private static void FrontRulesArmies()
        {
            const string first = "{\"do\": \"disband\", \"lord\": \"lord_1\"}", third = "{\"do\": \"disband\", \"lord\": \"lord_3\"}";
            Check(!FrontGives(third) && FrontJudgedKnown(third).Allowed && FrontKeepsKnown(first, "Elrohir", "card") && FrontKeepsKnown("{\"do\": \"hold\", \"lord\": \"lord_1\", \"then\": " + first + "}", "next", "Elrohir") && FrontKeepsKnown("{\"do\": \"disband\", \"lord\": \"lord_5\"}", "no party"),
                  "front armies: one is disbanded only when all in it are on the card, and never while nobody knows who is");
            FrontCard clans = FrontOf(FrontWritten.Replace("\"lord_5\"", "\"lord_c\""));
            Check(FrontJudgedKnown("{\"do\": \"disband\", \"lord\": \"lord_c\"}", clans).Why.Contains("your own party") && FrontJudgedKnown("{\"do\": \"besiege\", \"lord\": \"lord_1\", \"at\": \"town_MM3\"}").Allowed, "front armies: never one that I march in; its leader may be ordered whoever marches with him");
            // whom he follows, joins or backs: lord_2 marches in the army of lord_1, lord_3 is outside the area, nobody knows where lord_5 is
            FrontCard two = FrontOf(FrontWritten.Replace("\"lord_1\", ", ""));
            bool Goes(string verb, string whom, FrontCard c) => FrontJudgedKnown("{\"do\": \"" + verb + "\", \"lord\": \"lord_4\", \"target\": \"" + whom + "\"}", c).Allowed;
            Check(new[] { "follow", "join", "reserve" }.All(v => Goes(v, "lord_1", null) && Goes(v, "lord_2", null) && !Goes(v, "lord_9", null) && !Goes(v, "lord_2", two) && !Goes(v, "lord_c", clans) && !Goes(v, "lord_3", null) && !Goes(v, "lord_5", null)),
                  "front armies: he follows, joins and backs only lords of the task who are in its area, and none who marches in an army of another or in mine");
            // my clan's influence: spent only on my yes, and the price stands in the reason
            FrontWorld pays = FrontKnown();
            var priced = new List<JObject>();
            double price = 0;
            pays.Influence = o => { priced.Add(o); return price; };
            string Gathers(string lord, string more = "") => "{\"do\": \"gather\", \"lord\": \"" + lord + "\", \"at\": \"town_R1\", \"lords\": [\"lord_4\"]" + more + "}";
            Check(FrontJudged(Gathers("lord_1"), null, pays).Allowed && priced.Count == 1 && (string)priced[0]["lord"] == "lord_1" && FrontJudged("{\"do\": \"defend\", \"lord\": \"lord_1\", \"at\": \"town_R1\"}", null, pays).Allowed && priced.Count == 1,
                  "front influence: an order that costs my clan nothing is given, and only those that can cost any are priced");
            price = 37.2;
            FrontVerdict dear = FrontJudged(Gathers("lord_1", ", \"then\": {\"do\": \"besiege\", \"at\": \"town_MM3\"}"), null, pays), far = FrontJudged("{\"do\": \"gather\", \"lord\": \"lord_1\", \"at\": \"town_FAR\", \"lords\": [\"lord_4\"]}", null, pays);
            Check(!dear.Allowed && dear.Why.Contains("38 influence") && priced.Last()["then"] == null && dear.Order["then"] != null && !far.Allowed && far.Why.Contains("38 influence") && far.Why.Contains("Dale")
                  && FrontJudged("{\"do\": \"goto\", \"lord\": \"lord_1\", \"at\": \"town_R1\", \"then\": " + Gathers("lord_1") + "}", null, pays).Why.Contains("38 influence") && !FrontJudged("{\"do\": \"boost\", \"lord\": \"lord_1\"}", null, pays).Allowed,
                  "front influence: one that costs some is proposed with the price, beside another reason too, as a next order too (" + dear.Why + " / " + far.Why + ")");
            price = double.NaN;
            Check(FrontJudged(Gathers("lord_1"), null, pays).Why.Contains("nobody can say") && FrontJudgedKnown(Gathers("lord_1")).Allowed && FrontJudged(Gathers("lord_c"), clans, FrontMade()).Why.Contains("influence") && FrontJudged("{\"do\": \"boost\", \"lord\": \"lord_c\"}", clans, FrontMade()).Why.Contains("influence"),
                  "front influence: when nobody can say what it costs it is proposed, and while nobody is asked, whatever calls lords under one of my own clan");
            // an army that leaves takes its guards along
            FrontWorld g = FrontKnown();
            var guards = new HashSet<string> { "lord_3", "lord_4", "lord_2" };
            g.HostNear = p => p == "town_R1"; g.GuardOf = l => guards.Contains(l) ? "town_R1" : null; g.Guarding = p => p == "town_R1" ? guards.Count : 0;
            bool Lets(string order) => FrontJudged(order, null, g).Allowed;
            Check(!Lets("{\"do\": \"patrol\", \"lord\": \"lord_3\", \"at\": \"castle_CA\"}") && Lets("{\"do\": \"patrol\", \"lord\": \"lord_4\", \"at\": \"castle_CA\"}") && Lets("{\"do\": \"defend\", \"lord\": \"lord_3\", \"at\": \"town_R1\"}") && !Lets("{\"do\": \"free\", \"lord\": \"lord_3\"}") && !Lets("{\"do\": \"release\", \"lord\": \"lord_3\"}")
                  && !Lets("{\"do\": \"release\", \"lord\": \"lord_1\", \"lords\": [\"lord_2\", \"lord_4\"]}") && Lets("{\"do\": \"release\", \"lord\": \"lord_1\", \"lords\": [\"lord_2\"]}"), "front guards: who leads an army away from a place takes its guards along, and one who is let go guards it no longer");
        }
    }
}
