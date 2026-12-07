namespace BannerlordAgents
{
    /// <summary>The autopilot's status rules on plain values (Dec 7), apart from Autopilot, which holds game objects, so the smoke test runs them.</summary>
    internal static class AutopilotRules
    {
        /// <summary>How long after a save the status still says busy: the game's memory falls back from the save's peak within seconds.</summary>
        public const double SettleSeconds = 20;

        /// <summary>
        /// What the status's busy field says of saving (KNOWN-FAULTS 62: the run's daily save had no job, so the status said nothing busy while the memory check read the
        /// save's own peak, 20,267 MB against 18,714 MB 44 s before): a save under way, its orders file still being written, or a save just over; null otherwise.
        /// </summary>
        public static string SaveBusy(bool saving, string name, bool writesPending, double secondsSinceSave)
            => saving ? "saving" + (string.IsNullOrEmpty(name) ? "" : " " + name)
               : writesPending ? "writing the save's orders file"
               : secondsSinceSave >= 0 && secondsSinceSave < SettleSeconds ? "a save just ended: its memory settles"
               : null;
    }
}
