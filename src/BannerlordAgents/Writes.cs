using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;

namespace BannerlordAgents
{
    /// <summary>
    /// The helper's big writes in small steps (0.25.0, item 12; run 20261125-2341-C2: 765 fresh snapshots, a median 4 seconds and up to 13.4 each, and 257 briefings, up to
    /// 11.5, were written whole in the urgent lane that starts, changes and ends orders and runs each hour's decisions, so on 74 in-game hours the hourly order step ran more
    /// than 5 seconds late, up to 10.7, and 217 of the war room's 253 failed waits came within 30 seconds after a briefing). The helper still has one thread, so a write in
    /// progress would still hold an order up: each write is cut into steps (an iterator yields between them), and the helper takes one step at a time between its other jobs
    /// (Background), so an urgent job waits for at most one step. The jobs run in the order they were asked for, except those asked for first (Dec 7: a fresh book the war room
    /// waits on), which go ahead of the rest. Worker only.
    /// </summary>
    internal static class Writes
    {
        private sealed class Job
        {
            public string Name;
            public IEnumerator Steps;
            public long Began;
            public int Taken;
            public double LongestMs;
        }

        private static readonly Queue<Job> Waiting = new Queue<Job>();
        /// <summary>Dec 7 (KNOWN-FAULTS 22): the jobs that go first (the war room's fresh books), each taken before any other job's next step, in the order they were asked for.</summary>
        private static readonly Queue<Job> WaitingFirst = new Queue<Job>();
        private static Job _current, _currentFirst;

        /// <summary>The longest step of the last job finished, and of all since the launch, in ms (the speed test and the logs read them).</summary>
        public static double LastLongestMs, LongestMs;
        public static int Finished;

        /// <summary>Jobs waiting or running (the speed test drains them).</summary>
        public static int Pending => Waiting.Count + WaitingFirst.Count + (_current != null ? 1 : 0) + (_currentFirst != null ? 1 : 0);

        /// <summary>The same count for other threads (0.26.0: the map's pace stays steady while a write for a war room is under way); kept by the helper.</summary>
        public static volatile int Open;

        /// <summary>
        /// A write cut into steps (each yield ends one): taken after every job asked for before it. first (Dec 7, KNOWN-FAULTS 22): a job the war room waits on (a fresh book before a
        /// question): it goes ahead of every other job, the one under way too, which carries on from its next step once it is done (36 of a run's 97 withdrawn requests had waited
        /// behind a briefing being written, and the war room gives up after 8 s).
        /// </summary>
        public static void Add(string name, IEnumerable steps, bool first = false)
        {
            if (steps == null) return;
            (first ? WaitingFirst : Waiting).Enqueue(new Job { Name = name, Steps = steps.GetEnumerator() });
            Open = Pending;
            Diag.Count(first ? "writes:asked first" : "writes:asked");
        }

        /// <summary>
        /// The next step to take, or null when none waits (Background's writes lane). Since Dec 28 (KNOWN-FAULTS 85) the reading of the realms' chronicles after a load goes first,
        /// piece by piece, and no book, page or briefing is written while one that is waited for isn't whole.
        /// </summary>
        public static Action Next()
        {
            Action reading = Chronicle.NextStep();
            if (reading != null) return reading;
            if (Chronicle.Awaited) return null;
            if (_currentFirst == null && WaitingFirst.Count > 0)
            {
                _currentFirst = WaitingFirst.Dequeue();
                _currentFirst.Began = Stopwatch.GetTimestamp();
            }
            if (_currentFirst != null) return StepFirst;
            if (_current == null)
            {
                if (Waiting.Count == 0) return null;
                _current = Waiting.Dequeue();
                _current.Began = Stopwatch.GetTimestamp();
            }
            return Step;
        }

        private static void StepFirst()
        {
            Job j = _currentFirst;
            if (j == null) return;
            if (Take(j)) return;
            _currentFirst = null;
            Done(j);
        }

        private static void Step()
        {
            Job j = _current;
            if (j == null) return;
            if (Take(j)) return;
            _current = null;
            Done(j);
        }

        /// <summary>One step of a job; true while it has more.</summary>
        private static bool Take(Job j)
        {
            long t = Stopwatch.GetTimestamp();
            bool more;
            try { more = j.Steps.MoveNext(); }
            catch (Exception e)
            {
                more = false;
                Diag.Error("the write '" + j.Name + "', step " + (j.Taken + 1), e);
            }
            double ms = (Stopwatch.GetTimestamp() - t) * 1000.0 / Stopwatch.Frequency;
            j.Taken++;
            if (ms > j.LongestMs) j.LongestMs = ms;
            return more;
        }

        /// <summary>A job finished: counted and logged.</summary>
        private static void Done(Job j)
        {
            Open = Pending;
            Finished++;
            LastLongestMs = j.LongestMs;
            if (j.LongestMs > LongestMs) LongestMs = j.LongestMs;
            Diag.Sample("helper:write step ms", j.LongestMs);
            Diag.Event("writes", "done", new { name = j.Name, steps = j.Taken, longest_step_ms = Math.Round(j.LongestMs, 1), wall_ms = Math.Round((Stopwatch.GetTimestamp() - j.Began) * 1000.0 / Stopwatch.Frequency, 1) });
        }

        /// <summary>Every job waiting is taken now, step by step (the smoke test, and anything outside the helper).</summary>
        public static void Drain()
        {
            for (Action a = Next(); a != null; a = Next()) a();
        }

        /// <summary>A new campaign session: the jobs of the last one are dropped.</summary>
        public static void Reset()
        {
            Waiting.Clear();
            WaitingFirst.Clear();
            _current = _currentFirst = null;
            Open = 0;
        }
    }
}
