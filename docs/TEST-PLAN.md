# First Windows test

Use VirtualBox 7 or later, or Hyper-V. Take a snapshot after each part.

**VirtualBox**
1. New machine: choose `LAUNCHR.iso`, type Microsoft Windows, version Windows 11 (64-bit). **Turn unattended installation off**
   (tick "Skip Unattended Installation", or untick "Proceed with Unattended Installation", depending on the version).
   Its own answers could erase the virtual disk without asking and replace LAUNCHR's.
2. Hardware: 8 GB memory, 2 or more processors, EFI on. Disk: 80 GB.
3. Settings, System: TPM 2.0, UEFI and Secure Boot on. Settings, Display: 128 MB video memory.
4. Start it, click inside the window and press a key when it says "Press any key to boot from CD or DVD".
   Do not press a key at later restarts, or Setup starts over.
5. The right Ctrl key releases the mouse and keyboard. Send Ctrl+Alt+Del from the Input, Keyboard menu.

**Black screen in VirtualBox**
- Before Windows Setup: run `Build-LaunchrIso.ps1 -CheckIso C:\LAUNCHR.iso` on the PC. If it reports a good boot entry, look at the
  virtual machine: graphics controller VBoxSVGA, 128 MB video memory, 3D acceleration off, and press a key right after starting.
- After installing: send Ctrl+Alt+Del. If Windows answers, open Task Manager, Run new task, `explorer`, and collect the logs.

**Hyper-V:** generation 2 machine, TPM on, 2 processors, 8 GB memory, 80 GB disk.

A virtual machine has no controller, Wi-Fi, battery or brightness, so those controls are missing there. Use the keyboard:
arrows, Enter, Esc, F2 for options, F3 for favourite, Page Up and Page Down for pages, F10 for the main menu, Ctrl+Alt+Shift+Q for the quick menu.

## Steps

1. **Build.** `Build-LaunchrIso.ps1` finishes and the VM boots the ISO. If it fails, try again with the Windows ADK installed.
2. **Install.** Setup asks for language, keyboard, product key, edition, licence and disk. After the restart no region, account, network or privacy questions. Setup restarts as usual, signs in once, restarts again, then LAUNCHR.
   If the desktop appears instead, open "Install LAUNCHR" on it (or `C:\LaunchrSetup\install.cmd`), and keep `C:\LaunchrSetup\install.log` and `C:\ProgramData\Nightglass\logs\setup.log`.
3. **Modes.** Ctrl+Alt+Shift+D ten times. Taskbar comes and goes, an open Notepad survives, no folder window appears.
4. **Recovery.** From an elevated prompt, one at a time:
   - `taskkill /f /im Nightglass.Launcher.exe` four times quickly: ends on the desktop with a message.
   - `taskkill /f /im Nightglass.Session.exe` in Gaming Mode: Explorer within 30 seconds, and the next start is the normal desktop.
   - Rename `Nightglass.Launcher.exe` and restart: the desktop.
   - Hold Shift during sign-in: the desktop.
5. **First start.** Setup asks for language, internet, colours, stores, button and power. Install one store, sign in, install a game: it appears on Home.
6. **Undo.** `Nightglass.Setup.exe uninstall`, restart: normal Windows. `status` shows no active changes.
7. **Real device.** Controller, each extra button in Settings, Wi-Fi password by controller, brightness, volume, sleep and wake,
   one game per store, the quick menu over a borderless and a fullscreen game.

Send back `%LOCALAPPDATA%\Nightglass\logs` and `C:\ProgramData\Nightglass\logs` with whatever failed.

## Overlay and themes
1. Settings, Games, Performance overlay: switch it on, set of items Everything. The frame rate appears at once on this page. Start a game in borderless full screen. FPS appears within three seconds.
2. Compare the frame rate with Steam's own counter. Note which of temperature, fan and VRAM are missing, and the graphics card.
3. Open the quick menu over the game and change items there. Try one Vulkan game (Doom, or any game with `-vulkan`).
4. Processor temperature: install the driver, wait ten seconds, compare with the maker's own tool, remove the driver.
5. Turn the overlay off: `PresentMon.exe` leaves Task Manager.
6. Put a MangoHud.conf in `%APPDATA%\MangoHud` and choose "My MangoHud.conf".
7. Settings, Appearance, Theme: try each one. With each console theme, start a game from Home, open Settings and come back, only with the controller. Note where the movement is not smooth. PS2: turn the ring in Settings all the way round, change the volume. Make one with an own picture, share it to a USB stick, delete it, import it.
8. Music: it fades in after start, stops when a game starts, comes back afterwards, and stops in Desktop Mode. Import a sound pack and an MP3. Unplug headphones while it plays.
9. Download a Steam game: the bar goes through preparing, downloading and installing, and the artwork stays afterwards.

## Downloads (0.3.0)
1. Steam signed in: press Install on a small free game. No Steam window appears, and Downloads shows progress within three minutes.
2. Queue two more. Change the order, pause, resume, cancel one. A cancelled game leaves no folder in `steamapps\common` or `steamapps\downloading`.
3. Restart during a download. It goes on.
4. Stores, Epic Games: sign in. The page closes by itself and the library fills. Download a small game, play it, close it.
5. The same with GOG.
6. Start a game while another downloads. The download waits and then goes on.
7. Uninstall each game in Manage.
