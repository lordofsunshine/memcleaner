using MemCleaner.Localization;
using MemCleaner.Models;
using MemCleaner.Services;

var tests = new (string Name, Action Run)[]
{
    ("settings clamp values and reject unknown cleanup flags", TestSettingsClamp),
    ("memory snapshot calculates available and used memory", TestMemorySnapshot),
    ("human-readable values use the selected culture", TestHumanize),
    ("process exclusions are normalized and deduplicated", TestProcessExclusions),
    ("automatic cleanup stays disabled when requested", TestDisabledAutoClean),
    ("automatic cleanup requires two pressure readings", TestPressureReadings),
    ("automatic cleanup requires recovery before another threshold run", TestThresholdHysteresis),
    ("automatic cleanup applies a retry delay after failure", TestFailureRetryDelay),
    ("automatic cleanup rejects low reclaimable cache", TestLowReclaimableCache),
    ("automatic cleanup does not treat system working set as standby", TestSystemCacheAloneDoesNotTrigger)
};

var failed = 0;
foreach (var test in tests)
{
    try
    {
        test.Run();
        Console.WriteLine("PASS " + test.Name);
    }
    catch (Exception error)
    {
        failed++;
        Console.Error.WriteLine("FAIL " + test.Name + ": " + error.Message);
    }
}

Console.WriteLine(tests.Length - failed + "/" + tests.Length + " checks passed.");
return failed == 0 ? 0 : 1;

static void TestSettingsClamp()
{
    var settings = new AppSettings
    {
        IntervalMinutes = -10,
        ThresholdPercent = 120,
        CooldownMinutes = 0,
        Areas = (CleanupArea)0x7F,
        Language = "xx"
    };

    settings.Clamp();

    Equal(1, settings.IntervalMinutes);
    Equal(99, settings.ThresholdPercent);
    Equal(1, settings.CooldownMinutes);
    Equal(CleanupArea.WorkingSets | CleanupArea.StandbyList | CleanupArea.ModifiedPageList | CleanupArea.SystemFileCache, settings.Areas);
    Equal("system", settings.Language);

    var negativeAreas = new AppSettings { Areas = (CleanupArea)(-1) };
    negativeAreas.Clamp();
    Equal(CleanupArea.None, negativeAreas.Areas);
}

static void TestMemorySnapshot()
{
    var snapshot = new MemorySnapshot
    {
        TotalBytes = 16UL * 1024 * 1024 * 1024,
        AvailableBytes = 4UL * 1024 * 1024 * 1024
    };

    Equal(75d, snapshot.UsedPercent);
    Equal(25d, snapshot.AvailablePercent);
    Equal(0UL, new MemorySnapshot().UsedBytes);
}

static void TestHumanize()
{
    Loc.Apply(AppLanguage.English);
    Equal("2 KB", Humanize.Bytes(2048));
    Equal("1 MB", Humanize.Bytes(1024 * 1024));
}

static void TestProcessExclusions()
{
    var parsed = ProcessExclusionParser.Parse("chrome.exe, Edge; \"firefox.exe\";chrome");
    Equal(3, parsed.Count);
    True(parsed.Contains("chrome"));
    True(parsed.Contains("Edge"));
    True(parsed.Contains("firefox"));
    Equal(0, ProcessExclusionParser.Parse(" , ; ").Count);
}

static void TestDisabledAutoClean()
{
    var clock = new ManualTimeProvider();
    var service = new AutoCleanService(clock)
    {
        Settings = new AppSettings
        {
            AutoCleanEnabled = true,
            UseThreshold = true,
            UseInterval = true,
            Areas = CleanupArea.None
        }
    };

    clock.Advance(TimeSpan.FromMinutes(10));
    Equal<CleanupTrigger?>(null, service.Evaluate(PressureSnapshot()));

    service.Settings.Areas = CleanupArea.WorkingSets;
    service.Settings.AutoCleanEnabled = false;
    Equal<CleanupTrigger?>(null, service.Evaluate(PressureSnapshot()));
}

static void TestPressureReadings()
{
    var clock = new ManualTimeProvider();
    var service = CreateThresholdService(clock);
    clock.Advance(TimeSpan.FromMinutes(1));

    Equal<CleanupTrigger?>(null, service.Evaluate(PressureSnapshot()));
    clock.Advance(TimeSpan.FromSeconds(2));
    Equal<CleanupTrigger?>(CleanupTrigger.Threshold, service.Evaluate(PressureSnapshot()));
}

