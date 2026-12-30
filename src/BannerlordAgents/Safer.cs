namespace BannerlordAgents
{
    /// <summary>The numbers of the safer orders that are no order's own option (Dec 30; the settings orders.reach-*, .limit-hours, .begin-*).</summary>
    internal static class Safer
    {
        /// <summary>How many hours of march away an enemy may stand and still be within reach, where nothing names another number (orders.reach-march).</summary>
        public static double ReachHours = 24;
        /// <summary>For how long after he was last seen an enemy counts within reach, where he was then (orders.reach-seen).</summary>
        public static double SeenHours = 24;
        /// <summary>How near to a place a lord of ours stands there, in map units: as the orders count a lord as being at a siege or a gathering.</summary>
        public const double There = 6;
        /// <summary>For how many hourly looks running a limit for pulling back must be reached (orders.limit-hours).</summary>
        public static double LimitHours = 3;
        /// <summary>How long an order may take to begin (orders.begin-hours), and how much nearer its lord must have come (orders.begin-nearer).</summary>
        public static double BeginHours = 6, BeginNearer = 2;
    }
}
