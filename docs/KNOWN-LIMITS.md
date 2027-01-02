# Known limits

## What has and has not been tested

| Checked | How |
|---|---|
| Mode switching rules, crash recovery, button logic, library, 10 store readers, undo ledger | Automated tests with sample files |
| Every screen, by simulated controller | Automated tests and screenshots |
| Download queue, Steam, Epic Games and GOG downloads, sign-in codes, save copies | Automated tests with stand-ins for the stores |
| A queue of two Steam downloads, a hidden restart of Steam, and a game start | The real program under Wine, with a stand-in for Steam |
| Windows programs start, connect, take keys, recover from being killed; setup installs and uninstalls | Wine on Linux, which is not Windows |
| ISO builder: answer file, file placement, refusals | PowerShell on Linux |

**Seen on Windows 11 build 26300 in Hyper-V:** 0.1.3 (then called Vela) installed from its ISO and opened. 0.2.0 was used on Windows too, up to signing in to Steam. With 0.3.0 a Steam game was downloaded on Windows. 0.4.0 was used on Windows: its overlay had no frame rate and no temperatures there.

**Checked by GitHub on Windows Server at every change:** the service, its pipe, and the frame rate of a DirectX 11 program. There is no graphics card in it.

**Not tested at all:** starting as the real Windows shell, Explorer switching on
Windows 11, GPU drawing, controllers, handheld buttons, Wi-Fi, Bluetooth, brightness, audio, display modes, sleep, power
profiles, real store clients in the frame, a real download from Epic Games or GOG, the frame rate of Vulkan and OpenGL games, temperatures from real sensors, the sign-in page itself (Wine has no WebView2), launching real games, anti-cheat.

## Downloads and direct starts

- **Steam has no official way to download without a window.** LAUNCHR writes the small file with which Steam notes a game
  that is to be downloaded, and the hidden Steam client does the rest with your account. Valve does not document or support this.
  Others use it on Windows with success, but a Steam update can end it. Steam reads the file for certain only when it starts,
  so it may be restarted in the background, never while a game runs. When Steam does not take the download, nothing is left
  behind and LAUNCHR offers Steam's own window.
- Pausing a Steam download closes Steam, because Steam has no command for it.
- Steam itself always has to run for Steam games. It stays without a window, but may show its own questions, such as a licence.
- **Epic Games and GOG** work through Legendary and gogdl, see [LICENSES](../LICENSES.md). They use the stores' servers with your
  sign-in, as the stores' own programs do, but the stores do not support them. The sign-in is kept in your Windows user folder.
- Epic Games' titles that belong to another store, such as Ubisoft or EA, are refused and need that store.
- GOG games that start directly have no Galaxy features: no cloud saves, no achievements, no overlay. A few old GOG games need
  setup steps that only GOG's installer does. Choose "Through GOG Galaxy" in Manage for those.
- Epic Games cloud saves are fetched before a start and sent after it. The last three states of the save folder before a
  fetch are kept in `%LOCALAPPDATA%\Nightglass\stores\epic\save-copies`.
- Runtimes that a game needs are installed before its first start. Windows asks for permission, which a controller cannot answer.
- A game that must run as administrator may not start directly. Choose the store in Manage.
- **Ubisoft, EA, Battle.net, Rockstar, Amazon, itch.io and Xbox** games still download in their own programs, in LAUNCHR'
  frame. Ubisoft, EA, Battle.net and Rockstar games also need those programs to start.
- Uninstalling LAUNCHR leaves downloaded games in the "LAUNCHR Games" folder of each drive ("Nightglass Games" where games were downloaded before 0.7.0).

- The loading bar for Steam reads Steam's own log, because Steam says nothing else during a download. If its wording changes, the bar
  falls back to the size of the files on the drive.

## Performance overlay

- **It is not MangoHud itself.** MangoHud runs on Linux. A community version for Windows loads a DLL into every game, which anti-cheat
  programs can take for cheating, so LAUNCHR has its own overlay with MangoHud's look and reads its configuration file.
- It is a window above the game. A game in **exclusive full screen** covers it: choose borderless or windowed full screen in the game.
- **The processor's temperature needs a driver.** Windows gives it only to a kernel driver. LAUNCHR brings none, and offers PawnIO on the
  overlay's page: signed, open source, used by fan control programs. The consequence: any administrator program can use an installed driver to
  reach deep into the hardware, and an anti-cheat program may refuse to run next to it. Remove it on the same page. Without it the overlay
  shows the device's own sensor as SYS, if there is one that moves.
- In a virtual machine there are no temperatures: it has no sensors.
- Graphics temperature, power and fan come from the graphics driver, through Libre Hardware Monitor. Drivers that do not report them leave the value out, and so do many built-in graphics chips.
- Frame rates come from Intel's PresentMon, run by LAUNCHR's service while the overlay is on. It counts the frames a game hands to Windows.
- These MangoHud settings have no effect: limits (`fps_limit`), key shortcuts, logging, media player, Vulkan and Wine details, per-core lists.

## Risks

