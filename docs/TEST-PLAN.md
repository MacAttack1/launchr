# First Windows test

Use a Hyper-V generation 2 virtual machine: TPM on, 2 processors, 8 GB memory, 80 GB disk. Take a checkpoint after each part.

1. **Build.** `Build-VelaIso.ps1` finishes and the VM boots the ISO. If it fails, try again with the Windows ADK installed.
2. **Install.** Setup asks for edition and disk only. After that no account, network or privacy questions. One restart, then Vela.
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
