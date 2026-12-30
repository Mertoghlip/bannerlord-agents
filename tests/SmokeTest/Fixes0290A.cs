using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BannerlordAgents;
using BannerlordAgents.Tools;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// Dec 7 (docs/KNOWN-FAULTS.md 1, 2, 4, 5, 6, 8, 10, 47, 57): the guard order and the danger and side weighing it uses. Guards sheltering in one holding come out
        /// together and count together outside (1); a chase shelters only from forces besides its target, against the side it struck with (2); strikes only at what he can
        /// reach and catch within reach_hours (4), only from within his area (5), counting only partners aimed at the same enemy or riding beside him (6); an army's leader
        /// is not in_army (8); food trips only when they can arrive, and say so when time runs out (10); danger by the march clock at each enemy's own pace (47); a caution 0
        /// warning in the receipt, not a wake (57).
        /// </summary>
        private static void Fixes0290ATests()
        {
            Runner.Reset();
            Library.DangerHours.Default = 3;
            var moves = new List<KeyValuePair<int, Move>>();
            Action<int, Move> keptMove = Runner.MoveSink;
            Action<int, string> keptRelease = Runner.ReleaseSink;
            Runner.MoveSink = (id, m) => moves.Add(new KeyValuePair<int, Move>(id, m));
            Runner.ReleaseSink = (id, why) => { };
            try
            {
                ComeOutTogether0290(moves);
                ChaseDanger0290(moves);
                ReachAndArea0290(moves);
                StrikeSide0290(moves);
                ArmyLeader0290(moves);
                FoodTrips0290(moves);
                MarchClockDanger0290(moves);
                CautionReceipt0290();
            }
            finally
            {
                Runner.Reset();
                Runner.MoveSink = keptMove;
                Runner.ReleaseSink = keptRelease;
            }
        }

        private static string Notices0290() { Files.FlushAll(); return ReadIf(Path.Combine(Brain.Dir, "notices.jsonl")); }

        private static PartyRow Guard0290(string id, string name, float strength, float x, float y, string inside = null, float speed = 4) => new PartyRow
        {
            Id = "p_" + id, Leader = "lord_" + id, Name = name, Faction = "orcs", Kind = "lord", Men = (int)(strength / 2), SizeLimit = (int)strength, Strength = strength, Speed = speed,
            FoodDays = 10, X = x, Y = y, InSettlement = inside, Doing = "Hold", Spottable = true, Gold = 5000
        };

        private static PartyRow Enemy0290(string id, string name, float strength, float x, float y, float speed = 5, string kind = "lord") => new PartyRow
        {
            Id = "p_" + id, Leader = kind == "lord" ? "lord_" + id : null, Name = name, Faction = kind == "lord" ? "player_k" : "looters", Kind = kind, Men = (int)(strength / 2),
            Strength = strength, Speed = speed, X = x, Y = y, Doing = "Hold", Spottable = true
        };

        private static ToolOrder Defend0290(PartyRow r, string at, params string[] lords)
        {
            var o = new ToolOrder { Tool = "defend", Lord = r.Leader, LordName = r.Name, Party = r.Id, At = at, Realm = "orcs" };
            o.Places.Add(at);
            o.Lords.AddRange(lords);
            return o;
        }

        private static ToolInstance Run0290(int id) => Runner.All().FirstOrDefault(t => t.Id == id);

        /// <summary>The game's side, as far as these checks need it: a lord whose move takes him into a holding is inside it, any other move takes him out (where he stands).</summary>
        private static void Follow0290(PartyRow r, int id)
        {
            ToolInstance t = Run0290(id);
            if (t == null || !t.HasCurrent) return;
            r.InSettlement = t.Current.Verb == "enter" ? t.Current.Place : null;
        }

        /// <summary>
        /// KNOWN-FAULTS 1 (run 20261205-1200-C2, Gwígar, days 67 to 72): Tíli, Lashonek and Alvar (one guard group of Westoft) and Alenon (Gwígar's guard) sheltered in Gwígar,
        /// 3,781 together, with one Rhûn lord, Chagun (2,076), riding about just outside. Inside they counted each other and came out; one step outside each counted alone and
        /// went back within an hour or two, 16 times in 124 hours. Now they come out together, and outside count the same lords their come-out counted.
        /// </summary>
        private static void ComeOutTogether0290(List<KeyValuePair<int, Move>> moves)
        {
            Runner.Reset();
            // Gwígar is castle_orc (100,100), Westoft castle_two (140,100). Outside, each stands nearly two hours from Gwígar's walls, and the enemy less than one hour from him: only who
            // could reach a lord before he is behind walls is a danger to him (guard.danger)
            const float outX = 106, outY = 103;
            var tili = Guard0290("cg1", "Tíli", 330, outX, outY);
            var lash = Guard0290("cg2", "Lashonek", 320, outX, outY);
            var alvar = Guard0290("cg3", "Alvar", 322, outX, outY);
            var alenon = Guard0290("cg4", "Alenon", 2809, outX, outY);
            var lords = new[] { tili, lash, alvar, alenon };
            int[] ids = { 9903, 9904, 9905, 9906 };
            var host = new PartyRow
            {
                Id = "p_ch0", Leader = "lord_ch0", Name = "Jamuk", Faction = "player_k", Kind = "lord", Men = 3000, ArmyMen = 3000, ArmyParties = 4, ArmyLeader = "p_ch0", ArmyStrength = 6000,
                Strength = 2000, Speed = 4, X = 109, Y = 104, Doing = "Hold", Spottable = true
            };
            var chagun = Enemy0290("ch1", "Chagun", 2076, 110, 104);
            double h0 = 97000;
            void Hour(double h, params PartyRow[] enemies)
            {
                for (int i = 0; i < lords.Length; i++)
                {
                    Follow0290(lords[i], ids[i]);
                    lords[i].X = lords[i].InSettlement != null ? 100 : outX;
                    lords[i].Y = lords[i].InSettlement != null ? 100 : outY;
                }
                Diag.Hours = h;
                Brain.OnHour(ToolWorld(h, lords.Concat(enemies).ToArray()));
            }
            Hour(h0, host);
            Runner.Start(9903, Defend0290(tili, "castle_two", "p_cg2", "p_cg3"));
            ToolOrder o2 = Defend0290(lash, "castle_two", "p_cg1", "p_cg3"); o2.Settings["turn"] = 1;
            ToolOrder o3 = Defend0290(alvar, "castle_two", "p_cg1", "p_cg2"); o3.Settings["turn"] = 2;
            Runner.Start(9904, o2);
            Runner.Start(9905, o3);
            // Alenon goes in two hours after the others, so he has not had his six hours inside when they come out: he comes out with them
            for (int k = 1; k <= 2; k++) Hour(h0 + k, host);
            Runner.Start(9906, Defend0290(alenon, "castle_orc"));
            Hour(h0 + 3, host);
            bool allIn = ids.All(id => Run0290(id)?.State == "shelter");
            // the host gone, Chagun alone rides about just outside: hour by hour, who is sheltering
            var cameOut = new Dictionary<int, double>();
            var backIn = new Dictionary<string, double>();
            double sideOut = double.NaN;
            for (int k = 4; k <= 30; k++)
            {
                Hour(h0 + k, chagun);
                foreach (int id in ids)
                {
                    ToolInstance t = Run0290(id);
                    string st = t?.State;
                    if (st != "shelter" && st != "rehaven" && !cameOut.ContainsKey(id)) cameOut[id] = h0 + k;
                    else if ((st == "shelter" || st == "rehaven") && cameOut.TryGetValue(id, out double at) && h0 + k - at <= 12 && !backIn.ContainsKey(t.Order.LordName))
                        backIn[t.Order.LordName] = h0 + k - at;
                }
                // the same lords counted outside as at the come-out: Tíli's side, the first hour he stands outside
                if (double.IsNaN(sideOut) && tili.InSettlement == null && cameOut.ContainsKey(9903))
                    sideOut = Expr.Number(ScopeFor(9903, Runner.WorldFor(ToolWorld(h0 + k, lords.Append(chagun).ToArray())))?.Call("side_strength", new object[] { "p_cg1" }));
            }
            bool together = cameOut.Count == 4 && cameOut.Values.Max() - cameOut.Values.Min() <= Runner.OutTogetherHours + 1e-6;
            string n = Notices0290();
            Check(allIn && together && backIn.Count == 0 && !n.Contains("comes out of Orc Castle") && sideOut > 3700,
                  "1 (Gwígar): four guards sheltering in one castle (3,781 together) with Chagun (2,076) outside come out together and are not sent back in, and nobody is told (guard.tells): sheltering "
                  + allIn + ", out at " + string.Join(", ", cameOut.Select(kv => kv.Key + "@+" + (kv.Value - h0))) + ", back in within 12 hours: " + (backIn.Count == 0 ? "none" : string.Join(", ", backIn.Select(kv => kv.Key + " after " + kv.Value + " hours")))
                  + "; Tíli's side outside " + ToolDef.Num(Math.Round(sideOut)) + " (was his group's 972 at most)");
            foreach (int id in ids) Runner.Ended(id, "test over");
            Runner.Reset();
        }

        /// <summary>
        /// KNOWN-FAULTS 2 (run 20261205-1200-C2, day 69: "Strength 2,076 could reach Alenon within 10 hours while he chased Chagun", and 2,076 was Chagun himself): the chase's
        /// own danger check leaves out the enemy chased and those who could join its fight, and weighs what is left against the side the strike was decided with.
        /// </summary>
        private static void ChaseDanger0290(List<KeyValuePair<int, Move>> moves)
        {
            Runner.Reset();
            var alenon = Guard0290("cd1", "Alenon", 1000, 105, 100);
            var chagun = Enemy0290("cd2", "Chagun", 700, 115, 100);
            // another lord 25 west of him: within his reach, more than join_hours from Chagun, so in no fight with Chagun
            var other = Enemy0290("cd3", "Bayar", 600, 80, 100);
            double h0 = 98000;
            Diag.Hours = h0;
            Brain.OnHour(ToolWorld(h0, alenon, chagun));
            Runner.Start(9911, Defend0290(alenon, "castle_orc"));
            bool Chases() => moves.Any(m => m.Key == 9911) && moves.Last(m => m.Key == 9911).Value is Move now && now.Verb == "engage" && now.Party == "p_cd2";
            for (int k = 1; k <= 2 && !Chases(); k++) { Diag.Hours = h0 + k; Brain.OnHour(ToolWorld(h0 + k, alenon, chagun)); }
            bool struck = Chases();
            double h1 = Diag.Hours + 1;
            Diag.Hours = h1;
            Snapshot s1 = ToolWorld(h1, alenon, chagun, other);
            Brain.OnHour(s1);
            World w = Runner.WorldFor(s1);
            IScope sc = ScopeFor(9911, w);
            object hs = 10.0;   // his reach, the most he looks ahead
            double all = Expr.Number(sc?.Call("threat_within", new object[] { "p_cd1", hs })), besides = Expr.Number(sc?.Call("threat_besides", new object[] { "p_cd2", hs }));
            double side = Expr.Number(sc?.Call("fight_side", new object[] { "p_cd2" }));
            Check(struck && Chases() && Math.Abs(all - 1300) < 1 && Math.Abs(besides - 600) < 1 && Math.Abs(side - 1000) < 1,
                  "2: a guard chasing Chagun (700) with another lord (600) come within his reach keeps chasing: the danger besides the chase is " + ToolDef.Num(besides)
                  + " (all of it " + ToolDef.Num(all) + ", which is over 1.2 times his 1,000 only with Chagun in it), against the side he struck with, " + ToolDef.Num(side)
                  + " (struck " + struck + ", still after him " + Chases() + ")");
            Runner.Ended(9911, "test over");
            Runner.Reset();
        }

        /// <summary>
        /// KNOWN-FAULTS 4 and 5: no strike at what he cannot catch within reach_hours (day 4: "Simir goes at Mirkwood Stalkers: about 24 hours to reach it", then "gave up the
        /// chase … no closer in 6 hours"), the hours stated never past reach_hours; and no strike begun from outside his area (day 9: Gaín, 84 from Mazôglod, went at a band and
        /// broke off "out of his area" in the same hour).
        /// </summary>
        private static void ReachAndArea0290(List<KeyValuePair<int, Move>> moves)
        {
            Runner.Reset();
            // a band faster than him marching away (speed 7 against his 4) toward a point far off: he would not catch it within 10 hours
            var simir = Guard0290("ra1", "Simir", 600, 100, 100);
            var stalkers = Enemy0290("ra2", "Mirkwood Stalkers", 120, 108, 100, speed: 7, kind: "bandit");
            stalkers.Doing = "GoToPoint";
            stalkers.Tx = 160; stalkers.Ty = 100;
            double h0 = 99000;
            Diag.Hours = h0;
            Brain.OnHour(ToolWorld(h0, simir, stalkers));
            Runner.Start(9921, Defend0290(simir, "castle_orc"));
            moves.Clear();
            for (int k = 1; k <= 3; k++) { Diag.Hours = h0 + k; Brain.OnHour(ToolWorld(h0 + k, simir, stalkers)); }
            World w0 = Runner.WorldFor(ToolWorld(h0 + 3, simir, stalkers));
            double c0 = Expr.Number(ScopeFor(9921, w0)?.Call("catch_hours", new object[] { "p_ra2" }));
            bool noStrike = !moves.Any(m => m.Key == 9921 && m.Value.Verb == "engage");
            // the same band standing, or slower and marching away: caught within reach, struck, the hours stated within reach_hours
            var slow = Enemy0290("ra3", "Mirkwood Stalkers", 120, 108, 100, speed: 2, kind: "bandit");
            slow.Doing = "GoToPoint";
            slow.Tx = 160; slow.Ty = 100;
            moves.Clear();
            double h1 = h0 + 10;
            for (int k = 0; k <= 3 && !moves.Any(m => m.Key == 9921 && m.Value.Verb == "engage"); k++) { Diag.Hours = h1 + k; Brain.OnHour(ToolWorld(h1 + k, simir, slow)); }
            World w1 = Runner.WorldFor(ToolWorld(Diag.Hours, simir, slow));
            double c1 = Expr.Number(ScopeFor(9921, w1)?.Call("catch_hours", new object[] { "p_ra3" }));
            bool struckSlow = moves.Any(m => m.Key == 9921 && m.Value.Verb == "engage" && m.Value.Party == "p_ra3");
            Check(noStrike && !(c0 <= 10) && struckSlow && c1 > 0 && c1 <= 10,
                  "4: a band faster than him marching away is not struck (he would catch it only where it stops, " + (double.IsNaN(c0) ? "never" : "in about " + ToolDef.Num(Math.Round(c0, 1)) + " hours") + ", past his reach_hours 10); a slower one is, caught in about "
                  + ToolDef.Num(Math.Round(c1, 1)) + " hours, within his reach_hours 10");
            Runner.Ended(9921, "test over");

            // 5: Gaín 50 from his holding (his area: 1.5 times his reach, about 42 at his pace), a band 10 from him and 40 from the holding
            Runner.Reset();
            var gain = Guard0290("ra4", "Gaín", 600, 100, 150);
            var band = Enemy0290("ra5", "Mirkwood Stalkers", 120, 100, 140, speed: 3, kind: "bandit");
            double h2 = h0 + 40;
            Diag.Hours = h2;
            Brain.OnHour(ToolWorld(h2, gain, band));
            Runner.Start(9922, Defend0290(gain, "castle_orc"));
            moves.Clear();
            for (int k = 1; k <= 3; k++) { Diag.Hours = h2 + k; Brain.OnHour(ToolWorld(h2 + k, gain, band)); }
            World w2 = Runner.WorldFor(ToolWorld(h2 + 3, gain, band));
            double area = Expr.Number(ScopeFor(9922, w2)?.Get("pace")) * 10 * 1.5;
            string n = Notices0290();
            Check(area < 50 && !moves.Any(m => m.Key == 9922 && m.Value.Verb == "engage") && !n.Contains("Gaín goes at") && !n.Contains("Gaín broke off the chase"),
                  "5: a guard outside his area (50 from his holding, his area " + ToolDef.Num(Math.Round(area)) + ") strikes no band near him, so he never begins and breaks off a chase in one hour");
            Runner.Ended(9922, "test over");
            Runner.Reset();
        }

        /// <summary>
        /// KNOWN-FAULTS 6 (run 20261205-1200-C2, day 164: "Silivren goes at Thrulza … 72% of your side", 1,490 against Silivren 593 + Táli 728 + Ulf 749, while Táli and Ulf had
        /// gone at other bands; he fought alone and lost his party): guards of the same holding don't count because they guard it. Who fights elsewhere can't come, and Thrulza weighs about
        /// 250%. Who is on his way to a band is in an attack of his own, and one that is only weighed takes nobody out of that; if he hides from Thrulza meanwhile he would be called (orders.all-help) and
        /// counts, as one riding beside him does (orders.our-side). Which of the two they do in that hour is their own orders' affair, so both are right here.
        /// </summary>
        private static void StrikeSide0290(List<KeyValuePair<int, Move>> moves)
        {
            Runner.Reset();
            var silivren = Guard0290("ss1", "Silivren", 593, 100, 96);
            var tali = Guard0290("ss2", "Táli", 728, 112, 100);
            var ulf = Guard0290("ss3", "Ulf", 749, 88, 100);
            var raiders1 = Enemy0290("ss4", "Gundabad Orc Raiders", 150, 115, 100, speed: 3, kind: "bandit");
            var raiders3 = Enemy0290("ss5", "Gundabad Orc Raiders", 150, 85, 100, speed: 3, kind: "bandit");
            var thrulza = Enemy0290("ss6", "Thrulza", 1490, 100, 88, speed: 4);
            double h0 = 100000;
            Diag.Hours = h0;
            Brain.OnHour(ToolWorld(h0, silivren, tali, ulf, raiders1, raiders3));
            Runner.Start(9932, Defend0290(tali, "castle_orc", "p_ss1", "p_ss3"));
            Runner.Start(9933, Defend0290(ulf, "castle_orc", "p_ss1", "p_ss2"));
            for (int k = 1; k <= 3; k++) { Diag.Hours = h0 + k; Brain.OnHour(ToolWorld(h0 + k, silivren, tali, ulf, raiders1, raiders3)); }
            bool off = Run0290(9932)?.State == "strike" && Run0290(9933)?.State == "strike";
            double h1 = h0 + 4;
            Diag.Hours = h1;
            Brain.OnHour(ToolWorld(h1, silivren, tali, ulf, raiders1, raiders3, thrulza));
            Runner.Start(9931, Defend0290(silivren, "castle_orc", "p_ss2", "p_ss3"));
            World w = Runner.WorldFor(ToolWorld(h1, silivren, tali, ulf, raiders1, raiders3, thrulza));
            double called = Expr.Number(ScopeFor(9931, w)?.Call("fight_odds", new object[] { "p_ss6" }));
            // the same hour with both already fighting those bands: nobody comes
            BattleRow Fight(PartyRow ours, PartyRow band) => new BattleRow
            {
                Key = band.Id + "@" + h1, Kind = "field", X = ours.X, Y = ours.Y, StartHours = h1,
                Attackers = new BattleSideRow { Leader = band.Id, Faction = band.Faction, Healthy = band.Men, StartHealthy = band.Men, Power = 1f, Advantage = 1f, Morale = 60f, Parties = { band.Id } },
                Defenders = new BattleSideRow { Leader = ours.Id, Faction = "orcs", Healthy = ours.Men, StartHealthy = ours.Men, Power = 1f, Advantage = 1f, Morale = 60f, Parties = { ours.Id } }
            };
            tali.InBattle = ulf.InBattle = raiders1.InBattle = raiders3.InBattle = true;
            Snapshot fighting = ToolWorld(h1, silivren, tali, ulf, raiders1, raiders3, thrulza);
            fighting.Battles.Add(Fight(tali, raiders1));
            fighting.Battles.Add(Fight(ulf, raiders3));
            double odds = Expr.Number(ScopeFor(9931, Runner.WorldFor(fighting))?.Call("fight_odds", new object[] { "p_ss6" }));
            tali.InBattle = ulf.InBattle = raiders1.InBattle = raiders3.InBattle = false;
            // the same hour with Táli and Ulf riding the loop beside him: they count
            foreach (int id in new[] { 9932, 9933 }) Runner.Ended(id, "test over");
            var tali2 = Guard0290("ss2", "Táli", 728, 101, 97);
            var ulf2 = Guard0290("ss3", "Ulf", 749, 99, 97);
            Runner.Start(9934, Defend0290(tali2, "castle_orc", "p_ss1", "p_ss3"));
            Runner.Start(9935, Defend0290(ulf2, "castle_orc", "p_ss1", "p_ss2"));
            World w2 = Runner.WorldFor(ToolWorld(h1, silivren, tali2, ulf2, thrulza));
            double odds2 = Expr.Number(ScopeFor(9931, w2)?.Call("fight_odds", new object[] { "p_ss6" }));
            Check(off && odds > 2.3 && odds < 2.7 && (called > 0.65 && called < 0.8 || called > 2.3 && called < 2.7) && odds2 > 0.65 && odds2 < 0.8,
                  "6 (Silivren's hour): with Táli and Ulf fighting other bands, Thrulza (1,490) weighs " + ToolDef.Num(Math.Round(odds * 100)) + "% of his side (was 72%: they counted as guards of the same holding); "
                  + "on their way to those bands, or hiding from him: " + ToolDef.Num(Math.Round(called * 100)) + "%; with them riding the loop beside him " + ToolDef.Num(Math.Round(odds2 * 100)) + "% (Táli and Ulf at other bands: " + off + ")");
            foreach (int id in new[] { 9931, 9934, 9935 }) Runner.Ended(id, "test over");
            Runner.Reset();
        }

        /// <summary>
        /// KNOWN-FAULTS 8 (run 20261205-1200-C2: Alenon led an army of about 1,750 under a guard order from day 125 to 141 and never weighed an enemy; once it ended he struck 11
        /// times within hours): in_army is marching in another lord's army; its leader weighs enemies and strikes. An army order's own rule reads leads_army.
        /// </summary>
        private static void ArmyLeader0290(List<KeyValuePair<int, Move>> moves)
        {
            Runner.Reset();
            var alenon = Guard0290("al1", "Alenon", 700, 104, 100);
            alenon.ArmyLeader = "p_al1"; alenon.ArmyMen = 1200; alenon.ArmyParties = 3; alenon.ArmyStrength = 1750;
            var called = Guard0290("al2", "Skraa", 300, 120, 100);
            called.ArmyLeader = "p_al1";   // called into Alenon's army, still on his way
            var scout = Enemy0290("al3", "Halbarad", 300, 110, 100);
            double h0 = 101000;
            Diag.Hours = h0;
            Brain.OnHour(ToolWorld(h0, alenon, called));
            Runner.Start(9941, Defend0290(alenon, "castle_orc"));
            Runner.Start(9942, Defend0290(called, "castle_orc"));
            World w = Runner.WorldFor(ToolWorld(h0, alenon, called));
            bool leaderIn = Expr.Truthy(ScopeFor(9941, w)?.Get("in_army")), leads = Expr.Truthy(ScopeFor(9941, w)?.Get("leads_army")), calledIn = Expr.Truthy(ScopeFor(9942, w)?.Get("in_army"));
            moves.Clear();
            for (int k = 1; k <= 3 && !moves.Any(m => m.Key == 9941 && m.Value.Verb == "engage"); k++) { Diag.Hours = h0 + k; Brain.OnHour(ToolWorld(h0 + k, alenon, called, scout)); }
            bool strikes = moves.Any(m => m.Key == 9941 && m.Value.Verb == "engage" && m.Value.Party == "p_al3");
            ToolDef gather = Library.Get("gather");
            Check(!leaderIn && leads && calledIn && strikes && gather.Json.Contains("not leads_army") && !gather.Json.Contains("in_army"),
                  "8: an army's leader is not in_army (leads_army is true), a lord called into his army is; the leader's guard order weighs an enemy and strikes it ("
                  + leaderIn + ", " + leads + ", " + calledIn + ", " + strikes + "); gather's broken-army rule reads leads_army");
            foreach (int id in new[] { 9941, 9942 }) Runner.Ended(id, "test over");
            Runner.Reset();
        }

        /// <summary>
        /// KNOWN-FAULTS 10 (run 20261205-1200-C2, day 94: "Glad Thaw has 7.6 days of food and is 171 hours from Alenon, who goes to feed it", then 73 hours later "done feeding Glad
        /// Thaw" though he never got there): no trip that cannot arrive within its 72 hours, and a trip ended by them says so.
        /// </summary>
        private static void FoodTrips0290(List<KeyValuePair<int, Move>> moves)
        {
            Runner.Reset();
            Snapshot Hungry(double h, params PartyRow[] parties)
            {
                Snapshot s = ToolWorld(h, parties);
                SettlementRow c = s.SettlementById["castle_orc"];
                c.Food = 60; c.FoodCap = 600; c.FoodPerDay = 30;
                return s;
            }
            // far: about 300 from the holding, over 72 hours at his pace
            var far = Guard0290("fd1", "Alenon", 600, 100, 400);
            far.FoodItems = 300; far.FoodEats = 10;
            double h0 = 102000;
            Diag.Hours = h0;
            Brain.OnHour(Hungry(h0, far));
            Runner.Start(9951, Defend0290(far, "castle_orc"));
            for (int k = 1; k <= 3; k++) { Diag.Hours = h0 + k; Brain.OnHour(Hungry(h0 + k, far)); }
            double fh = Expr.Number(ScopeFor(9951, Runner.WorldFor(Hungry(h0 + 3, far)))?.Call("feed_hours", new object[] { "castle_orc" }));
            bool noTrip = !moves.Any(m => m.Key == 9951 && m.Value.Verb == "supply");
            Runner.Ended(9951, "test over");
            // near: a trip begun, the lord never gets in; after 72 hours it ends, and nobody is told (guard.tells)
            Runner.Reset();
            var near = Guard0290("fd2", "Feren", 600, 100, 110);
            near.FoodItems = 300; near.FoodEats = 10;
            double h1 = h0 + 10;
            Diag.Hours = h1;
            Brain.OnHour(Hungry(h1, near));
            Runner.Start(9952, Defend0290(near, "castle_orc"));
            double began = double.NaN, ended = double.NaN;
            int mark = Notices0290().Length;
            for (int k = 1; k <= 90 && double.IsNaN(ended); k++)
            {
                Diag.Hours = h1 + k;
                Brain.OnHour(Hungry(h1 + k, near));
                bool rides = moves.Any(m => m.Key == 9952) && moves.Last(m => m.Key == 9952).Value.Verb == "supply";
                if (double.IsNaN(began) && rides) began = h1 + k;
                if (!double.IsNaN(began) && !rides) ended = h1 + k;
            }
            string n = Notices0290().Substring(mark);
            Check(fh > 72 && noTrip && !double.IsNaN(began) && ended - began >= 71 && ended - began <= 75 && !n.Split('\n').Any(l => l.Contains("Feren") && !l.Contains("has not moved for") && !l.Contains("has not set out on")),   // that he stands still, or hasn't set out, is told of any lord
                  "10: no food trip from " + ToolDef.Num(Math.Round(fh)) + " hours away (over its 72); a trip not there after 72 hours is given up, and nobody is told of either (no trip " + noTrip + ", ended after " + ToolDef.Num(Math.Round(ended - began)) + " hours; told: " + string.Join(" / ", n.Split('\n').Where(l => l.Contains("Feren"))) + ")");
            Runner.Ended(9952, "test over");
            Runner.Reset();
        }

        /// <summary>
        /// KNOWN-FAULTS 47 (doctrine run, day 155: "Strength 38,799 could reach Aragorn within 9.59 hours", Yurzal's host 28.2 away standing still, about 33 hours at its own
        /// pace): the guard's danger counts what could reach him by the march clock, each enemy at its own pace; so does the strength "near" a holding an enemy marches on.
        /// </summary>
        private static void MarchClockDanger0290(List<KeyValuePair<int, Move>> moves)
        {
            Runner.Reset();
            var aragorn = Guard0290("mc1", "Galenor", 900, 142, 100, speed: 5);
            double h0 = 103000;
            Diag.Hours = h0;
            Brain.OnHour(ToolWorld(h0, aragorn));
            Runner.Start(9956, Defend0290(aragorn, "castle_two"));
            World w0 = Runner.WorldFor(ToolWorld(h0, aragorn));
            IScope sc0 = ScopeFor(9956, w0);
            double pace = Expr.Number(sc0?.Get("pace")), hs = Expr.Number(sc0?.Get("hs"));
            // the host stands where the old radius (his own pace times hs) reaches, at 95% of it
            float d = (float)(pace * hs * 0.95);
            var host = new PartyRow
            {
                Id = "p_mc2", Leader = "lord_mc2", Name = "Yurzal", Faction = "player_k", Kind = "lord", Men = 20000, ArmyMen = 20000, ArmyParties = 30, ArmyLeader = "p_mc2", ArmyStrength = 38799,
                Strength = 2000, Speed = 1.0f, X = 142 + d, Y = 100, Doing = "Hold", Spottable = true
            };
            moves.Clear();
            Diag.Hours = h0 + 1;
            Snapshot s1 = ToolWorld(h0 + 1, aragorn, host);
            Brain.OnHour(s1);
            World w = Runner.WorldFor(s1);
            IScope sc = ScopeFor(9956, w);
            double oldWay = Expr.Number(sc?.Call("threat_near", new object[] { "p_mc1", pace * hs })), byClock = Expr.Number(sc?.Call("threat_within", new object[] { "p_mc1", hs }));
            double hostHours = w.HoursFor(host, "p_mc1");
            double nearOld = Expr.Number(sc?.Call("threat_near", new object[] { "castle_two", pace * 20 })), nearClock = Expr.Number(sc?.Call("threat_within", new object[] { "castle_two", 20.0 }));
            string n = Notices0290();
            Check(oldWay >= 38799 && byClock == 0 && hostHours > hs * 1.25 && !n.Contains("38,799 could reach Galenor") && Run0290(9956)?.State != "shelter" && nearOld >= 38799 && nearClock == 0,
                  "47: a host of 38,799 standing " + ToolDef.Num(Math.Round(d, 1)) + " away, " + ToolDef.Num(Math.Round(hostHours, 1)) + " hours at its own pace, is no danger within his " + ToolDef.Num(Math.Round(hs, 1))
                  + " hours (by the march clock " + ToolDef.Num(byClock) + "; by his own pace's radius it was " + ToolDef.Num(oldWay) + "), nor 'near' his holding within 20 hours ("
                  + ToolDef.Num(nearClock) + ", was " + ToolDef.Num(nearOld) + "); state " + Run0290(9956)?.State);
            // and one that can reach him in time still counts, at its own pace
            host.Speed = 6;
            Snapshot s2 = ToolWorld(h0 + 1, aragorn, host);
            double fast = Expr.Number(ScopeFor(9956, Runner.WorldFor(s2))?.Call("threat_within", new object[] { "p_mc1", hs }));
            Check(fast >= 38799, "47: the same host at speed 6, able to reach him within his hours, counts (" + ToolDef.Num(fast) + ")");
            Runner.Ended(9956, "test over");
            Runner.Reset();
        }

        /// <summary>
        /// KNOWN-FAULTS 57 (facts run 20261206-0712-C2: 451 caution 0 warnings, 57 sent, 9 wakes with nothing else): the warning goes in the order's receipt, never in a notice of
        /// its own.
        /// </summary>
        private static void CautionReceipt0290()
        {
            Runner.Reset();
            var bolg = Guard0290("cz1", "Ufthak", 600, 104, 100);
            double h0 = 104000;
            Diag.Hours = h0;
            Brain.OnHour(ToolWorld(h0, bolg));
            int before = Notices0290().Split('\n').Count(l => l.Contains("has caution 0"));
            ToolOrder o = Defend0290(bolg, "castle_orc");
            o.Settings["caution"] = 0;
            Runner.Start(9957, o);
            Channel ch = AgentChannel.For("orcs");
            ch.Receipt(new AgentChannel.AgentOrder { Poke = -1, File = "poke-9957", Index = 0, Lord = bolg.Leader, Do = "defend", At = "castle_orc", ToolRun = 9957, Received = DateTime.Now },
                       "applied", "Ufthak defend Orc Castle", h0);
            Files.FlushAll();
            string receipts = ReadIf(Path.Combine(ch.Dir, "receipts.log"));
            string last = receipts.Split('\n').LastOrDefault(l => l.Contains("poke-9957")) ?? "";
            int after = Notices0290().Split('\n').Count(l => l.Contains("has caution 0"));
            // a guard has a bar for shelter of his own, which caution 0 leaves as it is, so nothing may say that he never shelters
            Check(last.Contains("APPLIED") && !last.Contains("never shelters") && after == before && Runner.TakeReceiptNote(9957) == null,
                  "57: a guard's order with caution 0 isn't said to keep him out of every shelter (" + last.Trim() + "), nor in a notice of its own (" + (after - before) + " new)");
            Runner.Ended(9957, "test over");
            // under an order without such a bar he really never shelters
            var go = new ToolOrder { Tool = "goto", Lord = bolg.Leader, LordName = bolg.Name, Party = bolg.Id, At = "castle_two", Realm = "orcs" };
            go.Settings["caution"] = 0;
            Runner.Start(9958, go);
            ch.Receipt(new AgentChannel.AgentOrder { Poke = -1, File = "poke-9958", Index = 0, Lord = bolg.Leader, Do = "goto", At = "castle_two", ToolRun = 9958, Received = DateTime.Now }, "applied", "Ufthak goto Orc Keep", h0);
            Files.FlushAll();
            last = ReadIf(Path.Combine(ch.Dir, "receipts.log")).Split('\n').LastOrDefault(l => l.Contains("poke-9958")) ?? "";
            after = Notices0290().Split('\n').Count(l => l.Contains("has caution 0"));
            Check(last.Contains("APPLIED") && last.Contains("Note: Ufthak's goto order has caution 0, so he never shelters") && after == before && Runner.TakeReceiptNote(9958) == null,
                  "57: an order's caution 0 warning is in its receipt (" + last.Trim() + "), not a notice of its own (" + (after - before) + " new)");
            Runner.Ended(9958, "test over");
            Runner.Reset();
        }
    }
}
