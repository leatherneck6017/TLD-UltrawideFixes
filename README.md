# Ultrawide Fixes

[![Total Downloads](https://img.shields.io/github/downloads/leatherneck6017/TLD-UltrawideFixes/total.svg?label=total%20downloads)](https://github.com/leatherneck6017/TLD-UltrawideFixes/releases)
[![Latest Downloads](https://img.shields.io/github/downloads/leatherneck6017/TLD-UltrawideFixes/latest/total.svg?label=latest%20downloads)](https://github.com/leatherneck6017/TLD-UltrawideFixes/releases/latest)

Small fixes for ultrawide monitors (21:9, 32:9 and other wide screens) in The Long Dark: held items and hands framing without touching your main FOV, and ESC menus that stay centered instead of hugging the screen edges.

On ultrawide the game's hand camera ends up zoomed in, so held items look too big, get shoved to the right edge and are cropped at the bottom. This mod puts the hand camera back to what it would be on a 16:9 screen, and lets you nudge the hands around.

Everything is worked out from your screen's aspect ratio, so it isn't tied to one resolution. It's been tested on both 21:9 and 32:9 and should work on any screen wider than 16:9.

## Features

- Puts the hand camera back to the FOV it would have on a 16:9 screen, so held items aren't zoomed in on ultrawide. Your main FOV isn't touched.
- Lets you nudge held items left, right, up, down, forward or back. The default sideways offset is based on your screen's aspect ratio.
- Fades the offset out while you aim down sights, following the game's own aim animation, so the sights stay lined up with the center of the screen.
- Mirrors the sideways offset for items held only in the left hand, like the crank lamp.
- Keeps the ESC menus (PAUSE, OPTIONS and the pages in them) inside a centered 16:9-wide area instead of hugging the screen edges.

## Requirements
- The Long Dark (tested on v2.61)
- MelonLoader v0.7.2
- ModSettings

## Settings
Find them in OPTIONS > MOD SETTINGS > ULTRAWIDE FIXES. Changes show up right away while the menu is open.

- **Enable**: turns the mod on or off.
- **FOV mode**: Off leaves the game alone, Match 16:9 uses the FOV the hand camera would have on a 16:9 screen, Custom uses the vertical FOV slider.
- **Custom vertical FOV**: used in Custom mode.
- **Aspect override**: advanced. 0 reads the aspect from the game's saved resolution.
- **Offset X / Y / Z**: moves held items right, up and away from you, in meters. The default Offset X depends on your screen's aspect ratio: it's 0 on 16:9 or narrower, about 0.1 on 21:9 and 0.3 on 32:9. It follows your screen if you change resolution, until you change it yourself.
- **Mirror offset for left-hand items** and **Blend offset while aiming**: keep left-hand items like the crank lamp on the right side and keep the sights centered while aiming.
- **Center menus**: keeps the ESC menus (PAUSE, OPTIONS and the pages in them) inside a centered 16:9-wide area. Does nothing on 16:9 or narrower screens.
- **Fix crank lamp arms**: if the Crank Lamp mod leaves its arm animation attached after cranking, this removes it so your hands go back to normal. Does nothing without that mod.
- **Log key**: P by default. Writes a short summary of the screen, mod settings, cameras, held item, aim, menus and crank lamp fix to the MelonLoader log.

## Installation
<details><summary>Instructions</summary>

1. Install MelonLoader v0.7.2 and ModSettings.
2. Put the `UltrawideFixes` folder (with `UltrawideFixes.dll` and `manifest.json`) in your `Mods` folder.

</details>

## Credits

- Hinterland Studio for creating this amazing game
- Digitalzombie (DZ) for testing on 21:9
- The TLD Modding Discord for feedback and guidance

## Building from Source
<details><summary>Instructions</summary>

1. Set `TLDPath` in `src/UltrawideFixes/UltrawideFixes.csproj` to your The Long Dark folder.
2. Build `UltrawideFixes.slnx` in Release. The build copies the files to `Mods/UltrawideFixes` and relaunches the game.

</details>

## Issues

If you encounter any, please report them on the [GitHub Issues](https://github.com/leatherneck6017/TLD-UltrawideFixes/issues) page or contact me directly on the [TLD Modding Discord](https://discord.gg/tldmodding) (@leatherneck6017).

## AI Disclaimer

AI tools were used during development for research and troubleshooting. All code was reviewed and tested in-game.

## License

This project is open source and available under the [MIT License](LICENSE.txt).
