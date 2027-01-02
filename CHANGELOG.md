# Changes

Each release on GitHub shows its part of this file, and Settings, Updates shows it on the device.

## 0.8.9
- Fixed: after Media had shown its pictures, leaving it made the whole screen empty until LAUNCHR was started again.

## 0.8.8
- Legion Go S: the sides are swapped. The upper left button (Legion L) opens the main menu, held it switches between Gaming and Desktop Mode. The upper right one (Legion R) opens the quick menu. Buttons that you gave another task keep it.
- New main menu in the manner of handheld consoles: Home, Library, Store, Friends & Chat, Media, Storage, Downloads, Settings and Power in a column, with search, network, battery and time above. During a game, the game stands on top, with Resume game, Controller settings, View game details, Achievements, Guides and Exit game beside it. Power holds Desktop Mode, sleep, restart and shut down.
- New quick menu with pages behind a rail of signs: notifications, friends, quick settings, performance, music, help and extras. It opens on performance: battery, overlay level, power profile, and with a graphics driver from AMD frame limit, VRR and tearing. HDR works with every driver, on a screen that can do it. A game can have its own power profile.
- Friends & Chat opens Discord inside LAUNCHR, and offers to install it. Discord is optional.
- Media shows Windows' Pictures folder with a viewer. Storage shows drives and folders, opens files, and copies, moves, renames and deletes them. It never replaces a file, and what you delete goes into the Recycle Bin. A drive without one, such as most USB sticks, deletes for good, and Storage says so first.
- Fixed: after a change in the quick menu, the next press of a button could go to the page behind it.

## 0.8.7
- Legion Go S: the upper right button beside the screen (Legion R) opens the main menu, held it switches between Gaming and Desktop Mode. The upper left one (Legion L) opens the quick menu. View and Menu below them belong to the games alone. Buttons that you gave another task keep it.
- The quick menu leads out of a game: Return to game and Exit game are at its top. Also for a game that was not started from LAUNCHR.
- Sliders have a dot, and can be moved with a finger or the mouse. Touching the volume slider no longer mutes the sound.
- Fixed: the taskbar could stay over Gaming Mode after Desktop Mode, when Explorer was slow to leave or came back by itself. It is hidden at once now, on every screen, and watched for as long as Gaming Mode lasts.

## 0.8.6
- Fixed: the start animation no longer plays over a game. It came whenever LAUNCHR started again or came back from the desktop. It now plays once, when the device starts. If LAUNCHR has to start again during a game, it does so out of sight, without sound, and leaves the screen to the game.
- Fixed: after such a restart LAUNCHR could stay on slow drawing by the processor, which made every animation choppy.
- While a game runs, LAUNCHR hides its window, gives its memory back and lets the game have the processor first. The menus still work.
- LAUNCHR never closes Steam while Steam runs a game, also when the game was not started from LAUNCHR.
- A game whose first program only starts the real one keeps the screen.
- Animations follow the pictures of the screen instead of a timer, so they are even, and the library no longer loads into the middle of the start animation.
- New: remove Windows' extra apps, such as Copilot, Teams, News and Widgets, under Settings, System. Or run "Nightglass.Setup.exe bloatware remove" as administrator. "Build-LaunchrIso.ps1 -RemoveBloatware" makes an ISO that does it during the installation. Settings can be put back, and every removed app has a link to its page in the Microsoft Store.
- New: Settings, System information, Save a report. It writes LAUNCHR's logs and what Windows noted about crashes into one file in Downloads. Nothing is sent.

## 0.8.5
- Downloads go on by themselves after the device was switched off or lost its network. LAUNCHR waits for Wi-Fi first, and a lost connection no longer counts as a failure.
- Fixed: Resume did nothing when Steam itself had the download paused. LAUNCHR now lifts that pause, and starts Steam once more in the background when it does not go on. What you pause yourself stays paused until you choose Resume.
- New main menu at the left edge, on the guide button: return to or close the game, Home, Library, Downloads, Stores, Settings, Desktop Mode, sleep, restart and shut down. In the launcher, the Menu button opens it too.
- The quick menu at the right edge is now for the device: volume, brightness, power profile, Wi-Fi, Bluetooth, overlay, display and screenshot. Any controller opens it with Guide and A together.
- Legion Go S: the left Legion button opens the main menu and the right one the quick menu. Y1 and Y2 are the keys F13 and F14 to Windows, Steam and games, for as long as you hold them. Settings, Buttons lists all four and gives each another action or key.
- Legion Go S, Legion Go and other Lenovo gaming devices: the power profile switches the device's own modes, Quiet, Balanced and Performance (8, 16 and 25 W on the Legion Go S), which also set the fan.
- Volume buttons on the device or a keyboard work in Gaming Mode.
- Bluetooth shows the paired devices at once, says which are connected, and can remove them.
- Button settings from before this version are kept. Only the guide button moves from the quick menu to the main menu.

