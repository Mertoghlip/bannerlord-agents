using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading;
using BannerlordAgents.Battle;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace ShapedBench
{
    /// <summary>
    /// What a reader found in stones and barrels on Dec 27, 2026: men who only march past a stone pile, or were ordered away from it, stay out of it (battle-shaped.stones-passing); and the search for
    /// a barrel keeps to its time in a frame (battle-shaped.frame-time). Everything is asked by names that were there before these were mended, so that this also runs on the older code.
    /// </summary>
    internal static class PassingChecks
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        internal static void All()
        {
            MadeBattle.Ready();
            try { Past(); Along(); } finally { MadeBattle.Over(); }
            Late();
        }

        /// <summary>Would this formation, alone near a pile with two places, be sent to it? As BattleSupplies asks.</summary>
        private static bool Sent(Formation f, Vec3 pile)
        {
            var men = (List<SupplyMan>)typeof(BattleSupplies).GetMethod("Men", Any).Invoke(null, new object[] { f, pile, 2 });
            return ShapedSupply.Stones(new List<IList<SupplyMan>> { men }, pile.x, pile.y, pile.z, 2) == 0;
        }

        private static string Where(Formation f, Vec3 pile) => "its men " + MadeBattle.Middle(f).Distance(pile.AsVec2).ToString("0") + " m from the pile, its order " + f.OrderPosition.Distance(pile.AsVec2).ToString("0") + " m";

        /// <summary>Ordered to a place far off, the men still at the pile; then there.</summary>
        private static void Past()
        {
            var b = new MadeBattle();
            Formation f = b.Of(0);
            Vec2 here = MadeBattle.Middle(f);
            var pile = new Vec3(here.x, here.y + 3);
            f.SetMovementOrder(MovementOrder.MovementOrderStop);
            Check.That("stones: told to stop beside a pile, a formation sends men there", Sent(f, pile), Where(f, pile));
            b.Say("{\"formation\": \"" + b.Name(0) + "\", \"do\": \"go\", \"at\": [90, 0]}");
            Vec2 to = f.OrderPosition;
            Check.That("stones: ordered away from the pile, or marching past it, it sends nobody", to.Distance(pile.AsVec2) > 40 && !Sent(f, pile), Where(f, pile));
            var there = new Vec3(to.x, to.y + 3);
            Check.That("stones: nor yet to a pile it is only on its way to", !Sent(f, there), Where(f, there));
            b.Shift(f, to.x - here.x, to.y - here.y);
            Check.That("stones: once it is there, it does", Sent(f, there), Where(f, there));
        }

        /// <summary>Along a long line: a man's own place counts, not the middle of the order.</summary>
        private static void Along()
        {
            var b = new MadeBattle();
            Formation f = b.Of(0);
            string told = string.Join(" | ", b.Say(MadeBattle.Order(b.Name(0), "\"along\": [[60, -60], [60, 60]], \"shape\": \"line\"")));
            if (BattleShaped.On(f) == null) { Check.That("stones: a line to stand along", false, told); return; }
            b.Walk(f);
            Vec2 mid = f.OrderPosition;
            Vec3 last = f.GetUnitsWithoutDetachedOnes().Select(a => a.Position).OrderByDescending(p => p.AsVec2.Distance(mid)).First();
            var pile = new Vec3(last.x + 2, last.y + 2, last.z);
            Check.That("stones: the end of a long line stands beside a pile, far from the line's middle, and sends men", mid.Distance(pile.AsVec2) > 40 && Sent(f, pile), Where(f, pile));
        }

        /// <summary>
        /// 200 archers and six barrels: once a frame's time is used up, or its look is put off, nothing more is found out about any pair in it. What comes before the first question to the game (a free
        /// place, a way that was looked for in vain) costs time as well, a thousand times over.
        /// </summary>
        private static void Late()
        {
            const int Men = 200, Barrels = 6;
            Type quivers = typeof(BattleSupplies).GetNestedType("Quivers", Any), barrel = typeof(BattleSupplies).GetNestedType("Barrel", Any);
            MethodInfo way = typeof(BattleSupplies).GetMethod("Way", Any);
            int Found(bool open, int asked, bool late)
            {
                var s = new BattleSupplies();
                object l = Activator.CreateInstance(quivers, true);
                var of = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(barrel));
                for (int b = 0; b < Barrels; b++) of.Add(Activator.CreateInstance(barrel, true));
                MadeBattle.Set(l, "Men", new Agent[Men]);
                MadeBattle.Set(l, "Rows", Enumerable.Range(0, Men).Select(m => new SupplyMan { Bow = true }).ToArray());
                MadeBattle.Set(l, "Barrels", of);
                MadeBattle.Set(s, "_open", open);
                MadeBattle.Set(s, "_asked", asked);
                ((Stopwatch)typeof(BattleSupplies).GetField("_clock", Any).GetValue(s)).Restart();
                if (late) Thread.Sleep(5);
                for (int m = 0; m < Men; m++) for (int b = 0; b < Barrels; b++) way.Invoke(s, new[] { l, m, b, (object)0f });
                return ((ICollection)quivers.GetField("Ways", Any).GetValue(l)).Count;
            }
            int put = Found(true, 0, false), over = Found(false, 1, true), first = Found(false, 0, true);
            Check.That("barrels: a look that is put off to the next frame finds out nothing more in this one", put == 0, put + " of " + Men * Barrels + " pairs");
            Check.That("barrels: nor when the frame's time is used up", over == 0, over + " of " + Men * Barrels + " pairs");
            Check.That("barrels: in a frame that is late from the start one pair is found out all the same, so that the look gets on", first == 1, first + " of " + Men * Barrels + " pairs");
        }
    }
}
