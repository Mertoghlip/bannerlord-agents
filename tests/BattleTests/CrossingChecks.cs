using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using BannerlordAgents.BattleRoom;
using BannerlordAgents.Common;
using BannerlordAgents.WarRoom;
using Newtonsoft.Json.Linq;
using static BattleTests.FirstBattleChecks;

namespace BattleTests
{
    /// <summary>
    /// Narrow ways over ground nobody can cross (unit battle-crossings): how they are found and measured, and what the battle room tells, draws and writes down of them.
    /// Written from the unit's entries and contract battle-crossings alone, without seeing the code; each check begins with the id of the entry it tests, or with "contract".
    /// The fields are my own, known to the metre, turned to any side of the map and read point by point as a map's walking ground is. What can be proved on the ground itself, like
    /// "there is no other way", is proved there by walking it, not by what was built.
    /// </summary>
    internal static class CrossingChecks
    {
        internal static void Run(string root)
        {
            In(root);
            string was = Environment.GetEnvironmentVariable("BANNERLORD_AGENTS_ROOT");
            double grace = Room.OpeningGrace, delay = Room.SessionDelay;
            Room.OpeningGrace = 0.3;
            Room.SessionDelay = 0;
            try
            {
                Program.Part("battle-picture.crossing: one bridge", OneBridge);
                Program.Part("battle-picture.crossing-only: none at all", NoneAtAll);
                Program.Part("battle-picture.crossing-measured: aslant", Aslant);
                Program.Part("battle-picture.crossing-narrow: how wide it may be", HowWide);
                Program.Part("contract battle-crossings 1: where it opens", WhereItOpens);
                Program.Part("battle-picture.crossing-measured: a way that turns", TurnsOnItsWay);
                Program.Part("contract battle-crossings 1: two side by side", SideBySide);
                Program.Part("battle-picture.crossing-only: the others", TheOthers);
                Program.Part("battle-picture.crossing-rocks: rocks", Rocks);
                Program.Part("battle-picture.crossing-ground: what stands on it", StandsOnIt);
                Program.Part("battle-picture.crossing-split: what splits it", Splits);
                Program.Part("battle-picture.crossing-ground: pillars by chance", PillarsByChance);
                Program.Part("battle-picture.crossing-detour: a way round", WayRound);
                Program.Part("contract battle-crossings 1: no crossings", NoCrossings);
                Program.Part("battle-picture.crossings-most: which are told, and in what order", InOrder);
                Program.Part("contract battle-crossings 1: all of them are gone into", AllOfThem);
                Program.Part("battle-picture.crossing-time: how long it may take", InTime);
                Program.Part("battle-picture.crossing-place: near and far", NearAndFar);
                Program.Part("contract battle-crossings 1: near, where nobody gets there", NearWhenNobodyGetsThere);
                Program.Part("contract battle-crossings 1: ground that can't be reached", CutOff);
                Program.Part("battle-picture.crossing-measured: fields by chance", ByChance);
                Program.Part("contract battle-crossings 1: what holds in every field above", InEveryField);
                foreach (string side in new[] { "enemy", "lieutenant" })
                {
                    Program.Part("battle-picture.crossings-told: the words, " + side, () => TheWords(side));
                    Program.Part("battle-picture.crossing-only: what follows the numbers, " + side, () => WhatFollows(side));
                    Program.Part("battle-picture.crossing-room: not known, " + side, () => NotKnown(side));
                    Program.Part("battle-picture.crossing-room: once for a battle, " + side, () => Once(side));
                }
                foreach (string side in new[] { "enemy", "lieutenant" })
                    foreach (bool anew in new[] { false, true }) Program.Part("battle-picture.crossing-late: a search that lasts longer than a message waits, " + side + (anew ? ", and its program is started anew" : ""), () => Late(side, anew));
                Program.Part("battle-picture.crossing-room: my lieutenant's, while the battle loads", WhileItLoads);
                Program.Part("battle-picture.crossing-measured: ground that is shut", ShutGround);
                Program.Part("battle-picture.crossing-room: what the game is handed", ForTheGame);
                Program.Part("contract battle-crossings 2: the settings", TheSettings);
                Program.Part("battle-picture.crossing-drawn: the picture", Drawn);
                Program.Part("battle-picture.crossing-drawn: a picture of a part of the field", DrawnInPart);
            }
            finally
            {
                Claude.Fake = null;
                Room.OpeningGrace = grace;
                Room.SessionDelay = delay;
                Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", was);
            }
        }

        private static void Check(bool ok, string what) => Program.Check(ok, what);

        // ---------------------------------------------------------------- made-up fields

        /// <summary>
        /// A field in metres of its own: u straight ahead, v to the left. It lies somewhere on the map, turned by any angle, and is read point by point. Open says where men can stand, also outside the
        /// field's edge: the ground goes on there, and only the edge ends it.
        /// </summary>
        private sealed class Field
        {
            public string What;
            public Func<double, double, bool> Open = (u, v) => true;
            public double Length = 300, Half = 150, Turn, Step = 1, X = 900, Y = 700;
            public double[] Start = { 20, 0 }, Ahead = { 1, 0 };
            /// <summary>The edge's corners in the field's own metres; null: the whole rectangle.</summary>
            public double[][] Corners;
            public double Narrow = 40, Rocks = 30, Detour = 150;
            /// <summary>Something stands in a way here, or two may be told as one: then a line along its middle can lead through what stands there, and shutting its narrowest place doesn't shut the whole way.</summary>
            public bool Parted;
            public int Most = 5;
            public byte[] Walk;
            public int Nx, Ny;
            public double X0, Y0;

            private double Cos => Math.Cos(Turn * Math.PI / 180);
            private double Sin => Math.Sin(Turn * Math.PI / 180);
            public double[] Map(double u, double v) => new[] { X + u * Cos - v * Sin, Y + u * Sin + v * Cos };
            public double[] Own(double x, double y) => new[] { (x - X) * Cos + (y - Y) * Sin, (y - Y) * Cos - (x - X) * Sin };
            public double[] Own(double[] p) => p == null || p.Length < 2 ? new[] { double.NaN, double.NaN } : Own(p[0], p[1]);
            public double[][] Edge => (Corners ?? new[] { new[] { 0, -Half }, new[] { Length, -Half }, new[] { Length, Half }, new[] { 0, Half } }).Select(c => Map(c[0], c[1])).ToArray();

            public void Lay()
            {
                double[][] e = Edge;
                X0 = Math.Floor(e.Min(c => c[0])) - 12.37; Y0 = Math.Floor(e.Min(c => c[1])) - 12.71;
                Nx = (int)Math.Ceiling((e.Max(c => c[0]) + 12 - X0) / Step) + 1; Ny = (int)Math.Ceiling((e.Max(c => c[1]) + 12 - Y0) / Step) + 1;
                Walk = new byte[Nx * Ny];
                for (int iy = 0; iy < Ny; iy++) for (int ix = 0; ix < Nx; ix++) { double[] p = Own(X0 + ix * Step, Y0 + iy * Step); if (Open(p[0], p[1])) Walk[iy * Nx + ix] = 1; }
            }

            /// <summary>What was found, or null and why.</summary>
            /// <summary>The longest it may take; 0: no limit.</summary>
            public double Seconds;
            public FieldCrossings Find(out string threw)
            {
                threw = null;
                Lay();
                double[] s = Map(Start[0], Start[1]), a = { Ahead[0] * Cos - Ahead[1] * Sin, Ahead[0] * Sin + Ahead[1] * Cos };
                try { return FieldCrossings.Find(Walk, Nx, Ny, X0, Y0, Step, Edge.ToList(), s, a, Narrow, Rocks, Detour, Most, Seconds); }
                catch (Exception x) { threw = "it threw " + x.GetType().Name + ": " + x.Message; return null; }
            }

            /// <summary>Whether somebody can stand at this point of the map: inside the edge, on walking ground.</summary>
            public bool Stands(double x, double y)
            {
                int ix = (int)Math.Round((x - X0) / Step), iy = (int)Math.Round((y - Y0) / Step);
                return ix >= 0 && iy >= 0 && ix < Nx && iy < Ny && Walk[iy * Nx + ix] != 0 && Inside(x, y);
            }

            private double[][] _edge;
            private bool Inside(double x, double y)
            {
                _edge ??= Edge;
                bool inside = false;
                for (int i = 0, j = _edge.Length - 1; i < _edge.Length; j = i++)
                    if (_edge[i][1] > y != _edge[j][1] > y && x < (_edge[j][0] - _edge[i][0]) * (y - _edge[i][1]) / (_edge[j][1] - _edge[i][1]) + _edge[i][0]) inside = !inside;
                return inside;
            }

