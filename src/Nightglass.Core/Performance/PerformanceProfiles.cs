namespace Nightglass.Core.Performance;

public enum PerformanceProfile { BatterySaver, Balanced, Performance, MaximumPerformance }

/// <summary>One processor power setting, written to the active Windows power plan.</summary>
/// <param name="Setting">GUID inside the processor subgroup.</param>
public sealed record PowerSetting(string Name, Guid Setting, uint OnMains, uint OnBattery);

/// <summary>
/// Profiles are built from documented Windows power settings, so they behave the same on every device
/// and are undone by restoring the saved values. They do not touch voltages, vendor power limits or services.
/// </summary>
public static class PerformanceProfiles
{
    public static readonly Guid Processor = new("54533251-82be-4824-96c1-47b60b740d00");
    /// <summary>0 favours speed, 100 favours battery.</summary>
    public static readonly Guid EnergyPreference = new("36687f9e-e3a5-4dbf-b1dc-15eb381c6863");
    public static readonly Guid BoostMode = new("be337238-0d82-4146-a960-4f3749d470c7");
    public static readonly Guid MinimumState = new("893dee8e-2bef-41e0-89c6-b55d0929964c");
    public static readonly Guid MaximumState = new("bc5038f7-23e0-4960-96da-33abaf5935ec");
    public static IReadOnlyList<Guid> Managed => [EnergyPreference, BoostMode, MinimumState, MaximumState];

    // Boost modes: 0 off, 1 enabled, 2 aggressive, 3 efficient, 4 efficient aggressive.
    public static IReadOnlyList<PowerSetting> For(PerformanceProfile profile) => profile switch
    {
        // Boost off keeps the CPU at base clocks, which leaves more of a shared power budget to the GPU.
        PerformanceProfile.BatterySaver => Build(epp: (60, 85), boost: (3, 0), min: 5, max: (100, 85)),
        PerformanceProfile.Balanced => Build((33, 50), (3, 3), 5, (100, 100)),
        PerformanceProfile.Performance => Build((10, 25), (2, 4), 5, (100, 100)),
        // The minimum stays well under 100: pinning clocks adds heat and rarely adds frames.
        PerformanceProfile.MaximumPerformance => Build((0, 0), (2, 2), 50, (100, 100)),
        _ => throw new ArgumentOutOfRangeException(nameof(profile))
    };

    static PowerSetting[] Build((uint, uint) epp, (uint, uint) boost, uint min, (uint, uint) max) =>
    [
        new("Energy preference", EnergyPreference, epp.Item1, epp.Item2),
        new("Boost mode", BoostMode, boost.Item1, boost.Item2),
        new("Minimum processor state", MinimumState, min, 5),
        new("Maximum processor state", MaximumState, max.Item1, max.Item2),
    ];
}
