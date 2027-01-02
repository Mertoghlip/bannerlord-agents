using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using BannerlordAgents;
using BannerlordAgents.Battle;
using Newtonsoft.Json.Linq;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using Part = ShapedBench.RetreatChecks.Part;

namespace ShapedBench
{
    /// <summary>
    /// The word of a realm's agent for the commander of its army (ontology area battle-word): the word itself, the book out of an answer, the way through the channel, a save and a load on files
    /// of its own, and what it does in the made-up battle of OrderChecks, where the module's BattleAgent and BattleHands are real.
    /// </summary>
    internal static class WordChecks
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private const double Now = 1000;

        internal static void All()
        {
            Said();
            WhichCounts();
            Counted();
            Became();
            Book();
            Channel();
            MadeBattle.Ready();
            try { AtAllCosts(); Holds(); }
            finally { MadeBattle.Over(); }
        }

        private static BattleWord Word(string kind = "realm", string id = "realm", string name = null, string say = null, int? men = null, double? share = null, bool costs = false, double? until = null, double? x = null, double? y = null, double hours = Now)
            => new BattleWord { Kind = kind, For = id, Name = name, Say = say, LossesMen = men, LossesPercent = share, AtAllCosts = costs, Until = until, X = x, Y = y, Hours = hours, Load = "L1", Campaign = "camp", Poke = 3 };
        private static string When(double h) => Text.When(h);
        private static void Same(string what, IEnumerable<string> got, params string[] want) { List<string> l = got?.ToList(); Check.That(what, l != null && l.SequenceEqual(want), l == null ? "null" : string.Join(" / ", l)); }

        // ---------- what the commander reads ----------

        private static void Said()
        {
            const string binds = "It binds you like an order. If you go against it, say why in \"against_word\": your realm's agent reads that after the battle.",
                lost = " Lost are the fallen and those who panic and run off the field, not men who leave it on a \"retreat\". You are woken when it has come to that.", all = " All your men are those on the field and those still to come.";
            var names = new Dictionary<string, string> { ["lord_3_1"] = "Khamûl" };
            Same("no word", BattleWord.Told(null, true, null), "Your realm's agent has given no word for this battle. You go by your own judgement.");
            Same("a text for a lord, its ids named", BattleWord.Told(Word("lord", "lord_3_1", "Khamûl", "lord_3_1 takes the bridge."), true, names), "For every army that Khamûl leads, given " + When(Now) + ": \"Khamûl [lord_3_1] takes the bridge.\"", binds);
            Same("a number", BattleWord.Told(Word(men: 3000), true, names), "For the whole realm, given " + When(Now) + ".", "You are to retreat once 3000 of your men are lost." + lost, binds);
            Same("a share", BattleWord.Told(Word("place", "town_V2", "Osgiliath", share: 40.25), true, names), "For battles at or near Osgiliath, given " + When(Now) + ".", "You are to retreat once 40.3 percent of all your men are lost." + all + lost, binds);
            Same("both", BattleWord.Told(Word(men: 3000, share: 40), true, null).Skip(1), "You are to retreat once 3000 of your men or 40 percent of them all are lost, whichever comes first." + all + lost, binds);
            Same("losses where no retreat is", BattleWord.Told(Word(men: 3000, share: 40), false, null).Skip(1), "It names losses at which to retreat (3000 men or 40 percent), but in this battle there is no \"retreat\", so that doesn't hold.", binds);
            foreach (bool may in new[] { true, false }) Same("at all costs", BattleWord.Told(Word(costs: true), may, null).Skip(1), may ? "At all costs: in this battle you have no \"retreat\"." : "It says to win at all costs. That changes nothing: there is no \"retreat\" in this battle.", binds);
            BattleWord a = Word(say: "Hold.", until: 1100), later = Word(say: "Hold.", hours: 1010, until: 1200);
            Check.That("the same but for its dates is no change", BattleWord.Same(a, later) && BattleWord.Same(null, null) && !BattleWord.Same(a, null) && !BattleWord.Same(null, a) && !BattleWord.Same(a, Word(say: "Hold!")) && !BattleWord.Same(a, Word("lord", "lord_1", "X", "Hold."))
                && !BattleWord.Same(a, Word(say: "Hold.", costs: true)) && !BattleWord.Same(a, Word(say: "Hold.", men: 1)) && BattleWord.Changed(a, later, true, null) == null);
            Same("a changed one is told whole", BattleWord.Changed(null, a, true, null), "This changed while the field was loading, and is what holds now.", "For the whole realm, given " + When(Now) + ": \"Hold.\"", binds);
            Same("one taken back", BattleWord.Changed(a, null, true, null), "Your realm's agent has taken its word back while the field was loading. You go by your own judgement.");
        }

