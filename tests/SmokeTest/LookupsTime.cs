using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using BannerlordAgents;
using BannerlordAgents.Tools;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// "SmokeTest --lookups &lt;saved hours folder&gt; [--ways &lt;map crc&gt;] [--realm &lt;id&gt;] [--hours n]" (Nov 30, run 20261130-0840-C2's late reports): where the
        /// look-ups' time goes on hours the game saved, with the game's own ways as in a game. Each hour starts with no ways kept (Ways.ForgetWays), then times the
        /// muster of every fort of the realm alone, forgets the ways again and times the whole look-ups, and says how many ways each asked for and worked out.
        /// Reads the saved hours only; writes nothing but the speed test's own scratch folder.
        /// </summary>
        private static int LookupsTime(string[] args)
        {
            string folder = args[1];
            int wi = Array.IndexOf(args, "--ways");
            string waysCrc = wi > 0 && wi + 1 < args.Length ? args[wi + 1] : null;
            int ri = Array.IndexOf(args, "--realm");
            string realm = ri > 0 && ri + 1 < args.Length ? args[ri + 1] : "new_kingdom";
            int hi = Array.IndexOf(args, "--hours");
            int n = hi > 0 && hi + 1 < args.Length ? int.Parse(args[hi + 1]) : 4;
            string root = Path.Combine(Path.GetTempPath(), "BannerlordAgents-lookups");
            try { Directory.Delete(root, true); } catch { /* first run */ }
            string waysDir = null;
            if (waysCrc != null)
            {
                string src = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BannerlordAgents", "map", waysCrc);
                waysDir = Path.Combine(root, "map", waysCrc);
                Directory.CreateDirectory(waysDir);
                foreach (string f in new[] { "meta.json", "ground.bin", "navmesh.bin", "navcopy-proof.json" })
                    if (File.Exists(Path.Combine(src, f))) File.Copy(Path.Combine(src, f), Path.Combine(waysDir, f), true);
            }
            Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", root);
            return LookupsTimeMain(folder, waysDir, realm, n);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int LookupsTimeMain(string folder, string waysDir, string realm, int n)
        {
            Diag.StartLaunch();
            if (waysDir != null) { Ways.Load(waysDir); Console.WriteLine("ways: " + Ways.Status); }
            List<Snapshot> hours = PerfRecord.Load(folder);
            if (hours.Count == 0) { Console.WriteLine("No saved hours in " + folder); return 1; }
            foreach (Snapshot s in hours.Take(n))
            {
                Snapshot v = s.SeatViews().FirstOrDefault(x => x.Watched == realm);
                if (v == null) { Console.WriteLine("hour " + s.Hours + ": no view for " + realm); continue; }
                BannerlordAgents.Tools.World w = Runner.WorldFor(v);
                List<SettlementRow> forts = v.Settlements.Where(x => x.Faction == realm && BannerlordAgents.Tools.World.IsFort(x)).ToList();
                int lords = v.Parties.Count(p => p.Kind == "lord" && p.Faction == realm);
                int enemies = v.Parties.Count(p => p.Kind == "lord" && !p.Attached && w.HostileFaction(p.Faction) && w.InView(p.Id));

                Ways.ForgetWays();
                long a0 = Ways.Asked, k0 = Ways.Worked; double m0 = Ways.WorkedMs;
                var sw = Stopwatch.StartNew();
                foreach (SettlementRow h in forts) Facts.Muster(w, h.Id);
                double muster = sw.Elapsed.TotalMilliseconds;
                long ma = Ways.Asked - a0, mk = Ways.Worked - k0; double mm = Ways.WorkedMs - m0;

                Ways.ForgetWays();
                a0 = Ways.Asked; k0 = Ways.Worked; m0 = Ways.WorkedMs;
                sw.Restart();
                Dictionary<string, string> pages = Facts.Lookups(w, Brain.Get(realm).LastSeen, null);
                double all = sw.Elapsed.TotalMilliseconds;
                long la = Ways.Asked - a0, lk = Ways.Worked - k0; double lm = Ways.WorkedMs - m0;

                Console.WriteLine("hour " + s.Hours.ToString("0") + ": " + lords + " lords, " + forts.Count + " forts, " + enemies + " enemy lords in view; look-ups " + pages.Count + " pages in "
                                  + all.ToString("0") + " ms (ways asked " + la + ", worked out " + lk + " in " + lm.ToString("0") + " ms); the forts' musters alone " + muster.ToString("0")
                                  + " ms (ways asked " + ma + ", worked out " + mk + " in " + mm.ToString("0") + " ms)");
            }
            Diag.EndLaunch("the look-ups timing ended");
            return 0;
        }
    }
}
