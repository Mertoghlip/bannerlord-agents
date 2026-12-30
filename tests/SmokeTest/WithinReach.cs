using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using BannerlordAgents;
using BannerlordAgents.Common;
using BannerlordAgents.Tools;
using Newtonsoft.Json.Linq;

namespace SmokeTest
{
    /// <summary>
    /// Dec 30, 2026: who counts as within reach of a place, beyond the plain cases: enemies out of sight who have joined or left armies since, those last seen where they don't count, our lords
    /// who aren't coming any more, and what a load brings back (orders.reach-who, .reach-seen, .reach-ours, .sightings-kept, reports.host).
    /// </summary>
    internal static partial class Program
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void WithinReachChecks()
        {
            const double hour = 901000;
            PartyRow Man(string id, string side, float x, float y = 100, float strength = 800) => new PartyRow { Id = "p_" + id, Leader = "lord_" + id, Name = id, Faction = side, Kind = "lord", Men = 600, Strength = strength, Speed = 4, X = x, Y = y, Doing = "Hold", Spottable = true };
            ViewParty Seen(PartyRow r, double ago, string doing = "holding position") => new ViewParty
            {
                Id = r.Id, Lord = r.Leader, Name = r.Name, Faction = r.Faction, Relation = "enemy", Kind = "lord", Men = r.Men, Strength = r.Strength, X = r.X, Y = r.Y, SeenHours = hour - ago, Doing = doing, March = Pace.FromSpeed(4)
            };
            // a realm's picture with the enemies named here out of its sight
            Snapshot Picture(IEnumerable<PartyRow> all, params PartyRow[] unseen)
            {
                Snapshot s = ToolWorld(hour, all.ToArray());
                foreach (PartyRow r in unseen) s.WatchedSees.Remove(r.Id);
                return s;
            }
            World Of(Snapshot s, params ViewParty[] seen) => new World(s, "orcs", s.WatchedSees, seen.ToDictionary(v => v.Id));

            // eight seen one by one, who form an army nobody of ours sees
            PartyRow[] eight = Enumerable.Range(0, 8).Select(i => Man("wr" + i, "player_k", 172 + i, 112)).ToArray();
            World.Reach apart = Of(Picture(eight, eight), eight.Select(r => Seen(r, 2)).ToArray()).WithinADay("castle_men");
            ViewParty[] kept = eight.Select(r => Seen(r, 2)).ToArray();
            foreach (PartyRow r in eight) { r.ArmyLeader = "p_wr0"; r.Attached = r != eight[0]; }
            eight[0].ArmyParties = 8; eight[0].ArmyStrength = 6400;
            World.Reach joined = Of(Picture(eight, eight), kept).WithinADay("castle_men");
            Check(apart.Lords == 8 && joined.Lords == 8 && Math.Abs(apart.Strength - 6400) < 1 && Math.Abs(joined.Strength - 6400) < 1,
                  "eight enemies out of sight count the same once they have formed an army nobody of ours sees (" + apart.Lords + " with " + apart.Strength + ", then " + joined.Lords + " with " + joined.Strength + ")");
            // the army has been seen since: its lords count with it, not where they stood before
            ViewParty army = Seen(eight[0], 1); army.ArmyParties = 8; army.ArmyMen = 4800; army.Strength = 6400; army.With = eight.Skip(1).Select(r => r.Id).ToList();
            World.Reach once = Of(Picture(eight, eight), new[] { army }.Concat(kept.Skip(1)).ToArray()).WithinADay("castle_men");
            Check(once.Lords == 8 && Math.Abs(once.Strength - 6400) < 1 && once.Who.Count == 1, "an army seen since counts once, with its lords (" + once.Lords + " lords, strength " + once.Strength + ")");
            // it has broken up unseen, and one of its lords stands before us
            foreach (PartyRow r in eight) { r.ArmyLeader = null; r.Attached = false; }
            eight[0].ArmyParties = 0; eight[0].ArmyStrength = 0;
            World.Reach left = Of(Picture(eight, eight.Where(r => r != eight[3]).ToArray()), army).WithinADay("castle_men");
            Check(left.Lords == 8 && Math.Abs(left.Strength - 6400) < 1 && left.Who.Count == 2, "one who has left an army out of sight and stands in sight counts once (" + left.Lords + " lords, strength " + left.Strength + ")");

            // last seen where he doesn't count
            PartyRow far = Man("wr20", "player_k", 172, 112);
            int Count(string doing, string entrance = null, Action<Snapshot> more = null)
            {
                Snapshot s = Picture(new[] { far }, far); more?.Invoke(s);
                ViewParty v = Seen(far, 3, doing); v.Entrance = entrance;
                return Of(s, v).WithinADay("castle_men").Lords;
            }
            Check(Count("holding position") == 1 && Count("raiding Orc Village") == 1 && Count("besieging Orc Keep") == 0 && Count("fighting") == 0, "one out of sight who was last seen besieging or in a battle doesn't count, one who stood still or looted does");
            Check(Count("inside Orc Keep", "castle_two", s => s.SettlementById["castle_two"].BesiegedBy = "orcs") == 0 && Count("inside Fornost", "castle_men") == 1, "nor does one shut in by a siege; one inside the place itself counts while no camp of ours stands there");
            ViewParty edge = Seen(far, 24), late = Seen(far, 24.5);
            Check(Of(Picture(new[] { far }, far), edge).WithinADay("castle_men").Lords == 1 && Of(Picture(new[] { far }, far), late).WithinADay("castle_men").Lords == 0, "he counts until 24 hours after he was last seen");

            // in sight: a raider counts, a fighter elsewhere doesn't
            PartyRow raider = Man("wr21", "player_k", 160, 110); raider.InBattle = true; raider.Raiding = "village_men";
            PartyRow fighter = Man("wr22", "player_k", 160, 112); fighter.InBattle = true;
            Check(Of(Picture(new[] { raider })).WithinADay("castle_men").Lords == 1 && Of(Picture(new[] { fighter })).WithinADay("castle_men").Lords == 0, "in sight, one who loots a village counts, one in a battle elsewhere doesn't");
            PartyRow chased = Man("wr23", "orcs", 171), chaser = Man("wr24", "player_k", 174); chaser.Doing = "EngageParty"; chaser.TargetParty = chased.Id;
            PartyRow stands = Man("wr25", "player_k", 170);
            Check(Of(Picture(new[] { chased, chaser })).WithinADay("castle_men", 0).Lords == 1 && Of(Picture(new[] { stands })).WithinADay("castle_men", 0).Lords == 1 && Of(Picture(new[] { Man("wr26", "player_k", 174) })).WithinADay("castle_men", 0).Lords == 0,
                  "with 0 hours only those count who chase our lord there, are on their way or stand at the very place");

            // a battle at our camp that will last for days: who fights in it is there all the while, also a little way off, and also beside a camped lord who isn't in it
            foreach (float at in new[] { 169f, 165f })
            {
                PartyRow camped = Man("wr30", "orcs", at), beside = Man("wr31", "orcs", 170), one = Man("wr32", "player_k", at), two = Man("wr33", "player_k", at);
                camped.Besieging = beside.Besieging = "castle_men";
                foreach (PartyRow r in new[] { camped, one, two }) r.InBattle = true;
                Snapshot s = Picture(new[] { camped, beside, one, two });
                BattleSideRow Side(PartyRow[] rows) { var side = new BattleSideRow { Leader = rows[0].Id, Faction = rows[0].Faction, Healthy = 40000, StartHealthy = 40000, Power = 1f }; side.Parties.AddRange(rows.Select(r => r.Id)); return side; }
                s.Battles.Add(new BattleRow { Key = "long", Kind = "siege_outside", X = at, Y = 100, StartHours = hour - 1, Attackers = Side(new[] { one, two }), Defenders = Side(new[] { camped }) });
                World.Reach r2 = Of(s).WithinADay("castle_men");
                Check(r2.Lords == 2 && r2.Who.All(c => c.Eta == 0) && Math.Abs(r2.Ours - 1600) < 1, "who fights at our camp counts as there, however long that battle will last, at x " + at + " (" + r2.Lords + " lords, ours " + r2.Ours + ")");
            }
            // shut in when he was last seen, and not seen since
            PartyRow shutIn = Man("wr34", "player_k", 172, 100); shutIn.InSettlement = "castle_men";
            Snapshot then = Picture(new[] { shutIn }); then.SettlementById["castle_men"].BesiegedBy = "orcs";
            ViewParty last = Views.Party(then, shutIn, null, "enemy", null, "orcs"); last.SeenHours = hour - 2;
            Snapshot during = Picture(new[] { shutIn }, shutIn), after = Picture(new[] { shutIn }, shutIn); during.SettlementById["castle_men"].BesiegedBy = "orcs";
            Check(Of(during, last).WithinADay("castle_two", 72).Lords == 0 && Of(after, last).WithinADay("castle_two", 72).Lords == 0, "one last seen shut in by a siege doesn't count while nobody has seen him since, though the siege is over");

            // what a save keeps of it
            SightBook.Reset();
            World before = Of(Picture(eight, eight), new[] { army });
            SightBook.Note(before);
            JObject save = JObject.Parse(SightBook.KeepForSave().ToString());
            SightBook.Reset();
            int none = Of(Picture(eight, eight)).WithinADay("castle_men").Lords;
            SightBook.AtLoad(save);
            World.Reach back = Of(Picture(eight, eight)).WithinADay("castle_men");
            Check(none == 0 && back.Lords == 8 && Math.Abs(back.Strength - 6400) < 1 && back.Who[0].Eta < 24, "a load brings back who was last seen where (" + none + " without it, " + back.Lords + " lords with strength " + back.Strength + " with it)");
            ViewParty newer = Seen(eight[0], 0.5); newer.X = 60;
            Check(Of(Picture(eight, eight), newer).WithinADay("castle_orc").Who.Any(c => c.Id == "p_wr0" && c.SeenAgo < 1), "and what has been seen since goes before it");
            SightBook.Reset();

            // a host: the one with the most strength round him has too few with him
            PartyRow[] crowd = { Man("wh1", "player_k", 60, 60, 4000), Man("wh2", "player_k", 51, 60, 900), Man("wh3", "player_k", 43, 60, 400), Man("wh4", "player_k", 35, 60, 400), Man("wh5", "player_k", 35, 61, 400), Man("wh6", "player_k", 36, 60, 400) };
            List<Host> hosts = Of(Picture(crowd)).Hosts();
            Check(hosts.Count == 1 && hosts[0].Count == 5 && hosts[0].Lords.Contains("p_wh2") && !hosts[0].Lords.Contains("p_wh1"), "where the strongest has too few round him, the group beside him is a host all the same (" + string.Join("; ", hosts.Select(h => h.Count + " lords, " + h.Strength)) + ")");

            OldSiegeOrderedAnew();
            FingerprintIsNoNumber();
            ArmyBreaksUpAfterALoad();
            NewNewsOfAFollowedLord();

            // my lieutenant's starting numbers behind an order of its own making
            var own = new AgentChannel.AgentOrder { Do = "my_muster", Tool = Library.Get("hold"), Then = new JObject { ["do"] = "besiege", ["at"] = "castle_men" } };
            OrderStarts.Give(own);
            Check(own.Starts.Count == 0 && (double?)own.Then["settings"]?["pull_back"] == OrderStarts.PullBack && (double?)own.Then["settings"]?["food_home"] == OrderStarts.FoodHome, "a siege that follows on an order of my lieutenant's own making starts with my numbers too (" + own.Then.ToString(Newtonsoft.Json.Formatting.None) + ")");
        }

