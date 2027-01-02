# Development log

## 0.8.8: menus like a handheld console's, pictures and files
- The main menu is a full-size window, the quick menu a panel of 500. Both are drawn here, with LAUNCHR's own name, signs and font.
- Frame limit, VRR and tearing go through AMD's ADLX (amdadlx64.dll, part of the driver), HDR through Windows' DisplayConfig. A separate short run of
  LAUNCHR's own program ("--graphics") asks them, so that a driver that hangs or crashes cannot take the launcher with it. Not tried on a real AMD device yet.
- Steam's achievements are read from userdata/<id>/config/librarycache. Other stores, and games without that file, get the web page.
- All windows of the launcher share one keyboard focus. The Home page is drawn anew when a setting changes and took the focus from the open quick menu.
- Left out on purpose: half rate shading and a fixed GPU clock. Windows has no supported way to set them for every game.

## 0.8.6: games keep the screen
- Reported on a Legion Go S: the start animation plays during a game, the game crashes, animations are choppy. Found by reading the code:
  the session restarts a crashed launcher, and the new one greeted, took the foreground and judged the screen. A game that was loading (black)
  made it restart without the GPU, and that stuck. Also, Avalonia raises Opened at every Show after a Hide, so the whole start ran again then.
  Why the launcher ended in the first place is not known yet. The session's log now has the code, the time and the free memory, and "Save a report"
  collects it with Windows' own notes about crashed programs.
- DispatcherTimer comes in steps of about 15 ms. Ticker uses RequestAnimationFrame of the main window and has a timer as a fallback.

## 0.8.5: buttons, menus, downloads that go on
- Resume did nothing in Steam: with Steam open, LAUNCHR only watched the game's file and never told Steam anything. Steam keeps "Update Paused"
  (512 in StateFlags) in that file, also over a restart. Now the mark is lifted while Steam is closed.
- The Legion Go S sends its buttons together with the motion sensor, many times a second. The general detector takes that for a sensor and ignores
  it, so its buttons could never be learned. Its report is now read by position, and the part that answers settings is left out.
- Lenovo's power modes need administrator rights, so the service switches them.
- Explorer handles the volume keys, and Gaming Mode has no Explorer. The session host does it then.

## 2026-12-29, version 0.1
- Checked Microsoft's current documentation on Shell Launcher, Xbox mode, Custom Logon and unattended setup. Chose the per-user shell.
- Built the core, Windows layer, session host, watchdog, setup, launcher, quick menu and ISO builder.
- Found by running the Windows build under Wine, and fixed: a missing WMI component crashed the launcher when the quick menu
  opened. Device features now fail quietly, and one failing control no longer ends the launcher.
- Found by interface tests, and fixed: a library refresh could leave the controller with nothing focused; moving past the last
  item crashed.
- GPU drawing stayed black under Wine; software drawing works. After two crashes the launcher now starts without the GPU.
- Added the handover to the watchdog for when neither the launcher nor Explorer starts.
- Setup turns off password expiry for the automatic sign-in account. Windows' 42-day default would have stopped it.

## 2026-12-30, version 0.1.1
- First run on Windows failed: Windows PowerShell 5.1 leaves `$PSScriptRoot` empty in parameter defaults with `-File`. Fixed.
- Reviewed the ISO builder for 5.1 and checked it against a 5.1 command and type profile with PSScriptAnalyzer.
- The builder now copies the ISO first when Windows cannot mount it in place, waits for the drive letter, leaves an ISO you
  mounted yourself alone, warns when the output is inside OneDrive, and does not reject a setup.exe without an embedded signature.
- Added a test of the whole build flow with stand-ins for the Windows-only steps.

## 2026-12-30, version 0.1.2
- Reported: black screen in VirtualBox, stage not known yet. The same black launcher had appeared under Wine with GPU drawing.
- The launcher now looks at the real screen before it reports ready. If everything is black it restarts once without the GPU.
  Confirmed under Wine, where GPU drawing is black. Not confirmed in VirtualBox.
- Virtual machines and PCs without a graphics driver use drawing without the GPU from the start.
- The builder reads the finished ISO's UEFI boot entry back and refuses a disc that would not start. `-CheckIso` does this for any ISO.

