using System.Globalization;
using Nightglass.Core.Performance;
namespace Nightglass.Core.Device;

/// <summary>
/// The power modes that Lenovo builds into its gaming devices: 1 quiet, 2 balanced, 3 performance. They set how many watts the
/// processor may draw and how the fan runs, the same as in Lenovo's own program. No Late Fees uses them in the same way.
/// </summary>
public static class DevicePower
{
    /// <summary>Everything above "performance" that LAUNCHR has is the same mode to the device.</summary>
    public static int ModeOf(PerformanceProfile p) => p switch { PerformanceProfile.BatterySaver => 1, PerformanceProfile.Balanced => 2, _ => 3 };
    public static PerformanceProfile? ProfileOf(int mode) => mode switch { 1 => PerformanceProfile.BatterySaver, 2 => PerformanceProfile.Balanced, 3 => PerformanceProfile.Performance, _ => null };
    public static readonly IReadOnlyList<PerformanceProfile> Profiles = [PerformanceProfile.BatterySaver, PerformanceProfile.Balanced, PerformanceProfile.Performance];

    /// <summary>What the maker gives for each mode. Null for devices whose numbers are not known.</summary>
    public static int? Watts(DeviceModel device, int mode) => device switch
    {
        { LegionGoS: true } => mode switch { 1 => 8, 2 => 16, 3 => 25, _ => null },
        { LegionGo: true } => mode switch { 1 => 8, 2 => 15, 3 => 20, _ => null },
        { SteamDeck: true } => mode switch { 1 => 8, 2 => 12, 3 => 15, _ => null }, // on Linux, where launchr-power sets them
        _ => null
    };

    // The conversation with the service, one line each way: "?" or a number, answered by the mode that is set now, or "-" without one.
    public const string Pipe = "nightglass-power";
    /// <summary>0 asks for the mode. Null for anything that is not a request.</summary>
    public static int? ReadRequest(string line) => line.Trim() switch { "?" => 0, "1" => 1, "2" => 2, "3" => 3, _ => null };
    public static string Request(int? mode) => mode is { } m ? m.ToString(CultureInfo.InvariantCulture) : "?";
    public static string Answer(int? mode) => mode is { } m ? m.ToString(CultureInfo.InvariantCulture) : "-";
    public static int? ReadAnswer(string? line) => int.TryParse(line, NumberStyles.None, CultureInfo.InvariantCulture, out var m) ? m : null;
}

/// <param name="Model">Lenovo writes its type number here, such as 83L3.</param>
/// <param name="Family">The name that people know, such as "Legion Go S 8APU1".</param>
public sealed record DeviceModel(string Maker, string Model, string Family)
{
    bool Lenovo => Maker.Contains("lenovo", StringComparison.OrdinalIgnoreCase);
    bool Named(string name) => Family.Contains(name, StringComparison.OrdinalIgnoreCase);
    bool Type(params string[] types) => types.Any(t => Model.StartsWith(t, StringComparison.OrdinalIgnoreCase));
    public bool LegionGoS => Lenovo && (Named("Legion Go S") || Type("83L3", "83N6", "83Q2", "83Q3"));
    public bool LegionGo => Lenovo && !LegionGoS && (Named("Legion Go") || Type("83E1", "83N0", "83N1"));

    public bool SteamDeck => Maker == "Valve" && Model is "Jupiter" or "Galileo";

    /// <summary>Buttons that only this device has, with the names that are printed on it or stand in its manual.</summary>
    public IReadOnlyList<(string Button, string Name)> Buttons => LegionGoS
        ? [(Input.KnownPads.LegionL, "Legion L"), (Input.KnownPads.LegionR, "Legion R"), (Input.KnownPads.BackLeft, "Y1"), (Input.KnownPads.BackRight, "Y2")]
        : SteamDeck ? [(Input.KnownPads.Guide, "Steam"), (Input.KnownPads.LegionL, "•••"), (Input.KnownPads.BackLeft, "L4"), (Input.KnownPads.BackRight, "R4"), (Input.KnownPads.LowerLeft, "L5"), (Input.KnownPads.LowerRight, "R5")] : [];
}
