# Changelog

## 1.0.10

Requires Nuclear Option 0.35 and Blueprinter 2.2.0 or newer.

Bug Fixes
- Cockpit warning lamps no longer flicker when lit
- READY / FAULT lights are evenly spaced

## 1.0.9

Requires Nuclear Option 0.35 and Blueprinter 2.2.0 or newer.

Bug Fixes
- Multiplayer slowdown: an A-55B flying near you used to cost about 2.6 times as much frame time as the average stock jet. Now it costs about 1.4 times, so most of the extra cost is gone. With eight of them nearby, our test PC went from about 110 to 150 FPS
- Servers: the work for each A-55B went from about 2.1 times the average stock jet's to about 1.3 times
- Less stutter when A-55Bs crash in the distance
- Blue & White Pixel skin: the pattern on the tail no longer breaks into slanted blocks of different blues

## 1.0.8

Requires Nuclear Option 0.35 and Blueprinter 2.2.0 or newer.

New Features
- Fuel dump: hold the engine key (Toggle Engine) in flight to dump fuel and burn it behind the tail. It stops at 20% fuel and flares work less well while it burns
- Voice calls for TFR and the fuel dump. Each can be turned off in the settings
- The flight info screen shows the keys for TFR and the fuel dump
- Two new skins, Bare Metal and Woodland Stalker, and a cleaner finish on the others. Skins made for 1.0.0 and newer still fit
- AGR-50: new rocket, and new pods with a launch door on each tube, including a 12-tube pod for the glove pylons
- New loads: AGM-68 x4, AGM-99 x3, GBM-500LR x2, GPO-2P Auger x2 and AShM-300 on the glove pylons, GPO-500 x2 and PAB-250 x3 on the outer pylons
- New throttle handles and landing gear lever
- Deeper engine sound and a stronger afterburner outside, both softer in the cockpit, and a quieter radar lock tone
- New default loadout, and a new loadout for the Depot Strike mission

Bug Fixes
- Weapons of one kind leave the outer pylons first, then the inner ones, and the bomb bays last
- The AGR-50's aiming circle on the 3D HUD has its right size, and its range ring fills with distance
- The stores page shows LOST for a pylon that has broken off
- The gear lever flips when you use it instead of creeping along with the legs
- The flight assist message says Flight Assist, not Stability Assist
- Gaps at the 25mm and 76mm guns, stray lines on the skins, and a canopy frame that looked paper-thin from outside

Balance Changes
- Fuel: 12,000 kg (was 10,000). That lasts 50 minutes at full power without afterburner (was 42), or 20 minutes with it (was 17)
- Maximum weight: 45 t (was 40 t)
- AGR-50: top speed Mach 3.2 (was 3), armor penetration 2,100 (was 2,000), a 10-second motor (was 20), slightly less agile, $200K a round (was $150K)
- The glove pylons carry the most now, and the pylons further out carry less. With the worst load the wings still sweep to 53 degrees (was 39)
- Most you can carry of each weapon, all stations together:
  - More: AGR-50 48 (was 36), PAB-250 52 (was 48), GBM-500LR 12 (was 10), AShM-300 5 (was 3)
  - Fewer: PAB-125 72 (was 82), PAB-80LR 62 (was 72), PAB-250LR 46 (was 48), AGM-68 30 (was 32), AAM-29 and AAM-36 12 each (was 14), MMR-S3 8 (was 10), and with Aryx's weapon pack one 30mm swivel gun, now under the rear bay (was 2 on the glove pylons)

## 1.0.7

Requires Nuclear Option 0.35 and Blueprinter 2.2.0 or newer.

New
- Wings tear off in parts: flying fast with the wings spread and pulling or rolling hard can break off a wing tip, then the outer panel, then flaps. Sweep them before you go fast
- The wing display on the HUD has an arc for the wing's travel, with the part your speed does not allow in red
- The A-55B has its own stock in missions: each time a factory finishes an SFB-81, its side also gets one A-55B. Escalation, Domination and Terminal Control have it for both sides, Cold Front for BDF
- Settings for which side gets A-55Bs on each map, and a main switch, "A-55Bs in missions"
- Settings for the radar warning: the dash light and the loudness of the lock tone

