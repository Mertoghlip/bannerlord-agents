using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using BannerlordAgents;
using BannerlordAgents.Tools;
using Newtonsoft.Json.Linq;
using TaleWorlds.Library;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// The order news my lieutenant gets and I see of it (Dec 30; the entries lieutenant.news*, src/BannerlordAgents/OrderNews.cs), beside the checks written blind in OrderNewsUnit.cs: every
        /// sentence of the order library is sorted, and the runner's own; what is drawn together; the two bundles of my game; and the way through the conversation and the messages, on the
        /// game's own types in a domain of its own.
        /// </summary>
        private static void LieutenantNewsChecks(string channel)
        {
            NewsSentences();
            NewsTogether();
            NewsBundles();
            NewsMany();
            NewsForgotten(channel);
            AppDomain own = AppDomain.CreateDomain("my lieutenant's order news", null, AppDomain.CurrentDomain.SetupInformation);
            try
            {
                var bench = (LieutenantNewsBench)own.CreateInstanceAndUnwrap(typeof(LieutenantNewsBench).Assembly.FullName, typeof(LieutenantNewsBench).FullName);
                foreach (string line in bench.Run(Path.Combine(channel, "lieutenant-news-test"))) Check(line[0] == '+', line.Substring(1));
            }
            finally { AppDomain.Unload(own); }
        }

        private static OrderNews.Line Said(string text, string party = null, string place = null, double hours = 100, string kind = "tool") => new OrderNews.Line { Hours = hours, Kind = kind, Text = text, Party = party, Place = place };

        private static List<OrderNews.Line> Bundle(string name)
            => JArray.Parse(File.ReadAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Fixtures", name + ".json"))).Select(x => Said((string)x["text"], (string)x["party"], (string)x["place"], (double)x["hours"], (string)x["kind"])).ToList();

        // ---------- every sentence ----------

        private static void NewsSentences()
        {
            // every "poke" of the library, with names and numbers in place of what it asks for; how the state it leads to ends says whether the order failed
            var unsorted = new List<string>();
            var wrong = new List<string>();
            var unnamed = new List<string>();
            int all = 0;
            // grave though the order goes on, or not grave though nothing of the order says so: sorted by hand
            var goesOn = new Regex(@"^(A relief |Decide on the storm|\S+ (holds off besieging|storms|lifts the siege|lifted the siege|holds the storm|is (still|now|strong)|does not set out for|pulls back from the siege|leaves the siege of \S+ for want of food))|is besieged by|, besieged by|is now under siege|^The limit at which | What should they do\?");
            // the order ends there, and he is safely home: what brought him there was told already
            var home = new Regex(@"^\S+ is inside \S+, home from the siege of ");
            System.Reflection.Assembly mod = typeof(OrderNews).Assembly;
            foreach (string file in mod.GetManifestResourceNames().Where(n => n.Contains(".Library.") && n.EndsWith(".json")))
            {
                JObject def;
                using (var sr = new StreamReader(mod.GetManifestResourceStream(file))) def = JObject.Parse(sr.ReadToEnd());
                var states = def["states"] as JObject ?? new JObject();
                foreach (JObject rule in states.Properties().SelectMany(s => (s.Value["when"] as JArray ?? new JArray()).OfType<JObject>()))
                {
                    if (!((string)rule["poke"] is string poke)) continue;
                    all++;
                    string end = rule["go"]?.Type == JTokenType.String ? (string)states[(string)rule["go"]]?["end"] : null;
                    string text = Regex.Replace(poke, @"\{([^{}]*)\}", m => m.Groups[1].Value == "me" ? "Imák" : m.Groups[1].Value == "at" ? "Nanduhirion" : Regex.IsMatch(m.Groups[1].Value, "^(target|besieger|marched|haven|idle_at|refuge|storm_realm|strongest)") ? "Kargoth" : "7");
                    if (!OrderNews.Knows(text)) unsorted.Add(text);
                    // whom it is of, and the place or the enemy it is about, are read out of it
                    OrderNews.Reading read = OrderNews.ReadingOf(Said(text, "p1", "the place of his order"));
                    if ((poke.Contains("{me}") && read.Lord != "Imák") || (Regex.IsMatch(poke, @"\{(at|target|haven|idle_at|refuge)\}") && !read.Key.Contains("Nanduhirion") && !read.Key.Contains("Kargoth"))) unnamed.Add(read.Lord + " / " + read.Key + " / " + text);
                    bool grave = OrderNews.Grave(Said(text));
                    if (grave != ((end == "fail" || end == "stop" || goesOn.IsMatch(text)) && !home.IsMatch(text))) wrong.Add((grave ? "GRAVE " : "not grave ") + "(end " + (end ?? "none") + ") " + text);
                }
            }
            Check(all > 150 && unsorted.Count == 0, "lieutenant.news-grave: each of the " + all + " sentences in the order library is sorted by itself, none by its words alone: " + string.Join(" / ", unsorted.Take(5)));
            Check(unnamed.Count == 0, "lieutenant.news-together: each names its lord and its place or enemy: " + string.Join(" / ", unnamed.Take(6)));
            Check(wrong.Count == 0, "lieutenant.news-grave: of the library's sentences those are grave with which an order fails or is broken off, and those of a relief, a storm held or to be decided and a place besieged: " + string.Join(" / ", wrong.Take(8)));

            // the runner's own sentences, and how an order ends (Runner.cs, Orders.cs, Supply.cs, RecruitTour.cs)
            var by = new (bool Grave, string Text)[]
            {
                (true, "Galadriel, Lady of Lothlórien rides with all haste to relieve Dáin II Ironfoot, fighting Toqto Zorian 23 west of Jarnfell (there in about 11 hours; the fight should last about 12 hours more): your side there, with the 1 of your lords riding to it, 3,124, against 750. The order resumes once the fight is over."),
                (true, "Elbereth turns back from helping Nali against Kargoth: the enemies in it and those who could join it are now 4803% of your side there (32,035 against 667), and his order turns him back above 100% (help_back_at). His order goes on."),
                (true, "The siege of Nanduhirion is given up: half of its camp or more is needed to help Nali, fighting Kargoth at Erebor, so all of it rides there: Imák, Táli, strength 900 (there in about 3 hours; the fight should last about 9 hours more): your side there. After the fight each of them goes on guard."),
                (true, "The siege of Nanduhirion is given up for the fight against Kargoth, which Imák cannot reach in time. Imák goes on guard at Erebor [town_E1] (a defend order with its usual numbers) until you give him another order."),
                (true, "The fight for which the siege of Nanduhirion was given up is over for Imák. Imák goes on guard at Erebor [town_E1] (a defend order with its usual numbers) until you give him another order."),
                (true, "Imák comes out of Erebor at the camp of Kargoth that besieges it: the enemies who could be in that fight by its middle or its end are 60% of your side's 4,000 there. The order resumes once the siege is over."),
                (true, "Imák holds back from Kargoth's camp: it is storming Erebor now, and a lord who rides in joins the defenders under the walls, which turns the storm into a battle outside the walls that Erebor leads."),
                (true, "Imák's besiege order could not be carried on from the save: its place is not known. Imák goes on guard at Erebor [town_E1] (a defend order with its usual numbers) until you give him another order."),
                (true, "Imák's next order was refused: No place matches 'castle_nowhere'. Imák goes on guard at Erebor [town_E1], until you give him another order."),
                (true, "Imák's own_sweep order could not be carried out. Imák goes on guard at Erebor [town_E1] (a defend order with its usual numbers) until you give him another order."),
                (true, "Imák's join order is over: the army's leader is gone, so the lord could not join. Its next order does not start. Imák goes on guard at Erebor [town_E1] (a defend order with its usual numbers) until you give him another order."),
                (true, "Imák's supply order is over: Erebor is under siege: he cannot bring food in past the besiegers. Imák goes on guard at Dale [town_S1] (a defend order with its usual numbers) until you give him another order."),
                (true, "Imák is inside Erebor, out of the relief's way. Imák goes on guard at Erebor [town_E1] (a defend order with its usual numbers) until you give him another order."),
                (true, "Imák is inside Erebor, out of the relief's way. Its next order does not start. Imák goes on guard at Erebor [town_E1] (a defend order with its usual numbers) until you give him another order."),
                (true, "Imák has rested at Erebor: 300 men, ranks at 90%. Imák stays inside Erebor while it is besieged, and goes on guard once the siege is over."),
                (true, "The order \"Imák besiege Nanduhirion, with Táli (muster_hours 36), then rest\" ended: the lord was taken prisoner."),
                (true, "The order \"Imák defend Erebor\" ended: the lord's party is gone."),
                (true, "The order \"Imák defend Erebor\" ended: the lord died."),
                (true, "The order \"Imák defend Erebor\" ended: his army was destroyed."),
                (true, "The order \"Imák garrison Erebor\" ended: Erebor fell to Mordor."),
                (true, "The order \"Imák marches to join Táli's army\" ended: it cannot join: Táli leads no army."),
                (true, "The order \"Imák defend Erebor\" ended: the lord is no longer in Rohan."),
                (false, "The order \"Imák besiege Nanduhirion\" ended: Nanduhirion was taken."),
                (false, "The order \"Imák recruits from Erebor onward, place by place, to 80% of the ranks and then the clan's own troop lines\" ended: the ranks are full (120 men), all of the clan's own troop lines."),
                (false, "The order \"Imák supply Erebor (days 10)\" ended: handed over 40 food at Erebor; it now has 300 of 400, about 12 days under siege; its next order starts."),
                (true, "The order \"Imák defend Erebor\" ended: the lord joined another lord's army."),
                (false, "The order \"Imák recruits\" ended: volunteers are within reach, but he has too little gold: 3,075 and the cheapest of them costs 90; the game keeps a lord above 3,050."),
                (false, "The order \"Imák recruits\" ended: volunteers are within reach, but his wages are at their cap: 900 a day of the 900 his clan lets him pay (the game sets it)."),
                (true, "Imák's supply order is over: he reached Erebor with no food to spare; it has 30 of 400, about a day under siege."),
                (true, "The order \"Imák watches the ford\" ended: something nobody has listed."),
                (false, "The order \"Imák recruits from Erebor onward, place by place, to 80% of the ranks\" ended: Erebor can no longer give recruits."),
                (false, "Imák's recruit order is over: something nobody has listed."),
                (false, "The order \"Galadriel, Lady of Lothlórien recruits\" ended: something nobody has listed."),
                (true, "The order \"Imák watches the ford, then recruits from Erebor onward\" ended: something nobody has listed."),
                (true, "The order \"Imák recruits from Erebor onward, place by place, to 80% of the ranks\" ended: the lord was taken prisoner."),
                (true, "Imák's recruit order is over: the lord's party is gone."),
                (true, "The order \"Imák recruits from Erebor onward, place by place, to 80% of the ranks, then defend Dale\" ended: the ranks are full (120 men), so its next order does not start."),
                (true, "The order \"Imák recruits from Erebor onward, place by place, to 80% of the ranks, then besiege Dale\" ended: its next order was refused: Dale is not an enemy castle or town."),
                (false, "The order \"Imák recruits\" ended: nothing left to recruit within reach, ranks at 71%; its next order starts."),
                (false, "The order \"Imák supply Erebor\" ended: Erebor needs no food: it has 390 of 400, about 12 days under siege; its next order starts."),
                (false, "The order \"Imák defend Erebor\" ended: called to your army."),
                (false, "The order \"Imák goto Orc Keep\" ended: arrived."),
                (false, "The order \"Imák station_recruit Erebor\" ended: volunteers are within reach, but he has too little gold: 3,075 and the cheapest of them costs 90."),
                (true, "Elrond, Elladan and Thorin wait to break the siege of Sirannon. Our side: 3,100, with the 940 inside who would come out beside them. Theirs: 9,800 (the camp 9,800), 316% of ours. The order strikes once our side is 1 times theirs: 6,700 is missing. The relief has waited 24 hours. What should they do? Give them another order, order more lords there, or adjust strike_at or wait_hours; until then they wait on."),
                (true, "The storm of Nanduhirion has not begun, 12 hours after his order's own rule for it was met: the storm guard holds it."),
                (true, "One of the lords whom Imák's besiege order waits for at Nanduhirion can't come any more: Táli was taken prisoner. Of the 6 it names 5 are there or can still come. The others wait on."),
                (false, "Imák has not set out on his defend order (Dale), 26 hours after it was given: he is shut in at Erebor. He is 9 from there. His order goes on."),
                (false, "Nobody whom Imák waits for at Nanduhirion is there or on his way, 26 hours after his order: Táli is shut in at Erebor. Imák waits on for 10 hours more. His order goes on."),
                (false, "The storm of Nanduhirion has begun: it is being fought now."),
                (false, "The order \"Imák raids Fiskvik\" ended: Fiskvik has been looted."),
                (true, "Your siege camp at Nanduhirion is attacked: Bolga and 12 more struck. Theirs 13 lords, strength 19,949, yours 35 lords, strength 16,815. Nobody leaves this battle until it is over."),
                (false, "The order \"Imák defend Erebor\" ended: replaced by a Party AI Controls order of the lieutenant's."),
                (false, "Imák's recruit order is over: nothing left to recruit within reach, ranks at 71%. Imák goes on guard at Erebor [town_E1] (a defend order with its usual numbers) until you give him another order."),
                (false, "Imák does not go on guard after all: he marches in Táli's army."),
                (false, "Imák's next order does not start: the ruler's own order in Party AI Controls leads him (defend Erebor)."),
                (false, "Imák no longer marches in Táli's army. Imák goes on guard at Erebor [town_E1], until you give him another order."),
                (false, "4 lords no longer march in Táli's army. Imák goes on guard at Erebor [town_E1], until you give them other orders."),
                (false, "Imák has no order of the ruler's own left in Party AI Controls. Imák goes on guard at Erebor [town_E1], until you give him another order."),
                (false, "Imák's next order, disband, is carried out. Imák goes on guard at Erebor [town_E1] (a defend order with its usual numbers) until you give him another order."),
                (false, "Imák could not go on guard after all (Erebor belongs to an enemy; use besiege or raid), so he holds where he is for now, and tries again every 6 hours."),
                (false, "Imák cannot go on guard and holds where he is: no holding of yours is fit for him to guard now."),
                (false, "Imák has not moved for 8 hours, 12.3 from Erebor; he may be stuck. His order is kept."),
                (false, "Imák is held in a raid of Bree that the game began: your order moves him only once the raid is over."),
                (false, "Imák is sheltering in Erebor from Bolga and 11 more with it (strength 13,000 together against Imák's 1,800): his order keeps him inside. The order resumes once the danger has passed."),
                (false, "Imák is falling back, away from Bolga (strength 1,094 against 600): there is no castle or town of yours or an ally's he can reach before the enemy, so he keeps out of reach in the open. The order resumes once the danger has passed."),
                (false, "Imák changes his shelter from Erebor, which would not hold against Bolga marching on it, to Dale. The order resumes once the danger has passed."),
                (false, "Imák has food for 0 days and lost 12 men in 23 hours; no market with food for sale is within his reach by road."),
                (false, "Imák's food runs low in the siege camp at Nanduhirion: it lasts 2 more days. He does not leave the camp to buy more (the nearest market with food is Dale, 9 hours by road).")
            };
            var amiss = by.Where(x => OrderNews.Grave(Said(x.Text, null, null, 100, x.Text.StartsWith("The order") ? "order_ended" : "tool")) != x.Grave).Select(x => (x.Grave ? "should be grave: " : "should not be grave: ") + x.Text).ToList();
            var strange = by.Where(x => !OrderNews.Knows(x.Text)).Select(x => x.Text).ToList();
            Check(amiss.Count == 0 && strange.Count == 0, "lieutenant.news-grave: what the runner says of an order, and how one ends, is sorted: an order that was done isn't grave, one that failed, ended undone or whose lord was beaten is: " + string.Join(" / ", amiss.Concat(strange).Take(6)));

            // a sentence nobody has sorted: an order my lieutenant wrote itself. Null: whom of those named is ours isn't known, as in a sentence without the game's picture
            var own = new (bool Grave, string Text, string[] Ours)[]
            {
                (true, "Þórir's caravan guard was attacked by Bolga.", null), (true, "Dale is besieged and Imák is far off.", null), (true, "Imák was taken prisoner.", null), (true, "His army was destroyed at the ford.", new string[0]),
                (true, "Bolga attacks our camp at Nanduhirion.", null), (true, "Our siege camp at Nanduhirion is attacked by Bolga.", new string[0]), (true, "There is a battle at our camp.", null), (false, "Nobody attacks our camp.", null),
                (true, "Bolga besieges Erebor.", null), (true, "Bolga besieges Erebor with 900 men.", new[] { "Erebor" }), (false, "Imák besieges Nanduhirion.", new[] { "Imák" }), (false, "Bolga besieges Isengard.", new string[0]),
                (true, "12 enemy lords march to relieve Nanduhirion.", null), (true, "Enemy lords march to relieve Nanduhirion.", null), (true, "Bolga rides to relieve Nanduhirion.", new string[0]), (false, "Imák rides to relieve Erebor.", new[] { "Imák", "Erebor" }), (false, "Imák rides to relieve Erebor.", null),
                (true, "A relief of 9 lords could reach the camp.", null), (false, "No relief could reach the camp in time.", null), (false, "No enemy lord marches to relieve it.", null), (true, "No castle is near, and a relief is coming.", null),
                (false, "Bolga was beaten.", new string[0]), (false, "The enemy lord Bolga was beaten at Dale.", null), (true, "Imák was beaten by Bolga.", new[] { "Imák" }), (false, "Imák says that Bolga was beaten.", new[] { "Imák" }),
                (true, "Imák could not hold the ford and was beaten.", new[] { "Imák" }), (false, "Nanduhirion is besieged by Imák.", new[] { "Imák" }), (true, "Erebor is besieged by Bolga.", new[] { "Erebor" }), (false, "Imák waits at the ford, with no siege there and no battle.", null)
            };
            List<string> misread = own.Where(x => OrderNews.Grave(new OrderNews.Line { Hours = 1, Kind = "tool", Text = x.Text, Party = "p1", Ours = x.Ours?.ToList() }) != x.Grave).Select(x => (x.Grave ? "should be grave: " : "should not be grave: ") + x.Text).ToList();
            Check(misread.Count == 0 && own.All(x => !OrderNews.Knows(x.Text)), "lieutenant.news-grave: a sentence of an order it wrote itself goes by its words: what is denied isn't news of it, nor what befalls an enemy: " + string.Join(" / ", misread));

            // a message that says itself what it is goes by that, whatever its words (contract safer-orders; camp_attacked is still to come)
            var kinds = new (string News, bool Grave)[]
            {
                ("camp_attacked", true), ("pulled_back", true), ("gather_broken_off", true), ("storm_not_begun", true), ("relief_asks", true), ("lord_lost", true), ("hungry_home", true), ("not_begun", false), ("storm_begun", false), ("went_home", false)
            };
            OrderNews.Line Of(string news, double hours) => new OrderNews.Line { Hours = hours, Kind = "tool", Text = "Imák tells of the matter " + news + ".", Party = "p1", Place = "town_E1", News = news };
            List<string> amissKinds = kinds.Where(k => OrderNews.Grave(Of(k.News, 1)) != k.Grave).Select(k => k.News).ToList();
            string order = string.Join(" ", OrderNews.Together(kinds.Reverse().Select((k, i) => Of(k.News, 10 + i % 2))).Select(g => kinds.First(k => g.Text.Contains(k.News + ".")).News));
            Check(amissKinds.Count == 0 && !OrderNews.Grave(new OrderNews.Line { Kind = "tool", Text = "Imák's storm of Nanduhirion has begun; its next order does not start.", News = "storm_begun" }) && OrderNews.Grave(new OrderNews.Line { Kind = "tool", Text = "Imák was taken prisoner.", News = "a kind nobody knows" }),
                  "contract safer-orders: what a message says of its own kind sorts it; an unknown kind goes by its words: " + string.Join(" ", amissKinds));
            Check(Regex.IsMatch(order, "^(?:(?:camp_attacked|pulled_back|gather_broken_off) ){3}(?:(?:storm_not_begun|relief_asks) ){2}(?:(?:lord_lost|hungry_home) ){2}(?:(?:not_begun|storm_begun|went_home) ?){3}$"), "lieutenant.news-grave: and has its place among the grave: " + order);
        }

        // ---------- drawn together ----------

        private static void NewsTogether()
        {
            string Rests(string who, int days, string where) => who + " has stayed inside " + where + " for at least " + days + " days with no siege there and no battle: 373 men, ranks at 57%, wounded 0%. Inside, he takes recruits only at " + where + ", shared with every lord there.";
            string[] who9 = { "Galadriel, Lady of Lothlórien", "Ûrdaug", "Þórir", "Dáin II Ironfoot", "Ælfwynn Æthellafing", "Farzâneh", "Imák", "Táli", "Guðrún" };
            List<OrderNews.Group> one = OrderNews.Together(who9.Select((w, i) => Said(Rests(w, 4 + i, "Felegoth"), "p" + i, "town_M1", 100 + i)));
            Check(one.Count == 1 && one[0].Count == 9 && one[0].Lords.Count == 9 && who9.All(w => one[0].Lords.Contains(w)) && !one[0].Grave && one[0].Hours == 108,
                  "lieutenant.news-together: nine lords who rest in one place are one line, whatever letters and commas their names have: " + string.Join(" | ", one.Select(g => g.Text)));
            Check(one[0].Text.Contains("12 days") && one[0].Text.Contains(Text.When(108)) && !one[0].Text.Contains("4 days") && who9.Skip(3).All(w => one[0].Text.Contains(w)) && who9.Take(3).All(w => !one[0].Text.Contains(w)) && one[0].Text.Contains("and 3 others"),
                  "lieutenant.news-together: it has the newest numbers and hour, and names six of them, the other three as a count: " + one[0].Text);
            List<OrderNews.Group> two = OrderNews.Together(new[] { Said(Rests("Imák", 4, "Felegoth"), "a", "town_M1"), Said(Rests("Táli", 4, "Erebor"), "b", "town_M1") });
            Check(two.Count == 2, "lieutenant.news-together: the same of two places is two lines");
            string Rides(string rider, string friend, string foe, int off) => rider + " rides with all haste to relieve " + friend + ", fighting " + foe + " " + off + " south-east of Erebor (there in about an hour; the fight should last about 18 hours more): your side there, 2,376, against 1,818. The order resumes once the fight is over.";
            List<OrderNews.Group> rides = OrderNews.Together(new[]
            {
                Said(Rides("Imák", "Nali", "Kargoth", 15), "a", "town_E1"), Said(Rides("Táli", "Nali", "Kargoth", 14), "b", "castle_S1", 103), Said(Rides("Imák", "Nali", "Kargoth", 14), "a", "town_E1", 103), Said(Rides("Hauk", "Svana", "Toqto Zorian", 3), "c", "town_E1", 101)
            });
            Check(rides.Count == 2 && rides[0].Count == 3 && rides[0].Lords.SequenceEqual(new[] { "Imák", "Táli" }) && rides.All(g => g.Grave) && rides[0].Text.Contains("3 times"),
                  "lieutenant.news-together: riders to one fight are one line, wherever their own orders are; another fight is another: " + string.Join(" | ", rides.Select(g => g.Text)));
            List<OrderNews.Group> oneFight = OrderNews.Together(new[] { Said(Rides("Imák", "Nali", "Kargoth", 15), "a", "town_E1"), Said(Rides("Táli", "Hauk", "Kargoth", 15), "b", "castle_S1") });
            Check(oneFight.Count == 1 && oneFight[0].Count == 2, "lieutenant.news-together: whomever of ours they ride to, one enemy at one place is one fight");
            string Back(string friend) => "Imák turns back from helping " + friend + " against Gundabad Orc Raiders: the enemies in it and those who could join it are now 480% of your side there (900 against 100), and his order turns him back above 100% (help_back_at). His order goes on.";
            Check(OrderNews.Together(new[] { Said(Rides("Imák", "Nali", "Gundabad Orc Raiders", 9), "a", "x"), Said(Rides("Imák", "Nali", "Gundabad Orc Raiders", 9).Replace("of Erebor", "of Pelan Erui"), "a", "x") }).Count == 2
                  && OrderNews.Together(new[] { Said(Rides("Imák", "Nali", "Kargoth", 9).Replace("9 south-east of", "at"), "a", "x"), Said(Rides("Táli", "Nali", "Kargoth", 9).Replace("9 south-east of", "at"), "b", "x") }).Count == 1 && OrderNews.Together(new[] { Said(Back("Nali"), "a", "x"), Said(Back("Svana"), "a", "x") }).Count == 2,
                  "lieutenant.news-together: two bands of one name in two places are two fights");
            // the same place, enemy and kind of order: what differs in one of them stays apart
            string Guard(string says, string at) => says + " Imák goes on guard at " + at + " [town_x] (a defend order with its usual numbers) until you give him another order.";
            string Failed(string tool) => "Imák's " + tool + " order could not be carried out.";
            var apart = new (string What, string One, string Other)[]
            {
                ("two kinds of order", Guard(Failed("supply"), "Erebor"), Guard(Failed("own_sweep"), "Erebor")), ("two kinds of order over", "Imák's rest order is over.", "Imák's supply order is over."),
                ("two places to go on guard at", Guard(Failed("supply"), "Erebor"), Guard(Failed("supply"), "Dale")), ("a guard and one who holds", Guard("The siege of Nanduhirion was broken.", "Dale"), "The siege of Nanduhirion was broken. Imák holds where he is: no holding of yours is fit for him to guard now."),
                ("a next order that doesn't start", Guard("The siege of Nanduhirion was broken. Its next order does not start.", "Dale"), Guard("The siege of Nanduhirion was broken.", "Dale")),
                ("the same after an order that was done", Guard("Imák has rested at Dale: 300 men, ranks at 90%. Its next order does not start.", "Dale"), Guard("Imák has rested at Dale: 300 men, ranks at 90%.", "Dale")),
                ("two enemies at one place", "Erebor is besieged by Bolga (strength 900); Imák is inside with strength 200.", "Erebor is besieged by Azog (strength 900); Imák is inside with strength 200."),
                ("the two questions on a storm", "Decide on the storm of Nanduhirion: a storm begun now would last about 9 hours if nobody came, long enough for every lord of Mordor to reach it.", "Decide on the storm of Nanduhirion: a storm begun now would last about 9 hours if nobody came, long enough for every lord of other realms, at war with you, to reach it."),
                ("an army that waits for my word", "Imák's army has formed at Dale with every lord who was coming: 5 lords, 900 men, strength 1,000. It has no next order, so it stands ready there until you give Imák one.", "Imák's army has formed at Dale with every lord who was coming: 5 lords, 900 men, strength 1,000. It now carries out its next order: besiege."),
                ("two holdings with a number in their names", "Imák reached Fort5.", "Imák reached Fort6.")
            };
            List<string> joined = apart.Where(x => OrderNews.Together(new[] { Said(x.One, "a", "x"), Said(x.Other, "a", "x", 101) }).Count != 2 || OrderNews.Together(new[] { Said(x.One, "a", "x"), Said(x.One.Replace("Imák", "Táli"), "b", "x", 101) }).Count != 1).Select(x => x.What).ToList();
            Check(joined.Count == 0, "lieutenant.news-together: one line only for the same place, the same enemy and the same kind of order, whichever lord it names: " + string.Join(" / ", joined));
            Check(OrderNews.Together(new[] { Said(Guard("The siege of Nanduhirion was broken. Its next order does not start.", "Dale"), "a", "x"), Said(Guard("The siege of Nanduhirion was broken.", "Dale"), "b", "x", 101) }).Any(g => g.Text.Contains("next order does not start")), "a next order that doesn't start is never swallowed");
            string Coming(int lords, string first) => "A relief is coming to Nanduhirion: " + lords + " enemy lords and armies within 15 of it or heading for it, strength 900 together, against your side's 800 at the siege. Nearest first: " + first + ", strength 263, 9.5 (9.6 by road) away, on the move.";
            List<OrderNews.Group> twice = OrderNews.Together(new[] { Said(Coming(42, "Bolga"), "a", "x"), Said(Coming(44, "Azog"), "b", "x", 104) });
            Check(twice.Count == 1 && twice[0].Text.Contains("44 enemy lords") && twice[0].Text.Contains("Azog") && !twice[0].Text.Contains("Bolga"), "lieutenant.news-together: a relief warned of twice is one line with the newest names");
            // the order of the grave: relief, storm, place, lord, order; of one kind the newest first; then the rest, the newest first
            string[] sorts = { "Imák gave up the chase of Bolga: no closer in 8 hours (9 away).", "Imák rides with all haste to relieve Nali, fighting Kargoth 9 east of Dale (there in about 3 hours).", "Dale has fallen, so Imák's guard of it is over.", "Imák holds the storm of Nanduhirion (the storm guard): enemy strength 9.",
                               "The siege of Nanduhirion was broken.", "Imák reached Dale.", "Imák has rested at Dale: 9 men, ranks at 9%.", "The siege of Isengard was broken." };
            List<string> sorted = OrderNews.Together(sorts.Select((x, i) => Said(x, "a", "x", 200 - i))).Select(g => g.Newest).ToList();
            Check(sorted.SequenceEqual(new[] { 4, 7, 3, 2, 1, 0, 5, 6 }.Select(i => sorts[i])), "lieutenant.news-grave: the gravest first, in the order of the entry, then the newest: " + string.Join(" / ", sorted));
            // an army taken with its lords
            // news of a lord while he led no party comes without one
            string[] eight = { "Higisil", "Hodemor", "Radbug", "Girda", "Lek", "Nali", "Orvar", "Tyaska" };
            OrderNews.Group refused = OrderNews.Together(Enumerable.Range(0, 19).Select(i => { OrderNews.Line l = Said(eight[i % 8] + "'s next order was refused: Tugabag is no longer an enemy's.", "p" + i % 8, "town_x"); if (i < 2) l.Party = null; return l; })).Single();
            Check(refused.Count == 19 && refused.Lords.Count == 8 && refused.Tail.Contains("19 times, for 8 lords") && refused.Tail.Contains("and 2 others"), "lieutenant.news-together: a lord whose news once came without a party is one lord (" + refused.Tail + ")");
            List<OrderNews.Group> taken = OrderNews.Together(Enumerable.Range(0, 17).Select(i => Said("The order \"" + (i % 2 == 0 ? "Lord " : "Hûn, of the ") + (char)('A' + i) + "un besiege Nanduhirion (muster_hours " + i + ")\" ended: the lord was taken prisoner.", "p" + i, null, 200, "order_ended")));
            Check(taken.Count == 1 && taken[0].Count == 17 && taken[0].Grave && taken[0].Lords.Contains("Lord Aun") && taken[0].Lords.Contains("Hûn, of the Bun"), "lieutenant.news-together: seventeen lords of one siege, taken, are one grave line: " + string.Join(" | ", taken.Take(3).Select(g => g.Text)));
            // sentences of its own orders
            List<OrderNews.Group> own = OrderNews.Together(new[] { Said("Guðrún, of the Mark counts 12 riders at the ford.", "a", "x"), Said("Imák counts 9 riders at the ford.", "b", "x"), Said("Imák counts 9 riders at the bridge.", "b", "x") });
            Check(own.Count == 2 && own.Any(g => g.Count == 2 && g.Lords.Contains("Guðrún, of the Mark")), "lieutenant.news-together: a sentence of an order it wrote itself is drawn together when only the lord and the numbers differ: " + string.Join(" | ", own.Select(g => g.Text)));
            // two sightings of a watch: the same enemy is one, another is not
            string Sees(string enemy, int men, string doing) => "Imák, keeping watch at Bree, sees an enemy army: " + enemy + ", " + men + " men, strength " + men * 2 + ", 5 from there; " + doing + "; 3 north of Bree.";
            Check(OrderNews.Together(new[] { Said(Sees("Bolga", 900, "marching to Dale"), "a", "b"), Said(Sees("Bolga", 880, "raiding"), "a", "b", 105) }).Count == 1 && OrderNews.Together(new[] { Said(Sees("Bolga", 900, "x"), "a", "b"), Said(Sees("Azog", 900, "x"), "a", "b") }).Count == 2,
                  "lieutenant.news-together: a watch that sees the same enemy again is one line, another enemy is another");
            Check(OrderNews.Together(new OrderNews.Line[0]).Count == 0 && OrderNews.ForLieutenant(new OrderNews.Line[0]).Count == 0 && OrderNews.ForMe(new[] { Said("Imák reached Dale.", "a", "b"), Said(null) }).Count == 0, "nothing in, nothing out; nothing grave, nothing for me");
        }

        // ---------- the two bundles of my game ----------

        private static void NewsBundles()
        {
            List<OrderNews.Line> spring = Bundle("order-news-spring14"), summer = Bundle("order-news-summer6");
            List<OrderNews.Group> a = OrderNews.Together(spring), b = OrderNews.Together(summer);
            Check(a.Sum(g => g.Count) == spring.Count && b.Sum(g => g.Count) == summer.Count, "lieutenant.news-none-lost: every piece of both bundles is in a line (" + a.Sum(g => g.Count) + " of " + spring.Count + ", " + b.Sum(g => g.Count) + " of " + summer.Count + ")");
            Check(spring.Concat(summer).All(l => OrderNews.Knows(l.Text)), "every sentence of both bundles is among those sorted");
            Check(a.Any(g => g.Grave && g.Text.Contains("holds the storm of Nanduhirion")) && a.Any(g => g.Grave && g.Text.Contains("Decide on the storm of Nanduhirion")) && a.Count(g => g.Text.Contains("Besieging now.")) == 1 && !a.First(g => g.Text.Contains("Besieging now.")).Grave
                  && a.Where(g => g.Text.Contains("has stayed inside") || g.Text.Contains("has food for")).All(g => !g.Grave), "Spring 14: the storm held back and waiting for a decision is grave; the gathering is one line of small matter");
            OrderNews.Group relief = b.FirstOrDefault(g => g.Text.Contains("A relief is coming to Nanduhirion"));
            Check(relief != null && relief.Grave && relief.Count == summer.Count(l => l.Text.StartsWith("A relief is coming")) && relief.Lords.Count == relief.Count && relief.Text.Contains("42 enemy lords") && relief.Text.Contains("and " + (relief.Count - 6) + " others"),
                  "Summer 6: the relief for the camp is one grave line that holds for " + relief?.Count + " lords");
            for (int i = 0; i < 2; i++)
            {
                List<OrderNews.Line> bundle = i == 0 ? spring : summer;
                List<string> his = OrderNews.ForLieutenant(bundle), mine = OrderNews.ForMe(bundle);
                int grave = OrderNews.Together(bundle).Count(g => g.Grave);
                Check(his.Take(grave).All(l => l.StartsWith("GRAVE, ")) && his.Skip(grave).All(l => !l.StartsWith("GRAVE")) && his.Count == (i == 0 ? a : b).Count, "the " + (i == 0 ? "first" : "second") + " bundle for my lieutenant: the grave ones first, all lines shown");
                Check(his[0].Contains(i == 0 ? "holds the storm of Nanduhirion" : "A relief is coming to Nanduhirion") && mine[0].Contains(i == 0 ? "holds the storm of Nanduhirion" : "A relief is coming to Nanduhirion"), "the " + (i == 0 ? "first" : "second") + " bundle: my camp stands first, for my lieutenant and for me");
                Check(mine.Count == 3 && mine.All(l => l.Length < 700) && mine[2].StartsWith("And " + (grave - 2) + " more since " + (i == 0 ? "Spring 1" : "Summer 6, 00:00: ")), "the " + (i == 0 ? "first" : "second") + " bundle for me: three lines, the last says how many more and since when: " + mine[2]);
                if (Environment.GetEnvironmentVariable("NEWS_SHOW") == null) continue;
                Console.WriteLine("---- " + (i == 0 ? "Spring 14" : "Summer 6") + ", for my lieutenant");
                foreach (string l in his) Console.WriteLine(l);
                Console.WriteLine("---- for me");
                foreach (string l in mine) Console.WriteLine(l);
            }
        }

        // ---------- more than a message shows ----------

        private static void NewsMany()
        {
            var many = new List<OrderNews.Line>();
            for (int i = 0; i < 47; i++) for (int k = 0; k < 2; k++) many.Add(Said("Lord" + k + " reached Place" + (char)('A' + i % 26) + i + ".", "p" + k, "x", 100 + i));
            for (int i = 0; i < 40; i++) many.Add(Said("Fort" + i + " has fallen, so Imák's guard of it is over.", "g" + i, "x", 50 + i));
            List<string> told = OrderNews.ForLieutenant(many);
            Check(told.Count == 40 + OrderNews.MostLines + 1 && told.Take(40).All(l => l.Contains("has fallen")) && told[40].Contains(Text.When(146)) && told[39 + OrderNews.MostLines].Contains(Text.When(117)),
                  "lieutenant.news-beyond: every grave line, however many, then the newest " + OrderNews.MostLines + " of the rest (" + told.Count + " lines)");
            string last = told[told.Count - 1];
            Check(last.StartsWith("17 more lines (34 pieces of news)") && last.Contains("34 on orders done") && last.Contains("conversation.txt"), "lieutenant.news-beyond: the last line says how many more, of which kind, and where they stand: " + last);
            List<string> mine = OrderNews.ForMe(many);
            Check(mine.Count == OrderNews.MyLines && mine[OrderNews.MyLines - 1].StartsWith("And 38 more since " + Calendar.WhenShort(50) + ": "), "lieutenant.news-for-me: at most three lines, the last of which says how many more: " + string.Join(" | ", mine));
            // what followed lords' orders say
            List<string> followed = OrderNews.Watched(many.Select(l => new KeyValuePair<string, OrderNews.Line>(l.Party == "p1" ? "ford" : "camp", l)));
            Check(followed.Count == 40 + OrderNews.MostLines + 1 && followed.Take(40).All(l => l.StartsWith("Your watch \"camp\": GRAVE, ")) && followed.Skip(40).Take(OrderNews.MostLines).Count(l => l.StartsWith("Your watch \"ford\": ")) == OrderNews.MostLines / 2
                  && followed[followed.Count - 1].Contains("64 more lines") && Lieutenant.ForRuler(followed[0]).StartsWith("Watch \"camp\": GRAVE"), "lieutenant.news-watched: told in the same way with the watch's name in each line, the rest counted: " + followed[followed.Count - 1]);
            List<string> watched = OrderNews.WatchedForMe(many.Select(l => new KeyValuePair<string, OrderNews.Line>("camp", l)));
            Check(watched.Count == OrderNews.MyLines && watched[0].StartsWith("Your watch \"camp\": ") && watched[OrderNews.MyLines - 1].StartsWith("Your watches: And 85 more since " + Calendar.WhenShort(50) + ": "), "lieutenant.news-watched: I see no more lines of it than of other grave news: " + string.Join(" | ", watched));
            // a hundred days of a war at high speed without a word of mine
            var war = Enumerable.Range(0, 30000).Select(i => Said("Lord" + (i % 90) + " has stayed inside Place" + (i % 700) + " for at least " + i % 9 + " days with no siege there and no battle: 373 men, ranks at 57%, wounded 0%. Inside, he takes recruits only there.", "p" + i % 90, "x", i / 12.0)).ToList();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            OrderNews.ForLieutenant(war);
            double first = clock.Elapsed.TotalMilliseconds;
            clock.Restart();
            int lines = OrderNews.ForLieutenant(war).Count;
            Check(first < 6000 && clock.Elapsed.TotalMilliseconds < 1000 && lines == OrderNews.MostLines + 1, "30,000 pieces of news are drawn together in " + Math.Round(first) + " ms, and again, read already, in " + Math.Round(clock.Elapsed.TotalMilliseconds) + " ms");
        }

        /// <summary>The talks of my other saves hold what was said, and say that the order news isn't there; saves that differ only in it share a file.</summary>
        private static void NewsForgotten(string channel)
        {
            string root = Path.Combine(channel, "news-other-saves"), camp = Path.Combine(root, "data", "camp1");
            Directory.CreateDirectory(Path.Combine(camp, "lieutenant"));
            File.WriteAllLines(Path.Combine(camp, "saves.jsonl"), new[]
            {
                "{\"type\":\"save\",\"save\":\"ONE\",\"load\":\"L1\",\"hours\":100,\"date\":\"Summer 1, 1087, 04:00\",\"before\":[],\"wall\":\"2026-12-01 10:00:00\"}",
                "{\"type\":\"save\",\"save\":\"TWO\",\"load\":\"L1\",\"hours\":120,\"date\":\"Summer 2, 1087, 00:00\",\"before\":[],\"wall\":\"2026-12-01 11:00:00\"}"
            });
            File.WriteAllLines(Path.Combine(camp, "lieutenant", "chat.jsonl"), new[]
            {
                "{\"load\":\"L1\",\"h\":90,\"w\":\"2026-12-01 09:00:00\",\"k\":\"you\",\"t\":\"Hold the fords, and mind the \\\"news\\\":{\\\"h\\\": there.\",\"n\":1}",
                "{\"load\":\"L1\",\"h\":95,\"w\":\"2026-12-01 09:30:00\",\"k\":\"heard\",\"t\":\"Imák reached Dale.\",\"news\":{\"h\":94.5,\"k\":\"tool\"}}",
                "{\"load\":\"L1\",\"h\":110,\"w\":\"2026-12-01 10:30:00\",\"k\":\"heard\",\"t\":\"Táli reached Dale.\",\"news\":{\"h\":109.5,\"k\":\"tool\"}}"
            });
            string there = Path.Combine(root, "channel");
            List<LieutenantChats.Talk> talks = LieutenantChats.Write(there, Path.Combine(root, "data"), "camp2", "NOW");
            string text = talks.Count > 0 ? File.ReadAllText(Path.Combine(there, talks[0].File)) : "";
            Check(talks.Count == 1 && talks[0].Also.Count == 1 && text.Contains("Hold the fords") && !text.Contains("reached Dale") && text.Contains("without the order news"), "the talks of my other saves: saves that differ only in order news share one file, which says that it isn't in it: " + text.Replace("\n", " | "));
        }
    }

    /// <summary>The way of order news through the conversation, the messages and my window, in a domain that has the game's DLLs. Each line it returns is a check: "+" or "-", then its words.</summary>
    internal sealed class LieutenantNewsBench : MarshalByRefObject
    {
        private readonly List<string> _lines = new List<string>();

        public string[] Run(string dir)
        {
            InstalledGame.Find();
            return Checks(dir);
        }

        private string[] Checks(string dir)
        {
            try { new Walk(dir, Check).Run(); }
            catch (Exception e) { Check(false, "contract: order news could not be tried on the game's own types: " + e.ToString().Replace("\r\n", " | ")); }
            return _lines.ToArray();
        }

        private void Check(bool ok, string what) => _lines.Add((ok ? "+" : "-") + what);

        private sealed class Walk : LieutenantWorld
        {
            public Walk(string dir, Action<bool, string> check) : base(dir, check) { }

            public void Run()
            {
                Bridge.CampaignId = "order-news";
                World();
                Part(EachMessage);
                Part(OnlyAnswered);
                Part(NobodyWoken);
                Part(LeftAtALoad);
                Part(InTheSave);
                Part(ForMyEyes);
                Part(OfFollowedLords);
                Part(FollowedOverALoad);
                Part(SiegesOfBefore);
                Part(ByItsKind);
            }

            /// <summary>lieutenant.old-sieges: named with my next words after the load, until an answer to them is taken.</summary>
            private void SiegesOfBefore()
            {
                var old = (List<string>)Field(typeof(CarryOn), "OldSieges").GetValue(null);
                string In(JObject chat) => string.Join(" / ", (chat?["sieges_without_limit"] as JArray ?? new JArray()).Select(x => (string)x));
                old.Add("Nanduhirion [town_MM3]: Galenor [lord_M4_1], Táli [lord_E4_4]");
                JObject first = Sent("How do we stand?"), second = Sent("Well?");
                _check(In(first).Contains("Nanduhirion") && In(second).Contains("Nanduhirion"), "lieutenant.old-sieges: my next words name the sieges without a limit, and later ones too until an answer is there (" + In(first) + " | " + In(second) + ")");
                Answer(Number(second));
                JObject third = Sent("Good.");
                // which they are, out of a save's runs
                JObject Run(string lord, string at, string state, string settings, string tool = "besiege", string realm = "mine") => JObject.Parse("{\"def\":{\"name\":\"" + tool + "\"},\"realm\":\"" + realm + "\",\"state\":\"" + state
                    + "\",\"order\":{\"lord\":\"" + lord + "\",\"lord_name\":\"" + lord.ToUpperInvariant() + "\",\"at\":\"" + at + "\"},\"settings\":{" + settings + "}}");
                JObject[] runs =
                {
                    Run("a", "x", "siege", ""), Run("b", "x", "march", "\"withdraw_on_relief\":0"), Run("c", "y", "siege", "\"withdraw_on_relief\":1.5"), Run("d", "z", "march", "\"wait_hours\":36"), Run("e", "v", "siege", "\"pull_back\":0.75"),
                    Run("f", "u", "withdraw", ""), Run("g", "t", "siege", "", "defend"), Run("h", "s", "siege", "", "besiege", "theirs")
                };
                List<string> named = CarryOn.WithoutLimit(new JObject(), runs, r => r == "mine", id => id.ToUpperInvariant() + "burg");
                _check(string.Join(" / ", named) == "Xburg [x]: A [a], B [b] / Zburg [z]: D [d]", "lieutenant.old-sieges: a siege without any limit, one still on the march and one with a 0 written out too, each place once; none that has a limit (" + string.Join(" / ", named) + ")");
                _check(CarryOn.WithoutLimit(new JObject { ["sieges_told"] = true }, runs, r => true, id => id).Count == 0, "lieutenant.old-sieges: and none once it was told");
                _check(CarryOn.SiegesWithoutLimit().Count == 0 && In(third) == "", "lieutenant.old-sieges: then no more (" + In(third) + ")");
                Answer(Number(third));
            }

            /// <summary>News that says its own kind goes by that and not by its words (contract safer-orders, Trigger.News).</summary>
            private void ByItsKind()
            {
                Hear(new Trigger { Hours = 112100, Kind = "tool", Text = "Something nobody has sorted at Nanduhirion.", Party = "p_girion", Place = "castle_mine", News = "camp_attacked" });
                JObject chat = Sent("And?");
                _check(Told(chat).StartsWith("GRAVE, ") && Told(chat).Contains("nobody has sorted"), "news of an attacked camp is grave by its kind, whatever its words (" + Told(chat) + ")");
                Answer(Number(chat));
                Bridge.History = new History { Load = Bridge.LoadId };
                try
                {
                    Hear(new Trigger { Hours = 111999.5, Kind = "tool", Text = "Something else nobody has sorted.", Party = "p_girion", Place = "castle_mine", News = "camp_attacked" });
                    LoadSave(112000, DateTime.Now);
                    OrderNews.Line back = Lieutenant.NewsSince().SingleOrDefault(l => l.Text.Contains("Something else"));
                    _check(back?.News == "camp_attacked" && OrderNews.Grave(back), "and it is as grave after a load: its kind is kept with it (" + (back == null ? "it is gone" : back.News) + ")");
                }
                finally { Bridge.History = null; }
            }

            /// <summary>The save made at this hour of the game that is played (until; at: when, by the clock on the wall) is loaded.</summary>
            private void LoadSave(double until, DateTime at)
            {
                Quiet();
                Background.Ask(() => { Files.FlushAll(); return true; }, 20000, out bool _);
                History left = Bridge.History;
                Bridge.LoadId = "load-" + ++_load;
                Bridge.History = new History { Load = Bridge.LoadId, Save = "S", Found = "marked", Before = left.Before.Concat(new[] { new HistoryStep { Load = left.Load, Until = until, Wall = WallTime.Parse(at.ToString("o", Text.Inv)) } }).ToList() };
                int next = Background.NewGame();
                Lieutenant.Reset();
                Lieutenant.Restore(Bridge.History);
                Background.PostNewGame(next, () => { });
                Quiet();
            }
            private static string Open => string.Join(" / ", Lieutenant.NewsSince().Select(l => l.Text));

            private static Trigger Says(string text, string party = "p_girion", double hours = 111999.5, string kind = "tool") => new Trigger { Hours = hours, Kind = kind, Text = text, Party = party, Place = "castle_mine" };
            private const string Relief = "A relief is coming to Nanduhirion: 42 enemy lords and armies within 15 of it or heading for it, strength 19,156 together, against your side's 18,225 at the siege. Nearest first: Bolga.";
            private static List<string> NewsIn(JObject chat) => (chat?["order_news"] as JArray ?? new JArray()).Select(x => (string)x).ToList();
            private static string Told(JObject chat) => string.Join(" / ", NewsIn(chat));
            private string FileOf(string name)
            {
                Background.Ask(() => { Files.FlushAll(); return true; }, 20000, out bool _);
                using (var fs = new FileStream(name, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var sr = new StreamReader(fs)) return sr.ReadToEnd();
            }
            private string Whole => FileOf(Path.Combine(_dir, "lieutenant", "conversation.txt"));
            private static string Kept => Path.Combine(Paths.Data("order-news"), "lieutenant", "chat.jsonl");
            private void Hear(params Trigger[] news) { Lieutenant.Heard(news.ToList()); Quiet(); }
            private JObject Sent(string words) { Lieutenant.OnPlayerSays(words); return Letter(); }

            private void EachMessage()
            {
                JObject quiet = Sent("How do we stand?");
                _check(quiet != null && (quiet["order_news"] == null || quiet["order_news"].Type == JTokenType.Null), "contract: without order news the message has none (" + quiet?["order_news"] + ")");
                Answer(Number(quiet));
                Trigger[] hour = Enumerable.Range(0, 40).Select(i => Says("Lord" + i + " reached Place" + i + ".", "p" + i)).Concat(new[] { Says(Relief, "p1"), Says(Relief, "p2"), new Trigger { Hours = 1, Kind = "battle", Text = "A battle elsewhere." } }).ToArray();
                Hear(hour);
                Hear(Says("The order \"Girion defend Erebor\" ended: the lord was taken prisoner.", "p_girion", 112000, "order_ended"));
                _check(Lieutenant.NewsSince().Count == 43, "lieutenant.news-none-lost: all that came waits for the next message (" + Lieutenant.NewsSince().Count + " of 43)");
                JObject chat = Sent("And now?");
                List<string> news = NewsIn(chat);
                _check(news.Count == 33 && news[0].Contains("42 enemy lords") && news[1].Contains("taken prisoner") && news[32].StartsWith("10 more lines"), "lieutenant.news-none-lost: my words bring all of it, the gravest first, and how much isn't shown (" + news.Count + " lines: " + news.FirstOrDefault() + " / " + news.LastOrDefault() + ")");
                var history = (chat["history"] as JArray ?? new JArray()).Select(x => (string)x).ToList();
                _check(history.Count > 0 && history.Any(l => l.Contains("How do we stand?")) && !history.Any(l => l.Contains("reached Place") || l.Contains("42 enemy lords")) && (int)chat["history_total"] == history.Count, "contract: the conversation in it holds my words and no order news (" + string.Join(" / ", history) + ")");
                string whole = Whole, kept = FileOf(Kept);
                _check(Enumerable.Range(0, 40).All(i => whole.Contains("Lord" + i + " reached Place" + i + ".")) && Regex.Matches(whole, "42 enemy lords").Count == 2 && whole.Contains("How do we stand?") && whole.Contains("And now?") && !whole.Contains("A battle elsewhere"), "contract: conversation.txt has every piece word for word, and nothing that isn't of an order");
                _check(kept.Split('\n').Count(l => l.Contains("\"k\":\"heard\"")) == 43, "contract: chat.jsonl has every piece (" + kept.Split('\n').Count(l => l.Contains("\"k\":\"heard\"")) + ")");
                // what comes later is added to the file, not written over it
                Hear(Says("Beorn reached Dale."));
                Answer(Number(chat));
                JObject last = Sent("Good.");
                string longer = Whole;
                _check(longer.StartsWith(whole) && longer.Contains("Beorn reached Dale.") && longer.Contains("Good.") && Regex.Matches(longer, "How do we stand").Count == 1, "conversation.txt only grows");
                File.Delete(Path.Combine(_dir, "lieutenant", "conversation.txt"));
                Answer(Number(last));
                Sent("Once more.");
                _check(Whole.Contains("How do we stand?") && Whole.Contains("Once more.") && Whole.Contains("42 enemy lords"), "a file that is gone is written whole again");
            }

            private void OnlyAnswered()
            {
                Hear(Says(Relief));
                JObject first = Sent("Report.");
                _check(NewsIn(first).Count == 1, "the first message brings it");
                Hear(Says("Beorn reached Dale."));
                JObject second = Sent("Well?");
                _check(NewsIn(second).Count == 2, "lieutenant.news-answered: not answered yet, so the next message brings it again, with what came since (" + Told(second) + ")");
                // a call that failed read nothing
                Lieutenant.ReadAnswer(Written(Number(second), "\"failed\": true"), "player_k", out _);
                Quiet();
                Hear(Says("Beorn has rested at Dale: 300 men, ranks at 90%."));
                JObject third = Sent("Well then?");
                _check(NewsIn(third).Count == 3, "lieutenant.news-answered: nor does an answer that failed count (" + Told(third) + ")");
                Hear(Says("The siege of Nanduhirion was broken."));
                Answer(Number(third));
                _check(Lieutenant.NewsSince().Count == 1 && Lieutenant.NewsSince()[0].Text.Contains("broken"), "lieutenant.news-answered: answered, it is told; what came after that message was sent still waits (" + string.Join(" / ", Lieutenant.NewsSince().Select(l => l.Text)) + ")");
                _check(NewsIn(Sent("And?")).Count == 1, "and comes with the next");
            }

            private void NobodyWoken()
            {
                Hear(Says(Relief), Says("The siege of Nanduhirion was broken."), Says("The order \"Girion defend Erebor\" ended: the lord was taken prisoner.", "p_girion", 112000, "order_ended"));
                JObject woken = Letter();
                _check(woken == null && Lieutenant.NewsSince().Count == 3 && !Lieutenant.Thinking, "lieutenant.news-no-new-right: order news alone wakes nobody, however grave (" + Seen(woken) + ")");
                // a wake for another reason brings it
                int n = Say("Send gold.");
                Answer(n, Gives(Gift("ruler", "lord_nobody", 1000)));
                Hear(Says("The siege of Dale was broken."));
                Clock();
                woken = Letter();
                _check((string)woken?["kind"] == "watch" && NewsIn(woken).Count == 1 && Told(woken).Contains("Dale"), "contract: a message without words of mine has the order news too (" + Seen(woken) + "; " + Told(woken) + ")");
            }

            private void LeftAtALoad()
            {
                Hear(Says(Relief));
                Sent("Report.");
                Hear(Says("Beorn reached Dale."));
                Lieutenant.Heard(new List<Trigger> { Says("The siege of Dale was broken.") });   // still on its way to the frame when the save is loaded
                Load();
                _check(Lieutenant.NewsSince().Count == 0, "lieutenant.news-answered: a load leaves it with the game it was heard in (" + Lieutenant.NewsSince().Count + " pieces)");
                JObject chat = Sent("Where are we?");
                _check(NewsIn(chat).Count == 0 && !Whole.Contains("Beorn reached Dale") && !Whole.Contains("siege of Dale"), "and nothing of it is told here, nor in this game's conversation (" + Told(chat) + ")");
            }

            private void InTheSave()
            {
                Bridge.History = new History { Load = Bridge.LoadId };
                try
                {
                    Hear(Says("Beorn reached Dale."));
                    Answer(Say("Hold the fords."));
                    // heard while the answer is being written: it stands before that answer in the conversation, and no message had it
                    int n = Say("And the bridges.");
                    Hear(Says(Relief, "p1"), Says("Beorn has rested at Dale: 300 men, ranks at 90%."));
                    Answer(n);
                    LoadSave(112000, DateTime.Now);
                    _check(Lieutenant.NewsSince().Count == 2 && Open.Contains("42 enemy lords") && !Open.Contains("Beorn reached"), "lieutenant.news-answered: a save that has it brings back what no answered message held, also what came while an answer was being written (" + Open + ")");
                    _check(!Lieutenant.LoadNotes().Any(x => x.Contains("order news")), "no note with a number in its place");
                    JObject chat = Sent("Where are we?");
                    _check(NewsIn(chat).Count == 2 && NewsIn(chat)[0].Contains("42 enemy lords"), "and the next message tells it (" + Told(chat) + ")");
                    // an answer that failed read nothing, and a load doesn't take it for one that did
                    Lieutenant.ReadAnswer(Written(Number(chat), "\"failed\": true"), "player_k", out _);
                    Quiet();
                    LoadSave(112000, DateTime.Now);
                    _check(Lieutenant.NewsSince().Count == 2, "lieutenant.news-answered: an answer that failed told nothing, over a load too (" + Open + ")");
                    chat = Sent("Once more: where are we?");
                    Answer(Number(chat));
                    LoadSave(112000, DateTime.Now);
                    _check(NewsIn(chat).Count == 2 && Lieutenant.NewsSince().Count == 0, "answered, it is told, and a load doesn't bring it again (" + Open + ")");
                    // a save made between the hour news is of and the moment it comes; and one from before it
                    Hear(Says("The siege of Dale was broken.", "p1", 111999.9));
                    LoadSave(111999.95, DateTime.Now.AddMinutes(-5));
                    _check(Lieutenant.NewsSince().Count == 1 && Open.Contains("siege of Dale"), "lieutenant.news-answered: a piece of news has its own hour, so a save made before it arrived has it (" + Open + ")");
                    Hear(Says("The siege of Bree was broken.", "p1", 111999.95));
                    LoadSave(111999.95, DateTime.Now.AddMinutes(-5));
                    _check(Lieutenant.NewsSince().Count == 2 && Open.Contains("siege of Bree"), "also when it is of the very hour of the save (" + Open + ")");
                    Hear(Says("The siege of Rohan was broken.", "p1", 112005));
                    LoadSave(112000, DateTime.Now);
                    _check(Lieutenant.NewsSince().Count == 2 && !Open.Contains("Rohan"), "lieutenant.news-answered: what was heard after the save stays with the game I left (" + Open + ")");
                }
                finally { Bridge.History = null; }
            }

            private void ForMyEyes()
            {
                var heard = new List<string>();
                Action<InformationMessage> hears = m => heard.Add(m.Information);
                InformationManager.DisplayMessageInternal += hears;
                try
                {
                    Hear(Says("Beorn reached Dale."), Says("Beorn waited 36 hours near Nanduhirion; 5 of 6 lords came. Besieging now."), Says("Beorn has food for 0 days and lost 3 men in 9 hours; the nearest market with food is Dale, 8 hours by road."));
                    _check(heard.Count == 0, "lieutenant.news-for-me: small matter I don't see (" + string.Join(" / ", heard) + ")");
                    Hear(Enumerable.Range(0, 30).Select(i => Says(Relief, "p" + i)).ToArray());
                    _check(heard.Count == 1 && heard[0].Contains("A relief is coming to Nanduhirion"), "lieutenant.news-for-me: a relief for my camp I see, once for all its lords (" + string.Join(" / ", heard) + ")");
                    heard.Clear();
                    Hear(Enumerable.Range(0, 9).Select(i => Says("Fort" + i + " has fallen, so Beorn's guard of it is over.")).ToArray());
                    _check(heard.Count == 3 && heard[2].StartsWith("And 7 more"), "lieutenant.news-for-me: three lines at most of what comes at one time, the last with the number of the others (" + string.Join(" / ", heard) + ")");
                    heard.Clear();
                    Load();
                    _check(heard.Count == 0, "a load shows none of it again");
                }
                finally { InformationManager.DisplayMessageInternal -= hears; }
            }

            private Watch Ford()
            {
                var ford = new Watch { Name = "ford", Since = 111900, Until = 113000 };
                ford.FollowParties.Add("p_girion");
                _agent.Watches.Add(ford);
                return ford;
            }
            private static List<string> WatchNewsIn(JObject chat) => (chat?["watch_news"] as JArray ?? new JArray()).Select(x => (string)x).ToList();

            private void OfFollowedLords()
            {
                Ford();
                var alerts = new List<KeyValuePair<string, string>>();
                Trigger[] hour = Enumerable.Range(0, 7).Select(i => Says("Girion reached Place" + i + ".", "p_girion", 111990 + i)).Concat(new[] { Says("The siege of Dale was broken.", "p_girion", 111980), Says("Beorn reached Dale.", "p_beorn"), Says("The siege of Bree was broken.", "p_beorn") }).ToArray();
                Lieutenant.AlertedForTest = found => alerts.AddRange(found);
                try { Hear(hour); }
                finally { Lieutenant.AlertedForTest = null; }
                _check(alerts.Count == 8 && alerts.All(a => a.Key == "follow" && a.Value.StartsWith("Your watch \"ford\": ")) && alerts[0].Value.Contains("siege of Dale") && !alerts.Any(a => a.Value.Contains("Beorn")), "lieutenant.news-watched: all news of a followed lord, the gravest first, with the watch's name (" + string.Join(" / ", alerts.Select(a => a.Value)) + ")");
                Load();
                Ford();
                var heard = new List<string>();
                int banners = 0;
                Action<InformationMessage> hears = m => heard.Add(m.Information);
                Action<string, int, TaleWorlds.Core.BasicCharacterObject, TaleWorlds.Core.Equipment, string> shows = (a, b, c, d, e) => banners++;
                InformationManager.DisplayMessageInternal += hears;
                TaleWorlds.Core.MBInformationManager.FiringQuickInformation += shows;
                JObject woken;
                try { Hear(hour); woken = Letter(); }
                finally
                {
                    InformationManager.DisplayMessageInternal -= hears;
                    TaleWorlds.Core.MBInformationManager.FiringQuickInformation -= shows;
                }
                List<string> his = WatchNewsIn(woken);
                _check((string)woken?["kind"] == "watch" && his.Count == 8 && his[0].Contains("siege of Dale") && his.All(l => l.StartsWith("Your watch \"ford\": ")), "lieutenant.news-watched: it wakes my lieutenant as before, with all of it (" + Seen(woken) + "; " + string.Join(" / ", his) + ")");
                _check(NewsIn(woken).Count == 2 && !Told(woken).Contains("Girion reached") && !Told(woken).Contains("siege of Dale"), "lieutenant.news-watched: and not a second time among the order news (" + Told(woken) + ")");
                List<string> watch = heard.Where(l => l.StartsWith("Watch \"ford\": ") || l.StartsWith("Watches: ")).ToList();
                _check(watch.Count == 3 && watch[0].Contains("siege of Dale") && watch[2].StartsWith("Watches: And 6 more since ") && heard.Count == 4 && heard.Count(l => l.Contains("siege of Bree")) == 1 && heard.Count(l => l.Contains("siege of Dale")) == 1,
                       "lieutenant.news-watched: I see at most three lines of it, and none a second time as other grave news (" + string.Join(" / ", heard) + ")");
                _check(banners == 1, "and one of them at the top of the screen (" + banners + ")");
                Answer(Number(woken));
                JObject next = Sent("Well?");
                var history = (next["history"] as JArray ?? new JArray()).Select(x => (string)x).ToList();
                _check(WatchNewsIn(next).Count == 0 && NewsIn(next).Count == 0 && !history.Any(l => l.Contains("Girion") || l.Contains("siege of")) && (int)next["history_total"] == history.Count, "answered, it is told; and none of it stands among the last lines of our talk (" + string.Join(" / ", history) + ")");
                _check(Regex.Matches(Whole, "siege of Dale was broken").Count == 1 && Whole.Contains("for your watch \"ford\""), "contract: conversation.txt has it once, word for word");
                _agent.Watches.Clear();
            }

            private void FollowedOverALoad()
            {
                Bridge.History = new History { Load = Bridge.LoadId };
                try
                {
                    Ford();
                    int n = Say("Report.");
                    Hear(Says("Girion reached Dale."), Says("Beorn reached Dale.", "p_beorn"));
                    LoadSave(112000, DateTime.Now);
                    JObject chat = Letter();
                    _check(chat == null, "a load wakes nobody (" + Seen(chat) + ")");
                    chat = Sent("Where are we?");
                    _check(WatchNewsIn(chat).Count == 1 && WatchNewsIn(chat)[0].Contains("Girion reached Dale") && NewsIn(chat).Count == 1 && Told(chat).Contains("Beorn"), "lieutenant.news-watched: not answered yet, it comes back after a load, once, as the watch's (" + string.Join(" / ", WatchNewsIn(chat)) + "; " + Told(chat) + ")");
                    Answer(Number(chat));
                    LoadSave(112000, DateTime.Now);
                    chat = Sent("And now?");
                    _check(WatchNewsIn(chat).Count == 0 && NewsIn(chat).Count == 0, "and answered, no more (" + string.Join(" / ", WatchNewsIn(chat)) + "; " + Told(chat) + ")");
                }
                finally
                {
                    Bridge.History = null;
                    _agent.Watches.Clear();
                }
            }
        }
    }
}
