# Changelog

All notable changes to this project will be documented in this file.

## [1.0.0] - 11-Dec-26
### Added
- Hand camera FOV modes: Off, Match 16:9 (the default) and Custom. Match 16:9 gives the hand camera the FOV it would have on a 16:9 screen, so held items aren't zoomed in on ultrawide. Your main FOV isn't touched.
- Hands offset sliders for X, Y and Z, so you can nudge held items where you like. The default X offset is based on your screen's aspect ratio: 0 on 16:9 or narrower, about 0.1 on 21:9 and 0.3 on 32:9.
- The offset fades out while you aim down sights and back in when you lower the weapon, following the game's own aim animation. This works with the revolver, rifle, bow and flare gun, so the sights stay lined up with the center of the screen.
- The X offset is mirrored for items held only in the left hand, like the crank lamp.
- Center menus (on by default) keeps the ESC menus, including PAUSE, OPTIONS and MOD SETTINGS, inside a centered 16:9-wide area instead of hugging the screen edges. The MOD SETTINGS scrollbar is moved along with the list.
- Fix crank lamp arms (on by default) cleans up after the Crank Lamp mod's arm animation, even if you switch items right after cranking, so your hands don't stay out of place. Does nothing without that mod.
- Press P to write the screen, camera and hand camera values to the MelonLoader log. You can change the key in the settings.
