using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BannerlordAgents;
using BannerlordAgents.Tools;
using Newtonsoft.Json.Linq;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// The harass order's in-and-out loop (doctrine run 20261205-2232-C2, day 150 at Irongap): with a swarm of Dol Guldur lords of 200 to 650 by the place, the
        /// four harassers of about 900 went into Garthness and came out again every 3 to 4 hours for some 20 hours (Mazgûth fell back, turned back, fell back, turned
        /// back, sheltered and came out). Three causes: the danger window (the hours to the nearest fort and 2) was worked out again every hour while he sheltered, so at
        /// the walls it shrank to 2 hours and the danger seemed to pass; he came out after 3 hours at 0.8 of the bar, with no margin like the guard order's; and he
        /// came out alone while his partners stayed in. The old danger rule's extra term (every enemy lord within join_hours) hid the first cause most of the time;
        /// the march clock's (Dec 7, KNOWN-FAULTS 47) does not. Since the fix: the window he went in with stands, he comes out no sooner than 6 hours after, at 6 tenths
        /// of the bar, only once the danger by the place he goes back to has passed as well, against the side he will have outside, and with a partner who comes out
        /// of the same holding; and every danger test is by the march clock. A strong force that stays by the place keeps him away until withdraw sends him home.
        /// The scene is played twice, with the frozen harass (Fixtures/harass-0.28.json) and the new one: the harasser moved each hour as his order says.
        /// </summary>
        private static void Harass0291Tests()
        {
            ToolDef now = Library.Get("harass");
            ToolDef old = ToolDef.FromJson(File.ReadAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Fixtures", "harass-0.28.json")), "harass");
            Check(old.Valid, "the frozen harass reads, to play the Irongap scene with it: " + string.Join("; ", old.Problems));
            double dh = Library.DangerHours.Default;
            Library.DangerHours.Default = 3;
            try
            {
                // 1. the swarm stays by the place
                string oldTrace = HarassScene(old, 9881, 40, -1, out int oldIns, out int oldOuts, out string oldEnd);
                string newTrace = HarassScene(now, 9882, 40, -1, out int newIns, out int newOuts, out string newEnd);
                Check(oldOuts >= 2, "the Irongap loop with the frozen harass: a swarm of 1,800 by Fornost that never leaves, and the harasser of 900 goes away and comes back "
                      + oldOuts + " times in 40 hours (" + oldTrace + ")");
                Check(newIns == 1 && newOuts == 0 && newEnd == "on guard" && GivesUpHour(newTrace) <= 26,
                      "the same with the new harass: he goes away once, stays away while the swarm stays by the place, and when withdraw's 12 hours are up he gives up and goes on guard (harass.goes-home) ("
                      + newIns + " away, " + newOuts + " back, ends in " + newEnd + ": " + newTrace + ")");

                // 2. the swarm marches off after 8 hours: he comes back, once, and no sooner than 6 hours after he went
                string leftTrace = HarassScene(now, 9883, 40, 8, out int leftIns, out int leftOuts, out string leftEnd, out double firstIn, out double firstOut);
                Check(leftIns == 1 && leftOuts == 1 && firstOut - firstIn >= 6 && leftEnd != "on guard",
                      "once the swarm has gone he comes back to harassing, once, " + ToolDef.Num(Math.Round(firstOut - firstIn, 1)) + " hours after he went (" + leftTrace + ")");

                // 3. a harasser still on his way, 30 from Fornost, shelters before he ever reached its ground: he gives up after twice withdraw_hours, not 12 hours. The swarm
                // stands on his side of the walls, or by day, when he sees it as slower to reach him, he comes within the 12 of the place that count as having been there
                string wayTrace = HarassScene(now, 9884, 48, -1, out int wayIns, out int wayOuts, out string wayEnd, out double wayIn, out double wayOut, startX: 140, swarmX: -7);
                Check(wayIns == 1 && wayOuts == 0 && wayEnd == "on guard" && GivesUpHour(wayTrace) >= 23,
                      "a harasser kept from ever reaching the place's ground gives his harassing up after a day sheltering, not half a day (" + wayTrace + ")");
            }
            finally
            {
                Library.SwapForTest("harass", now);
                Library.DangerHours.Default = dh;
                Runner.Reset();
            }

            // with what margin he comes back, that the enemies by the place count too, and that partners come out together (harass.comes-back, guard.out-together): OrderHarass.cs
        }

        /// <summary>The hour of the scene in which he gave the harassing up.</summary>
        private static double GivesUpHour(string trace)
        {
            foreach (string part in trace.Split(new[] { ", " }, StringSplitOptions.None))
                if (part.Contains("on guard") && double.TryParse(part.Substring(0, part.IndexOf('h')), out double k)) return k;
            return double.NaN;
        }

        private static string HarassScene(ToolDef def, int id, int hours, int swarmLeavesAt, out int ins, out int outs, out string end)
            => HarassScene(def, id, hours, swarmLeavesAt, out ins, out outs, out end, out _, out _);

        private static string HarassScene(ToolDef def, int id, int hours, int swarmLeavesAt, out int ins, out int outs, out string end, out double firstIn, out double firstOut, float startX = 158, float swarmX = 0)
        {
            Library.SwapForTest("harass", def);
            Runner.Reset();
            var last = new Dictionary<int, Move>();
            Action<int, Move> keptMove = Runner.MoveSink;
            Action<int, string> keptRelease = Runner.ReleaseSink;
            Runner.MoveSink = (i, m) => last[i] = m;
            Runner.ReleaseSink = (i, why) => { };
            bool onGuard = false;
            Action<int, JObject> keptThen = Runner.ThenSink;
            Runner.ThenSink = (i, then) => { if (i == id && (string)then["do"] == "defend") onGuard = true; };
            var trace = new List<string>();
            ins = 0; outs = 0; end = null; firstIn = double.NaN; firstOut = double.NaN;
            try
            {
                // Fornost (castle_men) at 170,100, the enemy's; Orc Keep (castle_two) at 140,100, ours, garrison 250
                var me = new PartyRow
                {
                    Id = "p_hz" + id, Leader = "lord_hz" + id, Name = "Mazgûth", Faction = "orcs", Kind = "lord", Men = 450, SizeLimit = 500, Strength = 900, Speed = 2.6f,
                    FoodDays = 30, X = startX, Y = 100, Doing = "Hold", Spottable = true, Gold = 5000
                };
                PartyRow Foe(string n, string name, float x, float y) => new PartyRow
                {
                    Id = "p_sw" + n + id, Leader = "lord_sw" + n + id, Name = name, Faction = "player_k", Kind = "lord", Men = 300, Strength = 600, Speed = 2.8f, X = x, Y = y,
                    Doing = "Hold", Spottable = true
                };
                var swarm = new[] { Foe("1", "Mhargza", 172 + swarmX, 108), Foe("2", "Vorgrim", 174 + swarmX, 93), Foe("3", "Gûthrak", 176 + swarmX, 102) };
                double h0 = 99000;
                var order = new ToolOrder { Tool = "harass", Lord = me.Leader, LordName = me.Name, Party = me.Id, At = "castle_men", Realm = "orcs" };
                order.Settings["raids"] = 0;
                Diag.Hours = h0;
                Brain.OnHour(ToolWorld(h0, new[] { me }.Concat(swarm).ToArray()));
                Runner.Start(id, order);
                string was = null;
                bool away = false;
                for (int k = 1; k <= hours; k++)
                {
                    double h = h0 + k;
                    if (swarmLeavesAt >= 0 && k == swarmLeavesAt) foreach (PartyRow f in swarm) f.X += 80;
                    Diag.Hours = h;
                    Brain.OnHour(ToolWorld(h, new[] { me }.Concat(swarm).ToArray()));
                    ToolInstance t = Runner.All().FirstOrDefault(x => x.Id == id);
                    // what he does, by his move: "enter" is shelter (the frozen one also falls back, by a step of its own)
                    bool moves1 = last.TryGetValue(id, out Move doing);
                    string st = onGuard ? "on guard" : t == null ? "ended" : t.State == "fallback" ? "fallback" : moves1 && doing.Verb == "enter" ? "shelter" : t.State == "withdraw" || t.State == "posted" ? t.State : "out";
                    if (st != was) trace.Add(k + "h " + st + (me.InSettlement != null ? " (in " + me.InSettlement + ")" : ""));
                    bool hiding = st == "shelter" || st == "fallback";
                    if (hiding && !away) { ins++; if (double.IsNaN(firstIn)) firstIn = h; }
                    if (!hiding && away && st != "withdraw" && st != "posted" && st != "ended" && st != "on guard") { outs++; if (double.IsNaN(firstOut)) firstOut = h; }
                    away = hiding;
                    was = st;
                    end = st;
                    if (t == null || st == "posted" || st == "on guard") break;
                    // the harasser moves as his order says, at his pace (the game's: speed / 1.2 map units an hour)
                    if (!last.TryGetValue(id, out Move m)) continue;
                    float step = me.Speed / 1.2f;
                    void Toward(float x, float y, float stop)
                    {
                        float dx = x - me.X, dy = y - me.Y, d = (float)Math.Sqrt(dx * dx + dy * dy);
                        if (d <= stop) return;
                        float go = Math.Min(step, d - stop);
                        me.X += dx / d * go; me.Y += dy / d * go;
                    }
                    SettlementRow place = m.Place == "castle_men" ? new SettlementRow { X = 170, Y = 100 } : m.Place == "castle_two" ? new SettlementRow { X = 140, Y = 100 }
                                        : m.Place == "castle_orc" ? new SettlementRow { X = 100, Y = 100 } : null;
                    if (m.Verb == "enter" && place != null)
                    {
                        me.InSettlement = null;
                        Toward(place.X, place.Y, 0);
                        if (Math.Abs(me.X - place.X) < 0.01f && Math.Abs(me.Y - place.Y) < 0.01f) me.InSettlement = m.Place;
                    }
                    else
                    {
                        me.InSettlement = null;
                        if (m.Verb == "near" && place != null) Toward(place.X, place.Y, 3);
                        else if ((m.Verb == "patrol" || m.Verb == "roam") && place != null) Toward(place.X, place.Y, Math.Max(m.R0 > 0 ? m.R0 : 4, (m.R > 0 ? m.R : 12) * 0.9f));
                        else if (m.Verb == "toward" || m.Verb == "post") Toward(m.X, m.Y, 1);
                    }
                }
            }
            finally
            {
                Runner.MoveSink = keptMove;
                Runner.ReleaseSink = keptRelease;
                Runner.ThenSink = keptThen;
                Runner.Ended(id, "test over");
            }
            return string.Join(", ", trace);
        }
    }
}
