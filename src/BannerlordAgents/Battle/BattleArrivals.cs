using System;
using System.Collections.Generic;
using System.Linq;

namespace BannerlordAgents.Battle
{
    /// <summary>
    /// What becomes of men who were sent to a place in a siege, where I can't see it (contract battle-my-sieges, section 6): each order is told once, when they have arrived or when they
    /// don't get on. Goes by how many men stand at the place, never by the formation's block, which is drawn out long where men find no ground. What counts as arrived, and when
    /// nobody more comes, is the same for both agents (BattleFormation.Arrived and NoMore, entry battle-talk.arrived). No game types.
    /// </summary>
    internal sealed class BattleArrivals
    {
        /// <summary>Seconds without getting nearer before it is told; and what counts as nearer (m).</summary>
        internal const double Stuck = 40, Nearer = 3;

        private sealed class Way
        {
            public string Key, Place;
            /// <summary>The formation beside which its place lies, and where that one stood when the order was given; null for every other place.</summary>
            public string Beside;
            public double[] BesideAt;
            public double[] At;
            public int? Fallen;
            public double Nearest = double.MaxValue, Since;
            public int Best;
            /// <summary>Partly: told that only some got there. That they have arrived after all can still be told.</summary>
            public bool Partly, Told;
            /// <summary>Told that they can't get there. If men get there after all, that is told once more (battle-my-sieges.after-all); Best and Since are counted anew from then on.</summary>
            public bool Lost, After;
            /// <summary>Of which place that was told: while a step leads elsewhere, as behind a side that is held, nothing counts as getting there.</summary>
            public string LostAt;
            /// <summary>The place behind a side of which that was told before they went up to its wall: not told a second time in one order.</summary>
            public string Behind;
            /// <summary>A step in between leads nowhere: until they are sent there again nobody comes or gets stuck (Rests).</summary>
            public bool Resting;
        }

        private readonly Dictionary<string, Way> _ways = new Dictionary<string, Way>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// An order sends this formation to a place. key: the order; the same one again isn't a new one, but until it is told its place may change with its steps. place: its name; at: where it lies in the army's own metres.
        /// </summary>
        /// <remarks>beside: the formation by which the place was given. The place stays where it lay then, and if that one has gone on since, the line says so.</remarks>
        internal void Sent(string formation, string key, string place, double[] at, BattleMoment now, string beside = null)
        {
            if (formation == null || place == null || now == null) return;
            if (_ways.TryGetValue(formation, out Way w) && w.Key == key)
            {
                // metres have one name for all places, and a place beside a formation lies elsewhere once that one has gone on: what was told of the other spot says nothing of this one
                bool elsewhere = !BattleText.Same(w.Place, place), moved = !elsewhere && at != null && (w.At == null || BattleDesk.Distance(w.At, at) > Nearer);
                if (moved) w.Lost = w.After = w.Partly = false;
                // that they couldn't get behind a side says nothing of its wall, which is watched afresh
                if (w.Lost && !BattleText.Same(w.LostAt, place) && w.LostAt.StartsWith("behind ", StringComparison.OrdinalIgnoreCase)) { w.Lost = false; w.Behind = w.LostAt; }
                // still on the way, and its next step leads elsewhere, or there once more: that is where it is going now, measured from here on
                if (w.Resting || elsewhere || moved) { w.Resting = false; w.Place = place; w.At = at; w.Best = 0; w.Nearest = double.MaxValue; w.Since = now.T; w.Beside = beside; w.BesideAt = Where(beside, now); }
                return;
            }
            _ways[formation] = new Way { Key = key, Place = place, At = at, Fallen = now.OwnBy(formation)?.Fallen, Since = now.T, Beside = beside, BesideAt = Where(beside, now) };
        }

        /// <summary>The order is over, or the formation is mine again: nothing more is told of it.</summary>
        internal void Over(string formation) { if (formation != null) _ways.Remove(formation); }
        /// <summary>A step of a written order leads nowhere for a while, as in a sortie or while they shoot. The same step back is no new order: what has been told of it isn't told again.</summary>
        internal void Rests(string formation) { if (formation != null && _ways.TryGetValue(formation, out Way w)) w.Resting = true; }
        internal void Clear() => _ways.Clear();

        /// <summary>
        /// The order ended because no way is left, or can't be gone on with: told as stuck, unless it has been told already. They are watched on until somebody orders them anew (Over): some
        /// may stand up there already, or get there still, and then I am told (battle-my-sieges.after-all).
        /// </summary>
        internal MyTold NoWay(string formation, string why, BattleMoment now)
        {
            if (formation == null || !_ways.TryGetValue(formation, out Way w)) return null;
            if (w.Told || (w.Lost && !w.After)) return null;
            return Lose(formation, w, now.OwnBy(formation), why, now);
        }