## 2026-12-30, version 0.1.3
- First result on real Windows (Hyper-V, build 26300): the ISO starts, Windows installs, all Vela files arrive. The first-start
  questions appeared and there was no unattend.xml in C:\Windows\Panther, so the answer file had been ignored.
- Cause: Setup does not carry an answer file from the disc root into Windows unless it has a windowsPE pass. Rufus documents
  the same. The file now goes through $OEM$ straight to Panther. Not confirmed on Windows yet.
- The black screen in VirtualBox also happened with the normal Windows ISO, so it was the virtual machine's setup.
- Added a fallback "Install Vela" icon and an installation log, for when the answers are skipped or installation fails.
- Found while testing that under Wine, and fixed: failing to turn off password expiry reported the whole installation as failed.
- The builder refuses a source ISO that already has setup answers, such as one it made earlier.

## 2026-12-30, version 0.2.0
- Renamed Vela to Nightglass. Setup undoes an installed Vela with Vela's own ledger, then moves its library and settings.
- New interface. The layout follows ideas common to console launchers, Orbit in particular: large covers over full-screen art,
  Down for more, a side rail in the library, all areas on one screen. Drawings, code and artwork are our own.
- First start setup, stores page (through winget), five languages, news, pictures, player numbers, sounds, updater.
- Found by interface tests, and fixed: Down at the end of a settings group jumped to the rail; opening a group could leave the
  focus behind; joined icon paths were drawn in the wrong place.
- The updater notices when a restart did not install an update, instead of waiting for ever.

## 2026-12-30, version 0.2.1
- Reported from Windows: after signing in to Steam no games appeared, Steam's window could only be seen on the desktop, and it was in Big Picture.
- Causes: Steam was started with `-gamepadui`; nothing brought its window forward, and Windows does not do that for a program that
  starts slowly; only installed games were read; and the library was read again only after Steam had closed completely.
- Stores are no longer treated as running games. The launcher keeps their windows in a frame, and reads owned games from the stores' own files.
- Found under Wine with a stand-in for Steam, and fixed: a tap on the on-screen keyboard took the typing away from the store's window.

## 2026-12-30, version 0.3.0
- Asked for: downloads and starts without leaving the launcher, a queue, and grey covers for games that are not installed.
- `steam://install` always opens a window, so Nightglass writes the `appmanifest` file that Steam itself would write and lets the hidden client go on.
  SteamCMD was ruled out: it needs the password in a program that is not Steam's normal client. Epic Games and GOG use Legendary and gogdl.
- The sign-in page is a separate program, so that the launcher never holds a web page. Only the answer address, and for Epic Games
  the final answer page, are looked at.
- Found by tests, and fixed: removing a GOG game stopped half way when gogdl had left no notes; the sign-in window counted as a
  dialog and did not fill the frame; covers kept an old percentage when the page was opened again.

## 2026-12-30, version 0.4.0
- Reported from Windows: Steam downloaded a game, and its artwork was gone from Home afterwards.
- Cause: while a game was not installed its pictures came from Steam's servers. Once installed only Steam's local picture folder was
  used, and a Steam client that never shows its library does not fill that folder. Installed games now have both.
- Asked for: a loading bar with what is going on, MangoHud, more themes, themes that people make themselves, console themes.
- Steam does not update its `appmanifest` during a download, so progress is read from `content_log.txt`.
- MangoHud does not run on Windows. Its community port was looked at and not used: it loads into every game. See ARCHITECTURE.
- Checked under Wine: the service's pipe and the overlay window, with a stand-in for PresentMon, which cannot work there.

## 2026-12-30, version 0.4.1
- Reported from Windows: no frame rate and no temperatures in the overlay.
- Measured on a Windows machine at GitHub: service, pipe and PresentMon work for a DirectX program (718 frames drawn, 59.9 per second reported).
- Found: `--no_track_display` keeps PresentMon from seeing Vulkan and OpenGL games at all, and nothing was shown over Nightglass's own
  pages. Following frames to the screen sees Vulkan, but the same Windows test then counted nothing at all, because that machine has no
  graphics card. So the service counts at DirectX first and changes over after three seconds without a frame. The cause on the
  reporter's device is not known.
