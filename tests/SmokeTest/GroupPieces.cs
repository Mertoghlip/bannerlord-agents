using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;

namespace SmokeTest
{
    /// <summary>
    /// A long group of the whole test in pieces that run as parts of their own (Jan 2, 2027): its steps stand in one list, and a piece runs only some of them. Which piece runs is told through the
    /// environment of this program, so that it also reaches the application domains some groups make for themselves. Without it all steps run.
    /// </summary>
    internal static class GroupPieces
    {
        private const string Which = "SMOKETEST_PIECE";

        /// <summary>piece of so many; 0: the whole group.</summary>
        internal static void Set(int piece, int of)
        {
            _at = 0;
            Environment.SetEnvironmentVariable(Which, piece > 0 ? piece.ToString(CultureInfo.InvariantCulture) + "/" + of.ToString(CultureInfo.InvariantCulture) : null);
        }

        /// <summary>The first piece, or the group uncut: where a check of a group's own set-up is said, which every piece makes again.</summary>
        internal static bool First => Read(out int piece, out _) == false || piece == 1;

        /// <summary>A check of the group's own set-up, which every piece makes again: said by the first piece, and by any other only when it fails (whole-test.set-up-once).</summary>
        internal static void SetUp(Action<bool, string> check, bool ok, string what) { if (!ok || First) check(ok, what); }

        private static bool Read(out int piece, out int of)
        {
            string[] s = (Environment.GetEnvironmentVariable(Which) ?? "").Split('/');
            piece = of = 0;
            return s.Length == 2 && int.TryParse(s[0], out piece) && int.TryParse(s[1], out of);
        }

        // how many of the names that begin a piece Has has come by
        private static int _at;

        /// <summary>
        /// The same for a group that calls its steps one after the other, each by a name: does this one belong to the piece that runs? begins: the names at which the second and each further piece
        /// begins, in their order, the same for every step.
        /// </summary>
        internal static bool Has(string step, params string[] begins)
        {
            if (!Read(out int piece, out int of)) return true;
            if (of != begins.Length + 1 || piece < 1 || piece > of) throw Wrong(of, begins);
            int i = Array.IndexOf(begins, step);
            if (i >= 0 && i != _at) throw Order(begins);
            if (i >= 0) _at++;
            return _at + 1 == piece;
        }

        private static Exception Wrong(int of, string[] begins) => new InvalidOperationException("the list of parts has " + of + " pieces of this group, and the group has " + (begins.Length + 1));
        private static Exception Order(string[] begins) => new InvalidOperationException("the pieces of this group don't follow each other: " + string.Join(", ", begins));

        /// <summary>
        /// The steps of the piece that runs, in their order, with a line on how long each took. begins: the steps, by name, at which the second and each further piece begins; there is one piece more
        /// than names. A list of parts that knows another number of pieces is a mistake, and nothing runs, so that no step is left out without a word.
        /// </summary>
        internal static IEnumerable<Action> Steps(Action[] all, params string[] begins)
        {
            int from = 0, to = all.Length;
            if (Read(out int piece, out int of))
            {
                if (of != begins.Length + 1 || piece < 1 || piece > of) throw Wrong(of, begins);
                int[] at = new[] { 0 }.Concat(begins.Select(b => Array.FindIndex(all, a => a.Method.Name == b))).Concat(new[] { all.Length }).ToArray();
                for (int i = 1; i < at.Length; i++) if (at[i] <= at[i - 1]) throw Order(begins);
                from = at[piece - 1];
                to = at[piece];
            }
            for (int i = from; i < to; i++)
            {
                var clock = Stopwatch.StartNew();
                yield return all[i];
                Console.WriteLine("-- step " + all[i].Method.Name + ": " + clock.Elapsed.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture) + " s");
            }
        }
    }
}
