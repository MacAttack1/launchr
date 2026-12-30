using System.Diagnostics;
using Nightglass.Contracts;
using Nightglass.Core.Infrastructure;
using Nightglass.Core.Performance;
namespace Nightglass.Platform.Windows;

public static class Power
{
    public static void Do(PowerAction action)
    {
        static void Shutdown(string arguments) => Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "shutdown.exe"), arguments) { CreateNoWindow = true, UseShellExecute = false })?.Dispose();
        switch (action)
        {
            case PowerAction.Sleep: if (!Native.SetSuspendState(false, false, false)) throw new System.ComponentModel.Win32Exception(); break;
            case PowerAction.Restart: Shutdown("/r /t 0"); break;
            case PowerAction.ShutDown: Shutdown("/s /t 0"); break;
            case PowerAction.SignOut: Shutdown("/l"); break;
            case PowerAction.RestartToRecovery: Shutdown("/r /o /t 0"); break;
        }
    }
}

public sealed record PowerBackup(Guid Scheme, Dictionary<Guid, uint> Mains, Dictionary<Guid, uint> Battery);

/// <summary>Writes a profile into the active power plan. The first change saves the plan's own values.</summary>
public sealed class PowerPlan(string backupPath, Action<string> log)
{
    static Guid? Active()
    {
        if (Native.PowerGetActiveScheme(0, out var p) != 0) return null;
        try { return System.Runtime.InteropServices.Marshal.PtrToStructure<Guid>(p); } finally { Native.LocalFree(p); }
    }

    public bool Apply(PerformanceProfile profile)
    {
        if (Active() is not { } scheme) return false;
        var backup = JsonStore.Load<PowerBackup?>(backupPath, () => null);
        if (backup is not null && backup.Scheme != scheme) { Restore(activate: false); backup = null; } // the user picked another plan
        if (backup is null)
        {
            backup = new(scheme, [], []);
            foreach (var g in PerformanceProfiles.Managed)
                if (Native.PowerReadACValueIndex(0, scheme, PerformanceProfiles.Processor, g, out var ac) == 0 && Native.PowerReadDCValueIndex(0, scheme, PerformanceProfiles.Processor, g, out var dc) == 0)
                    (backup.Mains[g], backup.Battery[g]) = (ac, dc);
            JsonStore.Save(backupPath, backup);
        }
        // Settings this processor does not have were not backed up, and are not written either.
        var ok = true;
        foreach (var s in PerformanceProfiles.For(profile).Where(s => backup.Mains.ContainsKey(s.Setting)))
            if (Write(scheme, s.Setting, s.OnMains, s.OnBattery) is not 0 and var error) { log($"{s.Name} not changed, error {error}"); ok = false; }
        return Native.PowerSetActiveScheme(0, scheme) == 0 && ok;
    }

    public bool Restore(bool activate = true)
    {
        if (JsonStore.Load<PowerBackup?>(backupPath, () => null) is not { } b) return true;
        var ok = b.Mains.All(p => Write(b.Scheme, p.Key, p.Value, b.Battery[p.Key]) == 0);
        if (activate && Active() == b.Scheme) ok &= Native.PowerSetActiveScheme(0, b.Scheme) == 0;
        if (ok) { File.Delete(backupPath); File.Delete(backupPath + ".bak"); }
        return ok;
    }

    static uint Write(Guid scheme, Guid setting, uint ac, uint dc) =>
        Native.PowerWriteACValueIndex(0, scheme, PerformanceProfiles.Processor, setting, ac) is not 0 and var e ? e
        : Native.PowerWriteDCValueIndex(0, scheme, PerformanceProfiles.Processor, setting, dc);
}
