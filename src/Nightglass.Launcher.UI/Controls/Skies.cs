using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
namespace Nightglass.Launcher.UI.Controls;

/// <summary>Colour themes. Every brush in Theme.axaml is one shared object, so changing its colour repaints the whole interface.</summary>
public sealed record Sky(string Id, string Name, Color Deep, Color Raised, Color Lamp, Color OnLamp, Color High, Color Horizon)
{
    static Color C(string s) => Color.Parse(s);
    public static readonly IReadOnlyList<Sky> All =
    [
        new("Midwatch", "Midwatch", C("#090D22"), C("#1D2650"), C("#8FEBD2"), C("#062019"), C("#070A1C"), C("#3B4FA6")),
        new("Aurora", "Aurora", C("#04151A"), C("#113640"), C("#B9F08A"), C("#0D2206"), C("#03101A"), C("#17806F")),
        new("Ember", "Ember", C("#1A0C17"), C("#40203A"), C("#FFB584"), C("#2E1204"), C("#140817"), C("#A8415C")),
        new("Moonless", "Moonless", C("#000000"), C("#1B1D22"), C("#E9ECF3"), C("#0A0B0D"), C("#000000"), C("#23262E")),
    ];
    public static Sky Current { get; private set; } = All[0];
    public static event Action? Changed;

    public static void Use(string id)
    {
        Current = All.FirstOrDefault(s => s.Id == id) ?? All[0];
        void Set(string name, Color c) { if (Application.Current!.FindResource(name) is SolidColorBrush b) b.Color = c; }
        Set("Deep", Current.Deep); Set("Signal", Current.Lamp); Set("OnSignal", Current.OnLamp);
        Set("Raised", Color.FromArgb(0xB0, Current.Raised.R, Current.Raised.G, Current.Raised.B));
        Set("Hover", Current.Raised);
        Set("Glass", Color.FromArgb(0x8C, Current.Raised.R, Current.Raised.G, Current.Raised.B));
        Set("Panel", Color.FromArgb(0xF2, Current.Deep.R, Current.Deep.G, Current.Deep.B));
        Changed?.Invoke();
    }
}
