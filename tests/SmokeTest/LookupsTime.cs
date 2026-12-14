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
        /// Dec 14 (module 0.30.0): --placement bg|urgent|any and --warm (the ways kept between hours, as in the game); --compare [threads] builds the pages one way at a time and
        /// with the way threads, every enemy on the map remembered, and checks every page is the same (exit 2 if not); --ways-check works out 4,000 ways one by one, side by
        /// side and in reverse order and checks they are the same.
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
            // module 0.30.0: --compare [threads] builds the pages one way at a time and then with the way threads, on the efficiency cores at the helper's placement, and
            // checks every page is the same; with every enemy on the map remembered (as a realm does days into a war); then the pages made on asking
            if (args.Contains("--ways-check"))
            {
                int wc = 0;
                var wt = new System.Threading.Thread(() => { wc = WaysCheck(folder, waysDir, realm); }, 64 * 1024 * 1024);
                wt.Start(); wt.Join();
                return wc;
            }
            int ci = Array.IndexOf(args, "--compare");
            if (ci > 0)
            {
                int threads = ci + 1 < args.Length && int.TryParse(args[ci + 1], out int tn) ? tn : 6;
                if (int.TryParse(Environment.GetEnvironmentVariable("WARM_PER_THREAD"), out int wpt)) Facts.WarmPerThread = wpt;
                int code = 0;
                var th = new System.Threading.Thread(() =>
                {
                    Cpu.Detect();
                    Console.WriteLine("placement: " + Cpu.Description + "; " + Cpu.MakeCurrentThreadBackground());
                    code = LookupsCompare(folder, waysDir, realm, n, threads);
                }, 64 * 1024 * 1024);
                th.Start();
                th.Join();
                return code;
            }
            return LookupsTimeMain(folder, waysDir, realm, n);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int WaysCheck(string folder, string waysDir, string realm)
        {
            Ways.Load(waysDir);
            Snapshot v = PerfRecord.Load(folder).First().SeatViews().First(x => x.Watched == realm);
            var ends = new List<float[]>();
            foreach (PartyRow r in v.Parties.Where(p => p.Kind == "lord" && !p.Attached))
                foreach (SettlementRow h in v.Settlements.Where(x => x.Faction == realm && (x.Kind == "castle" || x.Kind == "town")))
                    ends.Add(new[] { r.X, r.Y, h.Gx != 0 ? h.Gx : h.X, h.Gy != 0 ? h.Gy : h.Y });
            ends = ends.Take(4000).ToList();
            string Key(List<float[]> p) => p == null ? "none" : string.Join(";", p.Select(q => q[0].ToString("R") + "," + q[1].ToString("R")));
            var a = ends.Select(e => Key(BannerlordAgents.Common.NavCopy.Path(Ways.Mesh, e[0], e[1], e[2], e[3], Ways.PartyQuery))).ToArray();
            var a2 = ends.Select(e => Key(BannerlordAgents.Common.NavCopy.Path(Ways.Mesh, e[0], e[1], e[2], e[3], Ways.PartyQuery))).ToArray();
            WayPool.Ensure(6);
            var b = new string[ends.Count];
            WayPool.Run(ends.Count, i => b[i] = Key(BannerlordAgents.Common.NavCopy.Path(Ways.Mesh, ends[i][0], ends[i][1], ends[i][2], ends[i][3], Ways.PartyQuery)));
            var rev = ends.AsEnumerable().Reverse().Select(e => Key(BannerlordAgents.Common.NavCopy.Path(Ways.Mesh, e[0], e[1], e[2], e[3], Ways.PartyQuery))).Reverse().ToArray();
            int seqDiff = a.Where((x, i) => x != a2[i]).Count(), parDiff = a.Where((x, i) => x != b[i]).Count(), revDiff = a.Where((x, i) => x != rev[i]).Count();
            Console.WriteLine(ends.Count + " ways: again one by one differ " + seqDiff + "; side by side differ " + parDiff + "; one by one in reverse order differ " + revDiff);
            return 0;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int LookupsCompare(string folder, string waysDir, string realm, int n, int threads)
        {
            Diag.StartLaunch();
            if (waysDir != null) { Ways.Load(waysDir); Console.WriteLine("ways: " + Ways.Status); }
            List<KeyValuePair<Snapshot, Dictionary<string, ViewParty>>> Cases()
            {
            var cases = new List<KeyValuePair<Snapshot, Dictionary<string, ViewParty>>>();
            foreach (Snapshot s in PerfRecord.Load(folder).Take(n))
            {
                Snapshot v = s.SeatViews().FirstOrDefault(x => x.Watched == realm);
                if (v == null) continue;
                var w0 = Runner.WorldFor(v);
                List<SettlementRow> own = v.Settlements.Where(x => x.Faction == realm).ToList();
                var seen = new Dictionary<string, ViewParty>();
                foreach (PartyRow p in v.Parties.Where(p => p.Kind == "lord" && !p.Attached && w0.HostileFaction(p.Faction) && !w0.InView(p.Id)))
                {
                    ViewParty vp = Views.Party(v, p, null, "enemy", own, realm);
                    vp.SeenHours = v.Hours - 10;
                    seen[p.Id] = vp;
                }
                cases.Add(new KeyValuePair<Snapshot, Dictionary<string, ViewParty>>(v, seen));
            }
            return cases;
            }
            // each pass on its own fresh copies of the saved hours (Dec 14: a second build on the same copy differs a little, threads or not)
            bool fresh = Environment.GetEnvironmentVariable("LOOKUPS_SAME_COPY") != "1";
            var first = Cases();
            var cases = first;
            BannerlordAgents.Tools.World W(KeyValuePair<Snapshot, Dictionary<string, ViewParty>> c) => new BannerlordAgents.Tools.World(c.Key, c.Key.Watched, c.Key.WatchedSees, c.Value);
            var full = new List<Dictionary<string, string>>[2];
            var heads = new List<Dictionary<string, string>>[2];
            var asked = new List<string>[2];
            // both passes from the same state: whatever the builds carry over from hour to hour, the first pass begins after a build of the last hour too, as the second does
            Facts.Lookups(W(cases[cases.Count - 1]), cases[cases.Count - 1].Value, null);
            for (int pass = 0; pass < 2; pass++)
            {
                if (pass == 1) { WayPool.Ensure(threads); if (fresh) cases = Cases(); }
                full[pass] = new List<Dictionary<string, string>>(); heads[pass] = new List<Dictionary<string, string>>(); asked[pass] = new List<string>();
                double fullMs = 0, headMs = 0, pageMs = 0;
                int pages = 0;
                foreach (KeyValuePair<Snapshot, Dictionary<string, ViewParty>> c in cases)
                {
                    Ways.ForgetWays();
                    var sw = Stopwatch.StartNew();
                    full[pass].Add(Facts.Lookups(W(c), c.Value, null));
                    fullMs += sw.Elapsed.TotalMilliseconds;
                    Ways.ForgetWays();
                    var onRequest = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    sw.Restart();
                    heads[pass].Add(Facts.Lookups(W(c), c.Value, null, onRequest));
                    headMs += sw.Elapsed.TotalMilliseconds;
                    // ten enemies' pages asked for, each on its own World as the game makes them
                    Ways.ForgetWays();
                    foreach (string k in onRequest.OrderBy(k => k).Take(10))
                    {
                        sw.Restart();
                        asked[pass].Add(Facts.EnemyPageFor(W(c), k, c.Value, null));
                        pageMs += sw.Elapsed.TotalMilliseconds;
                        pages++;
                    }
                }
                Console.WriteLine((pass == 0 ? "one way at a time" : threads + " way threads") + ": " + cases.Count + " hours; every page " + (fullMs / cases.Count).ToString("0") + " ms an hour ("
                                  + full[pass].Average(d => d.Count).ToString("0") + " pages, " + (cases.Average(c => c.Value.Count)).ToString("0") + " enemies remembered); the own pages and the enemies' first lines "
                                  + (headMs / cases.Count).ToString("0") + " ms an hour; a page made on asking " + (pageMs / Math.Max(1, pages)).ToString("0.0") + " ms (" + pages + " made)");
            }
            int differ = 0, total = 0;
            string diffFile = Path.Combine(Path.GetTempPath(), "BannerlordAgents-lookups-diff.txt");
            var diffs = new System.Text.StringBuilder();
            for (int i = 0; i < cases.Count; i++)
                foreach (KeyValuePair<string, string> kv in full[0][i]) { total++; if (!full[1][i].TryGetValue(kv.Key, out string other) || other != kv.Value) { differ++; if (diffs.Length < 20000) diffs.AppendLine("=== h" + i + " " + kv.Key + "\n--- one at a time\n" + kv.Value + "--- threads\n" + other); } }
            for (int i = 0; i < cases.Count; i++)
                foreach (KeyValuePair<string, string> kv in heads[0][i]) { total++; if (!heads[1][i].TryGetValue(kv.Key, out string other) || other != kv.Value) differ++; }
            for (int i = 0; i < asked[0].Count; i++) { total++; if (asked[0][i] != asked[1][i]) differ++; }
            File.WriteAllText(diffFile, diffs.ToString());
            Console.WriteLine("pages compared " + total + ", differing " + differ + "; ways worked out ahead on the pool " + Ways.Prefetched + " in " + Ways.PrefetchBatches + " batches");
            Diag.EndLaunch("the look-ups comparison ended");
            return differ == 0 ? 0 : 2;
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
