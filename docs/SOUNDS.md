# Music and sounds

Settings, Sound and screen:

- **Menu music**: left and right change the volume, A switches it off and on. It is silent in games, stores and Desktop Mode.
- **Music for this theme**: one of LAUNCHR's twelve pieces, none, or a file of your own (MP3, M4A, AAC, FLAC, WAV or WMA).
  LAUNCHR looks in Downloads, in Music and on USB sticks, and keeps a copy.
- **Sounds for this theme**: a pack of your own.

## Make a sound pack

Put sound files into a folder or a zip file (`.zip` or `.launchrsounds`) in Downloads, in Music or on a USB stick, then choose it under
"Sounds for this theme". The names say what each file is for:

| Name | When it is heard | Other names that are understood |
|---|---|---|
| `move` | The choice moves | cursor, focus move, scroll |
| `select` | A | decide, enter, confirm |
| `back` | B | cancel, return |
| `open` | A page or menu opens | option, enter menu, open option menu |
| `start` | LAUNCHR starts, up to 20 seconds | startup, boot, bootup, coldboot |
| `done` | A download is ready | trophy, achievement, notification |
| `fail` | Something went wrong | error |
| `music` | Menu music | main menu, menu, ambience |

Numbers in front, capitals, spaces and a leading "SND" or "SE" do not matter. What is missing keeps LAUNCHR's sound. A second
pack adds to the first, so music and sounds can come separately.

LAUNCHR brings no sounds or music of a console maker, and theme files that you share never contain any. Use only recordings that you may use.

## Make a pack the default on your devices

Put packs into a folder named `packs` next to `Build-LaunchrIso.ps1` before you make the ISO (or give another folder with `-PackFolder`).
A pack whose name begins with a theme's identifier becomes that theme's default when LAUNCHR starts, with nothing to choose: `PS5`, `PS4`, `PS3`,
`PS2`, `XboxSeries`, `Xbox360`, `XboxFirst` or `NoLateFees`, for example `PS4 sounds.launchrsounds`. Music or sounds that the user chose stay, and a pack that
was removed does not come back. Such an ISO is for your own devices only.
On a device that has LAUNCHR already, put the `.launchrsounds` file into Downloads, also in a folder there, or plug in a USB stick that has it. LAUNCHR takes it over at its next start.

## The pieces

The Xbox Series and Xbox 360 themes have none of their own. For every theme another piece can be chosen in Settings.

Glimmer, Tide, Ribbon, Depths, Lounge, Sunroom, Reactor, Neon, Coin, Trail and Lamplight are calculated on the device by `Nightglass.Core/Music/Composer.cs`. They are
original, and no recording is included.