        private static void WhichCounts()
        {
            BattleWord realm = Word(say: "r"), lord = Word("lord", "lord_1", "A", "l"), town = Word("place", "town_1", "T", "t", x: 100, y: 100), spot = Word("place", "p96_100", "S", "s", x: 96, y: 100), far = Word("place", "p90_90", "F", "f", x: 90, y: 90);
            BattleWord[] all = { realm, lord, town, spot, far };
            string Of(IEnumerable<BattleWord> l, string who, string place, double x, double y, double h = Now) => BattleWord.Counts(l, h, who, place, x, y)?.Say;
            Check.That("the leading lord's goes first", Of(all, "lord_1", "town_1", 100, 100) == "l" && Of(all, "lord_2", "town_1", 0, 0) == "t" && Of(all, null, null, 50, 50) == "r");
            Check.That("in the open the nearest place within six, the border included", Of(all, "lord_2", null, 98.5, 100) == "t" && Of(all, null, null, 97, 100) == "s" && Of(all, null, null, 106, 100) == "t" && Of(all, null, null, 106.1, 100) == "r" && Of(new[] { town }, null, null, 106.1, 100) == null);
            Check.That("one whose time is up is out, from that hour on", Of(new[] { Word(say: "x", until: Now) }, null, null, 0, 0) == null && Of(new[] { Word(say: "x", until: Now + 0.1), null }, null, null, 0, 0) == "x" && BattleWord.Counts(null, Now, null, null, 0, 0) == null);
        }

        // ---------- the losses ----------

        private static void Counted()
        {
            var c = new BattleWordCount(Word(men: 3000, share: 40), true, 7000);
            bool quiet = c.At == 2800 && c.Look(-1, 5000, 1) == null && c.Look(5000, -1, 1) == null && c.Lost == 0 && c.Look(2000, 799, 10) == null && c.Lost == 2799 && !c.Reached && c.Passed() == null;
            string cause = c.Look(2001, 799, 412.4);
            Check.That("the share is reached before the number", quiet && cause == "the losses in your realm's word are reached: 2800 of your 7000 men are lost, and it named 3000 men or 40 percent" && c.Reached && c.Since == 412.4, cause);
            Check.That("once, and then since when", c.Look(2500, 850, 500) == null && c.Passed() == "The losses in your realm's word are passed since 412 s; 3350 of your 7000 men are lost by now." && c.Look(0, 0, 501) == null && c.Reached, c.Passed());
            Check.That("a share is rounded up, a number holds without the size of the army", new BattleWordCount(Word(share: 40), true, 11).At == 5 && new BattleWordCount(Word(share: 7), true, 100).At == 7 && new BattleWordCount(Word(men: 50, share: 1), true, -1).At == 50 && new BattleWordCount(Word(share: 40), true, 0).At == -1);
            c = new BattleWordCount(Word(men: 5), true, -1);
            Check.That("an army whose size isn't known", c.Look(4, 1, 3) == "the losses in your realm's word are reached: 5 of your men are lost, and it named 5 men");
            foreach (BattleWordCount none in new[] { new BattleWordCount(null, true, 100), new BattleWordCount(Word(say: "x"), true, 100), new BattleWordCount(Word(men: 5), false, 100), new BattleWordCount(Word(costs: true), true, 100) })
                Check.That("nothing is counted against no word, no losses, and where no retreat is; but the lost are", none.At == -1 && none.Look(90, 5, 1) == null && !none.Reached && none.Passed() == null && none.Lost == 95);
        }