- Temperatures: Libre Hardware Monitor in a program of its own. The processor's sensor needs PawnIO, which is only offered.

## 2026-12-30, version 0.5.0
- Asked for: console themes that look and work like the real ones, and the PS2 theme like its settings menu with the turning block.
- A theme now names a layout. Home is one class per layout, and the frame around the pages follows it.
- Looked at for the layouts: manuals, reviews and pictures of each console, and the open source recreations CrystalOSD and osdsys-three
  for how the PS2 menu moves. Nothing was copied from them. The glass blocks and rods are drawn by a small 3D painter of our own.
- Checked in the UI tests: every layout with a controller only, at 1280x800 and 1920x1080, with and without motion, in German, and
  with an empty library. Not checked: how smooth the turning is on a real graphics card.

## 2026-12-30, version 0.6.0
- Reported from a virtual machine: the console themes do not move. Cause: with software drawing all motion was switched off, although
  Reduce motion said Off. Now only Reduce motion does that. Software drawing gets backgrounds of half the size at up to 25 pictures a
  second. Measured under Wine at 1920x1080 on this basis: about three quarters of one processor core.
- Asked for: dashboard music like the consoles. The recordings belong to Sony and Microsoft and this repository is public, so the
  program makes seven pieces of its own, and own files can be imported. Loudness, spectrum and the seam of each piece are tested; nobody
  has listened to them during development.
- Checked under Wine with recorded sound output: music, the start sound before it, and FLAC decoding.
- Found on the way: Windows' decoders are used from a worker thread, and file patterns like `move.*` find nothing under Wine.

## 2026-12-30, version 0.7.0
- New name: LAUNCHR. An installed 0.6.0 only accepts a file `Nightglass-VERSION.zip` with programs of the old names from the address
  MacAttack1/nightglass. So program files, folders and the service keep their names, and each release also has a file for old devices.
- The repository may be renamed once all devices run 0.7.0: from then on both addresses are asked and accepted. Renamed earlier, a
  device with 0.6.0 would refuse the update, because GitHub's answer names the new address.
- Four themes with layouts of their own, and the logo and its animation, all drawn in code.
- Battery: Windows reports none in many virtual machines, and then nothing was shown. Now the sign is always there.

## 2026-12-30, version 0.8.0
- No Late Fees, a launcher in the shape of a video rental store, came in as a theme. It is a web page there, so its look and
  animations were drawn again in code: neon signs, carpet, aisle signs, tapes, receipt, recorder, television lines and the torn picture.
- Its glow is drawn once into a picture, because so many soft lines cost too much for every frame without a graphics card.
- Letters are Archivo and VT323, both under the Open Font License. The receipt uses Courier New from Windows.
- LAUNCHR counts from now on how often a game was played, for "Times rented" on the receipt. Older sessions are not known.

## 2026-12-31, version 0.8.1
- Asked for: the user's own recordings as the default of the PS4 theme. This repository is public,
  so they are not in it. The ISO builder takes packs from the user's own disk, and LAUNCHR takes them over at its next start without asking.
- Asked for: start animations like the consoles for their themes. Seven were drawn in code, each about as long as the recordings the
  user has for it. They show LAUNCHR's name and no sign of a console maker. Without a graphics card they are drawn at half the size.

## 2026-12-31, version 0.8.2
- Asked for: only installed games on Home. All arrangements take their games from one place in HomePage now, so a new one cannot
  show others by mistake. A test checks every theme, also with a library in which nothing is installed.

## 2027-01-01, version 0.8.3
- Reported from a Legion Go S: Steam's web helper ran out of memory with no game running. A test with 500 games with artwork showed
  LAUNCHR at 1 GB after the start and at 7 GB after thirty changes of the list. Pictures lie outside the memory .NET watches, so
  it hardly ever cleared them away. The same test now stays at about 500 MB, and does not grow when it goes on. It stays in the suite.

## 2027-01-01, version 0.8.4
- Reported from a Legion Go S: a BIOS update ran during the installation from the ISO, and for a while the 65 W charger did not charge. Nothing in
  the ISO starts a BIOS update. Windows Update brings them as drivers of the class Firmware. The answer file now holds back that class before
  Windows is online, and setup notes it in the ledger, so that it can be undone.
