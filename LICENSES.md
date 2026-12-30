# Third-party components

| Component | Licence |
|---|---|
| .NET runtime | MIT |
| Avalonia, SkiaSharp, HarfBuzzSharp | MIT (Skia: BSD 3-Clause, HarfBuzz: MIT) |
| ANGLE (`av_libglesv2.dll`) | BSD 3-Clause |
| Microsoft.Data.Sqlite, SQLitePCLRaw | MIT, Apache 2.0 (SQLite: public domain) |
| Bricolage Grotesque font | SIL Open Font License 1.1, text in `src/Nightglass.Launcher.UI/Assets` |
| Microsoft Edge WebView2 SDK | BSD 3-Clause, text in `WebView2.txt` and `src/Nightglass.SignIn/licenses` |
| Lucide icons | ISC, text in `src/Nightglass.Launcher.UI/Assets/licenses` |

Two open source command line programs are not part of Nightglass. It downloads them from their own projects the first time
you sign in to the store they are for, checks that they are exactly the expected files, and runs them as separate programs:

| Program | For | Licence | Source |
|---|---|---|---|
| Legendary 0.21.1 | Epic Games | GPL 3.0 | https://github.com/legendary-gl/legendary |
| gogdl 1.4.1 | GOG | GPL 3.0 | https://github.com/Heroic-Games-Launcher/heroic-gogdl |

Neither is made or approved by Epic Games or GOG.

Nightglass contains no Microsoft Windows files. The ISO builder uses the Windows 11 ISO that you supply, and the result
is for your own licensed devices. Do not publish or share a built ISO, because it contains Windows itself.
