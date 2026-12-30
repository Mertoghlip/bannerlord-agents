using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Serialization;
using BannerlordAgents;
using BannerlordAgents.Tools;
using TaleWorlds.CampaignSystem;
using Mode = TaleWorlds.CampaignSystem.CampaignTimeControlMode;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// What wakes a front in my lieutenant's hands (unit front-wakes, my own checks beside the blind ones): what is new between two hours, when it looks and how often, the game's speed for a
        /// danger, and the reading of a small made-up front out of the realm's picture.
        /// </summary>
        private static void FrontWakesChecks()
        {
            FrontNewsChecks();
            FrontClockChecks();
            FrontReadingChecks();
            // the game's own speeds: in a domain that finds its files, as SiegeDoorTests does
            AppDomain own = AppDomain.CreateDomain("the game's speed for a danger", null, AppDomain.CurrentDomain.SetupInformation);
            try
            {
                var bench = (FrontPaceBench)own.CreateInstanceAndUnwrap(typeof(FrontPaceBench).Assembly.FullName, typeof(FrontPaceBench).FullName);
                foreach (string line in bench.Run()) Check(line[0] == '+', line.Substring(1));
            }
            finally { AppDomain.Unload(own); }
        }

        private static FrontView.Lord FrontLord(string id, double strength = 1000, double near = 0, string at = null) =>
            new FrontView.Lord { Id = id, Name = id.ToUpperInvariant(), Leads = true, Men = 300, Strength = strength, Near = near, Besieging = at, Party = id + "_party_1" };

        private static FrontView FrontHour(double hours, params FrontView.Lord[] lords) => new FrontView { Hours = hours, Lords = lords.ToList() };

        private static void FrontNewsChecks()
        {
            var card = new FrontCard { Hold = new List<string> { "keep" }, Take = new List<string> { "prize" }, Lords = new List<string> { "a", "b", "c" }, PullBack = 0.75 };
            string Said(List<FrontNews> n) => n.Count == 0 ? "nothing" : string.Join(", ", n.Select(x => x.Kind + (x.Danger ? "!" : "")));
            List<FrontNews> Of(FrontView now, FrontView before, params Trigger[] t) => FrontWakes.Of(now, before, t, card);
            void Says(FrontView now, FrontView before, string what, string why, params Trigger[] t)
            {
                List<FrontNews> n = Of(now, before, t);
                Check(Said(n) == what, "a front's news: " + why + ": " + Said(n) + (Said(n) == what ? "" : ", not " + what) + (n.Count > 0 ? " (" + n[0].Text + ")" : ""));
            }

            // the limit for pulling back
            FrontView Limit(double h, double near, int reached = -1)
            {
                FrontView v = FrontHour(h, FrontLord("a", 1000, near, "prize"), FrontLord("b", 1000, near, "prize"));
                foreach (FrontView.Lord l in v.Lords) l.Reached = reached;
                return v;
            }
            Says(Limit(2, 700), Limit(1, 600), "nothing", "enemies below the limit");
            Says(Limit(2, 750), Limit(1, 700), "limit!", "enemies at the limit of a camp are one danger for all its lords");
            Says(Limit(3, 900), Limit(2, 750), "nothing", "a danger that lasts isn't told each hour");
            Says(Limit(3, 1499), Limit(2, 750), "nothing", "nor when it has grown, but not to twice");
            Says(Limit(3, 1500), Limit(2, 750), "limit!", "it is told again when it is twice what it was");
            Says(Limit(3, 800), null, "limit!", "a danger that stands at the first look is told");
            FrontView at = null;
            var when = new List<int>();
            for (int i = 0; i < 10; i++)
            {
                FrontView v = Limit(10 + i, 800 + 160 * i);   // grows by a fifth an hour: twice after five
                if (Of(v, at).Any(n => n.Danger)) when.Add(i);
                at = v;
            }
            Check(string.Join(",", when) == "0,5", "a front's news: a danger that grows slowly rings again once it is twice what it was when it was told, not than an hour ago: at hours " + string.Join(", ", when));
            Says(Limit(3, 2000, 2), Limit(2, 2000, 1), "nothing", "counted hours running: two aren't enough");
            Says(Limit(4, 2000, 3), Limit(3, 2000, 2), "limit!", "the third hour running rings");
            Says(Limit(5, 2000, 4), Limit(4, 2000, 3), "nothing", "and the fourth is quiet");
            FrontView helped = Limit(2, 900);
            foreach (FrontView.Lord l in helped.Lords) l.Side = 2000;
            Says(helped, Limit(1, 100), "nothing", "those on their way to the camp count on our side");
            FrontView inside = FrontHour(2, FrontLord("a", 300, 5000));
            inside.Lords[0].Inside = "keep";
            Says(inside, FrontHour(1, FrontLord("a", 300, 5000)), "nothing", "one behind our walls has pulled back already");
            FrontView before = Limit(1, 900), leaves = FrontHour(2, FrontLord("a", 300, 900), FrontLord("b", 1000, 900, "prize"));
            Says(leaves, before, "nothing", "one who leaves a camp in danger is no new danger");
            FrontView alone = FrontHour(1, FrontLord("a", 200, 700), FrontLord("b", 900, 0, "prize"));
            Says(Limit(2, 800), alone, "limit!", "a camp he comes to is a danger of its own, though he had one before");

            // fights
            FrontView Fight(double h, bool on, bool? attacked = null, bool small = false, string camp = "prize")
            {
                FrontView v = FrontHour(h, FrontLord("a", at: camp), FrontLord("b", at: camp));
                foreach (FrontView.Lord l in v.Lords) { l.InBattle = on; l.Attacked = on ? attacked : null; l.Small = small; }
                return v;
            }
            Says(Fight(2, true, true), Fight(1, false), "battle!", "a siege camp that is attacked is one danger");
            FrontView In(double h, string battle)
            {
                FrontView v = Fight(h, true, true);
                foreach (FrontView.Lord l in v.Lords) l.Battle = battle;
                return v;
            }
            Says(In(2, "one"), In(1, "one"), "nothing", "the same battle an hour later is told no second time");
            Says(In(2, "two"), In(1, "one"), "battle!", "one battle over and another begun within the hour: the new one is a danger of its own");
            Says(Fight(2, true), Fight(1, false), "battle!", "a fight nobody says more of counts as an attack on them");
            Says(Fight(3, true, true), Fight(2, true, true), "nothing", "a fight that lasts isn't told each hour");
            Says(Fight(2, true, false), Fight(1, false), "battle", "a fight they began is news, no danger");
            Says(Fight(3, true, true), Fight(2, true, false), "battle!", "a storm of theirs that a relief falls upon becomes a danger");
            Says(Fight(3, false), Fight(2, true, true), "battle", "the end of a fight is news");
            Says(Fight(2, true, false, true), Fight(1, false), "nothing", "a strike at bandits is no news");
            FrontView Field(double h, params string[] fighting)
            {
                FrontView v = FrontHour(h, FrontLord("a"), FrontLord("b"), FrontLord("c"));
                foreach (FrontView.Lord l in v.Lords.Where(l => fighting.Contains(l.Id))) { l.InBattle = true; l.Attacked = true; l.Battle = "k"; }
                return v;
            }
            Says(Field(2, "a", "b"), Field(1), "battle!", "lords attacked in one battle are one danger");
            Says(Field(3, "a", "b", "c"), Field(2, "a", "b"), "nothing", "one more who joins them is no new one");
            Says(Field(4, "a"), Field(3, "a", "b", "c"), "nothing", "nor is one who gets away");
            Says(Field(5), Field(4, "a", "b"), "battle", "and the end is told once for all of them");
            Says(Fight(3, false), Fight(2, true, false, true), "nothing", "nor is its end");
            // one who comes to a camp while it is attacked, in a view that doesn't say which battle it is
            FrontView Joined(double h, string battle = null)
            {
                FrontView v = Fight(h, true, true);
                FrontView.Lord old = v.Lords[0], c = FrontLord("c", 400);
                c.Besieging = old.Besieging; c.Army = old.Army; c.InBattle = true; c.Attacked = true; c.Battle = battle;
                v.Lords.Add(c);
                return v;
            }
            Says(Joined(3), Fight(2, true, true), "nothing", "who joins a camp that is attacked already is no new danger, though no battle is named");
            Says(Joined(3, "one"), Fight(2, true, true), "nothing", "nor when only his own battle is");
            Says(Joined(3), Fight(2, false), "battle!", "with the attack itself new it is one danger, with him in it");

            // places
            FrontView Place(double h, bool besieged, bool ours, bool byUs = false, string id = "keep", double food = double.PositiveInfinity) =>
                new FrontView { Hours = h, Places = { new FrontView.Place { Id = id, Name = "Keep", Ours = ours, Besieged = besieged, BesiegedByUs = byUs, FoodDays = food } } };
            Says(Place(2, true, true), Place(1, false, true), "siege!", "a place it holds that is besieged is a danger");
            Says(Place(2, true, true, id: "other"), Place(1, false, true, id: "other"), "siege", "a siege elsewhere in its area is news");
            Says(Place(3, true, true), Place(2, true, true), "nothing", "a siege that lasts isn't told each hour");
            Says(Place(3, false, true), Place(2, true, true), "siege", "a siege that is over is news");
            Says(Place(3, false, false), Place(2, true, true), "siege, place", "a place lost is news beside the end of its siege");
            Says(Place(3, false, true, id: "prize"), Place(2, true, false, true, "prize"), "siege, place", "so is one we take");
            Says(Place(2, true, false, true, "prize"), Place(1, false, false, id: "prize"), "siege", "a siege of ours that begins is news");
            Says(Place(2, true, true, food: 2.5), Place(1, true, true, food: 3.2), "food", "the food of a besieged place that runs out is news");
            Says(Place(2, true, true, food: 2), Place(1, true, true, food: 2.5), "nothing", "once");
            Says(Place(1, true, true), null, "siege!", "a held place besieged at the first look is told");
            Says(Place(1, true, false, true, "prize"), null, "nothing", "what is no danger isn't");
            // those who besiege a held place: told again at twice what they were when it was told last, over a save too
            FrontView By(double h, double strength, bool besieged = true, string id = "keep") { FrontView v = Place(h, besieged, true, id: id); v.Places[0].Besiegers = strength; return v; }
            FrontView camp = By(2, 3000), more = By(3, 5900), twice = By(4, 6000), later = By(5, 11900);
            Says(camp, By(1, 0, false), "siege!", "its besiegers are told with their strength");
            Says(more, camp, "nothing", "a siege of it that grows, but not to twice, isn't told again");
            Says(twice, FrontReading.Kept(Newtonsoft.Json.Linq.JObject.Parse(FrontReading.ToJson(more).ToString())), "siege!", "one that is twice what it was when it was told is, after a load as well");
            Says(later, twice, "nothing", "and is counted from there");
            Says(By(6, 12000, id: "other"), By(5, 3000, id: "other"), "nothing", "elsewhere in its area a siege that grows is none");
            Says(By(3, 4000), Place(2, true, true), "nothing", "one whose strength wasn't known has grown from nothing known");

            // hosts
            FrontView Host(double h, int men, params string[] lords) => new FrontView { Hours = h, Hosts = { new FrontView.Host { Place = "keep", Lords = lords.ToList(), Men = men } } };
            Says(Host(2, 2000, "x", "y"), new FrontView { Hours = 1 }, "host", "a host that gathers is news");
            Says(Host(3, 2500, "y", "z"), Host(2, 2000, "x", "y"), "nothing", "the same host an hour later isn't, though lords came and went");
            Says(Host(3, 3900, "y", "z"), Host(2, 2000, "x", "y"), "nothing", "nor when it has grown, but not to twice");
            Says(Host(3, 4000, "y", "z"), Host(2, 2000, "x", "y"), "host", "one that is twice what it was is");
            Says(new FrontView { Hours = 3 }, Host(2, 2000, "x", "y"), "host", "one that isn't there any more is news");
            Says(Host(3, 2000, "v", "w"), Host(2, 2000, "x", "y"), "host, host", "another host at the same place is another host, and the first is gone");

            // over a save: what was told isn't told again, and a danger that doubled is
            FrontView Saved(FrontView v) => FrontReading.Kept(Newtonsoft.Json.Linq.JObject.Parse(FrontReading.ToJson(v).ToString()));
            FrontView told = Limit(2, 800);
            Of(told, Limit(1, 100));
            told.Hosts.Add(new FrontView.Host { Id = 7, Place = "keep", Lords = { "x", "y" }, Men = 2000, Strength = 3000, Told = 3000 });
            told.Places.Add(new FrontView.Place { Id = "keep", Name = "Keep", Ours = true, Besieged = true, FoodDays = 2 });
            FrontView After(double near, double host)
            {
                FrontView v = Limit(3, near);
                v.Hosts.Add(new FrontView.Host { Id = 1, Place = "keep", Lords = { "x", "y" }, Men = 2000, Strength = host });
                v.Places.Add(new FrontView.Place { Id = "keep", Name = "Keep", Ours = true, Besieged = true, FoodDays = 2 });
                return v;
            }
            Says(After(900, 3100), Saved(told), "nothing", "a danger, a siege and a host told before the save aren't told again after a load");
            Says(After(1600, 6000), Saved(told), "limit!, host", "one that has doubled since is");
            Says(After(900, 3100), null, "limit!, siege!", "without a picture in the save the standing dangers are told");
            Check(FrontReading.ToJson(null) == null && FrontReading.Kept(null) == null && FrontReading.Kept(Newtonsoft.Json.Linq.JObject.Parse("{\"lords\":[{\"men\":\"many\"}]}")) == null, "a front's news: no picture, or one that can't be read, is none");
            FrontView beyond = Limit(2, 800);
            foreach (FrontView.Lord l in beyond.Lords) l.Side = 0;
            Of(beyond, Limit(1, 100));
            Says(beyond, Saved(beyond), "nothing", "nobody of ours beside that many enemies: told once, over a save too");

            // a lord who isn't on the card, two hosts, and what no hour shows
            FrontView stranger = FrontHour(2, FrontLord("a"), FrontLord("z", 300, 900));
            stranger.Lords[1].InBattle = true;
            Says(stranger, FrontHour(1, FrontLord("a"), FrontLord("z")), "nothing", "another lord of ours in the area is none of its news", new Trigger { Hours = 2, Kind = "order_ended", Text = "The order \"Z defend Keep\" ended: he was beaten.", Party = "z_party_1" });
            FrontView two = Host(3, 2000, "x", "y");
            two.Hosts.Add(new FrontView.Host { Place = "prize", Lords = { "x", "v" }, Men = 900 });
            Says(two, Host(2, 2000, "x", "y"), "host", "a second host beside the first is news of the second alone");
            Trigger Game(string kind, double h, string text, string place = null) => new Trigger { Hours = h, Kind = kind, Text = text, Place = place };
            Says(FrontHour(40, FrontLord("a")), FrontHour(1, FrontLord("a")), "battle", "a fight that no hour shows is told from the game's own news", Game("battle", 20, "Battle: Bolga against A; A won."), Game("battle", 21, "Battle: Bolga against Zed; Zed won."));
            FrontView over = FrontHour(12, FrontLord("a"));
            FrontView fought = FrontHour(11, FrontLord("a"));
            fought.Lords[0].InBattle = true;
            Of(fought, FrontHour(10, FrontLord("a")));
            Of(over, fought);
            Says(FrontHour(13, FrontLord("a")), over, "nothing", "the game's word on a fight an hour did show isn't told on top, also when it comes later", Game("battle", 11.6, "Battle: Bolga against A; A won."));
            Says(Place(40, false, true), Place(1, false, true), "siege", "a siege that no hour shows is one piece", Game("siege_started", 9, "Bolga laid siege to Keep.", "keep"), Game("siege_ended", 30, "The siege of Keep was lifted.", "keep"));
            Says(Place(2, true, true), Place(1, false, true), "siege!", "one that an hour shows is told from there alone", Game("siege_started", 1.5, "Bolga laid siege to Keep.", "keep"));
            FrontView hit = FrontHour(2, FrontLord("a"));
            hit.Lords[0].InBattle = true;
            hit.Lords[0].Attacked = true;
            hit.Lords[0].Battle = "one";
            Of(hit, FrontHour(1, FrontLord("a")));
            FrontView hitStill = FrontHour(3, FrontLord("a"));
            hitStill.Lords[0].InBattle = true;
            hitStill.Lords[0].Attacked = true;
            hitStill.Lords[0].Battle = "another number after the load";
            Says(hitStill, Saved(hit), "nothing", "a fight told before the save isn't told again after a load");

            // lords and food
            FrontView free = FrontHour(1, FrontLord("a")), taken = FrontHour(2, FrontLord("a"));
            taken.Lords[0].Prisoner = true; taken.Lords[0].Leads = false; taken.Lords[0].Strength = 0;
            Says(taken, free, "lord", "a lord taken is news");
            Says(taken, taken, "nothing", "once");
            FrontView gone = FrontHour(2, FrontLord("a", 0));
            gone.Lords[0].Leads = false;
            Says(gone, free, "lord", "so is one whose party is gone");
            FrontView Food(double h, double days) { FrontView v = FrontHour(h, FrontLord("a")); v.Lords[0].FoodDays = days; return v; }
            Says(Food(2, 3), Food(1, 5), "nothing", "food for three days is no news");
            Says(Food(2, 2), Food(1, 3), "food", "food for two days is");
            Says(Food(3, 0), Food(2, 1), "nothing", "and none left isn't told on top");
            Says(Food(4, 1), Food(3, 9), "food", "but again when he had some in between");
            Says(Food(3, 0), Food(2, 4), "food", "in one piece when both come at once");

            // orders
            Trigger Line(string kind, string text, string party = "a_party_1", string sort = null) => new Trigger { Hours = 2, Kind = kind, Text = text, Party = party, News = sort };
            FrontView one = FrontHour(2, FrontLord("a"));
            Says(one, free, "order", "an order that ended", Line("order_ended", "The order \"A defends Keep\" ended: done."));
            Says(one, free, "nothing", "the order of a lord who isn't the task's", Line("order_ended", "The order \"Q defends Keep\" ended: done.", "q_party_1"));
            Says(one, free, "order", "an order whose lord has no party any more is found by his name", Line("order_ended", "The order \"A defends Keep\" ended: the lord was taken prisoner.", null));
            Says(one, free, "decision", "a storm that waits for a decision", Line("tool", "Decide on the storm of Keep: a storm begun now would last about 12 hours if nobody came"));
            Says(one, free, "decision", "a relief on its way", Line("tool", "A relief is coming to Keep: 12 enemy lords and armies within 40 of it"));
            Says(one, free, "order", "an order given up", Line("tool", "A gave up the chase of Sevin: he is faster."));
            Says(one, free, "order", "a next order that doesn't begin", Line("tool", "A's next order was refused: no such place."));
            Says(one, free, "nothing", "a lord who shelters goes on by his order", Line("tool", "A is sheltering in Keep from Sevin (strength 900)."));
            Says(one, free, "nothing", "a watch's line", Line("tool", "A, keeping watch at Keep, sees an enemy army: Sevin."));
            Says(one, free, "nothing", "a sighting", Line("enemy_in_view", "Enemy lord in view: Sevin."));
            foreach (string sort in new[] { "pulled_back", "gather_broken_off", "not_begun", "storm_not_begun", "lord_lost", "went_home", "hungry_home" }) Says(one, free, "order", "an order's news says itself what it is, " + sort, Line("tool", "A: some words", sort: sort));
            Says(one, free, "decision", "a relief that asks", Line("tool", "A: some words", sort: "relief_asks"));
            Says(one, free, "nothing", "a storm that has begun is seen as a fight", Line("tool", "A: some words", sort: "storm_begun"));
            Check(Of(one, free, Line("tool", "A gave up the chase of Sevin: he is faster."), Line("tool", "A gave up the chase of Sevin: he is faster.")).Count == 1, "a front's news: the same words of two orders are one piece of news");
            Check(FrontWakes.Of(null, null, null, null).Count == 0 && FrontWakes.Of(one, null, null, null).Count == 0, "a front's news: no view, no hour before, no card and no lines are borne");
        }

        private static void FrontClockChecks()
        {
            var t0 = new DateTime(2026, 12, 30, 20, 0, 0, DateTimeKind.Utc);
            FrontNews News(string kind, bool danger = false) => new FrontNews { Kind = kind, Text = kind, Danger = danger };
            void Is(bool ok, string what) => Check(ok, "when a front looks: " + what);
            FrontClock After(double hours, DateTime real) { var k = new FrontClock(); k.Looked(hours, real); k.Answered(); return k; }

            FrontClock c = After(100, t0);
            c.Add(News("host"));
            Is(c.Due(101, t0) == null && c.Due(105.9, t0) == null && c.Due(106, t0) == "news", "news that is no danger waits 6 hours of the game since the last look");
            c.Add(News("battle", true));
            Is(c.Due(101, t0) == "danger", "a danger looks at once");
            List<FrontNews> got = c.Take();
            Is(got.Count == 2 && got[0].Danger && got[1].Kind == "host", "the danger comes first, and the rest comes along");
            c.Looked(101, t0);
            c.Add(News("limit", true));
            Is(c.Due(102, t0.AddSeconds(60)) == null, "one look at a time: a second danger waits for the answer to the first");
            c.Answered();
            Is(c.Due(102, t0.AddSeconds(61)) == "danger" && c.Take().Single().Kind == "limit", "and looks as soon as that is there, with its own news alone");
            c = After(100, t0);
            c.Add(News("limit", true));
            c.Looked(101, t0);
            Is(c.Take().Single().Kind == "limit", "the news can be taken after the look is out as well");
            c.Answered();
            Is(c.Due(102, t0) == null, "and isn't told twice");

            c = After(100, t0);
            Is(c.Due(123.9, t0) == null && c.Due(124, t0) == "quiet" && c.Take().Single().Kind == "quiet", "24 quiet hours: one look by itself");
            c.Looked(124, t0);
            c.Answered();
            Is(c.Due(147, t0) == null && c.Due(148, t0) == "quiet", "and the next one a day later");
            c = new FrontClock();
            Is(c.Due(50, t0) == null && c.Due(74, t0) == "quiet", "with no look at all the day counts from the first hour it was asked");

            // no answer
            c = After(100, t0);
            c.Add(News("siege", true));
            c.Due(100, t0); c.Take(); c.Looked(100, t0);
            Is(!c.Overdue(t0.AddSeconds(179)) && c.Overdue(t0.AddSeconds(180)) && c.Due(101, t0.AddSeconds(500)) == null, "no answer in 180 seconds is overdue, and nothing is asked before that is said");
            c.Failed(t0.AddSeconds(90));
            Is(!c.Overdue(t0.AddSeconds(500)) && c.Due(101, t0.AddSeconds(90)) == "again", "then it asks once more");
            c.Add(News("host"));
            got = c.Take();
            Is(got.Count == 2 && got[0].Kind == "siege", "with the same news and what came since");
            c.Looked(101, t0.AddSeconds(90));
            Is(!c.GaveUp() && c.DangerWaits(t0.AddSeconds(91)), "the danger waits still");
            c.Failed(t0.AddSeconds(100));
            Is(c.GaveUp() && !c.GaveUp() && c.Due(102, t0.AddSeconds(101)) == null && !c.DangerWaits(t0.AddSeconds(101)), "twice none: I am told once, nothing looks and nothing waits any more");
            c.Add(News("battle", true));
            Is(c.Due(102, t0.AddSeconds(102)) == "danger" && c.Take().Count == 3, "the next news brings what was left along");
            c.Failed(t0);
            Is(c.Due(102, t0.AddSeconds(103)) == "danger" && c.Take().Count == 3, "a failure with no look out changes nothing");

            // the answers of an hour
            c = new FrontClock();
            for (int i = 0; i < 20; i++) { c.Looked(200 + i, t0.AddSeconds(i)); c.Answered(); }
            c.Add(News("host"));
            Is(c.Left(t0.AddMinutes(1)) == 10 && c.Due(300, t0.AddMinutes(1)) == null && !c.UsedUp(t0.AddMinutes(1)), "after 20 answers in an hour other news waits: 10 are kept for danger");
            c.Add(News("limit", true));
            Is(c.Due(300, t0.AddMinutes(1)) == "danger", "a danger still looks");
            for (int i = 0; i < 10; i++) { c.Take(); c.Looked(300 + i, t0.AddMinutes(1)); c.Answered(); }
            c.Add(News("limit", true));
            Is(c.Left(t0.AddMinutes(2)) == 0 && c.Due(310, t0.AddMinutes(2)) == null && !c.DangerWaits(t0.AddMinutes(2)) && c.UsedUp(t0.AddMinutes(2)) && !c.UsedUp(t0.AddMinutes(3)),
               "none left: nothing looks, the game isn't slowed for it, and I am told once");
            Is(c.Left(t0.AddMinutes(60).AddSeconds(5)) == 6 && c.Due(320, t0.AddMinutes(60).AddSeconds(5)) == "danger" && !c.UsedUp(t0.AddMinutes(60).AddSeconds(5)), "each comes back an hour after it was used");
            Is(c.Left(t0.AddMinutes(62)) == 30, "after a quiet hour all are there again");
            for (int i = 0; i < 30; i++) { c.Take(); c.Looked(330, t0.AddMinutes(62)); c.Answered(); }
            Is(c.UsedUp(t0.AddMinutes(62)) && !c.UsedUp(t0.AddMinutes(62)), "and when they run out anew I am told anew");
            int d = c.Danger;
            c.Add(News("limit", true));
            Is(c.Danger == d + 1, "each danger has a number of its own");
        }

        /// <summary>A made-up front: a camp of two lords at a castle of the orcs, a keep of ours 20 away, and enemies about; what the realm doesn't see is there too, and must not be in the view.</summary>
        private static void FrontReadingChecks()
        {
            void Is(bool ok, string what) => Check(ok, "reading a front: " + what);
            PartyRow Party(string id, string faction, float x, float y, float strength, string besieging = null, bool battle = false) => new PartyRow
            {
                Id = id + "_party_1", Name = id.ToUpperInvariant(), Leader = id, Faction = faction, Kind = "lord", X = x, Y = y, Men = (int)(strength / 2), Strength = strength, Besieging = besieging, InBattle = battle, Speed = 5f, FoodDays = 6
            };
            Snapshot Hour(double hours, params PartyRow[] parties)
            {
                var s = new Snapshot { Campaign = "front", LoadId = "front", Hours = hours, Date = "Spring 14, 1091", PlayerFaction = "us", Watched = "us", PlayerParty = "me" };
                s.Factions["us"] = new FactionRow { Id = "us", Name = "Us", AtWar = { "orcs" } };
                s.Factions["orcs"] = new FactionRow { Id = "orcs", Name = "Orcs", AtWar = { "us" } };
                s.HostileToWatched.Add("orcs");
                void Holding(string id, string kind, string faction, float x, float y)
                {
                    PartyRow by = parties.FirstOrDefault(p => p.Besieging == id);
                    s.Settlements.Add(new SettlementRow { Id = id, Name = id, Kind = kind, Faction = faction, X = x, Y = y, Gx = x, Gy = y, BesiegedBy = by?.Faction, Besieger = by?.Id });
                }
                Holding("prize", "castle", "orcs", 100, 100);
                Holding("keep", "castle", "us", 120, 100);
                Holding("near", "town", "orcs", 100, 140);
                Holding("hamlet", "village", "orcs", 100, 105);
                Holding("far", "town", "orcs", 400, 400);
                s.Parties.AddRange(parties);
                foreach (PartyRow p in s.Parties) s.PartyById[p.Id] = p;
                foreach (SettlementRow h in s.Settlements) s.SettlementById[h.Id] = h;
                s.WatchedSees = parties.Where(p => p.Faction != "us" && !p.Name.StartsWith("HID", StringComparison.Ordinal)).ToDictionary(p => p.Id, p => new Sighting { Party = p.Id, By = "a", Distance = 5 });
                return s;
            }
            FrontView Read(Snapshot s, FrontCard c, FrontView b = null) => FrontReading.View(new World(s, "us", s.WatchedSees, new Dictionary<string, ViewParty>()), c, b);
            FrontView.Lord One(FrontView v, string id) => v.Lords.Single(l => l.Id == id);
            var card = new FrontCard { Take = { "prize" }, Hold = { "keep" }, Lords = { "a", "b", "c", "d" }, PullBack = 0.75, Since = 0 };
            PartyRow a = Party("a", "us", 100, 101, 1000, "prize"), b2 = Party("b", "us", 100, 101, 800, "prize"), helper = Party("helper", "us", 100, 101, 200, "prize"), c1 = Party("c", "us", 118, 100, 300);
            PartyRow foe = Party("foe", "orcs", 110, 130, 900), hid = Party("hid", "orcs", 105, 110, 9000), away = Party("away", "orcs", 390, 390, 9000);

            Snapshot s1 = Hour(10, a, b2, helper, c1, foe, hid, away);
            s1.Captives.Add(new CaptiveRow { Hero = "d", Name = "Dain" });
            FrontView v1 = Read(s1, card);
            Is(v1.Lords.Count == 4 && One(v1, "a").Strength == 2000 && One(v1, "b").Strength == 2000 && One(v1, "c").Strength == 300, "a camp's strength is that of all of ours in it, also of those the task doesn't have; a lord alone has his own");
            Is(One(v1, "a").Near == 900 && One(v1, "a").NearLords == 1 && One(v1, "c").Near == 900, "within a day's march it counts the enemy in sight: not one who is hidden, nor one too far away (" + One(v1, "a").Near + ", " + One(v1, "c").Near + ")");
            Is(One(v1, "d").Prisoner && !One(v1, "d").Leads && One(v1, "d").Name == "Dain" && One(v1, "c").Party == "c_party_1", "a prisoner is one, with his name");
            Is(string.Join(",", v1.Places.Select(p => p.Id)) == "prize,keep,near" && v1.Places[0].BesiegedByUs && !v1.Places[0].Ours && v1.Places[1].Ours, "its area: the card's places and the castles and towns within 45 of one ("
               + string.Join(",", v1.Places.Select(p => p.Id)) + ")");
            Is(v1.Hosts.Count == 0, "one enemy lord is no host");

            // the limit counts three hours running
            Snapshot Strong(double h) => Hour(h, a, b2, helper, c1, Party("foe", "orcs", 110, 130, 1600));
            FrontView v = v1;
            var rings = new List<string>();
            for (int i = 1; i <= 5; i++)
            {
                FrontView n = Read(Strong(10 + i), card, v);
                rings.Add(string.Join("+", FrontWakes.Of(n, v, null, card).Where(x => x.Danger).Select(x => x.Kind + " " + x.Lord)));
                v = n;
            }
            Is(string.Join(";", rings) == ";;limit a;;", "a camp's danger rings in the third hour its limit is reached, and only then; a lord riding by himself has none (" + string.Join(";", rings) + ")");
            // three hours of a fight he began, with a second enemy a day away
            v = null;
            rings.Clear();
            for (int i = 0; i < 4; i++)
            {
                Snapshot s = Hour(40 + i, Party("c", "us", 118, 100, 300, battle: true), Party("prey", "orcs", 118, 101, 100, battle: true), foe);
                var row = new BattleRow { Key = "hunt", Kind = "field" };
                row.Attackers.Parties.Add("c_party_1");
                row.Defenders.Parties.Add("prey_party_1");
                s.Battles.Add(row);
                FrontView n = Read(s, card, v);
                rings.Add(string.Join("+", FrontWakes.Of(n, v, null, card).Select(x => x.Kind + (x.Danger ? "!" : "") + " " + x.Lord)));
                v = n;
            }
            Is(string.Join(";", rings) == ";;limit! c;", "in a fight of his the limit counts for him too (" + string.Join(";", rings) + ")");

            // a host: five lords close together
            PartyRow[] host = Enumerable.Range(0, 5).Select(i => Party("h" + i, "orcs", 100 + i, 135, 400)).ToArray();
            FrontView h1 = Read(Hour(20, host.Concat(new[] { a, c1 }).ToArray()), card, v1), h2 = Read(Hour(21, host.Skip(1).Concat(new[] { Party("h9", "orcs", 101, 134, 500), a, c1 }).ToArray()), card, h1);
            Is(h1.Hosts.Count == 1 && h1.Hosts[0].Lords.Count == 5 && h1.Hosts[0].Place == "near" && h1.Hosts[0].Strength == 2000 && h2.Hosts.Count == 1 && h2.Hosts[0].Id == h1.Hosts[0].Id, "five lords together are a host, and it stays the same one when one leaves and another comes");
            Is(Read(Hour(22, host.Skip(1).Concat(new[] { a }).ToArray()), card).Hosts.Count == 0, "four are none");

            // fights
            FrontView.Lord Battle(string campBattle, bool theyCame, PartyRow other)
            {
                var me = Party("a", "us", 100, 101, 1000, campBattle == null ? null : "prize", true);
                Snapshot s = Hour(30, me, other);
                if (campBattle != null) s.Sieges.Add(new SiegeRow { Settlement = "prize", Besieger = me.Id, BesiegerFaction = "us", CampBattle = campBattle });
                var row = new BattleRow { Key = "k", Kind = "field" };
                (theyCame ? row.Defenders : row.Attackers).Parties.Add(me.Id);
                (theyCame ? row.Attackers : row.Defenders).Parties.Add(other.Id);
                s.Battles.Add(row);
                return One(Read(s, card), "a");
            }
            PartyRow band = Party("band", "looters", 100, 102, 50);
            band.Kind = "bandit";
            Is(Battle(null, true, foe).Attacked == true && Battle(null, false, foe).Attacked == false && !Battle(null, false, foe).Small, "who came at whom in the field");
            Is(Battle("storm", false, foe).Attacked == false && Battle("outside", false, foe).Attacked == true && Battle("sally", true, foe).Attacked == true, "at a camp: a storm is ours, a relief and a sally come at us");
            Is(Battle(null, false, band).Small && !Battle(null, true, band).Small && Battle(null, true, band).Attacked == true, "a strike at bandits is a small one, their attack isn't");

            // the hour as the helper has it
            FrontReading.Follow(null);
            var agent = new RealmAgent(new AgentConfig { Realm = "us", Kind = "lieutenant", ChannelDir = Path.Combine(Path.GetTempPath(), "front-channel") });
            FrontReading.Hour(s1, agent);
            Is(FrontReading.Latest == null && FrontReading.News().Count == 0, "while no task runs nothing is read");
            FrontReading.Follow(card);
            Brain.ToolNotice("Decide on the storm of prize: now or never", "a_party_1", 10, "prize", "us");
            Brain.ToolNotice("Q gave up the chase of Foe: too fast.", "q_party_1", 10, null, "us");
            FrontReading.Hour(s1, agent);
            Brain.ToolNotice("C has not set out.", "c_party_1", 11, "keep", "us", "not_begun", "fight");
            FrontReading.Hour(Hour(11, a, b2, helper, c1, Party("foe", "orcs", 118, 100, 1600, "keep")), agent);
            List<FrontNews> news = FrontReading.News();
            string kinds = string.Join(",", news.Select(n => n.Kind));
            Is(kinds == "decision,siege,order", "two hours: what an order asked, the siege of a place it holds, and an order that didn't begin (" + kinds + ")");
            Is(news.Any(n => n.Kind == "siege" && n.Danger) && FrontReading.News().Count == 0 && FrontReading.Latest?.Hours == 11, "each is given once");
            Is(Brain.Get("us").News.Count >= 3, "and the report round finds its lines where they were");
            FrontReading.Hour(Hour(12, a), new RealmAgent(new AgentConfig { Realm = "us", Kind = "realm", ChannelDir = Path.Combine(Path.GetTempPath(), "front-other") }));
            Is(FrontReading.Latest?.Hours == 11, "another agent's hour isn't the task's");
            var changed = new FrontCard { Take = { "prize" }, Hold = { "keep" }, Lords = { "a" }, Since = 0 };
            FrontReading.Follow(changed);
            changed.Lords.Add("x");
            FrontReading.Hour(Hour(12, a), agent);
            Is(FrontReading.Latest?.Lords.Count == 1 && FrontReading.News().All(n => n.Kind == "siege" && !n.Danger), "a changed card goes on from the hour before, with the card as it was when it was said");
            // the hour's own step of the helper calls it, for the agent who serves that realm
            RealmAgent serving = Agents.Serving("us");
            string kind = serving?.Config.Kind;
            if (serving != null)
            {
                serving.Config.Kind = "lieutenant";
                try { Brain.Decide(Hour(13, a)); }
                finally { serving.Config.Kind = kind; }
                Is(FrontReading.Latest?.Hours == 13, "the helper reads it with each hour it decides");
            }
            FrontReading.Follow(null);
            Is(FrontReading.Latest == null, "and a task that ended is read no more");
        }
    }

    /// <summary>The game's speed for a danger of a front, on the game's own type. Each line it returns is a check: "+" or "-", then its words.</summary>
    internal sealed class FrontPaceBench : MarshalByRefObject
    {
        private readonly List<string> _lines = new List<string>();

        public string[] Run()
        {
            InstalledGame.Find();
            try
            {
                Speeds();
                Frames();
            }
            catch (Exception e) { Is(false, "could not be tried on the game's own types: " + e.ToString().Replace("\r\n", " | ")); }
            return _lines.ToArray();
        }

        private void Is(bool ok, string what) => _lines.Add((ok ? "+" : "-") + "the game's speed for a danger: " + what);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void Speeds()
        {
            Mode? Go(FrontPace.State st, Mode m, bool waits, int n) => FrontPace.Next(st, m, waits, n);
            var s = new FrontPace.State();
            Is(Go(s, Mode.StoppableFastForward, false, 0) == null, "none waits: nothing changes");
            Is(Go(s, Mode.StoppableFastForward, true, 1) == Mode.StoppablePlay && Go(s, Mode.StoppablePlay, true, 1) == null, "a danger slows it to normal, once");
            Is(Go(s, Mode.StoppablePlay, false, 1) == Mode.StoppableFastForward && Go(s, Mode.StoppableFastForward, false, 1) == null, "the answer is there: as fast as before");
            s = new FrontPace.State();
            Is(Go(s, Mode.UnstoppableFastForward, true, 1) == Mode.UnstoppablePlay && Go(s, Mode.UnstoppablePlay, false, 1) == Mode.UnstoppableFastForward, "and the same for the speed nothing stops");
            s = new FrontPace.State();
            Go(s, Mode.StoppableFastForward, true, 1);
            Go(s, Mode.StoppablePlay, true, 1);
            Is(Go(s, Mode.StoppableFastForward, true, 1) == null && Go(s, Mode.StoppableFastForward, true, 1) == null, "sped up again by me: it stays so for this danger");
            Is(Go(s, Mode.StoppableFastForward, false, 1) == null, "and nothing is given back after it");
            Is(Go(s, Mode.StoppableFastForward, true, 2) == Mode.StoppablePlay, "the next danger slows it again");
            s = new FrontPace.State();
            Go(s, Mode.StoppableFastForward, true, 1);
            Is(Go(s, Mode.StoppablePlay, true, 2) == null && Go(s, Mode.StoppableFastForward, true, 2) == null, "sped up during a second danger that followed at once: that is my key too");
            s = new FrontPace.State();
            Go(s, Mode.StoppableFastForward, true, 1);
            Is(Go(s, Mode.Stop, true, 1) == null && Go(s, Mode.StoppablePlay, true, 1) == null && Go(s, Mode.StoppablePlay, false, 1) == Mode.StoppableFastForward, "slowed, paused, and back at the speed the danger had set: the slowing goes on, and the answer gives fast back");
            s = new FrontPace.State();
            Go(s, Mode.StoppableFastForward, true, 1);
            Is(Go(s, Mode.Stop, true, 1) == null && Go(s, Mode.Stop, false, 1) == null && Go(s, Mode.StoppablePlay, false, 1) == Mode.StoppableFastForward, "the same when the answer comes while it stands");
            s = new FrontPace.State();
            Go(s, Mode.StoppableFastForward, true, 1);
            Go(s, Mode.Stop, true, 1);
            Is(Go(s, Mode.StoppableFastForward, true, 1) == null && Go(s, Mode.StoppableFastForward, false, 1) == null, "slowed, paused, and I press fast: mine");
            s = new FrontPace.State();
            Go(s, Mode.StoppableFastForward, false, 0);
            Is(Go(s, Mode.Stop, true, 1) == null && Go(s, Mode.StoppableFastForward, true, 1) == Mode.StoppablePlay, "fast before, and the danger begins while the game stands: back at fast it is slowed, for I pressed no other speed");
            s = new FrontPace.State();
            Go(s, Mode.StoppablePlay, false, 0);
            Is(Go(s, Mode.Stop, true, 1) == null && Go(s, Mode.StoppableFastForward, true, 1) == null, "at normal speed before, and fast after the pause: mine");
            s = new FrontPace.State();
            Is(Go(s, Mode.Stop, true, 1) == null && Go(s, Mode.StoppableFastForward, true, 1) == null && Go(s, Mode.StoppableFastForward, true, 1) == null, "the game stands as the danger begins and I press fast: that is my key");
            s = new FrontPace.State();
            Is(Go(s, Mode.StoppablePlay, true, 1) == null && Go(s, Mode.StoppableFastForward, true, 1) == null, "at normal speed as it begins, and I press fast: mine as well");
            Is(Go(s, Mode.StoppableFastForward, true, 2) == Mode.StoppablePlay, "for that danger alone: the next one slows it");
            s = new FrontPace.State();
            Is(Go(s, Mode.FastForwardStop, true, 1) == null && Go(s, Mode.StoppablePlay, true, 1) == null, "standing and normal speed stay as they are");
            var waits = new FrontPace.State();
            Is(Go(waits, Mode.UnstoppableFastForwardForPartyWaitTime, true, 1) == Mode.UnstoppablePlay && Go(waits, Mode.UnstoppablePlay, false, 1) == Mode.UnstoppableFastForwardForPartyWaitTime, "the fast speed for a wait is slowed too, and given back as it was");
            Is(Go(s, Mode.StoppablePlay, false, 1) == null, "and what wasn't slowed isn't sped up");
            FrontPace.On = false;
            Is(Go(new FrontPace.State(), Mode.StoppableFastForward, true, 1) == null, "switched off, a danger slows nothing");
            FrontPace.On = true;
        }

        /// <summary>What a frame does to a bare campaign's clock.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void Frames()
        {
            var campaign = (Campaign)FormatterServices.GetUninitializedObject(typeof(Campaign));
            const BindingFlags any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            FieldInfo Field(Type t, string name) => t.GetField(name, any) ?? t.GetField("<" + name + ">k__BackingField", any);
            FrontPace.Frame(true, 1);   // no game at all
            Field(typeof(Campaign), "Current").SetValue(null, campaign);
            // a danger that begins while the window is open: nothing is read until it is closed, and what it gives back is slowed then
            campaign.TimeControlMode = Mode.Stop;
            campaign.SetTimeControlModeLock(true);
            FrontPace.Frame(true, 1);
            campaign.SetTimeControlModeLock(false);
            campaign.TimeControlMode = Mode.StoppableFastForward;
            FrontPace.Frame(true, 1);
            Is(campaign.TimeControlMode == Mode.StoppablePlay, "a danger begins while my lieutenant's window is open: the speed the window gives back is slowed");
            FrontPace.Frame(false, 1);
            campaign.TimeControlMode = Mode.StoppableFastForward;
            FrontPace.Frame(false, 0);
            bool left = campaign.TimeControlMode == Mode.StoppableFastForward;
            FrontPace.Frame(true, 1);
            Is(left && campaign.TimeControlMode == Mode.StoppablePlay && !campaign.TimeControlModeLock, "a frame slows the campaign's clock and never locks it");
            campaign.TimeControlMode = Mode.Stop;
            campaign.SetTimeControlModeLock(true);
            FrontPace.Frame(false, 1);
            campaign.SetTimeControlModeLock(false);
            campaign.TimeControlMode = Mode.StoppablePlay;
            FrontPace.Frame(false, 1);
            Is(campaign.TimeControlMode == Mode.StoppableFastForward, "locked by my lieutenant's window, nothing is lost: once it is closed the game goes on as fast as before");
        }
    }
}
