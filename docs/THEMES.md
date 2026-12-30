# Make a theme

**On the device:** Settings, Appearance, Theme, "Make your own". Everything changes while you choose. Press X on one of your
themes to change it, share it as a file or delete it. "Import a theme" finds `.ngtheme` files in Downloads, on the desktop and on USB sticks.

**On a PC:** write a file named `theme.json`:

```json
{
  "nightglassTheme": 1,
  "name": "Low Tide",
  "author": "Your name",
  "background": "#0B1B1F",
  "top": "#071215",
  "glow": "#2C7A7B",
  "surface": "#17363C",
  "accent": "#FFC27A",
  "text": "#F2F7F5",
  "quiet": "#A9C2C0",
  "scene": "waves",
  "corners": 0.6,
  "tiles": "square",
  "font": "nightglass",
  "sceneOnHome": true
}
```

Put it in a zip file, together with `picture.jpg` or `picture.png` if you want a picture of your own behind the pages, and change the
file's ending from `.zip` to `.ngtheme`. A `theme.json` by itself can be imported too. To start from an existing theme, share one and open it as a zip.

| Name | Meaning |
|---|---|
| `background`, `top`, `glow` | The background, its upper part and the light in it |
| `surface` | Buttons and panels |
| `accent` | The chosen thing, progress and symbols |
| `text`, `quiet` | Important and less important text |
| `scene` | The drawing behind the pages: `stars`, `waves`, `silk`, `drift`, `towers`, `core`, `blades`, `tiles` or `plain`. A picture replaces it |
| `corners` | From 0, square, to 1.5, very round |
| `tiles` | Games on Home: `tall` or `square` |
| `font` | `nightglass`, `plain` or `technical` |
| `sceneOnHome` | `true` keeps the theme's background on Home, `false` shows the chosen game's picture |

Colours are `#RRGGBB`. Anything left out gets Nightglass's own value. Text that could not be read on its background is made
lighter or darker. A theme holds at most one picture, up to 20 MB and 8192 pixels wide or high, and never a program, so importing one is safe.

Share only pictures that you may share. Logos and artwork of console makers and games belong to them.
