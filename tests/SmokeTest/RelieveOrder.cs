using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using BannerlordAgents;
using BannerlordAgents.Tools;
using Newtonsoft.Json.Linq;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// The unit order-relieve (ontology/units.yaml): the relieve order as the module runs it. Written from the unit's entries alone, without seeing the order's file; each check
        /// begins with the id of the entry it tests. The order runs on a made-up world through Runner, with the game's thread replaced by catchers. What a message must tell is looked
        /// for by its numbers and its fact, never by its wording.
        /// </summary>
        private static void RelieveOrderTests(string root)
        {
            var moveSink = Runner.MoveSink;
            var releaseSink = Runner.ReleaseSink;
            var thenSink = Runner.ThenSink;
            double danger = Library.DangerHours.Default;
            Library.DangerHours.Default = 3;   // as the orders run in the game
            try
            {
                Brain.Reset("smoketest-relieve", double.NaN, new List<AgentConfig> { AgentConfig.FromSettings("orcs", Path.Combine(root, "relieve_orcs"), "live", "all") }, null);
                Runner.Reset();
                new ReliefBench().Run();
            }
            finally
            {
                Runner.Reset();
                Runner.MoveSink = moveSink;
                Runner.ReleaseSink = releaseSink;
                Runner.ThenSink = thenSink;
                Library.DangerHours.Default = danger;
            }
        }

        /// <summary>One siege of Orc Castle after another, an hour at a time, and what the relief did and what the agent was told.</summary>
        private sealed class ReliefBench
        {
            private readonly List<KeyValuePair<int, Move>> _moves = new List<KeyValuePair<int, Move>>();
            private readonly List<int> _released = new List<int>();
            private readonly List<KeyValuePair<int, JObject>> _thens = new List<KeyValuePair<int, JObject>>();
            private double _hour = 160000;
            private int _id = 7700, _read;

            // the world as it stands: who is there, and how the castle is
            private List<PartyRow> _parties;
            private bool _besieged, _fallen;
            private string _leader;
            private double _garrison;

            private static PartyRow Lord(string id, string name, string faction, float x, float y, float strength) => new PartyRow
            {
                Id = "p_" + id, Leader = "lord_" + id, Name = name, Faction = faction, Kind = "lord", Men = (int)(strength * 0.7f), SizeLimit = 2000, Strength = strength, Speed = 4, FoodDays = 20, X = x, Y = y,
                Doing = "Hold", Spottable = true
            };

            /// <summary>A camp of two lords, 1,013 together; inside, the garrison's 600 and Muzgash's 307; the relief a third of a day's ride away.</summary>
            private PartyRow Siege(float relief, float camp = 1013, float inside = 307)
            {
                foreach (ToolInstance t in Runner.All()) Runner.Ended(t.Id, "test over");
                _hour += 200;   // long after the last siege, so nothing of it is remembered as near
                _besieged = true;
                _leader = "p_sieger";
                _fallen = false;
                _garrison = inside > 0 ? 600 : 0;
                PartyRow a = Lord("sieger", "Elladan", "player_k", 101, 102, camp - 393), b = Lord("sieger2", "Elrohir", "player_k", 101, 101, 393), r = Lord("rel", "Grishnakh", "orcs", 125, 100, relief);
                a.Besieging = b.Besieging = "castle_orc";
                a.Doing = b.Doing = "BesiegeSettlement";
                _parties = new List<PartyRow> { a, b, r };
                if (inside > 0)
                {
                    PartyRow m = Lord("in", "Muzgash", "orcs", 100, 100, inside);
                    m.InSettlement = "castle_orc";
                    _parties.Add(m);
                }
                return r;
            }

            private void NoSiege()
            {
                _besieged = false;
                _parties.RemoveAll(p => p.Besieging != null);
            }

            private void Look()
            {
                Snapshot s = ToolWorld(_hour, _parties.ToArray());
                s.Campaign = "smoketest-relieve";
                SettlementRow c = s.SettlementById["castle_orc"];
                c.GarrisonStrength = (float)_garrison;
                if (_besieged) { c.BesiegedBy = "player_k"; c.Besieger = _leader; }
                if (_fallen) c.Faction = "player_k";
                Diag.Hours = _hour;
                Brain.Decide(s);   // the hour's orders, as the game runs them; its reports are not needed here, and would take most of the time
            }

            private void Hours(int n) { for (; n > 0; n--) { _hour++; Look(); } }

            /// <summary>The order given to a lord this hour; what came before is forgotten.</summary>
            private int Order(PartyRow lord, double? strikeAt = null, double? waitHours = null, bool next = false)
            {
                Look();
                Told();
                _moves.Clear();
                _released.Clear();
                _thens.Clear();
                var o = new ToolOrder { Tool = "relieve", Lord = lord.Leader, LordName = lord.Name, Party = lord.Id, At = "castle_orc" };
                if (strikeAt != null) o.Settings["strike_at"] = strikeAt.Value;
                if (waitHours != null) o.Settings["wait_hours"] = waitHours.Value;
                if (next) o.Then = JObject.Parse("{\"do\":\"goto\",\"at\":\"castle_two\"}");
                Runner.Start(++_id, o);
                return _id;
            }

            /// <summary>What the orders told the agent since the last look.</summary>
            private string Told()
            {
                Files.FlushAll();
                string all = ReadIf(Path.Combine(Brain.Dir, "notices.jsonl"));
                string fresh = all.Length > _read ? all.Substring(_read) : "";
                _read = all.Length;
                return string.Join(" / ", fresh.Split('\n').Where(l => l.Trim().Length > 0).Select(JObject.Parse).Where(j => (string)j["kind"] == "tool").Select(j => (string)j["text"]));
            }

            private bool Strikes(int id) => _moves.Any(m => m.Key == id && m.Value.Verb == "engage" && (m.Value.Party == "p_sieger" || m.Value.Party == "p_sieger2"));
            private bool StrikesNow(int id, string whom) => _moves.LastOrDefault(m => m.Key == id).Value is Move last && last.Verb == "engage" && last.Party == whom;
            private bool Stays(int id) => _moves.Where(m => m.Key == id).All(m => m.Value.Verb == "hold") && !_released.Contains(id);
            private string Did(int id) => string.Join(", ", _moves.Where(m => m.Key == id).Select(m => m.Value.Verb + " " + (m.Value.Party ?? m.Value.Place))) + (_released.Contains(id) ? ", let go" : "");
            /// <summary>His order is over and no other starts: he goes on guard at a holding of ours that isn't the one he came for, and is never handed back to the game (relieve.afterwards).</summary>
            private bool Guards(int id) => _thens.Count(t => t.Key == id) == 1 && OnGuard(_thens, id) && !_released.Contains(id);
            private bool NextStarts(int id) => _thens.Count(t => t.Key == id) == 1 && (string)_thens.First(t => t.Key == id).Value["do"] == "goto" && !_released.Contains(id);
            private string Then(int id) => string.Join("; ", _thens.Where(t => t.Key == id).Select(t => t.Value.ToString(Newtonsoft.Json.Formatting.None)).DefaultIfEmpty("nothing"));
            private static bool Over(int id) => !Runner.All().Any(t => t.Id == id && !t.Finished);

            internal static List<double> Numbers(string text) => Regex.Matches(text, @"(?<![\w.])\d{1,3}(,\d{3})+(\.\d+)?|(?<![\w.])\d+(\.\d+)?").Cast<Match>().Select(m => double.Parse(m.Value.Replace(",", ""), CultureInfo.InvariantCulture)).ToList();
            internal static bool Has(string text, double number, double give = 1) => Numbers(text).Any(n => Math.Abs(n - number) <= give);
            internal static bool Share(string text, double share) => Has(text, share * 100) || Has(text, share, 0.011);
            private static bool Matches(string text, string pattern) => Regex.IsMatch(text, pattern, RegexOptions.IgnoreCase);
            private static bool SaysWeak(string text) => Matches(text, "weak|not (yet )?strong|too few|not enough");
            private static bool SaysStrikes(string text) => Matches(text, "strik|attack") && !SaysWeak(text);
            private static bool SaysFallen(string text) => Matches(text, @"\b(fall|falls|fell|fallen|lost|taken|captured)\b");
            private static bool SaysNone(string text) => Matches(text, @"\b(no|not|nobody|none|never)\b|n't");
            private static bool SaysSiegeOver(string text) => Matches(text, "sieg") && !SaysFallen(text);

            public void Run()
            {
                Runner.MoveSink = (id, m) => _moves.Add(new KeyValuePair<int, Move>(id, m));
                Runner.ReleaseSink = (id, why) => _released.Add(id);
                Runner.ThenSink = (id, then) => _thens.Add(new KeyValuePair<int, JObject>(id, then));

                // the order as the agent reads it
                ToolDef def = Library.Get("relieve");
                Check(def != null && def.Problems.Count == 0, "order-relieve: the order is in the library and passes its checks (" + (def == null ? "none" : string.Join("; ", def.Problems)) + ")");
                if (def == null) return;
                // the agents write these names in their orders
                string settings = string.Join("; ", def.Settings.Values.Select(s => s.Name + " " + s.Default + " (" + s.Min + " to " + s.Max + ")"));
                bool Setting(string name, double value, double min, double max) => def.Settings.TryGetValue(name, out SettingDef s) && s.Name == name && s.Default == value && s.Min == min && s.Max == max;
                Check(Setting("strike_at", 1, 0.3, 4), "relieve.strike-at: the setting strike_at is 1 times, from 0.3 to 4 (" + settings + ")");
                Check(Setting("wait_hours", 72, 6, 240), "relieve.wait-hours: the setting wait_hours is 72 hours, from 6 to 240");
                Check(def.At == "own_fort", "relieve.where: the order takes only a castle or town of our own realm (" + def.At + ")");
                string about = def.About ?? "";
                Check(Matches(about, "outside the walls|in the field|open field") && Matches(about, "whole|all (of )?the|every") && Matches(about, "leave|withdraw|break off|retreat|get out|no way back"),
                      "relieve.told-beforehand: one battle outside the walls against the whole camp, which nobody can leave (" + about + ")");
                Check(Has(about, 1.5, 0) && Matches(about, "garrison") && Matches(about, "militia"), "relieve.told-beforehand: when the garrison and the lords inside come out, and that the militia never do");
                Check(Matches(about, "storm"), "relieve.told-beforehand: what comes of a relief that arrives during a storm");

                Strikes();
                Sides();
                Waits();
                Ends();
                NoSiegeYet();
                NewLeader();
            }

            private void Strikes()
            {
                // the entry's example, in its own numbers
                Siege(700, 1000, 300);
                int id = Order(_parties[2]);
                string told = Told();
                Check(Strikes(id), "relieve.strikes: 700 outside, 900 inside, 1,000 in the camp: he strikes at once (" + Did(id) + ")");
                Check(SaysStrikes(told), "relieve.first-word: and the agent is told at once that he strikes (" + told + ")");
                Siege(400, 1000, 300);
                id = Order(_parties[2]);
                told = Told();
                Check(!Strikes(id) && Stays(id), "relieve.strikes: 400 outside: those inside wouldn't come out, so he waits (" + Did(id) + ")");
                Check(SaysWeak(told) && Has(told, 400), "relieve.first-word: and the agent is told at once that he is too weak, counting his 400 alone (" + told + ")");

                // the numbers told, with one more enemy lord at the camp, so that the camp isn't all of their side
                PartyRow r = Siege(1113);
                _parties.Add(Lord("help", "Halbarad", "player_k", 103, 103, 211));
                id = Order(r);
                told = Told();
                Check(Strikes(id) && Has(told, 2020) && Has(told, 1113) && Has(told, 1013) && Share(told, 1224.0 / 2020),
                      "relieve.told-numbers: striking: our side's 2,020, his own 1,113, the camp's 1,013, and their 1,224 as 61% of ours (" + told + ")");
                // every enemy at the camp counts for whether the defenders come out, besieging or not (game.defenders-come-out): 713 and 907 are not 1.5 times 1,224
                r = Siege(713);
                _parties.Add(Lord("help", "Halbarad", "player_k", 103, 103, 211));
                id = Order(r);
                told = Told();
                Check(!Strikes(id) && Stays(id) && SaysWeak(told) && Has(told, 713) && Has(told, 1013) && !Has(told, 1620) && Share(told, 1224.0 / 713),
                      "relieve.our-side: 713 outside, 907 inside, a camp of 1,013 and another enemy of 211 beside it: the defenders stay in, so he waits, and is told too weak with his 713 (" + Did(id) + "; " + told + ")");
                r = Siege(413);
                _parties.Add(Lord("help", "Halbarad", "player_k", 103, 103, 211));
                id = Order(r);
                told = Told();
                Check(!Strikes(id) && Has(told, 413) && Has(told, 1013) && Share(told, 1224.0 / 413), "relieve.told-numbers: too weak: our side's and his own 413, the camp's 1,013, and their 1,224 as 296% of ours (" + told + ")");

                // how many times their side ours must be: 1,620 against 1,013 is 1.6 times
                foreach (var (at, own, strikes) in new[] { (1.5, 713f, true), (1.7, 713f, false), (4.0, 713f, false), (0.45, 413f, false), (0.35, 413f, true) })
                {
                    id = Order(Siege(own), strikeAt: at);
                    Check(Strikes(id) == strikes, "relieve.strike-at: set to " + at.ToString(CultureInfo.InvariantCulture) + " times, with " + (own > 500 ? "1,620" : "413") + " against 1,013 he " + (strikes ? "strikes" : "waits") + " (" + Did(id) + ")");
                }
                id = Order(Siege(1013, 1013, 0));
                Check(Strikes(id), "relieve.strike-at: just as strong as their side is strong enough");

                // once set out, worse odds don't turn him back, whatever joins the camp
                r = Siege(713);
                id = Order(r);
                bool set = Strikes(id);
                _moves.Clear();
                Hours(1);
                _parties[0].Strength = 5000;
                _parties.Add(Lord("host", "Theoden", "player_k", 102, 103, 3000));
                Hours(3);
                r.X = 112;   // on his way
                Hours(3);
                Check(set && !Over(id) && _moves.Where(m => m.Key == id).All(m => m.Value.Verb == "engage") && !_released.Contains(id), "relieve.no-turning-back: with 8,000 against him he rides on (" + Did(id) + ")");
                Told();
                NoSiege();
                Hours(1);
                Check(Over(id), "relieve.no-turning-back: only the siege's end, or the place's loss, ends the attack");
            }

            private void Sides()
            {
                // another of our lords, sent against the same camp or not, near or far; nobody inside comes out (100 there)
                foreach (var (sent, x, strikes, what) in new[] { (true, 116f, true, "sent against the same camp and beside him counts"), (true, 700f, false, "sent against it but days away doesn't"), (false, 116f, false, "beside him but not sent against it doesn't") })
                {
                    PartyRow r = Siege(607, inside: 0), other = Lord("other", "Radbug", "orcs", x, 101, 611);
                    r.X = 115;   // well within the hours in which the order counts who can join a fight
                    _parties.Add(other);
                    int first = sent ? Order(other) : 0;
                    bool alone = !Strikes(first);
                    int id = Order(r);
                    Hours(1);   // at his first look he counts only a lord who is already on his way (ReliefTogetherUnit)
                    Check(alone && Strikes(id) == strikes, "relieve.our-side: 607 against 1,013: a lord of ours with 611 " + what + " (" + Did(id) + ")");
                    if (!strikes) continue;
                    string told = Told();
                    Check(Has(told, 1218) && Has(told, 607), "relieve.told-numbers: our side is both lords' 1,218, his own 607 (" + told + ")");
                    Check(Strikes(first), "relieve.strikes: and the lord who waited alone strikes with him within the hour (" + Did(first) + ")");
                }

                // the same two side by side half a day's ride away: they get there together, so each counts for the other
                PartyRow far = Siege(607, inside: 0), beside = Lord("other", "Radbug", "orcs", 151, 101, 611);
                far.X = 150;
                _parties.Add(beside);
                Order(beside);
                int together = Order(far);
                Hours(1);
                string heard = Told();
                Hours(2);
                Check(Strikes(together), "relieve.our-side: 607 and 611 side by side half a day's ride from a camp of 1,013: they strike together (" + Did(together) + "; " + heard + ")");

                // two lords, neither of whom brings the defenders out alone: 413 + 411 + 907 is more than 1.5 times the camp's 1,013
                PartyRow one = Siege(413), two = Lord("other", "Radbug", "orcs", 126, 101, 411);
                _parties.Add(two);
                Order(two);
                int both = Order(one);
                Hours(1);
                string words = Told();
                Check(Strikes(both) && Has(words, 1731), "relieve.our-side: 413 and 411 outside and 907 inside: together they bring the defenders out, 1,731 in all (" + Did(both) + "; " + words + ")");

                // their side: another enemy near the camp counts, one days away doesn't
                foreach (var (x, strikes) in new[] { (104f, false), (700f, true) })
                {
                    PartyRow r = Siege(713);
                    _parties.Add(Lord("help", "Halbarad", "player_k", x, 103, 809));
                    int id = Order(r);
                    Check(Strikes(id) == strikes, "relieve.their-side: 1,620 against a camp of 1,013 and an enemy of 809 " + (strikes ? "days away: he strikes" : "who can reach the battle: he waits") + " (" + Did(id) + ")");
                }
                PartyRow last = Siege(713);
                _parties[1].Strength = 1400;   // the camp's second lord alone makes it too strong
                int whole = Order(last);
                Check(!Strikes(whole), "relieve.their-side: the whole camp counts, not its leader alone (" + Did(whole) + ")");
            }

            private void Waits()
            {
                PartyRow r = Siege(413);
                int id = Order(r);
                Told();
                Hours(30);
                Check(Stays(id) && !Over(id), "relieve.waits-in-place: too weak, he stays where he is for a day and more (" + Did(id) + ")");
                Told();
                r.Strength = 713;
                Hours(1);
                Check(Strikes(id), "relieve.strikes: as soon as our side is strong enough, he attacks (" + Did(id) + ")");
                string word = Told();
                Check(SaysStrikes(word), "relieve.told-when-striking: and the agent is told, though he had to wait first (" + word + ")");
                Check(Has(word, 1620) && Has(word, 713) && Has(word, 1013) && Share(word, 1013.0 / 1620), "relieve.told-numbers: with the four numbers as they are now: 1,620, 713, 1,013 and 63%");

                // the full time without enough strength
                id = Order(Siege(413));
                Told();
                Hours(71);
                bool before = Over(id);
                string early = Told();
                Hours(2);
                string told = Told();
                Check(!before && Over(id) && Numbers(told).Any(n => n >= 72 && n <= 73), "relieve.gives-up: after 72 hours too weak the order ends, and the agent is told how long he waited (" + (before ? "ended early: " + early : told) + ")");
                Check(Guards(id), "relieve.afterwards: having given up, he goes on guard (" + Did(id) + "; then " + Then(id) + ")");
                id = Order(Siege(413), waitHours: 10);
                Told();
                Hours(9);
                before = Over(id);
                Hours(2);
                told = Told();
                Check(!before && Over(id) && Numbers(told).Any(n => n >= 10 && n <= 11), "relieve.wait-hours: set to 10, he gives up after 10 (" + told + ")");
                id = Order(Siege(413), waitHours: 10, next: true);
                Hours(12);
                Check(Guards(id), "relieve.afterwards: having given up, he goes on guard, and the next order he carries doesn't start (then " + Then(id) + ")");
            }

            private void Ends()
            {
                foreach (bool attacking in new[] { true, false }) foreach (bool fallen in new[] { true, false }) foreach (bool next in new[] { true, false })
                {
                    int id = Order(Siege(attacking ? 713 : 413), next: next);
                    Hours(3);
                    bool asMeant = Strikes(id) == attacking && !Over(id);
                    Told();
                    _moves.Clear();
                    // a fallen place is besieged no more either: which of the two it was must be told
                    NoSiege();
                    _fallen = fallen;
                    Hours(1);
                    string told = Told(), when = attacking ? "while he attacks" : "while he waits";
                    Check(asMeant && Over(id) && (fallen ? SaysFallen(told) : SaysSiegeOver(told)), "relieve.ends: " + when + (fallen ? " the place falls" : " the siege is lifted") + ": the order ends, and the agent is told so (" + told + ")");
                    if (next && !fallen) Check(NextStarts(id), "relieve.afterwards: " + when + " the siege is lifted, then his next order starts (then " + Then(id) + ")");
                    else Check(Guards(id) && !(fallen && OnGuard(_thens, id, "castle_orc")), "relieve.afterwards: " + when + (fallen ? " the place falls" : " the siege is lifted") + (next ? ": the next order he carries doesn't start, he goes on guard" : ", and he has no next order: he goes on guard") + " (then " + Then(id) + ")");
                }
            }

            private void NoSiegeYet()
            {
                PartyRow r = Siege(713);
                List<PartyRow> camp = _parties.Where(p => p.Besieging != null).ToList();
                NoSiege();
                int id = Order(r);
                string told = Told();
                Check(!Over(id) && Matches(told, "sieg") && SaysNone(told) && !SaysFallen(told), "relieve.no-siege-yet: with no siege there, the agent is told so at once (" + told + ")");
                Hours(5);
                Check(Stays(id) && !Over(id), "relieve.no-siege-yet: and he waits for one where he is (" + Did(id) + ")");
                _besieged = true;
                _parties.InsertRange(0, camp);
                Told();
                Hours(1);
                Check(Strikes(id), "relieve.no-siege-yet: once the siege begins and our side is strong enough, he strikes (" + Did(id) + ")");
                told = Told();
                Check(SaysStrikes(told), "relieve.told-when-striking: and the agent is told, though he had to wait for the siege first (" + told + ")");

                // the siege begins 7 hours after the order, and he is too weak: his 10 hours for enough strength begin with it
                r = Siege(413);
                camp = _parties.Where(p => p.Besieging != null).ToList();
                NoSiege();
                id = Order(r, waitHours: 10);
                Hours(7);
                bool waited = !Over(id);
                _besieged = true;
                _parties.InsertRange(0, camp);
                Hours(9);
                waited &= !Over(id);
                Hours(3);
                Check(waited && Over(id) && Stays(id), "relieve.wait-starts-again: a siege that begins 7 hours after the order gives him 10 hours more to grow strong enough, then he gives up" + (waited ? "" : " (ended early)"));

                foreach (bool next in new[] { false, true })
                {
                    r = Siege(713);
                    NoSiege();
                    id = Order(r, next: next);
                    Told();
                    Hours(71);
                    bool before = Over(id);
                    Told();
                    Hours(2);
                    told = Told();
                    Check(!before && Over(id), "relieve.no-siege-yet: he waits for a siege no longer than the full 72 hours" + (before ? " (ended early)" : ""));
                    Check(Matches(told, "sieg") && SaysNone(told) && !SaysFallen(told), "relieve.no-siege-came: and the agent is told that none came (" + told + ")");
                    Check(next ? NextStarts(id) : Guards(id), "relieve.afterwards: no siege ever came: " + (next ? "his next order starts" : "with no next order he goes on guard") + " (then " + Then(id) + ")");
                }
                r = Siege(713);
                NoSiege();
                id = Order(r, waitHours: 10);
                Hours(12);
                Check(Over(id), "relieve.no-siege-yet: with wait_hours 10, he waits no longer than that for a siege either");
                r = Siege(713);
                NoSiege();
                id = Order(r);
                Told();
                _fallen = true;
                Hours(1);
                told = Told();
                Check(Over(id) && SaysFallen(told), "relieve.ends: the place falls while he waits for a siege: the order ends, and the agent is told so (" + told + ")");
            }

            private void NewLeader()
            {
                // the camp's other lord takes it over, the first one gone or still there; then a far stronger one, who doesn't turn him back
                foreach (var (gone, whom, what) in new[] { (true, "p_sieger2", "its leader leaves and the other lord leads it"), (false, "p_sieger2", "the other lord leads it and the first one stays"), (false, "p_host", "a lord of 3,000 comes and leads it") })
                {
                    int id = Order(Siege(713));
                    bool first = StrikesNow(id, "p_sieger");
                    Hours(1);
                    if (gone) _parties.RemoveAll(p => p.Id == "p_sieger");
                    if (whom == "p_host")
                    {
                        PartyRow host = Lord("host", "Theoden", "player_k", 102, 103, 3000);
                        host.Besieging = "castle_orc";
                        host.Doing = "BesiegeSettlement";
                        _parties.Add(host);
                    }
                    _leader = whom;
                    Hours(2);
                    Check(first && StrikesNow(id, whom) && !Over(id) && !_released.Contains(id), "relieve.new-camp-leader: while he attacks, " + what + ": he turns on the new leader (" + Did(id) + ")");
                }
            }
        }
    }
}
