# Changelog

## 0.1.2

Requires Nuclear Option 0.35 and Blueprinter 2.2.0 or newer.

Balance
- Cost $180M -> $200M (still rank 4)
- Thrust per engine 85 + 45 kN -> 95 + 55 kN (dry + afterburner)
- Fuel 9 t -> 10 t; the afterburner burns about three times as much: about 16 minutes on full tanks (was 25), about 39 without it
- Afterburner heat 16.8 -> 20; idle and full dry power unchanged
- More drag with the wings swept: sweeping them used to cancel nearly all of the airframe's drag
- Jammer recharges in 35 seconds at full power, before the radar's share (was 42)
- AGR-50 Heart Piercer carries 6 rounds (was 5); the SB-3 Pave Spike extends lasing and spotting to 20 km

New
- Terrain following (TFR): hold Flight Assist to fly at 25, 50 or 75 m (set in the config), with a terrain radar page, HUD label and TFR lamp
- AI pilots fly it fast and low, following the terrain
- Overspeed warning and cockpit shake from Mach 1.5 at sea level, higher up at higher speeds
- Shares aircraft stock with the SFB-81, so SFB-81 factories supply both (can be turned off in the config)
- Spawns in underground and large aircraft hangars
- GPO-N 1.5kt x2 and x4, and 250kt x4, for the forward weapon bay
- Weapon and countermeasure readouts on the HUD, as on stock aircraft

Visuals
- Redesigned engine, stores, radar and telemetry screens, with start-up text during boot
- Cockpit greens follow your HUD color
- Sharper cockpit textures, leather glare shield, sunlight and shadows in the cockpit, visible inner canopy glass
- Thicker engine nozzle petals without gaps, and a softer glow inside the engine
- Warning lamps light up fully; white landing gear lights; weathered AGR-50 pod

Fixed
- Engines not starting when you spawn with the throttle above zero, also on other players' servers
- Stores screen: wrong round counts on the wing pylons, and one box for two different outer pylon loads
- HUD damage drawing cut off by the bottom of the screen
- Landing camera blocked by the aircraft itself; flickering cockpit light
- Missing sounds and effects on game 0.35: bullet hits, 25mm ground impacts, escape capsule splash
- A shot-off nozzle leaving its engine pushing sideways
- 76mm cannon shots cutting out in the cockpit during busy fights
- Telemetry: fuel flow with the engines off, weight after losing parts, mission clock for late joiners
- "SB-10" labels in the cockpit, and loose floating parts

## 0.1.1

Requires Nuclear Option 0.35 and Blueprinter 2.2.0 or newer.

Fixed
- The targeting camera on the centre screen shows the whole picture again: the range, GRID, MODE and magnification labels were cut off at its sides on game 0.35

Changed
- Faster loading: the package no longer carries ten unused copies of the combined-bay rotary racks (3,463 stock references to link at load instead of 5,044). Every loadout option is unchanged

## 0.1.0

First public release, for Nuclear Option 0.35 with Blueprinter 2.2.0 or newer.

- The A-55B Evictor: a variable-sweep, twin-engine supersonic interdictor with an escape-capsule cockpit. Rank 4, $180M.
- Swing wing with a sweep limit set by the stores on the wing pylons, shown on the HUD.
- Forward, rear and combined weapon bays (rotary drums, a 76 mm bay cannon, twin 25 mm bay cannons), eight wing pylons and two nose side bays for heat-seeking missiles.
- Airframe breakup by sections and skin damage; a failed nose takes the radar and the big cockpit screens with it, while the weapon and countermeasure strip keeps working.
- Five cockpit screens, a flight telemetry screen, a boot-up sequence, a physical HUD and an RWR lock tone.
- Ten liveries.