Changed
- Cockpit view: distant terrain keeps its full detail, and nothing close to your head is cut away
- Flight model: swept wings lift less and have less drag, a little more nose authority in turns, and flight assist eases the roll rate at very high speed
- The overspeed warning depends on your height, so it no longer sounds all the time when flying high
- Wing vapour: the big cloud sits on the bend of the wing and shrinks as the wing sweeps, with one more small cloud beside it
- The four pods of the AGR-24 x16 sit flush against each other
- Loads removed: ARAD-45 x1; with Aryx's pack, PGM-400LR x1 and AGR-37 x3 on the inner and middle pylons, AGM-76 x2 and AGM-27 x2 on the outer pylons
- The top speed shown in the aircraft menu matches the aircraft

Fixed
- Far water no longer flickers in the cockpit view
- A wing that broke off could stay attached to the aircraft
- The wings no longer jump about while munitions are dropping
- Engine sounds come back on an A-55B that flies far away and returns

Note
- Skins made for 1.0.0 and newer still fit
- The setting "Share with SFB-81" is gone; "A-55Bs in missions" replaces it

## 1.0.6

Requires Nuclear Option 0.35 and Blueprinter 2.2.0 or newer.

Fixed
- Canopy: the inside of the frame around the rear hatch is even again. One side had notches, and the hatch and frame showed ragged edges where they meet
- The rear hatch closes fully and no longer dips into the canopy frame as it opens and closes
- No more light showing along the back edge of the canopy
- Nose: a small dark crease on both sides, behind the EXT PWR marking, is gone
- Cockpit side rails: crooked bolts straightened, and the bolts and the trim strip run to the end of the rail on both sides

Changed
- 38 cockpit panels and boxes have clean bevelled edges in place of grooved ones, and the wear on their edges meets at the corners

Note
- Skins made for 1.0.0 and newer still fit

## 1.0.5

Requires Nuclear Option 0.35 and Blueprinter 2.2.0 or newer.

Fixed
- When a wing is torn off, its pivot structure stays inside the wing root. It used to float beside the wreck as if the two pieces were joined

Changed
- The 76mm Bay Cannon has light wear: scuffed paint on the shroud's hard edges and a little grime behind the shell ejector. It still takes the skin's colour

Note
- Skins made for 1.0.0 and newer still fit

## 1.0.4

Requires Nuclear Option 0.35 and Blueprinter 2.2.0 or newer.

Fixed
- Losing a wing or another section no longer drains all the fuel: only what was in the lost section goes. Damaged tanks still leak slowly, as on the game's own fighters

New
- Two A-55B loading screens, shown at random among the game's own. The aircraft stays in view on 16:9, 16:10 and ultrawide screens

Changed
- The download is about a third smaller (128 MB, was 194 MB). The skins are still 4K
- Slightly richer colours on all ten skins

Note
- Skins made for 1.0.0 and newer still fit

## 1.0.3

Requires Nuclear Option 0.35 and Blueprinter 2.2.0 or newer.

Weapons
- The AGM-68 x8 moved from the combined bay to the forward bay, which leaves the rear bay free for another load
- Rotary launchers in the combined bay are held at both bay walls, with a bearing at each end
- With Aryx's weapon pack installed: AGM-76 x10 and AGM-27 x12 in the forward bay (were 8 and 6), AGM-76 x6 and AGM-27 x6 in the rear bay

Balance
- The engines burn slightly less fuel: 4.0 kg/s at full dry power and 10.0 kg/s in full afterburner, both engines together (were 4.22 and 10.44)

Looks
- The rear hatch of the canopy sits flush with the frame around it
- The canopy frame is shaded as one smooth piece: no more dark wedge beside the rear end of the glass

Fixed
- After ejecting: errors flooding the log when you stayed in the cockpit view until the escape capsule was removed; the camera now leaves the capsule first
- After ejecting: the target camera's picture staying on the screen
- After ejecting: the landing gear lever moving by itself
- Engine fire warnings use the voices for the left and right engine

Under the hood
- Terrain following and the AI's low flight run in the aircraft's own flight control code; the mod no longer patches the game
- The cockpit screens have a setup of their own instead of the AB-4's

Note
- Skins made for 1.0.0 and newer still fit

## 1.0.2

Requires Nuclear Option 0.35 and Blueprinter 2.2.0 or newer.