        private static void Became()
        {
            BattleWordCount Count(BattleWord w, bool may, int fell, int ran, double t = 412) { var c = new BattleWordCount(w, may, 10000); c.Look(fell, ran, t); return c; }
            BattleWord both = Word("lord", "lord_1", "Khamûl", "Take the bridge.", 3000, 40), costs = Word(costs: true);
            void Is(string what, string got, string want) => Check.That("what became of it: " + what, got == want, got);
            const string head = "Your word for Khamûl counted in it: \"Take the bridge.\".";
            Is("none", BattleWord.Became(null, true, null, 0, null, null), null);
            Is("the fight never began", BattleWord.Became(both, true, null, 0, null, null), head);
            Is("at all costs", BattleWord.Became(costs, true, null, 0, null, null), "Your word for the whole realm counted in it. It was to be won at all costs.");
            Is("refused", BattleWord.Became(costs, true, null, 1, null, "No."), "Your word for the whole realm counted in it. It was to be won at all costs. Your commander asked for a retreat once and was refused. Why it went against your word: \"No.\"");
            Is("refused twice", BattleWord.Became(costs, true, null, 2, null, null), "Your word for the whole realm counted in it. It was to be won at all costs. Your commander asked for a retreat 2 times and was refused.");
            Is("no retreat there", BattleWord.Became(both, false, Count(both, false, 4000, 0), 0, null, null), head + " It named losses at which to retreat (3,000 men or 40 percent), but this battle allowed no retreat, so that didn't hold.");
            Is("not reached", BattleWord.Became(both, true, Count(both, true, 2000, 210), 0, 300, null), head + " The losses it named (3,000 men or 40 percent) weren't reached: 2,210 men were lost. Your commander's whole army retreated from 300 s on.");
            Is("reached and retreated", BattleWord.Became(both, true, Count(both, true, 3000, 350), 0, 431.4, null), head + " The losses it named (3,000 men or 40 percent) were reached after 412 s, and 3,350 men were lost in the end. Your commander's whole army retreated from 431 s on.");
            Is("reached and went on", BattleWord.Became(both, true, Count(both, true, 3000, 350), 0, null, " "), head + " The losses it named (3,000 men or 40 percent) were reached after 412 s, and 3,350 men were lost in the end. Your commander went on. It gave no reason.");
            BattleWordCount led = Count(both, true, 3000, 350);
            led.WasAsked = false;
            Is("reached once it was decided, or while the game's AI led", BattleWord.Became(both, true, led, 0, null, null), head + " The losses it named (3,000 men or 40 percent) were reached after 412 s, and 3,350 men were lost in the end.");
            Is("and said why", BattleWord.Became(both, true, Count(both, true, 3000, 350), 0, null, "They break."), head + " The losses it named (3,000 men or 40 percent) were reached after 412 s, and 3,350 men were lost in the end. Your commander went on. Why it went against your word: \"They break.\"");
            string long_ = BattleWord.Became(Word(say: string.Join(" ", Enumerable.Repeat("word", 60))), true, null, 0, null, null);
            Check.That("a long text is cut at a space", long_.EndsWith("word...\".") && long_.Length <= 250, long_.Length);
        }

        // ---------- out of an answer ----------

        private static BattleWordWho Who(string id)
        {
            switch (id)
            {
                case "lord_3_1": case "party_9": return new BattleWordWho { Id = "lord_3_1", Kind = "lord", Name = "Khamûl" };
                case "town_V2": return new BattleWordWho { Id = id, Kind = "place", Name = "Osgiliath", X = 416, Y = 388 };
                case "p412_388": return new BattleWordWho { Id = id, Kind = "place", Name = "the spot 4 west of Osgiliath", X = 412, Y = 388 };
                default: return id.StartsWith("castle_") ? new BattleWordWho { Id = id, Kind = "place", Name = "C" + id.Substring(7), X = 0, Y = 0 } : null;
            }
        }

