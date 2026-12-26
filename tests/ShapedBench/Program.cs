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
        private static int Main()
        {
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
            try { OrderChecks.All(); OneOrderChecks.All(); LineChecks.All(); }
            catch (Exception e) { Console.WriteLine("  FAIL  stopped: " + e); Check.Failed++; }
            Console.WriteLine(Check.Passed + " passed, " + Check.Failed + " failed" + (Check.Open > 0 ? ", " + Check.Open + " open" : ""));
            Console.Out.Flush();
            // some of the game's objects made here have nothing behind them: their clean-up at the end must not run
            Process.GetCurrentProcess().Kill();
            return Check.Failed;
        }
    }

    internal static class Check
    {
        /// <summary>Open: known not to be so yet, told each time and not counted as failed.</summary>
        internal static int Passed, Failed, Open;
        internal static void That(string what, bool good, object told = null)
        {
            if (good) Passed++; else Failed++;
            Console.WriteLine((good ? "  pass  " : "  FAIL  ") + what + (told == null ? "" : ": " + told));
        }
    }
}
