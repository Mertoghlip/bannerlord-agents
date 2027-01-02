using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using BannerlordAgents.Common;

namespace BattleTests
{
    /// <summary>
    /// How wide a gate and a breach are told (battle-siege.opening-width, breach-least, gate-least): as wide as men get through in a press, and how much of that is ground for ranks. Written from the entries and from contract
    /// battle-first-battle, section 10, alone. The castles are made up, written as the game's own map files; then some of the game's own, where it is installed.
    /// </summary>
    internal static class OpeningChecks
    {
        private static string _root;
        private static int _folders;
        private static void Check(bool ok, string what) => Program.Check(ok, what);
        private static string N(double d) => d.ToString("0.##", CultureInfo.InvariantCulture);

        public static void Run(string root)
        {
            _root = root;
            CultureInfo was = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("de-DE");   // a computer that writes its numbers with a comma
                Program.Part("battle-siege.opening-width: gates of every width", () => Widths("gate"));
                Program.Part("battle-siege.opening-width: breaches of every width", () => Widths("breach"));
                Program.Part("contract battle-first-battle 10: no ground, no place", WithoutGround);
                Program.Part("battle-siege.opening-width: the game's own castles", OnRealMaps);
            }
            finally { CultureInfo.CurrentCulture = was; }
        }

        /// <summary>An opening in the wall: where it lies along it, how wide its ground is, and the number of that ground. wide 0: no ground at all.</summary>
        private sealed class Gap { public double At, Wide; public bool Gate; public string Side; public int Number => Gate ? 7 : Side == "left" ? 262 : 263; public int Wall => Side == "left" ? 251 : 252; }

        /// <summary>A field before a wall 6 m thick that runs along x, a yard behind it, and the ground in each opening, all of one piece, since the corners are shared.</summary>
        private static string Castle(params Gap[] gaps)
        {
            string folder = Path.Combine(_root, "castle" + _folders++);
            Directory.CreateDirectory(folder);
            var g = new SpotChecks.Mesh();
            var cuts = new SortedSet<double> { 0, 120 };
            foreach (Gap o in gaps.Where(o => o.Wide > 0)) { cuts.Add(o.At - o.Wide / 2); cuts.Add(o.At + o.Wide / 2); }
            double[] x = cuts.ToArray();
            for (int i = 0; i + 1 < x.Length; i++)
            {
                g.Quad(x[i], 20, x[i + 1], 80, 0, 0);
                g.Quad(x[i], 86, x[i + 1], 140, 0, 0, 1);
                Gap o = gaps.FirstOrDefault(q => q.Wide > 0 && Math.Abs(q.At - (x[i] + x[i + 1]) / 2) < 0.001);
                if (o != null) g.Quad(x[i], 80, x[i + 1], 86, 0, 0, o.Number);
            }
            g.Write(Path.Combine(folder, "navmesh.bin"));
            string F(double v) => v.ToString("0.000", CultureInfo.InvariantCulture);
            string Script(string name, params string[] v) => "<scripts><script name=\"" + name + "\"><variables>" + string.Concat(Enumerable.Range(0, v.Length / 2).Select(i => "<variable name=\"" + v[2 * i] + "\" value=\"" + v[2 * i + 1] + "\"/>")) + "</variables></script></scripts>";
            // turned by half a circle: they look at the field
            string One(string prefab, string script, double at) => "<game_entity name=\"" + prefab + "\" prefab=\"" + prefab + "\"><transform position=\"" + F(at) + ", 83.000, 0.000\" rotation_euler=\"0.000, 0.000, 3.142\"/>" + script + "<levels><level name=\"level_1\"/><level name=\"siege\"/></levels></game_entity>";
            var all = new StringBuilder();
            foreach (Gap o in gaps)
                all.Append(o.Gate ? One("my_gate", Script("CastleGate", "NavigationMeshId", "7", "NavigationMeshIdToDisableOnOpen", "-1", "SideTag", "middle"), o.At)
                    : One("my_wall_" + o.Side, Script("WallSegment", "_properGroundOutsideNavmeshID", "0", "_properGroundInsideNavmeshID", "0", "_underDebrisOutsideNavmeshID", "0", "_underDebrisInsideNavmeshID", "0", "_overDebrisOutsideNavmeshID", "0", "_overDebrisInsideNavmeshID", "0",
                        "_underDebrisGenericNavmeshID", "0", "_overDebrisGenericNavmeshID", "" + o.Number, "_onSolidWallGenericNavmeshID", "" + o.Wall, "SideTag", o.Side), o.At));
            File.WriteAllText(Path.Combine(folder, "scene.xscene"), "<scene><levels><level name=\"base\" mask=\"1\"/><level name=\"level_1\" mask=\"2\"/><level name=\"siege\" mask=\"4\"/></levels><entities>" + all + "</entities></scene>");
            return folder;
        }
        private static List<CastlePlace> Find(string folder, out string fault, params int[] closed) => CastlePlaces.Find(folder, "level_1 siege", closed.ToList(), null, null, 40, 20, out fault) ?? new List<CastlePlace>();
        private static string Say(CastlePlace p) => p == null ? "no place" : p.Name + ", " + p.Kind + ": Width " + N(p.Width) + ", Opening " + N(p.Opening) + ", \"" + p.Says + "\"";

