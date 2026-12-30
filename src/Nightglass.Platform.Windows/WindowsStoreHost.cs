using Microsoft.Win32;
using Nightglass.Contracts;
namespace Nightglass.Platform.Windows;

public sealed class WindowsStoreHost(Action<string> log) : IStoreHost
{
    static string Folder(Environment.SpecialFolder f) => Environment.GetFolderPath(f);
    public string ProgramData => Folder(Environment.SpecialFolder.CommonApplicationData);
    public string LocalAppData => Folder(Environment.SpecialFolder.LocalApplicationData);
    public string RoamingAppData => Folder(Environment.SpecialFolder.ApplicationData);
    public IReadOnlyList<string> DriveRoots => DriveInfo.GetDrives().Where(d => d.DriveType is DriveType.Fixed or DriveType.Removable && d.IsReady).Select(d => d.RootDirectory.FullName).ToList();
    public void Log(string message) => log(message);

    static RegistryKey? Open(string key)
    {
        var split = key.IndexOf('\\');
        var (hive, view) = key[..split] switch
        {
            "HKLM32" => (RegistryHive.LocalMachine, RegistryView.Registry32), "HKLM64" => (RegistryHive.LocalMachine, RegistryView.Registry64),
            "HKCU" => (RegistryHive.CurrentUser, RegistryView.Default), var other => throw new ArgumentException($"Unknown hive {other}")
        };
        using var root = RegistryKey.OpenBaseKey(hive, view);
        try { return root.OpenSubKey(key[(split + 1)..]); } catch (System.Security.SecurityException) { return null; }
    }
    public IReadOnlyList<string> RegistrySubKeys(string key) { using var k = Open(key); return k?.GetSubKeyNames() ?? []; }
    public string? RegistryValue(string key, string name) { using var k = Open(key); return k?.GetValue(name)?.ToString(); }
}
