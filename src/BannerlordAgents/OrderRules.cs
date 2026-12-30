using System;

namespace BannerlordAgents
{
    /// <summary>
    /// The order door's and the hourly order checks' decisions on plain values (Dec 7, the frozen runs' faults), kept apart from Orders, which holds game objects,
    /// so the smoke test runs the very rules the game's thread asks. Game-free; any thread.
    /// </summary>
    internal static class OrderRules
    {
        /// <summary>
        /// Does a recruiting tour stay where it is because of a siege (Dec 30, recruit.in-a-siege)? here: the castle or town the lord is inside (null: none); named: the first place his order
        /// names; onward: his tour has gone on from that place, so the stops are its own choice. An order that names another place, where he hasn't been yet, still takes him out.
        /// </summary>
        public static bool TourStays(string here, bool besieged, string named, bool onward) => here != null && besieged && (onward || named == here);

        /// <summary>In-game hours without getting closer, and standing still, before "order stuck" (Orders.StuckHours).</summary>
        public const double StuckHours = 6;

        /// <summary>The "order fought" alarm comes at most once in this many in-game hours for one order (KNOWN-FAULTS 8).</summary>
        public const double FightAlarmEveryHours = 24;

        /// <summary>
        /// A village stop is reached within this distance of its gate (KNOWN-FAULTS 45): a looted village cannot be entered, so the game leaves a lord standing at its
        /// edge, 1.0 from the gate in the doctrine run's example; the tools' own "arrived" counts within 2 (Runner.Arrived).
        /// </summary>
        public const float VillageEdge = 2f;

        /// <summary>
        /// KNOWN-FAULTS 8 (Alenon, run 20261205-1200-C2, days 125-141: his hold given again 152 times "by the game's army logic"): a lord who leads an army and
        /// whose order holds him takes the army's own move. The game's army logic moves its leader to gather and keep its parties together, and giving the hold again
        /// every time it does fights it; his order still runs its rules each hour and gives him a new move when they call for one.
        /// </summary>
        public static bool TakesArmyMove(string verb, bool leadsArmy) => leadsArmy && verb == "hold";

        /// <summary>
        /// KNOWN-FAULTS 8: "something keeps turning him from the order" fires once for a move given again 3 times in StuckHours, and at most once a day for one order
        /// (the once-only mark was cleared at every new move, so it fired every day for 16 days).
        /// </summary>
        public static bool FightAlarmDue(int givenAgainLately, bool alarmedThisMove, double lastAlarmAt, double now)
            => givenAgainLately >= 3 && !alarmedThisMove && (double.IsNaN(lastAlarmAt) || now - lastAlarmAt >= FightAlarmEveryHours - 1e-6);

        /// <summary>What a lord spends on food at one market at most (orders.food): half the gold he has when he comes.</summary>
        public static int FoodPurse(int gold) => Math.Max(0, gold) / 2;

        /// <summary>The number of the ruler's message an answer's file answers ("chat-12.json": 12); null for any other file.</summary>
        public static int? ChatOf(string file)
        {
            const string head = "chat-", tail = ".json";
            string name = System.IO.Path.GetFileName(file ?? "");
            return name.Length > head.Length + tail.Length && name.StartsWith(head, StringComparison.OrdinalIgnoreCase) && name.EndsWith(tail, StringComparison.OrdinalIgnoreCase)
                   && int.TryParse(name.Substring(head.Length, name.Length - head.Length - tail.Length), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int n) ? n : (int?)null;
        }

        /// <summary>
        /// Does a lord who stands in a place he may recruit in take its volunteers now (orders.volunteers): when he arrives, and again every so many hours while he stays? Not one on the recruit
        /// order, which sweeps by itself, nor a guard of a group on their loop, who take them in turns (inside a shelter there are no turns).
        /// </summary>
        /// <param name="sinceHere">Hours since he last took them in this very place; NaN when he has just come.</param>
        public static bool TakesVolunteers(bool recruiting, bool guardOfGroup, string verb, double sinceHere, double every)
            => !recruiting && !(guardOfGroup && verb != "enter") && (double.IsNaN(sinceHere) || sinceHere >= every);

        /// <summary>
        /// KNOWN-FAULTS 27 and 58: the hours the stuck check must not count: the lord is in a battle, besieges a place his order does not, sits inside a holding under
        /// siege, or is bound into a holding under siege (it cannot be entered while the siege lasts). Its clocks move forward over them.
        /// </summary>
        public static bool ClocksStand(bool inBattle, bool besiegingAnother, bool insideBesieged, bool boundIntoBesieged)
            => inBattle || besiegingAnother || insideBesieged || boundIntoBesieged;

