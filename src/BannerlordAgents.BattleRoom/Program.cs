using System.Globalization;
using System.Reflection;
using System.Text;
using BannerlordAgents.Common;
using BannerlordAgents.WarRoom;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace BannerlordAgents.BattleRoom
{
    internal static class Program
    {
        internal static string Version => Assembly.GetExecutingAssembly().GetName().Version.ToString(3);

        private static int Main(string[] args)
        {
            Console.OutputEncoding = new UTF8Encoding(false);
            try
            {
                switch (args.FirstOrDefault())
                {
                    case null: case "run": return Run(args.Contains("--for") ? Arg(args, "--for") ?? "?" : null);
                    case "page": return Moment(args, false);
                    case "ask": return Moment(args, true);
                    case "once": return Once(args);
                    case "rehearse":
                        if (Arg(args, "--recording") == null || Arg(args, "--out") == null) { Console.Error.WriteLine("usage: BattleRoom rehearse --recording <file> --out <folder> [--from <s>] [--every <s>] [--wakes <most>] [--map <scene folder> [--levels <\"level_1 siege\">]] [--real]"); return 2; }
                        return Rehearsal.Run(Arg(args, "--recording"), Arg(args, "--out"), double.TryParse(Arg(args, "--every"), NumberStyles.Float, CultureInfo.InvariantCulture, out double every) ? Math.Max(5, every) : 60,
                            double.TryParse(Arg(args, "--from"), NumberStyles.Float, CultureInfo.InvariantCulture, out double from) ? from : 0, int.TryParse(Arg(args, "--wakes"), out int most) ? most : 6, Arg(args, "--map"), Arg(args, "--levels"), args.Contains("--real"));
                    case "review": return Reviewed(args);
                    case "selftest": return SelfTest.Run();
                    default:
                        Console.WriteLine("BattleRoom " + Version + ": the program beside the game that speaks with the enemy's battle commander, or with my lieutenant in a battle (docs/BATTLE-AGENT.md)");
                        Console.WriteLine("  run                                             wait for battles (also without a verb); --for lieutenant: my own lieutenant's battles");
                        Console.WriteLine("  page --recording <file> --t <s> --out <folder>  a moment of a recorded battle as the agent would get it, in words and as a picture");
                        Console.WriteLine("  ask --recording <file> --t <s> --out <folder>   the same, and one real call for it");
                        Console.WriteLine("  once --wake <file>                              answers one wake file with a real call");
                        Console.WriteLine("  rehearse --recording <file> --out <folder>      a whole recorded battle through the room, with made-up answers; --real asks the model");
                        Console.WriteLine("  review [--battle <folder>] [--for lieutenant] [--all]   a battle that is over, to be read message by message: review.html in its folder; without a folder the last one");
                        Console.WriteLine("  selftest                                        its own checks, without a real call");
                        return args.FirstOrDefault() is "help" or "--help" or "-h" ? 0 : 2;
                }
            }
            catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        }

        /// <summary>Only one battle room runs: the lock file is held open for as long as it does, and Windows lets it go when the program ends, however it ends.</summary>
        internal static FileStream Hold(string root)
        {
            try
            {
                Directory.CreateDirectory(root);
                return new FileStream(Path.Combine(root, "room.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
            }
            catch (Exception e) when (Disk.Refused(e)) { return null; }
        }

        private static int Run(string whom)
        {
            Role role = Role.For(whom);
            if (role == null) { Console.Error.WriteLine("usage: BattleRoom run [--for lieutenant]"); return 2; }
            string root = role.Root();
            using FileStream held = Hold(root);
            if (held == null) { Console.WriteLine("A battle room runs already."); return 0; }
            Native.Self();   // below normal priority and in efficiency mode: the game comes first
            var waiting = new List<string>();
            Settings c = Settings.Load(root, waiting.Add, role.Fresh());
            var room = new Room(root, c, null, Console.WriteLine, role);
            Disk.Say = room.Say;
            foreach (string w in waiting) room.Say(w);
            AppDomain.CurrentDomain.UnhandledException += (s, e) => room.Say("the battle room breaks down: " + e.ExceptionObject);
            using var stop = new CancellationTokenSource();
            Console.CancelKeyPress += (s, e) => { e.Cancel = true; stop.Cancel(); };
            room.Run(stop.Token);
            stop.Cancel();
            return 0;
        }

        private static int Reviewed(string[] args)
        {
            string folder = Arg(args, "--battle");
            Role role = Role.For(args.Contains("--for") ? Arg(args, "--for") ?? "?" : null);
            if (folder == null && role != null && Directory.Exists(role.Root()))
                folder = Directory.EnumerateDirectories(role.Root()).Where(d => System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(d), @"^\d{8}-\d{6}")).OrderByDescending(d => d, StringComparer.Ordinal).FirstOrDefault();
            if (folder == null || !Directory.Exists(folder)) { Console.Error.WriteLine("There is no battle to read yet."); return 2; }
            string path = Review.Write(Path.GetFullPath(folder), out string fault, args.Contains("--all"));
            Console.WriteLine(path ?? fault);
            return path == null ? 1 : 0;
        }

        private static int Once(string[] args)
        {
            string wake = Arg(args, "--wake");
            if (wake == null || !File.Exists(wake)) { Console.Error.WriteLine("usage: BattleRoom once --wake <file>"); return 2; }
            string root = Path.GetDirectoryName(Path.GetDirectoryName(Path.GetFullPath(wake)));
            Role role = Role.Of(root);
            var room = new Room(root, Settings.Load(root, Console.WriteLine, role.Fresh()), null, Console.WriteLine, role);
            Disk.Say = room.Say;
            JObject answer = room.Once(wake);
            Console.WriteLine(answer?.ToString(Formatting.Indented) ?? "no answer was written");
            return answer != null && Js.Yes(answer["ok"]) ? 0 : 1;
        }

        private static string Arg(string[] a, string name) { int i = Array.IndexOf(a, name); return i >= 0 && i + 1 < a.Length ? a[i + 1] : null; }

        /// <summary>A moment of a recorded battle as the agent would get it: wake.json, page.txt and field.png in the folder.</summary>
        private static int Moment(string[] args, bool ask)
        {
            string file = Arg(args, "--recording"), outDir = Arg(args, "--out");
            if (file == null || outDir == null || !double.TryParse(Arg(args, "--t") ?? "0", NumberStyles.Float, CultureInfo.InvariantCulture, out double t))
            {
                Console.Error.WriteLine("usage: BattleRoom page --recording <file> --t <seconds> --out <folder> [--kind field|fight|event] [--map <scene folder> [--levels <\"level_2 siege\">]] [--side <points>] [--formation <name>] [--no-survey]");
                return 2;
            }
            outDir = Path.GetFullPath(outDir);
            Directory.CreateDirectory(outDir);
            Recording r = Recording.Read(file, t);
            if (r.Fault != null) { Console.Error.WriteLine(r.Fault); return 1; }
            string kind = Arg(args, "--kind") ?? (t <= 1 ? "field" : "event");
            JObject wake = r.Wake(kind, Arg(args, "--map"), !args.Contains("--no-survey"));
            if (Arg(args, "--levels") is string levels) wake["ground"]["levels"] = levels;
            File.WriteAllText(Path.Combine(outDir, "wake.json"), wake.ToString(Formatting.None), new UTF8Encoding(false));
            var b = new Battle(outDir);
            b.Take((int)wake["n"], wake);
            FieldMap map = b.Map() ?? r.Map();
            if (!string.IsNullOrEmpty(b.MapWhy)) Console.WriteLine("map: " + b.MapWhy);
            int side = int.TryParse(Arg(args, "--side"), out int s) ? s : kind == "field" ? 1008 : 672;
            string text = Page.Compose(b, (int)wake["n"], wake, new Page.Extra { First = true, Map = map, Picture = true });
            File.WriteAllText(Path.Combine(outDir, "page.txt"), text, new UTF8Encoding(false));
            var sw = System.Diagnostics.Stopwatch.StartNew();
            Picture p = BattlePictures.Field(b.Whole(wake), (JObject)wake["moment"], map, side);
            File.WriteAllBytes(Path.Combine(outDir, "field.png"), p.Png);
            Console.WriteLine("page.txt " + text.Length + " characters; field.png " + p.Side + " by " + p.Side + ", " + p.Png.Length / 1024 + " KB, drawn in " + sw.ElapsedMilliseconds + " ms, " + p.Marks.Count + " marks" + (p.NotKnown.Count > 0 ? "; not known: " + string.Join(", ", p.NotKnown) : ""));
            if (b.Siege && BattlePictures.Near(b.Whole(wake), (JObject)wake["moment"], map, side) is Picture near) File.WriteAllBytes(Path.Combine(outDir, "near.png"), near.Png);
            if (Arg(args, "--formation") is string one)
            {
                Picture c = BattlePictures.Formation(b.Whole(wake), (JObject)wake["moment"], one, null, map, side);
                if (c == null) Console.WriteLine("no formation \"" + one + "\"");
                else File.WriteAllBytes(Path.Combine(outDir, "formation.png"), c.Png);
            }
            if (!ask) return 0;
            // the same moment laid down as the module would, in a battle's folder of its own, and answered as in a real battle
            string folder = Path.Combine(outDir, "battle", DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)), file2 = Path.Combine(folder, "wake-" + ((int)wake["n"]).ToString("000") + ".json");
            Directory.CreateDirectory(folder);
            File.WriteAllText(file2, wake.ToString(Formatting.None), new UTF8Encoding(false));
            return Once(new[] { "once", "--wake", file2 });
        }
    }
}
