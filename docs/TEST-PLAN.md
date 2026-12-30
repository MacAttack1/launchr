# First Windows test

Use VirtualBox 7 or later, or Hyper-V. Take a snapshot after each part.

**VirtualBox**
1. New machine: choose `Vela.iso`, type Microsoft Windows, version Windows 11 (64-bit). **Turn unattended installation off**
   (tick "Skip Unattended Installation", or untick "Proceed with Unattended Installation", depending on the version).
   VirtualBox would otherwise add its own `autounattend.xml`, clash with Vela's, and stop with `VERR_ALREADY_EXISTS`.
   If you already have a machine that shows that error, delete it and make a new one.
2. Hardware: 8 GB memory, 2 or more processors, EFI on. Disk: 80 GB.
3. Settings, System: TPM 2.0, UEFI and Secure Boot on. Settings, Display: 128 MB video memory.
4. Start it, click inside the window and press a key when it says "Press any key to boot from CD or DVD".
   Do not press a key at later restarts, or Setup starts over.
5. The right Ctrl key releases the mouse and keyboard. Send Ctrl+Alt+Del from the Input, Keyboard menu.

**Black screen in VirtualBox**
- Before Windows Setup: run `Build-VelaIso.ps1 -CheckIso C:\Vela.iso` on the PC. If it reports a good boot entry, look at the
  virtual machine: graphics controller VBoxSVGA, 128 MB video memory, 3D acceleration off, and press a key right after starting.
- After installing: send Ctrl+Alt+Del. If Windows answers, open Task Manager, Run new task, `explorer`, and collect the logs.

**Hyper-V:** generation 2 machine, TPM on, 2 processors, 8 GB memory, 80 GB disk.

Keep the ISO attached until Vela has started once, because Setup may copy Vela from it after the first restart.
A virtual machine has no controller, Wi-Fi, battery or brightness, so those controls are missing there. Use the keyboard:
arrows, Enter, Esc, F2 for options, F3 for favourite, Page Up and Page Down for pages, F10 for the quick menu.

## Steps

1. **Build.** `Build-VelaIso.ps1` finishes and the VM boots the ISO. If it fails, try again with the Windows ADK installed.
2. **Install.** Setup asks for edition and disk only. After that no account, network or privacy questions. Setup restarts as usual, signs in once, restarts again, then Vela.
   If the desktop appears instead, look for `C:\VelaSetup` and `C:\ProgramData\Vela\logs\setup.log`.
3. **Modes.** Ctrl+Alt+Shift+D ten times. Taskbar comes and goes, an open Notepad survives, no folder window appears.
4. **Recovery.** From an elevated prompt, one at a time:
   - `taskkill /f /im Vela.Launcher.exe` four times quickly: ends on the desktop with a message.
   - `taskkill /f /im Vela.Session.exe` in Gaming Mode: Explorer within 30 seconds, and the next start is the normal desktop.
   - Rename `Vela.Launcher.exe` and restart: the desktop.
   - Hold Shift during sign-in: the desktop.
5. **Undo.** `Vela.Setup.exe uninstall`, restart: normal Windows. `status` shows no active changes.
6. **Real device.** Controller, each extra button in Settings, Wi-Fi password by controller, brightness, volume, sleep and wake,
   one game per store, the quick menu over a borderless and a fullscreen game.

Send back `%LOCALAPPDATA%\Vela\logs` and `C:\ProgramData\Vela\logs` with whatever failed.
