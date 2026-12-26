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
            public double[] At;
            public int? Fallen;
            public double Nearest = double.MaxValue, Since;
            public int Best;
            /// <summary>Partly: told that only some got there. That they have arrived after all can still be told.</summary>
            public bool Partly, Told;
        }

        private readonly Dictionary<string, Way> _ways = new Dictionary<string, Way>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// An order sends this formation to a place. key: the order; the same one again isn't a new one, but until it is told its place may change with its steps. place: its name; at: where it lies in the army's own metres.
        /// </summary>
        internal void Sent(string formation, string key, string place, double[] at, BattleMoment now)
        {
            if (formation == null || place == null || now == null) return;
            if (_ways.TryGetValue(formation, out Way w) && w.Key == key)
            {
                // still on the way, and its next step leads elsewhere: that is where it is going now
                if (!w.Told && !BattleText.Same(w.Place, place)) { w.Place = place; w.At = at; w.Best = 0; w.Nearest = double.MaxValue; w.Since = now.T; }
                return;
            }
            _ways[formation] = new Way { Key = key, Place = place, At = at, Fallen = now.OwnBy(formation)?.Fallen, Since = now.T };
        }

        /// <summary>The order is over, or the formation is mine again: nothing more is told of it.</summary>
        internal void Over(string formation) { if (formation != null) _ways.Remove(formation); }
        internal void Clear() => _ways.Clear();

        /// <summary>The order ended because no way is left, or can't be gone on with: told as stuck, unless it has been told already.</summary>
        internal MyTold NoWay(string formation, string why, BattleMoment now)
        {
            if (formation == null || !_ways.TryGetValue(formation, out Way w)) return null;
            _ways.Remove(formation);
            return w.Told ? null : Lost(formation, w, now.OwnBy(formation), why);
        }

        /// <summary>A storm is won, or a side taken back: told as arrived, unless it has been told already or nobody has counted who stands there.</summary>
        internal MyTold Won(string formation, BattleMoment now)
        {
            if (formation == null || !_ways.TryGetValue(formation, out Way w)) return null;
            _ways.Remove(formation);
            BattleFormation f = now.OwnBy(formation);
            return w.Told || BattleMoment.Gone(f) || f.There == null ? null : new MyTold { Kind = "arrived", Formation = formation, Text = formation + " holds " + The(w.Place) + ": " + Count(f) + Fell(w, f, " on the way") + "." };
        }

        /// <summary>busy: formations that stand still for a reason, at a ram or a gate they strike: they aren't stuck. waits: those whose order ends by itself when it is won (Won).</summary>
        internal List<MyTold> Look(BattleMoment now, Func<string, bool> busy = null, Func<string, bool> waits = null)
        {
            var said = new List<MyTold>();
            foreach (KeyValuePair<string, Way> p in _ways.ToList())
            {
                Way w = p.Value;
                BattleFormation f = now.OwnBy(p.Key);
                if (BattleMoment.Gone(f)) { _ways.Remove(p.Key); continue; }
                if (w.Told) continue;
                int there = f.There ?? -1;
                if (there > w.Best) { w.Best = there; w.Since = now.T; }
                if (waits?.Invoke(p.Key) != true)
                {
                    if (f.Arrived == true)
                    {
                        w.Told = true;
                        said.Add(new MyTold { Kind = "arrived", Formation = p.Key, Text = p.Key + ": at " + The(w.Place) + ", " + Count(f) + Fell(w, f, " on the way") + "." });
                        continue;
                    }
                    if (!w.Partly && f.NoMore == true)
                    {
                        w.Partly = true;
                        said.Add(new MyTold { Kind = "partly", Formation = p.Key, Text = p.Key + ": only " + there + (f.Men < 0 ? "" : " of " + f.Men) + " men got to " + The(w.Place) + ", nobody more comes" + Fell(w, f, " on the way") + "." });
                    }
                }
                double far = f.At == null || w.At == null ? double.NaN : BattleDesk.Distance(f.At, w.At);
                if (far < w.Nearest - Nearer) { w.Nearest = far; w.Since = now.T; }
                if (f.Contact?.Count > 0 || busy?.Invoke(p.Key) == true) w.Since = now.T;
                if (now.T - w.Since < Stuck || there >= BattleGathering.Fewest) continue;
                w.Told = true;
                said.Add(Lost(p.Key, w, f, "they get no nearer"));
            }
            return said;
        }

        /// <summary>How many stand there, always with the number counted.</summary>
        private static string Count(BattleFormation f)
        {
            int there = f.There ?? -1;
            if (there < 0 || f.Men < 0 || there >= f.Men) return f.Men + " men";
            return there + " of " + f.Men + " men" + (f.Arrived == true && f.Room < f.Men ? ", there is no ground for more" : "");
        }

        private static MyTold Lost(string who, Way w, BattleFormation f, string why)
            => new MyTold { Kind = "stuck", Formation = who, Text = who + " can't get to " + The(w.Place) + ": " + why + (f == null || f.Men < 0 ? "" : ". " + f.Men + " men" + Fell(w, f, "")) + "." };

        private static string Fell(Way w, BattleFormation f, string where)
            => w.Fallen >= 0 && f.Fallen >= w.Fallen ? ", " + (f.Fallen == w.Fallen ? "nobody" : (f.Fallen - w.Fallen).ToString()) + " fell" + where : "";

        /// <summary>"the left wall", "spot 3", "behind the inner gate".</summary>
        private static string The(string place)
            => place.StartsWith("behind ", StringComparison.OrdinalIgnoreCase) || place.StartsWith("the ", StringComparison.OrdinalIgnoreCase) || char.IsDigit(place[place.Length - 1]) ? place : "the " + place;
    }
}
