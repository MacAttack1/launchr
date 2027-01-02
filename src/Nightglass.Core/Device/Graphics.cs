namespace Nightglass.Core.Device;

/// <summary>Whether a game waits for the screen before it shows a picture. Without waiting, pictures can tear.</summary>
public enum Tearing { GameDecides, Allowed, Never }

/// <summary>What the graphics driver and the screen offer. Null for what they do not.</summary>
public sealed record GraphicsState
{
    /// <summary>Pictures in a second at most. 0 while there is no limit.</summary>
    public int? FrameLimit { get; init; }
    public int LeastLimit { get; init; } = 30;
    public int MostLimit { get; init; } = 60;
    /// <summary>The screen follows the game's frame rate.</summary>
    public bool? Vrr { get; init; }
    public Tearing? Tearing { get; init; }
    public bool? Hdr { get; init; }
    /// <summary>True when AMD's driver answered, so that what is missing is missing in the device and not in the driver.</summary>
    public bool Driver { get; init; }
}
public enum GraphicsSetting { FrameLimit, Vrr, Tearing, Hdr }

/// <summary>What another program plays right now.</summary>
public sealed record MediaNow(string Title, string Artist, string Program, bool Playing);
public enum MediaStep { PlayPause, Next, Previous }