- **Smart App Control.** LAUNCHR is not code-signed. Clean Windows 11 installs start with Smart App Control in evaluation, and
  it blocks unsigned programs if Windows turns it on. That would stop both the shell and the watchdog. The way out is
  Ctrl+Alt+Del, Task Manager, Run new task, `explorer`. Setup refuses to install when it is already on. The real fix is a code-signing certificate.
- **Packaged (Xbox, Game Pass) games may need Explorer.** LAUNCHR tries without it, then retries with Explorer hidden in the background.
- **Vendor apps** started from Windows' startup list do not run in Gaming Mode unless chosen in Settings.

- **Firmware updates wait on devices installed from the ISO.** Makers deliver BIOS updates through Windows Update as drivers, and Windows installs
  them unasked, also during an installation. LAUNCHR's ISO holds back that class of driver only. The consequence: security fixes for the BIOS, and firmware for
  parts such as the dock or the SSD that comes the same way, no longer arrive by themselves. Look on the maker's support page now and then, or run
  `Nightglass.Setup.exe firmware-updates allow` as administrator. Allow them first, too, when a maker's BIOS package does not install. Not tried on a real device yet.

## Limits by design or by Windows

- **Updates need a public source.** Devices read the public releases of this repository.
- An update is applied by a restart. Shutting down with Windows' fast startup is not a restart.
- Installing stores needs one Windows permission prompt, which a controller cannot answer. Use touch, a mouse or a keyboard.
  Windows' package manager may take up to an hour to arrive on a new installation.
- Signing in happens in each store's own window, which LAUNCHR places inside its frame. It is not a rebuilt sign-in page,
  because a password must only be typed into the store itself. For Epic Games and GOG it is their web page. A store that signs in through a web browser opens the browser there.
- A window that runs as administrator cannot be moved, clicked or typed into by a controller. Windows forbids it.
- Under Wine a stand-in for Steam was placed, clicked and typed into. The controller part ran only as a simulation.
- The language setting covers LAUNCHR, not Windows, whose language comes from the ISO.
- News, screenshots, genres and player numbers come from Steam's public pages, so other stores' games do not have them.
  Achievements come from a file of the Steam client. Its format is not documented and could change.
- The console themes follow each console's layout and movement from public pictures and descriptions. Drawings, icons and letters are
  LAUNCHR's own, no console sounds are included (you can import your own), and smaller pages such as Library, Downloads and a game's page keep LAUNCHR's shape in most of them.
- Own music and sounds need Windows' media functions. The N editions of Windows lack them until the Media Feature Pack is installed.
- There are no trailers and no "time to beat". The sources for play lengths need a developer key or have no public interface.

- The maker's logo and Windows spinner still show at power-on. Changing them on Home and Pro means altering the boot chain.
- The first start after installing briefly shows Windows preparing the account, then restarts once.
- The buttons and power modes of the Legion Go S follow what open drivers for it and No Late Fees use. They were tested with made-up reports, not
  on the device. Lenovo's own program, if it is installed, reacts to the same buttons as well.
- Y1 and Y2 arrive in games as keys, because Windows' controller interface has no place for more buttons. Programs that run as administrator do not get them.
- A game notices the controller while a menu is open over it. Pause the game first.
- Steam has no command to resume a download. LAUNCHR takes Steam's "paused" mark out of the game's own file while Steam is closed and starts it
  again in the background. Valve does not document this. It never does so while a game runs.
- The main and the quick menu cannot draw over exclusive-fullscreen games.
- Frame limit, VRR and tearing in the quick menu need a graphics driver from AMD. With another one, or where the driver does not offer them, they are
  grey and say why. They apply to every game. They and HDR were not tried on a real Legion Go S yet.
- The list of friends stays in Discord. LAUNCHR opens Discord's own program and does not read anything from it.
- Achievements are those that Steam last stored on the device. For other stores, LAUNCHR opens a web page.
- Files that belong to Windows or to another user cannot be changed in Storage, because LAUNCHR does not run as administrator.
- A drive without a Recycle Bin, such as most USB sticks, deletes for good. Storage says so first.
- Navigation is for Xbox-compatible controllers. PlayStation and Switch pads need Steam Input or similar for now.
- Games that are not installed are listed for Steam, Epic and GOG only. The other stores keep no list that can be read
  without their servers. The three lists come from undocumented files, which a store update can change. Steam's holds every
  account that signed in on this PC. Games bought later appear after Steam closed once, for example at a restart.
- Launch options work for Steam, manual entries, and every game that starts directly.
- Artwork comes from Steam's and Xbox's local files, and from Epic and itch.io links. Other games show a painted night scene.
- 64-bit x86 only. Windows' own hardware requirements stay in place.
- Removing Windows' extra apps: data that is only in such an app is lost. Edge says "managed by your organisation" while its background work is
  off. A large Windows update can bring an app back; run it again then. Windows Home and Pro ignore some of the settings against advertising.
- "While a game runs" means a game that LAUNCHR started, or any program that fills the screen at the moment when LAUNCHR has to start again.
- Exit game asks the game to close, as Alt+F4 does. Some games ignore that or ask first; "Force it to close" ends them and loses what is not saved. A game
  that runs as administrator can refuse both.
