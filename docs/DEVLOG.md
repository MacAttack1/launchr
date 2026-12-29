# Development log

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