        private static void Book()
        {
            var b = new BattleWordBook();
            BattleWordBook.Taken Take(string word, double h = Now) => b.Take(JToken.Parse(word), h, "L1", "camp", 12, Who);
            void Is(string word, string who, string status, string reason) { BattleWordBook.Taken t = Take(word); Check.That("a word: " + status, t.Who == who && t.Status == status && t.Reason == reason, t.Who + ": " + t.Status + ": " + t.Reason); }
            const string until = "until you change or end it", order = ". Of several that fit a battle the one for its leading lord counts, then the one for its place, then the one for the realm";
            Is("{\"for\": \"[lord_3_1]\", \"say\": \" Take\\r\\nthe\\nbridge. \", \"losses_men\": \"3000\", \"losses_percent\": 40, \"until\": 48}", "Khamûl [lord_3_1]", "kept", "\"Take the bridge.\"; retreat once 3,000 men or 40 percent are lost, which doesn't hold: no battle against him has a retreat; until " + When(Now + 48));
            Is("{\"for\": \"party_9\", \"losses_men\": 3000}", "Khamûl [lord_3_1]", "changed", "retreat once 3,000 men are lost, which doesn't hold: no battle against him has a retreat; " + until);
            Is("{\"for\": \"town_V2\", \"at_all_costs\": \"true\", \"losses\": 5, \"why\": \"x\", \"say\": null}", "Osgiliath [town_V2]", "kept", "at all costs, which changes nothing: no battle against him has a retreat; " + until + ". Nobody knows these parts, and they are left out: \"losses\", \"why\"" + order);
            Is("{\"for\": \"Realm\", \"losses_percent\": 12.5, \"at_all_costs\": false}", "the whole realm", "kept", "retreat once 12.5 percent of the men are lost, which doesn't hold: no battle against him has a retreat; " + until + order);
            Is("{\"for\": \"town_V2\", \"end\": true, \"say\": 5}", "Osgiliath [town_V2]", "ended", "ended, as you asked");
            Is("{\"for\": \"town_V2\", \"end\": true}", "Osgiliath [town_V2]", "refused", "no word of yours is in force for Osgiliath [town_V2]");
            Is("\"Take the bridge.\"", "?", "refused", "write each word as an object, for example {\"for\": \"realm\", \"say\": \"Take the bridge.\"}");
            Is("{\"say\": 5, \"losses_men\": 0, \"losses_percent\": 100, \"at_all_costs\": 1, \"until\": -1}", "?", "refused", "\"for\" is missing: write \"realm\", the id of a lord of yours, or the id of a castle, a town, a village or a spot [pX_Y]; \"say\" must be text; "
                + "\"losses_men\" must be a whole number, 1 or more; \"losses_percent\" must be a number from 1 to 99; \"at_all_costs\" must be true or false; \"until\" must be a number of hours from now, above 0");
            Is("{\"for\": \"lord_9_9\", \"say\": \" \"}", "lord_9_9", "refused", "\"for\": lord_9_9 is no lord of yours and no castle, town, village or spot your realm knows; it says nothing: give \"say\", \"losses_men\", \"losses_percent\" or \"at_all_costs\"");
            Is("{\"for\": \"lord_3_1\", \"at_all_costs\": true, \"losses_men\": 5}", "Khamûl [lord_3_1]", "refused", "\"at_all_costs\" and losses don't go together: give one of them");
            // one that is too long is cut at a space, and the answer says so
            var cut = new BattleWordBook();
            BattleWordBook.Taken was = cut.Take(JToken.Parse("{\"for\": \"lord_3_1\", \"say\": \"" + string.Join(" ", Enumerable.Repeat("bridge", 200)) + "\", \"losses_men\": 7}"), Now, "L1", "camp", 12, Who);
            Check.That("a word that is too long is cut", was.Status == "kept" && was.Reason.Contains("\"say\" had 1,399 characters, and 1,000 are the most: it was cut where") && cut.Standing(Now)[0].Say.Length <= 1000 && cut.Standing(Now)[0].Say.StartsWith("bridge bridge ") && !cut.Standing(Now)[0].Say.Contains("bridg ") && cut.Standing(Now)[0].LossesMen == 7, was.Reason);
            Check.That("what stood before a refused one stands on", b.Standing(Now).Count == 2 && b.Standing(Now)[0].LossesMen == 3000 && b.Standing(Now)[0].For == "lord_3_1" && b.Standing(Now)[0].Hours == Now && b.Standing(Now)[0].Poke == 12);
            string page = b.Page(Now);
            Check.That("the page, lords first", page == "YOUR WORDS TO THE COMMANDER WHO LEADS YOUR ARMIES AGAINST THE HUMAN PLAYER (2 of 12)\n- Khamûl [lord_3_1]: retreat once 3,000 men are lost, which doesn't hold: no battle against him has a retreat; " + until + ". Given " + When(Now) + ".\n- the whole realm: retreat once 12.5 percent of the men are lost, which doesn't hold: no battle against him has a retreat; " + until + ". Given " + When(Now) + "."
                && new BattleWordBook().Page(Now) == null, page);

            // at the most there can be, and time that is up
            for (int i = 0; i < 9; i++) Take("{\"for\": \"castle_" + i + "\", \"say\": \"x\"}");
            Take("{\"for\": \"castle_9\", \"say\": \"x\", \"until\": 2}");
            Is("{\"for\": \"p412_388\", \"say\": \"x\"}", "the spot 4 west of Osgiliath [p412_388]", "refused", "12 words of yours are in force, and that is the most: end one first (\"end\": true)");
            Check.That("one more than twelve only once a time is up", b.Standing(Now).Count == 12 && b.Standing(Now + 2).Count == 11 && Take("{\"for\": \"p412_388\", \"say\": \"x\"}", Now + 2).Status == "kept" && b.Standing(Now + 2).Count == 12);

            // beside a save
            IReadOnlyList<BattleWord> before = b.Standing(Now + 2);
            JArray kept = (JArray)JToken.Parse(b.Export(Now + 2).ToString());
            Check.That("what is written beside a save", kept.Count == 12 && kept[0].ToString(Newtonsoft.Json.Formatting.None) == "{\"for\":\"lord_3_1\",\"kind\":\"lord\",\"name\":\"Khamûl\",\"losses_men\":3000,\"hours\":1000.0,\"load\":\"L1\",\"campaign\":\"camp\",\"poke\":12}"
                && (string)kept[1]["for"] == "realm" && kept[1]["name"] == null && kept[11].ToString(Newtonsoft.Json.Formatting.None).StartsWith("{\"for\":\"p412_388\",\"kind\":\"place\",\"name\":\"the spot 4 west of Osgiliath\",\"x\":412,\"y\":388,\"say\":\"x\","), kept[0].ToString(Newtonsoft.Json.Formatting.None));
            Take("{\"for\": \"lord_3_1\", \"end\": true}", Now + 3);
            Take("{\"for\": \"castle_0\", \"say\": \"later\"}", Now + 3);
            b.Import(kept, "camp");
            Check.That("a load brings back exactly those: none given later, and one that was ended stands again", b.Standing(Now + 2).Count == 12 && b.Standing(Now + 2).Zip(before, (x, y) => x.For == y.For && x.Kind == y.Kind && x.Name == y.Name && x.Say == y.Say && x.LossesMen == y.LossesMen && x.LossesPercent == y.LossesPercent && x.X == y.X && x.Hours == y.Hours && x.Load == y.Load).All(x => x));
            kept[0]["campaign"] = "other"; kept[1] = "broken"; kept[2]["losses_men"] = "many"; ((JObject)kept[3]).Remove("hours");
            b.Import(kept, "camp");
            Check.That("one of another campaign, and one that can't be read, is passed over", b.Standing(Now + 2).Count == 8);
            b.Import(null, "camp");
            Check.That("without a file none is in force", b.Standing(Now).Count == 0 && b.Export(Now).Count == 0);

            // right after a load no name can be looked up yet
            BattleWordBook.Taken lord = b.Take(JToken.Parse("{\"for\": \"lord_3_1\", \"say\": \"x\"}"), Now, "L1", "camp", 1, null), realm = b.Take(JToken.Parse("{\"for\": \"realm\", \"say\": \"x\"}"), Now, "L1", "camp", 1, null);
            Check.That("before the realm's first hour only a word for the realm is taken", lord.Status == "refused" && lord.Reason == "no hour of your realm has been copied yet, so its names cannot be checked" && realm.Status == "kept", lord.Reason);
        }