Weapons
- Works with Aryx's weapon pack: with the pack installed, 29 more loads appear on the pylons and in the bays, among them a rotary drum of 20 AGM-76 Atlatl, glide bombs, drop tanks and a flare pod. Nothing of the pack is included, and without it nothing changes
- New Pave Spike targeting pod: a camera that turns to look at the target, in your skin's colour, with a new menu picture and text

HUD
- The A-55B now has a HUD of its own, set up as the game's own aircraft do it: the AB-4's wing sweep picture can no longer show in place of ours
- The HUD fuel number waits for the real reading at spawn

Looks
- Exhaust: one row of petals with silver tips that stays pointed at full afterburner
- Smoother front of the canopy frame
- Evenly spaced fasteners on the cockpit walls

Note
- Skins made for 1.0.0 and 1.0.1 still fit

## 1.0.1

Requires Nuclear Option 0.35 and Blueprinter 2.2.0 or newer.

Cockpit
- Canopy actuators: painted tube with a label, chrome rod, rubber seal and steel fittings
- Canopy grab handles: ribbed rubber grips, rounder bends, welds and screws
- New metal toggle switches on the side panels
- New ribbed knobs with a line showing their setting

Note
- Looks only: nothing changed in how the aircraft flies or fights, and skins made for 1.0.0 still fit

## 1.0.0

Requires Nuclear Option 0.35 and Blueprinter 2.2.0 or newer.

New
- Mission "[A-55B Evictor] Depot Strike": fly solo to destroy a PALA vehicle depot on a heavily defended airbase
- Config setting for the cockpit displays: the A-55B's own pages, or the plainer default look
- Takeoff music: "Pacific Shrapnel" by TeknoAXE (CC BY 4.0)
- Custom skins: make your own with the A-55B Skin Template (https://github.com/MangoHabanero99/A55B-Skin-Template)
- The TK / 4080 fin lettering turns black or white to suit the paint of any skin; a skin can hide it or the faction logos

Cockpit
- New layout: map and flight telemetry share one large lower screen, comms panel beside the radar, throttle further back, arm rest for the stick
- Telemetry also shows munitions weight and aircraft status
- Darker grey, new wall panels, repainted canopy frame with rivets and grab handles, light wear on metal edges
- New rudder pedals, seat cushions and stick mount; bigger landing gear lever; light weathering on the throttles
- Terrain radar page in one color, following your HUD color
- Green border around the lower screen, like the radar's; radio display all green
- The frame of the weapon display follows the curve of the glare shield without a gap
- From outside: stick, throttles, dark screens and seat brace are visible, and the gap behind the cockpit is covered

Visuals
- New skin texture layout: 13% sharper, all ten liveries, relief and damage redone on it
- Bombs and missiles packed in the weapon bays hang in metal racks with yellow clamps
- New landing gear: thicker struts, crossing support beam, new wheels with more tyre and less rim, off-white paint
- Front gear lights have white faces that look lit
- Perforated metal backs on the airbrakes, and the recesses under them mirror each other
- New engine intake: 24 swept fan blades, spinner, bolted ring and repainted duct
- Paint gloss is even and streamlined, without the blotches

Performance
- Much smaller lag spike when the aircraft breaks up with stores on
- Fewer large fireballs and smaller fuel fires in a crash
- Static cockpit parts are drawn as one object
- Torn edges inside the airframe are only drawn once the aircraft is damaged

Fixed
- Screens in their default look and blank telemetry at dawn
- Terrain radar page not replacing the map while terrain following is on
- TFR and wing sweep labels flickering on the HUD
- Screen pages drawn in front of their frames
- Drag index always showing 0
- Cockpit brightness changing with the direction you look
- The capsule always leaves through the top, also in hard turns, rolls and inverted
- The pilot no longer pops through the canopy frame when ejecting
- Stock ejection seat left in the cockpit after ejecting on the ground
- Displays switching to the default look after ejecting
- The canopy no longer reopens when you park, once it has been closed
- The airbrakes open and close smoothly, and the front suspension moves with the wheels
- The intake spinner blurs with the fan
- Fin markings showing through fog
- Folded landing airbag poking through the cockpit floor
- Bright slivers inside the intakes, a jagged marking on the left intake, and backwards lettering on the left main gear
- Smeared textures on the glare shield, windscreen and other cockpit parts

Note
- Skins made for 0.1.2 or older do not fit the new texture layout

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