## 0.8.4
- The ISO no longer lets Windows Update install BIOS and firmware updates by itself, which could happen in the middle of the installation. Graphics, Wi-Fi and all other drivers still come from Windows Update. BIOS updates are now yours to start, from the maker's support page.
- To change it, in an administrator terminal: `"C:\Program Files\Nightglass\Nightglass.Setup.exe" firmware-updates allow` or `hold`. Devices that already have LAUNCHR keep their setting until you do. Uninstalling LAUNCHR allows them again.

## 0.8.3
- Fixed: with a large library LAUNCHR used more and more memory, up to several gigabytes, until Windows had none left for Steam ("steamwebhelper.exe is not responding", "out of memory"). Every change of the list loaded the covers of all games again, and the old ones were cleared away far too late.
- Covers in the Library are loaded when they come near the screen and let go when they leave it. Pages that are not shown no longer do any work.
- When a game starts, LAUNCHR gives it the memory of the pictures it kept.

## 0.8.2
- Home shows only games that are installed, in every theme. Games you own but have not installed stay in the Library with their grey covers.
- A game that is being downloaded is in Downloads, and its progress stands beside the clock. It comes to Home when it is ready to play.
- While nothing is installed, Home leads to the Library.

## 0.8.1
- The console themes start in the manner of their consoles: dust that gathers into light (PS5), a line that opens into waves (PS4), a ribbon across the dark (PS3), a flight over glass towers and then circling blocks (PS2), a green beam (Xbox Series), ribbons that close into a ball (Xbox 360) and a boiling core that bursts (first Xbox). LAUNCHR's own themes keep the logo that takes off. The theme you use decides at every start.
- Any button skips the start, and its sound with it. The menu music follows when the start sound has ended.
- The Xbox Series and Xbox 360 themes have no menu music any more. Lounge and Sunroom can still be chosen in Settings.
- The ISO builder takes your own sound packs along: put them into a folder named `packs` next to the script. A pack named after a theme, such as "PS4 sounds.launchrsounds", is that theme's default on every device installed from the ISO. A device that has LAUNCHR already takes such a pack from Downloads or a USB stick at its next start. There is nothing to import or choose. LAUNCHR itself still brings no recordings of a console maker.
- Fixed: music files over 60 MB in a pack were left out. The limit is 200 MB now.

## 0.8.0
- New theme: No Late Fees, a video rental store from the nineties, after the launcher of the same name. It comes in four looks: No Late Fees, Neon Nights, Mall Arcade and Horror Section.
- Signs hang over the aisles and slide along when you change the page. Games are tapes on shelves with stickers for new ones, staff picks and what is not installed. A recorder's display shows the battery, downloads and the time.
- Neon signs that flicker over a moving carpet greet you at the start. Any button opens the door.
- A game's page is the counter: the tape beside its receipt. A game starts behind the blue picture of a video recorder that rewinds its tape.
- The picture tears for a moment when the page changes, lines of an old television lie over it, and reels turn while something downloads. With Reduce motion all of this stands still.
- The theme has its own sounds for moving, choosing and starting, and a new piece of menu music, Checkout. Both can be replaced like those of every theme.
- Theme maker: the store, its background, its letters and its music can be used in your own themes.

## 0.7.0
- Nightglass is now called LAUNCHR, with a logo of its own: an L at the moment of a launch. Settings, library, themes, sound packs and downloaded games stay.
- Four new themes, each with its own Home, background, letters and music: Night Drive (covers along a road into the sunset), Arcade (a table of high scores beside a cabinet), Overworld (a path across a map with a stop for every game) and Game Room (game cases on a shelf by a rainy window).
- The start has a longer animation, in which the logo takes off. Any button skips it. With Reduce motion the finished logo is shown for a moment.
- The battery is in every theme and in the quick menu, with its real level, a bolt while it charges and red when it is low. A device without a battery shows it with a plug.
- Themes are shared as `.launchrtheme` files. Older `.ngtheme` files can still be imported.
- This release has two downloads. LAUNCHR-0.7.0.zip is the one to take. Nightglass-0.7.0.zip is only for the automatic update of devices with 0.6.0 or older.

## 0.6.0
- Fixed: nothing moved on devices without a graphics driver, such as virtual machines. Everything moves there now, too, drawn in a way that spares the processor.
- The console themes move more, and do not stop after a while when the device is plugged in. Pages come in the way each console shows them, and specks of light float over the game's picture in the PS5 theme.
- Menu music: seven quiet pieces written for Nightglass, one in the mood of each console. It fades out for games, stores and the desktop. Volume and choice are in Settings, Sound and screen.
- Your own music and sounds: choose a music file for a theme, or import a pack of sounds for moving, choosing, going back, starting and more. See docs/SOUNDS.md.
- New sounds when a download is ready or has failed.