        // ---------- through the channel, a save and a load ----------

        private static void Channel()
        {
            string root = Path.Combine(Environment.GetEnvironmentVariable("BANNERLORD_AGENTS_ROOT"), "word-bench-" + Guid.NewGuid().ToString("N").Substring(0, 6));
            AgentConfig Agent(string realm, string kind) => new AgentConfig { Realm = realm, Mode = "live", Kind = kind, Workspace = Path.Combine(root, realm), ChannelDir = Path.Combine(root, realm, "warroom"), LogDir = root };
            Bridge.CampaignId = "word-bench"; Bridge.LoadId = "L9"; Bridge.LoadedAt = Now;
            Brain.Reset("word-bench", Now, new List<AgentConfig> { Agent("rhun", "realm"), Agent("new_kingdom", "lieutenant") }, null, null);
            RealmAgent rhun = Agents.Of("rhun"), mine = Agents.Of("new_kingdom");
            foreach (RealmAgent a in new[] { rhun, mine }) { Directory.CreateDirectory(Path.Combine(a.Config.ChannelDir, "orders")); a.Channel.Scan(); }   // the first look sets aside what lay there before
            string[] Answer(RealmAgent a, int poke, string words)
            {
                string dir = Path.Combine(a.Config.ChannelDir, "orders"), log = Path.Combine(a.Config.ChannelDir, "receipts.log"), f = Path.Combine(dir, "poke-" + poke + ".json");
                Directory.CreateDirectory(dir);
                int had = File.Exists(log) ? Lines(log).Length : 0;
                a.Channel.OnPoke(poke, Now, new List<Trigger>(), "");
                File.WriteAllText(f, "{\"poke\": " + poke + ", \"orders\": [], \"battle_word\": " + words + "}");
                File.SetLastWriteTimeUtc(f, DateTime.UtcNow.AddSeconds(-2));
                a.Channel.Scan();
                BannerlordAgents.Files.FlushAll();
                return Lines(log).Skip(had).Select(l => l.Substring(l.IndexOf("poke #"))).ToArray();
            }
            string[] Lines(string log) { using (var fs = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var r = new StreamReader(fs)) return r.ReadToEnd().Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Contains("poke #")).ToArray(); }

