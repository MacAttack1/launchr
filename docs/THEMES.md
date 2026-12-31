# Make a theme

**On the device:** Settings, Appearance, Theme, "Make your own". Everything changes while you choose. Press X on one of your
themes to change it, share it as a file or delete it. "Import a theme" finds `.launchrtheme` files in Downloads, on the desktop and on USB sticks.

**On a PC:** write a file named `theme.json`:

```json
{
  "launchrTheme": 1,
  "name": "Low Tide",
  "author": "Your name",
  "background": "#0B1B1F",
  "top": "#071215",
  "glow": "#2C7A7B",
  "surface": "#17363C",
  "accent": "#FFC27A",
  "text": "#F2F7F5",
  "quiet": "#A9C2C0",
  "layout": "shelf",
  "scene": "waves",
  "corners": 0.6,
  "tiles": "square",
  "font": "launchr",
  "sceneOnHome": true
}
```

Put it in a zip file, together with `picture.jpg` or `picture.png` if you want a picture of your own behind the pages, and change the
file's ending from `.zip` to `.launchrtheme`. A `theme.json` by itself can be imported too. To start from an existing theme, share one and open it as a zip.

| Name | Meaning |
|---|---|
| `background`, `top`, `glow` | The background, its upper part and the light in it |
| `surface` | Buttons and panels |
| `accent` | The chosen thing, progress and symbols |
| `text`, `quiet` | Important and less important text |
| `layout` | How the pages are laid out, see below. Left out: `launchr` |
| `music` | Menu music: `none`, `glimmer`, `tide`, `ribbon`, `depths`, `lounge`, `sunroom`, `reactor`, `neon`, `coin`, `trail`, `lamplight` or `checkout` |
| `scene` | The drawing behind the pages: `rods`, `stars`, `waves`, `silk`, `drift`, `towers`, `core`, `blades`, `tiles`, `road`, `arcade`, `contours`, `window`, `shop` or `plain`. A picture replaces it |
| `corners` | From 0, square, to 1.5, very round |
| `tiles` | Games on Home: `tall` or `square` |
| `font` | `launchr`, `plain`, `technical`, `pixel`, `round`, `book` or `sign` |
| `sceneOnHome` | `true` keeps the theme's background on Home, `false` shows the chosen game's picture |

| `layout` | Home looks and moves like |
|---|---|
| `launchr` | LAUNCHR itself |
| `flow` | Night Drive: covers on both sides of a road, the chosen one turned to you |
| `scores` | Arcade: a table of high scores, in which hours played are the score, beside the screen of a cabinet |
| `map` | Overworld: a path with a stop for every game, and a figure that walks along it |
| `cases` | Game Room: game cases on a shelf, the chosen one taken out |
| `store` | No Late Fees: a video rental store. Signs hang over the aisles, games are tapes on shelves, a game's page is the counter with a receipt, and a game starts behind the blue picture of a video recorder. Its neon signs are shown once at the start |
| `strip` | PS5: a small row of games at the top, the chosen game's picture everywhere, Play at the bottom left |
| `shelf` | PS4: a row of large squares, press up for the functions and down for the game |
| `cross` | PS3: categories from left to right, their entries from top to bottom, and the chosen one stays in place |
| `blocks` | PS2: a short menu beside the glass clock, and settings on a ring of glass blocks that turns |
| `mosaic` | Xbox Series: round shortcuts at the top, tiles of two sizes at the bottom |
| `blades` | Xbox 360: pages that slide sideways, with the edges of the others in view |
| `orb` | First Xbox: a menu that bends around a ball |

The layouts are drawn by LAUNCHR. They hold no pictures, sounds, letters or logos of the console makers.

Colours are `#RRGGBB`. Anything left out gets LAUNCHR's own value. A word that is not in these tables makes the file unreadable. Text that could not be read on its background is made
lighter or darker. A theme holds at most one picture, up to 20 MB and 8192 pixels wide or high, and never a program, so importing one is safe.

Files made with Nightglass, as LAUNCHR was called before 0.7.0, still work: they end in `.ngtheme` and begin with `nightglassTheme`.

Share only pictures that you may share. Logos and artwork of console makers and games belong to them.

## How a theme starts

The arrangement decides what is seen while LAUNCHR starts: `Strip`, `Shelf`, `Cross`, `Blocks`, `Mosaic`, `Blades` and `Orb` each have a start in the
manner of their console, in the colours of the theme and drawn for LAUNCHR (`Controls/Curtains.cs`). All other arrangements show the logo that takes off, and a video
store its storefront after it. Any button skips it, and with Reduce motion only the finished picture is shown.
