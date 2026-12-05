namespace MemCleanerLegacy
{
    internal static class CleanupThresholds
    {
        public const ulong HistoryBytes = 1024UL * 1024;
        public const ulong NotificationBytes = 32UL * 1024 * 1024;
        public const ulong MinimumStandbyForInterval = 64UL * 1024 * 1024;
        public const ulong MinimumStandbyForThreshold = 128UL * 1024 * 1024;
    }
}
