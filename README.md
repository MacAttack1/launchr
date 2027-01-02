![LAUNCHR](docs/images/launchr.svg)

A console-style gaming system built on Windows 11. The device starts straight into a controller-first launcher, a
button opens a main menu over games, a second one a quick menu for the device, and a full Windows desktop is one press away without a restart.

![Home](docs/images/home.png)

![Night Drive, Arcade, Overworld and Game Room](docs/images/themes.png)

![No Late Fees: the storefront, the shelves and the counter](docs/images/no-late-fees.png)

**Status: 0.8, early.** LAUNCHR was called Nightglass up to 0.6.0. Its program files, folders and service keep that name, so that updates and settings carry over. It was installed from its ISO in Hyper-V, and a Steam game was downloaded with it. Real handhelds and controllers are untested, so use
a virtual machine or a spare device.
See [Known limits](docs/KNOWN-LIMITS.md) before installing.

## Make the installer ISO

You need a Windows 11 PC with about 20 GB free (30 GB if the ISO is in OneDrive), and a Windows 11 ISO from
[Microsoft](https://www.microsoft.com/software-download/windows11).

1. Unzip the release.
2. Open PowerShell **as administrator** in that folder.
3. Run:

       powershell -ExecutionPolicy Bypass -File .\Build-LaunchrIso.ps1 -WindowsIso C:\path\Win11.iso -OutputIso C:\LAUNCHR.iso

4. Try `LAUNCHR.iso` in a virtual machine first. In VirtualBox, turn its unattended installation off. The [test plan](docs/TEST-PLAN.md) has the settings.
5. For a real device, write it to a USB stick with Rufus. If Rufus offers to customise the installation, clear every
   box, because its answers would replace LAUNCHR's.

For handhelds, add `-DriverFolder` with the maker's unpacked drivers, one subfolder per device. Wi-Fi drivers matter most.
Your own [sound packs](docs/SOUNDS.md) go into a folder named `packs` next to the script.
Other options: `-UserName`, `-Region`, `-Keyboard`, `-TimeZone`.

Setup still asks for the edition and the disk. **Installing Windows on a disk erases what you delete there, so back up first.**

For the Steam Deck and the Legion Go S there is also a [Linux version](docs/LINUX.md), with its own ISO.

## Add it to an existing Windows 11 instead

In an administrator terminal: `app\Nightglass.Setup.exe plan` lists every change, `install` makes them after you confirm,
and `uninstall` puts the old values back.

## Remove Windows' extra apps

Windows 11 brings apps that a gaming device does not need, such as Copilot, Teams, News and Widgets. Three ways to remove them:

- In LAUNCHR: Settings, System, Windows' extra apps.
- On an installed Windows, in a terminal as administrator: `"C:\Program Files\Nightglass\Nightglass.Setup.exe" bloatware remove`.
  `bloatware list` shows what goes, and `bloatware restore` puts the settings back and opens each app's page in the Microsoft Store.
- For new installations: add `-RemoveBloatware` to the command that makes the ISO.

The Microsoft Store, Xbox, Edge, OneDrive, Photos, security, drivers and the maker's programs always stay.

## Updates

The background service looks for a new release every 12 hours, checks the download against its published checksum and
installs it at the next restart. Settings, Updates has the switch and a "Check now" button.
`Nightglass.Setup.exe rollback` as administrator goes back one version.

Devices read this repository's public releases. The source is one line, `Repositories` in
`src/Nightglass.Core/Infrastructure/Product.cs`. Never put an access token in the app.

To publish: raise the version in `Directory.Build.props`, add a part to `CHANGELOG.md`, and push a tag such as `v0.8.0`,
or make a release with that tag on GitHub's website. GitHub then tests, builds and attaches the download, which takes a few minutes.

## Getting out

| Situation | Do this |
|---|---|
| Go to the desktop | Main menu (guide button; on a Legion Go S Legion L, the upper button to the left of the screen), Power, Switch to Desktop Mode. Or hold that button. Or Ctrl+Alt+Shift+D |
| Start on the desktop once | Hold Shift while Windows signs in |
| Launcher keeps failing | LAUNCHR opens the desktop by itself after repeated crashes or two failed starts |
| Black screen | Wait 30 seconds for the recovery service. Or Ctrl+Alt+Del, Task Manager, Run new task, `explorer` |
| Let Windows Update install BIOS updates | `"C:\Program Files\Nightglass\Nightglass.Setup.exe" firmware-updates allow` as administrator |
| Leave a game | Main menu, Exit game |
| Change volume, brightness, power profile, frame limit | Quick menu (Legion R, the upper right button on a Legion Go S; guide and A on other controllers) |
| Look at pictures, browse files | Main menu, Media or Storage |
| A game or LAUNCHR crashed | Settings, System, System information, Save a report. The file is in Downloads |
| Remove LAUNCHR | `"C:\Program Files\Nightglass\Nightglass.Setup.exe" uninstall` as administrator |

Logs: `%LOCALAPPDATA%\Nightglass\logs` and `C:\ProgramData\Nightglass\logs`.

## Build from source

    deploy/publish.sh                 # needs the .NET 10 SDK; works on Linux, macOS and Windows
    dotnet test tests/Nightglass.Tests      # core logic
    dotnet test tests/Nightglass.UI.Tests   # interface, driven by simulated controller input
    pwsh tests/Test-Deploy.ps1        # ISO builder logic

[Make a theme](docs/THEMES.md) | [Music and sounds](docs/SOUNDS.md) | [Architecture](docs/ARCHITECTURE.md) | [TODO](docs/TODO.md) | [Known limits](docs/KNOWN-LIMITS.md) | [First Windows test](docs/TEST-PLAN.md) | [Development log](docs/DEVLOG.md)
