using System;
using System.Collections.Generic;
using System.Linq;

namespace BannerlordAgents.Battle
{
    /// <summary>
    /// What becomes of men who were sent to a place in a siege, where I can't see it (contract battle-my-sieges, section 6): each order is told once, when they have arrived or when they
    /// don't get on. Goes by how many men stand at the place, never by the formation's block, which is drawn out long where men find no ground. No game types.
    /// </summary>
    internal sealed class BattleArrivals
    {
        /// <summary>Seconds without getting nearer, or without another man arriving, before it is told; and what counts as nearer (m).</summary>
        internal const double Stuck = 40, Settled = 10, Nearer = 3;
        /// <summary>This share of a formation at the place is the formation; and so many men are the fewest that count as arrived there.</summary>
        internal const double Most = 0.8;
        internal const int Fewest = 5;

        private sealed class Way
        {
            public string Key, Place;
            public double[] At;
            public int? Room, Fallen;
            public double Nearest = double.MaxValue, Since, GrewAt;
            public int Best;
            public bool Told;
        }

        private readonly Dictionary<string, Way> _ways = new Dictionary<string, Way>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// An order sends this formation to a place. key: the order; the same one again isn't a new one. place: its name; at: where it lies in the army's own metres; room: how many men can
        /// stand there, null when that isn't known.
        /// </summary>
        internal void Sent(string formation, string key, string place, double[] at, int? room, BattleMoment now)
        {
            if (formation == null || place == null || now == null) return;
            if (_ways.TryGetValue(formation, out Way w) && w.Key == key) return;
            _ways[formation] = new Way { Key = key, Place = place, At = at, Room = room > 0 ? room : null, Fallen = now.OwnBy(formation)?.Fallen, Since = now.T, GrewAt = now.T };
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

        /// <summary>A storm is won, or a side taken back: told as arrived, unless it has been told already.</summary>
        internal MyTold Won(string formation, BattleMoment now)
        {
            if (formation == null || !_ways.TryGetValue(formation, out Way w)) return null;
            _ways.Remove(formation);
            BattleFormation f = now.OwnBy(formation);
            return w.Told || BattleMoment.Gone(f) ? null : There(formation, w, f);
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
                if (there > w.Best) { w.Best = there; w.GrewAt = w.Since = now.T; }
                if (waits?.Invoke(p.Key) != true && f.Men > 0 && there >= Math.Min(Fewest, f.Men) && (there >= Most * f.Men || there >= Most * w.Room || now.T - w.GrewAt >= Settled))
                {
                    w.Told = true;
                    said.Add(There(p.Key, w, f));
                    continue;
                }
                double far = f.At == null || w.At == null ? double.NaN : BattleDesk.Distance(f.At, w.At);
                if (far < w.Nearest - Nearer) { w.Nearest = far; w.Since = now.T; }
                if (f.Contact?.Count > 0 || busy?.Invoke(p.Key) == true) w.Since = now.T;
                if (now.T - w.Since < Stuck || there >= Math.Min(Fewest, Math.Max(1, f.Men))) continue;
                w.Told = true;
                said.Add(Lost(p.Key, w, f, "they get no nearer"));
            }
            return said;
        }

        private static MyTold There(string who, Way w, BattleFormation f)
        {
            int there = f.There ?? -1;
            string men = there < 0 || f.Men < 0 || there >= Most * f.Men ? f.Men + " men"
                : there + " of " + f.Men + " men, " + (w.Room.HasValue && there >= Most * w.Room.Value ? "there is no room for more" : "the others haven't got there");
            return new MyTold { Kind = "arrived", Formation = who, Text = who + ": at " + The(w.Place) + ", " + men + Fell(w, f, " on the way") + "." };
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
