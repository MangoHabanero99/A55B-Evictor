# A-55B Evictor

A Blueprinter aircraft mod for **Nuclear Option**: the A-55B Evictor, a variable-sweep, twin-engine supersonic interdictor.

> The Evictor is a variable-sweep, twin-engine supersonic Interdictor built for strike roles ranging from high-speed, low-altitude attacks to high-altitude bombardment with its 76mm cannon. Two massive afterburning engines push it near Mach 1.5 at sea level, while its Terrain Following Radar (TFR) lets it hold supersonic pace at treetop height. If critically damaged, a crew escape capsule allows safe ejection at Mach 1+.

## AI disclaimer

Like the SB-3 Super Buccaneer, the Blender model was hand made from scratch by me. AI was used for all the coding into Nuclear Option and for designing the cockpit.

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
A-55B Evictor runtime 1.0.8 loaded.
```

## What's new in 1.0.8

### New Features
- Fuel dump: hold the engine key (Toggle Engine) in flight to dump fuel and burn it behind the tail. It stops at 20% fuel and flares work less well while it burns
- Voice calls for TFR and the fuel dump. Each can be turned off in the settings
- The flight info screen shows the keys for TFR and the fuel dump
- Two new skins, Bare Metal and Woodland Stalker, and a cleaner finish on the others. Skins made for 1.0.0 and newer still fit
- AGR-50: new rocket, and new pods with a launch door on each tube, including a 12-tube pod for the glove pylons
- New loads: AGM-68 x4, AGM-99 x3, GBM-500LR x2, GPO-2P Auger x2 and AShM-300 on the glove pylons, GPO-500 x2 and PAB-250 x3 on the outer pylons
- New throttle handles and landing gear lever
- Deeper engine sound and a stronger afterburner outside, both softer in the cockpit, and a quieter radar lock tone
- New default loadout, and a new loadout for the Depot Strike mission

### Bug Fixes
- Weapons of one kind leave the outer pylons first, then the inner ones, and the bomb bays last
- The AGR-50's aiming circle on the 3D HUD has its right size, and its range ring fills with distance
- The stores page shows LOST for a pylon that has broken off
- The gear lever flips when you use it instead of creeping along with the legs
- The flight assist message says Flight Assist, not Stability Assist
- Gaps at the 25mm and 76mm guns, stray lines on the skins, and a canopy frame that looked paper-thin from outside

### Balance Changes
- Fuel: 12,000 kg (was 10,000). That lasts 50 minutes at full power without afterburner (was 42), or 20 minutes with it (was 17)
- Maximum weight: 45 t (was 40 t)
- AGR-50: top speed Mach 3.2 (was 3), armor penetration 2,100 (was 2,000), a 10-second motor (was 20), slightly less agile, $200K a round (was $150K)
- The glove pylons carry the most now, and the pylons further out carry less. With the worst load the wings still sweep to 53 degrees (was 39)
- Most you can carry of each weapon, all stations together:
  - More: AGR-50 48 (was 36), PAB-250 52 (was 48), GBM-500LR 12 (was 10), AShM-300 5 (was 3)
  - Fewer: PAB-125 72 (was 82), PAB-80LR 62 (was 72), PAB-250LR 46 (was 48), AGM-68 30 (was 32), AAM-29 and AAM-36 12 each (was 14), MMR-S3 8 (was 10), and with Aryx's weapon pack one 30mm swivel gun, now under the rear bay (was 2 on the glove pylons)

Older versions are in the [changelog](CHANGELOG.md).

## What's in it

- **Supersonic Interdictor:** Variable-sweep, twin-engine airframe for Mach 1.2+ low-altitude strike missions, equipped with a crew escape capsule. Can also reach Mach 2+ at higher altitudes.
- **Heavy Payload:** Spacious internal bomb bay plus 8 wing pylons carrying up to 11,000kg of external ordnance. Combined bomb bay loadout allows LOTS of rotary bomb bay options.
- **Can hold its own in air-to-air:** 2 nose side bays for defensive heat-seeking missiles and a lot of payload options for the Scythe and Scimitar.
- **76mm Cannon:** Compact forward-bay autoloaded 76mm gun firing guided projectiles to snipe ground targets from far away.
- **Diverse Playstyles:** Low RCS if you only fly with internal munitions, or come in loud and hot with all pylons equipped. Alternatively, it can be a decent air-to-air fighter with generous missile capacity and 25mm rotary cannons.
- **Terrain Following (TFR):** Hold Flight Assist to let the aircraft hug the terrain at 25, 50 or 75 m, with a terrain radar page in the cockpit. AI pilots fly it fast and low too.
- **Fuel dump:** Hold the engine key (Toggle Engine) in flight to dump fuel and burn it behind the tail. A short press still switches the engines off.
- **Included mission:** *[A-55B Evictor] Depot Strike*, a solo strike on a PALA vehicle depot at a heavily defended airbase.
- **Works with Aryx's weapon pack (optional):** With the pack installed, 24 of its loads can be fitted to the pylons and bays, including a rotary drum of 20 AGM-76 Atlatl. Four bigger bay loads of its AGM-76 and AGM-27 missiles are put together in your game when it starts. Only the names are referenced: nothing of the pack is included here.
- **12 Custom 4K Liveries:** Works for both BDF and PALA with the decals applying based on faction.

## Settings

Start the game once with the mod installed, then open `BepInEx\config\evictor.a55b.cfg` (or use the in-game Configuration Manager if you have it).

| Setting | Default | What it does |
| --- | --- | --- |
| Terrain following: `Height` | `25` | Height the terrain following holds, in metres: 25, 50 or 75. |
| Terrain following: `Voice` | `true` | A voice says TFR on, TFR off and TFR standby. |
| Fuel dump: `Voice` | `true` | A voice says fuel dump on and fuel dump off. |
| Controls | | For information only: the TFR uses your Flight Assist key and the fuel dump your Toggle Engine key, both set in the game's own controls menu. |
| Cockpit: `Display look` | `A-55B` | Look of the engine, radar and stores screens. `A-55B`: the aircraft's own sharp pages. `Default`: the plainer look, with the game's own dials and radar. Takes effect at once. |
| Aircraft stock: `A-55Bs in missions` | `true` | The main switch. Each time a factory finishes an SFB-81, its side also gets one A-55B, and a mission's starting SFB-81s count the same way. Off: missions give nobody an A-55B, neither players nor the AI. Free flights, and missions made with A-55Bs in them, always have them. |
| Aircraft stock: `Heartland`, `Ignus Archipelago` | `Both` | Which side's factories supply A-55Bs on that map: `Both`, `BDF`, `PALA` or `None`. |
| Aircraft stock: `Inverno Highlands (Cold Front)` | `BDF` | The same, for the map of Cold Front. |
| Radar warning (RWR): `Dash light` | `true` | Off: the warning light on the dash stays dark when a radar finds or locks you. |
| Radar warning (RWR): `Lock tone volume` | `100` | Loudness in percent of the A-55B's own tone while a radar has you locked, 0 to 200. The game's own warnings are not changed. |

The aircraft stock settings take effect from the next mission. In multiplayer the host's settings count.

## Custom skins

Make your own with the [A-55B Skin Template](https://github.com/MangoHabanero99/A55B-Skin-Template): a layered Photoshop file, a part map and a Blender file for painting in 3D. It is for 1.0.0 and newer; skins made for it do not fit older versions.

## Building from source

The DLL's code is all in [`src`](src). [`BUILDING.md`](BUILDING.md) explains how the release DLL is compiled and how the Blueprinter package is embedded in it.

## Credits

- Built with [Blueprinter](https://github.com/nikkorap/NOBlueprinter-Releases) by nikkorap.
- Runs on [BepInEx](https://github.com/BepInEx/BepInEx).
- Nuclear Option is by Shockfront Studios. This mod is not affiliated with or endorsed by Shockfront Studios.
- **Takeoff music:** ["Pacific Shrapnel"](https://teknoaxe.com/Link_Code_3.php?q=2338&genre=Metal) by TeknoAXE, licensed under [Creative Commons Attribution 4.0 International (CC BY 4.0)](https://creativecommons.org/licenses/by/4.0/). Changes: the first six seconds were cut, with a short fade-in, and the track was re-encoded for the game. The same credit is embedded in the release DLL as `CREDITS.txt`. TeknoAXE does not endorse this mod.
- **Telemetry screen lettering:** drawn from the [Cascadia Mono](https://github.com/microsoft/cascadia-code) typeface, © Microsoft Corporation, under the [SIL Open Font License 1.1](https://openfontlicense.org). Only a rasterised glyph sheet ships, not the font. The same credit is embedded in the release DLL as `CREDITS.txt`.
- **Optional weapons:** the weapon pack is by Aryx. This mod only refers to its weapons by name.
- **AGR-50 launch and fuel dump sounds:** original, synthesised for these mods (no third-party or game audio).
- **Voice calls:** synthetic speech made with [Kokoro-82M](https://huggingface.co/hexgrad/Kokoro-82M) by hexgrad, Apache License 2.0.

## Usage rights

**Code: free to use.** The source code in this repository ([`src`](src) and [`tools`](tools)) may be read, used, changed and shared, in other mods too. A credit back to this project is appreciated.

**Aircraft art: all rights reserved.** The 3D model, textures, liveries, cockpit art and the Blueprinter package built from them, inside the release DLL, belong to the author. You may download the mod and play with it. Do not re-upload, redistribute, modify or reuse the model or any of its art, in whole or in part, without the author's written permission.

**Takeoff music.** "Pacific Shrapnel" is not covered by the reservation above. It stays under CC BY 4.0 (see Credits).

**Telemetry lettering.** The glyph sheet drawn from Cascadia Mono is not covered by the reservation above. It stays under the SIL Open Font License 1.1 (see Credits).

**Game content.** Nuclear Option and its assets belong to Shockfront Studios. All game content the mod uses (materials, textures, shaders, the pilots and the ejection seats) is loaded from your own copy of the game through Blueprinter, not shipped.