            string[] told = Answer(rhun, 41, "[{\"for\": \"realm\", \"say\": \"Hold.\", \"until\": 48}, {\"for\": \"lord_3_1\", \"say\": \"x\"}]");
            Check.That("in an answer that holds nothing else, before the realm's first hour, with the hour loaded as now", told.Length == 2 && told[0] == "poke #41, poke-41.json word 1 (the whole realm): KEPT. \"Hold.\"; until " + When(Now + 48) + "."
                && told[1] == "poke #41, poke-41.json word 2 (lord_3_1): REFUSED. no hour of your realm has been copied yet, so its names cannot be checked." && rhun.Words.Standing(Now + 47).Count == 1 && rhun.Words.Standing(Now + 48).Count == 0, string.Join(" / ", told));
            var s = new Snapshot { Watched = "rhun", Hours = Now, PlayerFaction = "new_kingdom" };
            void Lord(string party, string hero, string realm) { var p = new PartyRow { Id = party, Kind = "lord", Leader = hero, Faction = realm, Name = "N " + hero }; s.Parties.Add(p); s.PartyById[party] = p; }
            Lord("party_1", "lord_3_1", "rhun"); Lord("party_2", "lord_5_1", "new_kingdom");
            var town = new SettlementRow { Id = "town_V2", Name = "Osgiliath", Kind = "town", X = 416, Y = 388 };
            s.Settlements.Add(town); s.SettlementById[town.Id] = town;
            s.Unled.Add(new UnledRow { Hero = "lord_3_2", Name = "Sevin" });
            rhun.Latest = s;
            told = Answer(rhun, 42, "[{\"for\": \"party_1\", \"at_all_costs\": true}, {\"for\": \"lord_5_1\", \"say\": \"x\"}, {\"for\": \"[p412_388]\", \"say\": \"x\"}, {\"for\": \"lord_3_2\", \"losses_men\": 5}, {\"for\": \"town_V2\", \"say\": \"x\"}]");
            Check.That("a lord by his party, a spot, a lord without a party and a town are known, a lord of mine isn't", told.Length == 5 && told[0].Contains("word 1 (N lord_3_1 [lord_3_1]): KEPT. at all costs") && told[1].Contains("word 2 (lord_5_1): REFUSED. \"for\": lord_5_1 is no lord of yours")
                && told[2].Contains("word 3 (the spot 4 west of Osgiliath [p412_388]): KEPT.") && told[3].Contains("word 4 (Sevin [lord_3_2]): KEPT.") && told[4].Contains("word 5 (Osgiliath [town_V2]): KEPT."), string.Join(" / ", told));
            told = Answer(mine, 43, "{\"for\": \"realm\", \"say\": \"x\"}");
            Check.That("my lieutenant can give none", told.Length == 1 && told[0] == "poke #43, poke-43.json word 1 (realm): REFUSED. only the agent of a realm has a commander to give a word to." && mine.Words.Standing(Now).Count == 0, string.Join(" / ", told));
            Check.That("the page is the realm's own, and only in a game I play in person", BattleWordWay.Page(s, "rhun")?.Contains("(5 of 12)") == true && BattleWordWay.Page(s, "new_kingdom") == null && BattleWordWay.Page(new Snapshot { Hours = Now, HumanPlays = false }, "rhun") == null);

