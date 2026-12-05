namespace MemCleaner.Models;

public sealed class CleanupRecord
{
    public DateTime Timestamp { get; set; }
    public double AvailableIncreaseBytes { get; set; }
    public double DurationSeconds { get; set; }
    public CleanupTrigger Trigger { get; set; }
}