            /// <summary>
            /// Whether men get from one end of a crossing to the other with its narrowest place shut, walked point by point on the ground as it is. Null when it can't be tried.
            /// </summary>
            public bool? AnotherWay(FieldCrossing c)
            {
                double shut = c.Width / 2 + 2.5 * Step, dx = c.Far[0] - c.Near[0], dy = c.Far[1] - c.Near[1];
                bool Shut(double x, double y) => Away(x, y, c.Narrow) <= shut;
                int At(double[] end, double sign)
                {
                    int best = -1; double by = 30;
                    for (int iy = 0; iy < Ny; iy++) for (int ix = 0; ix < Nx; ix++)
                    {
                        double x = X0 + ix * Step, y = Y0 + iy * Step, d = Away(x, y, end);
                        if (d < by && !Shut(x, y) && sign * ((x - c.Narrow[0]) * dx + (y - c.Narrow[1]) * dy) > 0 && Stands(x, y)) { by = d; best = iy * Nx + ix; }
                    }
                    return best;
                }
                int from = At(c.Near, -1), to = At(c.Far, 1);
                if (from < 0 || to < 0) return null;
                var seen = new bool[Nx * Ny];
                var next = new Queue<int>();
                seen[from] = true; next.Enqueue(from);
                while (next.Count > 0)
                {
                    int i = next.Dequeue();
                    if (i == to) return true;
                    int cx = i % Nx, cy = i / Nx;
                    foreach ((int ox, int oy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                    {
                        int ix = cx + ox, iy = cy + oy, k = iy * Nx + ix;
                        if (ix < 0 || iy < 0 || ix >= Nx || iy >= Ny || seen[k]) continue;
                        double x = X0 + ix * Step, y = Y0 + iy * Step;
                        if (Shut(x, y) || !Stands(x, y)) continue;
                        seen[k] = true; next.Enqueue(k);
                    }
                }
                return false;
            }
        }

        /// <summary>How far a place lies from the line that runs from the start straight ahead; for one that lies behind, how far it is from the start.</summary>
        private static double Aside1(double u, double v, double[] start, double[] ahead)
        {
            double l = Math.Sqrt(ahead[0] * ahead[0] + ahead[1] * ahead[1]), du = u - start[0], dv = v - start[1];
            return du * ahead[0] + dv * ahead[1] < 0 ? Math.Sqrt(du * du + dv * dv) : Math.Abs(du * ahead[1] - dv * ahead[0]) / l;
        }
        private static double Away(double x, double y, double[] to) => Math.Sqrt((x - to[0]) * (x - to[0]) + (y - to[1]) * (y - to[1]));
        private static double Away(double[] a, double u, double v) => Math.Sqrt((a[0] - u) * (a[0] - u) + (a[1] - v) * (a[1] - v));

        /// <summary>Ground nobody can cross from one side of the field to the other, u0 to u1, with ways over it: where each lies and how wide it is.</summary>
        private static Func<double, double, bool> River(double u0, double u1, params (double at, double wide)[] bridges) => (u, v) => u <= u0 || u >= u1 || bridges.Any(b => Math.Abs(v - b.at) <= b.wide / 2);
        private static Func<double, double, bool> Without(Func<double, double, bool> open, params (double u, double v, double du, double dv)[] rocks) => (u, v) => open(u, v) && !rocks.Any(r => Math.Abs(u - r.u) < r.du / 2 && Math.Abs(v - r.v) < r.dv / 2);

        /// <summary>A crossing as it was built: its ends and its narrowest place in the field's own metres.</summary>
        private sealed class Way
        {
            public double[] Near, Far;
            public double Wide, Long;
            /// <summary>How far the ends and the length may be off.</summary>
            public double Ends = 4;
            /// <summary>And its width: a step or so at either bank, and with something standing on it a step more.</summary>
            public double Across = 1.5;
            public static Way Of(double u0, double u1, (double at, double wide) b) => new Way { Near = new[] { u0, b.at }, Far = new[] { u1, b.at }, Wide = b.wide, Long = Math.Abs(u1 - u0) };
        }

        /// <summary>What a field was found to be, in words: for a check's line.</summary>
        private static string Say(Field f, FieldCrossings r) => r == null ? "nothing came back" : r.Told == null ? "Told is null" : (r.Told.Count == 0 ? "none" : string.Join("; ", r.Told.Select(c => Say(f, c)))) + (r.LeftOut > 0 ? "; " + r.LeftOut + " more" : "") + (r.CutOff ? "; cut off" : "");
        private static string Say(Field f, FieldCrossing c) => c.Name + " " + Dot(f.Own(c.Near)) + " to " + Dot(f.Own(c.Far)) + ", " + N(c.Length) + " long, " + N(c.Width) + " wide" + (c.Only ? ", only" : "") + (c.Others != null && c.Others.Count > 0 ? ", others " + string.Join(" ", c.Others) : "") + (c.OthersLeftOut > 0 ? " and " + c.OthersLeftOut : "") + (c.Round != null ? ", round " + N(c.Round.Value) : "");
        private static string Dot(double[] p) => "[" + N(p[0]) + ", " + N(p[1]) + "]";
        private static string N(double d) => Math.Round(d, 1).ToString(CultureInfo.InvariantCulture);

        private static readonly List<string> Faults = new List<string>();
        private static int _fields, _crossings, _proved;

        /// <summary>Finds the crossings of a field. What has to hold in every field is looked at here and told at the end.</summary>
        private static FieldCrossings Look(Field f, string what)
        {
            f.What = what + (f.Turn == 0 ? "" : ", turned by " + N(f.Turn));
            FieldCrossings r = f.Find(out string threw);
            _fields++;
            void Holds(bool ok, string rule) { if (!ok) Faults.Add(rule + " (" + f.What + ": " + (threw ?? Say(f, r)) + ")"); }
            Holds(r?.Told != null, "it gives a result");
            if (r?.Told == null) return new FieldCrossings { Told = new List<FieldCrossing>() };
            Holds(r.Told.Count <= f.Most && r.LeftOut >= 0 && (r.LeftOut == 0 || r.Told.Count == f.Most), "at most `most` are told, and some are left out only when that many are told");
            Holds(r.Ways >= r.Told.Count + r.LeftOut && r.Took >= 0 && r.Took < 120, "it says how many narrow ways it went into, no fewer than count, and how long that took");
            string[] names = r.Told.Select(c => c.Name).ToArray();
            Holds(names.SequenceEqual(Enumerable.Range(1, names.Length).Select(i => "crossing " + i)), "they are numbered from 1 in their order");
            double before = -1;
            foreach (FieldCrossing c in r.Told)
            {
                _crossings++;
                if (c.Near == null || c.Far == null || c.Middle == null || c.Narrow == null || c.Path == null || c.Path.Count == 0 || c.Others == null) { Holds(false, "nothing of a crossing is missing"); continue; }
                double[] narrow = f.Own(c.Narrow);
                double off = Aside1(narrow[0], narrow[1], f.Start, f.Ahead);
                Holds(off >= before - 1.5 * f.Step, "the one nearest to the line straight ahead of the start comes first");
                before = off;
                Holds(!c.Others.Contains(c.Name) && c.Others.All(names.Contains) && c.Others.Distinct().Count() == c.Others.Count, "`Others` names others that are told, each once");
                Holds(c.OthersLeftOut >= 0 && c.OthersLeftOut <= r.LeftOut, "no more others are left out than crossings are");
                Holds(c.Only == (c.Others.Count == 0 && c.OthersLeftOut == 0 && c.Round == null), "`Only` is what the contract says it is");
                Holds(c.Width > 0 && c.Width < f.Narrow + 1.5 * f.Step, "none is wider than one may be");
                foreach ((string which, double[] p) in new[] { ("near end", c.Near), ("far end", c.Far), ("middle", c.Middle), ("narrowest place", c.Narrow) })
                    Holds(Beside(f, p[0], p[1]), "men can stand at its " + which);
                double beside = f.Parted ? f.Narrow / 2 : 0;
                Holds(Away(c.Path[0][0], c.Path[0][1], c.Near) <= beside + 2.5 * f.Step && Away(c.Path.Last()[0], c.Path.Last()[1], c.Far) <= beside + 2.5 * f.Step, "its path goes from the near end to the far one");
                Holds(c.Path.Zip(c.Path.Skip(1), (p, q) => Away(p[0], p[1], q)).All(d => d <= 10), "with a point every few metres");
                Holds(c.Path.All(p => p.Length >= 3 && (f.Parted || p[2] > 0 && Beside(f, p[0], p[1]))), "each on ground where men can stand, and with half the width there");
                double walked = c.Path.Zip(c.Path.Skip(1), (p, q) => Away(p[0], p[1], q)).Sum();
                Holds(Math.Abs(walked - c.Length) <= 3 + 0.1 * c.Length, "its length is that of the path");
                Holds(c.Path.Min(p => Away(p[0], p[1], c.Middle)) <= beside + 6 && Math.Abs(Away(c.Middle[0], c.Middle[1], c.Near) - Away(c.Middle[0], c.Middle[1], c.Far)) <= beside + 6 + 0.15 * c.Length, "its middle lies on it, halfway between the ends");
                Holds(c.Path.Min(p => Away(p[0], p[1], c.Narrow)) <= beside + 6, "its narrowest place lies on it");
                Holds(c.Round == null || c.Round >= c.Length + f.Detour - 1.5 * f.Step, "the way round is at least as much longer than the crossing, from its one end to its other, as makes it one");
                if (f.Parted) continue;
                bool? other = f.AnotherWay(c);
                if (other == null) continue;
                _proved++;
                Holds(c.Only != other, other == true ? "another way is told where there is one" : "no other way is told where there is none");
            }
            return r;
        }
        private static bool Beside(Field f, double x, double y)
        {
            for (int i = -1; i <= 1; i++) for (int j = -1; j <= 1; j++) if (f.Stands(x + i * f.Step, y + j * f.Step)) return true;
            return false;
        }

        private static void InEveryField()
        {
            foreach (var g in Faults.GroupBy(x => x.Substring(0, x.IndexOf(" (", StringComparison.Ordinal)))) Check(false, "contract battle-crossings 1: in every field " + g.Key + " (not in " + g.Count() + " cases; first: " + g.First().Substring(g.Key.Length + 2));
            Check(_fields > 200 && _crossings > 200 && _proved > 150, "contract battle-crossings 1: all that holds in every field was looked at (" + _fields + " fields, " + _crossings + " crossings, of " + _proved + " it was proved on the ground whether there is another way; " + Faults.Count + " faults)");
        }

        /// <summary>What is wrong with a crossing against the one that was built; null when nothing is.</summary>
        private static string Wrong(Field f, FieldCrossing c, Way w)
        {
            if (c?.Near == null || c.Far == null || c.Narrow == null) return "it isn't there";
            var wrong = new List<string>();
            double grid = w.Across * f.Step, ends = w.Ends + (f.Step - 1) * 2;
            if (Math.Abs(c.Width - w.Wide) > grid) wrong.Add("it is " + N(w.Wide) + " m wide");
            if (Math.Abs(c.Length - w.Long) > ends + 1) wrong.Add("it is " + N(w.Long) + " m long");
            if (Away(f.Own(c.Near), w.Near[0], w.Near[1]) > ends) wrong.Add("its near end lies at " + Dot(w.Near));
            if (Away(f.Own(c.Far), w.Far[0], w.Far[1]) > ends) wrong.Add("its far end lies at " + Dot(w.Far));
            return wrong.Count == 0 ? null : string.Join(", ", wrong);
        }

        /// <summary>Exactly these crossings, each where it was built, and no others; null when it is so.</summary>
        private static string Differs(Field f, FieldCrossings r, params Way[] ways)
        {
            if (r.Told.Count != ways.Length || r.LeftOut != 0) return "there are " + ways.Length + ", told are " + r.Told.Count + (r.LeftOut > 0 ? " and " + r.LeftOut + " more" : "");
            for (int i = 0; i < ways.Length; i++) if (Wrong(f, r.Told[i], ways[i]) is string s) return r.Told[i].Name + ": " + s;
            return null;
        }

        private static string End(Field f, FieldCrossings r, string wrong) => " (" + (wrong == null ? "" : wrong + "; found: ") + Say(f, r) + ")";

        // ---------------------------------------------------------------- finding and measuring

        private static void OneBridge()
        {
            foreach (double turn in new[] { 0.0, 90, 180, 270, 33 })
            {
                var f = new Field { Turn = turn, Open = River(140, 170, (12, 9)) };
                FieldCrossings r = Look(f, "a river 30 m wide with one bridge of 9 m");
                string wrong = Differs(f, r, Way.Of(140, 170, (12, 9)));
                Check(wrong == null, "battle-picture.crossing-measured: a river 30 m wide with one bridge of 9 m, turned by " + turn + ": one crossing, where it lies, as long and as wide as it is" + End(f, r, wrong));
                Check(r.Told.Count == 1 && r.Told[0].Only && !r.CutOff, "battle-picture.crossing-only: it is the only way, and nothing is cut off" + End(f, r, null));
                if (r.Told.Count != 1) continue;
                double[] m = f.Own(r.Told[0].Middle), n = f.Own(r.Told[0].Narrow);
                Check(Away(m, 155, 12) <= 4 && Math.Abs(n[1] - 12) <= 3 && n[0] > 136 && n[0] < 174, "contract battle-crossings 1: its middle lies on it, halfway, and so does its narrowest place (" + Dot(m) + " and " + Dot(n) + ")");
                double narrowest = 2 * r.Told[0].Path.Min(p => p[2]);
                Check(Math.Abs(narrowest - 9) <= 2, "contract battle-crossings 1: its path knows half the width at each point (the narrowest " + N(narrowest) + " m)");
            }
            // the walking ground read in coarser steps
            foreach (double step in new[] { 0.5, 2.0 })
            {
                var f = new Field { Step = step, Turn = 20, Open = River(140, 190, (-30, 14)), Length = 260, Half = 110 };
                FieldCrossings r = Look(f, "steps of " + N(step) + " m");
                string wrong = Differs(f, r, Way.Of(140, 190, (-30, 14)));
                Check(wrong == null, "contract battle-crossings 1: exact to a step or so, also in steps of " + N(step) + " m" + End(f, r, wrong));
            }
        }

        private static void NoneAtAll()
        {
            var open = new Field();
            FieldCrossings r = Look(open, "an open field");
            Check(r.Told.Count == 0 && r.LeftOut == 0 && !r.CutOff, "battle-picture.crossing-only: an open field has none, and nothing is cut off" + End(open, r, null));
            var river = new Field { Open = River(140, 170) };
            r = Look(river, "a river without a bridge");
            Check(r.Told.Count == 0 && r.LeftOut == 0 && r.CutOff, "contract battle-crossings 1: a river without a bridge: none, and the other side can't be reached" + End(river, r, null));
            var nowhere = new Field { Open = (u, v) => false };
            r = Look(nowhere, "no ground to walk on");
            Check(r.Told.Count == 0 && r.LeftOut == 0, "contract battle-crossings 1: a field on which nobody can stand gives an empty result and doesn't throw" + End(nowhere, r, null));

            // no walking ground at all, and ground that isn't whole
            open.Lay();
            double[] s = open.Map(20, 0), a = { 1, 0 };
            var odd = new (string what, Func<FieldCrossings> find)[]
            {
                ("no walking ground", () => FieldCrossings.Find(null, 0, 0, 0, 0, 1, open.Edge.ToList(), s, a)),
                ("an empty one", () => FieldCrossings.Find(new byte[0], 0, 0, 0, 0, 1, open.Edge.ToList(), s, a)),
                ("one that is named larger than it is", () => FieldCrossings.Find(new byte[10], 50, 50, 0, 0, 1, open.Edge.ToList(), s, a)),
                ("a single point", () => FieldCrossings.Find(new byte[] { 1 }, 1, 1, s[0], s[1], 1, open.Edge.ToList(), s, a)),
                ("a start far outside", () => FieldCrossings.Find(open.Walk, open.Nx, open.Ny, open.X0, open.Y0, 1, open.Edge.ToList(), new[] { -5000.0, 9000 }, a))
            };
            foreach (var (what, find) in odd)
            {
                string got;
                bool ok = false;
                try { FieldCrossings e = find(); ok = e?.Told != null && e.Told.Count == 0 && e.LeftOut == 0; got = e == null ? "null" : e.Told == null ? "Told is null" : e.Told.Count + " told"; }
                catch (Exception x) { got = "it threw " + x.GetType().Name + ": " + x.Message; }
                Check(ok, "contract battle-crossings 1: " + what + ": an empty result, and nothing is thrown (" + got + ")");
            }
        }

        /// <summary>The same river under every angle of the map, and the bridge itself aslant over it: measured along the map's lines or along the bank it would be up to 1.4 times as wide.</summary>
        private static void Aslant()
        {
            foreach (double skew in new[] { 0.0, 25, -40, 50 })
                foreach (double wide in new[] { 5.0, 9, 22 })
                {
                    double t = skew * Math.PI / 180, half = wide / 2;
                    // along the bridge: from where the bank begins on one side of it, and on both
                    double most = (20 + half * Math.Abs(Math.Sin(t))) / Math.Cos(t), least = Math.Max(1, (20 - half * Math.Abs(Math.Sin(t))) / Math.Cos(t)), mid = (most + least) / 2;
                    var w = new Way { Wide = wide, Long = 2 * mid, Ends = 4 + (most - least), Near = new[] { 130 - mid * Math.Cos(t), -mid * Math.Sin(t) }, Far = new[] { 130 + mid * Math.Cos(t), mid * Math.Sin(t) } };
                    var wrong = new List<string>();
                    double low = 1000, high = 0;
                    double[] turns = { 0, 11, 26, 45, 63, 79, 90, 118, 135, 152, 200, 225, 287, 315, 341 };
                    foreach (double turn in turns)
                    {
                        var f = new Field { Length = 260, Half = 110, Turn = turn, Open = (u, v) => Math.Abs(u - 130) >= 20 || Math.Abs((u - 130) * Math.Sin(t) - v * Math.Cos(t)) <= half };
                        FieldCrossings r = Look(f, "a bridge of " + wide + " m, aslant by " + skew);
                        string d = Differs(f, r, w);
                        if (d != null) wrong.Add("turned by " + turn + ": " + d + "; found: " + Say(f, r));
                        foreach (FieldCrossing c in r.Told) { low = Math.Min(low, c.Width); high = Math.Max(high, c.Width); }
                    }
                    Check(wrong.Count == 0, "battle-picture.crossing-measured: a bridge of " + wide + " m over a river of 40 m, aslant by " + skew + " degrees, on the map under " + turns.Length + " angles: across the way it runs it is " + wide + " m wide every time (measured "
                        + N(low) + " to " + N(high) + "; wrong " + wrong.Count + (wrong.Count == 0 ? "" : ", first: " + wrong[0]) + ")");
                }
        }

        private static void HowWide()
        {
            foreach (double length in new[] { 30.0, 70 })
                foreach ((double wide, bool counts) in new[] { (3.0, true), (6, true), (15, true), (27, true), (35, true), (38, true), (42.5, false), (55, false), (90, false) })
                    foreach (double turn in new[] { 0.0, 38 })
                    {
                        var f = new Field { Turn = turn, Open = River(120, 120 + length, (10, wide)) };
                        FieldCrossings r = Look(f, wide + " m wide, " + length + " m long");
                        string wrong = counts ? Differs(f, r, Way.Of(120, 120 + length, (10, wide))) : Differs(f, r);
                        Check(wrong == null && !r.CutOff, "battle-picture.crossing-narrow: " + N(wide) + " m wide and " + length + " m long, turned by " + turn + ": " + (counts ? "a crossing" : "too wide for one") + End(f, r, wrong));
                    }
            foreach ((double narrow, double wide, bool counts) in new[] { (12.0, 9.0, true), (12, 15, false), (80, 70, true), (80, 90, false) })
            {
                var f = new Field { Narrow = narrow, Open = River(120, 170, (10, wide)) };
                FieldCrossings r = Look(f, wide + " m wide where " + narrow + " m is the most");
                string wrong = counts ? Differs(f, r, Way.Of(120, 170, (10, wide))) : Differs(f, r);
                Check(wrong == null, "battle-picture.crossing-narrow: with " + narrow + " m as the most one of " + wide + " m is " + (counts ? "a crossing" : "none") + End(f, r, wrong));
            }
        }

        /// <summary>Its ends lie where it is 5 m wider than at its narrowest, not where the ground is open.</summary>
        private static void WhereItOpens()
        {
            // wide at both ends, narrowest in the middle: 8 m, and 1 m more for each metre along it
            foreach (double turn in new[] { 0.0, 57 })
            {
                var f = new Field { Turn = turn, Open = (u, v) => Math.Abs(u - 150) >= 40 || Math.Abs(v + 20) <= 4 + Math.Abs(u - 150) / 2 };
                FieldCrossings r = Look(f, "a gap between cliffs that opens to both sides");
                string wrong = Differs(f, r, new Way { Near = new[] { 145.0, -20 }, Far = new[] { 155.0, -20 }, Wide = 8, Long = 10 });
                Check(wrong == null, "contract battle-crossings 1: a gap between cliffs, 8 m at its narrowest, that grows a metre wider with each metre: its ends lie where it is 13 m wide" + End(f, r, wrong));
                if (r.Told.Count == 1) Check(Away(f.Own(r.Told[0].Narrow), 150, -20) <= 3.5, "contract battle-crossings 1: and its narrowest place in the middle (" + Dot(f.Own(r.Told[0].Narrow)) + ")");
            }
            // narrowest where it begins, 4 m wider at its end: one crossing over its whole length
            var g = new Field { Turn = 14, Open = (u, v) => u <= 120 || u >= 180 || Math.Abs(v - 30) <= 3 + (u - 120) / 30 };
            FieldCrossings s = Look(g, "a bridge that grows wider by 4 m");
            string bad = Differs(g, s, new Way { Near = new[] { 120.0, 30 }, Far = new[] { 180.0, 30 }, Wide = 6, Long = 60 });
            Check(bad == null, "contract battle-crossings 1: a bridge 6 m wide where it begins and 10 m where it ends counts over its whole length, and is 6 m wide" + End(g, s, bad));
            if (s.Told.Count == 1) Check(g.Own(s.Told[0].Narrow)[0] < 140, "contract battle-crossings 1: narrowest where it begins (" + Dot(g.Own(s.Told[0].Narrow)) + ")");
        }

        /// <summary>A way that turns twice: its length is walked along it, and its width is taken across it.</summary>
        private static void TurnsOnItsWay()
        {
            foreach (double turn in new[] { 0.0, 30, 100 })
            {
                var f = new Field { Turn = turn, Open = (u, v) => u <= 130 || u >= 220 || u < 181 && Math.Abs(v + 30) <= 6 || Math.Abs(u - 175) <= 6 && v > -36 && v < 46 || u > 169 && Math.Abs(v - 40) <= 6 };
                FieldCrossings r = Look(f, "a gorge that turns twice");
                FieldCrossing c = r.Told.Count == 1 ? r.Told[0] : null;
                bool ok = c != null && Math.Abs(c.Width - 12) <= 1.5 && c.Length > 135 && c.Length < 172 && Away(f.Own(c.Near), 130, -30) <= 4 && Away(f.Own(c.Far), 220, 40) <= 4 && c.Only;
                Check(ok, "battle-picture.crossing-measured: a gorge 12 m wide that turns twice, 160 m along its middle, turned by " + turn + ": one crossing, as long as the way through it" + End(f, r, null));
            }
        }

        private static void SideBySide()
        {
            // the river is wide, so what lies between the two is no small piece
            foreach (double gap in new[] { 6.0, 13, 30, 90 })
                foreach (double turn in new[] { 0.0, 21, 45, 78 })
                {
                    double a = 5 + gap / 2 + 4.5, b = 5 - gap / 2 - 4.5;   // the line straight ahead, v = 0, lies nearer to b
                    var f = new Field { Turn = turn, Open = River(110, 180, (a, 9), (b, 9)) };
                    FieldCrossings r = Look(f, "two bridges, " + gap + " m of water between them");
                    Way one = Way.Of(110, 180, (a, 9)), two = Way.Of(110, 180, (b, 9));
                    string wrong = Math.Abs(a) < Math.Abs(b) ? Differs(f, r, one, two) : Differs(f, r, two, one);
                    Check(wrong == null, "contract battle-crossings 1: two bridges of 9 m side by side with " + gap + " m of water between them, 70 m long, turned by " + turn + ": two crossings of 9 m each" + End(f, r, wrong));
                    Check(r.Told.Count == 2 && r.Told[0].Others.SequenceEqual(new[] { "crossing 2" }) && r.Told[1].Others.SequenceEqual(new[] { "crossing 1" }) && r.Told.All(c => c.Round == null && c.OthersLeftOut == 0 && !c.Only),
                        "battle-picture.crossing-only: each names the other, and there is no way round" + End(f, r, null));
                }
        }

        private static void TheOthers()
        {
            // two rivers, one behind the other: none of the two bridges takes the other's place
            var f = new Field { Turn = 30, Open = (u, v) => River(90, 120, (-50, 9))(u, v) && River(200, 230, (40, 12))(u, v) };
            FieldCrossings r = Look(f, "two rivers, one behind the other");
            string wrong = Differs(f, r, Way.Of(200, 230, (40, 12)), Way.Of(90, 120, (-50, 9)));
            Check(wrong == null && r.Told.All(c => c.Only), "battle-picture.crossing-only: two rivers one behind the other with a bridge each: both are the only way" + End(f, r, wrong));

            // two bridges over the first, one over the second
            f = new Field { Turn = 110, Open = (u, v) => River(90, 125, (-50, 9), (70, 20))(u, v) && River(200, 230, (10, 12))(u, v) };
            r = Look(f, "two bridges over the first river, one over the second");
            wrong = Differs(f, r, Way.Of(200, 230, (10, 12)), Way.Of(90, 125, (-50, 9)), Way.Of(90, 125, (70, 20)));
            Check(wrong == null && r.Told[0].Only && r.Told[1].Others.SequenceEqual(new[] { "crossing 3" }) && r.Told[2].Others.SequenceEqual(new[] { "crossing 2" }), "battle-picture.crossing-only: with two bridges over the first river only those two stand for each other" + End(f, r, wrong));

            // a river that parts: three pieces of land, a bridge between each two. None of them is the only way anywhere
            f = new Field { Length = 360, Open = (u, v) => !(Math.Abs(u - 150) < 20 && Math.Abs(v - 80) > 5 && Math.Abs(v + 90) > 6 || u > 130 && Math.Abs(v) < 17 && Math.Abs(u - 270) > 7) };
            r = Look(f, "a river that parts, with three bridges");
            Check(r.Told.Count == 3 && r.Told.All(c => !c.Only && c.Round == null), "battle-picture.crossing-only: a river that parts, and a bridge between each two of the three pieces of land: of none is it said that there is no other way" + End(f, r, null));
        }

        private static void Rocks()
        {
            var open = new (string what, (double, double, double, double)[] rocks)[]
            {
                ("one rock of 25 m in the open", new[] { (150.0, 0.0, 25.0, 25.0) }),
                ("two of 25 m with 10 m between them", new[] { (150.0, -18.0, 25.0, 25.0), (150, 17, 25, 25) }),
                ("a row of ten, each of 20 m, 6 m apart", Enumerable.Range(0, 10).Select(i => (150.0, -117.0 + 26 * i, 20.0, 20.0)).ToArray()),
                ("one of 20 m, 8 m from the field's edge", new[] { (150.0, 132.0, 20.0, 20.0) })
            };
            foreach (var (what, rocks) in open)
            {
                var f = new Field { Open = Without((u, v) => true, rocks) };
                FieldCrossings r = Look(f, what);
                Check(r.Told.Count == 0 && r.LeftOut == 0 && !r.CutOff, "battle-picture.crossing-rocks: " + what + ": no crossing" + End(f, r, null));
            }

            // beside a river, where only the real bridge counts
            (double, double)[] bridge = { (-60.0, 9.0) };
            Way real = Way.Of(150, 185, (-60, 9));
            var beside = new (string what, (double, double, double, double) rock)[]
            {
                ("a rock of 25 m, 10 m from the bank", (127.5, 60, 25, 25)), ("a rock of 12 m right before the bridge, 6 m from it", (138, -60, 12, 12)), ("a rock of 12 m behind the bridge", (197, -58, 12, 12)),
                ("a large rock of 50 m, 20 m from the bank", (105, 60, 50, 50)), ("one of 50 m on the far bank, 15 m from it", (225, 40, 50, 50)), ("one of 45 m by 28 m, 5 m from the bank", (131, 70, 28, 45))
            };
            foreach (var (what, rock) in beside)
                foreach (double turn in new[] { 0.0, 90, 200 })
                {
                    var f = new Field { Turn = turn, Open = Without(River(150, 185, bridge), rock) };
                    FieldCrossings r = Look(f, what);
                    string wrong = Differs(f, r, real);
                    Check(wrong == null && r.Told[0].Only, "battle-picture.crossing-rocks: " + what + ", turned by " + turn + ": the gap between makes no crossing, and the bridge is measured as before" + End(f, r, wrong));
                }

            // how large a piece has to be: a wall across the field with a gap, made of pieces
            foreach ((double rocks, bool counts) in new[] { (30.0, false), (20, true), (0, true) })
            {
                var f = new Field { Rocks = rocks, Detour = 0, Open = Without((u, v) => true, (150.0, -18.0, 25.0, 25.0), (150, 17, 25, 25)) };
                FieldCrossings r = Look(f, "two of 25 m where " + rocks + " m is the least");
                Check((r.Told.Count == 1) == counts && (!counts || Math.Abs(r.Told[0].Width - 10) <= 1.5), "battle-picture.crossing-rocks: two rocks of 25 m, 10 m apart, with a detour of 0 m and " + rocks + " m as the least a piece must be across: " + (counts ? "a crossing of 10 m" : "none") + End(f, r, null));
            }
        }

        /// <summary>Never more width than there is ground: what stands on a bridge without splitting it is taken off at the narrowest place.</summary>
        private static void StandsOnIt()
        {
            // the river runs from 140 to 200; each pillar: where, and how long and wide
            foreach ((string what, double wide, double left, (double, double, double, double)[] pillars) in new[]
            {
                ("13 m wide with a pillar of 3 m", 13.0, 10.0, new[] { (170.0, 10.0, 3.0, 3.0) }),
                ("30 m wide with a pillar of 8 m", 30, 22, new[] { (170.0, 10.0, 8.0, 8.0) }),
                ("30 m wide with a pillar of 8 m nearer to one side", 30, 22, new[] { (160.0, 16.0, 8.0, 8.0) }),
                ("30 m wide with a hole 6 m wide and 24 m long", 30, 24, new[] { (165.0, 8.0, 24.0, 6.0) }),
                ("34 m wide with two pillars of 5 m beside each other", 34, 24, new[] { (170.0, 2.0, 5.0, 5.0), (170, 18, 5, 5) }),
                ("30 m wide with pillars of 4 and of 10 m, one behind the other", 30, 20, new[] { (155.0, 10.0, 4.0, 4.0), (185, 10, 8, 10) })
            })
                foreach (double turn in new[] { 0.0, 90, 35 })
                {
                    var f = new Field { Turn = turn, Parted = true, Open = Without(River(140, 200, (10, wide)), pillars) };
                    FieldCrossings r = Look(f, "a bridge " + what);
                    Way w = Way.Of(140, 200, (10, left));
                    w.Across = 2.5; w.Ends = 6;
                    string wrong = Differs(f, r, w);
                    Check(wrong == null && r.Told[0].Only, "battle-picture.crossing-ground: a bridge " + what + ", turned by " + turn + ": one crossing, and " + left + " m of it are ground to stand on" + End(f, r, wrong));
                }
            // a pillar makes no crossing of ground that is too wide for one
            var broad = new Field { Open = Without(River(140, 200, (10, 46)), (170, 10, 8, 8)) };
            FieldCrossings s = Look(broad, "46 m wide with a pillar");
            Check(s.Told.Count == 0, "contract battle-crossings 1: 46 m with a pillar of 8 m is no crossing: whether there is one is asked as if the pillar weren't there" + End(broad, s, null));
        }

        /// <summary>Two bridges close together over a narrow river have hardly more between them than a pillar is. They are two all the same: five men abreast on each, not twenty-one.</summary>
        private static void Splits()
        {
            foreach ((string what, double length, double a, double b, double wide, (double, double, double, double)[] walls) in new (string, double, double, double, double, (double, double, double, double)[])[]
            {
                ("two bridges of 9 m, 14 m apart, over a river of 20 m", 20.0, -7.5, 15.5, 9.0, null),
                ("two bridges of 12 m, 20 m apart, over a river of 25 m", 25, -11, 21, 12, null),
                ("two bridges of 6 m, 5 m apart, over a river of 16 m", 16, -3.5, 7.5, 6, null),
                ("two bridges of 9 m, 14 m apart, over a river of 60 m", 60, -7.5, 15.5, 9, null),
                ("a bridge of 30 m with a wall of 4 m along 25 of its 40 m", 40, -4.5, 12.5, 13, new[] { (160.0, 4.0, 25.0, 4.0) }),
                ("a bridge of 30 m with a wall of 4 m along 40 of its 90 m", 90, -4.5, 12.5, 13, new[] { (185.0, 4.0, 40.0, 4.0) })
            })
                foreach (double turn in new[] { 0.0, 90, 35, 200 })
                {
                    // ground enough on both banks for the two to be told apart
                    Func<double, double, bool> over = walls == null ? River(140, 140 + length, (a, wide), (b, wide)) : Without(River(140, 140 + length, ((a + b) / 2, 30)), walls);
                    var f = new Field { Length = 340, Turn = turn, Open = over };
                    FieldCrossings r = Look(f, what);
                    Way one = Way.Of(140, 140 + length, (a, wide)), two = Way.Of(140, 140 + length, (b, wide));
                    // with a wall on it each half begins somewhere between the bank and the wall
                    if (walls != null) foreach (Way w in new[] { one, two }) { w.Ends = length / 2; w.Across = 2.5; }
                    string wrong = Math.Abs(a) < Math.Abs(b) ? Differs(f, r, one, two) : Differs(f, r, two, one);
                    Check(wrong == null && r.Told[0].Others.SequenceEqual(new[] { "crossing 2" }) && r.Told[1].Others.SequenceEqual(new[] { "crossing 1" }),
                        "battle-picture.crossing-split: " + what + ", turned by " + turn + ": two crossings of " + N(wide) + " m, each told as another way" + End(f, r, wrong));
                }

            // where the banks are too shallow to tell them apart they may be one, but never with the water between them
            foreach (double bank in new[] { 45.0, 60 })
            {
                var f = new Field { Length = 2 * bank + 20, Parted = true, Start = new[] { 10.0, 0 }, Open = River(bank, bank + 20, (-7.5, 9), (15.5, 9)) };
                FieldCrossings r = Look(f, "two bridges between banks of " + bank + " m");
                bool two = r.Told.Count == 2 && r.Told.All(c => Math.Abs(c.Width - 9) <= 1.5), one = r.Told.Count == 1 && Math.Abs(r.Told[0].Width - 18) <= 3;
                Check(two || one, "battle-picture.crossing-ground: the same two bridges with only " + bank + " m of ground on either side: two of 9 m, or one with both widths and nothing of the water" + End(f, r, null));
            }
        }

        private static void PillarsByChance()
        {
            var rnd = new Random(20270102);
            var wrong = new List<string>();
            const int many = 60;
            double most = 0;
            for (int i = 0; i < many; i++)
            {
                double wide = 14 + 22 * rnd.NextDouble(), length = 40 + rnd.Next(35), at = rnd.Next(-90, 90);
                var pillars = new List<(double u, double v, double du, double dv)>();
                double room = 0.4 * length;
                for (int k = rnd.Next(1, 4); k > 0; k--)
                {
                    double du = 2 + rnd.NextDouble() * 8, dv = 2 + rnd.NextDouble() * Math.Min(7, wide / 4), u = 140 + 4 + du / 2 + rnd.NextDouble() * (length - 8 - du), free = wide / 2 - dv / 2 - 3, v = at + free * (2 * rnd.NextDouble() - 1);
                    if (du > room || pillars.Any(o => Math.Abs(o.u - u) <= (o.du + du) / 2 + 3 && Math.Abs(o.v - v) <= (o.dv + dv) / 2 + 3)) continue;
                    pillars.Add((u, v, du, dv)); room -= du;
                }
                // what they take together where they stand side by side
                double off = pillars.Count == 0 ? 0 : pillars.Max(p => Math.Max(pillars.Where(o => Math.Abs(p.u - p.du / 2 + 0.01 - o.u) < o.du / 2).Sum(o => o.dv), pillars.Where(o => Math.Abs(p.u + p.du / 2 - 0.01 - o.u) < o.du / 2).Sum(o => o.dv)));
                var f = new Field { Turn = rnd.Next(360), Parted = pillars.Count > 0, Open = Without(River(140, 140 + length, (at, wide)), pillars.ToArray()) };
                FieldCrossings r = Look(f, "pillars by chance, field " + i);
                Way w = Way.Of(140, 140 + length, (at, wide - off));
                w.Across = 2.8; w.Ends = 6;
                string d = Differs(f, r, w);
                if (d == null) most = Math.Max(most, r.Told[0].Width - w.Wide);
                else wrong.Add("field " + i + ", " + N(wide) + " m with " + string.Join(" and ", pillars.Select(p => N(p.du) + " by " + N(p.dv))) + ", turned by " + f.Turn + ": " + d + "; found: " + Say(f, r));
            }
            Check(wrong.Count == 0, "battle-picture.crossing-ground: " + many + " bridges by chance with up to three pillars on them: one crossing each, and never more than " + N(most) + " m told beyond the ground there is (wrong in " + wrong.Count + (wrong.Count == 0 ? "" : ", first: " + wrong[0]) + ")");
        }

        private static void WayRound()
        {
            // a river that ends in the field: round its end
            foreach ((double tip, double most, bool counts) in new[] { (60.0, 150.0, true), (60, 400, false), (-30, 150, false), (-30, 40, true) })
            {
                const double at = -70;
                var f = new Field { Turn = 90, Detour = most, Open = (u, v) => v > tip || River(140, 170, (at, 9))(u, v) };
                FieldCrossings r = Look(f, "a river that ends after " + (tip - at) + " m");
                double round = 2 * (tip - at) + 30;
                string wrong = counts ? Differs(f, r, Way.Of(140, 170, (at, 9))) : Differs(f, r);
                Check(wrong == null, "battle-picture.crossing-detour: a bridge " + (tip - at) + " m from the end of its river, where " + most + " m more make a detour: " + (counts ? "a crossing" : "none, one walks round") + End(f, r, wrong));
                if (!counts || r.Told.Count != 1) continue;
                double? told = r.Told[0].Round;
                Check(told != null && told > round - 15 && told < round * 1.09 + 15 && !r.Told[0].Only && r.Told[0].Others.Count == 0, "contract battle-crossings 1: the way round its end is measured, about " + round + " m (" + (told == null ? "none" : N(told.Value)) + ")");
            }
            // a large rock near the bank: whether the gap counts is a question of how far it is round
            foreach ((double deep, double most, bool counts) in new[] { (100.0, 150.0, true), (50, 150, false), (50, 60, true), (100, 400, false) })
            {
                var f = new Field { Detour = most, Open = Without((u, v) => u <= 180, (160 - deep / 2, 30, deep, 50)) };
                FieldCrossings r = Look(f, "a rock " + deep + " m deep beside a river");
                bool right = counts ? r.Told.Count == 1 && Math.Abs(r.Told[0].Width - 20) <= 1.5 && r.Told[0].Round != null : r.Told.Count == 0;
                Check(right && r.LeftOut == 0, "battle-picture.crossing-detour: a rock 50 m long and " + deep + " m deep, 20 m from a river, where " + most + " m more make a detour: " + (counts ? "the gap is a crossing with a way round" : "the gap is none") + End(f, r, null));
            }
            // a lake, and the field's edge as its other bank
            var lake = new Field { Turn = 45, Open = (u, v) => !(u > 80 && u < 220 && v > -128 && v < 60) };
            FieldCrossings s = Look(lake, "a lake 22 m from the field's edge");
            Check(s.Told.Count == 1 && Math.Abs(s.Told[0].Width - 22) <= 1.5 && s.Told[0].Round is double way && way > 480 && way < 640, "contract battle-crossings 1: what lies outside the edge counts as ground nobody can cross: a strip of 22 m between a lake and the edge is a crossing, with a way round" + End(lake, s, null));
            lake = new Field { Turn = 45, Open = (u, v) => !(u > 80 && u < 220 && v > -128 && v < 133) };
            s = Look(lake, "a lake with a strip on either side");
            Check(s.Told.Count == 2 && s.Told.All(c => c.Round == null && c.Others.Count == 1) && Math.Abs(s.Told.Min(c => c.Width) - 17) <= 1.5 && Math.Abs(s.Told.Max(c => c.Width) - 22) <= 1.5, "battle-picture.crossing-only: with a strip of 17 m on the other side there are two, and no way round without one" + End(lake, s, null));
        }

        private static void NoCrossings()
        {
            var none = new (string what, Field f)[]
            {
                ("a dead end, 10 m wide and 70 m deep in a cliff", new Field { Open = (u, v) => u <= 180 || Math.Abs(v - 20) <= 5 && u < 250 }),
                ("a bay, 30 m wide and 50 m deep", new Field { Open = (u, v) => u <= 180 || Math.Abs(v + 40) <= 15 && u < 230 }),
                ("a bay that grows narrower to its end", new Field { Open = (u, v) => u <= 180 || Math.Abs(v) <= 25 - (u - 180) / 3 }),
                ("a field with sharp corners", new Field { Corners = new[] { new[] { 0.0, -140 }, new[] { 290.0, 0 }, new[] { 0.0, 140 } }, Start = new[] { 40.0, 0 } }),
                ("a field as narrow as a street", new Field { Half = 16 }),
                ("a headland of blocked ground that stops in the middle of the field", new Field { Open = (u, v) => !(Math.Abs(u - 150) < 20 && v < 0) })
            };
            foreach (var (what, f) in none)
                foreach (double turn in new[] { 0.0, 67 })
                {
                    f.Turn = turn;
                    FieldCrossings r = Look(f, what);
                    Check(r.Told.Count == 0 && r.LeftOut == 0 && !r.CutOff, "contract battle-crossings 1: " + what + ", turned by " + turn + ": no crossing, for it joins no two wider pieces" + End(f, r, null));
                }
        }

        private static void InOrder()
        {
            // eight bridges over one river; the line straight ahead runs at v = 7, or aslant
            double[] at = { -130, -95, -60, -24, 12, 50, 90, 125 };
            foreach ((string what, double[] start, double[] ahead) in new[] { ("straight ahead", new[] { 20.0, 7 }, new[] { 1.0, 0 }), ("aslant to the left", new[] { 30.0, -60 }, new[] { 0.8, 0.6 }), ("with its back to the river", new[] { 60.0, -100 }, new[] { -1.0, 0 }), ("the same, and the way it looks isn't given a metre long", new[] { 60.0, -100 }, new[] { -2.0, 0 }) })
                foreach (int most in new[] { 1, 5, 20 })
                {
                    var f = new Field { Turn = 15, Start = start, Ahead = ahead, Most = most, Open = River(140, 175, at.Select(v => (v, 8.0)).ToArray()) };
                    FieldCrossings r = Look(f, "eight bridges, " + what);
                    // how far each lies from the line, at the nearest and the farthest point where it may be measured
                    double Off(double u, double v) => Aside1(u, v, start, ahead);
                    double[] right = at.OrderBy(v => Off(157.5, v)).ToArray(), told = r.Told.Select(c => f.Own(c.Narrow)[1]).ToArray();
                    int n = Math.Min(most, 8);
                    bool order = told.Length == n && Enumerable.Range(0, n).All(i => Math.Abs(told[i] - right[i]) <= 4 || Math.Abs(Off(157.5, right[i]) - Off(f.Own(r.Told[i].Narrow)[0], f.Own(r.Told[i].Narrow)[1])) <= 12 && (ahead[1] != 0 || ahead[0] < 0));
                    Check(order && r.LeftOut == 8 - n, "battle-picture.crossings-most: of eight bridges " + n + " are told, those nearest to the line straight ahead first, and the others are counted: " + what + ", at most " + most + End(f, r, null));
                    Check(r.Told.All(c => c.Others.Count == n - 1 && c.OthersLeftOut == 8 - n && c.Round == null && !c.Only), "contract battle-crossings 1: each names the others that are told, and counts those that aren't" + End(f, r, null));
                }
        }

        /// <summary>However many there are, each is gone into: what is told of the others and of a way round goes by all of them.</summary>
        private static void AllOfThem()
        {
            double[] at = Enumerable.Range(0, 30).Select(i => -377.0 + 26 * i).ToArray();
            var f = new Field { Half = 410, Start = new[] { 20.0, 4 }, Open = River(140, 180, at.Select(v => (v, 6.0)).ToArray()) };
            FieldCrossings r = Look(f, "thirty bridges over one river");
            Check(r.Told.Count == 5 && r.LeftOut == 25 && r.Ways >= 30 && r.Told.All(c => c.Others.Count == 4 && c.OthersLeftOut == 25 && !c.Only && c.Round == null), "contract battle-crossings 1, all of them: of thirty bridges five are told and twenty-five counted, and none of them is called the only way" + End(f, r, null));
            // the only other way leads over one that isn't told: that is no way round
            f = new Field { Most = 1, Open = River(140, 180, (10, 8), (-110, 8)) };
            r = Look(f, "two bridges, one of them told");
            Check(r.Told.Count == 1 && r.LeftOut == 1 && r.Told[0].OthersLeftOut == 1 && r.Told[0].Round == null && !r.Told[0].Only, "contract battle-crossings 1, all of them: a way over a crossing that isn't told is counted as such, and is no way round" + End(f, r, null));
        }

        /// <summary>A search that runs out of time tells nothing at all; nothing else ever does.</summary>
        private static void InTime()
        {
            var rnd = new Random(20270104);
            double[] at = Enumerable.Range(0, 12).Select(i => -440.0 + 80 * i).ToArray();
            var rocks = Enumerable.Range(0, 150).Select(_ => (rnd.Next(2) == 0 ? 30.0 + rnd.Next(400) : 560.0 + rnd.Next(400), (double)rnd.Next(-470, 470), 4.0 + rnd.Next(30), 4.0 + rnd.Next(30))).ToArray();
            Func<double, double, bool> river = River(470, 510, at.Select(v => (v, 9.0)).ToArray());
            // the rocks are laid out once: each point asks only those of its own row
            var rows = Enumerable.Range(-60, 121).ToDictionary(k => k, k => rocks.Where(q => Math.Abs(q.Item2 - 10 * k) <= q.Item4 / 2 + 11).ToArray());
            bool Open(double u, double v) => river(u, v) && !(rows.TryGetValue((int)Math.Round(v / 10), out var near) && near.Any(q => Math.Abs(u - q.Item1) < q.Item3 / 2 && Math.Abs(v - q.Item2) < q.Item4 / 2));
            Field Large(double seconds) => new Field { Length = 980, Half = 490, Turn = 17, Most = 20, Start = new[] { 60.0, 5 }, Open = Open, Seconds = seconds };
            Field f = Large(10);
            FieldCrossings r = f.Find(out string threw);
            Check(threw == null && r?.Told != null, "battle-picture.crossing-time: a field of a kilometre each way with twelve bridges and a hundred and fifty rocks is measured within the ten seconds a message waits for it (" + (threw ?? (r == null ? "it ran out" : N(r.Took) + " s, " + r.Ways + " ways, " + (r.Told.Count + r.LeftOut) + " crossings")) + ")");
            if (r?.Told != null) Check(at.All(v => r.Told.Any(c => Math.Abs(f.Own(c.Narrow)[1] - v) < 4)) || r.LeftOut > 0, "battle-picture.crossing-time: and no bridge is missing (" + r.Told.Count + " told, " + r.LeftOut + " more)");
            f = Large(0.0001);
            r = f.Find(out threw);
            Check(threw == null && r == null, "battle-picture.crossing-late: half a search is never told: held to a ten-thousandth of a second it gives nothing at all (" + (threw ?? (r == null ? "null" : (r.Told?.Count ?? 0) + " told")) + ")");
            var small = new Field { Open = River(140, 170, (12, 9)) };
            FieldCrossings free = small.Find(out _);
            small.Seconds = 60;
            FieldCrossings limited = small.Find(out _);
            Check(free?.Told?.Count == 1 && limited?.Told?.Count == 1 && free.Told[0].Width == limited.Told[0].Width && free.Told[0].Length == limited.Told[0].Length, "contract battle-crossings 1: a limit that isn't reached changes nothing");
        }

        private static void NearAndFar()
        {
            foreach ((string what, double[] start, bool other) in new[]
            {
                ("the army stands on this side", new[] { 20.0, 0 }, false), ("it stands on the other side", new[] { 280.0, 40 }, true), ("its place lies in the river, 5 m from this bank", new[] { 145.0, 60 }, false), ("in the river, 5 m from the other bank", new[] { 170.0, 60 }, true),
                ("outside the field, behind the other side", new[] { 330.0, 0 }, true), ("on a rock of 40 m on this side", new[] { 72.0, -75 }, false)
            })
                foreach (double turn in new[] { 0.0, 130 })
                {
                    var f = new Field { Turn = turn, Start = start, Ahead = new[] { other ? -1.0 : 1, 0 }, Open = Without(River(140, 175, (-20, 9)), (72, -75, 40, 40)) };
                    FieldCrossings r = Look(f, what);
                    string wrong = Differs(f, r, other ? Way.Of(175, 140, (-20, 9)) : Way.Of(140, 175, (-20, 9)));
                    Check(wrong == null, "battle-picture.crossing-place: " + what + ", turned by " + turn + ": the near end is the one on its side" + End(f, r, wrong));
                }
            // on foot, not as the crow flies: the gap's far side lies right over the river, and its near one behind the bridge
            {
                var f = new Field { Start = new[] { 100.0, -60 }, Open = (u, v) => River(120, 150, (110, 9))(u, v) && !(u >= 150 && Math.Abs(v) < 20 && Math.Abs(u - 175) > 6) };
                FieldCrossings r = Look(f, "a gap behind the river");
                FieldCrossing gap = r.Told.FirstOrDefault(c => Math.Abs(f.Own(c.Narrow)[1]) < 25);
                string wrong = Wrong(f, gap, new Way { Near = new[] { 175.0, 20 }, Far = new[] { 175.0, -20 }, Wide = 12, Long = 40 });
                Check(r.Told.Count == 2 && wrong == null, "contract battle-crossings 1: near is the end with fewer metres on foot, not as the crow flies" + End(f, r, wrong));
            }
        }

        /// <summary>Four strips of land, and a bridge only between the two in the middle: from the first and the last nobody gets to it on foot.</summary>
        private static void NearWhenNobodyGetsThere()
        {
            foreach ((string what, double[] start, double near, double far) in new[] { ("from the first strip", new[] { 40.0, 60 }, 170.0, 200.0), ("from the last one", new[] { 360.0, 60 }, 200.0, 170.0), ("from the first, far to the side", new[] { 30.0, -140 }, 170.0, 200.0) })
                foreach (double turn in new[] { 0.0, 75, 190 })
                {
                    var f = new Field { Length = 400, Turn = turn, Start = start, Ahead = new[] { near < far ? 1.0 : -1, 0 }, Open = (u, v) => River(80, 100)(u, v) && River(170, 200, (-20, 9))(u, v) && River(280, 300)(u, v) };
                    FieldCrossings r = Look(f, "a bridge nobody gets to, " + what);
                    string wrong = Differs(f, r, Way.Of(near, far, (-20, 9)));
                    Check(wrong == null && r.CutOff, "contract battle-crossings 1, near and far: neither end can be reached on foot, " + what + ", turned by " + turn + ": near is the one closer to the start in a straight line" + End(f, r, wrong));
                }
        }

        private static void CutOff()
        {
            foreach ((double side, bool cut) in new[] { (50.0, false), (62, false), (78, true), (110, true) })
            {
                // a corner of the field behind water: a twentieth of the 90,000 m2 is a square of 67 m
                var f = new Field { Turn = 25, Open = (u, v) => !(u > 300 - side - 12 && v > 150 - side - 12 && (u < 300 - side || v < 150 - side)) };
                FieldCrossings r = Look(f, "a corner of " + side + " m behind water");
                Check(r.CutOff == cut && r.Told.Count == 0, "contract battle-crossings 1: a corner of " + side + " by " + side + " m that can't be reached, of a field of 300 by 300 m: " + (cut ? "more" : "less") + " than a twentieth, so it is " + (cut ? "" : "not ") + "told" + End(f, r, null));
            }
            // a bridge, and behind it more ground that nobody reaches
            var g = new Field { Open = (u, v) => River(100, 130, (12, 9))(u, v) && River(200, 230)(u, v) };
            FieldCrossings s = Look(g, "a bridge, and a river without one behind it");
            string wrong = Differs(g, s, Way.Of(100, 130, (12, 9)));
            Check(wrong == null && s.CutOff, "contract battle-crossings 1: a bridge, and behind it a river without one: the crossing is found, and that part can't be reached" + End(g, s, wrong));
        }

        /// <summary>Rivers, bridges and rocks as chance lays them, each known to the metre.</summary>
        private static void ByChance()
        {
            var rnd = new Random(20270101);
            var wrong = new List<string>();
            int bridges = 0, worst = 0;
            double off = 0;
            const int many = 90;
            for (int i = 0; i < many; i++)
            {
                double u0 = 90 + rnd.Next(40), length = 32 + rnd.Next(40), bend = rnd.Next(3) * 8, phase = rnd.NextDouble() * 6;
                var at = new List<(double at, double wide)>();
                for (double v = -120 + rnd.Next(60); v < 115 && at.Count < 4; v += 60 + rnd.Next(60)) at.Add((v, 4 + 32 * rnd.NextDouble()));
                // a river that winds: both banks move by the same metres, so along a bridge nothing changes
                double Bank(double v) => bend * Math.Sin(v / 45 + phase);
                double[] shift = at.Select(b => Bank(b.at)).ToArray();
                double Moved(double v) { int k = at.FindIndex(b => Math.Abs(v - b.at) <= b.wide / 2 + 12); return k >= 0 ? shift[k] : Bank(v); }
                // no rock touches another or the edge, so each stays a single one
                var rocks = new List<(double u, double v, double du, double dv)>();
                for (int k = rnd.Next(9); k > 0; k--)
                {
                    (double u, double v, double du, double dv) one = (rnd.Next(2) == 0 ? 18 + rnd.Next(40) : 245 + rnd.Next(38), rnd.Next(-125, 126), 4 + rnd.Next(15), 4 + rnd.Next(15));
                    if (rocks.All(o => Math.Abs(o.u - one.u) > (o.du + one.du) / 2 + 4 || Math.Abs(o.v - one.v) > (o.dv + one.dv) / 2 + 4)) rocks.Add(one);
                }
                Func<double, double, bool> river = River(u0, u0 + length, at.ToArray());
                (double, double, double, double)[] laid = rocks.ToArray();
                double start = rnd.Next(-90, 90) + 0.37;
                var f = new Field { Turn = rnd.Next(360), Start = new[] { 25.0, start }, Open = Without((u, v) => river(u - Moved(v), v), laid) };
                FieldCrossings r = Look(f, "field " + i + " by chance");
                var ways = at.Select((b, k) => (b, k)).OrderBy(x => Math.Abs(x.b.at - start)).Select(x => { Way w = Way.Of(u0 + shift[x.k], u0 + length + shift[x.k], x.b); w.Ends = 5; return w; }).ToArray();
                bridges += ways.Length;
                // two that lie as far from the line, to the metre or two, may change places
                string d = Differs(f, r, ways);
                for (int k = 0; d != null && k + 1 < ways.Length; k++)
                    if (Math.Abs(Math.Abs(ways[k].Near[1] - start) - Math.Abs(ways[k + 1].Near[1] - start)) < 4) { var swapped = ways.ToArray(); swapped[k] = ways[k + 1]; swapped[k + 1] = ways[k]; d = Differs(f, r, swapped); }
                if (d == null) for (int k = 0; k < ways.Length; k++) off = Math.Max(off, Math.Abs(r.Told[k].Width - ways.OrderBy(w => Math.Abs(w.Near[1] - f.Own(r.Told[k].Narrow)[1])).First().Wide));
                if (d == null && !(r.Told.All(c => c.Others.Count == ways.Length - 1 && c.Round == null) && !r.CutOff)) d = "the others, the way round or what is cut off";
                if (d != null) { wrong.Add("field " + i + ", turned by " + f.Turn + ": " + d + "; found: " + Say(f, r)); worst++; }
            }
            Check(wrong.Count == 0, "battle-picture.crossing-measured: " + many + " fields by chance with " + bridges + " bridges over rivers that wind, 4 to 36 m wide, and rocks around: each is found where it lies, as wide as it is (off by " + N(off) + " m at most; wrong in " + worst + (worst == 0 ? "" : ", first: " + wrong[0]) + ")");
        }

        // ---------------------------------------------------------------- what is told of them

        /// <summary>
        /// A map of 320 by 320 m, written as the game has it, whose ground rises evenly from west to east. Its reader stands at [60, 160] and looks east: what lies at x, y on the map lies
        /// x - 60 m ahead and 160 - y m beside.
        /// </summary>
        private static JObject Land(Func<double, double, bool> walk, Func<double, double, double> floor = null)
        {
            string folder = New("field");
            new SpotChecks.Land { Height = (x, y) => Rise(x), Walk = walk, Floor = floor }.Write(folder);
            JObject g = Ground(folder);
            foreach (JArray p in g["points"]) p[2] = Rise((double)p[0]);
            return g;
        }
        private static double Rise(double x) => x * 0.02;

        /// <summary>A river 32 m wide across the map, from x = 160 to 192, with bridges of 8 m, each named by its lower side; from: where the river begins, for one that ends in the field.</summary>
        private static Func<double, double, bool> Over(double from, params double[] bridges) => (x, y) => x < 160 || x > 192 || y < from || bridges.Any(b => y > b && y < b + 8);
        /// <summary>Where such a bridge lies beside the reader.</summary>
        private static int Aside(double bridge) => (int)(160 - (bridge + 4));

        private static string Ask(Talking t, string side, int n, JObject ground) => t.Ask(side == "enemy" ? Wake(n, n == 1 ? "field" : "fight", ground) : Mine(n, ground));
        private const string Written = "crossings.json";
        private static JArray Handed(Talking t) => File.Exists(Path.Combine(t.Folder, Written)) ? Js.Parse(Js.ReadText(Path.Combine(t.Folder, Written)) ?? "")?["crossings"] as JArray : null;

        /// <summary>The first message of a battle over this ground, and what the game was handed with it.</summary>
        private static string First(string side, JObject ground, out JArray file, string settings = null)
        {
            using var t = new Talking(side);
            Set(t, settings);
            string m = Ask(t, side, 1, ground);
            file = Handed(t);
            return m;
        }
        private static void Set(Talking t, string settings)
        {
            if (settings == null) return;
            File.AppendAllText(Path.Combine(t.Dir, Settings.FileName), settings + "\n");
            t.Start();
        }

        private const string Heading = "Crossings, narrow ways with ground nobody can cross on both sides:", None = "Crossings: none.", Unreached = "Part of the field can't be reached on foot from where you stood at the start.",
            Closing = "Whether one is a bridge or a ford isn't known. In an order \"crossing 1\" can stand as a place, and so can \"crossing 1, near end\" and \"crossing 1, far end\".",
            Only = "There is no other way to the ground beyond it.", RoundWords = @"There is (?:also )?a way round without a crossing, (\d+) m\.";

        /// <summary>The lines on them: all that stands in THE GROUND between the line on ground nobody can cross and the one on what isn't known.</summary>
        private static List<string> Said(string message)
        {
            string[] l = (Part(message, "THE GROUND") ?? "").Split('\n');
            int at = Array.FindIndex(l, x => x.StartsWith("Ground nobody can cross", StringComparison.Ordinal));
            return at < 0 ? new List<string>() : l.Skip(at + 1).TakeWhile(x => !x.StartsWith("Not known", StringComparison.Ordinal)).Select(x => x.Trim()).ToList();
        }
        private static string Short1(IEnumerable<string> lines) { string all = string.Join(" / ", lines); return all.Length == 0 ? "nothing" : all.Length <= 420 ? all : all.Substring(0, 420) + "..."; }

        private static readonly Regex RowWords = new Regex(@"^- (?<name>crossing \d+): near end \[(?<na>-?\d+), (?<nb>-?\d+)\], far end \[(?<fa>-?\d+), (?<fb>-?\d+)\], (?<long>\d+) m long, (?<wide>\d+) m wide at its narrowest: (?<line>\d+) m[ae]n abreast in a line, (?<wall>\d+) in a shield wall\. (?<tail>.+)$");
        private static int Int(Match m, string g) => int.Parse(m.Groups[g].Value, CultureInfo.InvariantCulture);

        /// <summary>What is wrong with the lines against bridges of this kind, the nearest first; null when nothing is. tail: what has to follow the numbers of each, as a pattern.</summary>
        private static string WrongWords(List<string> said, double[] bridges, string[] tails, string more, bool cut, JArray file)
        {
            if (said.Count == 0) return "nothing is said of them";
            if (said[0] != Heading) return "the first line isn't the heading";
            List<Match> rows = said.Skip(1).TakeWhile(l => l.StartsWith("- ", StringComparison.Ordinal)).Select(l => RowWords.Match(l)).ToList();
            if (rows.Count != bridges.Length) return rows.Count + " are told of " + bridges.Length;
            for (int i = 0; i < rows.Count; i++)
            {
                Match m = rows[i];
                string name = "crossing " + (i + 1);
                if (!m.Success) return name + " doesn't read as the contract has it";
                if (m.Groups["name"].Value != name) return "line " + (i + 1) + " is " + m.Groups["name"].Value;
                int beside = Aside(bridges[i]);
                if (Math.Abs(Int(m, "na") - 100) > 4 || Math.Abs(Int(m, "fa") - 132) > 4 || Math.Abs(Int(m, "nb") - beside) > 3 || Math.Abs(Int(m, "fb") - beside) > 3) return name + " lies from [100, " + beside + "] to [132, " + beside + "]";
                if (Math.Abs(Int(m, "long") - 32) > 5 || Math.Abs(Int(m, "wide") - 8) > 2) return name + " is 32 m long and 8 m wide";
                if (file != null)
                {
                    // the men abreast go by the width as it was measured; the file has it to a tenth
                    if (file.Count != rows.Count || file[i]?["width"] == null) return "the game's file has no width of " + name;
                    double w = (double)file[i]["width"];
                    bool Fits(int n, double each) => n == Math.Max(1, (int)((w - 0.051) / each)) || n == Math.Max(1, (int)((w + 0.051) / each));
                    if (!Fits(Int(m, "line"), 1.52) || !Fits(Int(m, "wall"), 0.76)) return name + " is " + N(w) + " m wide, and " + Int(m, "line") + " and " + Int(m, "wall") + " men don't stand abreast there";
                    if (Math.Abs(Int(m, "wide") - w) > 0.551) return name + ": told is another width than the game gets, " + N(w);
                }
                if (!Regex.IsMatch(m.Groups["tail"].Value, "^" + tails[i] + "$")) return name + " ends otherwise";
            }
            List<string> after = said.Skip(1 + rows.Count).ToList();
            if (after.Count(l => l == Closing) != 1) return "the line on how they can be named isn't there word for word, once";
            if (after.Count(l => l == Unreached) != (cut ? 1 : 0)) return cut ? "it isn't said that part of the field can't be reached" : "it is said that part of the field can't be reached";
            string[] others = after.Where(l => l != Closing && l != Unreached).ToArray();
            return others.SequenceEqual(more == null ? new string[0] : new[] { more }) ? null : "the lines after them: " + Short1(others);
        }

        private static string Tail(string others = null, string left = null, bool round = false)
        {
            string first = others == null ? left : left == null ? others + @"\." : "(?:" + others + left + "|" + others.Replace(" lead there too", "") + left + @",? lead there too)\.";
            return first == null ? round ? RoundWords : Regex.Escape(Only) : first + (round ? " " + RoundWords : "");
        }

        private static void TheWords(string side)
        {
            string m = First(side, Land(Over(0, 144)), out JArray file);
            string wrong = WrongWords(Said(m), new[] { 144.0 }, new[] { Tail() }, null, false, file);
            Check(wrong == null, "battle-picture.crossings-told: with the field it is told of the one bridge, where both ends lie in its own metres, how long and how wide it is, in the contract's words (" + (wrong == null ? "" : wrong + ": ") + Short1(Said(m)) + ")");
            string known = Line(m, "THE GROUND", "^Not known:");
            Check(known != null && Regex.IsMatch(known, @"\bwater\b") && !Regex.IsMatch(known, "bridges|crossings"), "battle-picture.crossing-no-kind: water stays not known; bridges is no longer said there, and crossings isn't where they are known (" + known + ")");

            m = First(side, Land((x, y) => true), out file);
            Check(Said(m).SequenceEqual(new[] { None }), "battle-picture.crossing-only: where there is none it is told that, and nothing else (" + Short1(Said(m)) + ")");
            m = First(side, Land(Over(0)), out file);
            Check(Said(m).SequenceEqual(new[] { None + " " + Unreached }), "contract battle-crossings 3: a river without a bridge: none, and that part of the field can't be reached (" + Short1(Said(m)) + ")");
            m = First(side, Land((x, y) => Over(0, 144)(x, y) && (x < 240 || x > 260)), out file);
            wrong = WrongWords(Said(m), new[] { 144.0 }, new[] { Tail() }, null, true, file);
            Check(wrong == null, "contract battle-crossings 3: a bridge, and behind it a river without one: both are told, the second on a line of its own (" + (wrong == null ? "" : wrong + ": ") + Short1(Said(m)) + ")");
            // a footbridge: one man abreast at the least
            m = First(side, Land((x, y) => x < 160 || x > 192 || y > 148 && y < 152), out file);
            Match foot = Said(m).Select(l => RowWords.Match(l)).FirstOrDefault(x => x.Success);
            Check(foot != null && Int(foot, "line") >= 1 && Int(foot, "line") <= 3 && Int(foot, "wall") >= 3 && Int(foot, "wall") <= 6, "battle-picture.crossing-abreast: over a bridge of 4 m two go abreast in a line and five in a shield wall, or what the measured width gives (" + Short1(Said(m)) + ")");
        }

        private static void WhatFollows(string side)
        {
            void Scene(string what, double from, double[] bridges, string[] tails, string more = null, string settings = null)
            {
                string m = First(side, Land(Over(from, bridges)), out JArray file, settings);
                double[] told = bridges.OrderBy(b => Math.Abs(Aside(b))).Take(tails.Length).ToArray();
                string wrong = WrongWords(Said(m), told, tails, more, false, file);
                Check(wrong == null, "battle-picture.crossing-only: " + what + " (" + (wrong == null ? "" : wrong + ": ") + Short1(Said(m)) + ")");
            }
            Scene("two bridges: each is told to lead where the other does", 0, new[] { 144.0, 232 }, new[] { Tail("Crossing 2 leads there too"), Tail("Crossing 1 leads there too") });
            Scene("three: each has the two others", 0, new[] { 144.0, 232, 60 }, new[] { Tail("Crossings 2 and 3 lead there too"), Tail("Crossings 1 and 3 lead there too"), Tail("Crossings 1 and 2 lead there too") });
            Scene("four: each has the three others", 0, new[] { 144.0, 224, 64, 272 }, new[] { Tail("Crossings 2, 3,? and 4 lead there too"), Tail("Crossings 1, 3,? and 4 lead there too"), Tail("Crossings 1, 2,? and 4 lead there too"), Tail("Crossings 1, 2,? and 3 lead there too") });

            string[] five = Enumerable.Range(1, 5).Select(i => { int[] o = Enumerable.Range(1, 5).Where(k => k != i).ToArray(); return "Crossings " + o[0] + ", " + o[1] + ", " + o[2] + ",? and " + o[3] + " lead there too"; }).ToArray();
            double[] seven = { 24, 64, 104, 144, 184, 224, 264 };
            Scene("seven: the five nearest to the line straight ahead are told, and two are counted", 0, seven, five.Select(o => Tail(o, ", and 2 more that aren't told here")).ToArray(), "2 more crossings lie farther to the side.");
            Scene("six: one is counted", 0, seven.Skip(1).ToArray(), five.Select(o => Tail(o, ", and 1 more that (isn't|aren't) told here")).ToArray(), "1 more crossing lies farther to the side.");
            Scene("three, and only one may be told", 0, new[] { 144.0, 232, 60 }, new[] { Tail(null, @"2 crossings that aren't told here lead there too\.") }, "2 more crossings lie farther to the side.", "crossings_most = 1");

            // the river begins at y = 100 of 320: below that one walks round it
            Scene("a river that ends in the field: the way round is told beside the numbers", 100, new[] { 232.0 }, new[] { Tail(round: true) });
            Scene("two bridges over such a river: the other one first, then the way round", 100, new[] { 184.0, 264 }, new[] { Tail("Crossing 2 leads there too", null, true), Tail("Crossing 1 leads there too", null, true) });
            string w = Said(First(side, Land(Over(100, 232)), out _)).Select(l => Regex.Match(l, RoundWords)).FirstOrDefault(x => x.Success)?.Groups[1].Value;
            // 236 - 100 to the river's end, over its 32 m, and back
            Check(w != null && double.Parse(w, CultureInfo.InvariantCulture) is double d && d > 290 && d < 345, "contract battle-crossings 3: and it is as long as it is on foot, about 304 m (" + (w ?? "not told") + ")");
        }

        private static void NotKnown(string side)
        {
            void Scene(string what, JObject ground)
            {
                string m = First(side, ground, out JArray file), known = Line(m, "THE GROUND", "^Not known:");
                Check(m != "no message" && known != null && Regex.IsMatch(known, @"\bcrossings\b") && Regex.IsMatch(known, @"\bwater\b") && !known.Contains("bridges"), "battle-picture.crossing-room: " + what + ": the message goes out, and crossings stand under what isn't known (" + (known ?? Short(m)) + ")");
                Check(!m.Contains("Crossings") && !m.Contains(Closing) && file == null, "contract battle-crossings 2: " + what + ": nothing else is said of them, also not that there are none, and the game gets no file (" + (file == null ? "no file" : file.ToString(Newtonsoft.Json.Formatting.None)) + ")");
            }
            Scene("a field without a map's files", Ground(null));
            JObject noWalk = Land(Over(0, 144));
            File.Delete(Path.Combine((string)noWalk["folder"], "navmesh.bin"));
            Scene("a map without walking ground", noWalk);
            JObject broken = Land(Over(0, 144));
            File.WriteAllBytes(Path.Combine((string)broken["folder"], "navmesh.bin"), new byte[] { 1, 2, 3, 4, 5, 6, 7 });
            Scene("walking ground that can't be read", broken);

            // in a storm none of it is said, whatever lies before the castle
            JObject ground = Land(Over(0, 144));
            ground["siege"] = true;
            using var t = new Talking(side);
            JObject w = side == "enemy" ? Wake(1, "fight", ground) : Mine(1, ground);
            w["about"]["siege"] = true; w["about"]["kind"] = "siege";
            string s = t.Ask(w);
            Check(s != "no message" && !Regex.IsMatch(s, @"\bcrossings?\b", RegexOptions.IgnoreCase) && Handed(t) == null, "contract battle-crossings 3: in a storm nothing is said of them, not even that they aren't known (" + (Line(s, null, "(?i)crossing") ?? "not a word") + ")");
        }

        private static void Once(string side)
        {
            JObject ground = Land(Over(0, 144, 232));
            using var t = new Talking(side);
            string path = Path.Combine(t.Folder, Written);
            var there = new List<bool>();
            t.Reply = _ => { there.Add(File.Exists(path)); return null; };
            int n = 1;
            if (side == "enemy")
            {
                string opening = t.Ask(Wake(n++, "opening", null));
                Check(!Regex.IsMatch(opening, "crossing", RegexOptions.IgnoreCase) && there.SequenceEqual(new[] { false }), "battle-picture.crossing-room: as the battle opens the ground isn't there yet: nothing is said, and nothing is written");
            }
            there.Clear();
            string first = t.Ask(side == "enemy" ? Wake(n++, "field", ground) : Mine(n++, ground));
            Check(Said(first).Count > 3 && there.SequenceEqual(new[] { true }), "battle-picture.crossing-room: the game's file is written before the message that tells of them goes out (" + (there.Count == 0 ? "no message" : there[0] ? "it was there" : "it wasn't there yet") + ")");
            if (!File.Exists(path)) return;
            string text = File.ReadAllText(path);
            File.SetLastWriteTimeUtc(path, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
            JObject Later(int k) { JObject w = side == "enemy" ? Event(k) : Mine(k, null); return w; }
            string second = t.Ask(Later(n++));
            Check(!second.Contains(Heading) && !second.Contains(None), "contract battle-crossings 3: a message without the ground doesn't tell them again");
            // the conversation grows too long and begins anew: all that is known is told again, and nothing is measured or written anew
            t.Tokens = 190000;
            t.Ask(Later(n++));
            t.Tokens = 5000;
            string anew = t.Ask(Later(n++));
            Check(Said(anew).SequenceEqual(Said(first)), "battle-picture.crossings-told: a conversation that begins anew is told the same of them, with its whole picture (" + Short1(Said(anew)) + ")");
            t.Ask(side == "enemy" ? Wake(n++, "fight", ground) : Mine(n++, ground));
            Check(File.GetLastWriteTimeUtc(path).Year == 2026 && File.GetLastWriteTimeUtc(path).Month == 1 && File.ReadAllText(path) == text, "contract battle-crossings 2: the file is written once for a battle");

            // the next battle has its own
            t.Battle = "20260101-120000";
            string next = t.Ask(side == "enemy" ? Wake(1, "field", Land(Over(0, 64))) : Mine(1, Land(Over(0, 64))));
            JArray file = Handed(t);
            string wrong = WrongWords(Said(next), new[] { 64.0 }, new[] { Tail() }, null, false, file);
            Check(wrong == null, "battle-picture.crossing-room: the next battle is measured anew (" + (wrong == null ? "" : wrong + ": ") + Short1(Said(next)) + ")");
        }

        private const string NotYet = "Crossings, narrow ways with ground nobody can cross on both sides: not known yet. They are still being looked for, and the first message after they are found tells them.", Since = "CROSSINGS FOUND SINCE";

        /// <summary>A field of 1.6 km each way, full of rocks, over which a river runs with six bridges: its search takes longer than the second a message waits for it here.</summary>
        private static JObject Huge()
        {
            const int side = 1600;
            const double river = 800;
            double[] bridges = { 160, 440, 720, 1000, 1240, 1480 };
            var rnd = new Random(20270105);
            var rocks = new HashSet<(int, int)>();
            for (int i = 0; i < 2600; i++) { int x = rnd.Next(side / 20), y = rnd.Next(side / 20); if (Math.Abs(x * 20 + 10 - river) > 90 && (x > 8 || Math.Abs(y * 20 - 160) > 120)) rocks.Add((x, y)); }
            string folder = New("field");
            new SpotChecks.Land { Side = side, Height = (x, y) => x * 0.005, Walk = (x, y) => (Math.Abs(x - river) > 20 || bridges.Any(b => Math.Abs(y - b - 4) < 4)) && !(rocks.Contains(((int)(x / 20), (int)(y / 20))) && x % 20 < 12 && y % 20 < 12) }.Write(folder);
            JObject g = Ground(folder);
            g["edge"] = new JArray(10.0, 10.0, side - 10.0, 10.0, side - 10.0, side - 10.0, 10.0, side - 10.0);
            foreach (JArray p in g["points"]) p[2] = (double)p[0] * 0.005;
            return g;
        }

        /// <summary>
        /// The message goes out after its second and says that they are still being looked for; the search goes on, the game gets its file as soon as it is over, and the next message that has the field tells them, once.
        /// </summary>
        private static void Late(string side, bool anew)
        {
            string who = side + (anew ? ", its program started anew" : "");
            JObject ground = Huge();
            using var t = new Talking(side);
            Set(t, "crossing_seconds = 1");
            bool file = true;
            t.Reply = _ => { file = Handed(t) != null; return null; };
            string first = Ask(t, side, 1, ground);
            t.Reply = null;
            // a computer on which even this is found within a second shows nothing here
            Check(!file && first != "no message", "this check's own field: when its first message goes out the search isn't over, " + who + " (" + (file ? "the game has its file already" : Short1(Said(first))) + ")");
            if (file) return;
            Check(Said(first).Count(l => l == NotYet) == 1 && !first.Contains("- crossing ") && !first.Contains(None) && !first.Contains(Since), "battle-picture.crossing-time: a message waits that long and no longer; it says that they are still being looked for, and nothing of none, " + who + " (" + Short1(Said(first)) + ")");
            string known = Line(first, "THE GROUND", "^Not known:");
            Check(known == null || !Regex.IsMatch(known, "crossings"), "contract battle-crossings 3: not known yet isn't the same as not known, " + who + " (" + known + ")");
            Check(Regex.IsMatch(LogOf(t), "the search for the crossings of " + Regex.Escape(t.Battle) + @" isn't over after 1 s \(crossing_seconds\)"), "contract battle-crossings 2: the log says so, " + who);
            if (anew) t.Start();
            int asked = t.Messages.Count;
            bool came = Comes(t, 120000);
            Check(came && Handed(t).Count >= 5 && t.Messages.Count == asked, "battle-picture.crossing-late: the search goes on, and as soon as it is over the game has its file, without a message, " + who + " (" + (came ? Handed(t).Count + " crossings" : "no file after two minutes") + ")");
            if (!came) return;
            string second = t.Ask(side == "enemy" ? Wake(2, "fight", ground) : Mine(2, ground)), part = Part(second, Since);
            string[] told = (part ?? "").Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith("- crossing ", StringComparison.Ordinal)).ToArray();
            Check(part != null && told.Length == Handed(t).Count && told.All(l => RowWords.IsMatch(l)) && part.Contains(Closing) && Times1(second, Since) == 1, "battle-picture.crossing-late: the next message tells them in a part of its own, with the same lines as ever, " + who + " (" + (part == null ? "no such part" : Short1(part.Split('\n'))) + ")");
            Check(!second.Contains(NotYet), "battle-picture.crossing-late: and no longer that they are being looked for, " + who);
            string third = t.Ask(side == "enemy" ? Event(3) : Mine(3, null)), fourth = t.Ask(side == "enemy" ? Wake(4, "fight", ground) : Mine(4, ground));
            Check(!third.Contains(Since) && !fourth.Contains(Since) && !third.Contains(NotYet) && !fourth.Contains(NotYet), "battle-picture.crossing-late: once, and no later message does it again, " + who);
        }
        private static int Times1(string text, string what) => Regex.Matches(text ?? "", Regex.Escape(what)).Count;

        private static JObject FieldFile(JObject ground) => new JObject { ["frame"] = Wake(1, "field", null)["frame"].DeepClone(), ["ground"] = ground.DeepClone() };
        private static void LayField(Talking t, string text)
        {
            Directory.CreateDirectory(t.Folder);
            string to = Path.Combine(t.Folder, "field.json");
            File.WriteAllText(to + ".tmp", text);
            File.Move(to + ".tmp", to, true);
        }
        private static bool Comes(Talking t, int ms)
        {
            var since = System.Diagnostics.Stopwatch.StartNew();
            while (since.ElapsedMilliseconds < ms) { t.Room.Step(); if (Handed(t) != null) return true; System.Threading.Thread.Sleep(5); }
            return Handed(t) != null;
        }
        private static string LogOf(Talking t) => string.Concat(Directory.GetFiles(t.Dir, "log*.txt", SearchOption.AllDirectories).Select(f => Js.ReadText(f) ?? ""));

        /// <summary>He is asked nothing while the battle loads. The game writes the field down for his room, and it measures the crossings then, before I have said a word.</summary>
        private static void WhileItLoads()
        {
            JObject ground = Land(Over(0, 144));
            using (var t = new Talking("lieutenant"))
            {
                t.Ask(Wake(1, "opening", null));
                int asked = t.Messages.Count;
                Check(!Comes(t, 700), "contract battle-crossings 2: as long as the game hasn't written the field down nothing is measured");
                LayField(t, FieldFile(ground).ToString());
                bool came = Comes(t, 20000);
                Check(came && Handed(t).Count == 1 && t.Messages.Count == asked, "battle-picture.crossing-room: both armies stand there and the game has written field.json: the crossings are measured and handed to the game, and nobody is asked for it (" + (came ? "there" : "not there") + ", " + (t.Messages.Count - asked) + " messages)");
                if (!came) return;
                string path = Path.Combine(t.Folder, Written);
                File.SetLastWriteTimeUtc(path, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
                string m = t.Ask(Mine(2, ground)), wrong = WrongWords(Said(m), new[] { 144.0 }, new[] { Tail() }, null, false, Handed(t));
                Check(wrong == null && File.GetLastWriteTimeUtc(path).Year == 2026 && File.GetLastWriteTimeUtc(path).Month == 1, "battle-picture.crossing-room: my first words bring what was measured then, and it isn't measured or written anew (" + (wrong == null ? "" : wrong + ": ") + Short1(Said(m)) + ")");
                string log = LogOf(t), line = log.Split('\n').FirstOrDefault(l => l.Contains("the crossings of "))?.Trim();
                Check(line != null && Regex.IsMatch(line, "the crossings of " + Regex.Escape(t.Battle) + @": crossing 1, \d+ m long, \d+ m wide at its narrowest; \d+ narrow ways? looked at in \d+(\.\d+)? s") && log.Split(new[] { "the crossings of " }, StringSplitOptions.None).Length == 2, "contract battle-crossings 2: the log has one line for it, in the contract's words (" + (line ?? "no such line") + ")");
            }
            // my words come while it measures: they wait for the end of it
            using (var t = new Talking("lieutenant"))
            {
                t.Ask(Wake(1, "opening", null));
                LayField(t, FieldFile(ground).ToString());
                string m = t.Ask(Mine(2, ground));
                Check(WrongWords(Said(m), new[] { 144.0 }, new[] { Tail() }, null, false, Handed(t)) == null, "contract battle-crossings 2: words that come while it measures wait for the end of it, and have the crossings (" + Short1(Said(m)) + ")");
            }
            // a file that can't be read, one of a field without a map, and one of a storm
            using (var t = new Talking("lieutenant"))
            {
                t.Ask(Wake(1, "opening", null));
                LayField(t, "{\"frame\": {\"x\": ");
                string m = t.Ask(Mine(2, ground));
                Check(WrongWords(Said(m), new[] { 144.0 }, new[] { Tail() }, null, false, Handed(t)) == null, "contract battle-crossings 2: field.json can't be read: they are measured with the first message that has the ground (" + Short1(Said(m)) + ")");
            }
            using (var t = new Talking("lieutenant"))
            {
                t.Ask(Wake(1, "opening", null));
                LayField(t, FieldFile(Ground(null)).ToString());
                Check(!Comes(t, 1500), "contract battle-crossings 2: a field without a map's files: nothing is known, and the game gets no file");
            }
        }

        /// <summary>The ground is read as the map itself is: what the message names as shut can't be walked on, a bridge too.</summary>
        private static void ShutGround()
        {
            JObject Bridge(params int[] shut)
            {
                var g = new SpotChecks.Mesh();
                foreach ((double x0, double x1) in new[] { (10.0, 160.0), (192.0, 310.0) }) foreach ((double y0, double y1) in new[] { (10.0, 144.0), (144.0, 152.0), (152.0, 310.0) }) g.Quad(x0, y0, x1, y1, Rise(x0), Rise(x1));
                g.Quad(160, 144, 192, 152, Rise(160), Rise(192), 7);
                string folder = New("field");
                new SpotChecks.Land { Height = (x, y) => Rise(x), Ground = g }.Write(folder);
                JObject ground = Ground(folder);
                foreach (JArray p in ground["points"]) p[2] = Rise((double)p[0]);
                ground["closed"] = new JArray(shut.Cast<object>().ToArray());
                return ground;
            }
            string open = First("enemy", Bridge(), out JArray file), shut = First("enemy", Bridge(7), out JArray none);
            Check(WrongWords(Said(open), new[] { 144.0 }, new[] { Tail() }, null, false, file) == null, "this check's own map: a bridge of a group of its own, open: one crossing (" + Short1(Said(open)) + ")");
            Check(Said(shut).SequenceEqual(new[] { None + " " + Unreached }) && none?.Count == 0, "contract battle-crossings 2: the same bridge, its ground named as shut: no crossing, and the other bank can't be reached (" + Short1(Said(shut)) + ")");
        }

        private static void ForTheGame()
        {
            // the bridge's floor lies 6 m high, over ground of 3 to 4 m, with a ramp at either end
            double Deck(double x, double y) => x >= 164 && x <= 188 && y >= 144 && y <= 152 ? 6 : Rise(x);
            string m = First("enemy", Land(Over(0, 144, 232), Deck), out JArray file);
            JObject one = file?.OfType<JObject>().FirstOrDefault();
            string got = file == null ? "no file" : file.ToString(Newtonsoft.Json.Formatting.None);
            double[] P(string name) => (one?[name] as JArray)?.Select(v => (double)v).ToArray() ?? new double[0];
            bool At(string name, double x, double y, double low, double high) { double[] p = P(name); return p.Length == 3 && Math.Abs(p[0] - x) <= 4 && Math.Abs(p[1] - y) <= 3 && p[2] >= low && p[2] <= high; }
            Check(file?.Count == 2 && Js.Str(file[0]["name"]) == "crossing 1" && Js.Str(file[1]["name"]) == "crossing 2", "contract battle-crossings 2: the game's file has those that are told, by the same names and in the same order (" + got + ")");
            Check(At("near", 160, 148, 3, 6.1) && At("far", 192, 148, 3, 6.1) && At("middle", 176, 148, 5.8, 6.2), "contract battle-crossings 2: both ends and the middle on the map, each with the height at which men stand there: on the bridge's floor, not on the ground under it (" + (one == null ? got : Dot3(P("near")) + " " + Dot3(P("middle")) + " " + Dot3(P("far"))) + ")");
            double[] a = P("ahead");
            Check(a.Length == 2 && a[0] > 0.98 && Math.Abs(a[1]) < 0.2 && Math.Abs(a[0] * a[0] + a[1] * a[1] - 1) < 0.05, "contract battle-crossings 2: the direction from the near end to the far one (" + string.Join(", ", a.Select(N)) + ")");
            Match row = Said(m).Select(l => RowWords.Match(l)).FirstOrDefault(x => x.Success);
            string[] lines = (one?["lines"] as JArray)?.Select(Js.Str).ToArray() ?? new string[0];
            Check(row != null && lines.SequenceEqual(new[] { row.Groups["long"].Value + " m long, " + row.Groups["wide"].Value + " m wide at its narrowest", row.Groups["line"].Value + " men abreast in a line, " + row.Groups["wall"].Value + " in a shield wall" }),
                "contract battle-crossings 2: and its two lines, with the numbers of the message (" + string.Join(" / ", lines) + ")");

            First("enemy", Land((x, y) => true), out file);
            Check(file != null && file.Count == 0, "contract battle-crossings 2: where there are none the game gets an empty list, for then it is known (" + (file == null ? "no file" : file.ToString(Newtonsoft.Json.Formatting.None)) + ")");
        }
        private static string Dot3(double[] p) => "[" + string.Join(", ", p.Select(N)) + "]";

        private static void TheSettings()
        {
            foreach ((string whose, Settings fresh) in new[] { ("the enemy's", new Settings()), ("my lieutenant's", Role.For("lieutenant").Fresh()) })
            {
                string text = fresh.Text();
                string[] missing = new[] { "crossing_narrow = 40", "crossing_rocks = 30", "crossing_detour = 150", "crossings_most = 5", "crossing_seconds = 10" }.Where(s => !Regex.IsMatch(text, "(?m)^" + s.Replace(" = ", @"\s*=\s*") + @"(?![\d.])")).ToArray();
                Check(missing.Length == 0, "contract battle-crossings 2: " + whose + " settings have the five numbers, as the entries give them (missing: " + Words(missing) + ")");
            }
            foreach (string side in new[] { "enemy", "lieutenant" })
            {
                int Told(Func<double, double, bool> walk, string settings) => Said(First(side, Land(walk), out _, settings)).Count(l => l.StartsWith("- crossing ", StringComparison.Ordinal));
                int narrow = Told(Over(0, 144), "crossing_narrow = 6"), most = Told(Over(0, 24, 104, 184, 264), "crossings_most = 2"), round = Told(Over(100, 232), "crossing_detour = 500");
                Check(narrow == 0, "battle-picture.crossing-narrow: with 6 m as the most a bridge of 8 m is none, " + side + " (" + narrow + " told)");
                Check(most == 2, "battle-picture.crossings-most: with two as the most two of four are told, " + side + " (" + most + ")");
                Check(round == 0, "battle-picture.crossing-detour: with 500 m as the detour a bridge one can walk round in 300 is none, " + side + " (" + round + ")");
                // two rocks of 24 m with 8 m between them
                bool Gap(double x, double y) => !(x > 160 && x < 184 && y > 120 && y < 176 && !(y > 144 && y < 152));
                int few = Told(Gap, "crossing_detour = 0"), rocks = Told(Gap, "crossing_detour = 0\ncrossing_rocks = 10");
                Check(few == 0 && rocks == 1, "battle-picture.crossing-rocks: the gap between two rocks of 24 m is a crossing only where a piece of 10 m is enough, " + side + " (" + few + " with 30 m, " + rocks + " with 10)");
            }
        }

        // ---------------------------------------------------------------- the picture

        /// <summary>A close look at one formation shows only the crossings of which something lies in it, each where it can be seen.</summary>
        private static void DrawnInPart()
        {
            foreach (double degrees in new[] { 0.0, 140 })
            {
                var f = new PictureChecks.Frame(400, 300, degrees);
                JObject wake = PictureChecks.Wake(f, "fight"), fight = PictureChecks.Fight(f);
                FieldMap map = PictureChecks.Map(f);
                var men = Enumerable.Range(0, 60).Select(i => { double[] p = f.Map(-30 - i / 20 * 2, 41 + i % 20 * 3); return new[] { p[0], p[1], degrees * Math.PI / 180, 0.0 }; }).Cast<double[]>().ToList();
                Picture bare = BattlePictures.Formation(wake, fight, "archers", men, map, 1008);
                if (bare == null) { Check(false, "this check's own formation is drawn, " + f); continue; }
                // what ground the picture shows, in the army's own metres
                double wide = bare.Side * bare.MetresPerPoint, a0 = bare.ToPicture(0, 0)[1] * bare.MetresPerPoint - wide / 2, b0 = wide / 2 - bare.ToPicture(0, 0)[0] * bare.MetresPerPoint;
                FieldCrossing Way(int n, double a1, double b1, double a2, double b2) => new FieldCrossing
                {
                    Name = "crossing " + n, Near = f.Map(a1, b1), Far = f.Map(a2, b2), Middle = f.Map((a1 + a2) / 2, (b1 + b2) / 2), Narrow = f.Map((a1 + a2) / 2, (b1 + b2) / 2), Length = Math.Sqrt((a1 - a2) * (a1 - a2) + (b1 - b2) * (b1 - b2)), Width = 8, Others = new List<string>(),
                    Path = Enumerable.Range(0, 41).Select(i => { double[] p = f.Map(a1 + (a2 - a1) * i / 40, b1 + (b2 - b1) * i / 40); return new[] { p[0], p[1], 4.0 }; }).ToList()
                };
                double h = wide / 2;
                FieldCrossing whole = Way(1, a0 + 0.5 * h, b0 - 0.2 * h, a0 + 0.8 * h, b0 - 0.2 * h), far = Way(2, a0 + 4 * h, b0, a0 + 5 * h, b0), part = Way(3, a0 - 0.5 * h, b0 + 0.6 * h, a0 - 0.5 * h, b0 + 2.6 * h);
                Picture p3 = BattlePictures.Formation(wake, fight, "archers", men, map, 1008, new FieldCrossings { Told = new List<FieldCrossing> { whole, far, part } });
                PictureMark[] marks = p3.Marks.Where(m => m.Kind == "crossing").ToArray();
                string all = Words(marks.Select(m => m.Name + " at " + N(m.X) + ", " + N(m.Y)));
                Check(Math.Abs(p3.MetresPerPoint - bare.MetresPerPoint) < 0.001 && marks.Select(m => m.Name).SequenceEqual(new[] { "crossing 1", "crossing 3" }), "battle-picture.crossing-drawn: a close look has the crossing that lies in it and the one of which a part does, and not the one far off, " + f + " (" + all + ")");
                if (marks.Length != 2) continue;
                double[] one = p3.ToPicture(a0 + 0.65 * h, b0 - 0.2 * h);
                Check(Math.Abs(marks[0].X - one[0]) <= 3 && Math.Abs(marks[0].Y - one[1]) <= 3, "contract battle-crossings 3: the one that lies in it is marked at its middle, " + f + " (" + all + ")");
                // of the other the middle lies outside: the point of its path in the picture that is nearest to it
                double[] edge = p3.ToPicture(a0 - 0.5 * h, b0 + h);
                double step = 2 * h / 40 / p3.MetresPerPoint;
                Check(marks[1].X <= p3.Side && marks[1].X >= edge[0] - step - 3 && Math.Abs(marks[1].Y - edge[1]) <= 3, "contract battle-crossings 3: the other one, whose middle lies outside, where its path leaves the picture, " + f + " (" + all + "; the picture is " + p3.Side + " points wide)");
            }
        }

        private static void Drawn()
        {
            foreach (double degrees in new[] { 0.0, 200 })
            {
                var f = new PictureChecks.Frame(400, 300, degrees);
                // a river from 100 to 180 m ahead. The map is read in steps of 5 m, and its ground shows neither of the two bridges: only what was measured does
                FieldMap map = PictureChecks.Map(f, null, (ahead, beside) => ahead > 100 && ahead < 180 ? (byte)0 : (byte)1);
                FieldCrossing Bridge(int n, double beside, double wide) => new FieldCrossing
                {
                    Name = "crossing " + n, Near = f.Map(100, beside), Far = f.Map(180, beside), Middle = f.Map(140, beside), Narrow = f.Map(140, beside), Length = 80, Width = wide, Others = new List<string> { "crossing " + (3 - n) },
                    Path = Enumerable.Range(0, 21).Select(i => { double[] p = f.Map(100 + 4 * i, beside); return new[] { p[0], p[1], wide / 2 }; }).ToList()
                };
                var two = new FieldCrossings { Told = new List<FieldCrossing> { Bridge(1, 60, 30), Bridge(2, -150, 30) } };
                JObject wake = PictureChecks.Wake(f, "fight"), fight = PictureChecks.Fight(f);
                Picture with = BattlePictures.Field(wake, fight, map, 1008, crossings: two), without = BattlePictures.Field(wake, fight, map, 1008), none = BattlePictures.Field(wake, fight, map, 1008, crossings: new FieldCrossings { Told = new List<FieldCrossing>() });
                PictureMark[] marks = with.Marks.Where(m => m.Kind == "crossing").ToArray();
                bool Lies(PictureMark m, double ahead, double beside) { double[] p = with.ToPicture(ahead, beside); return Math.Abs(m.X - p[0]) <= 2.5 && Math.Abs(m.Y - p[1]) <= 2.5; }
                Check(marks.Length == 2 && marks[0].Name == "crossing 1" && marks[1].Name == "crossing 2" && marks.All(m => m.Text == m.Name), "battle-picture.crossing-drawn: each crossing told is marked on the picture with its name, " + f + " (" + Words(marks.Select(m => m.Name + " " + m.Text)) + ")");
                Check(marks.Length == 2 && Lies(marks[0], 140, 60) && Lies(marks[1], 140, -150), "contract battle-crossings 3: each mark stands at its middle, " + f + " (" + Words(marks.Select(m => N(m.X) + ", " + N(m.Y))) + ")");
                Check(!with.NotKnown.Contains("crossings") && !none.NotKnown.Contains("crossings") && with.NotKnown.Contains("water") && !with.NotKnown.Contains("bridges") && none.Marks.All(m => m.Kind != "crossing"), "battle-picture.not-known: where they are known, also that there are none, they don't stand among what isn't, " + f + " (" + Words(with.NotKnown) + ")");
                Check(without.NotKnown.Contains("crossings") && !without.NotKnown.Contains("bridges") && PictureChecks.Written(without, "crossings") && without.Marks.All(m => m.Kind != "crossing"), "battle-picture.not-known: where they aren't known the picture says so, and marks none, " + f + " (" + Words(without.NotKnown) + ")");

                // drawn over the hatching: one colour, and no lines run over it, at one of its ends at least, for its name may cover the other. Beside it nothing has changed
                PictureChecks.Pixels a = PictureChecks.Pixels.Of(with.Png), b = PictureChecks.Pixels.Of(without.Png);
                foreach ((string name, double beside) in new[] { ("crossing 1", 60.0), ("crossing 2", -150.0) })
                {
                    double One(PictureChecks.Pixels p) => Math.Max(p.Plain(with.ToPicture(112, beside + 7), 5), p.Plain(with.ToPicture(168, beside + 7), 5));
                    double now = One(a), hatched = One(b);
                    Check(now > 0.97 && hatched < 0.9, "battle-picture.crossing-drawn: over " + name + " no hatching runs: it is drawn as one piece of ground, " + f + " (" + N(100 * now) + "% of its points have one colour, and " + N(100 * hatched) + "% where it isn't drawn)");
                }
                double beyond = a.Unlike(b, with.ToPicture(140, -45), 12);
                Check(beyond < 0.02, "battle-picture.walkable: and the river between them stays as it was, " + f + " (" + N(100 * beyond) + "% of its points differ)");
            }

            // and in a battle: the picture that goes with the message shows them as well
            foreach (string side in new[] { "enemy", "lieutenant" })
            {
                byte[] Shown(Func<double, double, bool> walk, string settings)
                {
                    using var t = new Talking(side);
                    Set(t, settings);
                    Ask(t, side, 1, Land(walk));
                    string file = Directory.GetFiles(Path.Combine(t.Folder, "talk"), "001-picture*.png").OrderBy(x => x.Length).FirstOrDefault();
                    return file == null ? null : File.ReadAllBytes(file);
                }
                // the same field twice, and in the one the bridge is too wide to count
                byte[] told = Shown(Over(0, 144), null), not = Shown(Over(0, 144), "crossing_narrow = 5");
                Check(told != null && not != null && !PictureChecks.Pixels.Of(told).Same(PictureChecks.Pixels.Of(not)), "battle-picture.crossing-drawn: the picture beside the message has the crossing on it, " + side);
            }
        }
    }
}