        /// <summary>
        /// One hour of the stuck check (Orders.Progress): true when the "order stuck" alarm is due now. No progress for StuckHours, away from the target (more than 4)
        /// and standing still (within a unit) as long, is stuck; while the clocks stand (ClocksStand), both clocks and the best distance start again from this hour,
        /// so a lord coming out of a battle of 10 hours is not "stuck" in his first hour out (Feren, day 121).
        /// </summary>
        public static bool StuckHour(float d, float x, float y, bool clocksStand, double now, ref float best, ref double lastProgressAt,
                                     ref bool hasSpot, ref float spotX, ref float spotY, ref double lastMovedAt, ref bool alarmed)
        {
            if (clocksStand)
            {
                best = d;
                lastProgressAt = now;
                lastMovedAt = now;
                hasSpot = true;
                spotX = x;
                spotY = y;
                return false;
            }
            float dx = x - spotX, dy = y - spotY;
            if (!hasSpot || Math.Sqrt(dx * dx + dy * dy) > 1f)
            {
                hasSpot = true;
                spotX = x;
                spotY = y;
                lastMovedAt = now;
            }
            if (d < best - 0.5f)
            {
                best = d;
                lastProgressAt = now;
                alarmed = false;
                return false;
            }
            if (d > 4f && now - lastProgressAt >= StuckHours && now - lastMovedAt >= StuckHours && !alarmed)
            {
                alarmed = true;
                return true;
            }
            return false;
        }

        /// <summary>KNOWN-FAULTS 45: a lord outside a village and within VillageEdge of its gate stands at it: his stop there is reached (looted or not).</summary>
        public static bool AtVillageEdge(bool isVillage, bool inside, float distanceToGate) => isVillage && !inside && distanceToGate <= VillageEdge;

        /// <summary>
        /// KNOWN-FAULTS 30: the recruit order's "too little gold" ending with the price that counts (day 34: "he has too little gold: 3,075, and the game keeps a lord
        /// from recruiting below 3,050" read as gold above the floor; the game's test is his gold less the recruit's price against the floor). cheapest: the price of the
        /// cheapest volunteer within reach his gold kept him from, -1 when not known.
        /// </summary>
        public static string TooLittleGold(int gold, int cheapest, int floor)
            => "volunteers are within reach, but he has too little gold: " + Text.N(gold)
               + (cheapest >= 0 ? ", and the cheapest of them costs " + Text.N(cheapest) + "; the game keeps a lord from recruiting when paying would leave him below " + Text.N(floor)
                                : ", and the game keeps a lord from recruiting below " + Text.N(floor));

        /// <summary>
        /// Dec 23 (the series runs: 10 sieges lifted by the siege order given again to the very lord who had laid them): does a new order leave its lord besieging until
        /// its run gives its own first move? Every new order first holds its lord, and the game throws a besieger whose standing move is not to besiege out of his camp at
        /// its next siege tick (1.4.8, BesiegerCamp.CheckBesiegerPartiesAndMakeThemLeave). Only our siege order for the very place he is camped at keeps him there; any
        /// other order takes him out of the camp, as it is meant to. at: the order's place; besieging: the place he is camped at as the game has it now, null for none.
        /// </summary>
        public static bool StaysInCamp(bool ourSiegeOrder, string at, string besieging) => ourSiegeOrder && at != null && at == besieging;

        /// <summary>
        /// Dec 24: the fingerprint of one of our own orders' definitions, to tell an order that runs by an older one, carried on from a save (null for an agent's own tool,
        /// whose version is part of its order's signature). Line ends don't count: they follow the machine that built the module.
        /// </summary>
        public static string DefinitionOf(string author, string json) => author == "ours" && json != null ? RecordFiles.Hash(json.Replace("\r", "")) : null;
        public static string DefinitionOf(Tools.ToolDef def) => def == null ? null : DefinitionOf(def.Author, def.Json);

        /// <summary>
        /// KNOWN-FAULTS 36 and 43: why a join order is refused when given, or null. A ruler is never called into another lord's army (the game's rule), a lord who leads
        /// an army of his own cannot join another, and a lord who leads no army has none to join unless a gather in the same answer forms one under him (it was taken
        /// with 3 hours' grace and failed: 11 lords "marches to join Aragorn's army" on day 23 of the doctrine run, Aragorn leading none).
        /// </summary>
        public static string JoinRefusal(string lord, bool lordRules, bool lordLeadsArmy, string target, bool targetLeadsArmy, bool gatherInAnswer)
        {
            if (lordRules) return lord + " rules the realm, and the game never calls a ruler into another lord's army, so he cannot join one";
            if (lordLeadsArmy) return lord + " leads an army of his own: break it up first (disband) before he joins another";
            if (!targetLeadsArmy && !gatherInAnswer) return target + " leads no army, and this answer forms none under him (gather), so there is no army to join";
            return null;
        }
    }
}
