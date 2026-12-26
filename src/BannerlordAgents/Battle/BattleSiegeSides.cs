using System;
using System.Collections.Generic;
using System.Linq;

namespace BannerlordAgents.Battle
{
    /// <summary>One way into the castle, as it is at this moment (contract battle-my-sieges, section 1). No game types.</summary>
    internal sealed class BattleCastleSide
    {
        /// <summary>From so many men on a side counts as held, or as attacked: the game's own measure.</summary>
        internal const int Held = 15;
        /// <summary>Who counts as standing at a side's place: so far from it, and so far above or below it (m).</summary>
        internal const double Near = 15, High = 3;

        /// <summary>left, middle or right, as the stormers see them.</summary>
        public string Name;
        public bool HasGate, Breach, Open, Threatened;
        /// <summary>The names of where it is held and of where men wait behind it; null when there is none.</summary>
        public string Place, Behind;
        public double? Width;
        /// <summary>The first gate still shut, counted from outside; null when none is.</summary>
        public string Gate;
        /// <summary>The tower or ram that still works and hasn't done its work yet; null when there is none.</summary>
        public string Machine;
        public bool Arrived;
        /// <summary>A ladder that isn't destroyed, and its foot in the army's own metres, near enough for it to be raised; null without one.</summary>
        public string Ladder;
        public double[] Foot;
        /// <summary>Men of either army at the side's place, on its own height; -1 when not known.</summary>
        public int Defenders = -1, Stormers = -1;
        /// <summary>Of these stormers, those who stand on the place itself or inside the castle. The others are still outside, in front of a breach or an open gate; -1 when not known: then all of them count as there.</summary>
        public int StormersIn = -1;
        /// <summary>Who isn't inside and stands more than so far in front of the place (m) is still outside.</summary>
        internal const double Before = 3;

        public bool Lost => Open && Stormers >= Held && Defenders >= 0 && Defenders < Held;
    }

    /// <summary>What written orders and "tell" can ask about a castle (contract battle-my-sieges, section 2). What isn't known is none, and a comparison with none is never true.</summary>
    internal static class BattleSiegeSides
    {
        private static readonly string[] Order = { "left", "middle", "right" };

        internal static readonly Dictionary<string, int> Functions = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["open"] = 1, ["breach"] = 1, ["threatened"] = 1, ["lost"] = 1, ["arrived"] = 1, ["wall"] = 1, ["behind"] = 1, ["foot"] = 1, ["room"] = 1, ["fit"] = 1,
            ["gate"] = 1, ["machine"] = 1, ["ladder"] = 1, ["defenders_at"] = 1, ["stormers_at"] = 1, ["stormers_in"] = 1, ["inside"] = 1, ["works"] = 1
        };
        internal static readonly HashSet<string> Words = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "left", "middle", "right", "gate", "lost_side" };
        /// <summary>Only in written orders: they belong to one order and its formation.</summary>
        internal static readonly HashSet<string> OrderWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "side", "there" };

        /// <summary>The side of that name; "gate" is the one the gate is on. Null when the castle lacks it, and in the field.</summary>
        internal static BattleCastleSide By(BattleMoment now, string side)
            => side == null ? null : now?.Sides?.FirstOrDefault(s => BattleText.Same(side, "gate") ? s.HasGate : BattleText.Same(s.Name, side));

        /// <summary>False: the name is none of these. order and me: the written order that asks, and its formation; null in "tell".</summary>
        internal static bool Get(string name, BattleMoment now, BattleOrder order, BattleFormation me, out object value)
        {
            value = null;
            if (name == null || !(Words.Contains(name) || order != null && OrderWords.Contains(name))) return false;
            switch (name.ToLowerInvariant())
            {
                case "side": value = order.Side == null ? null : By(now, order.Side)?.Name ?? order.Side; break;
                case "there": value = me?.There is int n && n >= 0 ? (double)n : (object)null; break;
                case "lost_side": value = Order.FirstOrDefault(s => By(now, s)?.Lost == true); break;
                default: value = name.ToLowerInvariant(); break;
            }
            return true;
        }

        /// <summary>False: the function is none of these.</summary>
        internal static bool Call(string fn, object[] a, BattleMoment now, out object value)
        {
            value = null;
            if (fn == null || a == null || !Functions.TryGetValue(fn, out int want) || a.Length != want) return false;
            fn = fn.ToLowerInvariant();
            string of = a[0] as string;
            if (fn == "inside")
            {
                BattleFormation f = of == null ? null : now?.OwnBy(of) ?? now?.TheirsBy(of);
                if (!BattleMoment.Gone(f) && f.Where != null) value = BattleText.Same(f.Where, "inside");
                return true;
            }
            if (fn == "works")
            {
                foreach (KeyValuePair<string, bool> w in now?.Works ?? new Dictionary<string, bool>()) if (BattleText.Same(w.Key, of)) value = w.Value;
                return true;
            }
            BattleCastleSide s = By(now, of);
            switch (fn)
            {
                case "open": value = s?.Open == true; break;
                case "breach": value = s?.Breach == true; break;
                case "threatened": value = s?.Threatened == true; break;
                case "lost": value = s?.Lost == true; break;
                case "arrived": value = s?.Arrived == true; break;
                case "wall": value = Place(s?.Place); break;
                case "behind": value = Place(s?.Behind); break;
                case "foot": value = s?.Foot == null ? null : new BattleSpot { Point = (double[])s.Foot.Clone() }; break;
                case "room": value = s?.Width; break;
                case "fit": value = s?.Width > 0 ? "fit" : null; break;
                case "gate": value = s?.Gate; break;
                case "machine": value = s?.Machine; break;
                case "ladder": value = s?.Ladder; break;
                case "defenders_at": value = Known(s?.Defenders); break;
                case "stormers_at": value = Known(s?.Stormers); break;
                case "stormers_in": value = Known(s == null || s.StormersIn < 0 ? s?.Stormers : s.StormersIn); break;
            }
            return true;
        }

        private static BattleSpot Place(string name) => name == null ? null : new BattleSpot { Name = name };
        private static object Known(int? n) => n.HasValue && n.Value >= 0 ? (double)n.Value : (object)null;
    }
}
