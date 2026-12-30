using Nightglass.Core.Infrastructure;
namespace Nightglass.Core.Modes;

public sealed record BootState(int UnconfirmedStarts = 0, string? WindowsBuild = null);

/// <summary>
/// Counts session starts that never reached a working launcher. After <see cref="MaxUnconfirmedStarts"/>
/// of them in a row the next start goes to the desktop, so a broken launcher cannot trap the user.
/// </summary>
public sealed class BootGuard(string statePath)
{
    public const int MaxUnconfirmedStarts = 2;

    /// <summary>Call once at session start, before the launcher runs. Returns false to use the desktop.</summary>
    public bool TryBegin()
    {
        var state = Load();
        if (state.UnconfirmedStarts >= MaxUnconfirmedStarts)
        {
            // Reset, so that the start after this one tries Gaming Mode again.
            JsonStore.Save(statePath, state with { UnconfirmedStarts = 0 });
            return false;
        }
        JsonStore.Save(statePath, state with { UnconfirmedStarts = state.UnconfirmedStarts + 1 });
        return true;
    }

    public void ConfirmHealthy() => JsonStore.Save(statePath, Load() with { UnconfirmedStarts = 0 });

    /// <summary>Records the Windows build. True when it differs from the last start (a Windows update happened).</summary>
    public bool WindowsChanged(string build)
    {
        var state = Load();
        if (state.WindowsBuild == build) return false;
        JsonStore.Save(statePath, state with { WindowsBuild = build });
        return state.WindowsBuild is not null;
    }

    BootState Load() => JsonStore.Load(statePath, () => new BootState());
}