            // a save, something given and something ended after it, and its load
            string file = Path.Combine(root, "orders", "a save.json");
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            CarryOn.Write(file, "a save", Now + 1, "L9", new List<JObject>(), new List<JObject>());
            var kept = JObject.Parse(File.ReadAllText(file))["battle_words"] as JObject;
            Check.That("the save's orders file has them by realm", kept != null && kept.Count == 1 && (kept["rhun"] as JArray)?.Count == 5, kept?.ToString(Newtonsoft.Json.Formatting.None));
            CarryOn.Write(file, "a save", Now + 1, "L9", new List<JObject>(), new List<JObject>(), words: new JObject());
            Check.That("and no field when there is none", JObject.Parse(File.ReadAllText(file))["battle_words"] == null);
            Answer(rhun, 44, "[{\"for\": \"realm\", \"end\": true}, {\"for\": \"town_V2\", \"say\": \"later\"}]");
            Bridge.LoadId = "L10";
            Brain.Reset("word-bench", Now + 1, new List<AgentConfig> { Agent("rhun", "realm"), Agent("new_kingdom", "lieutenant") }, null, null);
            rhun = Agents.Of("rhun");
            BattleWordWay.AtLoad(kept);
            IReadOnlyList<BattleWord> at = BattleWordWay.Standing("rhun", Now + 1);
            Check.That("a battle that opens at once finds the words of the save", at.Count == 5 && at.Single(w => w.For == "town_V2").Say == "x" && at.Any(w => w.For == "realm") && BattleWord.Counts(at, Now + 1, "lord_9", null, 412, 390)?.For == "p412_388", at.Count);
            BattleWordWay.TakeUp();
            Check.That("and so does the realm's book", rhun.Words.Standing(Now + 1).Count == 5 && BattleWordWay.Standing("rhun", Now + 1).Count == 5 && BattleWordWay.KeepForSave(Now + 1)["rhun"].Count() == 5);
            BattleWordWay.AtLoad(null);
            Check.That("what an agent reads when the save has no file of its own", CarryOn.NoFileForAgent("it has no orders file", 0, true) == "The game was loaded from a save, and it has no orders file. So no order, wage cap or watch of yours from before this load is in force, and no word to your commander, whatever you remember giving."
                && CarryOn.NoFileForAgent("x") == "The game was loaded from a save, and x. So no order, wage cap or watch of yours from before this load is in force, whatever you remember giving.");
        }

        // ---------- in a battle ----------

        private static T Bare<T>() { object o = FormatterServices.GetUninitializedObject(typeof(T)); GC.SuppressFinalize(o); return (T)o; }
        private static object Field(Part p, string field) => typeof(BattleAgent).GetField(field, Any).GetValue(p.Agent);

        /// <summary>The battle with its agent as the attacker in the open, where it may retreat, and with what it keeps of the word.</summary>
        private static Part Attacker(string kind = BattleKinds.Field)
        {
            var p = new Part(false);
            var about = new BattleAbout { Kind = kind, Side = "attacker", OpenRetreat = true, TheirMen = 4000, Hours = Now, LeaderId = "lord_3_1", Names = new Dictionary<string, string>() };
            p.B.Hands.About = about;
            MadeBattle.Set(p.Agent, "_about", about);
            typeof(BattleAgent).GetField("<Said>k__BackingField", Any).SetValue(p.Agent, new BattleSaid());
            return p;
        }

        private static void AtAllCosts()
        {
            Part p = Attacker();
            p.B.Hands.AtAllCosts = BattleWord.NoRetreat;
            const string why = "your realm's word is to win here at all costs, so there is no \"retreat\"";
            List<string> told = p.Run(0, 1);
            Check.That("at all costs a retreat is refused with that reason", !p.Runs(0) && told.Count == 2 && told.All(t => t.EndsWith(": not given, " + why)), string.Join(" / ", told));
            told = p.B.Say(p.Go(1, "\"do\": \"advance\", \"then\": {\"do\": \"retreat\"}"));
            Check.That("as a next order it is left out", told.Any(t => t.EndsWith(": the \"retreat\" that was to follow is left out, " + why)) && told.Any(t => t.EndsWith(": given")), string.Join(" / ", told));
            string away = (string)typeof(RetreatChecks).GetMethod("Away", Any).Invoke(null, new object[] { "stop" });
            p.B.Hands.Take(BattleAnswers.Read("{\"write\": [{\"name\": \"away\", \"definition\": " + away + "}]}"), p.B.Now, p.B.Ground);
            told = p.B.Hands.TakeTold();
            Check.That("a written order with that step is kept for other battles", told.Any(t => t.EndsWith("is kept for other battles and can't be used in this one: its step \"run\" gives \"retreat\", and " + why)), string.Join(" / ", told));
            told = p.B.Say(p.Go(2, "\"do\": \"rules\", \"order\": \"away\""));
            Check.That("and can't be started", !p.Runs(2) && told.Any(t => t.EndsWith("not given, its step \"run\" gives \"retreat\", and " + why)), string.Join(" / ", told));
            p.B.Say(p.Go(0, "\"do\": \"stop\""));
            Check.That("three answers asked for one", p.B.Hands.Refused == 3, p.B.Hands.Refused);
            p = Attacker(BattleKinds.Sally);
            p.B.Hands.AtAllCosts = BattleWord.NoRetreat;
            told = p.Run(0);
            Check.That("where the battle allows none its own reason stands", told.Single().EndsWith("not given, " + BattleRetreat.WithAGarrison) && p.B.Hands.Refused == 0, string.Join(" / ", told));
        }

        /// <summary>From the opening to the fight, with the realm's real book: what each wake has, what holds, and the losses.</summary>
        private static void Holds()
        {
            RealmAgent rhun = Agents.Of("rhun");
            Part p = Attacker();
            var about = (BattleAbout)Field(p, "_about");
            about.Attack = new BattleAttackNumbers();
            void Give(string word) => rhun.Words.Take(JToken.Parse(word), Now, "L10", "word-bench", 50, Who);
            rhun.Words.Import(null, "word-bench");
            Give("{\"for\": \"realm\", \"say\": \"Hold.\"}");
            Type seen = typeof(BattleAgent).GetNestedType("BattleWordSeen", Any);
            object w = Activator.CreateInstance(seen, Any, null, new object[] { "rhun", about, 412.0, 390.0 }, null);
            List<string> Of(string method) => (List<string>)seen.GetMethod(method, Any).Invoke(w, null);
            MadeBattle.Set(p.Agent, "_word", w);
            MadeBattle.Set(p.Agent, "_channel", Bare<BattleChannel>());
            var said = (BattleSaid)Field(p, "<Said>k__BackingField");
            List<string> first = Of("First");
            p.Call("LookForWord");
            Check.That("the first wake has it, and the next only when it changed", first[0].StartsWith("For the whole realm") && Of("New") == null, string.Join(" / ", first));
            Give("{\"for\": \"lord_3_1\", \"losses_men\": 3}");
            p.Call("LookForWord");
            List<string> then = Of("New");
            Check.That("one given while the field loads", then?.Count == 4 && then[0].StartsWith("This changed") && then[2].StartsWith("You are to retreat once 3 of your men") && said.Word.LossesMen == 3 && Of("New") == null, then == null ? "null" : string.Join(" / ", then));

            // the fight begins: it holds, whatever is given afterwards
            p.Call("WordHolds");
            Give("{\"for\": \"lord_3_1\", \"at_all_costs\": true}");
            Check.That("the word of that moment holds", said.Word.LossesMen == 3 && said.MayRetreat && said.Count.At == 3 && p.B.Hands.AtAllCosts == null && Of("New") == null);
            // who is lost: the dead and those who run off with no heart left; not who leaves with heart
            Team own = p.B.Field.Own;
            Agent[] men = own.ActiveAgents.Where(a => a.IsHuman).Take(5).ToArray();
            float[] heart = { 50, 0, 50, 0.005f, 0 };
            AgentState[] end = { AgentState.Killed, AgentState.Unconscious, AgentState.Routed, AgentState.Routed, AgentState.Active };
            for (int i = 0; i < 4; i++) { Heart(men[i], heart[i]); p.B.Field.Lost(men[i], end[i]); }
            p.B.Field.Lost(p.B.Mission.PlayerTeam.ActiveAgents.First(a => a.IsHuman), AgentState.Killed);
            Check.That("the fallen, the wounded and who ran with no heart left are lost, who left with heart isn't, nor any of mine", p.B.Field.SideFell == 2 && p.B.Field.SideRanOff == 1, p.B.Field.SideFell + " and " + p.B.Field.SideRanOff);
            p.Call("CountLosses");
            string cause = (string)Field(p, "_lossesReached");
            Check.That("and that is the cause of a wake", cause?.StartsWith("the losses in your realm's word are reached: 3 of your ") == true && cause.EndsWith(" men are lost, and it named 3 men") && said.Count.Reached, cause);
            Check.That("all its men are those on the field and those still to come", p.B.Field.SideAll() == own.ActiveAgents.Count(a => a.IsHuman) + 500, p.B.Field.SideAll());

            // the next battle: at all costs, which leaves the attacker one thing to be asked for
            p = Attacker();
            about = (BattleAbout)Field(p, "_about");
            w = Activator.CreateInstance(seen, Any, null, new object[] { "rhun", about, 0.0, 0.0 }, null);
            MadeBattle.Set(p.Agent, "_word", w);
            MadeBattle.Set(p.Agent, "_channel", Bare<BattleChannel>());
            p.Call("WordHolds");
            said = (BattleSaid)Field(p, "<Said>k__BackingField");
            bool may = (bool)typeof(BattleAgent).GetProperty("MayRetreat", Any).GetValue(p.Agent);
            Check.That("what was given in the fight counts for the next battle", said.Word.AtAllCosts && said.MayRetreat && p.B.Hands.AtAllCosts == BattleWord.NoRetreat && !may && said.Count.At == -1);
            rhun.Words.Import(null, "word-bench");
            p = Attacker();
            w = Activator.CreateInstance(seen, Any, null, new object[] { "rhun", (BattleAbout)Field(p, "_about"), 0.0, 0.0 }, null);
            Same("a realm whose agent has given none", (List<string>)seen.GetMethod("First", Any).Invoke(w, null), "Your realm's agent has given no word for this battle. You go by your own judgement.");
        }

        private static void Heart(Agent a, float morale)
        {
            var c = Bare<CommonAIComponent>();
            MadeBattle.Set(a, "CommonAIComponent", c);
            MadeBattle.Set(c, "_morale", morale);
        }
    }
}
