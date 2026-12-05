namespace MemCleaner.Models;

public sealed class CleanResult
{
    public ulong AvailableIncreaseBytes { get; init; }
    public TimeSpan Duration { get; init; }
    public bool Succeeded { get; init; }
    public bool Cancelled { get; init; }
    public int CompletedAreas { get; init; }
    public IReadOnlyList<string> Errors { get; init; } = Array.Empty<string>();
}
