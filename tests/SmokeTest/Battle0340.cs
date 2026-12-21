using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BannerlordAgents;
using Newtonsoft.Json.Linq;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// Module 0.34.0: the battle recorder's game-free half (BattleRecord.cs, docs/BATTLE-DISCOVERY.md). A made-up battle written through BattleLog the
        /// way the recorder writes one: a header, frames, events and the end, one JSON object a line with the names protocol/README.md gives; off by default.
        /// It also leaves battle-sample.jsonl in the smoke test's folder for the replay tool (scripts/battle-replay.py).
        /// </summary>
        private static void BattleRecord0340Tests(string root)
        {
            Check(!Settings.BattleRecord && Settings.BattleRecordHz == 2, "0.34.0: the battle recorder is off unless settings.txt says battle_record = on, at 2 frames a second");

            string dir = Path.Combine(root, "battles");
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            var header = new BattleHeader
            {
                Wall = "2026-12-21T18:00:00.000+03:00", Hours = 2196047.4, Date = "Summer 5, 1089", Kind = "field", Place = null, Scene = "scn_generated_terrain2",
                Generated = true, Hz = 2, Load = "test",
                Boundary = new List<float> { 0, 0, 400, 0, 400, 300, 0, 300 }, BoundaryName = "walk_area",
                Ground = new BattleGround { X0 = 0, Y0 = 0, Step = 100, Nx = 5, Ny = 4, Heights = Enumerable.Range(0, 20).Select(i => (float)(i % 5) * 2f).ToList() }
            };
            header.Teams.Add(new BattleTeamRow { Team = 0, Side = "attacker", Role = "player", Realm = "Kingdom of Arnor and Gondor", General = "Aragorn", Tactics = 275, Men = 300, Ai = "TeamAIGeneral", TacticOptions = new List<string> { "TacticCharge" } });
            header.Teams.Add(new BattleTeamRow { Team = 1, Side = "defender", Role = "enemy", Realm = "Dol Guldur", General = "Lorgath", Tactics = 60, Men = 280, Ai = "TeamAIGeneral", TacticOptions = new List<string> { "TacticCharge", "TacticFullScaleAttack", "TacticDefensiveLine", "TacticFrontalCavalryCharge" } });
            string path = BattleLog.Start(dir, header, new DateTime(2026, 12, 21, 18, 0, 0));
            Check(Path.GetFileName(path) == "battle-20261221-180000.jsonl" && BattleLog.File == path, "0.34.0: one file a battle, battle-(time).jsonl in the campaign's data folder");

            // two lines of infantry close; the enemy's archers hold, then its infantry charges and routs
            int frames = 60;
            for (int n = 1; n <= frames; n++)
            {
                float t = n * 0.5f, close = Math.Min(1f, n / 40f);
                var fr = new BattleFrame { N = n, T = t, Ms = 0.21, Rays = 2 };
                fr.Teams.Add(new BattleTeamState { Team = 0, Tactic = null, Men = 300 - n });
                fr.Teams.Add(new BattleTeamState { Team = 1, Tactic = n < 20 ? "TacticDefensiveLine" : "TacticCharge", Men = 280 - 2 * n });
                fr.F.Add(new BattleFormationRow { Id = "t0f0", Team = 0, Slot = 0, Class = "Infantry", Men = 200 - n, X = 100 + 90 * close, Y = 150, Dx = 1, Dy = 0, W = 60, D = 8, Arrangement = "Line", Move = "Move", Tx = 190, Ty = 150, Facing = "LookAtDirection", Firing = "FireAtWill", Form = "Custom", Ai = false, Morale = 70, Killed = n % 3 == 0 ? 1 : 0 });
                fr.F.Add(new BattleFormationRow { Id = "t0f1", Team = 0, Slot = 1, Class = "Ranged", Men = 100, X = 80, Y = 150, Dx = 1, Dy = 0, W = 40, D = 6, Arrangement = "Loose", Move = "Stop", Facing = "LookAtEnemy", Firing = "FireAtWill", Form = "Wide", Ai = false, Morale = 72 });
                fr.F.Add(new BattleFormationRow { Id = "t1f0", Team = 1, Slot = 0, Class = "Infantry", Men = 200 - 2 * n, X = 300 - 90 * close, Y = 150, Dx = -1, Dy = 0, W = 70, D = 10, Arrangement = n < 20 ? "ShieldWall" : "Line", Move = n < 20 ? "Move" : "Charge", Target = n < 20 ? null : "t0f0", Facing = "LookAtEnemy", Firing = "FireAtWill", Form = "Wide", Ai = true, Behavior = n < 20 ? "BehaviorDefend" : "BehaviorCharge", BehaviorWeight = 1, Weights = new Dictionary<string, float> { [n < 20 ? "BehaviorDefend" : "BehaviorCharge"] = 1 }, Morale = n > 50 ? 20 : 60, Routing = n > 50 ? 80 : 0, Killed = 2 });
                fr.F.Add(new BattleFormationRow { Id = "t1f1", Team = 1, Slot = 1, Class = "Ranged", Men = 80, X = 330, Y = 150, Dx = -1, Dy = 0, W = 40, D = 6, Arrangement = "Loose", Move = "Move", Facing = "LookAtEnemy", Firing = "FireAtWill", Form = "Wide", Ai = true, Behavior = "BehaviorSkirmishLine", BehaviorWeight = 1, Morale = 65 });
                fr.A = new List<float> { 100 + 90 * close, 150, 0, 300 - 90 * close, 150, 1 };
                fr.Sight = new List<BattleSightRow> { new BattleSightRow { Team = 0, Seen = new List<string> { "t1f0" }, Hidden = new List<string> { "t1f1" } }, new BattleSightRow { Team = 1, Seen = new List<string> { "t0f0", "t0f1" }, Hidden = new List<string>() } };
                BattleLog.Add(fr);
                if (n == 4) BattleLog.Add(new BattleEvent { T = t, N = n, What = "order", Team = 0, Formations = new List<string> { "t0f0" }, Order = "MoveToLineSegment", Path = "player", X = 190, Y = 120, X2 = 190, Y2 = 180 });
                if (n == 20) BattleLog.Add(new BattleEvent { T = t, N = n, What = "tactic", Team = 1, From = "TacticDefensiveLine", To = "TacticCharge", Text = "remaining power ratio 1.10, total power ratio 0.95" });
                if (n == 20) BattleLog.Add(new BattleEvent { T = t, N = n, What = "behavior", Team = 1, Formations = new List<string> { "t1f0" }, From = "BehaviorDefend", To = "BehaviorCharge", Text = "ai" });
                if (n == 40) BattleLog.Add(new BattleEvent { T = t, N = n, What = "contact", Formations = new List<string> { "t0f0", "t1f0" }, X = 200, Y = 150 });
                if (n == 51) BattleLog.Add(new BattleEvent { T = t, N = n, What = "rout", Team = 1, Formations = new List<string> { "t1f0" }, Count = 80, Text = "80% of its men running" });
            }
            BattleLog.Finish(new BattleRecordEnd { T = frames * 0.5, Frames = frames, Events = 5, Orders = 1, TacticChanges = 1, BehaviorChanges = 1, Result = "player won", FrameMsMedian = 0.21, FrameMsP95 = 0.3, FrameMsMax = 0.4, Rays = 120 });
            Check(BattleLog.File == null, "0.34.0: the battle's file is closed at its end");

            string[] lines = File.ReadAllLines(path);
            JObject first = JObject.Parse(lines[0]), last = JObject.Parse(lines[lines.Length - 1]);
            var kinds = lines.Select(l => (string)JObject.Parse(l)["k"]).ToList();
            Check((string)first["k"] == "header" && (int)first["version"] >= 1 && (bool)first["generated"] && first["teams"].Count() == 2 && (string)first["teams"][1]["tactic_options"][2] == "TacticDefensiveLine"
                  && first["ground"]["heights"].Count() == 20 && first["boundary"].Count() == 8,
                  "0.34.0: the header first: kind, scene, generated ground, the teams with their generals' Tactics and the AI's tactic options, the edge and the height grid");
            Check(kinds.Count(k => k == "frame") == frames && kinds.Count(k => k == "event") == 5 && (string)last["k"] == "end" && (int)last["frames"] == frames,
                  "0.34.0: then frames and events in order, the end last with the totals and the recorder's own cost");
            JObject f1 = JObject.Parse(lines.First(l => l.Contains("\"k\":\"frame\"")));
            JObject inf = (JObject)f1["f"].First(x => (string)x["id"] == "t1f0");
            Check((string)inf["behavior"] == "BehaviorDefend" && (string)inf["arrangement"] == "ShieldWall" && inf["tx"] == null && (bool)inf["ai"] && (float)f1["t"] == 0.5f && f1["sight"][0]["hidden"].Count() == 1,
                  "0.34.0: a frame names each formation's orders, behaviour and dials, morale and losses, snake_case, empty fields left out; sight by team");
            JObject order = JObject.Parse(lines.First(l => l.Contains("\"what\":\"order\"")));
            Check((string)order["order"] == "MoveToLineSegment" && (string)order["path"] == "player" && (float)order["x2"] == 190 && (string)order["formations"][0] == "t0f0",
                  "0.34.0: an order names whom, what, where and through which path");

            BattleLog.Spread(new List<double> { 0.1, 0.5, 0.2, 3.0, 0.3 }, out double med, out double p95, out double max);
            Check(med == 0.3 && max == 3.0 && p95 == 3.0, "0.34.0: the recorder's timings: median, 95th and worst");

            // the sample for the replay tool (scripts/battle-replay.py --check runs on it)
            File.Copy(path, Path.Combine(root, "battle-sample.jsonl"), true);
        }
    }
}
