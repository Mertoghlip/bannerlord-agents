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
        /// Module 0.27.7 (Nov 30, run 20261130-0840-C2): strong lords staying in the heartland wake the agent (strength 880 or more, after a day, again every three
        /// days; the heartland is YOUR BORDERS' own, a village counting as its castle; lords marching to a front, in an army or at a front are left out), and a defend
        /// or harass order calls back once its lord has sat inside one holding idle_days with no siege there and no battle (the runner's idle_at and idle_hours).
        /// </summary>
        private static void Wakes0277Tests()
        {
            // ---------- the heartland wake ----------
            double h0 = 70000;
            Snapshot Place(double h, params PartyRow[] lords)
            {
                Snapshot w = ToolWorld(h, lords);
                Add(w, new SettlementRow { Id = "castle_far", Name = "Far Hold", Kind = "castle", Faction = "orcs", X = 400, Y = 100, Garrison = 300, WallLevel = 1 });
                Add(w, new SettlementRow { Id = "village_far", Name = "Far Village", Kind = "village", Faction = "orcs", X = 410, Y = 104, Bound = "castle_far", VillageState = "Normal" });
                return w;
            }
            PartyRow Lord(string id, float strength, string inside, float x, float y) => new PartyRow
            {
                Id = "p_" + id, Leader = "lord_" + id, Name = id, Faction = "orcs", Kind = "lord", Men = (int)(strength / 2), SizeLimit = 600, Strength = strength, Speed = 5,
                FoodDays = 30, X = x, Y = y, InSettlement = inside, Doing = "Hold", Spottable = true
            };
            var bolg = Lord("Bolg", 1000, "castle_far", 400, 100);          // strong, inside a heartland castle
            var gorbag = Lord("Gorbag", 950, "village_far", 410, 104);      // strong, in a village of it
            var snaga = Lord("Snaga", 500, "castle_far", 400, 100);         // weak
            var shagrat = Lord("Shagrat", 1200, "castle_two", 140, 100);    // strong, at a front
            var lugdush = Lord("Lugdush", 1100, null, 390, 100);            // strong, leading an army
            lugdush.ArmyLeader = lugdush.Id; lugdush.ArmyMen = 900; lugdush.ArmyStrength = 1800;
            var ugluk = Lord("Ugluk", 1050, null, 380, 100);                // strong, marching to the front
            ugluk.TargetSettlement = "castle_two"; ugluk.Doing = "GoToSettlement";
            PartyRow[] all = { bolg, gorbag, snaga, shagrat, lugdush, ugluk };
            var m = new Brain.Memory();
            Snapshot first = Place(h0, all);
            HashSet<string> facing = Views.FacingEnemy(first, "orcs", first.Settlements.Where(x => x.Faction == "orcs" && BannerlordAgents.Tools.World.IsFort(x)).ToList());
            View v0 = Views.Build(first, "orcs", first.WatchedSees, first.HostileToWatched, null);
            bool sameAsBorders = facing.SetEquals(new[] { "castle_orc", "castle_two" })
                                 && v0.Borders.Any(l => l.StartsWith("Your castles and towns with no enemy castle or town within two days' march", StringComparison.Ordinal) && l.EndsWith("Far Hold [castle_far].", StringComparison.Ordinal));
            bool quietAtFirst = Heartland.Look(first, "orcs", m).Count == 0;
            bool quietBefore = Heartland.Look(Place(h0 + 23, all), "orcs", m).Count == 0;
            List<Trigger> told = Heartland.Look(Place(h0 + 24, all), "orcs", m);
            string text = told.Count == 1 ? told[0].Text : "";
            bool rightLords = text.StartsWith("Strong lords in your heartland: lords of strength 880 or more who have stayed a day or more by your castles and towns with no enemy castle or town within two days' march, or their villages. ", StringComparison.Ordinal)
                              && text.Contains("Bolg [lord_Bolg]: strength 1,000, 500 men (ranks at 83%), by Far Hold [castle_far], in your heartland for 1.0 days, about ")
                              && text.Contains("days' march from Orc Keep [castle_two], the nearest of your castles and towns facing an enemy; Gorbag [lord_Gorbag]: strength 950")
                              && text.EndsWith(". Each is told again every 3 days while he stays there.", StringComparison.Ordinal)
                              && !text.Contains("Snaga") && !text.Contains("Shagrat") && !text.Contains("Lugdush") && !text.Contains("Ugluk") && told[0].Kind == Heartland.Kind;
            bool onceThen = Heartland.Look(Place(h0 + 25, all), "orcs", m).Count == 0 && Heartland.Look(Place(h0 + 95, all), "orcs", m).Count == 0;
            List<Trigger> again = Heartland.Look(Place(h0 + 96, all), "orcs", m);
            bool repeats = again.Count == 1 && again[0].Text.Contains("Bolg [lord_Bolg]") && again[0].Text.Contains("in your heartland for 4.0 days");
            // Bolg rides to the front and back: his stay starts afresh
            bolg.InSettlement = null; bolg.TargetSettlement = "castle_two"; bolg.X = 300;
            bool forgotten = Heartland.Look(Place(h0 + 97, all), "orcs", m).Count == 0 && !m.HeartlandSince.ContainsKey(bolg.Id);
            bolg.InSettlement = "castle_far"; bolg.TargetSettlement = null; bolg.X = 400;
            bool afresh = Heartland.Look(Place(h0 + 98, all), "orcs", m).Count == 0 && Heartland.Look(Place(h0 + 121, all), "orcs", m).Count == 0
                          && Heartland.Look(Place(h0 + 122, all), "orcs", m).Any(t => t.Text.Contains("Bolg [lord_Bolg]") && !t.Text.Contains("Gorbag"));
            Check(sameAsBorders && quietAtFirst && quietBefore && rightLords && onceThen && repeats && forgotten && afresh,
                  "0.27.7: strong lords who have stayed a day in the heartland (YOUR BORDERS' own; a village counts as its castle) wake the agent in one line, again every 3 days, "
                  + "not the weak, the lords at a front, in an army or marching to a front; a lord who leaves starts afresh ("
                  + sameAsBorders + ", " + quietAtFirst + ", " + quietBefore + ", " + rightLords + ", " + onceThen + ", " + repeats + ", " + forgotten + ", " + afresh + "): " + text);

            // its wake: at once for a self-waking agent and by the rules, and the theatre reads the whole realm
            var line = new Trigger { Hours = h0 + 24, Kind = Heartland.Kind, Text = text };
            WakeRules.Sort(line);
            bool ruleNow = line.Lane == WakeRules.Now && line.Rule == "strong_lords_in_heartland";
            WakeRules.SortSelf(line, new HashSet<string>(), "orcs");
            bool selfNow = line.Lane == WakeRules.Now && line.Rule == "self_" + Heartland.Kind;
            Theatre th = Theatre.Build(v0, new List<Trigger> { line }, (p, f) => 1.0, (p, f) => 1.0);
            Check(ruleNow && selfNow && th.Whole && WakeRules.Problems.Count == 0,
                  "0.27.7: the heartland line wakes at once, by the rules and a self-waking agent alike, and its theatre is the whole realm (" + ruleNow + ", " + selfNow + ", " + th.Recipe + ")");

            // a realm facing no enemy castle or town has no heartland to speak of
            Snapshot peace = Place(h0 + 200, bolg);
            peace.Factions["orcs"].AtWar.Clear();
            var mp = new Brain.Memory();
            Heartland.Look(peace, "orcs", mp);
            peace.Hours = h0 + 230;
            Check(Heartland.Look(peace, "orcs", mp).Count == 0, "0.27.7: a realm facing no enemy castle or town hears nothing of its heartland");

            // ---------- defend and harass: inside one holding too long ----------
            Action<int, Move> keptMove = Runner.MoveSink;
            Action<int, string> keptRelease = Runner.ReleaseSink;
            Runner.MoveSink = (id, mv) => { };
            Runner.ReleaseSink = (id, why) => { };
            var guards = new List<KeyValuePair<int, JObject>>();   // whose order is over goes on guard
            Action<int, JObject> keptThen = Runner.ThenSink;
            Runner.ThenSink = (id, then) => guards.Add(new KeyValuePair<int, JObject>(id, then));
            Runner.Reset();
            string book = Path.Combine(Brain.Dir, "toolbook.jsonl");
            List<string> CallBacks(int id) { Files.FlushAll(); return Lines(ReadIf(book)).Where(x => (string)x["type"] == "callback" && (int?)x["tool_run"] == id).Select(x => (string)x["text"]).Where(x => !x.Contains(" has not set out on ")).ToList(); }   // word that he hasn't set out is another rule's (Dec 30)
            void Hour(double h, params PartyRow[] parties) { Diag.Hours = h; Brain.OnHour(ToolWorld(h, parties)); }

            var guard = new PartyRow
            {
                Id = "p_wk_guard", Leader = "lord_wk_guard", Name = "Grishnakh", Faction = "orcs", Kind = "lord", Men = 150, SizeLimit = 300, Strength = 300, Speed = 5,
                FoodDays = 30, X = 100, Y = 100, InSettlement = "castle_orc", Doing = "Hold", Spottable = true, Gold = 5000
            };
            double g0 = 82000;
            Hour(g0, guard);
            var order = new ToolOrder { Tool = "defend", Lord = guard.Leader, LordName = guard.Name, Party = guard.Id, At = "castle_orc", Realm = "orcs" };
            order.Places.Add("castle_orc");
            Runner.Start(9990, order);
            double h = g0;
            int at95 = -1, at97 = -1;
            while (h < g0 + 97)
            {
                Hour(++h, guard);
                if (Math.Abs(h - (g0 + 95)) < 0.5) at95 = CallBacks(9990).Count(c => c.Contains("has stayed inside"));
            }
            at97 = CallBacks(9990).Count(c => c.Contains("has stayed inside"));
            string said = CallBacks(9990).FirstOrDefault(c => c.Contains("has stayed inside")) ?? "";
            // a battle of his counts afresh: four days more from it
            guard.InBattle = true;
            Hour(++h, guard);
            guard.InBattle = false;
            double fought = h;
            while (h < fought + 95) Hour(++h, guard);
            int beforeAgain = CallBacks(9990).Count(c => c.Contains("has stayed inside"));
            while (h < fought + 97) Hour(++h, guard);
            int afterAgain = CallBacks(9990).Count(c => c.Contains("has stayed inside"));
            bool stillGuarding = Runner.All().FirstOrDefault(t => t.Id == 9990) is ToolInstance gi && !gi.Finished && gi.IdleAt == "castle_orc";
            Check(at95 == 0 && at97 == 1 && beforeAgain == 1 && afterAgain == 2 && stillGuarding
                  && said.StartsWith("Grishnakh has stayed inside Orc Castle for 4 days on his guard of Orc Castle, with no siege there and no battle: 150 men, ranks at 50%, wounded 0%. Inside, he takes recruits only at Orc Castle", StringComparison.Ordinal),
                  "0.27.7: a defend order whose lord has sat inside one holding 4 days with no siege and no battle calls back without ending, and a battle of his counts afresh ("
                  + at95 + ", " + at97 + ", " + beforeAgain + ", " + afterAgain + ", " + stillGuarding + "): " + said);

            // carried in the save's orders file, and an order of the version before (no idle_days, no told_idle) upgraded at a load gets both
            JObject saved = Runner.Export(9990);
            bool exported = (string)saved["idle_at"] == "castle_orc" && saved["idle_since"] != null && saved["idle_since"].Type != JTokenType.Null;
            JObject older = JObject.Parse(saved.ToString());
            JObject def = JObject.Parse((string)older["def"]["json"]);
            ((JObject)def["settings"]).Remove("idle_days");
            ((JObject)def["init"]).Remove("told_idle");
            foreach (JProperty st in ((JObject)def["states"]).Properties())
                if (st.Value["when"] is JArray rules)
                    foreach (JToken r in rules.Where(x => ((string)x["if"] ?? "").Contains("idle_days")).ToList()) r.Remove();
            older["def"]["json"] = def.ToString(Newtonsoft.Json.Formatting.None);
            ((JObject)older["settings"]).Remove("idle_days");
            ((JObject)older["memory"]).Remove("told_idle");
            Runner.Ended(9990, "the game was loaded");
            Runner.UpgradeAtLoad.Add("defend");
            string why = Runner.Resume(older, null);
            Runner.UpgradeAtLoad.Clear();
            Hour(++h, guard);
            ToolInstance up = Runner.All().FirstOrDefault(t => t.Id == 9990);
            bool upgraded = why == null && up != null && up.Settings.TryGetValue("idle_days", out double idays) && idays == 4 && up.Memory.ContainsKey("told_idle") && up.IdleAt == "castle_orc";
            Check(exported && upgraded, "0.27.7: the order's stay inside one holding is kept in the save's orders file, and an older defend upgraded at a load gets idle_days and its starting value ("
                  + exported + ", " + upgraded + ", " + (why ?? "carried") + ")");
            Runner.Ended(9990, "test over");

            // harass: sheltering inside one holding for idle_days calls back too (orders.idle), and after two days he gives the harassing up (harass.shelter-ends)
            var raider = new PartyRow
            {
                Id = "p_wk_harass", Leader = "lord_wk_harass", Name = "Mauhur", Faction = "orcs", Kind = "lord", Men = 200, SizeLimit = 300, Strength = 400, Speed = 5,
                FoodDays = 30, X = 146, Y = 100, Doing = "Hold", Spottable = true, Gold = 5000   // six from Orc Keep, and as far from the enemy: he goes in
            };
            // an enemy lord three times as strong stays near, against whom the castle would hold with him inside, so the danger never passes (no withdrawal, and the order's own caution off: the test is about the shelter's call-back)
            var foe = new PartyRow { Id = "p_wk_foe", Leader = "lord_wk_foe", Name = "Halbarad", Faction = "player_k", Kind = "lord", Men = 600, Strength = 1200, Speed = 4, X = 152, Y = 100, Doing = "Hold", Spottable = true };
            double r0 = h + 10;
            Hour(r0, raider, foe);
            var horder = new ToolOrder { Tool = "harass", Lord = raider.Leader, LordName = raider.Name, Party = raider.Id, At = "castle_men", Realm = "orcs" };
            horder.Settings["withdraw_at"] = 0;
            horder.Settings["caution"] = 0;
            horder.Settings["idle_days"] = 1;
            Runner.Start(9991, horder);
            Hour(r0 + 1, raider, foe);
            raider.X = 140;
            raider.InSettlement = "castle_two";
            h = r0 + 1;
            while (h < r0 + 20) Hour(++h, raider, foe);
            int early = CallBacks(9991).Count;
            while (h < r0 + 30) Hour(++h, raider, foe);
            List<string> aDay = CallBacks(9991);
            bool goesOn = !guards.Any(g => g.Key == 9991);
            while (h < r0 + 60) Hour(++h, raider, foe);
            Check(early == 0 && aDay.Count == 1 && aDay[0].Contains("Mauhur") && aDay[0].Contains("Orc Keep") && goesOn,
                  "0.27.7: a harass order whose lord has sheltered inside one holding for idle_days (1 here) calls back, once, and goes on (" + early + " before; " + string.Join(" | ", aDay) + ")");
            Check(OnGuard(guards, 9991), "harass.shelter-ends: and after two days in shelter he gives the harassing up and goes on guard (" + string.Join(" | ", CallBacks(9991)) + ")");
            Runner.Ended(9991, "test over");

            // the names are in the order language and in the instructions
            string library = Library.Text();
            string instructions = File.ReadAllText(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "agent", "warroom-system.template.md")));
            Check(ToolDef.BuiltIns.Contains("idle_at") && ToolDef.BuiltIns.Contains("idle_hours") && instructions.Contains("`idle_hours` (his hours inside it")
                  && library.Contains("idle_days") && Library.Problems().Count == 0,
                  "0.27.7: idle_at and idle_hours are names of the order language and the instructions list them; defend and harass take idle_days");

            Runner.Reset();
            Runner.MoveSink = keptMove;
            Runner.ReleaseSink = keptRelease;
            Runner.ThenSink = keptThen;

            // the map waits for the helper: held at 2 in-game hours behind, going again only within half an hour
            bool brake = !MapPace.HoldFor(false, 1.9) && MapPace.HoldFor(false, 2.0) && MapPace.HoldFor(true, 1.0) && MapPace.HoldFor(true, 0.6) && !MapPace.HoldFor(true, 0.5)
                         && MapPace.Why[MapPace.HeldForHelper] == "held for the helper";
            Check(brake, "0.27.8: in a run nobody plays the map holds while the helper is 2 in-game hours behind, until it is back within half an hour");
        }
    }
}
