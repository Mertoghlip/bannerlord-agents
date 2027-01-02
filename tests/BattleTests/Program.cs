using System;
using System.IO;
using System.Linq;
using System.Text;

namespace BattleTests
{
    /// <summary>Runs the battle room's checks: all of them, or the parts named ("after", "picture"). Each part works in a temporary folder of its own, never in the real one.</summary>
    internal static class Program
    {
        private static int _passed, _failures;

        private static int Main(string[] args)
        {
            if (FirstBattleChecks.StandsIn(args)) return 0;   // started by the battle room under test, in the place of Claude Code
            Console.OutputEncoding = Encoding.UTF8;
            var parts = new (string Name, Action<string> Run)[] { ("after", AfterChecks.Run), ("picture", PictureChecks.Run), ("spots", SpotChecks.Run), ("lieutenant", LieutenantChecks.Run), ("first", FirstBattleChecks.Run), ("stops", StopChecks.Run), ("dale", DaleChecks.Run), ("line", LineChecks.Run), ("retreat", RetreatChecks.Run), ("attack", AttackChecks.Run), ("word", WordChecks.Run), ("newmen", NewMenChecks.Run), ("crossings", CrossingChecks.Run), ("placing", PlacingChecks.Run), ("openings", OpeningChecks.Run) };
            string unknown = args.FirstOrDefault(a => parts.All(p => p.Name != a));
            if (unknown != null)
            {
                Console.WriteLine("no such part: " + unknown + " (there are: " + string.Join(", ", parts.Select(p => p.Name)) + ")");
                return 1;
            }
            foreach (var part in parts.Where(p => args.Length == 0 || args.Contains(p.Name)))
            {
                Console.WriteLine(part.Name);
                string root = Path.Combine(Path.GetTempPath(), "BattleTests-" + part.Name + "-" + Guid.NewGuid().ToString("N").Substring(0, 8));
                Directory.CreateDirectory(root);
                try { Part("contract: the part '" + part.Name + "' runs to its end", () => part.Run(root)); }
                finally { try { Directory.Delete(root, true); } catch (Exception e) { Console.WriteLine("  left behind: " + root + " (" + e.Message + ")"); } }
            }
            Console.WriteLine(_passed + " passed, " + _failures + " failed");
            return _failures;
        }

        internal static void Check(bool ok, string what)
        {
            Console.WriteLine((ok ? "  pass: " : "  FAIL: ") + what.Replace("\r", " ").Replace("\n", " "));
            if (ok) _passed++; else _failures++;
        }

        /// <summary>A group of checks. An error in it is one failure and doesn't stop the other groups.</summary>
        internal static void Part(string what, Action checks)
        {
            try { checks(); }
            catch (Exception e) { Check(false, what + " (it threw " + e.GetType().Name + ": " + e.Message + " " + (e.StackTrace ?? "").Split('\n')[0].Trim() + ")"); }
        }
    }
}