        private static double Least(string kind) => kind == "breach" ? 3.0 : 2.2;
        private static readonly Regex Press = new Regex(@", so wide men get through in a press, and (?<ground>\d+(\.\d)?) m of it is ground for ranks$");

        /// <summary>What is wrong with one of these places by the rule; null when nothing is.</summary>
        private static string Wrong(CastlePlace p)
        {
            if (p.Kind != "gate" && p.Kind != "breach") return p.Opening != 0 ? "another kind has an opening" : Press.IsMatch(p.Says ?? "") || (p.Says ?? "").Contains("in a press") ? "another kind speaks of a press" : null;
            if (!(p.Width > 0)) return "it has no ground";
            if (Math.Abs(p.Opening - Math.Max(p.Width, Least(p.Kind))) > 0.051) return "its opening isn't its ground, at least " + N(Least(p.Kind));
            Match m = Press.Match(p.Says ?? "");
            bool more = Math.Round(p.Opening, 1) > Math.Round(p.Width, 1);
            if (more != m.Success || !more && (p.Says ?? "").Contains("in a press")) return more ? "it isn't said how much of it is ground" : "it is said though all of it is ground";
            if (more && Math.Abs(double.Parse(m.Groups["ground"].Value, CultureInfo.InvariantCulture) - p.Width) > 0.0501) return "the ground told is another";
            return null;
        }

        private static void Widths(string kind)
        {
            bool gate = kind == "gate";
            foreach (double wide in gate ? new[] { 1.0, 1.7, 2.1, 2.2, 2.3, 3.0, 4.5 } : new[] { 1.0, 1.7, 2.2, 2.6, 2.9, 3.0, 3.1, 4.0, 7.0 })
            {
                string folder = Castle(new Gap { At = 60, Wide = wide, Gate = gate, Side = gate ? "middle" : "left" });
                List<CastlePlace> all = Find(folder, out string fault, gate ? new int[0] : new[] { 251 });
                CastlePlace p = all.FirstOrDefault(q => q.Kind == kind);
                Check(all.Count(q => q.Kind == kind) == 1 && fault == null && Math.Abs(p.Width - wide) <= 0.3 && Math.Abs(p.X - 60) < 1.5, "contract battle-first-battle 10: a " + kind + " with ground of " + N(wide) + " m: one place, with that as its Width (" + Say(p) + (fault == null ? "" : "; fault: " + fault) + ")");
                if (p == null) continue;
                string wrong = Wrong(p);
                Check(wrong == null, "battle-siege." + (gate ? "gate-least" : "breach-least") + ": a " + kind + " with ground of " + N(wide) + " m is told as wide as men get through, " + N(Least(kind)) + " m at least, and with how much of it is ground where that is less (" + (wrong == null ? "" : wrong + ": ") + Say(p) + ")");
                Check(p.Ends != null && p.Ends.Length == 4 && Math.Abs(Math.Sqrt(Math.Pow(p.Ends[0] - p.Ends[2], 2) + Math.Pow(p.Ends[1] - p.Ends[3], 2)) - p.Width) <= 0.3, "contract battle-first-battle 10: the line's two ends lie as far apart as its ground is wide, not as its opening, " + kind + " of " + N(wide) + " m (" + (p.Ends == null ? "none" : string.Join(" ", p.Ends.Select(N))) + ")");
            }
            if (gate) return;
            // two breaches and a gate in one castle, each by its own measure
            string three = Castle(new Gap { At = 25, Wide = 1.5, Side = "left" }, new Gap { At = 60, Wide = 1.5, Gate = true, Side = "middle" }, new Gap { At = 95, Wide = 5, Side = "right" });
            List<CastlePlace> found = Find(three, out _, 251, 252);
            string Of(double at) { CastlePlace p = found.FirstOrDefault(q => (q.Kind == "gate" || q.Kind == "breach") && Math.Abs(q.X - at) < 3); return p == null ? "none" : p.Kind + " " + N(Math.Round(p.Opening, 1)); }
            Check(Of(25) == "breach 3" && Of(60) == "gate 2.2" && Math.Abs((found.FirstOrDefault(q => q.Kind == "breach" && Math.Abs(q.X - 95) < 3)?.Opening ?? 0) - 5) <= 0.3 && found.All(p => Wrong(p) == null), "battle-siege.opening-width: a narrow breach, a narrow gate and a wide breach in one castle, each by its own measure (" + Of(25) + ", " + Of(60) + ", " + Of(95) + ")");
            // the right wall still stands
            found = Find(three, out _, 251);
            Check(found.Count(p => p.Kind == "breach") == 1 && Of(25) == "breach 3", "contract battle-first-battle 10: a wall that stands makes no breach (" + string.Join("; ", found.Select(Say)) + ")");
        }

