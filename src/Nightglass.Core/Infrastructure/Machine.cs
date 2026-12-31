namespace Nightglass.Core.Infrastructure;

/// <summary>
/// The few things that differ between Windows and Linux inside the shared code. The Linux programs set these when they
/// start. Everything else goes through the interfaces, and tests keep the Windows answers wherever they run.
/// </summary>
public static class Machine
{
    public static bool Linux { get; set; }
    /// <summary>The drive, or on Linux the place where it is mounted, that holds a path.</summary>
    public static Func<string, string?> DriveOf { get; set; } = p => Path.GetPathRoot(p);
}
