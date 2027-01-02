# Third-party components

| Component | Licence |
|---|---|
| .NET runtime | MIT |
| Avalonia, SkiaSharp, HarfBuzzSharp | MIT (Skia: BSD 3-Clause, HarfBuzz: MIT) |
| ANGLE (`av_libglesv2.dll`) | BSD 3-Clause |
| Microsoft.Data.Sqlite, SQLitePCLRaw | MIT, Apache 2.0 (SQLite: public domain) |
| Bricolage Grotesque font | SIL Open Font License 1.1, text in `src/Nightglass.Launcher.UI/Assets` |
| Archivo, Fraunces, Fredoka, Jersey 15 and VT323 fonts (the first four cut down to Latin letters; Archivo, Fraunces and Fredoka to three weights, Jersey 15 set larger) | SIL Open Font License 1.1, texts in `src/Nightglass.Launcher.UI/Assets` |
| No Late Fees (its look, animations, sounds and words, drawn and written again for LAUNCHR), https://github.com/MacAttack1/NoLateFees | MIT License, Copyright (c) 2026 Colby |
| Microsoft Edge WebView2 SDK | BSD 3-Clause, text in `WebView2.txt` and `src/Nightglass.SignIn/licenses` |
| Intel PresentMon 2.6.1 (`PresentMon.exe`, unchanged) | MIT, text in `PresentMon.txt` and `src/Nightglass.Service/licenses` |
| LibreHardwareMonitorLib 0.9.6 (unchanged) | MPL 2.0, source: https://github.com/LibreHardwareMonitor/LibreHardwareMonitor |
| BlackSharp.Core, DiskInfoToolkit, RAMSPDToolkit-NDD (used by it, unchanged) | MPL 2.0, source: https://github.com/Blacktempel |
| HidSharp, Mono.Posix, System.IO.Ports (used by it) | Apache 2.0, MIT, MIT |
| AMD Device Library eXtra (ADLX): LAUNCHR calls the library that AMD's driver installs, by the order of functions in its public headers, https://github.com/GPUOpen-LibrariesAndSDKs/ADLX. Nothing of it is included | MIT, Copyright (c) Advanced Micro Devices, Inc. |
| Lucide icons | ISC, text in `src/Nightglass.Launcher.UI/Assets/licenses` |

Two open source command line programs are not part of LAUNCHR. It downloads them from their own projects the first time
you sign in to the store they are for, checks that they are exactly the expected files, and runs them as separate programs:

| Program | For | Licence | Source |
|---|---|---|---|
| Legendary 0.21.1 | Epic Games | GPL 3.0 | https://github.com/legendary-gl/legendary |
| gogdl 1.4.1 | GOG | GPL 3.0 | https://github.com/Heroic-Games-Launcher/heroic-gogdl |

Neither is made or approved by Epic Games or GOG.

PawnIO, the driver for the processor's temperature, is not part of LAUNCHR either. Only when you ask for it, Windows' package
manager downloads it from [its own project](https://github.com/namazso/PawnIO.Setup).

The performance overlay follows the presets, default colours and configuration file of [MangoHud](https://github.com/flightlessmango/MangoHud)
(MIT). It contains no MangoHud code, and MangoHud's authors are not involved.

The themes in the style of consoles are own drawings. LAUNCHR is not made or approved by Sony or Microsoft, and contains none of
their logos, pictures, sounds or fonts. PlayStation and Xbox are trademarks of their owners.

LAUNCHR contains no Microsoft Windows files. The ISO builder uses the Windows 11 ISO that you supply, and the result
is for your own licensed devices. Do not publish or share a built ISO, because it contains Windows itself.

The [Linux version](docs/LINUX.md) is made from [Bazzite](https://github.com/ublue-os/bazzite) (Apache 2.0) and the packages of Fedora in it,
each under its own licence. It is not made or approved by Bazzite, Fedora, Valve or Lenovo.