        /// <summary>A march counts as arrived, by its front and a handful of men, before enough of them stand there to be told so: when I was told that they can't get there, I am told now that some have.</summary>
        internal MyTold Reached(string formation, BattleMoment now)
        {
            if (formation == null || !_ways.TryGetValue(formation, out Way w) || !w.Lost || w.After || !BattleText.Same(w.Place, w.LostAt)) return null;
            BattleFormation f = now.OwnBy(formation);
            return BattleMoment.Gone(f) || !(f.There > 0) ? null : Got(formation, w, f, f.There.Value, f.Arrived == true && f.Room < f.Men, now);
        }

        /// <summary>A storm is won, or a side taken back: told as arrived, unless it has been told already or nobody has counted who stands there.</summary>
        internal MyTold Won(string formation, BattleMoment now)
        {
            if (formation == null || !_ways.TryGetValue(formation, out Way w)) return null;
            _ways.Remove(formation);
            BattleFormation f = now.OwnBy(formation);
            return w.Told || BattleMoment.Gone(f) || f.There == null ? null : new MyTold { Kind = "arrived", Formation = formation, Text = formation + " holds " + The(w.Place) + (w.Lost && !w.After ? " after all" : "") + ": " + Count(f) + Fell(w, f, " on the way") + "." };
        }

        /// <summary>So far must the formation beside which a place lay have gone since for it to be told (m).</summary>
        internal const double GoneOn = 10;

        private static double[] Where(string name, BattleMoment now) => name == null ? null : (double[])(now.OwnBy(name) ?? now.TheirsBy(name))?.At?.Clone();

        /// <summary>"; archers 2 has gone on since": the place was given by where that one stood.</summary>
        private static string Since(Way w, BattleMoment now)
        {
            if (w.Beside == null || w.BesideAt == null) return "";
            BattleFormation f = now.OwnBy(w.Beside) ?? now.TheirsBy(w.Beside);
            return BattleMoment.Gone(f) ? "; " + w.Beside + " is gone since" : f.At != null && BattleDesk.Distance(f.At, w.BesideAt) > GoneOn ? "; " + w.Beside + " has gone on since" : "";
        }

        /// <summary>What a place an order names is called in a line for me: its name, "its place 10 m behind archers 2", or "the place it was sent to" for metres. Null for none.</summary>
        internal static string Called(BattleSpot at)
            => at == null ? null : at.Name ?? (at.Where != null ? "its place " + at : Metres);
        internal const string Metres = "the place it was sent to";

        /// <summary>busy: formations that stand still for a reason, at a ram or a gate they strike: they aren't stuck. waits: those whose order ends by itself when it is won (Won). row: a formation's row when it isn't the field's own, for one that was ordered once. up: how many of a storm's men stand at the place it is for, whatever step they are on; asked only of one that was told as stuck.</summary>
        internal List<MyTold> Look(BattleMoment now, Func<string, bool> busy = null, Func<string, bool> waits = null, Func<string, BattleFormation> row = null, Func<string, int?> up = null)
        {
            var said = new List<MyTold>();
            foreach (KeyValuePair<string, Way> p in _ways.ToList())
            {
                Way w = p.Value;
                BattleFormation f = row?.Invoke(p.Key) ?? now.OwnBy(p.Key);
                if (BattleMoment.Gone(f)) { _ways.Remove(p.Key); continue; }
                if (w.Told || w.Resting) continue;
                if (w.Lost) { if (!w.After && BattleText.Same(w.Place, w.LostAt) && AfterAll(p.Key, w, f, now, waits?.Invoke(p.Key) == true, up) is MyTold after) said.Add(after); continue; }
                int there = f.There ?? -1;
                if (there > w.Best) { w.Best = there; w.Since = now.T; }
                if (waits?.Invoke(p.Key) != true)
                {
                    if (f.Arrived == true)
                    {
                        w.Told = true;
                        said.Add(new MyTold { Kind = "arrived", Formation = p.Key, Text = p.Key + ": " + (f.Places.HasValue ? w.Place : "at " + The(w.Place)) + ", " + Count(f) + Fell(w, f, " on the way") + Since(w, now) + "." });
                        continue;
                    }
                    if (!w.Partly && f.NoMore == true)
                    {
                        w.Partly = true;
                        said.Add(new MyTold { Kind = "partly", Formation = p.Key, Text = p.Key + ": only " + there + (f.Places.HasValue ? " of " + BattleLines.Wanted(f) + " places " + w.Place + " are taken" : (f.Men < 0 ? "" : " of " + f.Men) + " men got to " + The(w.Place)) + ", nobody more comes" + Fell(w, f, " on the way") + Since(w, now) + "." });
                    }
                }
                double far = f.At == null || w.At == null ? double.NaN : BattleDesk.Distance(f.At, w.At);
                if (far < w.Nearest - Nearer) { w.Nearest = far; w.Since = now.T; }
                if (f.Contact?.Count > 0 || busy?.Invoke(p.Key) == true) w.Since = now.T;
                if (now.T - w.Since < Stuck || there >= BattleGathering.Fewest || w.Behind != null && BattleText.Same(w.Place, w.Behind)) continue;
                said.Add(Lose(p.Key, w, f, "they get no nearer", now));
            }
            return said;
        }

