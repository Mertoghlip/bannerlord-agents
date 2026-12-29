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
            ["village_R1_1"] = new double[] { 105, 104 }, ["town_FAR"] = new double[] { 600, 600 }, ["castle_HOME"] = new double[] { 300, 100 }, ["castle_ORC"] = new double[] { 150, 90 }
        };
        private static readonly Dictionary<string, string> FrontNames = new Dictionary<string, string>
        {
            ["town_R1"] = "Imladris Gate", ["castle_R2"] = "Hollin", ["town_MM3"] = "Nanduhirion", ["castle_CA"] = "Caradhras", ["town_FAR"] = "Dale", ["castle_HOME"] = "Imnagath", ["castle_ORC"] = "Sirannon",
            ["lord_1"] = "Osven", ["lord_2"] = "Berelach", ["lord_3"] = "Górli", ["lord_4"] = "Halbarad", ["lord_5"] = "Beleg", ["lord_9"] = "Elrohir", ["lord_c"] = "Ioreth", ["me"] = "Mert",
            ["orc_near"] = "Vugra", ["orc_far"] = "Kisha"
        };

        private static FrontWorld FrontMade()
        {
            var ours = new HashSet<string> { "town_R1", "castle_R2", "village_R1_1", "castle_HOME", "town_FAR" };
            var parties = new Dictionary<string, double[]> { ["orc_near"] = new double[] { 170, 110 }, ["orc_far"] = new double[] { 500, 100 } };
            var lords = new Dictionary<string, double[]> { ["lord_1"] = new double[] { 100, 100 }, ["lord_2"] = new double[] { 100, 101 }, ["lord_3"] = new double[] { 290, 100 }, ["lord_9"] = new double[] { 101, 100 } };
            double[] At(Dictionary<string, double[]> d, string id) => id != null && d.TryGetValue(id, out double[] p) ? p : null;
            return new FrontWorld
            {
                Player = "me", ClanLords = new HashSet<string> { "lord_c" }, IsLord = l => FrontNames.ContainsKey(l) && l.StartsWith("lord_"), LeadsNow = l => l != "lord_5", IsPlace = FrontPlaces.ContainsKey, Ours = ours.Contains,
                PlaceAt = p => At(FrontPlaces, p), LordAt = l => At(lords, l), PartyAt = p => At(parties, p), Name = id => FrontNames.TryGetValue(id, out string n) ? n : id
            };
        }

        private const string FrontWritten = "{\"name\": \"orc front\", \"goal\": \"hold the pass and take Nanduhirion\", \"hold\": [\"town_R1\", \"castle_R2\"], \"take\": [\"town_MM3\"], \"places\": [], "
                                            + "\"lords\": [\"lord_1\", \"lord_2\", \"lord_3\", \"lord_4\", \"lord_5\"], \"clan_lords\": false, \"pull_back\": 0.8, \"stay\": 2, \"report_days\": 2, \"ends_when\": \"Nanduhirion is ours\"}";

        private static FrontCard FrontOf(string json) => FrontCard.Read(JObject.Parse(json), FrontMade(), out _);

        /// <summary>The card of a task I hand over, how it begins, changes and ends, and which orders it allows (unit front-card).</summary>
        private static void FrontCardChecks()
        {
            FrontCardReadChecks();
            FrontBookChecks();
            FrontRulesWhomWhere();
            FrontRulesVerbs();
            FrontRulesLimit();
            FrontRulesGuards();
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
            Check(Faults("{\"lords\": [\"lord_c\"]}").Contains("Ioreth") && Faults("{\"lords\": [\"lord_c\"], \"clan_lords\": true}") == "" && Faults("{\"lords\": [\"lord_5\"]}") == "",
                  "front card: a lord of my own clan needs the card's word for it; one who leads no party now may stand on it");
            Check(Faults("{\"stay\": 2.5}").Contains("\"stay\"") && Faults("{\"stay\": 21}").Contains("20") && Faults("{\"pull_back\": 75}").Contains("\"pull_back\"") && Faults("{\"report_days\": \"often\"}").Contains("often") && Faults("{\"stay\": 0}") == ""
                  && Faults("{\"lords\": [], \"hold\": [], \"take\": [], \"goal\": \"\"}").Split(';').Length == 3, "front card: a number outside its setting's limits is named, not bent into them; without a goal, a place or a lord there is no card");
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
            Check(b.Change(JObject.Parse("{\"clan_lords\": true, \"lords\": [\"lord_1\", \"lord_c\"]}"), 9, true, w) == null && b.Change(JObject.Parse("{\"clan_lords\": false}"), 10, true, w)?.Contains("Ioreth") == true, "front book: my clan's lords no longer to be used: one still on the card is named");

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
            clans.ClanLords = true;
            Check(!without && FrontRules.Judge(JObject.Parse("{\"do\": \"defend\", \"lord\": \"lord_c\", \"at\": \"town_R1\"}"), clans, FrontMade()).Allowed, "front rules: a lord of my own clan only when the card says so");

            // names, brackets, a party's id, and "at" and "target" for one another
            FrontVerdict named = FrontJudged("{\"order\": \"Defend\", \"lord\": \"gorli\", \"place\": \"[Imladris gate]\", \"lords\": \"Osven, [lord_2]\"}");
            Check(named.Allowed && (string)named.Order["lord"] == "lord_3" && (string)named.Order["place"] == "town_R1" && named.Order["lords"].Select(x => (string)x).SequenceEqual(new[] { "lord_1", "lord_2" }),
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
                  && FrontKeeps(deep + ", \"then\": {\"do\": \"goto\", \"lord\": \"lord_9\", \"at\": \"town_R1\"}" + end, "Elrohir") && FrontKeeps(deep + ", \"then\": [{\"do\": \"goto\", \"at\": \"town_R1\"}, {\"do\": \"wages\", \"cap\": 5}]" + end, "wages"),
                  "front rules: what is to come next is looked at to any depth, and in a list too");

            // back to the nearest place of ours, wherever it is
            FrontWorld near = FrontMade();
            near.NearestOurs = at => at[0] > 250 ? "castle_HOME" : "town_R1";
            Check(FrontGives("{\"do\": \"garrison\", \"lord\": \"lord_3\", \"at\": \"castle_HOME\"}") && FrontGives("{\"do\": \"goto\", \"lord\": \"lord_3\", \"at\": \"castle_HOME\"}", near) && !FrontGives("{\"do\": \"goto\", \"lord\": \"lord_3\", \"at\": \"town_FAR\"}", near)
                  && !FrontGives("{\"do\": \"goto\", \"lord\": \"lord_1\", \"at\": \"castle_HOME\"}", near) && !FrontGives("{\"do\": \"garrison\", \"lord\": \"lord_1\", \"at\": \"castle_HOME\"}") && !FrontGives("{\"do\": \"patrol\", \"lord\": \"lord_3\", \"at\": \"castle_HOME\"}"),
                  "front rules: a lord out there may go inside the nearest castle of ours, and nowhere else outside");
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
            string[] army = { "add", "release", "disband", "boost", "adjust", "then" };
            var given = ToolDef.Reserved.Except(army, StringComparer.OrdinalIgnoreCase).Concat(new[] { "gift", "grain", "wages", "my_army", "party_ai", "projects", "garrison_plan", "garrison_template", "garrison_defaults", "garrison_party", "free", "release", "declare_war", "dance" })
                                         .Where(v => FrontGives("{\"do\": \"" + v + "\", \"lord\": \"lord_1\", \"at\": \"town_R1\", \"amount\": 1}")).ToList();
            Check(given.Count == 0, "front rules: gold, grain, wages, my army, garrisons, buildings, the panel, letting a lord go and what nobody knows are never given (" + string.Join(", ", given) + ")");
            Check(FrontGives("{\"do\": \"add\", \"lord\": \"lord_1\", \"lords\": [\"lord_2\"]}") && FrontKeeps("{\"do\": \"add\", \"lord\": \"lord_1\", \"lords\": [\"lord_9\"]}", "Elrohir") && FrontGives("{\"do\": \"release\", \"lord\": \"lord_1\", \"lords\": \"lord_2\"}") && FrontGives("{\"do\": \"disband\", \"lord\": \"lord_1\"}")
                  && FrontGives("{\"do\": \"gather\", \"lord\": \"lord_1\", \"at\": \"town_R1\", \"lords\": [\"lord_2\"], \"then\": {\"do\": \"besiege\", \"at\": \"town_MM3\"}}") && FrontKeeps("{\"do\": \"gather\", \"lord\": \"lord_1\", \"at\": \"town_R1\", \"lords\": [\"me\"]}", "your own party"),
                  "front rules: an army under a lord of the task, out of lords of the task");
            Check(FrontKeeps("{\"do\": \"besiege\", \"lord\": \"lord_1\", \"at\": \"castle_ORC\"}", "Sirannon", "taken") && FrontKeeps("{\"do\": \"hold\", \"lord\": \"lord_1\", \"then\": {\"do\": \"besiege\", \"at\": \"castle_ORC\"}}", "Sirannon", "taken") && FrontKeeps("{\"do\": \"besiege\", \"lord\": \"lord_1\"}", "which place")
                  && FrontGives("{\"do\": \"besiege\", \"lord\": \"lord_1\", \"at\": \"nanduhirion\"}"), "front rules: a siege only of what the card says may be taken");
            Check(FrontKeeps("{\"do\": \"raid\", \"lord\": \"lord_1\", \"at\": \"castle_ORC\", \"settings\": {\"reach_hours\": 20}}", "others"), "front rules: a raid that goes on to villages nobody named isn't given");

            // orders my lieutenant wrote itself
            ToolDef Own(string name, string takes, string settings, string does) => ToolDef.FromJson("{\"tool\": \"" + name + "\", \"about\": \"x\", \"takes\": {" + takes + "}, \"settings\": {" + settings + "}, \"start\": \"a\", \"states\": {\"a\": {\"about\": \"x\", \"do\": \"" + does
                                                   + "\", \"when\": [{\"if\": \"hours_running > 40\", \"go\": \"b\", \"poke\": \"over\"}]}, \"b\": {\"about\": \"x\", \"end\": \"free\"}}}", name, "player_k");
            var mine = new[] { Own("watch_loop", "\"at\": \"own_holding: x\", \"lords\": true", "", "defend at"), Own("my_siege", "\"at\": \"enemy_fort: x\"", "\"pull_back\": [1, 0.3, 3, \"x\"]", "besiege at"), Own("blind_siege", "\"at\": \"enemy_fort: x\"", "", "besiege at") }.ToDictionary(d => d.Name);
            Check(mine.Values.All(d => d.Valid && d.Own), "front rules: the made-up orders are sound (" + string.Join("; ", mine.Values.SelectMany(d => d.Problems)) + ")");
            FrontWorld w = FrontMade();
            w.OwnOrder = n => mine.TryGetValue(n, out ToolDef d) ? d : null;
            FrontVerdict sieged = FrontJudged("{\"do\": \"my_siege\", \"lord\": \"lord_1\", \"at\": \"town_MM3\"}", null, w), none = FrontJudged("{\"do\": \"blind_siege\", \"lord\": \"lord_1\", \"at\": \"town_MM3\"}", null, w);
            Check(FrontGives("{\"do\": \"watch_loop\", \"lord\": \"lord_1\", \"at\": \"town_R1\"}", w) && !FrontGives("{\"do\": \"watch_loop\", \"lord\": \"lord_1\", \"at\": \"town_R1\"}") && !FrontGives("{\"do\": \"watch_loop\", \"lord\": \"lord_1\", \"at\": \"town_FAR\"}", w)
                  && !FrontGives("{\"do\": \"watch_loop\", \"lord\": \"lord_1\", \"at\": \"town_R1\", \"lords\": [\"lord_9\"]}", w), "front rules: an order my lieutenant wrote itself goes by the same lords and places; one nobody knows isn't given");
            Check(sieged.Allowed && (double)sieged.Order["pull_back"] == 0.8 && !FrontGives("{\"do\": \"my_siege\", \"lord\": \"lord_1\", \"at\": \"castle_ORC\"}", w) && !none.Allowed && none.Why.Contains("pulling back") && none.Order["pull_back"] == null,
                  "front rules: one that besieges needs the card's word for the place and a limit it can carry (" + sieged.Why + " | " + none.Why + ")");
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
                  && AgentChannel.OrderFrom(S(", \"settings\": {\"near_hours\": 6, \"food_home\": 2, \"PULL_BACK\": 9}"), null, -1, "x").Settings is Dictionary<string, double> set && set["near_hours"] == 6 && set["food_home"] == 2 && set["pull_back"] == 0.8 && set.Count == 3,
                  "front limit: also under \"settings\", in other letters, in quotes or as a word; the other options are free");
            JObject two = FrontJudged("{\"do\": \"goto\", \"lord\": \"lord_1\", \"at\": \"town_R1\", \"then\": {\"do\": \"besiege\", \"at\": \"town_MM3\", \"pull_back\": 3, \"then\": {\"do\": \"engage\", \"target\": \"orc_near\"}}}").Order;
            JObject proposed = FrontJudged("{\"do\": \"besiege\", \"lord\": \"lord_1\", \"at\": \"castle_ORC\"}").Order;
            Check(Of(two) == null && Of(two["then"]) == 0.8 && Of(two["then"]["then"], "give_up_odds") == 0.8 && Of(proposed) == 0.8 && Of(FrontJudged("{\"do\": \"defend\", \"lord\": \"lord_1\", \"at\": \"town_R1\"}").Order) == null, "front limit: in the next orders too, and in one that is only proposed; none where nobody attacks");
            JObject New(string set1) => FrontJudged("{\"do\": \"adjust\", \"lord\": \"lord_1\", " + set1 + "}").Order;
            Check(Of(New("\"pull_back\": 3")) == 0.8 && Of(New("\"settings\": {\"give_up_odds\": 10}"), "give_up_odds") == 0.8 && Of(New("\"pull_back\": 0.6")) == 0.6 && New("\"storm\": 2").Count == 3, "front limit: new numbers for an order under way can't loosen it");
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
    }
}
