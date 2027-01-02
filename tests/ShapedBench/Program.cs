using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace ShapedBench
{
    /// <summary>Finds the game's files in the install, then runs the checks; nothing of the game itself is started.</summary>
    internal static class Program
    {
        /// <summary>Words of the groups to run, such as "findings"; none: all of them.</summary>
        private static string[] _only;

        private static int Main(string[] args)
        {
            _only = args;
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("BANNERLORD_AGENTS_ROOT"))) { Console.WriteLine("BANNERLORD_AGENTS_ROOT isn't set: nothing is run, so that no running game's folder is touched"); return 9; }
            string game = Environment.GetEnvironmentVariable("BANNERLORD_DIR");
            for (var d = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory); d != null; d = d.Parent)
            {
                string props = Path.Combine(d.FullName, "GamePath.props");
                if (!File.Exists(props)) continue;
                game = System.Xml.Linq.XDocument.Load(props).Descendants("BannerlordDir").Select(x => x.Value).FirstOrDefault() ?? game;
                break;
            }
            if (string.IsNullOrWhiteSpace(game)) game = @"C:\Program Files (x86)\Steam\steamapps\common\Mount & Blade II Bannerlord";
            string[] folders = new[] { "" }.Concat(new[] { "Native", "SandBoxCore", "SandBox", "TAOM.Dependencies" }.Select(m => Path.Combine("Modules", m))).Select(f => Path.Combine(game, f, "bin", "Win64_Shipping_Client")).ToArray();
            AppDomain.CurrentDomain.AssemblyResolve += (o, e) =>
            {
                string file = folders.Select(f => Path.Combine(f, new AssemblyName(e.Name).Name + ".dll")).FirstOrDefault(File.Exists);
                return file != null ? Assembly.LoadFrom(file) : null;
            };
            return Run();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int Run()
        {
            // the made-up battle first: the game's classes mustn't be touched before its engine is in place
            Group("the order for a line", OrderChecks.All);
            Group("the words of an order for a line", OrderWordsChecks.All);
            Group("an error of ours", OneOrderChecks.All);
            Group("a retreat of the whole army", RetreatChecks.All);
            Group("an attacker attacks or retreats", AttackChecks.All);
            Group("places an answer names", PlaceChecks.All);
            Group("a word of its realm's agent", WordChecks.All);
            Group("an army that retreated in the open, on the map", SavedChecks.All);
            Group("a storm is given up by nobody", StormPlanChecks.All);
            Group("nobody leads its army off in the open", StormPlanChecks.InTheOpen);
            Group("a battle waits for its next men", StormPlanChecks.TheEnd);
            Group("a battle's report to the realm's agent", ReportChecks.All);
            Group("a battle's report as I leave the field", ReportFieldChecks.All);
            Group("a battle's report made on the map", ReportMapChecks.All);
            Group("which way they look", LookChecks.All);
            Group("which floor and which edge of a wall", WallEdgeChecks.All);
            Group("one edge for the archers", OneEdgeChecks.All);
            Group("no places round an opening for a stair", HoleChecks.All);
            Group("an order that follows, in steps", StepsChecks.All);
            Group("the readers' findings", MendChecks.All);
            Group("held lines", HeldChecks.All);
            Group("a line others stand on", TakenChecks.All);
            Group("who sees the enemy", SeenChecks.All);
            Group("drawing a line", DrawChecks.All);
            Group("lines and places", LineChecks.All);
            Group("the edge over the yard", InnerEdgeChecks.All);
            Group("stones and barrels", SupplyChecks.All);
            Group("marching past a pile, and late in a frame", PassingChecks.All);
            Group("the walk stays free", WalkFreeChecks.All);
            Group("few archers on a wall, and stairs", StairChecks.All);
            Group("walls far from the gate", FarWallChecks.All);
            Group("the way down from a wall", WayDownChecks.All);
            Group("lines over a stair, by corners and by chance", CornerChecks.All);
            Console.WriteLine(Check.Passed + " passed, " + Check.Failed + " failed");
            Console.Out.Flush();
            // some of the game's objects made here have nothing behind them: their clean-up at the end must not run
            Process.GetCurrentProcess().Kill();
            return Check.Failed;
        }

        /// <summary>One that stops half way doesn't keep the others from being run.</summary>
        private static void Group(string what, Action all)
        {
            if (_only.Length > 0 && !_only.Any(what.Contains)) return;
            var t = Stopwatch.StartNew();
            try { all(); }
            catch (Exception e) { Console.WriteLine("  FAIL  " + what + ", stopped: " + e); Check.Failed++; }
            Console.WriteLine("        " + what + ": " + t.Elapsed.TotalSeconds.ToString("0.0") + " s");
        }
    }

    internal static class Check
    {
        internal static int Passed, Failed;
        internal static void That(string what, bool good, object told = null)
        {
            if (good) Passed++; else Failed++;
            Console.WriteLine((good ? "  pass  " : "  FAIL  ") + what + (told == null ? "" : ": " + told));
        }
    }
}