        /// <summary>
        /// They were told as stuck, and now some of them stand there: once, when they have arrived or when for a while nobody more has come. storm: they go on, and that they have won is still
        /// told. Null: not yet.
        /// </summary>
        private static MyTold AfterAll(string who, Way w, BattleFormation f, BattleMoment now, bool storm, Func<string, int?> up)
        {
            // a storm, also one that has ended because no way was left, goes by who stands at the side's own place
            int? at = up?.Invoke(who);
            int there = at ?? f.There ?? -1;
            if (there > w.Best) { w.Best = there; w.Since = now.T; }
            bool all = at.HasValue ? BattleBlocks.Arrived(there, f.Men, null) : f.Arrived == true;
            if (!all && (there < BattleGathering.Fewest || now.T - w.Since < BattleGathering.Settled)) return null;
            w.Told = !storm;
            return Got(who, w, f, there, !at.HasValue && all && f.Room < f.Men, now);
        }

        /// <summary>"infantry: 34 of 100 men got to the left wall after all, 22 fell on the way."</summary>
        private static MyTold Got(string who, Way w, BattleFormation f, int there, bool full, BattleMoment now)
        {
            w.After = true;
            string men = f.Places.HasValue ? there + " of " + BattleLines.Wanted(f) + " places " + w.Place + " are taken after all" : (there >= f.Men ? f.Men + " men" : there + " of " + f.Men + " men") + " got to " + The(w.Place) + " after all" + (full ? ", there is no ground for more" : "");
            return new MyTold { Kind = "after all", Formation = who, Text = who + ": " + men + Fell(w, f, " on the way") + Since(w, now) + "." };
        }

        /// <summary>How many stand there, always with the number counted.</summary>
        private static string Count(BattleFormation f)
        {
            int there = f.There ?? -1;
            // along a line places are counted: who has none and waits isn't missing (battle-lieutenant.line-arrived)
            if (f.Places.HasValue) return there + " of " + BattleLines.Wanted(f) + " places are taken" + BattleLines.Waits(f.Waiting, f.WaitAt, f.NoRoom);
            if (there < 0 || f.Men < 0 || there >= f.Men) return f.Men + " men";
            return there + " of " + f.Men + " men" + (f.Arrived == true && f.Room < f.Men ? ", there is no ground for more" : "");
        }

        /// <summary>Told that they can't get there; from now on it is watched whether some do after all.</summary>
        private static MyTold Lose(string who, Way w, BattleFormation f, string why, BattleMoment now)
        {
            w.Lost = true;   // After stays: that some are up there is told once, also when a second reason comes why the others can't
            w.LostAt = w.Place;
            w.Best = 0;
            w.Since = now.T;
            return Lost(who, w, f, why, now);
        }

        private static MyTold Lost(string who, Way w, BattleFormation f, string why, BattleMoment now)
            => new MyTold { Kind = "stuck", Formation = who, Text = who + " can't get to " + (f?.Places != null ? "its line " + w.Place : The(w.Place)) + ": " + why + (f == null || f.Men < 0 ? "" : ". " + f.Men + " men" + Fell(w, f, "")) + Since(w, now) + "." };

        private static string Fell(Way w, BattleFormation f, string where)
            => w.Fallen >= 0 && f.Fallen >= w.Fallen ? ", " + (f.Fallen == w.Fallen ? "nobody" : (f.Fallen - w.Fallen).ToString()) + " fell" + where : "";

        /// <summary>"the left wall", "spot 3", "behind the inner gate", "its place 10 m behind archers 2".</summary>
        internal static string The(string place)
            => place.StartsWith("along ", StringComparison.OrdinalIgnoreCase) ? "its line " + place : place.StartsWith("its ", StringComparison.OrdinalIgnoreCase) || place.StartsWith("behind ", StringComparison.OrdinalIgnoreCase) || place.StartsWith("the ", StringComparison.OrdinalIgnoreCase) || char.IsDigit(place[place.Length - 1]) ? place : "the " + place;
    }
}
