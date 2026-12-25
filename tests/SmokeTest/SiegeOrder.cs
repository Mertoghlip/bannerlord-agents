using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using BannerlordAgents;
using BannerlordAgents.Tools;
using Newtonsoft.Json.Linq;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// Dec 23, the siege order in the 12 series runs of Dec 15 to 23 (120 of the kingdom's sieges lifted, 28 told "was broken"):
        /// - an army that walked its last 6 units slowly was told "The siege of Glad Thaw was broken" 6 hours after it set out for the walls, the hour its camp went
        ///   up or just before it (Dáin, run 20261217-0759-C2, three times; Górli at Gwígar, run 20261223-0606-C2, 0.9 units an hour, 18 minutes short);
        /// - the siege order given to him again then began with a march close to the walls, which took him out of the camp he stood in and lifted the siege (10 times);
        /// - and a siege order given again after its lift bar had lifted it was taken and did nothing (50 orders in 9 runs, nine lords for up to 142 hours).
        /// </summary>
        private static void SiegeOrderTests()
        {
            var moves = new List<KeyValuePair<int, Move>>();
            var released = new List<KeyValuePair<int, string>>();
            Action<int, Move> keptMove = Runner.MoveSink;
            Action<int, string> keptRelease = Runner.ReleaseSink;
            Runner.MoveSink = (id, m) => moves.Add(new KeyValuePair<int, Move>(id, m));
            Runner.ReleaseSink = (id, why) => released.Add(new KeyValuePair<int, string>(id, why));
            var guards = new List<KeyValuePair<int, JObject>>();   // whose order is over goes on guard (orders.over)
            Action<int, JObject> keptThen = Runner.ThenSink;
            Runner.ThenSink = (id, then) => guards.Add(new KeyValuePair<int, JObject>(id, then));
            try
            {
                SlowCamp(moves, released, guards);
                OrderedInCamp(moves);
                GivenAgainAfterLift(moves, released);
                PictureBehindTheOrder(moves, released, guards);
                AdjustedAndGivenAgain();
                GuardFromTheStart(moves);
                SiegeOrderCarriedOn(moves, released);
            }
            finally
            {
                Runner.Reset();
                Runner.MoveSink = keptMove;
                Runner.ReleaseSink = keptRelease;
                Runner.ThenSink = keptThen;
            }
        }

        private static PartyRow Besieger(string id, string name, float strength, float x, float y, float speed = 4) => new PartyRow
        {
            Id = "p_" + id, Leader = "lord_" + id, Name = name, Faction = "orcs", Kind = "lord", Men = (int)(strength / 2), SizeLimit = (int)strength, Strength = strength, Speed = speed,
            FoodDays = 20, FoodItems = 400, FoodEats = 10, X = x, Y = y, Doing = "Hold", Spottable = true, Gold = 5000
        };

        /// <summary>How far the camp of SiegeHour has come with its preparations (1: it may storm).</summary>
        private static float _campPrep = 0.3f;

        /// <summary>An hour of Fornost (castle_men) with these parties; camp: the one whose siege camp stands there (null: no siege).</summary>
        private static void SiegeHour(double h, PartyRow camp, params PartyRow[] parties)
        {
            foreach (PartyRow p in parties.Where(p => p.Faction == "orcs"))
            {
                bool camped = camp != null && p == camp;
                if (camped) { p.Besieging = "castle_men"; p.Doing = "BesiegeSettlement"; p.TargetSettlement = "castle_men"; }
                else if (p.Besieging != null) { p.Besieging = null; p.Doing = "Hold"; p.TargetSettlement = null; }
            }
            Snapshot s = ToolWorld(h, parties);
            if (camp != null)
            {
                SettlementRow fornost = s.SettlementById["castle_men"];
                fornost.BesiegedBy = "orcs";
                fornost.Besieger = camp.Id;
                s.Sieges.Add(new SiegeRow { Settlement = "castle_men", Besieger = camp.Id, BesiegerFaction = "orcs", StartHours = h - 3, Prep = _campPrep, PrepRate = 0.02f, WallLevel = 1, Advantage = 2f,
                                            Defenders = 600, DefenderMen = 400, Attackers = camp.Strength, AttackerMen = camp.Men, AttackerMorale = 80f });
            }
            Diag.Hours = h;
            Brain.OnHour(s);
        }

        /// <summary>A siege order as Orders hands it over: with the realm when it starts a run (StartTool), without it when it is given again.</summary>
        private static ToolOrder SiegeOf(PartyRow r, double withdraw = 0, string realm = "orcs")
        {
            var o = new ToolOrder { Tool = "besiege", Lord = r.Leader, LordName = r.Name, Party = r.Id, At = "castle_men", Realm = realm };
            o.Settings["storm"] = 2;
            o.Settings["storm_guard"] = 0;
            o.Settings["storm_whole_realm"] = 2;
            o.Settings["caution"] = 0;
            if (withdraw > 0)
            {
                o.Settings["withdraw_on_relief"] = withdraw;
                o.Settings["relief_hours"] = 24;
                o.Settings["relief_radius"] = 30;
            }
            return o;
        }

        private static string SiegeReceipt(int run, string file)
        {
            Channel ch = AgentChannel.For("orcs");
            ch.Receipt(new AgentChannel.AgentOrder { Poke = -1, File = file, Index = 0, Lord = "lord_x", Do = "besiege", At = "castle_men", ToolRun = run, Received = DateTime.Now }, "applied", "besiege Fornost", Diag.Hours);
            Files.FlushAll();
            return (ReadIf(Path.Combine(ch.Dir, "receipts.log")).Split('\n').LastOrDefault(l => l.Contains(file)) ?? "").Trim();
        }

        // ---------- the camp that is slow to go up ----------

        private static void SlowCamp(List<KeyValuePair<int, Move>> moves, List<KeyValuePair<int, string>> released, List<KeyValuePair<int, JObject>> guards)
        {
            Runner.Reset();
            var dain = Besieger("so1", "Dáin", 6000, 170, 105.5f, 1);
            double h = 110000;
            SiegeHour(h, null, dain);
            int mark = Notices0290().Length;
            Runner.Start(34301, SiegeOf(dain));
            bool began = Run0290(34301)?.State == "siege";
            for (int k = 1; k <= 9; k++) SiegeHour(h + k, null, dain);
            string waiting = Notices0290().Substring(mark);
            bool kept = Run0290(34301)?.State == "siege" && !released.Any(r => r.Key == 34301);
            Check(began && kept && !waiting.Contains("was broken"),
                  "siege order: an army 9 hours on its way to the walls keeps its order, and no siege is told \"broken\" that never stood (" + began + ", " + kept + ", " + waiting.Contains("was broken") + ")");
            for (int k = 10; k <= 14; k++) SiegeHour(h + k, dain, dain);
            SiegeHour(h + 15, null, dain);   // one hour without it in the picture ends nothing (besiege.ends)
            bool stands = Run0290(34301)?.State == "siege" && !Notices0290().Substring(mark).Contains("was broken");
            SiegeHour(h + 16, null, dain);
            string gone = Notices0290().Substring(mark);
            Check(stands && gone.Contains("The siege of Fornost was broken.") && !released.Any(r => r.Key == 34301) && OnGuard(guards, 34301),
                  "siege order: once its camp has stood, a siege that is really broken is told an hour after it was first seen gone, and the order ends: its lord goes on guard (" + stands + ", " + gone.Contains("was broken") + ")");
            Runner.Ended(34301, "test over");

            // a siege that never begins is told once, after a day, and the order goes on
            var val = Besieger("so2", "Val", 1500, 170, 105.5f);
            h = 110100;
            SiegeHour(h, null, val);
            mark = Notices0290().Length;
            released.Clear();
            Runner.Start(34302, SiegeOf(val));
            for (int k = 1; k <= 23; k++) SiegeHour(h + k, null, val);
            string early = Notices0290().Substring(mark);
            for (int k = 24; k <= 60; k++) SiegeHour(h + k, null, val);
            string day = Notices0290().Substring(mark);
            int told = day.Split('\n').Count(l => l.Contains("no siege camp of yours"));
            Check(!early.Contains("no siege camp of yours") && told == 1 && !day.Contains("was broken") && Run0290(34302)?.State == "siege" && released.Count == 0,
                  "siege order: a day at the walls with no camp is told once, as what it is, and the order goes on (told " + told + ", " + Run0290(34302)?.State + ")");
            Runner.Ended(34302, "test over");
        }

        // ---------- a siege order for a lord who already stands in his camp there ----------

        private static void OrderedInCamp(List<KeyValuePair<int, Move>> moves)
        {
            Check(OrderRules.StaysInCamp(true, "castle_men", "castle_men") && !OrderRules.StaysInCamp(true, "castle_men", "castle_two") && !OrderRules.StaysInCamp(true, "castle_men", null)
                  && !OrderRules.StaysInCamp(false, "castle_men", "castle_men") && !OrderRules.StaysInCamp(true, null, null),
                  "siege order: the order door keeps a lord besieging only for our siege order at the very place he is camped at");
            Runner.Reset();
            var dain = Besieger("so3", "Dáin", 6000, 170, 105.5f);
            var mate = Besieger("so4", "Nár", 900, 60, 100);
            double h = 110200;
            SiegeHour(h, dain, dain, mate);
            moves.Clear();
            ToolOrder o = SiegeOf(dain);
            o.InCamp = OrderRules.StaysInCamp(true, o.At, dain.Besieging);
            o.Lords.Add(mate.Id);
            o.Settings["wait_hours"] = 48;
            Runner.Start(34303, o);
            for (int k = 1; k <= 6; k++) SiegeHour(h + k, dain, dain, mate);
            List<string> verbs = moves.Where(m => m.Key == 34303).Select(m => m.Value.Verb).ToList();
            Check(verbs.Count > 0 && verbs.All(v => v == "besiege") && Run0290(34303)?.State == "siege",
                  "siege order: a lord ordered to besiege the place he is camped at goes on besieging: no march close to it, no wait for his partners, either of which lifts his camp (" + string.Join(",", verbs) + ")");
            Runner.Ended(34303, "test over");

            // the camp went up since the realm's last hourly picture, which does not show it yet
            var gor = Besieger("so5", "Górli", 6000, 170, 105.5f);
            h = 110300;
            SiegeHour(h, null, gor, mate);
            moves.Clear();
            ToolOrder fresh = SiegeOf(gor);
            fresh.InCamp = OrderRules.StaysInCamp(true, fresh.At, "castle_men");
            fresh.Settings["wait_hours"] = 48;
            fresh.Lords.Add(mate.Id);
            Runner.Start(34304, fresh);
            SiegeHour(h + 1, gor, gor, mate);
            verbs = moves.Where(m => m.Key == 34304).Select(m => m.Value.Verb).ToList();
            Check(verbs.Count > 0 && verbs.All(v => v == "besiege"), "siege order: the same when the camp went up within the hour and the realm's picture does not show it yet (" + string.Join(",", verbs) + ")");
            Runner.Ended(34304, "test over");

            // a lord not in a camp there still marches close first and waits for his partners
            var far = Besieger("so6", "Fin", 2000, 150, 100);
            h = 110400;
            SiegeHour(h, null, far, mate);
            moves.Clear();
            ToolOrder march = SiegeOf(far);
            march.InCamp = OrderRules.StaysInCamp(true, march.At, far.Besieging);
            march.Lords.Add(mate.Id);
            Runner.Start(34305, march);
            bool near = moves.Any(m => m.Key == 34305 && m.Value.Verb == "near") && Run0290(34305)?.State == "march";
            far.X = 170; far.Y = 105;
            SiegeHour(h + 1, null, far, mate);
            Check(near && Run0290(34305)?.State == "muster", "siege order: a lord with no camp there still marches close to it first and waits for his partners (" + near + ", " + Run0290(34305)?.State + ")");
            Runner.Ended(34305, "test over");
        }

        // ---------- the same siege ordered again after its lift bar lifted it ----------

        private static void GivenAgainAfterLift(List<KeyValuePair<int, Move>> moves, List<KeyValuePair<int, string>> released)
        {
            Runner.Reset();
            released.Clear();
            var nar = Besieger("so7", "Nár", 2000, 170, 105.5f);
            PartyRow Relief() => new PartyRow { Id = "p_srx", Leader = "lord_srx", Name = "Halbarad", Faction = "player_k", Kind = "lord", Men = 4500, Strength = 9000, Speed = 4, X = 182, Y = 100,
                                                Doing = "DefendSettlement", TargetSettlement = "castle_men", Spottable = true };
            PartyRow relief = Relief();
            double h = 110500;
            // camped, then a relief of 9,000 against his 2,000 meets the bar of 1: he lifts the siege and marches into Orc Keep
            void Lifted(int id, double at)
            {
                nar.InSettlement = null; nar.X = 170; nar.Y = 105.5f;
                SiegeHour(at, null, nar);
                Runner.Start(id, SiegeOf(nar, 1));
                SiegeHour(at + 1, nar, nar);
                SiegeHour(at + 2, nar, nar);
                SiegeHour(at + 3, nar, nar, relief);
                SiegeHour(at + 4, nar, nar, relief);
            }

            // on his way into the refuge
            Lifted(34306, h);
            bool withdraws = Run0290(34306)?.State == "withdraw" && moves.Last(m => m.Key == 34306).Value.Verb == "enter";
            SiegeHour(h + 5, null, nar);
            RealmAgent agent = Run0290(34306)?.Owner;
            moves.Clear();
            Runner.GivenAgain(34306, SiegeOf(nar, 1, null));
            SiegeHour(h + 6, null, nar);
            ToolInstance t = Run0290(34306);
            string said = SiegeReceipt(34306, "poke-34306");
            Check(withdraws && t != null && t.State == "siege" && !t.Finished && moves.Any(m => m.Key == 34306 && m.Value.Verb == "besiege") && agent != null && t.Owner == agent && t.Order.Realm == "orcs",
                  "siege order: given again to a lord withdrawing from that siege, it starts again and he goes back to besiege (" + withdraws + ", " + t?.State + ", "
                  + string.Join(",", moves.Where(m => m.Key == 34306).Select(m => m.Value.Verb)) + ")");
            Check(said.Contains("had lifted that siege") && said.Contains("starts again"), "siege order: and its receipt says he had lifted the siege and the order starts again (" + said + ")");
            Runner.Ended(34306, "test over");

            // inside the refuge, the order stopped: two days with the relief long gone and he stays; only the new order sends him back
            h = 110600;
            Lifted(34307, h);
            nar.InSettlement = "castle_two"; nar.X = 140; nar.Y = 100;
            SiegeHour(h + 5, null, nar, relief);
            bool stopped = Run0290(34307)?.State == "out" && Run0290(34307).Finished;
            SiegeHour(h + 6, null, nar);
            moves.Clear();
            for (int k = 7; k <= 54; k++) SiegeHour(h + k, null, nar);
            Check(stopped && !moves.Any(m => m.Key == 34307) && Run0290(34307)?.State == "out" && !released.Any(r => r.Key == 34307),
                  "siege order: lifted by its bar and inside the refuge, it never starts again by itself, though the relief has been gone two days (" + stopped + ", " + moves.Count(m => m.Key == 34307) + " moves)");
            int runsEnded = Outcomes.Ended;
            Runner.GivenAgain(34307, SiegeOf(nar, 1, null));
            t = Run0290(34307);
            said = SiegeReceipt(34307, "poke-34307");
            bool marches = moves.Any(m => m.Key == 34307 && m.Value.Verb == "near" && m.Value.Place == "castle_men");
            Check(marches && t?.State == "march" && !t.Finished && said.Contains("had lifted that siege") && said.Contains("marching on Fornost"),
                  "siege order: given again once he is inside, he marches on Fornost again, and the receipt says so (" + marches + ", " + t?.State + ", " + said + ")");
            nar.InSettlement = null; nar.X = 170; nar.Y = 105.5f;
            SiegeHour(h + 60, null, nar);
            SiegeHour(h + 61, nar, nar);
            SiegeHour(h + 62, nar, nar);
            SiegeHour(h + 63, nar, nar, relief);
            SiegeHour(h + 64, nar, nar, relief);
            Check(Run0290(34307)?.State == "withdraw", "siege order: started again, its lift bar works as at first (" + Run0290(34307)?.State + ")");
            Runner.Ended(34307, "test over");

            // still in the camp he has just been told to leave (the game moves him at its next tick): the new order keeps him there
            h = 110700;
            Lifted(34308, h);
            moves.Clear();
            ToolOrder stay = SiegeOf(nar, 1, null);
            stay.InCamp = OrderRules.StaysInCamp(true, stay.At, nar.Besieging);
            Runner.GivenAgain(34308, stay);
            List<string> verbs = moves.Where(m => m.Key == 34308).Select(m => m.Value.Verb).ToList();
            Check(verbs.Count > 0 && verbs.All(v => v == "besiege"), "siege order: given again in the hour he lifts it, his camp still standing, he stays in it (" + string.Join(",", verbs) + ")");
            Runner.Ended(34308, "test over");

            // while the siege is on: the numbers change, nothing starts over, and the receipt says that
            h = 110800;
            nar.InSettlement = null; nar.X = 170; nar.Y = 105.5f;
            SiegeHour(h, null, nar);
            Runner.Start(34309, SiegeOf(nar, 1));
            SiegeHour(h + 1, nar, nar);
            SiegeHour(h + 2, nar, nar);
            double since = Run0290(34309).StateSince;
            moves.Clear();
            Runner.GivenAgain(34309, SiegeOf(nar, 3, null));
            t = Run0290(34309);
            said = SiegeReceipt(34309, "poke-34309");
            Check(t?.State == "siege" && t.StateSince == since && t.Settings["withdraw_on_relief"] == 3 && !moves.Any(m => m.Key == 34309) && said.Contains("goes on where it stands") && said.Contains("besieging Fornost")
                  && !said.Contains("had lifted"),
                  "siege order: given again while he besieges, it takes the new numbers and goes on where it stands, and the receipt says that (" + t?.State + ", " + said + ")");
            Runner.Ended(34309, "test over");
            // the run ended in the very moment the order was given again: the receipt does not claim it was carried out
            Runner.GivenAgain(34309, SiegeOf(nar, 1, null));
            said = SiegeReceipt(34309, "poke-34310");
            Check(Run0290(34309) == null && said.Contains("was not carried out") && said.Contains("give it again"),
                  "siege order: given again in the moment its run ended, the receipt says it was not carried out (" + said + ")");
        }

        // ---------- the realm's hourly picture, older than the order ----------

        /// <summary>
        /// The game is asked about the camp as the order is given; the realm's last picture is up to an hour older. A lord ordered to besiege again within the hour of his lift was
        /// out of his camp for the game and still in it in the picture: the order skipped its hold-off bar, besieged under the relief and lifted again.
        /// </summary>
        private static void PictureBehindTheOrder(List<KeyValuePair<int, Move>> moves, List<KeyValuePair<int, string>> released, List<KeyValuePair<int, JObject>> guards)
        {
            Runner.Reset();
            released.Clear();
            var nar = Besieger("so10", "Nár", 2000, 170, 105.5f);
            var relief = new PartyRow { Id = "p_srz", Leader = "lord_srz", Name = "Halbarad", Faction = "player_k", Kind = "lord", Men = 4500, Strength = 9000, Speed = 4, X = 182, Y = 100,
                                        Doing = "DefendSettlement", TargetSettlement = "castle_men", Spottable = true };
            double h = 111200;
            SiegeHour(h, null, nar);
            Runner.Start(34320, SiegeOf(nar, 1));
            SiegeHour(h + 1, nar, nar);
            SiegeHour(h + 2, nar, nar);
            SiegeHour(h + 3, nar, nar, relief);
            SiegeHour(h + 4, nar, nar, relief);
            bool lifted = Run0290(34320)?.State == "withdraw";
            // half an hour on, the game has him out of the camp, and the order comes again; the newest picture still has him in it
            moves.Clear();
            int mark = Notices0290().Length;
            ToolOrder again = SiegeOf(nar, 1, null);
            again.InCamp = OrderRules.StaysInCamp(true, again.At, null);
            again.CampAsOf = h + 4.5;
            Diag.Hours = h + 4.5;
            Runner.GivenAgain(34320, again);
            for (int k = 5; k <= 10; k++) SiegeHour(h + k, null, nar, relief);
            List<string> verbs = moves.Where(m => m.Key == 34320).Select(m => m.Value.Verb).ToList();
            string said = Notices0290().Substring(mark);
            Check(lifted && Run0290(34320)?.State == "muster" && !verbs.Contains("besiege") && !verbs.Contains("enter") && said.Contains("holds off besieging Fornost") && !said.Contains("lifts the siege"),
                  "siege order: ordered again within the hour of a lift, the picture still showing him in his camp, he waits near the place while the relief stands at his bar, and does not besiege and lift again ("
                  + Run0290(34320)?.State + ", " + string.Join(",", verbs) + ")");
            for (int k = 11; k <= 13; k++) SiegeHour(h + k, null, nar);
            Check(Run0290(34320)?.State == "siege", "siege order: and besieges once the relief has gone (" + Run0290(34320)?.State + ")");
            Runner.Ended(34320, "test over");

            // the other way about: the game has him in a camp the picture does not show yet, and it is beaten before the next one
            var gor = Besieger("so11", "Górli", 3000, 170, 105.5f);
            h = 111300;
            SiegeHour(h, null, gor);
            mark = Notices0290().Length;
            released.Clear();
            ToolOrder fresh = SiegeOf(gor);
            fresh.InCamp = true;
            fresh.CampAsOf = h + 0.5;
            Diag.Hours = h + 0.5;
            Runner.Start(34321, fresh);
            for (int k = 1; k <= 9; k++) SiegeHour(h + k, null, gor);
            said = Notices0290().Substring(mark);
            Check(said.Contains("The siege of Fornost was broken.") && !said.Contains("no siege camp of yours") && !released.Any(r => r.Key == 34321) && OnGuard(guards, 34321),
                  "siege order: a camp the game had and no picture ever showed, beaten within the hour, is told as a siege broken, not as one that never began (" + said.Contains("was broken") + ")");
            Runner.Ended(34321, "test over");

            // another lord's camp, lifted since the picture was taken: it never stood for this order, so a slow march to the walls is no siege broken
            var mate = Besieger("so13", "Tíli", 800, 171, 105);
            var dain = Besieger("so14", "Dáin", 6000, 170, 105.5f, 1);
            h = 111350;
            SiegeHour(h, mate, mate, dain);
            mark = Notices0290().Length;
            ToolOrder late = SiegeOf(dain);
            late.CampAsOf = h + 0.5;
            Diag.Hours = h + 0.5;
            Runner.Start(34323, late);
            for (int k = 1; k <= 9; k++) SiegeHour(h + k, null, dain);
            Check(Run0290(34323)?.State == "siege" && !Notices0290().Substring(mark).Contains("was broken"),
                  "siege order: another lord's camp that only the older picture still shows does not count as having stood for him (" + Run0290(34323)?.State + ")");
            Runner.Ended(34323, "test over");
        }

        // ---------- the same order again after an adjust ----------

        private static void AdjustedAndGivenAgain()
        {
            Runner.Reset();
            var dain = Besieger("so12", "Dáin", 6000, 170, 105.5f);
            double h = 111400;
            ToolOrder Order(double storm = 2) { ToolOrder o = SiegeOf(dain); o.Settings.Remove("storm_whole_realm"); o.Settings["storm"] = storm; return o; }
            SiegeHour(h, null, dain);
            Runner.Start(34322, Order());
            SiegeHour(h + 1, dain, dain);
            SiegeHour(h + 2, dain, dain);
            Runner.Adjust(34322, new Dictionary<string, double> { ["storm_whole_realm"] = 2 }, new AgentChannel.AgentOrder { Poke = -1, File = "poke-34322a", Lord = dain.Leader, Do = "adjust", Received = DateTime.Now });
            Runner.GivenAgain(34322, Order());
            double kept = Run0290(34322).Settings["storm_whole_realm"];
            string said = SiegeReceipt(34322, "poke-34322");
            Check(kept == 2 && said.Contains("goes on where it stands") && said.Contains("with what was adjusted since (storm_whole_realm 2)"),
                  "siege order: the very same order again keeps what was adjusted since, and the receipt says so (storm_whole_realm " + ToolDef.Num(kept) + ", " + said + ")");
            Runner.GivenAgain(34322, Order(3));
            double back = Run0290(34322).Settings["storm_whole_realm"];
            said = SiegeReceipt(34322, "poke-34323");
            Check(back == 0 && Run0290(34322).Settings["storm"] == 3 && said.Contains("back at the default: storm_whole_realm 0 (it was 2)") && !said.Contains("with what was adjusted"),
                  "siege order: a changed order that leaves an adjusted setting out takes it back to its default, and the receipt names it (" + said + ")");
            Runner.Ended(34322, "test over");
        }

        // ---------- the storm guard, from the moment the order is given ----------

        /// <summary>
        /// The storm rule the game is handed holds a storm that a relief would turn in every hour of the order, the first one too: an hour fires one remembering rule, and a new
        /// order's first notes the camp, so until the next hour the guard was off in a camp that could already storm.
        /// </summary>
        private static void GuardFromTheStart(List<KeyValuePair<int, Move>> moves)
        {
            Runner.Reset();
            var rules = new List<StormRule>();
            Action<string, StormRule> keptSink = Runner.StormSink;
            Runner.StormSink = (party, r) => { if (party == "p_so15") rules.Add(r); };
            _campPrep = 1;
            try
            {
                var dain = Besieger("so15", "Dáin", 1500, 170, 105.5f);
                var relief = new PartyRow { Id = "p_srz2", Leader = "lord_srz2", Name = "Halbarad", Faction = "player_k", Kind = "lord", Men = 4500, Strength = 9000, Speed = 4, X = 172, Y = 104,
                                            Doing = "DefendSettlement", TargetSettlement = "castle_men", Spottable = true };
                ToolOrder Storm(double h, bool inCamp = true, double storm = 1, double guard = 0.6, double withdraw = 0, double onRelief = 0)
                {
                    ToolOrder o = SiegeOf(dain, withdraw);
                    o.Settings["storm"] = storm;
                    o.Settings["storm_engines"] = 0;
                    o.Settings["storm_guard"] = guard;
                    if (onRelief > 0) { o.Settings["storm_on_relief"] = onRelief; o.Settings["relief_hours"] = 24; o.Settings["relief_radius"] = 30; }
                    o.InCamp = inCamp;
                    o.CampAsOf = h;
                    return o;
                }
                string Holds() => string.Join(",", rules.Select(r => r == null ? "none" : r.Hold ? "yes" : "no"));

                // a new order in a camp that stands ready
                double at = 111500;
                SiegeHour(at, dain, dain, relief);
                int mark = Notices0290().Length;
                rules.Clear();
                Runner.Start(34330, Storm(at));
                string given = Holds();
                for (int k = 1; k <= 3; k++) SiegeHour(at + k, dain, dain, relief);
                string said = Notices0290().Substring(mark);
                Check(given == "yes" && !Holds().Contains("no") && rules.LastOrDefault()?.Mode == 1 && said.Split(new[] { "holds the storm of Fornost" }, StringSplitOptions.None).Length == 2,
                      "siege order: a new order in a camp ready to storm has its storm guard from the moment it is given, and the agent is told once (hold when given: " + given + ", then by the hour: " + Holds() + ")");
                Runner.Ended(34330, "test over");

                // the same with nobody near: the guard is weighed, not simply on
                at = 111550;
                SiegeHour(at, dain, dain);
                rules.Clear();
                Runner.Start(34331, Storm(at));
                SiegeHour(at + 1, dain, dain);
                Check(Holds() == "no,no", "siege order: with no relief that could turn it, the new order's storm is free from the start (" + Holds() + ")");

                // a changed order: the guard it switches on, and the storm it now allows, are weighed as it is given
                Runner.GivenAgain(34331, Storm(at + 1, guard: 0));
                SiegeHour(at + 2, dain, dain, relief);
                bool off = rules.LastOrDefault()?.Hold == false;
                rules.Clear();
                Runner.GivenAgain(34331, Storm(at + 2));
                string on = Holds();
                Runner.GivenAgain(34331, Storm(at + 2, storm: 2));
                bool never = rules.LastOrDefault()?.Mode == 2;
                rules.Clear();
                Runner.GivenAgain(34331, Storm(at + 2));
                Check(off && on == "yes" && never && Holds() == "yes" && rules.LastOrDefault()?.Mode == 1, "siege order: a changed order has its guard weighed as it is given (guard switched on: " + on + "; storm allowed again: " + Holds() + ")");
                Runner.Ended(34331, "test over");

                // started again after a lift, his camp still standing
                at = 111600;
                SiegeHour(at, dain, dain);
                Runner.Start(34332, Storm(at, withdraw: 1));
                for (int k = 1; k <= 2; k++) SiegeHour(at + k, dain, dain);
                for (int k = 3; k <= 4; k++) SiegeHour(at + k, dain, dain, relief);
                bool lifted = Run0290(34332)?.State == "withdraw";
                rules.Clear();
                Runner.GivenAgain(34332, Storm(at + 4));
                given = Holds();
                SiegeHour(at + 5, dain, dain, relief);
                Check(lifted && Run0290(34332)?.State == "siege" && given == "yes" && !Holds().Contains("no"), "siege order: started again after a lift, in a camp still standing, it has its guard at once (" + given + ", then " + Holds() + ")");
                Runner.Ended(34332, "test over");

                // a later hour in which an earlier rule speaks first: the relief comes into reach and meets the storm bar in the same hour
                at = 111650;
                SiegeHour(at, dain, dain);
                Runner.Start(34333, Storm(at, onRelief: 1));
                for (int k = 1; k <= 3; k++) SiegeHour(at + k, dain, dain);
                rules.Clear();
                SiegeHour(at + 4, dain, dain, relief);
                Check(rules.Count == 1 && rules[0].Now && rules[0].Hold, "siege order: in the hour a relief meets the storm bar the guard holds that storm too (" + (rules.LastOrDefault()?.ToString() ?? "no rule") + ")");
                Runner.Ended(34333, "test over");

                // ---------- a camp laid within the hour, not in the picture yet, a much stronger enemy near: his caution does not take him out of it ----------
                at = 111700;
                var gor = Besieger("so16", "Górli", 2000, 170, 105.5f);
                relief.X = 176; relief.Doing = "EngageParty"; relief.TargetParty = gor.Id;
                string Verbs(int id, bool inCamp)
                {
                    SiegeHour(at, null, gor, relief);
                    ToolOrder o = SiegeOf(gor);
                    o.Settings["caution"] = 1.5;
                    o.InCamp = inCamp;
                    o.CampAsOf = at + 0.5;
                    Diag.Hours = at + 0.5;
                    moves.Clear();
                    Runner.Start(id, o);
                    if (inCamp) SiegeHour(at + 1, gor, gor, relief);
                    string v = string.Join(",", moves.Where(m => m.Key == id).Select(m => m.Value.Verb));
                    Runner.Ended(id, "test over");
                    return v;
                }
                string stays = Verbs(34334, true);
                at = 111750;
                string goes = Verbs(34335, false);
                Check(stays.Length > 0 && stays.Split(',').All(v => v == "besiege") && goes.Length > 0 && !goes.Contains("besiege"),
                      "siege order: his caution does not take him out of a camp the game has and the picture does not show yet; with no camp it still sends him aside (" + stays + "; " + goes + ")");
            }
            finally
            {
                _campPrep = 0.3f;
                Runner.StormSink = keptSink;
            }
        }

        // ---------- a save with a siege order in force ----------

        private static void SiegeOrderCarriedOn(List<KeyValuePair<int, Move>> moves, List<KeyValuePair<int, string>> released)
        {
            Runner.Reset();
            released.Clear();
            var dain = Besieger("so8", "Dáin", 6000, 170, 105.5f, 1);
            Move? Last(int id) => moves.Where(m => m.Key == id).Select(m => (Move?)m.Value).LastOrDefault();
            JObject Save(int id) => Runner.Export(id) is JObject j ? JObject.Parse(j.ToString()) : null;

            // saved 5 hours on its way to the walls, its camp up 4 hours after the load
            double h = 110900;
            SiegeHour(h, null, dain);
            Runner.Start(34311, SiegeOf(dain));
            for (int k = 1; k <= 5; k++) SiegeHour(h + k, null, dain);
            JObject onTheWay = Save(34311);
            Runner.Ended(34311, "the game was loaded");
            moves.Clear();
            int mark = Notices0290().Length;
            string why = onTheWay == null ? "not saved" : Runner.Resume(onTheWay, null);
            bool sameMove = Last(34311)?.Verb == "besiege" && Last(34311)?.Place == "castle_men";
            for (int k = 6; k <= 9; k++) SiegeHour(h + k, null, dain);
            for (int k = 10; k <= 12; k++) SiegeHour(h + k, dain, dain);
            JObject camped = Save(34311);
            string between = Notices0290().Substring(mark);
            Check(why == null && sameMove && !between.Contains("was broken") && Run0290(34311)?.State == "siege",
                  "siege order: saved on the way to the walls and loaded, it goes on, its camp 9 hours in coming (" + (why ?? "carried on") + ", " + Last(34311) + ", " + Run0290(34311)?.State + ")");

            // saved in the camp: carried on he goes on besieging, and a camp beaten after the load is told
            Runner.Ended(34311, "the game was loaded");
            moves.Clear();
            why = camped == null ? "not saved" : Runner.Resume(camped, null);
            for (int k = 13; k <= 15; k++) SiegeHour(h + k, dain, dain);
            List<string> verbs = moves.Where(m => m.Key == 34311).Select(m => m.Value.Verb).ToList();
            mark = Notices0290().Length;
            for (int k = 16; k <= 17; k++) SiegeHour(h + k, null, dain);
            bool told = Notices0290().Substring(mark).Contains("The siege of Fornost was broken.");
            Check(why == null && verbs.Count > 0 && verbs.All(v => v == "besiege") && told, "siege order: saved in its camp and loaded, he goes on besieging, and a siege broken later is still told (" + string.Join(",", verbs) + ", " + told + ")");
            Runner.Ended(34311, "test over");

            // saved while withdrawing: loaded, he goes on withdrawing and does not turn back; ordered again, he does
            var nar = Besieger("so9", "Nár", 2000, 170, 105.5f);
            var relief = new PartyRow { Id = "p_sry", Leader = "lord_sry", Name = "Halbarad", Faction = "player_k", Kind = "lord", Men = 4500, Strength = 9000, Speed = 4, X = 182, Y = 100,
                                        Doing = "DefendSettlement", TargetSettlement = "castle_men", Spottable = true };
            string oldJson = File.ReadAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Fixtures", "besiege-0.34.json"));
            foreach (bool older in new[] { false, true })
            {
                int id = older ? 34313 : 34312;
                h = older ? 111100 : 111000;
                nar.InSettlement = null; nar.X = 170; nar.Y = 105.5f;
                SiegeHour(h, null, nar);
                Runner.Start(id, SiegeOf(nar, 1));
                SiegeHour(h + 1, nar, nar);
                SiegeHour(h + 2, nar, nar);
                JObject inCamp = Save(id);
                SiegeHour(h + 3, nar, nar, relief);
                SiegeHour(h + 4, nar, nar, relief);
                JObject away = Save(id);
                Runner.Ended(id, "the game was loaded");
                string words = older ? "written by 0.34 (its own version of the order kept), " : "";
                if (older)
                {
                    // as module 0.34 wrote them: its own definition, none of the values it did not have
                    foreach (JObject j in new[] { inCamp, away })
                    {
                        j["def"]["json"] = oldJson;
                        foreach (string added in Library.Get("besiege").Init.Select(kv => kv.Key).Except(ToolDef.FromJson(oldJson, "besiege").Init.Select(kv => kv.Key)).ToList()) (j["memory"] as JObject)?.Remove(added);
                    }
                    moves.Clear();
                    string cwhy = Runner.Resume(inCamp, null);
                    SiegeHour(h + 3, nar, nar);
                    SiegeHour(h + 4, nar, nar);
                    List<string> cv = moves.Where(m => m.Key == id).Select(m => m.Value.Verb).ToList();
                    mark = Notices0290().Length;
                    for (int k = 5; k <= 9; k++) SiegeHour(h + k, null, nar);
                    Check(cwhy == null && cv.Count > 0 && cv.All(v => v == "besiege") && Notices0290().Substring(mark).Contains("The siege of Fornost was broken."),
                          "siege order: a save " + words + "in its camp, carries on: he goes on besieging, and a broken siege is told (" + (cwhy ?? "carried on") + ", " + string.Join(",", cv) + ")");
                    Runner.Ended(id, "the game was loaded");
                }
                moves.Clear();
                why = Runner.Resume(away, null);
                for (int k = 5; k <= 9; k++) SiegeHour(h + k, null, nar);
                bool goesOnOut = why == null && Run0290(id)?.State == "withdraw" && moves.Where(m => m.Key == id).All(m => m.Value.Verb == "enter");
                Runner.GivenAgain(id, SiegeOf(nar, 1, null));
                ToolInstance t = Run0290(id);
                bool back = t != null && !t.Finished && t.State == "siege" && moves.Last(m => m.Key == id).Value.Verb == "besiege" && t.Def == Library.Get("besiege");
                Check(goesOnOut && back, "siege order: a save " + words + "withdrawing from a siege, carries on withdrawing and does not turn back by itself; ordered again, he does, on today's order ("
                                         + (why ?? "carried on") + ", " + goesOnOut + ", " + t?.State + ")");
                Runner.Ended(id, "test over");
            }
        }

        // ---------- these checks alone, and real saves' siege orders ----------

        /// <summary>
        /// "SmokeTest --siege-order [orders folder]": the siege order's checks alone, in seconds, in a folder of their own; with a campaign's data\...\orders folder, also every
        /// siege order its 40 newest saves hold, read only, carried on as a load would.
        /// </summary>
        private static int SiegeOrderAlone(string root, string orders)
        {
            try { Directory.Delete(root, true); } catch { /* first run */ }
            Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", root);
            return SiegeOrderAloneRun(root, orders);   // a separate method, so nothing of the module is touched before the folder is set
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int SiegeOrderAloneRun(string root, string orders)
        {
            Check(Paths.Root == root, "the test writes to its own folder, never the game's (" + Paths.Root + ")");
            Diag.StartLaunch();
            Settings.Notify = false;
            Settings.Agent = "shadow";
            Settings.AgentDir = Path.Combine(root, "agent");
            Live.CampaignRunning = true;
            Directory.CreateDirectory(Path.Combine(Settings.AgentDir, "orders"));
            Brain.Reset("smoketest", double.NaN, "orcs", new List<ChronicleEntry>());
            List<string> problems = Library.Problems();
            Check(problems.Count == 0, "the tool library passes its own checks" + (problems.Count > 0 ? ": " + string.Join("; ", problems) : ""));
            SiegeOrderTests();
            SiegeDoorTests(root);
            if (orders != null) SavedSiegeOrders(orders);
            Console.WriteLine(_failures == 0 ? "\nALL SIEGE ORDER CHECKS PASSED" : "\n" + _failures + " CHECK(S) FAILED");
            return _failures == 0 ? 0 : 1;
        }

        private static void SavedSiegeOrders(string folder)
        {
            var moves = new List<KeyValuePair<int, Move>>();
            Runner.MoveSink = (id, m) => moves.Add(new KeyValuePair<int, Move>(id, m));
            Runner.ReleaseSink = (id, why) => { };
            Runner.Reset();
            int files = 0, found = 0, carried = 0, same = 0;
            var states = new Dictionary<string, int>();
            var wrong = new List<string>();
            foreach (string file in new DirectoryInfo(folder).GetFiles("*.json").OrderByDescending(f => f.LastWriteTime).Take(40).Select(f => f.FullName))
            {
                JObject j;
                try { j = JObject.Parse(ReadIf(file)); } catch { continue; }
                files++;
                foreach (JObject run in j.Descendants().OfType<JObject>().Where(o => o["state"] != null && (string)(o["def"] as JObject)?["name"] == "besiege").ToList())
                {
                    found++;
                    var copy = (JObject)run.DeepClone();
                    copy["realm"] = "orcs";
                    copy["order"]["realm"] = "orcs";
                    int id = (int)copy["id"];
                    string state = (string)copy["state"];
                    states[state] = states.TryGetValue(state, out int n) ? n + 1 : 1;
                    moves.Clear();
                    string why = Runner.Resume(copy, null);
                    ToolInstance t = Run0290(id);
                    if (why == null) carried++;
                    string move = (string)((run["pending"] as JObject) ?? (run["current"] as JObject))?["verb"];
                    if (t != null && t.State == state && !t.Finished && (move == null || moves.LastOrDefault(m => m.Key == id).Value.Verb == move)) same++;
                    else if (wrong.Count < 5) wrong.Add(Path.GetFileName(file) + " #" + id + ": " + (why ?? t?.State));
                    Runner.Ended(id, "test over");
                }
            }
            Check(found > 0 && carried == found && same == found, "every siege order in " + files + " real saves carries on in its own state with its own move (" + found + " orders: "
                  + string.Join(", ", states.Select(kv => kv.Value + " " + kv.Key)) + "; carried " + carried + ", same " + same + (wrong.Count > 0 ? "; " + string.Join(" | ", wrong) : "") + ")");
        }
    }
}
