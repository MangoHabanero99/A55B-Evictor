# A-55B Evictor

A Blueprinter aircraft mod for **Nuclear Option**: the A-55B Evictor, a variable-sweep, twin-engine supersonic interdictor.

> The largest single-seater aircraft, the Evictor is a variable-sweep, twin-engine supersonic Interdictor specializing in high-speed, low-altitude attacks. A crew escape capsule protects the pilot from Mach 1+ speeds, and a spacious bomb bay provides ample room for munitions while its 8 wing pylons allow for a maximum exterior payload of 11,000kg. It also features 2 side bays on the nose for defensive heat-seeking missiles.

## AI disclaimer

This mod was made with AI assistance. The aircraft's design and direction, and all testing and verification in game, are the author's. Much of the Blender modelling and texturing work (built and refined through scripts) and all of the code were done with AI. No external assets were borrowed: the model, textures and liveries are the mod's own, and game content is loaded from your own copy of the game (see Usage rights).

## Requirements

| | Version |
| --- | --- |
| Nuclear Option | 0.35 |
| BepInEx | 5 |
| [Blueprinter](https://github.com/nikkorap/NOBlueprinter-Releases) | 2.2.0 or newer |

## Installation

### With NOMNOM

Install *A-55B Evictor* from the mod list. NOMNOM installs Blueprinter with it.

### By hand

1. Close the game.
2. If the game has no `BepInEx` folder yet, install [BepInEx 5](https://github.com/BepInEx/BepInEx/releases) (the Windows x64 build): unzip it into the game folder, the one that holds `NuclearOption.exe`, then start the game once and close it. This creates `BepInEx\plugins`.
3. Download Blueprinter 2.2.0 or newer from [its releases](https://github.com/nikkorap/NOBlueprinter-Releases/releases) and put the DLL in `BepInEx\plugins`.
4. Download `A-55B_Evictor_<version>.dll` from [Releases](../../releases) and put it anywhere under `BepInEx\plugins`.
5. Start the game. The A-55B Evictor appears in the aircraft list.

To update, replace the old `A-55B_Evictor_<version>.dll` with the new one. To uninstall, delete it.

The single DLL holds the aircraft's code and its Blueprinter package. Blueprinter finds the package inside the DLL when the game loads. Check `BepInEx\LogOutput.log` for:

```
A-55B Evictor runtime 0.1.0 loaded.
```

## What's in it

- **Swing wing:** the wings sweep automatically or by hand, and stores on the wing pylons limit how far they may sweep. The HUD shows the wing angle and, in red, the sweep the stores forbid.
- **Weapons:**
  - Forward, rear and combined internal weapon bays, with rotary drums for bombs and missiles, a 76 mm bay cannon (120 rounds) and twin 25 mm bay cannons.
  - Eight wing pylons (glove, inner, middle and outer pairs), including six-round and paired racks and a 25 mm cannon pod on the glove.
  - Two side bays on the nose for heat-seeking missiles.
  - A laser designator pod for the outer pylons.
- **Escape capsule:** ejecting fires the whole cockpit away on rockets and lowers it under parachutes; the pull handle comes out as you eject.
- **Damage:** the airframe breaks up into sections, damage shows on the skin, and a lost nose takes the radar and the big cockpit screens with it.
- **Cockpit:** five cockpit screens (radar and targeting camera, moving map, engines and fuel, airframe health and stores, a weapon and countermeasure strip), a flight telemetry screen, a boot-up sequence, an RWR lamp with a lock tone and a physical HUD.
- **Engines:** twin afterburning engines with animated nozzle petals that open with power and reheat.
- **Liveries:** ten: Woodland Camo, Black, Desert Camo, Blue Digital, Arctic Fleck, Nightfighter, Tiger Stripe, Alpine Splinter, Ghost, Blue & White Pixel.
- **AI:** AI pilots fly the game's own AI, like stock aircraft.

## Building from source

The DLL's code is all in [`src`](src). [`BUILDING.md`](BUILDING.md) explains how the release DLL is compiled and how the Blueprinter package is embedded in it.

## Credits

- Built with [Blueprinter](https://github.com/nikkorap/NOBlueprinter-Releases) by nikkorap.
- Runs on [BepInEx](https://github.com/BepInEx/BepInEx).
- Nuclear Option is by Shockfront Studios. This mod is not affiliated with or endorsed by Shockfront Studios.
- **Telemetry screen lettering:** drawn from the [Cascadia Mono](https://github.com/microsoft/cascadia-code) typeface, © Microsoft Corporation, under the [SIL Open Font License 1.1](https://openfontlicense.org). Only a rasterised glyph sheet ships, not the font.
- **AGR-50 launch sounds:** original, synthesised for these mods (no third-party or game audio).

The same credits are embedded in the release DLL as `CREDITS.txt`.

## Usage rights

**Code: free to use.** The source code in this repository ([`src`](src) and [`tools`](tools)) may be read, used, changed and shared, in other mods too. A credit back to this project is appreciated.

**Aircraft art: all rights reserved.** The 3D model, textures, liveries, cockpit art and the Blueprinter package built from them, inside the release DLL, belong to the author. You may download the mod and play with it. Do not re-upload, redistribute, modify or reuse the model or any of its art, in whole or in part, without the author's written permission.

**Telemetry lettering.** The glyph sheet drawn from Cascadia Mono is not covered by the reservation above; it stays under the SIL Open Font License 1.1 (see Credits).

**Game content.** Nuclear Option and its assets belong to Shockfront Studios. All game content the mod uses (weapons, materials, effects, sounds, the pilot) is loaded from your own copy of the game through Blueprinter, not shipped.
