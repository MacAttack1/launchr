# TODO

## Next: prove it on Windows
- [x] Build the ISO on a Windows PC; it starts and installs Windows in Hyper-V
- [ ] Try Epic Games and GOG downloads with real accounts (Steam worked with 0.3.0)
- [ ] See the overlay over real games, with NVIDIA, AMD and Intel graphics
- [ ] Run 0.2.0 on Windows, also as an update over an installed Vela 0.1.3 ([test plan](TEST-PLAN.md))
- [ ] Decide where updates are published, then try a real update from one version to the next
- [ ] Fix what that finds
- [ ] Code signing, or a decision on Smart App Control

## Phase 1: research and architecture
- [x] Choose the shell architecture and record why
- [x] Application structure, Windows limits, decisions
- [ ] Button reports from real handhelds

## Phase 2: core experience
- [x] Launcher, automatic start, Gaming Mode, Desktop Mode, switching without restart
- [x] Crash recovery, failed-start fallback, watchdog
- [ ] Return to the mode in use before a game, when launched from Desktop Mode
- [ ] Set up automatic sign-in for accounts with a password (LSA secret)
- [ ] Hide sign-in elements on Enterprise and IoT with Custom Logon

## Phase 3: hardware
- [x] Learnable buttons, chords, short and long press
- [x] Quick menu: volume, brightness, battery, Wi-Fi, Bluetooth, display, profiles, capture, power
- [ ] Controllers other than Xbox type (GameInput)
- [x] Power modes of Lenovo gaming devices, through the maker's own interface
- [x] Extra buttons of the Legion Go S
- [ ] Free choice of watts and fan curves, and the modes of other makers
- [ ] Touch and gesture check on a real panel

## Phase 4: games
- [x] Steam, Epic, GOG, Xbox, Ubisoft, EA, Battle.net, Amazon, itch.io, Rockstar
- [x] One entry per game, favourites, collections, search, playtime, launch options, plugins
- [ ] Check every reader against the live client
- [ ] Add any program as a game from the interface (the library supports it; there is no screen yet)
- [x] Owned but not installed games for Steam, Epic Games and GOG
- [x] Download queue and direct starts for Steam, Epic Games and GOG
- [ ] Amazon downloads, for example through nile
- [ ] Metadata and artwork source for the other stores

## Phase 5: optimisation
- [x] Four reversible profiles, per-game profile
- [ ] Measure idle memory, start time and frame times against stock Windows before changing anything else
- [ ] Review background apps and services, each with a measured reason

## Phase 6: deployment
- [x] ISO builder, driver folder, setup with plan and undo, documentation
- [ ] Sign update packages, on top of the checksum check
- [x] Tests on GitHub's Windows machines (`.github/workflows/windows.yml`)
- [ ] ARM64
