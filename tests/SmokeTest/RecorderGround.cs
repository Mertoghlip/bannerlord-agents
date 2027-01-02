using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using BannerlordAgents;
using BannerlordAgents.Common;
using Newtonsoft.Json.Linq;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// The unit recorder-ground (ontology/units.yaml): the field's woods and walking ground in the recording. Written from the unit's entries and its contract alone, without
        /// seeing the code; each check begins with the id of the entry it tests. The replay's half is tests/ontology/recorder_ground_test.py. The files' formats are not described
        /// here: broken files are plainly broken ones, and the rest is read from real maps, whose recordings tell independently what is true there. A map or recording that isn't on
        /// this computer is passed over, and the test says so. For a reader: that the reading runs beside the game (recorder.ground-beside), at how many points the heights are
        /// compared and what follows from it (recorder.which-ground), which machines the game marks as idle (recorder.machines-in-battle), and the survey's own walking ground.
        /// </summary>
        /// <summary>The checks on missing and broken files of a field, which the run in one go passes over (GROUND_BROKEN): a part of their own, for they may ask for much memory (contract whole-test).</summary>
        private static void RecorderBrokenTests(string root)
        {
            string dir = Path.Combine(root, "recorder-ground");
            Environment.SetEnvironmentVariable("GROUND_BROKEN", "1");
            try { GroundChecks.BrokenAlone(dir); }
            finally { Environment.SetEnvironmentVariable("GROUND_BROKEN", null); }
        }

        private static void RecorderGroundTests(string root)
        {
            string dir = Path.Combine(root, "recorder-ground");
            foreach (KeyValuePair<string, Action> part in new Dictionary<string, Action>
            {
                ["the walking ground as text"] = GroundChecks.AsText, ["the castle's objects"] = GroundChecks.Objects, ["the ground line"] = GroundChecks.Line,
                ["broken files"] = () => GroundChecks.Broken(dir), ["the field of Dec 23"] = () => GroundChecks.Field(dir), ["the game's own maps"] = GroundChecks.OwnMaps
            })
            {
                try { part.Value(); }
                catch (Exception e) { Check(false, "recorder-ground, " + part.Key + ": stopped by " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace?.Split('\n').FirstOrDefault(l => l.Contains("GroundChecks"))?.Trim()); }
            }
            try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch (IOException) { /* a file left open is a check's matter */ }
        }

        private static class GroundChecks
        {
            private const string FieldFolder = @"C:\BannerlordArchive\battle-agent-notes\field-20261223-120047";
            private static readonly string[] MapFileNames = { "terrain.bin", "navmesh.bin", "flora.bin", "scene.xscene" };

            private static void PassedOver(string what) => Console.WriteLine("  passed over: " + what);

            private static string Share(double part, double all) => part + " of " + all + (all > 0 ? ", " + (100.0 * part / all).ToString("0.0", CultureInfo.InvariantCulture) + "%" : "");

            // ---------------------------------------------------------------- the walking ground as text

            public static void AsText()
            {
                string pack(params int[] v) => Runs.Pack(v.Select(x => (byte)x).ToArray());
                bool back(byte[] v) => Runs.Unpack(Runs.Pack(v)).SequenceEqual(v);
                byte[] long120 = Runs.Unpack("a120b45");
                Check(pack(0, 0, 0, 1, 1) == "a3b2" && pack(3) == "d1" && pack(2, 0, 2) == "c1a1c1", "contract: each run of equal points is its value's letter and its length, a run of one too (" + pack(0, 0, 0, 1, 1) + ", " + pack(3) + ", " + pack(2, 0, 2) + ")");
                Check(long120.Length == 165 && long120.Take(120).All(v => v == 0) && long120.Skip(120).All(v => v == 1), "contract: a120b45 is 120 points of 0 and 45 of 1 (" + long120.Length + " points)");
                Check(pack() == "" && Runs.Pack(null) == "" && Runs.Unpack("")?.Length == 0 && Runs.Unpack(null)?.Length == 0, "contract: nothing is an empty text, and an empty text or none is no points");
                string all = pack(Enumerable.Range(0, 16).ToArray());
                Check(all == "a1b1c1d1e1f1g1h1i1j1k1l1m1n1o1p1", "contract: the letters go on to p for 15, as painted woods need them (" + all + ")");

                var rnd = new Random(20261225);
                var wrong = new List<string>();
                for (int i = 0; i < 300; i++)
                {
                    int letters = i % 3 == 0 ? 2 : i % 3 == 1 ? 4 : 16;
                    var v = new List<byte>();
                    for (int runs = rnd.Next(0, 40); runs > 0; runs--) v.AddRange(Enumerable.Repeat((byte)rnd.Next(letters), rnd.Next(4) == 0 ? rnd.Next(1, 2000) : rnd.Next(1, 12)));
                    if (!back(v.ToArray())) wrong.Add("grid " + i + " of " + v.Count + " points");
                }
                Check(wrong.Count == 0, "recorder.ground-kept: 300 made-up grids come back point for point (" + (wrong.Count == 0 ? "all" : string.Join("; ", wrong.Take(3))) + ")");
                var same = new byte[700000];
                var turns = Enumerable.Range(0, 5000).Select(i => (byte)(i % 2)).ToArray();
                Check(Runs.Pack(same) == "a700000" && back(same) && back(turns), "recorder.ground-kept: a whole field of one kind is one run, and a grid that changes at every point comes back too (" + Runs.Pack(same) + ")");

                Check(new[] { new byte[] { 16 }, new byte[] { 0, 0, 255 } }.All(v => Throws(() => Runs.Pack(v))), "contract: a value above 15 has no letter: packing it stops with an error, never with a wrong letter");
                string[] broken = { "3a", "a", "a-1", "a3b", "ab2", "A3", "q2", "a3?", "?3", "a1.5", "a99999999999", "a3b2c-4" };
                List<string> taken = broken.Where(t => !Throws(() => Runs.Unpack(t))).ToList();
                Check(taken.Count == 0, "contract: broken text stops with an error, never with a shorter or guessed grid (" + (taken.Count == 0 ? string.Join(", ", broken) : "taken: " + string.Join(", ", taken)) + ")");
            }

            private static bool Throws(Action a)
            {
                try { a(); return false; }
                catch (Exception) { return true; }
            }

            // ---------------------------------------------------------------- the castle's objects

            private static KeyValuePair<BattleObjectRow, bool> Row(string id, double x, double y, double z, string state = "whole", bool idle = false, string kind = null, string side = "defender") =>
                new KeyValuePair<BattleObjectRow, bool>(new BattleObjectRow { Id = id, Kind = kind ?? id.TrimEnd("0123456789".ToCharArray()), Side = side, State = state, X = (float)x, Y = (float)y, Z = (float)z }, idle);

            private static string Told(IEnumerable<BattleObjectRow> rows) => rows == null ? "null" : string.Join(", ", rows.Select(r => r == null ? "null" : r.Id + " " + r.Kind + " " + r.State + " " + (r.Side ?? "no side") + At(r)));
            private static string At(BattleObjectRow r) => string.Format(CultureInfo.InvariantCulture, " {0:0.##}/{1:0.##}/{2:0.##}", r.X, r.Y, r.Z);
            private static string Ids(IEnumerable<BattleObjectRow> rows) => rows == null ? "null" : string.Join(" ", rows.Select(r => r?.Id ?? "null"));

            public static void Objects()
            {
                List<BattleObjectRow> tidy(bool siege, params KeyValuePair<BattleObjectRow, bool>[] rows) => BattleObjects.Tidy(rows, siege);

                // how near is one section: closer than 1 m, with the height
                string near(double x, double y, double z) => Ids(tidy(true, Row("wall0", 100, 200, 50), Row("wall1", 100 + x, 200 + y, 50 + z)));
                string[] one = { near(0, 0, 0), near(0.98, 0, 0), near(0, -0.98, 0), near(0, 0, 0.98), near(0.7, 0.7, 0), near(-0.5, 0.5, 0.5) };
                Check(one.All(i => i == "wall0"), "recorder.wall-once: rows of a wall closer than 1 m to each other are one section, and the first of them stays (" + string.Join("; ", one) + ")");
                string[] two = { near(1, 0, 0), near(0, 1, 0), near(0, 0, -1), near(1.02, 0, 0), near(0.8, 0.8, 0), near(0.6, 0.6, 0.6), near(0, 0, 5) };
                Check(two.All(i => i == "wall0 wall1"), "recorder.wall-once: exactly 1 m or more apart, height counted in, they are two sections (" + string.Join("; ", two) + ")");

                // a chain is one section in whatever order its rows come
                var chain = new[] { 0.0, 0.9, 1.8, 2.7 };
                var orders = new List<string>();
                foreach (int[] o in Orders(4))
                {
                    List<BattleObjectRow> got = tidy(true, o.Select(i => Row("wall" + i, 100 + chain[i], 200, 50, i == 2 ? "breached" : "whole")).ToArray());
                    if (got.Count != 1 || got[0].Id != "wall" + o[0] || got[0].State != "breached" || Math.Abs(got[0].X - (100 + chain[o[0]])) > 0.01) orders.Add(string.Join("", o) + ": " + Told(got));
                }
                Check(orders.Count == 0, "recorder.wall-once: rows 0.9 m apart in a chain are one section, whichever comes first, and that one keeps its id and place (" + (orders.Count == 0 ? "24 orders" : string.Join("; ", orders.Take(2))) + ")");

                // as the castle of Dec 21 has it: six rows at one spot, the breached form last
                List<BattleObjectRow> six = tidy(true, Row("wall22", 607.8, 963.3, 112.3), Row("wall23", 607.8, 963.3, 112.3), Row("gate13", 647.3, 967.4, 113.8, "Closed"), Row("wall24", 607.8, 963.3, 112.3),
                    Row("wall33", 609.8, 965.8, 110.2), Row("wall34", 607.8, 963.3, 112.3), Row("wall38", 607.8, 963.3, 112.3, "breached"), Row("ram63", 641.6, 815.3, 94.9, "Stable", side: "attacker"));
                Check(Ids(six) == "wall22 gate13 wall33 ram63", "recorder.wall-once: a section recorded five times stands there once, the other objects in their order (" + Ids(six) + ")");
                Check(six[0].State == "breached" && six[2].State == "whole" && six[0].Kind == "wall" && six[0].Side == "defender", "recorder.wall-once: it is breached because one of its forms is, and the section beside it stays whole (" + Told(six) + ")");
                Check(new[] { 0, 1, 2 }.All(b => tidy(true, Enumerable.Range(0, 3).Select(i => Row("wall" + i, 100, 200, 50, i == b ? "breached" : "whole")).ToArray()).Single().State == "breached")
                      && tidy(true, Row("wall0", 100, 200, 50), Row("wall1", 100, 200, 50)).Single().State == "whole", "recorder.wall-once: breached whichever of its rows says so, whole when none does");

                // only walls are sections
                List<BattleObjectRow> others = tidy(true, Row("gate0", 100, 200, 50, "Closed"), Row("gate1", 100, 200, 50, "Open"), Row("ladder2", 100, 200, 50, "OnLand", side: "attacker"), Row("ladder3", 100.3, 200, 50, "OnWall", side: "attacker"), Row("wall4", 100, 200, 50));
                Check(Ids(others) == "gate0 gate1 ladder2 ladder3 wall4" && others[0].State == "Closed" && others[1].State == "Open" && others[3].State == "OnWall", "recorder.wall-once: gates and machines at one spot stay apart, from each other and from a wall (" + Told(others) + ")");

                // machines that take no part
                List<BattleObjectRow> play = tidy(true, Row("ladder0", 1, 1, 0, "OnLand", true), Row("ladder1", 9, 1, 0, "OnLand"), Row("tower2", 20, 1, 0, "Closed", true), Row("mangonel3", 30, 1, 0, "inactive"), Row("ram4", 40, 1, 0, "Stable", true), Row("ballista5", 50, 1, 0, "ready"));
                Check(Ids(play) == "ladder1 mangonel3 ballista5", "recorder.machines-in-battle: rows of machines that take no part are left out, by what the game says of them and not by how they look (" + Ids(play) + ")");
                List<BattleObjectRow> idleWall = tidy(true, Row("wall0", 100, 200, 50, "breached", true), Row("wall1", 100, 200, 50), Row("wall2", 100.9, 200, 50, "whole", true), Row("wall3", 101.8, 200, 50));
                Check(Ids(idleWall) == "wall1 wall3" && idleWall.All(r => r.State == "whole"), "contract: a row flagged idle is gone before walls are put together: it neither breaches a section nor joins two (" + Told(idleWall) + ")");

                // a castle as scenery on a field
                List<BattleObjectRow> field = tidy(false, Row("wall0", 965.9, 775.1, 97.7), Row("gate1", 960, 770, 97.7, "Closed"), Row("wall2", 965.9, 775.1, 97.7, "breached"), Row("gate3", 960, 770, 97.7, "Closed"), Row("wall4", 951.9, 745.2, 97.7),
                    Row("ladder5", 950, 740, 97.7, "OnLand", true), Row("mangonel6", 800, 740, 97.7, "ready", side: "attacker"));
                Check(field.Where(r => r.Id != "mangonel6").All(r => r.Kind == "obstacle") && field.Count(r => r.Kind == "obstacle") == 4, "recorder.scenery-apart: outside a siege walls and gates are obstacles (" + Told(field) + ")");
                Check(field.Where(r => r.Kind == "obstacle").All(r => string.IsNullOrEmpty(r.Side)), "recorder.scenery-apart: an obstacle belongs to no side (" + Told(field) + ")");
                Check(Ids(field) == "wall0 gate1 gate3 wall4 mangonel6" && field[0].State == "breached", "recorder.wall-once: outside a siege too a section stands there once and gates are never put together, and idle machines are left out (" + Told(field) + ")");
                Check(field.Last().Kind == "mangonel" && field.Last().Side == "attacker" && Math.Abs(field[3].X - 951.9f) < 0.01 && Math.Abs(field[3].Z - 97.7f) < 0.01, "recorder.scenery-apart: a machine that does take part keeps its kind and side, and an obstacle its place");
                List<BattleObjectRow> storm = tidy(true, Row("wall0", 965.9, 775.1, 97.7), Row("gate1", 960, 770, 97.7, "Closed"));
                Check(storm.Select(r => r.Kind).SequenceEqual(new[] { "wall", "gate" }) && storm.All(r => r.Side == "defender"), "recorder.scenery-apart: in a siege they are a castle's wall and gate (" + Told(storm) + ")");

                Check(BattleObjects.Tidy(null, true)?.Count == 0 && BattleObjects.Tidy(null, false)?.Count == 0 && tidy(true)?.Count == 0 && tidy(false)?.Count == 0, "contract: no rows at all are an empty list");
                List<BattleObjectRow> hole = tidy(true, Row("wall0", 1, 1, 1), new KeyValuePair<BattleObjectRow, bool>(null, false), Row("wall1", 9, 9, 9), new KeyValuePair<BattleObjectRow, bool>(null, true));
                Check(Ids(hole) == "wall0 wall1", "contract: a row that couldn't be had is passed over, and the others stay (" + Ids(hole) + ")");

                // made-up castles against a plain count of their own
                var rnd = new Random(7);
                string bad = null;
                int merged = 0;
                for (int i = 0; i < 400 && bad == null; i++)
                {
                    bool siege = i % 2 == 0;
                    var plan = new List<Tuple<string, float, float, float, string, bool>>();
                    for (int n = rnd.Next(0, 16); n > 0; n--)
                    {
                        string kind = rnd.Next(10) < 7 ? "wall" : new[] { "gate", "ladder", "ram" }[rnd.Next(3)];
                        plan.Add(Tuple.Create(kind, (float)Math.Round(rnd.NextDouble() * 4, 1), (float)Math.Round(rnd.NextDouble() * 2, 1), (float)Math.Round(rnd.NextDouble(), 1), kind == "wall" && rnd.Next(4) == 0 ? "breached" : "whole", rnd.Next(6) == 0));
                    }
                    KeyValuePair<BattleObjectRow, bool>[] rows() => plan.Select((p, k) => Row(p.Item1 + k, p.Item2, p.Item3, p.Item4, p.Item5, p.Item6, p.Item1)).ToArray();
                    List<BattleObjectRow> left = rows().Where(r => !r.Value).Select(r => r.Key).ToList();
                    double[,] far = new double[left.Count, left.Count];
                    bool onTheLine = false;
                    for (int a = 0; a < left.Count; a++) for (int b = 0; b < left.Count; b++)
                    {
                        far[a, b] = Math.Sqrt(Math.Pow((double)left[a].X - left[b].X, 2) + Math.Pow((double)left[a].Y - left[b].Y, 2) + Math.Pow((double)left[a].Z - left[b].Z, 2));
                        onTheLine |= Math.Abs(far[a, b] - 1) < 0.001;
                    }
                    if (onTheLine) continue;   // the limit has its own checks above; here the numbers' last digits would decide
                    int[] section = Enumerable.Range(0, left.Count).ToArray();
                    for (bool again = true; again;)
                    {
                        again = false;
                        for (int a = 0; a < left.Count; a++) for (int b = 0; b < left.Count; b++)
                            if (left[a].Kind == "wall" && left[b].Kind == "wall" && far[a, b] < 1 && section[b] > section[a]) { section[b] = section[a]; again = true; }
                    }
                    string want = string.Join(", ", left.Select((r, k) => k).Where(k => section[k] == k).Select(k =>
                        left[k].Id + (left.Where((r, m) => section[m] == k).Any(r => r.State == "breached") ? " breached" : " whole") + (!siege && (left[k].Kind == "wall" || left[k].Kind == "gate") ? " obstacle" : " " + left[k].Kind)));
                    merged += left.Count - section.Distinct().Count();
                    string got = string.Join(", ", BattleObjects.Tidy(rows(), siege).Select(r => r.Id + " " + r.State + " " + r.Kind));
                    if (got != want) bad = "castle " + i + ": " + got + " for " + want;
                }
                Check(bad == null && merged > 200, "recorder.wall-once: 400 made-up castles, in a siege and outside one, are tidied as counted by hand (" + (bad ?? merged + " rows put together") + ")");
            }

            private static IEnumerable<int[]> Orders(int n) =>
                n == 0 ? new[] { new int[0] } : Orders(n - 1).SelectMany(o => Enumerable.Range(0, n).Select(at => o.Take(at).Concat(new[] { n - 1 }).Concat(o.Skip(at)).ToArray()));

            // ---------------------------------------------------------------- the ground line

            public static void Line()
            {
                const string survey = "\"k\":\"ground\",\"x0\":380.0,\"y0\":381.5,\"step\":5.5,\"nx\":2,\"ny\":2,\"heights\":[1.5,2.0,2.5,3.0],\"surface\":[0.0,0.0,7.5,0.0],\"water\":[0.0,1.5,0.0,0.0],\"walk\":\"1101\","
                    + "\"places\":[{\"what\":\"region\",\"kind\":\"Forest\",\"x\":400.5,\"y\":410.0,\"radius\":25.0,\"insurmountable\":false}],"
                    + "\"objects\":[{\"id\":\"wall0\",\"kind\":\"obstacle\",\"state\":\"whole\",\"x\":390.5,\"y\":384.0,\"z\":75.0,\"destroyed\":false}],\"t\":4.5,\"ms\":36.5,\"frames\":120,\"points\":4";
                var lines = new Dictionary<string, string>
                {
                    ["listed trees"] = survey + ",\"source\":\"files\",\"walk_x0\":380.5,\"walk_y0\":379.5,\"walk_step\":1.5,\"walk_nx\":3,\"walk_ny\":2,\"walk_runs\":\"a2b3d1\",\"woods\":\"listed\",\"trees\":[381.2,380.4,382.0,379.9]",
                    ["painted woods"] = survey + ",\"source\":\"files\",\"walk_x0\":380.5,\"walk_y0\":379.5,\"walk_step\":0.5,\"walk_nx\":4,\"walk_ny\":1,\"walk_runs\":\"b4\",\"woods\":\"painted\",\"wood_step\":2.5,\"wood_nx\":3,\"wood_ny\":2,\"wood_runs\":\"a4p2\"",
                    ["the survey instead"] = survey + ",\"source\":\"survey\",\"fault\":\"navmesh.bin: cut short\",\"woods\":\"none known\""
                };
                foreach (KeyValuePair<string, string> l in lines)
                {
                    JObject was = Json.Raw("{" + l.Value + "}");
                    JObject now = Json.Raw(Json.Line(Json.Read<BattleGroundScan>("{" + l.Value + "}")));
                    List<string> lost = was.Properties().Where(p => !Alike(p.Value, now[p.Name])).Select(p => p.Name + " " + (now[p.Name]?.ToString(Newtonsoft.Json.Formatting.None) ?? "gone")).ToList();
                    Check(lost.Count == 0, "contract: a ground line with " + l.Key + " holds every field by its name in the contract, the survey's own as they were (" + (lost.Count == 0 ? was.Count + " fields" : string.Join("; ", lost)) + ")");
                    if (was["fault"] == null) Check(now["fault"] == null, "contract: when the files were used no fault is written (" + (now["fault"] ?? "none") + ")");
                }
                // 4 or more: the unit recorder-counts raises the same number
                Check(new BattleHeader().Version >= 4, "contract: the recording is version 4 (" + new BattleHeader().Version + ")");
            }

            private static bool Alike(JToken a, JToken b)
            {
                if (b == null) return false;
                bool number(JToken t) => t.Type == JTokenType.Integer || t.Type == JTokenType.Float;
                if (number(a) && number(b)) return Math.Abs((double)a - (double)b) < 1e-4;
                if (a is JArray x && b is JArray y) return x.Count == y.Count && x.Zip(y, Alike).All(s => s);
                if (a is JObject o && b is JObject p) return o.Properties().All(q => Alike(q.Value, p[q.Name]));
                return JToken.DeepEquals(a, b);
            }

            // ---------------------------------------------------------------- reading a map's files

            /// <summary>
            /// One reading, on a thread of its own as the recorder does it: what it threw, or that it isn't back after two minutes, is kept in place of the map. told: by the form that
            /// is told the levels in force and the ground that is shut.
            /// </summary>
            private static FieldMap Read(string folder, double minX, double minY, double maxX, double maxY, double step, bool siege, out string threw, string language = "", bool told = false, string levels = null, ICollection<int> closed = null)
            {
                FieldMap map = null;
                string stopped = "not back after two minutes";
                var t = new Thread(() =>
                {
                    try { map = told ? MapFiles.Read(folder, minX, minY, maxX, maxY, step, siege, levels, closed) : MapFiles.Read(folder, minX, minY, maxX, maxY, step, siege); stopped = map == null ? "gave no map" : null; }
                    catch (Exception e) { stopped = "threw " + e.GetType().Name + ": " + e.Message; }
                }) { IsBackground = true, CurrentCulture = new CultureInfo(language) };
                t.Start();
                t.Join(120000);
                threw = stopped;
                return threw == null ? map : null;
            }

            private static FieldMap Must(string folder, double minX, double minY, double maxX, double maxY, double step, bool siege, string language = "")
            {
                FieldMap map = Read(folder, minX, minY, maxX, maxY, step, siege, out string threw, language);
                if (map == null) throw new InvalidOperationException("reading " + folder + " " + threw);
                return map;
            }

            private static FieldMap ReadTold(string folder, double minX, double minY, double maxX, double maxY, double step, bool siege, string levels, ICollection<int> closed = null)
            {
                FieldMap map = Read(folder, minX, minY, maxX, maxY, step, siege, out string threw, told: true, levels: levels, closed: closed);
                if (map == null) throw new InvalidOperationException("reading " + folder + " at " + (levels ?? "no level") + " " + threw);
                return map;
            }

            private static bool Names(FieldMap m, params string[] files) => m.Fault != null && files.All(f => m.Fault.IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0);
            private static bool NoWalk(FieldMap m) => m.Walk == null || m.Walk.Length == 0;
            private static bool NoTrees(FieldMap m) => m.Trees != null && m.Trees.Count == 0 && !m.TreesListed;
            private static readonly double[][] Spots = { new[] { 500.0, 500.0 }, new[] { 0.0, 0.0 }, new[] { 801.3, 640.7 }, new[] { -5.0, 1e9 }, new[] { double.NaN, 500 } };

            /// <summary>What is wrong with a map of which nothing could be read; null when nothing is.</summary>
            private static string NotEmpty(FieldMap m)
            {
                if (string.IsNullOrWhiteSpace(m.Fault)) return "no fault named";
                if (!NoWalk(m)) return "a walking ground of " + m.Walk.Length + " points";
                if (!NoTrees(m)) return m.Trees == null ? "trees null" : m.Trees.Count + " trees, listed " + m.TreesListed;
                if (m.Wood != null) return "painted woods of " + m.Wood.Length + " points";
                if (Spots.Any(s => m.HeightAt(s[0], s[1]) != null)) return "a height";
                if (MapFiles.Agrees(m, Enumerable.Range(0, 20).Select(i => new[] { 400.0 + i, 500, 0 }))) return "trusted";
                return null;
            }

            private static byte[] Noise(int seed, int length)
            {
                var b = new byte[length];
                new Random(seed).NextBytes(b);
                return b;
            }

            public static void Broken(string dir)
            {
                string made(string name, Func<string, byte[]> content)
                {
                    string f = Path.Combine(dir, name);
                    Directory.CreateDirectory(f);
                    foreach (string file in MapFileNames) if (content != null) File.WriteAllBytes(Path.Combine(f, file), content(file));
                    return f;
                }
                string onlyFile = Path.Combine(made("a-file", null), "scene");
                File.WriteAllText(onlyFile, "x");
                string asFolders = made("as-folders", null);
                foreach (string file in MapFileNames) Directory.CreateDirectory(Path.Combine(asFolders, file));

                // no folder there at all
                var bad = new List<string>();
                foreach (KeyValuePair<string, string> f in new Dictionary<string, string> { ["a missing folder"] = Path.Combine(dir, "nowhere"), ["no folder named"] = null, ["an empty name"] = "", ["a blank name"] = "  ", ["a name no folder can have"] = "a|b<>\0?*",
                                                                                            ["a name too long"] = Path.Combine(dir, new string('x', 400)), ["a file for a folder"] = onlyFile })
                    foreach (bool siege in new[] { false, true })
                    {
                        FieldMap m = Read(f.Value, 380, 380, 1220, 1220, 4, siege, out string threw);
                        string wrong = threw ?? NotEmpty(m);
                        if (wrong != null) bad.Add(f.Key + ": " + wrong);
                    }
                Check(bad.Count == 0, "recorder.which-ground: a folder that isn't there gives an empty map that says why, and never an error (" + (bad.Count == 0 ? "7 ways" : string.Join("; ", bad.Take(3))) + ")");

                // a folder with nothing in it that could be a map: each of the four is named
                var folders = new Dictionary<string, string>
                {
                    ["an empty folder"] = made("empty", null), ["empty files"] = made("nothing", f => new byte[0]), ["one byte each"] = made("byte", f => new byte[] { 7 }), ["zeros"] = made("zeros", f => new byte[100000]),
                    ["words"] = made("words", f => System.Text.Encoding.UTF8.GetBytes("this is not a map")), ["noise"] = made("noise", f => Noise(f.Length, 5000)), ["more noise"] = made("noise2", f => Noise(100 + f.Length, 300000)), ["folders instead of files"] = asFolders
                };
                foreach (KeyValuePair<string, string> f in folders)
                {
                    var said = new List<string>();
                    foreach (bool siege in new[] { false, true })
                    {
                        FieldMap m = Read(f.Value, 380, 380, 1220, 1220, 4, siege, out string threw);
                        string wrong = threw ?? NotEmpty(m) ?? (Names(m, MapFileNames) ? null : "names only: " + m.Fault);
                        if (wrong != null) said.Add((siege ? "siege: " : "field: ") + wrong);
                    }
                    Check(said.Count == 0, "recorder.which-ground: " + f.Key + ": the map stays empty, and its fault names all four files (" + (said.Count == 0 ? "in a field and in a siege" : string.Join("; ", said)) + ")");
                }
                Check(folders.Values.All(Free), "recorder.only-reads: after a failed reading no file is left open");
                Check(!MapFiles.Agrees(Must(folders["an empty folder"], 0, 0, 10, 10, 1, false), new List<double[]>()), "battle-picture.file-trusted: a map without heights and nothing asked isn't trusted");
            }

            /// <summary>Nobody holds a file of this folder open.</summary>
            private static bool Free(string folder)
            {
                foreach (string file in Directory.GetFiles(folder))
                    try { using (File.Open(file, FileMode.Open, FileAccess.Read, FileShare.None)) { } }
                    catch (IOException) { return false; }
                return true;
            }

            // ---------------------------------------------------------------- real maps and their recordings

            /// <summary>What a recording tells of its field: the battle's edge, the survey, and where the soldiers of its sample stood.</summary>
            private sealed class Recorded
            {
                public double MinX, MinY, MaxX, MaxY, X0, Y0, Step;
                public int Nx, Ny;
                public double[] Heights, Surface;
                public string Walk;
                public List<JObject> Objects, Places;
                public List<double[]> Men = new List<double[]>();
                /// <summary>The survey's points and their grid read from the files: point k of both lies at the same place.</summary>
                public FieldMap OnItsGrid(string folder, bool siege) => Must(folder, X0, Y0, X0 + (Nx - 1.5) * Step, Y0 + (Ny - 1.5) * Step, Step, siege);
                public FieldMap OnItsGrid(string folder, string levels, ICollection<int> closed = null) => ReadTold(folder, X0, Y0, X0 + (Nx - 1.5) * Step, Y0 + (Ny - 1.5) * Step, Step, true, levels, closed);
                public double X(int k) => X0 + k % Nx * Step;
                public double Y(int k) => Y0 + k / Nx * Step;
            }

            private static Recorded Recording(string file)
            {
                var r = new Recorded();
                using (Stream s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var t = new StreamReader(file.EndsWith(".gz") ? new GZipStream(s, CompressionMode.Decompress) : s))
                    for (string line; (line = t.ReadLine()) != null;)
                    {
                        if (line.StartsWith("{\"k\":\"header\""))
                        {
                            double[] edge = JObject.Parse(line)["boundary"].Select(v => (double)v).ToArray();
                            r.MinX = edge.Where((v, i) => i % 2 == 0).Min(); r.MaxX = edge.Where((v, i) => i % 2 == 0).Max();
                            r.MinY = edge.Where((v, i) => i % 2 == 1).Min(); r.MaxY = edge.Where((v, i) => i % 2 == 1).Max();
                        }
                        else if (line.StartsWith("{\"k\":\"ground\""))
                        {
                            JObject g = JObject.Parse(line);
                            r.X0 = (double)g["x0"]; r.Y0 = (double)g["y0"]; r.Step = (double)g["step"]; r.Nx = (int)g["nx"]; r.Ny = (int)g["ny"];
                            r.Heights = g["heights"].Select(v => (double)v).ToArray(); r.Surface = g["surface"].Select(v => (double)v).ToArray(); r.Walk = (string)g["walk"];
                            r.Objects = (g["objects"] ?? new JArray()).Cast<JObject>().ToList(); r.Places = (g["places"] ?? new JArray()).Cast<JObject>().ToList();
                        }
                        else if (line.StartsWith("{\"k\":\"frame\""))
                        {
                            // the sample alone, cut out of the line: x, y, team for each man
                            int from = line.IndexOf("\"a\":[", StringComparison.Ordinal), to = from < 0 ? -1 : line.IndexOf(']', from);
                            if (to < 0) continue;
                            string[] a = line.Substring(from + 5, to - from - 5).Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                            for (int i = 0; i + 2 < a.Length; i += 3) r.Men.Add(new[] { double.Parse(a[i], CultureInfo.InvariantCulture), double.Parse(a[i + 1], CultureInfo.InvariantCulture) });
                        }
                    }
                return r;
            }

            /// <summary>A recording by its name: in the module's data folder, else among those kept in docs/battle-discovery; null when it is in neither.</summary>
            private static string Find(string name)
            {
                string data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BannerlordAgents", "data");
                IEnumerable<string> found = Directory.Exists(data) ? Directory.GetDirectories(data).Select(d => Path.Combine(d, name + ".jsonl")).Where(File.Exists) : new string[0];
                for (DirectoryInfo d = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory); d != null; d = d.Parent)
                {
                    string kept = Path.Combine(d.FullName, "docs", "battle-discovery");
                    if (!Directory.Exists(kept)) continue;
                    found = found.Concat(Directory.GetFiles(kept, name + ".jsonl.gz", SearchOption.AllDirectories));
                    break;
                }
                return found.FirstOrDefault();
            }

            /// <summary>A map's folder in the installed game (GamePath.props beside the solution, BANNERLORD_DIR, then Steam's usual folder); null when it isn't there.</summary>
            private static string InGame(string scene)
            {
                string game = Environment.GetEnvironmentVariable("BANNERLORD_DIR");
                for (DirectoryInfo d = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory); d != null; d = d.Parent)
                {
                    string props = Path.Combine(d.FullName, "GamePath.props");
                    if (!File.Exists(props)) continue;
                    game = System.Xml.Linq.XDocument.Load(props).Descendants("BannerlordDir").Select(x => x.Value).FirstOrDefault() ?? game;
                    break;
                }
                if (string.IsNullOrWhiteSpace(game)) game = @"C:\Program Files (x86)\Steam\steamapps\common\Mount & Blade II Bannerlord";
                string modules = Path.Combine(game, "Modules");
                return Directory.Exists(modules) ? Directory.GetDirectories(modules).Select(m => Path.Combine(m, "SceneObj", scene)).FirstOrDefault(f => File.Exists(Path.Combine(f, "terrain.bin"))) : null;
            }

            private static byte At(FieldMap m, double x, double y)
            {
                int i = (int)Math.Round((x - m.X0) / m.Step), j = (int)Math.Round((y - m.Y0) / m.Step);
                return i < 0 || j < 0 || i >= m.Nx || j >= m.Ny ? (byte)0 : m.Walk[j * m.Nx + i];
            }

            private static readonly int[][] Beside = { new[] { 1, 0 }, new[] { -1, 0 }, new[] { 0, 1 }, new[] { 0, -1 }, new[] { 2, 0 }, new[] { -2, 0 }, new[] { 0, 2 }, new[] { 0, -2 }, new[] { 4, 0 }, new[] { -4, 0 }, new[] { 0, 4 }, new[] { 0, -4 } };

            /// <summary>Moved a few metres to any side, the files don't fit the recording clearly better: they lie where they should. fit: how badly they do at this offset.</summary>
            private static void InPlace(string id, string what, Func<int, int, double> fit)
            {
                double here = fit(0, 0);
                List<string> better = Beside.Where(b => fit(b[0], b[1]) < 0.8 * here).Select(b => b[0] + "/" + b[1] + " m").ToList();
                Check(better.Count == 0, id + ": " + what + " lies where the game has it, not some metres beside it (" + (better.Count == 0 ? "no other place fits clearly better" : "fits better at " + string.Join(", ", better)) + ")");
            }

            /// <summary>The heights of the files against those the game told the survey, point by point.</summary>
            private static void Heights(string name, FieldMap m, Recorded r)
            {
                InPlace("battle-picture.map-files", name + ": the height file", (dx, dy) => Enumerable.Range(0, r.Heights.Length).Average(k => m.HeightAt(r.X(k) + dx, r.Y(k) + dy) is double h ? Math.Abs(h - r.Heights[k]) : 0));
                List<double> off = Enumerable.Range(0, r.Heights.Length).Select(k => m.HeightAt(r.X(k), r.Y(k)) is double h ? Math.Abs(h - r.Heights[k]) : 999).OrderBy(d => d).ToList();
                Check(off.Count(d => d <= 0.5) >= 0.95 * off.Count && off[off.Count / 2] <= 0.1, "battle-picture.map-files: " + name + ": the files' heights are the game's (within 0.5 m at " + Share(off.Count(d => d <= 0.5), off.Count) + "; in the middle "
                      + off[off.Count / 2].ToString("0.000", CultureInfo.InvariantCulture) + " m off)");
                Check(MapFiles.Agrees(m, Enumerable.Range(0, r.Heights.Length).Select(k => new[] { r.X(k), r.Y(k), r.Heights[k] })), "battle-picture.file-trusted: " + name + ": so the files are trusted");
                Check(!MapFiles.Agrees(m, Enumerable.Range(0, r.Heights.Length).Select(k => new[] { r.X(k), r.Y(k), r.Heights[k] + 3 })), "battle-picture.file-trusted: " + name + ": and not when the game's ground lies 3 m higher, as another battle's would");
            }

            public static void Field(string dir)
            {
                string file = Find("battle-20261223-120047");
                if (!MapFileNames.All(f => File.Exists(Path.Combine(FieldFolder, f)))) { PassedOver("the field of Dec 23, 12:00: its files aren't here"); return; }
                FieldMap whole = Must(FieldFolder, 380, 380, 1220, 1220, 1, false);
                Check(whole.Fault == null, "recorder.which-ground: a real field is read whole, without a fault (" + (whole.Fault ?? "none") + ")");
                Check(whole.X0 == 380 && whole.Y0 == 380 && whole.Step == 1 && whole.Nx == 841 && whole.Ny == 841 && whole.Walk?.Length == 841 * 841, "recorder.ground-kept: 840 by 840 m at 1 m are 841 by 841 points from the rectangle's corner (" + whole.X0 + "/" + whole.Y0
                      + ", step " + whole.Step + ", " + whole.Nx + " by " + whole.Ny + ", " + (whole.Walk?.Length ?? 0) + " points)");
                Check(whole.Walk.All(v => v <= 1) && whole.Walk.Contains((byte)1) && whole.Walk.Contains((byte)0), "recorder.two-levels: outside a siege a point is only walkable or not");
                Rectangles(whole);
                Trees(whole);
                Trust(whole);
                if (file == null) PassedOver("the field of Dec 23, 12:00 against its recording, which isn't here");
                else FieldRecorded(whole, Recording(file));
                // it needs a copy of the field's files to break, for as long as it runs, and a reader that believes a broken size could ask for gigabytes: only when I ask for it
                if (Environment.GetEnvironmentVariable("GROUND_BROKEN") == "1") BrokenField(dir, whole);
                else PassedOver("missing and broken files of a field: set GROUND_BROKEN=1 to try them, with much memory free");
            }

            /// <summary>What Field passes over unless it is asked for it, alone.</summary>
            public static void BrokenAlone(string dir)
            {
                if (!MapFileNames.All(f => File.Exists(Path.Combine(FieldFolder, f)))) PassedOver("missing and broken files of a field: its files aren't here");
                else BrokenField(dir, Must(FieldFolder, 380, 380, 1220, 1220, 1, false));
            }

            private static void Rectangles(FieldMap whole)
            {
                // the grid's size, also where the rectangle isn't a number of steps, and where it is no wider than a point
                var bad = new List<string>();
                foreach (double[] q in new[] { new[] { 500.5, 600.25, 533, 655, 4, 10, 15 }, new[] { 500.0, 600, 520, 640, 4, 6, 11 }, new[] { 500.0, 600, 500.5, 600.5, 1, 2, 2 }, new[] { 700.0, 700, 700, 700, 1, 1, 1 }, new[] { 500.0, 500, 510, 503, 0.5, 21, 7 }, new[] { 640.0, 700, 900, 705, 2.5, 105, 3 } })
                {
                    FieldMap m = Must(FieldFolder, q[0], q[1], q[2], q[3], q[4], false);
                    if (m.X0 != q[0] || m.Y0 != q[1] || m.Step != q[4] || m.Nx != (int)q[5] || m.Ny != (int)q[6] || m.Walk?.Length != m.Nx * m.Ny || m.Fault != null) bad.Add(string.Join(" ", q.Take(5)) + ": " + m.Nx + " by " + m.Ny + " at " + m.X0 + "/" + m.Y0 + " " + m.Fault);
                }
                Check(bad.Count == 0, "recorder.ground-kept: the grid begins at the rectangle's corner and reaches its far edge or just past it (" + (bad.Count == 0 ? "6 rectangles" : string.Join("; ", bad.Take(3))) + ")");

                // the same ground whichever rectangle and step it is asked with; not square, so rows and columns can't be taken for each other
                FieldMap part = Must(FieldFolder, 500, 620, 900, 760, 1, false), coarse = Must(FieldFolder, 380, 380, 1220, 1220, 4, false), siege = Must(FieldFolder, 380, 380, 1220, 1220, 4, true);
                int off(FieldMap m) => Enumerable.Range(0, m.Nx * m.Ny).Count(k => m.Walk[k] != At(whole, m.X0 + k % m.Nx * m.Step, m.Y0 + k / m.Nx * m.Step));
                Check(off(part) <= part.Walk.Length / 1000 && part.Walk.Distinct().Count() == 2, "recorder.ground-kept: a part of the field shows the same ground at the same places (" + off(part) + " of " + part.Walk.Length + " points differ)");
                Check(off(coarse) <= coarse.Walk.Length / 1000, "recorder.ground-step: with a wider step the points in between are left out and the others are as before (" + off(coarse) + " of " + coarse.Walk.Length + " differ)");
                Check(siege.Walk.All(v => v <= 3) && siege.Walk.Zip(coarse.Walk, (a, b) => a != 0 == (b == 1)).All(s => s), "recorder.two-levels: read as a siege, men can stand at the same points, on whichever level");
                Check(siege.Walk.Count(v => (v & 1) != 0) > 0.9 * siege.Walk.Count(v => v != 0), "recorder.two-levels: and on an open field that is the ground, not a wall (" + Share(siege.Walk.Count(v => (v & 1) != 0), siege.Walk.Count(v => v != 0)) + ")");

                bool same(string levels, int[] closed) => ReadTold(FieldFolder, 500, 620, 900, 760, 1, false, levels, closed).Walk?.SequenceEqual(part.Walk) == true;
                Check(same(null, null) && same("", new int[0]), "contract: a field that has no stages and nothing shut reads the same when just that is told");

                // past the map's end nobody stands and nothing has a height
                FieldMap past = Must(FieldFolder, -100, 700, 60, 740, 4, false);
                Check(past.Nx == 41 && Enumerable.Range(0, past.Walk.Length).Where(k => past.X0 + k % past.Nx * past.Step < 0).All(k => past.Walk[k] == 0), "recorder.ground-kept: nobody can stand past the map's end");
                double?[] outside = { whole.HeightAt(-50, 800), whole.HeightAt(800, -50), whole.HeightAt(1700, 800), whole.HeightAt(800, 1700), whole.HeightAt(1e9, 1e9), whole.HeightAt(double.NaN, 800), whole.HeightAt(800, double.NaN), whole.HeightAt(double.MaxValue, 800),
                                      whole.HeightAt(double.NegativeInfinity, 800) };
                Check(outside.All(h => h == null), "contract: a point off the map has no height (" + string.Join(", ", outside.Select(h => h?.ToString(CultureInfo.InvariantCulture) ?? "none")) + ")");
                double[][] spots = { new[] { 30.0, 40 }, new[] { 200.0, 1500 }, new[] { 1500.0, 200 }, new[] { 1570.0, 1560 }, new[] { 700.0, 650 }, new[] { 801.37, 702.91 } };
                Check(spots.All(s => part.HeightAt(s[0], s[1]) is double h && Math.Abs(h - whole.HeightAt(s[0], s[1]).Value) < 1e-6), "contract: every point on the map has its height, also outside the rectangle asked for");

                // what can't be a rectangle or a step
                bad.Clear();
                foreach (double[] q in new[] { new[] { 380.0, 380, 1220, 1220, 0 }, new[] { 380.0, 380, 1220, 1220, -1 }, new[] { 1220.0, 380, 380, 1220, 4 }, new[] { 380.0, 1220, 1220, 380, 4 }, new[] { 380.0, 380, 1220, 1220, double.NaN }, new[] { double.NaN, 380, 1220, 1220, 4 },
                                               new[] { 380.0, 380, double.PositiveInfinity, 1220, 4 }, new[] { 380.0, 380, 1220, 1220, 1e-6 } })
                    foreach (bool s in new[] { false, true })
                    {
                        FieldMap m = Read(FieldFolder, q[0], q[1], q[2], q[3], q[4], s, out string threw);
                        string wrong = threw ?? (string.IsNullOrWhiteSpace(m.Fault) ? "no fault named" : !NoWalk(m) ? "a walking ground" : m.Trees == null ? "trees null" : null);
                        if (wrong == null && q.All(v => !double.IsNaN(v) && !double.IsInfinity(v)) && q[4] != 1e-6) wrong = NotEmpty(m);
                        if (wrong != null) bad.Add(string.Join(" ", q) + ": " + wrong);
                    }
                Check(bad.Count == 0, "contract: a step of nothing or less, a rectangle the wrong way round, one without numbers or a grid too fine to hold: a fault, no ground and never an error (" + (bad.Count == 0 ? "8 ways" : string.Join("; ", bad.Take(3))) + ")");

                // the computer's language writes 1.5 as 1,5
                FieldMap turkish = Must(FieldFolder, 500, 620, 900, 760, 1, false, "tr-TR");
                Check(turkish.Fault == null && spots.All(s => turkish.HeightAt(s[0], s[1]) is double h && Math.Abs(h - whole.HeightAt(s[0], s[1]).Value) < 1e-6) && turkish.Walk.SequenceEqual(part.Walk) && turkish.Trees.Count == part.Trees.Count,
                      "contract: the map reads the same on a computer that writes numbers with a comma (" + (turkish.Fault ?? turkish.Trees.Count + " trees") + ")");
            }

            private static void Trees(FieldMap whole)
            {
                FieldMap map = Must(FieldFolder, -1000, -1000, 3000, 3000, 50, false);
                Check(whole.TreesListed && map.Trees.Count == 10535, "battle-picture.every-tree: this map lists 10,535 trees (" + map.Trees.Count + ")");
                Check(whole.Trees.Count == 7955 && whole.Trees.All(t => t[0] >= 380 && t[0] <= 1220 && t[1] >= 380 && t[1] <= 1220), "recorder.woods-kept: 7,955 of them lie in the box round the field's edge, and only those are given (" + whole.Trees.Count + ")");
                Check(whole.Wood == null, "recorder.woods-kept: this map paints no woods, so there is none to tell of, not one of nothing (" + (whole.Wood == null ? "none" : whole.Wood.Length + " points") + ")");
                string set(IEnumerable<double[]> trees) => string.Join(" ", trees.Select(t => t[0].ToString("0.00", CultureInfo.InvariantCulture) + "/" + t[1].ToString("0.00", CultureInfo.InvariantCulture)).OrderBy(t => t, StringComparer.Ordinal));
                FieldMap part = Must(FieldFolder, 500, 620, 900, 760, 10, false);
                List<double[]> inside = whole.Trees.Where(t => t[0] >= 500 && t[0] <= 900 && t[1] >= 620 && t[1] <= 760).ToList();
                Check(inside.Count > 100 && set(part.Trees) == set(inside), "recorder.woods-kept: a part of the field gives exactly the trees inside it (" + part.Trees.Count + " for " + inside.Count + ")");

                // on the border, and where no tree stands
                double[] one = whole.Trees.OrderBy(t => Math.Abs(t[0] - 800) + Math.Abs(t[1] - 800)).First();
                bool holds(FieldMap m) => m.Trees.Any(t => Math.Abs(t[0] - one[0]) < 1e-6 && Math.Abs(t[1] - one[1]) < 1e-6);
                Check(holds(Must(FieldFolder, one[0], one[1], one[0] + 9, one[1] + 9, 1, false)) && holds(Must(FieldFolder, one[0] - 9, one[1] - 9, one[0], one[1], 1, false)), "recorder.woods-kept: a tree right on the rectangle's border belongs to it");
                double[] bare = null;
                for (double x = 400; x < 1200 && bare == null; x += 7) for (double y = 400; y < 1200 && bare == null; y += 7)
                    if (!whole.Trees.Any(t => t[0] > x - 1 && t[0] < x + 6 && t[1] > y - 1 && t[1] < y + 6)) bare = new[] { x, y };
                if (bare == null) return;
                FieldMap clear = Must(FieldFolder, bare[0], bare[1], bare[0] + 5, bare[1] + 5, 1, false);
                Check(clear.TreesListed && clear.Trees != null && clear.Trees.Count == 0 && clear.Fault == null, "recorder.woods-kept: where none stands the map still says that it lists its trees: none there is not the same as not known");
            }

            /// <summary>When a map is trusted, at its limits: the points' heights are the map's own, moved a little.</summary>
            private static void Trust(FieldMap m)
            {
                List<double[]> ground = Enumerable.Range(0, 1000).Select(i => new[] { 400.0 + i * 37 % 800, 410.0 + i * 53 % 790 }).Select(p => new[] { p[0], p[1], m.HeightAt(p[0], p[1]) ?? double.NaN }).Where(p => !double.IsNaN(p[2]) && p[2] + 0.5 - p[2] == 0.5 && p[2] - (p[2] - 0.5) == 0.5).ToList();
                // so many right ones, so many the given distance off, so many off the map, so many the game gave no height for; mixed, not one kind after the other
                bool asks(int right, int wrong, double by = 0.6, int off = 0, int nan = 0)
                {
                    int n = 0;
                    var p = new List<double[]>();
                    for (int i = 0; i < right; i++, n++) p.Add(new[] { ground[n][0], ground[n][1], ground[n][2] });
                    for (int i = 0; i < wrong; i++, n++) p.Add(new[] { ground[n][0], ground[n][1], ground[n][2] + (i % 2 == 0 ? by : -by) });
                    for (int i = 0; i < off; i++) p.Add(new[] { -500.0 - i, 700, 10 });
                    for (int i = 0; i < nan; i++, n++) p.Add(new[] { ground[n][0], ground[n][1], double.NaN });
                    var rnd = new Random(right * 31 + wrong);
                    return MapFiles.Agrees(m, p.OrderBy(x => rnd.Next()));   // handed over as it comes, not as a list
                }
                Check(ground.Count > 400, "contract: this map has heights to try the trust on (" + ground.Count + " points)");
                Check(asks(90, 10) && !asks(89, 11), "battle-picture.file-trusted: 90 of 100 heights right are enough, 89 are not");
                List<int> slips = Enumerable.Range(5, 196).Where(n => { int need = (9 * n + 9) / 10; return !asks(need, n - need) || asks(need - 1, n - need + 1); }).ToList();
                Check(slips.Count == 0, "battle-picture.check-points: the same share decides at every number of points from 5 to 200 (" + (slips.Count == 0 ? "all" : "not at " + string.Join(", ", slips.Take(8))) + ")");
                Check(asks(0, 20, 0.49) && !asks(0, 20, 0.51), "battle-picture.file-trusted: 0.49 m off, above or below, is still right, 0.51 m is not");
                Check(asks(0, 20, 0.5), "contract: exactly 0.5 m off is still right");
                Check(asks(5, 0) && !asks(4, 0) && !asks(1, 0) && !asks(0, 0), "contract: five points are the least that count, four right ones don't make a map trusted");
                Check(!asks(4, 0, nan: 50) && asks(5, 0, nan: 50) && asks(18, 2, nan: 30) && !asks(17, 3, nan: 30), "contract: a point the game gave no height for counts neither for nor against");
                Check(asks(18, 0, off: 2) && !asks(17, 0, off: 3) && !asks(5, 0, off: 1) && !asks(0, 0, off: 20), "contract: a point the files have no height for counts against them");
            }

            private static void FieldRecorded(FieldMap whole, Recorded r)
            {
                Heights("the field of Dec 23, 12:00", whole, r);
                Check(!MapFiles.Agrees(whole, Enumerable.Range(0, r.Heights.Length).Select(k => new[] { r.Y(k), r.X(k), r.Heights[k] })), "battle-picture.file-trusted: the field of Dec 23, 12:00: nor with east and north taken for each other");
                FieldMap m = r.OnItsGrid(FieldFolder, false);
                Check(m.Nx == r.Nx && m.Ny == r.Ny, "recorder.ground-kept: read at the survey's step the grid is the survey's (" + m.Nx + " by " + m.Ny + ")");
                List<int> bare = Enumerable.Range(0, r.Walk.Length).Where(k => r.Surface[k] == 0).ToList(), walks = bare.Where(k => r.Walk[k] == '1').ToList(), stops = bare.Where(k => r.Walk[k] == '0').ToList();
                Check(walks.Count(k => m.Walk[k] == 1) >= 0.97 * walks.Count, "battle-picture.walkable: where the game let men walk on open ground, the files do too (" + Share(walks.Count(k => m.Walk[k] == 1), walks.Count) + ")");
                Check(stops.Count(k => m.Walk[k] == 0) >= 0.85 * stops.Count, "battle-picture.walkable: where it let nobody walk on open ground, mostly deep water, the files don't either (" + Share(stops.Count(k => m.Walk[k] == 0), stops.Count) + ")");
                InPlace("battle-picture.walkable", "the walking ground", (dx, dy) => bare.Count(k => (At(whole, r.X(k) + dx, r.Y(k) + dy) != 0) != (r.Walk[k] == '1')));
                Check(r.Men.Count(p => At(whole, p[0], p[1]) != 0) >= 0.97 * r.Men.Count, "battle-picture.walkable: the battle's soldiers stood on that ground (" + Share(r.Men.Count(p => At(whole, p[0], p[1]) != 0), r.Men.Count) + ")");

                // the entry: at 26 of 30 surveyed points right by a listed trunk, something stood
                var cells = new HashSet<int>();
                foreach (double[] t in whole.Trees)
                {
                    int i = (int)Math.Round((t[0] - r.X0) / r.Step), j = (int)Math.Round((t[1] - r.Y0) / r.Step), k = j * r.Nx + i;
                    if (i >= 0 && j >= 0 && i < r.Nx && j < r.Ny && Math.Pow(t[0] - r.X(k), 2) + Math.Pow(t[1] - r.Y(k), 2) <= 0.2 * 0.2) cells.Add(k);
                }
                Check(cells.Count >= 10 && cells.Count(k => r.Surface[k] > 0) >= 0.6 * cells.Count, "battle-picture.every-tree: where a surveyed point lies right by a listed tree, the survey found something standing (" + Share(cells.Count(k => r.Surface[k] > 0), cells.Count) + "; over the whole field "
                      + Share(r.Surface.Count(s => s > 0), r.Surface.Length) + ")");
            }

            private static void BrokenField(string dir, FieldMap whole)
            {
                string copy = Path.Combine(dir, "field");
                Directory.CreateDirectory(copy);
                foreach (string f in MapFileNames) File.Copy(Path.Combine(FieldFolder, f), Path.Combine(copy, f), true);
                string at(string f) => Path.Combine(copy, f);
                FieldMap read(out string threw) => Read(copy, 380, 380, 1220, 1220, 4, false, out threw);
                bool right(FieldMap m, double x, double y) => m.HeightAt(x, y) is double h && Math.Abs(h - whole.HeightAt(x, y).Value) < 0.001;
                double[][] spots = Enumerable.Range(0, 40).Select(i => new[] { 390.0 + i * 20.5, 1210 - i * 19.75 }).ToArray();
                bool walks(FieldMap m) => m.Walk?.Length == 211 * 211 && Enumerable.Range(0, m.Walk.Length).Count(k => m.Walk[k] != At(whole, 380 + k % 211 * 4, 380 + k / 211 * 4)) < 45;
                bool heights(FieldMap m) => spots.All(s => right(m, s[0], s[1]));
                bool noHeights(FieldMap m) => spots.All(s => m.HeightAt(s[0], s[1]) == null);
                bool trees(FieldMap m) => m.TreesListed && m.Trees.Count == whole.Trees.Count;

                // what this file gives is empty, what the others give is there, and the fault names this one (and the trees' list when that is away too)
                string wrong(string f, FieldMap m, bool flora, bool gone = false)
                {
                    // the scene is text: if all that is asked of it stood before the cut, nothing failed, and then all has to be right
                    if (!Names(m, f) && f == "scene.xscene" && !gone && heights(m) && walks(m)) return null;
                    if (!Names(m, f)) return "fault: " + (m.Fault ?? "none");
                    if (f != "flora.bin" && !flora && !Names(m, "flora.bin")) return "the missing flora.bin isn't named: " + m.Fault;
                    foreach (string o in MapFileNames) if (o != f && (o != "flora.bin" || flora) && f != "scene.xscene" && Names(m, o)) return "names " + o + " too: " + m.Fault;
                    if (m.Trees == null) return "trees null";
                    if (m.Wood != null) return "painted woods";
                    if (f == "terrain.bin") return !noHeights(m) ? "a height" : !walks(m) ? "the walking ground is gone too" : MapFiles.Agrees(m, spots.Select(s => new[] { s[0], s[1], whole.HeightAt(s[0], s[1]).Value })) ? "trusted" : flora && !trees(m) ? "the trees are gone too" : null;
                    if (f == "navmesh.bin") return !NoWalk(m) ? "a walking ground" : !heights(m) ? "the heights are gone too" : flora && !trees(m) ? "the trees are gone too" : null;
                    if (f == "flora.bin") return !NoTrees(m) ? m.Trees.Count + " trees, listed " + m.TreesListed : !heights(m) || !walks(m) ? "more than the trees is gone" : null;
                    // the scene says how high the heights reach: without it a height is not known, or right all the same, never a wrong one
                    if (noHeights(m) && !Names(m, "terrain.bin")) return "terrain.bin, which can't be read without it, isn't named: " + m.Fault;
                    return !noHeights(m) && !heights(m) ? "wrong heights" : !NoWalk(m) && !walks(m) ? "another walking ground" : null;
                }
                var how = new Dictionary<string, Func<byte[], byte[]>>
                {
                    ["empty"] = b => new byte[0], ["cut after 3 bytes"] = b => b.Take(3).ToArray(), ["cut after 64 bytes"] = b => b.Take(64).ToArray(), ["a hundredth of it"] = b => b.Take(b.Length / 100).ToArray(),
                    ["a fifth of it"] = b => b.Take(b.Length / 5).ToArray(), ["noise"] = b => Noise(b.Length, 20000), ["its beginning, then noise"] = b => b.Take(64).Concat(Noise(b.Length + 1, 50000)).ToArray()
                };
                string away = Path.Combine(dir, "away");
                foreach (string f in MapFileNames)
                {
                    var bad = new List<string>();
                    byte[] was = File.ReadAllBytes(at(f));
                    // once with everything else in place, then without the trees' list, which is by far the largest file
                    File.Move(at(f), away);
                    FieldMap m = read(out string threw);
                    string w = threw ?? wrong(f, m, true, true);
                    if (w != null) bad.Add("missing: " + w);
                    m = Read(copy, 380, 380, 1220, 1220, 4, true, out threw);   // which level a point is on may be unknown then: no error, and the file is named
                    if (threw != null || !Names(m, f)) bad.Add("missing in a siege: " + (threw ?? "fault: " + (m.Fault ?? "none")));
                    Check(bad.Count == 0, "recorder.which-ground: without " + f + " only what it gives is empty, and the fault names it (" + (bad.Count == 0 ? m.Fault : bad[0]) + ")");
                    bad.Clear();
                    string floraAway = Path.Combine(dir, "flora-away");
                    if (f != "flora.bin") File.Move(at("flora.bin"), floraAway);
                    foreach (KeyValuePair<string, Func<byte[], byte[]>> h in how)
                    {
                        File.WriteAllBytes(at(f), h.Value(was));
                        m = read(out threw);
                        w = threw ?? wrong(f, m, f == "flora.bin");
                        if (w != null) bad.Add(h.Key + ": " + w);
                    }
                    File.Delete(at(f));
                    File.Move(away, at(f));
                    using (File.Open(at(f), FileMode.Open, FileAccess.Read, FileShare.None))
                    {
                        m = read(out threw);
                        w = threw ?? wrong(f, m, f == "flora.bin");
                        if (w != null) bad.Add("held by another program: " + w);
                    }
                    if (f != "flora.bin") File.Move(floraAway, at("flora.bin"));
                    Check(bad.Count == 0, "recorder.which-ground: " + f + " cut short, full of nonsense or held by another program: empty and named, never an error or half a field (" + (bad.Count == 0 ? how.Count + 1 + " ways" : string.Join("; ", bad.Take(4))) + ")");
                }

                // a few bytes changed somewhere in the middle: nobody can always tell, but it never stops the recorder
                var hurt = new List<string>();
                File.Move(at("flora.bin"), away);
                foreach (string f in MapFileNames.Where(n => n != "flora.bin"))
                {
                    byte[] was = File.ReadAllBytes(at(f));
                    for (int seed = 0; seed < 6; seed++)
                    {
                        var rnd = new Random(seed);
                        byte[] b = (byte[])was.Clone();
                        for (int i = 0; i < 20; i++) b[rnd.Next(seed < 3 ? 400 : b.Length)] = (byte)rnd.Next(256);
                        File.WriteAllBytes(at(f), b);
                        FieldMap m = read(out string threw);
                        string w = threw ?? (!NoWalk(m) && (m.Walk.Length != m.Nx * m.Ny || m.Walk.Any(v => v > 1)) ? "an odd walking ground" : m.Trees == null ? "trees null" : null);
                        if (w != null) hurt.Add(f + " " + seed + ": " + w);
                    }
                    File.WriteAllBytes(at(f), was);
                }
                File.Move(away, at("flora.bin"));
                Check(hurt.Count == 0, "contract: a file with some bytes changed never throws and never gives a ground of another size (" + (hurt.Count == 0 ? "18 ways" : string.Join("; ", hurt.Take(3))) + ")");

                FieldMap again = read(out string last);
                Check(last == null && again.Fault == null && walks(again) && heights(again) && trees(again), "recorder.which-ground: with every file back in place the field reads whole again (" + (last ?? again?.Fault ?? "no fault") + ")");
                Check(Free(copy) && Directory.GetFileSystemEntries(copy).Length == 4, "recorder.only-reads: the reading leaves no file open and puts none beside them");
            }

            public static void OwnMaps()
            {
                foreach (string[] c in new[] { new[] { "sturgia_castle_003", "battle-20261221-205950" }, new[] { "sturgia_castle_siege_001", "battle-20261223-113823" } })
                {
                    string folder = InGame(c[0]), file = Find(c[1]);
                    if (folder == null || file == null) PassedOver(c[0] + ": " + (folder == null ? "the map isn't in the game's folder" : "its recording isn't here"));
                    else Alone(c[0], () => Castle(c[0], folder, Recording(file)));
                }
                string village = InGame("sturgia_village_h"), fight = Find("battle-20261223-170741");
                if (village == null || fight == null) PassedOver("sturgia_village_h: " + (village == null ? "the map isn't in the game's folder" : "its recording isn't here"));
                else Alone("sturgia_village_h", () => Village(village, Recording(fight)));
            }

            /// <summary>What one map trips over is its own failure: the others are still looked at.</summary>
            private static void Alone(string name, Action look)
            {
                try { look(); }
                catch (Exception e) { Check(false, "recorder.which-ground: " + name + ": stopped by " + e.GetType().Name + ": " + e.Message); }
            }

            /// <summary>A castle read at one stage of its walls: on the survey's grid and at 1 m, how many of the storm's soldiers it carries, and at how many of the high places it has a wall.</summary>
            private sealed class Stage
            {
                public string Levels;
                public FieldMap Grid, Fine;
                public int Men, High;
            }

            /// <summary>
            /// A castle's files hold every stage of its walls, and recordings before version 4 don't say at which one the storm was fought. So each stage is read, the one whose ground
            /// carries the most soldiers is taken, and everything is held against that one. Which ground was shut these recordings don't say either: none is named, so the ground of a
            /// breached wall is open.
            /// </summary>
            private static void Castle(string name, string folder, Recorded r)
            {
                // clear places only: open ground, and what the survey found men could walk on more than 4 m above the ground
                List<int> all = Enumerable.Range(0, r.Walk.Length).ToList(), open = all.Where(k => r.Surface[k] == 0 && r.Walk[k] == '1').ToList(), high = all.Where(k => r.Surface[k] > 4 && r.Walk[k] == '1').ToList(), closed = all.Where(k => r.Surface[k] == 0 && r.Walk[k] == '0').ToList();
                List<JObject> gates = r.Objects.Where(o => (string)o["kind"] == "gate").ToList(), walls = r.Objects.Where(o => (string)o["kind"] == "wall").GroupBy(o => Math.Round((double)o["x"]) + "/" + Math.Round((double)o["y"])).Select(g => g.First()).ToList();
                List<byte> round(FieldMap f, JObject o, int far)
                {
                    double x = (double)o["x"], y = (double)o["y"];
                    int i0 = (int)((x - f.X0) / f.Step), j0 = (int)((y - f.Y0) / f.Step);
                    return (from i in Enumerable.Range(i0 - far - 1, 2 * far + 3) from j in Enumerable.Range(j0 - far - 1, 2 * far + 3)
                            where i >= 0 && j >= 0 && i < f.Nx && j < f.Ny && Math.Pow(f.X0 + i * f.Step - x, 2) + Math.Pow(f.Y0 + j * f.Step - y, 2) <= far * far select f.Walk[j * f.Nx + i]).ToList();
                }
                string[] passages(FieldMap f) => gates.Select(g => { List<byte> p = round(f, g, 3); return (p.Count > 0 && p.Count(v => (v & 1) != 0) * 4 >= p.Count ? "" : "! ") + (string)g["id"] + " " + p.Count(v => (v & 1) != 0) + " of " + p.Count; }).ToArray();
                int up(FieldMap f) => walls.Count(w => round(f, w, 4).Any(v => (v & 2) != 0));

                var stages = new List<Stage>();
                foreach (string levels in new[] { "level_1 siege", "level_2 siege", "level_3 siege" })
                {
                    var s = new Stage { Levels = levels, Grid = r.OnItsGrid(folder, levels), Fine = ReadTold(folder, r.MinX, r.MinY, r.MaxX, r.MaxY, 1, true, levels) };
                    bool whole = s.Grid.Fault == null && s.Fine.Fault == null && s.Grid.Walk?.Length == r.Walk.Length && s.Fine.Walk?.Length == s.Fine.Nx * s.Fine.Ny;
                    Check(whole, "recorder.which-ground: " + name + " is read whole at " + levels + ", without a fault (" + (s.Grid.Fault ?? s.Fine.Fault ?? "none") + ")");
                    if (!whole) return;
                    s.Men = r.Men.Count(p => At(s.Fine, p[0], p[1]) != 0);
                    s.High = high.Count(k => (s.Grid.Walk[k] & 2) != 0);
                    stages.Add(s);
                    Console.WriteLine("  tried: " + name + " at " + levels + ": carries " + Share(s.Men, r.Men.Count) + " of the soldiers; a wall at " + Share(s.High, high.Count) + " of the high places; open ground is ground at " + Share(open.Count(k => (s.Grid.Walk[k] & 1) != 0), open.Count)
                        + ", under a wall at " + open.Count(k => (s.Grid.Walk[k] & 2) != 0) + "; closed ground stays closed at " + Share(closed.Count(k => s.Grid.Walk[k] == 0), closed.Count) + "; gates " + string.Join(", ", passages(s.Fine)) + "; a wall by " + up(s.Fine) + " of " + walls.Count + " sections");
                }

                // not by accident: three real stages, each with ground that the others don't have, and one of them fits best whichever way it is asked
                var pairs = new List<string>();
                bool apart = true;
                foreach (int[] p in new[] { new[] { 0, 1 }, new[] { 0, 2 }, new[] { 1, 2 } })
                {
                    byte[] a = stages[p[0]].Fine.Walk, b = stages[p[1]].Fine.Walk;
                    int first = Enumerable.Range(0, a.Length).Count(k => a[k] != 0 && b[k] == 0), second = Enumerable.Range(0, a.Length).Count(k => a[k] == 0 && b[k] != 0);
                    apart &= first > 0 && second > 0 && first + second >= 100;
                    pairs.Add("only " + (p[0] + 1) + ", not " + (p[1] + 1) + ": " + first + ", the other way " + second);
                }
                Check(apart, "contract: " + name + ": its three stages can be walked on at different places (points of a metre: " + string.Join("; ", pairs) + ")");
                // within half a percent the soldiers don't tell two stages apart (sturgia_castle_siege_001: 96.6% at level 1, 96.5% at level 2): there the walls decide
                int nearly = stages.Max(s => s.Men) - r.Men.Count / 200;
                Stage best = stages.Where(s => s.Men >= nearly).OrderByDescending(s => s.High).ThenByDescending(s => s.Men).First();
                int most = stages.Max(s => s.High);
                Check(best.High == most, "contract: " + name + ": the soldiers and the high places point to the same stage (the soldiers to " + best.Levels + "; the high places to " + string.Join(" and ", stages.Where(s => s.High == most).Select(s => s.Levels)) + ")");
                Untold(name, folder, r, stages);
                string fought = name + " at " + best.Levels;

                FieldMap m = best.Grid, fine = best.Fine;
                Heights(fought, m, r);
                Check(m.Walk.All(v => v <= 3) && Must(folder, r.X0, r.Y0, r.X0 + 400, r.Y0 + 400, 4, false).Walk.All(v => v <= 1) && ReadTold(folder, r.X0, r.Y0, r.X0 + 400, r.Y0 + 400, 4, false, best.Levels).Walk.All(v => v <= 1), "recorder.two-levels: " + fought + ": 0 to 3 in a siege, only 0 and 1 without");
                Check(open.Count(k => (m.Walk[k] & 1) != 0) >= 0.9 * open.Count && open.Count(k => (m.Walk[k] & 2) != 0) <= 0.05 * open.Count, "recorder.two-levels: " + fought + ": open ground is ground (" + Share(open.Count(k => (m.Walk[k] & 1) != 0), open.Count) + "), with no wall above it ("
                      + Share(open.Count(k => (m.Walk[k] & 2) != 0), open.Count) + ")");
                Check(best.High >= 0.75 * high.Count, "recorder.two-levels: " + fought + ": where men can walk more than 4 m above the ground, they stand on a wall (" + Share(best.High, high.Count) + ")");
                Check(closed.Count(k => m.Walk[k] == 0) >= 0.75 * closed.Count, "battle-picture.walkable: " + fought + ": open ground the game let nobody walk on stays closed (" + Share(closed.Count(k => m.Walk[k] == 0), closed.Count) + ")");
                Check(best.Men >= 0.96 * r.Men.Count, "recorder.under-a-roof: " + fought + ": the storm's soldiers stood on that ground, in gates and under roofs too, where the survey sees none (" + Share(best.Men, r.Men.Count) + ")");
                InPlace("battle-picture.walkable", fought + ": the walking ground", (dx, dy) => open.Concat(closed).Count(k => (At(fine, r.X(k) + dx, r.Y(k) + dy) != 0) != (r.Walk[k] == '1')));
                Check(gates.Count == 2 && passages(fine).All(p => p[0] != '!'), "recorder.under-a-roof: " + fought + ": men can stand on the ground in both gate passages (" + string.Join("; ", passages(fine)) + ")");
                Check(up(fine) >= 0.7 * walls.Count, "recorder.two-levels: " + fought + ": there is a wall to stand on by the recorded sections (" + Share(up(fine), walls.Count) + ")");
                Check(fine.Walk.Any(v => v == 3) && fine.Walk.Any(v => v == 2), "recorder.two-levels: " + fought + ": some points are both, the ground below and the wall above (" + fine.Walk.Count(v => v == 3) + " both, " + fine.Walk.Count(v => v == 2) + " wall alone)");
            }

            /// <summary>The second form against the first, and what it does when what it is told is odd.</summary>
            private static void Untold(string name, string folder, Recorded r, List<Stage> stages)
            {
                FieldMap first = r.OnItsGrid(folder, true), none = r.OnItsGrid(folder, null);
                Check(none.Walk != null && first.Walk != null && none.Walk.SequenceEqual(first.Walk), "contract: " + name + ": told no stage, the second form reads what the first does");
                int[] off = stages.Select(s => Enumerable.Range(0, s.Grid.Walk.Length).Count(k => s.Grid.Walk[k] != first.Walk[k])).ToArray();
                Check(off[2] < off[0] && off[2] < off[1], "contract: " + name + ": without a stage the highest one is read (points that differ from stage 1, 2 and 3: " + string.Join(", ", off) + ")");

                // the numbers of the shut ground aren't recorded: with every one from 0 to 100,000 shut, much must go and nothing may open
                FieldMap shut = r.OnItsGrid(folder, "level_3 siege", new HashSet<int>(Enumerable.Range(0, 100001))), nothing = r.OnItsGrid(folder, "level_3 siege", new List<int>());
                byte[] was = stages[2].Grid.Walk;
                bool read = shut.Walk?.Length == was.Length && nothing.Walk?.Length == was.Length;
                Check(read && Enumerable.Range(0, was.Length).All(k => (shut.Walk[k] & ~was[k]) == 0) && shut.Walk.Count(v => v != 0) < was.Count(v => v != 0) && nothing.Walk.SequenceEqual(was),
                      "contract: " + name + ": ground that is shut can't be walked on, no other opens for it, and an empty list shuts none (" + (read ? was.Count(v => v != 0) + " points open, " + shut.Walk.Count(v => v != 0) + " with all shut" : shut.Fault ?? nothing.Fault) + ")");

                var odd = new List<string>();
                foreach (string levels in new[] { "", "  ", "siege", "level_9 siege", "level_1", "level_1 level_2 siege", "siege  level_2 ", "level_1;siege", "nonsense" })
                {
                    FieldMap m = Read(folder, r.X0, r.Y0, r.X0 + 200, r.Y0 + 200, 8, true, out string threw, told: true, levels: levels);
                    string wrong = threw ?? (m.Fault == null && (m.Walk?.Length != m.Nx * m.Ny || m.Walk.Any(v => v > 3)) ? "no ground, and no fault either" : null);
                    if (wrong != null) odd.Add("\"" + levels + "\": " + wrong);
                }
                Check(odd.Count == 0, "contract: " + name + ": levels the map doesn't have, or none that can be made out, never stop the reading with an error (" + (odd.Count == 0 ? "9 ways" : string.Join("; ", odd.Take(3))) + ")");
            }

            private static void Village(string folder, Recorded r)
            {
                const string name = "sturgia_village_h";
                FieldMap m = r.OnItsGrid(folder, false);
                Check(m.Fault == null, "recorder.which-ground: " + name + " is read whole, without a fault (" + (m.Fault ?? "none") + ")");
                Heights(name, m, r);
                double width = r.X0 + (r.Nx - 1.5) * r.Step - m.X0, depth = r.Y0 + (r.Ny - 1.5) * r.Step - m.Y0;
                Check(m.Wood != null && m.WoodStep > 0 && m.Wood.Length == m.WoodNx * m.WoodNy && m.WoodNx * m.WoodStep >= width && m.WoodNy * m.WoodStep >= depth, "recorder.woods-kept: " + name + " paints its woods: how thick they stand is told over the whole rectangle ("
                      + (m.Wood == null ? "none" : m.WoodNx + " by " + m.WoodNy + " points, " + m.WoodStep.ToString(CultureInfo.InvariantCulture) + " m apart") + ")");
                if (m.Wood == null) return;
                // the entry: in each circle marked as a forest a third to three quarters was wood, and half of the whole field
                double wooded(Func<double, double, bool> where)
                {
                    List<int> k = Enumerable.Range(0, m.Wood.Length).Where(i => where(m.X0 + i % m.WoodNx * m.WoodStep, m.Y0 + i / m.WoodNx * m.WoodStep)).ToList();
                    return k.Count == 0 ? 0 : (double)k.Count(i => m.Wood[i] > 0) / k.Count;
                }
                double[] circles = r.Places.Where(p => (string)p["kind"] == "Forest").Select(p => wooded((x, y) => Math.Pow(x - (double)p["x"], 2) + Math.Pow(y - (double)p["y"], 2) <= Math.Pow((double)p["radius"], 2))).ToArray();
                double field = wooded((x, y) => x >= r.MinX && x <= r.MaxX && y >= r.MinY && y <= r.MaxY);
                Check(circles.Length == 3 && circles.All(c => c >= 0.25) && field >= 0.3 && field <= 0.95, "battle-picture.forest-marks: " + name + ": wood stands in every marked forest and on about half of the field (" + string.Join(", ", circles.Select(c => (100 * c).ToString("0") + "%")) + "; the field "
                      + (100 * field).ToString("0") + "%)");
                Check(m.Wood.Distinct().Count() > 3, "recorder.woods-kept: " + name + ": and it is told how thickly, not only where (" + m.Wood.Distinct().Count() + " different values)");
            }
        }
    }
}