## 0.5.0
- The console themes now change the whole launcher, not only its colours. Each has its own Home, its own way to move around and its own top bar.
- PS5: a small row of games at the top with the chosen game filling the screen. PS4: large squares, with the functions above them and the game below.
- PS3: categories from left to right and their entries from top to bottom. PS2: a short menu beside a glass clock, games as blocks, and settings on a ring of glass blocks that turns.
- Xbox Series: tiles of two sizes and round shortcuts. Xbox 360: pages that slide sideways. First Xbox: a menu around a glowing ball.
- Theme maker: choose any of these layouts for your own theme, with your own colours and picture. Theme files have a new line for it, "layout".
- New background: Glass clock.

## 0.4.1
- Fixed: the overlay showed no frame rate in games that draw with Vulkan or OpenGL. It also counts Nightglass's own pages now, and shows a dash while it waits for the first frame.
- The overlay has its own page: switch each of 18 items on or off, and put them below each other or side by side. It also says what is wrong if frames cannot be counted.
- New in the overlay: power of graphics card and processor, and the processor's temperature. More graphics cards report temperature and fan.
- The processor's own temperature needs the driver PawnIO. Nightglass installs it only if you ask for it on the overlay's page, and removes it there too.
- Settings are down from eight groups to five, and nothing is in two places any more. Wi-Fi and Bluetooth have one row each, with the switch on their page.

## 0.4.0
- Fixed: a game that Nightglass downloaded from Steam lost its artwork on Home once it was installed.
- A download shows a loading bar on Home, on the cover and on the game page. It says whether the game is preparing, downloading or installing, with size, speed and time left.
- New performance overlay in the style of MangoHud: frame rate, frame times with a graph, 1% and 0.1% lows, graphics load, temperature, fan and memory, processor load and clock, memory and battery. Four levels, eight places, and it reads your MangoHud.conf.
- Seven more colour themes: Harbour, Orchid, Cherry, Honey, Fern, Slate and the light Daybreak.
- Seven themes in the style of consoles: PS5, PS4, PS3, PS2, Xbox Series, Xbox 360 and the first Xbox. Each has its own background, shapes and tiles.
- Make your own theme in Settings, Appearance, Theme: colours, background or own picture, corners, tiles and letters. Share it as a file and import others.

## 0.3.0
- Games download inside Nightglass. Press Install on a game from Steam, Epic Games or GOG and it goes into a queue. No store opens.
- New Downloads page: progress, speed and time left, what comes next, and what is finished. Pause, change the order, put one in front, or cancel.
- Downloads go on after a restart, and wait while you play unless you choose otherwise. You pick the drive.
- Games that are not installed are grey. While one downloads, its colours rise from the bottom of the cover.
- Epic Games and GOG need no program of their own any more. You sign in once on the store's own page, inside Nightglass.
- Games start directly. Steam stays hidden in the background, and Epic Games and GOG titles start without their store. In Manage you can choose to start through the store instead.
- Manage can also update, repair and uninstall games.

## 0.2.1
- Stores open inside Nightglass. Their window sits in a frame of the launcher, also when it takes minutes to appear, so signing in no longer needs the desktop.
- Steam opens in its normal window, not in Big Picture.
- A controller works in those windows: left stick moves the pointer, A clicks, right stick scrolls, Y opens a keyboard, B goes back. A Keyboard button does the same for touch.
- Games you own but have not installed are listed for Steam, Epic and GOG, with an Install button.
- After the first Steam sign-in, Steam restarts once in the background so that it writes its list of games.
- Questions that a store asks before a game starts are brought to the front.
- The library looks for changes by itself, so downloads show their progress. A store that is still running no longer stops you from starting a game.

## 0.2.0
- New name: Nightglass, before this Vela. An installed Vela is replaced and its library and settings are kept.
- New Home: one row of large covers over the chosen game's own picture, with time played, achievements and players online now.
- Press Down for the game page: full-screen picture, screenshots, news and a Play button in the game's colour.
- News page for the games you played last. Hold LB or RB to see all areas.
- A cover screen while a game starts, interface sounds, and "Surprise me" in the library.
- Games without artwork get a painted night scene.
- Four colour themes: Midwatch, Aurora, Ember and Moonless.
- First start setup: language, internet, colours, game stores, quick menu button and power profile.
- Stores page: install the stores you use in one go, then open each one to sign in.
- English, Spanish, French, German and Brazilian Portuguese.
- Automatic updates with a switch and a "Check now" button.
