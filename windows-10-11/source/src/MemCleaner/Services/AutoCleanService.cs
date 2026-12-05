using MemCleaner.Models;

namespace MemCleaner.Services;

public sealed class AutoCleanService
{
    private const double MinimumSecondsBeforeFirstClean = 45;
    private const double ThresholdHysteresis = 5;
    private const ulong MinimumStandbyForThreshold = 128UL * 1024 * 1024;
    private const ulong MinimumStandbyForInterval = 64UL * 1024 * 1024;
    private const int RequiredPressureReadings = 2;

    private readonly TimeProvider _timeProvider;
    private long _lastCleanTimestamp;
    private long _lastAttemptTimestamp;
    private bool _thresholdArmed = true;
    private int _pressureReadings;

    public AutoCleanService(TimeProvider? timeProvider = null)
    {
        _timeProvider = timeProvider ?? TimeProvider.System;
        _lastCleanTimestamp = _timeProvider.GetTimestamp();
        _lastAttemptTimestamp = _lastCleanTimestamp;
    }

    public AppSettings Settings { get; set; } = AppSettings.CreateDefault();
    public bool IsBusy { get; set; }

    public CleanupTrigger? Evaluate(MemorySnapshot snapshot)
    {
        if (!Settings.AutoCleanEnabled || IsBusy || Settings.Areas == CleanupArea.None)
        {
            _pressureReadings = 0;
            return null;
        }

        var elapsed = _timeProvider.GetElapsedTime(_lastCleanTimestamp);
        var sinceAttempt = _timeProvider.GetElapsedTime(_lastAttemptTimestamp);
        if (elapsed.TotalSeconds < MinimumSecondsBeforeFirstClean || sinceAttempt.TotalSeconds < 60)
        {
            return null;
        }

        var reclaimable = snapshot.StandbyBytes;
        var pressure = snapshot.UsedPercent >= Settings.ThresholdPercent
            && snapshot.AvailablePercent <= 100 - Settings.ThresholdPercent
            && reclaimable >= MinimumStandbyForThreshold;

        if (!pressure)
        {
            _pressureReadings = 0;
        }
        else
        {
            _pressureReadings = Math.Min(RequiredPressureReadings, _pressureReadings + 1);
        }

        if (Settings.UseThreshold)
        {
            if (!_thresholdArmed && snapshot.UsedPercent <= Settings.ThresholdPercent - ThresholdHysteresis)
            {
                _thresholdArmed = true;
                _pressureReadings = 0;
            }

            if (_thresholdArmed
                && _pressureReadings >= RequiredPressureReadings
                && elapsed.TotalMinutes >= Settings.CooldownMinutes)
            {
                _thresholdArmed = false;
                _lastAttemptTimestamp = _timeProvider.GetTimestamp();
                return CleanupTrigger.Threshold;
            }
        }

        if (Settings.UseInterval
            && elapsed.TotalMinutes >= Settings.IntervalMinutes
            && reclaimable >= MinimumStandbyForInterval)
        {
            _lastAttemptTimestamp = _timeProvider.GetTimestamp();
            return CleanupTrigger.Interval;
        }

        return null;
    }

    public void NotifyCleaned()
    {
        _lastCleanTimestamp = _timeProvider.GetTimestamp();
        _lastAttemptTimestamp = _lastCleanTimestamp;
        _thresholdArmed = false;
        _pressureReadings = 0;
    }

    public void NotifyFailed()
    {
        _lastAttemptTimestamp = _timeProvider.GetTimestamp();
        _thresholdArmed = true;
        _pressureReadings = 0;
    }
}