        private static void WithoutGround()
        {
            string folder = Castle(new Gap { At = 60, Wide = 0, Side = "left" });
            List<CastlePlace> all = Find(folder, out string fault, 251);
            Check(all.All(p => p.Kind != "breach") && (fault ?? "").Contains("the breach on the left has no ground in the file"), "contract battle-first-battle 10: a breach without ground makes no place, not one 3 m wide, and that is said (" + string.Join("; ", all.Select(Say)) + "; fault: " + (fault ?? "none") + ")");
            folder = Castle(new Gap { At = 60, Wide = 0, Gate = true, Side = "middle" });
            all = Find(folder, out fault);
            Check(all.All(p => p.Kind != "gate"), "contract battle-first-battle 10: nor does a gate without ground (" + string.Join("; ", all.Select(Say)) + ")");
            string threw = null;
            try { all = Find(Path.Combine(_root, "nowhere"), out fault, 251); } catch (Exception e) { threw = e.GetType().Name; }
            Check(threw == null && all.Count == 0, "contract battle-first-battle 10: a folder that isn't there: nothing found, and nothing is thrown (" + (threw ?? fault ?? "no fault") + ")");
        }

        // ---------------------------------------------------------------- the game's own

        private static string Modules()
        {
            string game = Environment.GetEnvironmentVariable("BANNERLORD_DIR");
            for (DirectoryInfo d = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory); d != null; d = d.Parent)
            {
                string props = Path.Combine(d.FullName, "GamePath.props");
                if (!File.Exists(props)) continue;
                game = System.Xml.Linq.XDocument.Load(props).Descendants("BannerlordDir").Select(x => x.Value).FirstOrDefault() ?? game;
                break;
            }
            return Path.Combine(string.IsNullOrWhiteSpace(game) ? @"C:\Program Files (x86)\Steam\steamapps\common\Mount & Blade II Bannerlord" : game, "Modules");
        }

        /// <summary>Every sixth of the game's castles and towns with all its walls breached: whatever is found there keeps the rule, and the other kinds have no opening.</summary>
        private static void OnRealMaps()
        {
            string modules = Modules();
            if (!Directory.Exists(modules)) { Console.WriteLine("  passed over: the game isn't installed here (" + modules + ")"); return; }
            string[] folders = Directory.GetDirectories(modules).Select(m => Path.Combine(m, "SceneObj")).Where(Directory.Exists).SelectMany(Directory.GetDirectories).Where(f => File.Exists(Path.Combine(f, "navmesh.bin")) && File.Exists(Path.Combine(f, "scene.xscene")) && Regex.IsMatch(Path.GetFileName(f), "castle|town") && !Regex.IsMatch(Path.GetFileName(f), "interior|keep|house|meeting|wip_"))
                .OrderBy(f => Path.GetFileName(f), StringComparer.Ordinal).ToArray();
            int maps = 0, gates = 0, breaches = 0, others = 0, narrow = 0;
            var wrong = new List<string>();
            for (int i = 0; i < folders.Length; i += 6)
            {
                string scene = File.ReadAllText(Path.Combine(folders[i], "scene.xscene"));
                if (!scene.Contains("name=\"WallSegment\"")) continue;
                int[] closed = Regex.Matches(scene, "name=\"_onSolidWallGenericNavmeshID\" value=\"(\\d+)\"").Select(m => int.Parse(m.Groups[1].Value)).Where(n => n > 0).Distinct().ToArray();
                maps++;
                foreach (CastlePlace p in Find(folders[i], out _, closed))
                {
                    if (p.Kind == "gate") gates++; else if (p.Kind == "breach") breaches++; else others++;
                    if (Press.IsMatch(p.Says ?? "")) narrow++;
                    if (Wrong(p) is string s) wrong.Add(Path.GetFileName(folders[i]) + ": " + s + ": " + Say(p));
                }
            }
            Check(maps >= 5 && gates > 0 && breaches > 0 && others > 0 && narrow > 0, "this check's own choice: castles of the game with gates, breaches and other narrow places, some with less ground than men need (" + maps + " maps: " + gates + " gates, " + breaches + " breaches, " + others + " others; " + narrow + " with less ground)");
            Check(wrong.Count == 0, "battle-siege.opening-width: on the game's own castles each gate and breach is told as wide as men get through, and no other place has an opening (" + (wrong.Count == 0 ? "none wrong" : wrong.Count + " wrong, first: " + wrong[0]) + ")");
        }
    }
}
