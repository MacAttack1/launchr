# LAUNCHR for Linux handhelds

A system of its own for the Steam Deck (LCD and OLED) and the Lenovo Legion Go S, on a USB stick. It is made from
[Bazzite](https://bazzite.gg), the closest relative of SteamOS that others may build on, and starts straight into LAUNCHR:
the same themes, sounds, store sign-in, downloads, quick menu and performance overlay as on Windows.

## Install

**This erases the disk that you choose: SteamOS or Windows, games, saves and files.** Copy what you want to keep first.
Valve has a way back: its [SteamOS recovery image](https://help.steampowered.com/faqs/view/1B71-EDF2-EB6D-2BB3) for the Steam Deck and the Legion Go S.

1. Write the ISO to a USB stick of 16 GB or more, with [Fedora Media Writer](https://fedoraproject.org/workstation/download),
   balenaEtcher, or Rufus in **DD image** mode.
2. Legion Go S: power off, hold **volume up** and press power, choose "BIOS setup", then More settings, Security, and turn **Secure Boot** off.
   The Steam Deck needs no such step.
3. Start from the stick. Steam Deck: power off, hold **volume down** and press power, choose the stick. Legion Go S: power off,
   hold **volume up** and press power, choose "Boot Menu", then the stick.
4. Choose the disk, read the warning, confirm. The device then restarts into LAUNCHR.

To try it first, use a virtual machine with UEFI, 8 GB of memory and a disk of 40 GB or more. It draws slowly there.

## Buttons

| | Steam Deck | Legion Go S |
|---|---|---|
| Main menu: pages, friends, media, storage, power, and the running game | Steam button | Legion L, top left of the screen |
| Quick menu: performance, volume, brightness, Wi-Fi, Bluetooth, music | the button with three dots | Legion R, top right of the screen |
| On the back | L4, R4, L5, R5 | Y1, Y2 |
| Sleep, power menu | power button short, long | power button short, long |
| Keyboard | Ctrl+Alt+Shift+Q for the quick menu, Ctrl+Alt+Shift+D for the desktop | the same |

Settings > Buttons gives each of these another action, or a key for games. L4 and Y1 are F13, R4 and Y2 are F14 until then.
The main menu also switches to Desktop Mode (KDE Plasma). The icon "Return" on the desktop goes back. Switching closes the running game.
The user is called `player` and has no password. Set one in Desktop Mode if others have access to the device.

## What is different from Windows

- Stores: Steam, Epic and GOG. The Xbox app, EA, Ubisoft and Battle.net have no Linux version.
- Windows games run with Proton. Games with some anti-cheat programs do not start on Linux, the same as on SteamOS.
- The controller always appears as an Xbox controller. Steam Input's own trackpad and gyro settings for the Steam Deck do not work.
- Power modes: 8, 16 or 25 W on a Legion Go S with the device's own modes, and 8, 12 or 15 W on a Steam Deck. Other devices get the
  processor's own modes.
- Firmware: LAUNCHR never updates the BIOS or the controllers by itself. In Desktop Mode, the app store may offer such updates,
  and on a Steam Deck `ujust enable-deck-bios-firmware-updates` turns on Valve's.

## Updates

The system looks for a new version once a day and installs it beside the running one. It is
used from the next start on, and the version before stays in the start menu. GitHub publishes each version as the package `launchr-os`
after the test in a virtual machine went well. While that package is private, Settings says that updates are not available.

## Build it

GitHub builds it: push to the branch `linux`, and the ISO is under Artifacts on the run's page. The workflow also installs it
in a virtual machine. `linux/Containerfile` is the system, `linux/iso` the installer, `linux/test` the test.
Your own sound packs go to `/var/lib/launchr/packs` on the device, or on a USB stick, as [described](SOUNDS.md).
