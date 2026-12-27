using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace BannerlordAgents.Battle
{
    /// <summary>What is known of a line, whether a formation stands along it or was only asked about (contract battle-lines, sections 1 and 4). No game types.</summary>
    internal sealed class BattleLineTold
    {
        /// <summary>Why: why nothing can be told; then the numbers are missing. Name: "line 1", by which it is marked for me; only on my side.</summary>
        public string Id, Why, Name, Formation, WaitAt;
        /// <summary>Places: for how many there is room in this spacing, on other floors too, also when the formation has fewer.</summary>
        public int? Men, Places, CanShoot, Waiting, OtherFloors, Arrows;
        /// <summary>For how many men there is no ground at all, not even to wait.</summary>
        public int? NoRoom;
        /// <summary>Metres: its length, what the enemy holds of it, and what offers no ground.</summary>
        public double? Length, HeldBy, LeftOut;
        public bool? Thin;
        /// <summary>Where the men would stand, x, y, z on the map, in the order in which the places are filled; the middle of the front, and which way it looks there.</summary>
        [JsonIgnore] public List<double[]> Stands;
        [JsonIgnore] public double[] At, Face;

        internal static BattleLineTold Of(BattleFormation f) => new BattleLineTold
        {
            Formation = f.Name, Men = f.Men, Places = f.Places, CanShoot = f.CanShoot, Waiting = f.Waiting, NoRoom = f.NoRoom, WaitAt = f.WaitAt, OtherFloors = f.OtherFloors, Arrows = f.Arrows, Length = f.Length, HeldBy = f.HeldBy,
            LeftOut = f.LeftOut, Thin = f.Thin
        };
    }

    /// <summary>The line an order of my lieutenant's gave a formation. Key: the same one again is no new line.</summary>
    internal sealed class BattleLine { public string Key; public List<BattleSpot> Along; }

    /// <summary>What I read of the lines my lieutenant gives: once, as soon as it is known how many have a place there, and again only when that has changed much. No game types.</summary>
    internal sealed class BattleLines
    {
        /// <summary>By so much of what was told must the number of places have changed (battle-lieutenant.line-changed).</summary>
        internal const double Changed = 0.2;

        private sealed class Said { public string Key; public int Places; }
        private readonly Dictionary<string, Said> _said = new Dictionary<string, Said>(StringComparer.OrdinalIgnoreCase);

        internal void Clear() => _said.Clear();

        /// <summary>line: the line a formation has by an order of my lieutenant's; null for none.</summary>
        internal List<MyTold> Look(BattleMoment now, Func<string, BattleLine> line)
        {
            var told = new List<MyTold>();
            var there = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (BattleFormation f in now?.Own ?? new List<BattleFormation>())
            {
                BattleLine l = BattleMoment.Gone(f) ? null : line(f.Name);
                if (l == null) continue;
                there.Add(f.Name);
                if (!f.Places.HasValue) continue;   // still being worked out
                if (_said.TryGetValue(f.Name, out Said s) && s.Key == l.Key && Math.Abs(f.Places.Value - s.Places) < Math.Max(1, Changed * s.Places)) continue;
                _said[f.Name] = new Said { Key = l.Key, Places = f.Places.Value };
                told.Add(new MyTold { Kind = "line", Formation = f.Name, Text = Words(f.Name, Along(l.Along, f.Length), BattleLineTold.Of(f)) });
            }
            foreach (string gone in _said.Keys.Where(k => !there.Contains(k)).ToList()) _said.Remove(gone);
            return told;
        }

        /// <summary>A line that is only asked about, read as the order that would give it; null when it can't be, and why.</summary>
        internal static BattleOrder Asked(JObject order, out string fault)
        {
            fault = "the question names no line";
            if (order == null) return null;
            order = (JObject)order.DeepClone();
            order["do"] = "shape";
            order.Remove("then");
            BattleAnswer a = BattleAnswers.Read(new JObject { ["orders"] = new JArray(order) }.ToString(Formatting.None));
            fault = a.Orders.Count == 1 && a.Faults.Count == 0 ? null : a.Faults.Count > 0 ? string.Join("; ", a.Faults) : fault;
            return fault == null ? a.Orders[0] : null;
        }

        /// <summary>How many of its places its men can take: all of them, or as many as it has men.</summary>
        internal static int Wanted(BattleFormation f) => f.Men < 0 ? f.Places ?? 0 : Math.Min(f.Places ?? 0, f.Men - Math.Max(0, f.Waiting ?? 0) - Math.Max(0, f.NoRoom ?? 0));

        /// <summary>", 26 wait at the yard"; "" when nobody waits.</summary>
        /// <remarks>none: for how many there is no ground at all; ", 6 find no ground there" after it.</remarks>
        internal static string Waits(int? waiting, string at, int? none = null)
            => (!(waiting > 0) ? "" : ", " + waiting + (waiting == 1 ? " waits" : " wait") + (at == null ? "" : BattleText.Same(at, "behind") ? " behind it" : at.StartsWith("behind ", StringComparison.OrdinalIgnoreCase) ? " " + at : " at " + BattleArrivals.The(at)))
               + (!(none > 0) ? "" : ", " + none + (none == 1 ? " finds no ground there" : " find no ground there"));

        /// <summary>"along the left wall, the gate and spot 3"; when a point is in it, only how long it is.</summary>
        internal static string Along(IEnumerable<BattleSpot> along, double? length)
        {
            List<BattleSpot> l = (along ?? Enumerable.Empty<BattleSpot>()).ToList();
            if (l.Count == 0 || l.Any(s => s.Name == null)) return length > 0 ? "along a line of " + BattleText.N(length.Value) + " m" : "along its line";
            List<string> names = l.Select(s => BattleArrivals.The(s.Name)).ToList();
            return "along " + (names.Count == 1 ? names[0] : string.Join(", ", names.Take(names.Count - 1)) + " and " + names[names.Count - 1]);
        }

        /// <summary>"archers 3 along the left wall: 82 of 108 men have a place, 64 of them can shoot from there, 9 of them on other floors, 26 wait at the yard. The enemy holds 12 of its 60 m."</summary>
        internal static string Words(string who, string along, BattleLineTold t)
        {
            int men = t.Men ?? -1, places = t.Places ?? 0, waiting = Math.Max(0, t.Waiting ?? 0), none = Math.Max(0, t.NoRoom ?? 0), have = men < 0 ? places : Math.Max(0, Math.Min(places, men - waiting - none));
            string s = who + " " + along + ": ";
            if (have == 0) s += "nobody finds a place";
            else
            {
                s += men >= 0 && have == men ? men == 1 ? "its one man has a place" : "all " + men + " men have a place" : have + (men < 0 ? "" : " of " + men) + " men have a place";
                if (t.CanShoot > 0) s += ", " + t.CanShoot + " of them can shoot from there";
                else if (t.CanShoot == 0 && t.Arrows > 0) s += ", none of them can shoot from there";
                if (t.OtherFloors > 0) s += ", " + t.OtherFloors + " of them on other floors";
            }
            s += Waits(waiting, t.WaitAt, none) + ".";
            if (t.HeldBy >= 1) s += " The enemy holds " + BattleText.N(t.HeldBy.Value) + (t.Length > 0 ? " of its " + BattleText.N(t.Length.Value) : "") + " m.";
            if (t.Thin == true && have > 0) s += " They stand far apart.";
            return s;
        }
    }
}