static void TestThresholdHysteresis()
{
    var clock = new ManualTimeProvider();
    var service = CreateThresholdService(clock);
    clock.Advance(TimeSpan.FromMinutes(1));
    service.Evaluate(PressureSnapshot());
    clock.Advance(TimeSpan.FromSeconds(2));
    Equal<CleanupTrigger?>(CleanupTrigger.Threshold, service.Evaluate(PressureSnapshot()));

    service.NotifyCleaned();
    clock.Advance(TimeSpan.FromMinutes(2));
    Equal<CleanupTrigger?>(null, service.Evaluate(PressureSnapshot()));
    Equal<CleanupTrigger?>(null, service.Evaluate(PressureSnapshot()));

    var recovered = new MemorySnapshot
    {
        TotalBytes = 8UL * 1024 * 1024 * 1024,
        AvailableBytes = 4UL * 1024 * 1024 * 1024,
        CachedBytes = 512UL * 1024 * 1024,
        StandbyBytes = 256UL * 1024 * 1024
    };
    Equal<CleanupTrigger?>(null, service.Evaluate(recovered));
    clock.Advance(TimeSpan.FromSeconds(2));
    Equal<CleanupTrigger?>(null, service.Evaluate(PressureSnapshot()));
    clock.Advance(TimeSpan.FromSeconds(2));
    Equal<CleanupTrigger?>(CleanupTrigger.Threshold, service.Evaluate(PressureSnapshot()));
}


static void TestFailureRetryDelay()
{
    var clock = new ManualTimeProvider();
    var service = CreateThresholdService(clock);
    clock.Advance(TimeSpan.FromMinutes(1));
    Equal<CleanupTrigger?>(null, service.Evaluate(PressureSnapshot()));
    clock.Advance(TimeSpan.FromSeconds(2));
    Equal<CleanupTrigger?>(CleanupTrigger.Threshold, service.Evaluate(PressureSnapshot()));

    service.NotifyFailed();
    clock.Advance(TimeSpan.FromSeconds(59));
    Equal<CleanupTrigger?>(null, service.Evaluate(PressureSnapshot()));
    clock.Advance(TimeSpan.FromSeconds(1));
    Equal<CleanupTrigger?>(null, service.Evaluate(PressureSnapshot()));
    clock.Advance(TimeSpan.FromSeconds(2));
    Equal<CleanupTrigger?>(CleanupTrigger.Threshold, service.Evaluate(PressureSnapshot()));
}

static void TestLowReclaimableCache()
{
    var clock = new ManualTimeProvider();
    var service = CreateThresholdService(clock);
    clock.Advance(TimeSpan.FromMinutes(1));
    var lowCache = new MemorySnapshot
    {
        TotalBytes = 8UL * 1024 * 1024 * 1024,
        AvailableBytes = 1UL * 1024 * 1024 * 1024,
        CachedBytes = 32UL * 1024 * 1024,
        StandbyBytes = 16UL * 1024 * 1024
    };

    for (var index = 0; index < 5; index++)
    {
        Equal<CleanupTrigger?>(null, service.Evaluate(lowCache));
        clock.Advance(TimeSpan.FromSeconds(2));
    }
}

static AutoCleanService CreateThresholdService(ManualTimeProvider clock)
{
    return new AutoCleanService(clock)
    {
        Settings = new AppSettings
        {
            AutoCleanEnabled = true,
            UseThreshold = true,
            UseInterval = false,
            ThresholdPercent = 85,
            CooldownMinutes = 1,
            Areas = CleanupArea.WorkingSets
        }
    };
}

static MemorySnapshot PressureSnapshot()
{
    return new MemorySnapshot
    {
        TotalBytes = 8UL * 1024 * 1024 * 1024,
        AvailableBytes = 1UL * 1024 * 1024 * 1024,
        CachedBytes = 512UL * 1024 * 1024,
        StandbyBytes = 256UL * 1024 * 1024
    };
}

static void True(bool value)
{
    if (!value)
    {
        throw new InvalidOperationException("Expected true, received false.");
    }
}

static void Equal<T>(T expected, T actual)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
    {
        throw new InvalidOperationException("Expected " + expected + ", received " + actual + ".");
    }
}

static void TestSystemCacheAloneDoesNotTrigger()
{
    var clock = new ManualTimeProvider();
    var service = CreateThresholdService(clock);
    clock.Advance(TimeSpan.FromMinutes(1));
    var cacheWithoutStandby = new MemorySnapshot
    {
        TotalBytes = 8UL * 1024 * 1024 * 1024,
        AvailableBytes = 1UL * 1024 * 1024 * 1024,
        CachedBytes = 1024UL * 1024 * 1024,
        StandbyBytes = 16UL * 1024 * 1024
    };

    for (var index = 0; index < 5; index++)
    {
        Equal<CleanupTrigger?>(null, service.Evaluate(cacheWithoutStandby));
        clock.Advance(TimeSpan.FromSeconds(2));
    }
}

sealed class ManualTimeProvider : TimeProvider
{
    private long _timestamp;

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override long GetTimestamp() => _timestamp;

    public void Advance(TimeSpan value) => _timestamp += value.Ticks;
}