        /// <summary>The fingerprint of an agent's own order in a next order is no setting, also where it is digits alone or reads as a number with an e; a number in quotes still is one.</summary>
        private static void FingerprintIsNoNumber()
        {
            foreach (string hash in new[] { "482019375560", "48201937e560", "4820193755e2", "a82019375560" })
            {
                AgentChannel.AgentOrder next = AgentChannel.OrderFrom(JObject.Parse("{\"do\": \"my_loop\", \"at\": \"castle_orc\", \"tool_hash\": \"" + hash + "\", \"radius\": \"25\", \"wait\": 6}"), "lord_x", -1, "then");
                Check(next.Settings.Count == 2 && next.Settings["radius"] == 25 && next.Settings["wait"] == 6, "a next order with the fingerprint " + hash + " has its own numbers and no other (" + string.Join(", ", next.Settings.Select(kv => kv.Key + " " + kv.Value)) + ")");
            }
        }

        /// <summary>An army whose hours are over, saved in that very hour before the game had broken it up: after the load it breaks up before its leader is given his guard order, once.</summary>
        private static void ArmyBreaksUpAfterALoad()
        {
            Action<int, Move> keptMove = Runner.MoveSink; Action<int, string> keptRelease = Runner.ReleaseSink; Action<int, JObject> keptThen = Runner.ThenSink; Action<int> keptBreak = Runner.BreakSink;
            var did = new List<string>();
            Runner.MoveSink = (id, m) => { }; Runner.ReleaseSink = (id, why) => { }; Runner.ThenSink = (id, then) => did.Add("guard"); Runner.BreakSink = id => did.Add("breaks up");
            try
            {
                Runner.Reset();
                PartyRow lead = Besieger("bl1", "Azog", 900, 101, 100), other = Besieger("bl2", "Bolg", 700, 101, 100);
                lead.ArmyLeader = other.ArmyLeader = lead.Id; lead.ArmyParties = 2; other.Attached = true;
                void Hour(double h) { Diag.Hours = h; Brain.OnHour(ToolWorld(h, lead, other)); }
                Hour(904000);
                var o = new ToolOrder { Tool = "gather", Lord = lead.Leader, LordName = lead.Name, Party = lead.Id, At = "castle_orc", Realm = "orcs" };
                o.Lords.Add(other.Id); o.Settings["stand_hours"] = 5;
                Runner.Start(34910, o);
                JObject save = null;
                for (int k = 1; k <= 9 && save == null; k++) { Hour(904000 + k); if (did.Count > 0) save = JObject.Parse(Runner.Export(34910).ToString()); }
                string before = string.Join(", ", did);
                Runner.Reset(); did.Clear();
                string no = save == null ? "no save" : Runner.Resume(save, null);
                for (int k = 10; k <= 12; k++) Hour(904000 + k);
                Check(before == "breaks up, guard" && no == null && string.Join(", ", did) == before, "an army that goes home, saved before the game had broken it up: after the load it breaks up first, then its leader goes on guard, each once (before: " + before + "; " + (no ?? "taken up") + "; after: " + string.Join(", ", did) + ")");
            }
            finally { Runner.Reset(); Runner.MoveSink = keptMove; Runner.ReleaseSink = keptRelease; Runner.ThenSink = keptThen; Runner.BreakSink = keptBreak; }
        }

