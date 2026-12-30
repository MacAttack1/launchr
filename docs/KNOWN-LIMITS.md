# Known limits

## What has and has not been tested

| Checked | How |
|---|---|
| Mode switching rules, crash recovery, button logic, library, 10 store readers, undo ledger | Automated tests with sample files |
| Every screen, by simulated controller | Automated tests and screenshots |
| Windows programs start, connect, take keys, recover from being killed; setup installs and uninstalls | Wine on Linux, which is not Windows |
| ISO builder: answer file, file placement, refusals | PowerShell on Linux |

**Seen on Windows 11 build 26300 in Hyper-V (version 0.1.2):** the ISO is written, starts and installs Windows, and Nightglass's files
arrive. The setup answers were ignored. 0.1.3 changes where they go, which has not been tested on Windows yet.

**Not tested at all:** starting as the real Windows shell, Explorer switching on
Windows 11, GPU drawing, controllers, handheld buttons, Wi-Fi, Bluetooth, brightness, audio, display modes, sleep, power
profiles, real store clients, launching real games, anti-cheat.

## Risks

- **Smart App Control.** Nightglass is not code-signed. Clean Windows 11 installs start with Smart App Control in evaluation, and
  it blocks unsigned programs if Windows turns it on. That would stop both the shell and the watchdog. The way out is
  Ctrl+Alt+Del, Task Manager, Run new task, `explorer`. Setup refuses to install when it is already on. The real fix is a code-signing certificate.
- **Packaged (Xbox, Game Pass) games may need Explorer.** Nightglass tries without it, then retries with Explorer hidden in the background.
- **Vendor apps** started from Windows' startup list do not run in Gaming Mode unless chosen in Settings.

## Limits by design or by Windows

- The maker's logo and Windows spinner still show at power-on. Changing them on Home and Pro means altering the boot chain.
- The first start after installing briefly shows Windows preparing the account, then restarts once.
- The quick menu cannot draw over exclusive-fullscreen games.
- Navigation is for Xbox-compatible controllers. PlayStation and Switch pads need Steam Input or similar for now.
- FPS is not in the performance overlay. Windows gives it only to elevated tracing.
- Only installed games are listed. Launch options work for Steam, manual entries, and GOG games without Galaxy.
- Artwork comes from Steam's and Xbox's local files, and from Epic and itch.io links. Other games show a generated flag.
- 64-bit x86 only. Windows' own hardware requirements stay in place.
