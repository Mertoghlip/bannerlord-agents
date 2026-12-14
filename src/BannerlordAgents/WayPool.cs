using System;
using System.Collections.Generic;
using System.Threading;

namespace BannerlordAgents
{
    /// <summary>
    /// Module 0.30.0 (Dec 14): a few threads of the helper's own on the efficiency cores, for the ways a page or a muster needs. In my A game a realm's look-up pages
    /// asked for thousands of ways an hour, each worked out one after another on the helper's one thread, while 15 of the laptop's 16 efficiency cores stood idle.
    /// A way depends only on its two ends and the walking mesh (Ways), and the copy of the game's way-finder keeps its working space per thread (NavCopy), so ways
    /// worked out side by side are the very ways worked out one by one. Each thread is placed as the helper is (Cpu.MakeCurrentThreadBackground: low priority,
    /// Windows' efficiency mode, the efficiency cores only), so the game's own thread never shares a core with them. settings.txt route_threads (0: off, all ways on
    /// the helper's thread as before).
    /// </summary>
    internal static class WayPool
    {
        private sealed class Job
        {
            public int N, Next = -1, Done;
            public Action<int> Body;
            public readonly ManualResetEventSlim Finished = new ManualResetEventSlim(false);
            public Exception Failed;
        }

        private static readonly object Gate = new object();
        private static Thread[] _threads = new Thread[0];
        private static readonly Queue<Job> Waiting = new Queue<Job>();
        private static readonly SemaphoreSlim Signal = new SemaphoreSlim(0);
        public static long Jobs, Items, ItemsByPool;
        public static string Placement = "not started";

        /// <summary>The threads running (0 when off or not started).</summary>
        public static int Threads { get { lock (Gate) return _threads.Length; } }

        /// <summary>Starts the threads asked for, once (more are started if more are asked later; none are stopped).</summary>
        public static void Ensure(int count)
        {
            lock (Gate)
            {
                if (count <= _threads.Length) return;
                var all = new List<Thread>(_threads);
                for (int i = _threads.Length; i < count; i++)
                {
                    var t = new Thread(Loop) { IsBackground = true, Name = "Bannerlord Agents ways " + (i + 1), Priority = ThreadPriority.BelowNormal };
                    t.Start();
                    all.Add(t);
                }
                _threads = all.ToArray();
            }
        }

        /// <summary>
        /// Runs body(0) to body(n - 1), on the pool's threads and the calling thread together, and returns when every one has run. With no threads, or a single item,
        /// all of them run on the calling thread in order. An item that throws is not run again; the first such exception is thrown here once all have finished.
        /// </summary>
        public static void Run(int n, Action<int> body)
        {
            if (n <= 0) return;
            Interlocked.Increment(ref Jobs);
            Interlocked.Add(ref Items, n);
            int threads = Threads;
            if (threads == 0 || n == 1)
            {
                for (int i = 0; i < n; i++) body(i);
                return;
            }
            var job = new Job { N = n, Body = body };
            lock (Gate) Waiting.Enqueue(job);
            Signal.Release(Math.Min(threads, n - 1));
            Work(job, false);
            job.Finished.Wait();
            lock (Gate) { if (Waiting.Count > 0 && Waiting.Peek() == job) Waiting.Dequeue(); }
            if (job.Failed != null) throw new InvalidOperationException("a way worked out on the pool failed", job.Failed);
        }

        private static void Work(Job job, bool pool)
        {
            while (true)
            {
                int i = Interlocked.Increment(ref job.Next);
                if (i >= job.N) return;
                try { job.Body(i); }
                catch (Exception e) { Interlocked.CompareExchange(ref job.Failed, e, null); }
                if (pool) Interlocked.Increment(ref ItemsByPool);
                if (Interlocked.Increment(ref job.Done) == job.N) job.Finished.Set();
            }
        }

        private static void Loop()
        {
            try { Placement = Cpu.MakeCurrentThreadBackground(); }
            catch (Exception e) { Diag.Swallowed("placing a way thread", e); }
            while (true)
            {
                Signal.Wait();
                Job job = null;
                lock (Gate)
                {
                    // the oldest job with items left; finished ones are dropped
                    while (Waiting.Count > 0)
                    {
                        Job head = Waiting.Peek();
                        if (Volatile.Read(ref head.Next) < head.N - 1) { job = head; break; }
                        Waiting.Dequeue();
                    }
                }
                if (job != null) Work(job, true);
            }
        }
    }
}