        /// <summary>The kind of the new news decides when it comes, also for a lord a watch follows, and all three instructions that list the wakes say so.</summary>
        private static void NewNewsOfAFollowedLord()
        {
            string Lane(string news) { var t = new Trigger { Kind = "tool", Text = "x", Party = "p_fl", News = news }; WakeRules.Sort(t); WakeRules.SortSelf(t, new HashSet<string> { "p_fl" }, "orcs"); return t.Lane; }
            Check(Lane("not_begun") == WakeRules.Digest && Lane("storm_not_begun") == WakeRules.Digest && Lane("relief_asks") == WakeRules.Wait && Lane("lord_lost") == WakeRules.Wait && Lane("camp_attacked") == WakeRules.Now,
                  "news with a kind of its own comes by that kind, also of a lord whom a watch of the agent's follows");
            foreach (string file in new[] { "warroom-continuous.template.md", "warroom-files.template.md", System.IO.Path.Combine("facts-only", "warroom-system.template.md") })
            {
                string path = System.IO.Path.GetFullPath(System.IO.Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "agent", file)), line = System.IO.File.Exists(path) ? System.IO.File.ReadAllLines(path).FirstOrDefault(l => l.StartsWith("- your watches:")) : null;
                Check(line != null && line.Contains("not yet begun rides with your next wake") && line.Contains("within 6 hours"), file + " says so where it lists what wakes the agent (" + (line ?? "no such line") + ")");
            }
        }

        /// <summary>
        /// Word of an order or a storm that hasn't begun, or has at last (Dec 30, orders.begin-told, besiege.storm-not-begun): what the checks written before it, whose lords stand still for days, don't
        /// listen for. They have checks of their own.
        /// </summary>
        private static bool OfBeginning(JObject notice) => (string)notice["news"] is string news && (news == "not_begun" || news == "storm_not_begun" || news == "storm_begun");

        /// <summary>A siege from a save made before the limit, ordered anew: by my lieutenant with no number named it has its limit and goes home by it; by another agent, with no new option, it goes on by its old rules.</summary>
        private static void OldSiegeOrderedAnew()
        {
            Action<int, Move> keptMove = Runner.MoveSink; Action<int, string> keptRelease = Runner.ReleaseSink; Action<int, JObject> keptThen = Runner.ThenSink;
            Runner.MoveSink = (id, m) => { }; Runner.ReleaseSink = (id, why) => { }; Runner.ThenSink = (id, then) => { };
            try
            {
                string oldJson = System.IO.File.ReadAllText(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Fixtures", "besiege-0.34.json"));
                foreach (bool lieutenant in new[] { true, false })
                {
                    Runner.Reset();
                    double h = lieutenant ? 902000 : 903000;
                    int run = lieutenant ? 34900 : 34901;
                    PartyRow dain = Besieger("os" + run, "Dáin", 1500, 170, 105.5f), host = new PartyRow { Id = "p_oh" + run, Leader = "lord_oh" + run, Name = "Halbarad", Faction = "player_k", Kind = "lord", Men = 2000, Strength = 4000, Speed = 4, X = 200, Y = 130, Doing = "Hold", Spottable = true };
                    SiegeHour(h, dain, dain);
                    ToolOrder old = SiegeOf(dain);
                    old.Def = ToolDef.FromJson(oldJson, "besiege", "ours");
                    old.InCamp = true;
                    Runner.Start(run, old);
                    for (int k = 1; k <= 3; k++) SiegeHour(h + k, dain, dain);
                    ToolInstance t = Runner.All().First(x => x.Id == run);
                    bool without = !t.Settings.ContainsKey("pull_back");
                    // the answer names the siege and one number of the storm's, nothing of a limit
                    var answer = new AgentChannel.AgentOrder { Do = "besiege", At = "castle_men" };
                    foreach (KeyValuePair<string, double> kv in SiegeOf(dain).Settings) answer.Settings[kv.Key] = kv.Value;
                    answer.Settings["trebuchets"] = 3;
                    if (lieutenant) OrderStarts.Give(answer);
                    ToolOrder anew = SiegeOf(dain, 0, null);
                    anew.InCamp = true;
                    foreach (KeyValuePair<string, double> kv in answer.Settings) anew.Settings[kv.Key] = kv.Value;
                    anew.Starts.AddRange(answer.Starts);
                    Runner.GivenAgain(run, anew);
                    string note = Runner.TakeReceiptNote(run) ?? "";
                    t = Runner.All().First(x => x.Id == run);
                    t.Settings.TryGetValue("pull_back", out double limit);
                    string state = t.State;
                    for (int k = 4; k <= 9; k++) SiegeHour(h + k, dain, dain, host);
                    string later = Runner.All().FirstOrDefault(x => x.Id == run)?.State;
                    if (lieutenant)
                        Check(without && limit == OrderStarts.PullBack && state == "siege" && later != "siege" && note.Contains("pull_back 0.75"), "a siege of my lieutenant's from before the limit, ordered anew with no number for it named, has my limit and goes home by it (before without: " + without + ", limit " + limit + ", " + state + " then " + later + "; answer: " + note + ")");
                    else Check(without && !t.Settings.ContainsKey("pull_back") && later == "siege", "another agent's, given again with a number of its old options changed, goes on by its old rules (" + state + " then " + later + ")");
                }
            }
            finally { Runner.Reset(); Runner.MoveSink = keptMove; Runner.ReleaseSink = keptRelease; Runner.ThenSink = keptThen; }
        }
    }
}
