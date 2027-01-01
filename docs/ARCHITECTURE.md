# Architecture

## The main decision: how Gaming Mode replaces the desktop

| Option | Result |
|---|---|
| **Per-user Winlogon shell** | **Chosen.** Works on every edition, affects one account, is one registry value, and is undone by deleting it |
| Shell Launcher | Microsoft supports it only on [Enterprise, Education and IoT Enterprise](https://learn.microsoft.com/en-us/windows/configuration/shell-launcher). Most gaming PCs and handhelds have Home or Pro |
| Assigned Access (kiosk) | Made for one locked-down app. Would block the desktop and most games |
| Xbox mode home app | Microsoft [says](https://learn.microsoft.com/en-za/answers/questions/5582690/expose-the-means-to-register-an-app-as-an-option-f) only device makers can set the home app. Existing workarounds need developer mode and a temporary trusted certificate |
| Launcher in the startup folder | The desktop would show first |

The per-user shell value is long-standing Windows behaviour, but Microsoft does not document it as a supported kiosk
method on Home and Pro. A Windows update could change it. If that happens the device starts to the normal desktop.

Explorer only becomes the desktop when it is the configured shell. So entering Desktop Mode clears the value, starts
Explorer, waits for the taskbar and puts the value back. If power fails in between, the next start shows the desktop.

## Programs

```
Winlogon
  └─ Nightglass.Session.exe     the shell. No interface. Owns mode, buttons, game launching, crash recovery
       ├─ Nightglass.Launcher.exe    interface and quick menu (JSON lines over a pipe only this user can open)
       ├─ explorer.exe         Desktop Mode only
       └─ games
Nightglass.Service.exe          LocalSystem watchdog, updater, frame times
  ├─ PresentMon.exe          only while the performance overlay is on
  └─ Nightglass.Sensors.exe  the same; apart, so that a fault in a graphics driver cannot stop the watchdog
Nightglass.Setup.exe            install, uninstall, plan, status
```

The shell is separate from the launcher, so a launcher crash loses neither the game nor the way back.

| Brief's component | Where |
|---|---|
| Gaming Launcher, Quick Access Overlay, System Settings | `Nightglass.Launcher.UI`, `Nightglass.Launcher` |
| Game Library Manager | `Nightglass.Core/Library` |
| Storefront Integration Framework | `Nightglass.Contracts/Stores.cs`, `Nightglass.Core/Stores` |
| Downloads and store accounts | `Nightglass.Core/Downloads`, sign-in window in `Nightglass.SignIn` |
| Operating Mode Manager | `Nightglass.Core/Modes`, `Nightglass.Session` |
| Hardware Input Manager | `Nightglass.Core/Input`, `Nightglass.Platform.Windows/InputSources.cs` |
| Performance Manager | `Nightglass.Core/Performance`, `Nightglass.Platform.Windows/Power.cs` |
| Performance overlay | `Nightglass.Launcher.UI/Overlay.cs`, `Hud.cs` and `Frames.cs` in `Nightglass.Core/Performance`, `Nightglass.Service/FrameServer.cs`, `Nightglass.Sensors`, `Counters.cs` in `Nightglass.Platform.Windows` |
| Themes | `Nightglass.Core/Themes`, one Home per layout in `Nightglass.Launcher.UI/Screens/Homes`, glass blocks in `Controls/Glass3D.cs`, see [THEMES](THEMES.md) |
| Menu music and sound packs | `Nightglass.Core/Music`, `MusicPlayer.cs` in `Nightglass.Platform.Windows`, see [SOUNDS](SOUNDS.md) |
| Windows Shell Integration | `Nightglass.Platform.Windows/ExplorerShell.cs` |
| Recovery and Diagnostics | `BootGuard`, `CrashPolicy`, `WatchdogPolicy`, `Nightglass.Service`, logs |
| Background Service Manager | Startup program choice only. See TODO |
| Update Manager | `Nightglass.Core/Updates`, run by `Nightglass.Service` |

## Four layers against being locked out

1. The launcher crashes: restart up to 3 times in 2 minutes, drawing without the GPU from the second crash. Then the desktop.
2. The launcher never becomes ready in two starts running: the next start opens the desktop and says why.
3. Safe Mode, or Shift held at sign-in: the desktop.
4. Neither LAUNCHR nor Explorer runs for 20 seconds: the watchdog service removes the shell value and starts Explorer.

## Other decisions

- **C# and Avalonia, not WinUI 3.** The same interface can be built and tested by machine off Windows, and one
  self-contained folder needs no runtime installed.
- **No drivers, hooks or injection.** Buttons are read with XInput, Raw Input and key polling for bound keys only. The
  quick menu is an ordinary topmost window. This keeps clear of anti-cheat. The cost: a game in exclusive fullscreen minimises when it opens.
- **Any button by learning.** Handhelds report their extra buttons differently, so Settings, Buttons records whatever
  arrives when you press one, instead of relying on a list of devices.
- **Performance profiles use documented processor power settings**, with the originals saved. No services are disabled and no
  security feature is weakened, so there is little to break. On Lenovo gaming devices the service can switch between the three modes that the maker built in
  (LENOVO_GAMEZONE_DATA), which set watts and fan. It takes no other request, and no watts or fan speeds are written directly.
- **The overlay measures from outside.** MangoHud's way, code inside the game, risks bans in games with anti-cheat. Windows records
  every frame a program shows, but only administrators may read that, so the service does it and hands on nothing but times.
- **The service takes no commands**, so it adds little to attack. A signed-in user can ask it for the frame times of one process id, over a
  pipe that is closed to the network. For updates the launcher can only leave two empty files: "no automatic updates"
  and "check now". What to download is fixed in the program, and the checksum must match.
- **Unattended setup leaves licence, edition and disk to you.** It answers only the questions after that.
  It uses first-sign-in commands because Windows [ignores SetupComplete.cmd](https://learn.microsoft.com/en-us/windows-hardware/manufacture/desktop/add-a-custom-script-to-windows-setup?view=windows-11) with a manufacturer's product key, which handhelds have.
- **The answers go to `sources\$OEM$\$$\Panther\unattend.xml`, not the root of the disc.** Setup does not carry a file from the
  root into the installed Windows unless it has a windowsPE pass, and ours has none so that the disk stays your choice.
  [Rufus](https://github.com/pbatard/rufus/blob/master/src/wue.c) uses the same place for the same reason.
- **If the answers are still skipped**, SetupComplete.cmd leaves an "Install LAUNCHR" icon on the desktop. A failed automatic
  installation leaves it too, with its output in `C:\LaunchrSetup\install.log`. A successful one removes it.

## Security consequences to know

- The ISO creates an administrator account **with no password** that signs in automatically. Anyone holding the device can
  use it. Windows blocks network sign-in to such accounts by default. No password is stored anywhere.
- Device encryption normally finishes when a Microsoft account signs in. Until then the disk may not be protected.
- If you add a password later, automatic sign-in stops. Microsoft's Autologon tool can restore it with an encrypted password.

## Adding a store

Build a .NET 10 library that references `Nightglass.Contracts` and has a public class implementing `IStoreProvider`. Put it in
`C:\Program Files\Nightglass\plugins\<Name>\<Name>.dll`. That folder is writable by administrators only, because plugins run with the user's rights.

## Two names
People see LAUNCHR (`Product.Name`). Files, folders, the service and the code are called Nightglass (`Product.Id`), the name up to
0.6.0, because installed devices only accept an update that has those names. A release has `LAUNCHR-VERSION.zip` for people and
`Nightglass-VERSION.zip` for devices, and the service asks each address in `Product.Repositories` until one answers.
