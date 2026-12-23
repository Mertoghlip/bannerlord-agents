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
        /// Dec 23: lords sent to relieve one place are weighed together. Two of 400, 900 inside and 1,000 in the camp are 1,700, and the defenders would come out (more than 1.5 times
        /// 1,000); each was asked alone whether they would, so both waited. And 607 and 611 standing side by side, half a day from a camp of 1,013, each waited for the other, since a
        /// lord still waiting counted only within join_hours of the camp now. One much farther off, or slower, still doesn't count as if he were there.
        /// </summary>
        private static void ReliefTogetherTests()
        {
            Action<int, Move> sink = Runner.MoveSink;
            Action<int, string> release = Runner.ReleaseSink;
            var moves = new List<KeyValuePair<int, Move>>();
            var said = new List<KeyValuePair<int, string>>();
            Runner.MoveSink = (id, m) => moves.Add(new KeyValuePair<int, Move>(id, m));
            Runner.ReleaseSink = (id, why) => { };
            try { ReliefTogether(moves); }
            finally
            {
                foreach (int id in Enumerable.Range(9700, 100)) Runner.Ended(id, "test over");
                Runner.MoveSink = sink;
                Runner.ReleaseSink = release;
            }
        }

        private static void ReliefTogether(List<KeyValuePair<int, Move>> moves)
        {
            const double Slow = 1.2;
            int next = 9700;
            double hour = 60000;
            PartyRow Ours(string id, double strength, float x, float y = 100, double speed = 4, string inside = null) => new PartyRow
            {
                Id = "p_" + id, Leader = "lord_" + id, Name = id, Faction = "orcs", Kind = "lord", Men = (int)(strength * 0.75), SizeLimit = 900, Strength = (float)strength, Speed = (float)speed,
                FoodDays = 20, X = x, Y = y, InSettlement = inside, Doing = "Hold", Spottable = true, Gold = 9000
            };
            PartyRow Camped(string id, double strength, float x = 101, float y = 102) => new PartyRow
            {
                Id = "p_" + id, Leader = "lord_" + id, Name = id, Faction = "player_k", Kind = "lord", Men = (int)(strength * 0.75), SizeLimit = 2000, Strength = (float)strength, Speed = 4, FoodDays = 20,
                X = x, Y = y, Besieging = "castle_orc", Doing = "BesiegeSettlement", TargetSettlement = "castle_orc", Spottable = true
            };
            // one hour of a siege of Orc Castle by the party named first among the enemies, its garrison so strong
            Snapshot Siege(double garrison, params PartyRow[] ps)
            {
                hour += 1;
                Diag.Hours = hour;
                Snapshot s = ToolWorld(hour, ps);
                SettlementRow c = s.SettlementById["castle_orc"];
                PartyRow first = ps.FirstOrDefault(p => p.Besieging == "castle_orc");
                if (first != null) { c.BesiegedBy = "player_k"; c.Besieger = first.Id; }
                c.GarrisonStrength = (float)garrison;
                return s;
            }
            int Order(string tool, PartyRow r, string at = "castle_orc", string target = null, Action<ToolOrder> more = null)
            {
                var o = new ToolOrder { Tool = tool, Lord = r.Leader, LordName = r.Name, Party = r.Id, At = at, Target = target, Realm = "orcs" };
                more?.Invoke(o);
                Runner.Start(++next, o);
                return next;
            }
            Move? Last(int id) => moves.Where(m => m.Key == id).Select(m => (Move?)m.Value).LastOrDefault();
            bool Strikes(int id, string foe = "p_camp") => Last(id)?.Verb == "engage" && Last(id)?.Party == foe;
            double Ask(int id, Snapshot s, string fn, string of) => Expr.Number(ScopeFor(id, Runner.WorldFor(s))?.Call(fn, new object[] { of }));
            void Done() { for (int id = 9700; id <= next; id++) Runner.Ended(id, "test over"); }
            string Notices() { Files.FlushAll(); return ReadIf(Path.Combine(Brain.Dir, "notices.jsonl")); }
            // both numbers the agent hears, and the odds, in one line
            string Told(int id, Snapshot s) => "relief_strength " + Ask(id, s, "relief_strength", "castle_orc") + ", fight_side " + Ask(id, s, "fight_side", "p_camp") + ", fight_odds " + ToolDef.Num(Math.Round(Ask(id, s, "fight_odds", "p_camp"), 2));
            bool Agree(int id, Snapshot s, double side) => Math.Abs(Ask(id, s, "relief_strength", "castle_orc") - side) < 0.5 && Math.Abs(Ask(id, s, "fight_side", "p_camp") - side) < 0.5;

            // 1. two lords of 400 near the camp, 900 inside, 1,000 besieging: together 1,700, over the 1,500 at which those inside come out
            PartyRow camp = Camped("camp", 1000), a = Ours("Grishnakh", 400, 112), b = Ours("Ugluk", 400, 113);
            Snapshot s1 = Siege(900, camp, a, b);
            Brain.OnHour(s1);
            int ia = Order("relieve", a);
            bool aloneWaits = !Strikes(ia) && Agree(ia, s1, 400);
            int ib = Order("relieve", b);
            bool second = Strikes(ib);
            bool agree = Agree(ia, s1, 1700) && Agree(ib, s1, 1700);
            Brain.OnHour(Siege(900, camp, a, b));
            Check(aloneWaits && second && Strikes(ia) && agree, "relief together: two lords of 400 with 900 inside strike a camp of 1,000 together, though either alone waits (" + aloneWaits + ", " + second + ", " + Strikes(ia) + "; " + Told(ia, s1) + ")");
            // the numbers, not the words: those are the order's own
            string word = Notices().Split('\n').LastOrDefault(l => l.Contains("Ugluk") && l.Contains("1,700")) ?? "";
            Check(word.Contains("400") && word.Contains("1,000"), "relief together: the word to the agent gives the strength it was decided with, the lord's own and the camp's (" + (word.Length > 0 ? (string)JObject.Parse(word)["text"] ?? word : "not said") + ")");
            Done();

            // 2. just under the bar the defenders stay in: 299 and 300 with 900 are 1,499
            a = Ours("Grishnakh", 299, 112); b = Ours("Ugluk", 300, 113);
            Snapshot s2 = Siege(900, camp, a, b);
            Brain.OnHour(s2);
            ia = Order("relieve", a); ib = Order("relieve", b);
            Brain.OnHour(Siege(900, camp, a, b));
            Check(!Strikes(ia) && !Strikes(ib) && Agree(ia, s2, 599), "relief together: with the defenders under 1.5 times the camp they are not counted, and both wait (" + Told(ia, s2) + ")");
            Done();

            // 3. side by side half a day away, nobody inside: 607 and 611 against 1,013
            camp = Camped("camp", 1013); a = Ours("Grishnakh", 607, 139); b = Ours("Ugluk", 611, 140);
            Snapshot s3 = Siege(0, camp, a, b);
            Brain.OnHour(s3);
            double away = Ask(Order("hold", a, null), s3, "hours_to", "p_camp");
            ia = Order("relieve", a); bool alone3 = !Strikes(ia);
            ib = Order("relieve", b);
            Brain.OnHour(Siege(0, camp, a, b));
            Check(away > 9 && away < 16 && alone3 && Strikes(ia) && Strikes(ib) && Agree(ib, s3, 1218), "relief together: two side by side, " + ToolDef.Num(Math.Round(away)) + " hours from the camp, set out together (" + Told(ib, s3) + ")");
            Done();

            // 4. one much farther off is not counted, and one as near but far slower neither: the other waits for him; once he is near enough, both go
            a = Ours("Grishnakh", 607, 139); b = Ours("Ugluk", 611, 215);
            Snapshot far = Siege(0, camp, a, b);
            Brain.OnHour(far);
            ia = Order("relieve", a); ib = Order("relieve", b);
            Brain.OnHour(Siege(0, camp, a, b));
            bool farWaits = !Strikes(ia) && Agree(ia, far, 607);
            string farTold = Told(ia, far) + ", " + ToolDef.Num(Math.Round(Ask(ib, far, "hours_to", "p_camp"))) + " hours away";
            // the far one himself counts the near one, who can be there long before him: he sets out, and the near one goes when he has come close
            bool farGoes = Strikes(ib) && Agree(ib, far, 1218);
            int hours = 0;
            for (; hours < 40 && !Strikes(ia); hours++) { b.X -= 3; Brain.OnHour(Siege(0, camp, a, b)); }
            // alone at first he would fight some eleven hours, so the other must be there by the middle of that: under six hours behind him (join_hours would be 8)
            Snapshot met = Siege(0, camp, a, b);
            double behind = Ask(ib, met, "hours_to", "p_camp") - Ask(ia, met, "hours_to", "p_camp");
            Check(farWaits && farGoes && hours > 5 && Strikes(ia) && behind > 3 && behind < 6.5,
                  "relief together: one much farther off is not counted as if he were there (" + farTold + "); he rides for the camp, and the nearer one strikes once he is " + ToolDef.Num(Math.Round(behind, 1))
                  + " hours behind");
            // on his way, he is not turned back by it: one on the march counts up to join_hours behind him, as before
            b.X = a.X + 22;
            Snapshot onTheWay = Siege(0, camp, a, b);
            Check(Agree(ia, onTheWay, 1218), "relief together: once on his way, one up to join_hours behind him still counts, as before (" + Told(ia, onTheWay) + ")");
            Done();
            a = Ours("Grishnakh", 607, 139); b = Ours("Ugluk", 611, 139, 101, Slow);
            Snapshot slow = Siege(0, camp, a, b);
            Brain.OnHour(slow);
            ia = Order("relieve", a); ib = Order("relieve", b);
            Brain.OnHour(Siege(0, camp, a, b));
            Check(!Strikes(ia) && Agree(ia, slow, 607) && Agree(ib, slow, 1218), "relief together: one beside him but far slower (" + ToolDef.Num(Math.Round(Ask(ib, slow, "hours_to", "p_camp"))) + " hours) is not counted, though the slower counts the quicker (" + Told(ia, slow) + ")");
            Done();

            // 5. who else counts: a lord waiting inside another castle; not one sheltering, in a battle, on another order at the place, guarding it from afar, or relieving another place
            // an agent's own order at the place, in the language: it waits there and attacks what it names
            ToolDef Own(string name, string foe) => ToolDef.FromJson("{\"tool\": \"" + name + "\", \"kind\": \"army\", \"about\": \"Waits, then attacks.\", \"calls_back\": \"it is done\", \"at\": \"own_fort\", \"start\": \"watch\", \"states\": {"
                + "\"watch\": {\"about\": \"watching {at}\", \"do\": \"hold\", \"when\": [{\"if\": \"hours_in_state >= 200\", \"go\": \"strike\"}]}, "
                + "\"strike\": {\"about\": \"striking\", \"do\": \"engage " + foe + "\", \"when\": [{\"if\": \"hours_in_state >= 48\", \"go\": \"over\"}]}, \"over\": {\"about\": \"done\", \"end\": \"hold\"}}}", name, "orcs");
            double With(Action<PartyRow> change, string tool = "relieve", string at = "castle_orc", string where = null, string target = null, ToolDef own = null)
            {
                PartyRow x = Ours("Grishnakh", 607, 139), y = Ours("Ugluk", 611, 140, 100, 4, where);
                change?.Invoke(y);
                Snapshot s = Siege(0, camp, x, y);
                Brain.OnHour(s);
                int other = Order(own?.Name ?? tool, y, at, target, o => o.Def = own), mine = Order("relieve", x);
                double side = Ask(mine, s, "fight_side", "p_camp"), told = Ask(mine, s, "relief_strength", "castle_orc");
                Done();
                return Math.Abs(side - told) < 0.5 ? side : double.NaN;
            }
            double insideOther = With(null, where: "castle_two"), battle = With(y => y.InBattle = true), garrison = With(null, "garrison"), guard = With(null, "defend"), hunter = With(null, own: Own("road_watch", "easiest_enemy_near(at, 20)")), breaker = With(null, own: Own("siege_breaker", "besieger(at)")), elsewhere = With(null, at: "castle_two"),
                   aimedFar = With(null, "engage", null, null, "p_camp"), follower = With(null, "follow", null, null, "p_Grishnakh");
            Check(insideOther == 1218 && aimedFar == 1218 && follower == 1218 && breaker == 1218, "relief together: a lord waiting inside another castle, one sent at the besieger himself, one marching with him and one on an agent's own order to break the siege count ("
                  + insideOther + ", " + aimedFar + ", " + follower + ", " + breaker + ")");
            Check(battle == 607 && garrison == 607 && guard == 607 && hunter == 607 && elsewhere == 607,
                  "relief together: one in a battle, one on a garrison order there, a guard of the place half a day off, one on an agent's own order there that attacks others and one relieving another place don't (" + battle + ", " + garrison + ", " + guard + ", " + hunter + ", " + elsewhere + ")");

            // 6. a lord inside the besieged place is one of its defenders, once
            a = Ours("Grishnakh", 700, 112); b = Ours("Muzgash", 300, 100, 100, 4, "castle_orc"); camp = Camped("camp", 1000);
            Snapshot s6 = Siege(600, camp, a, b);
            Brain.OnHour(s6);
            ib = Order("relieve", b); ia = Order("relieve", a);
            Check(Strikes(ia) && Agree(ia, s6, 1600), "relief together: a lord inside the besieged place, on the same order, counts once, with the garrison (" + Told(ia, s6) + ")");
            Done();

            // 7. two besiegers, and a lord sent at the second of them: it is one camp and one battle
            PartyRow camp2 = Camped("camp2", 500, 99, 102);
            camp = Camped("camp", 1000); a = Ours("Grishnakh", 800, 139); b = Ours("Ugluk", 800, 140);
            Snapshot s7 = Siege(0, camp, camp2, a, b);
            Brain.OnHour(s7);
            ib = Order("engage", b, null, "p_camp2"); ia = Order("relieve", a);
            Check(Strikes(ia) && Agree(ia, s7, 1600), "relief together: one sent at another lord of the same camp counts (" + Told(ia, s7) + ")");
            Done();
        }

        /// <summary>SmokeTest --relief-together: these checks alone, in seconds.</summary>
        private static int ReliefTogetherAlone()
        {
            string root = Path.Combine(Path.GetTempPath(), "relief-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", root);
            return ReliefTogetherAloneRun(root);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int ReliefTogetherAloneRun(string root)
        {
            Diag.StartLaunch();
            Settings.Notify = false;
            Settings.Agent = "shadow";
            Settings.AgentDir = Path.Combine(root, "agent");
            Live.CampaignRunning = true;
            Directory.CreateDirectory(Path.Combine(Settings.AgentDir, "orders"));
            Brain.Reset("smoketest", double.NaN, "orcs", new List<ChronicleEntry>());
            ReliefTogetherTests();
            Console.WriteLine(_failures == 0 ? "\nALL RELIEF CHECKS PASSED" : "\n" + _failures + " CHECK(S) FAILED");
            return _failures == 0 ? 0 : 1;
        }
    }
}
