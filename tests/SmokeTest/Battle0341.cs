using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using BannerlordAgents;
using Newtonsoft.Json.Linq;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// Module 0.34.1: the battle recorder sees the ground. The survey's record ("ground", written once whole): heights, what stands on the ground, where
        /// soldiers can walk, water, the ground's material, the places marked for the game's AI and the castle's objects; and the new events (a tactic's
        /// stage, an object's change, a retreat told from a rout, the announced result). Leaves battle-sample-ground.jsonl for the replay tool.
        /// </summary>
        private static void BattleRecord0341Tests(string root)
        {
            string dir = Path.Combine(root, "battles-0341");
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            var header = new BattleHeader { Wall = "2026-12-21T20:00:00.000+03:00", Date = "Summer 18, 1089", Kind = "storm", Place = "Tham Aeldir", Scene = "sturgia_castle_003", Siege = true, Hz = 2,
                                            Boundary = new List<float> { 0, 0, 200, 0, 200, 200, 0, 200 }, BoundaryName = "walk_area" };
            header.Teams.Add(new BattleTeamRow { Team = 0, Side = "defender", Role = "enemy", Realm = "Dol Guldur", Men = 300, Ai = "TeamAISiegeDefender", TacticOptions = new List<string> { "TacticDefendCastle" } });
            header.Teams.Add(new BattleTeamRow { Team = 1, Side = "attacker", Role = "player", Realm = "Kingdom of Arnor and Gondor", General = "Aragorn", Tactics = 330, Men = 600, Ai = "TeamAISiegeAttacker", TacticOptions = new List<string> { "TacticBreachWalls" } });
            string path = BattleLog.Start(dir, header, new DateTime(2026, 12, 21, 20, 0, 0));

            // a 41 x 41 survey at 5 m: a hill to the north with a castle wall across it, a stream in the south, a wood in the west
            int n = 41;
            var g = new BattleGroundScan { X0 = 0, Y0 = 0, Step = 5, Nx = n, Ny = n, Heights = new List<float>(), Surface = new List<float>(), Water = new List<float>(), Materials = new List<string> { "grass", "stone", "mud" }, Material = new List<int>(),
                                           MaterialCheck = "the terrain's node heights at 3 points differ from the heights read there by 0.02 m on average", Places = new List<BattlePlace>(), Objects = new List<BattleObjectRow>(), T = 12.5, Ms = 410, Frames = 1400, Points = n * n };
            var walk = new StringBuilder();
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    float y = j * 5f;
                    bool wall = j == 28 && (i < 18 || i > 22);
                    bool stream = j == 6 || j == 7;
                    g.Heights.Add(y > 120 ? 20 + (y - 120) * 0.3f : y / 6f);
                    g.Surface.Add(wall ? 8f : 0f);
                    g.Water.Add(stream ? 1.2f : 0f);
                    g.Material.Add(y > 130 ? 1 : stream ? 2 : 0);
                    walk.Append(wall || stream ? '0' : '1');
                }
            g.Walk = walk.ToString();
            g.Places.Add(new BattlePlace { What = "position", Kind = "HighGround", Region = "Opening", X = 100, Y = 160, Dx = 0, Dy = -1, Width = 40, Slope = 0.3f });
            g.Places.Add(new BattlePlace { What = "region", Kind = "Forest", X = 30, Y = 80, Radius = 25 });
            g.Objects.Add(new BattleObjectRow { Id = "gate0", Kind = "gate", Side = "defender", State = "Closed", X = 100, Y = 140, Z = 22, Hp = 1000, MaxHp = 1000 });
            g.Objects.Add(new BattleObjectRow { Id = "ram1", Kind = "ram", Side = "attacker", State = "WaitingForUsers", X = 100, Y = 60, Z = 10, Hp = 800, MaxHp = 800 });
            for (int f = 1; f <= 40; f++)
            {
                var fr = new BattleFrame { N = f, T = f * 0.5, Ms = 0.4 };
                fr.Teams.Add(new BattleTeamState { Team = 0, Tactic = "TacticDefendCastle", Stage = f < 30 ? "ProperDefense" : "DesperateDefense", Men = 300 - f });
                fr.Teams.Add(new BattleTeamState { Team = 1, Tactic = "TacticBreachWalls", Stage = "AssaultUnderRangedCover", Men = 600 });
                fr.F.Add(new BattleFormationRow { Id = "t0f0", Team = 0, Slot = 0, Class = "Infantry", Men = 150 - f, X = 100, Y = 150, Dx = 0, Dy = -1, W = 30, D = 6, Arrangement = "Line", Move = "Move", Ai = true, Behavior = "BehaviorDefendCastleKeyPosition", Morale = 80 });
                fr.F.Add(new BattleFormationRow { Id = "t1f0", Team = 1, Slot = 0, Class = "Infantry", Men = 300, X = 100, Y = 60 + f * 1.5f, Dx = 0, Dy = 1, W = 40, D = 8, Arrangement = "ShieldWall", Move = "FollowEntity", Ai = false, Morale = 90 });
                BattleLog.Add(fr);
                if (f == 3) BattleLog.Add(g);   // the survey lands once whole, after the first frames
                if (f == 30) BattleLog.Add(new BattleEvent { T = f * 0.5, N = f, What = "stage", Team = 0, From = "ProperDefense", To = "DesperateDefense", Text = "TacticDefendCastle" });
                if (f == 35) BattleLog.Add(new BattleEvent { T = f * 0.5, N = f, What = "object", Target = "gate0", From = "Closed", To = "destroyed", X = 100, Y = 140, Text = "gate (defender), hit points 0 of 1000" });
                if (f == 38) BattleLog.Add(new BattleEvent { T = f * 0.5, N = f, What = "retreat", Team = 0, Formations = new List<string> { "t0f0" }, Count = 60, Text = "45% of its men running, on an order, morale 82" });
            }
            BattleLog.Add(new BattleEvent { T = 20, N = 40, What = "result", Text = "player won" });
            BattleLog.Finish(new BattleRecordEnd { T = 20, Frames = 40, Events = 4, Result = "player won" });

            string[] lines = File.ReadAllLines(path);
            JObject ground = JObject.Parse(lines.First(l => l.Contains("\"k\":\"ground\"")));
            JObject head = JObject.Parse(lines[0]);
            Check((int)head["version"] >= 3 && head["ground"] == null && (string)JObject.Parse(lines[1])["k"] == "frame",
                  "0.34.1: the header (version 3 or later) carries no ground: the survey comes later as its own line, so the battle's first frame never waits for it");
            Check((int)ground["nx"] * (int)ground["ny"] == ground["heights"].Count() && ((string)ground["walk"]).Length == n * n && ground["surface"].Count() == n * n
                  && ground["material"].Count() == n * n && (string)ground["materials"][1] == "stone" && ground["water"].Count() == n * n,
                  "0.34.1: the ground's survey: heights, what stands on the ground, where soldiers can walk, water and material, one each a point of the grid");
            Check((string)ground["places"][0]["kind"] == "HighGround" && (string)ground["places"][1]["kind"] == "Forest" && (string)ground["objects"][0]["kind"] == "gate" && (int)ground["frames"] == 1400,
                  "0.34.1: then the places marked for the game's AI, the castle's and the siege's objects, and the survey's own cost");
            var whats = lines.Where(l => l.Contains("\"k\":\"event\"")).Select(l => (string)JObject.Parse(l)["what"]).ToList();
            Check(whats.SequenceEqual(new[] { "stage", "object", "retreat", "result" }) && (string)JObject.Parse(lines.Last(l => l.Contains("\"k\":\"frame\"")))["teams"][0]["stage"] == "DesperateDefense",
                  "0.34.1: a siege tactic's stage in each frame and when it changes, a gate's or engine's change, a retreat told from a rout, the announced result");

            File.Copy(path, Path.Combine(root, "battle-sample-ground.jsonl"), true);
        }
    }
}
