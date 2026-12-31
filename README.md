# SB-3 Super Buccaneer

A Blueprinter aircraft mod for **Nuclear Option**: the SB-3 Super Buccaneer, a transonic, low-level strike jet.

> The SB-3 Super Buccaneer is a transonic, low-level strike aircraft developed by MH Industries to address the need for a fast dedicated air to ground attacker that could operate from frontline airbases. MH Industries prioritized payload delivery over VTOL capabilities that are demanded from modern day naval jets, which at first left the jet stuck on dry land. Strengthened landing gear and a tail hook have since adapted it to fly from the ramp and arrestor cables of the Hyperion Class Carrier.

## AI disclaimer

Exterior Blender model and animations made by me from scratch, interior models (spars, ribs) and cockpit primarily designed with AI and tweaked as needed. No external assets were borrowed for the mod creation. Once I completed my model, I used AI to reduce vertex count on vertex-heavy areas (curves on canopy and fuselage/wings) and assist with designing damage model and damage model states in Blender. Coding of project entirely done with AI. Testing and verification done by me.

## Requirements

| | Version |
| --- | --- |
| Nuclear Option | 0.35 |
| BepInEx | 5 |
| [Blueprinter](https://github.com/nikkorap/NOBlueprinter-Releases) | 2.2.0 or newer |

## Installation

### With NOMNOM

Install *SB-3 Super Buccaneer* from the mod list. NOMNOM installs Blueprinter with it.

### By hand

1. Close the game.
2. If the game has no `BepInEx` folder yet, install [BepInEx 5](https://github.com/BepInEx/BepInEx/releases) (the Windows x64 build): unzip it into the game folder, the one that holds `NuclearOption.exe`, then start the game once and close it. This creates `BepInEx\plugins`.
3. Download Blueprinter 2.2.0 or newer from [its releases](https://github.com/nikkorap/NOBlueprinter-Releases/releases) and put the DLL in `BepInEx\plugins`.
4. Delete any older Super Buccaneer folder or files from `BepInEx\plugins`. Older builds came as three files (a loader DLL, a runtime DLL and a `.nobp`), and BepInEx will not load this version while the old loader is present.
5. Download `SB-3_Super_Buccaneer_<version>.dll` from [Releases](../../releases) and put it anywhere under `BepInEx\plugins`.
6. Start the game. The SB-3 Super Buccaneer appears in the aircraft list.

To update, replace the old `SB-3_Super_Buccaneer_<version>.dll` with the new one. To uninstall, delete it.

The single DLL holds the aircraft's code and its Blueprinter package. Blueprinter finds the package inside the DLL when the game loads. Check `BepInEx\LogOutput.log` or `Player.log` for:

```
SB-3 Super Buccaneer 1.4.4: runtime loaded, package SuperBuccaneerS1A_1.4.4.nobp embedded.
```

## What's in it

- **Weapons:** a rotating internal bomb bay and six wing pylons with standardised racks. The bay can also carry a 57mm cannon (150 rounds). The *AGR-50 Heart Piercer*, a six-round silo of fast laser-guided rockets, goes on the inner and middle pylons. The *SB-3 Pave Spike* laser designator pod can go on either outer pylon; each pod adds one laser target (2 without pods, up to 4 with two) and raises laser designation and ground spotting range to 20 km, the full range of the AGR-50.
- **Aryx's weapon pack (optional):** with that mod installed as well, the pylons and the bomb bay also offer a selection of its weapons, a jamming pod, a 450 kg drop tank and flare dispensers. The SB-3 only names them; none of the pack's content is in this mod, and without the pack they do not appear.
- **Damage:** the airframe breaks up into 29 sections. Each section's skin shows stock-style damage (holes, tears and soot) that grows with its damage stage, the refuel probe can snap off, and wing roots and outer wings can fail from overstress.
- **Engines:** twin Spey turbofans with variable nozzles that open for afterburner, reheat plumes that shift from blue to amber, and blown wings and flaps (BLC) for short takeoffs and slower landings. The BLC opens by itself at low speed (100 % up to 350 km/h, 0 % from 400), or set it by hand with the game's Custom Axis 1 (up and down arrow keys by default). On touchdown with the throttle at 0 % it shuts, and opens again when you add throttle. Its gauge is on the HUD, and it costs up to 10 % of dry thrust.
- **Cockpit:** sharp digital screens whose green follows your HUD colour, with a start-up sequence.
  - Main screen: radar, fuel, throttle (0-100%, MIL, AB), heat, a damage picture of all 29 sections, the stores on every station, and thrust and RPM for each engine.
  - Lower screens: an airframe page (control surfaces, airbrake, BLC, landing gear), a navball, and a flight telemetry page.
  - Canopy frame: weapon and ammo, flares or jammer power, and laser readouts.
  - Bay screen: a bomb-bay camera that comes on when the bay is used.
  - Angle of attack lights on the windscreen: slow, on speed and fast, in the HUD's own symbol, and a HOOK light when the tail hook is down.
  - Warnings: MSL missile-warning panels, an RWR lamp with a lock tone, and engine fire lamps. The RWR lamp can be turned off and the tone's volume set (0 to 200 %) under `Radar warning (RWR)` in `BepInEx\config\superbuccaneer.sb3.cfg`. The screens turn blue when the nose breaks off.
- **Fuel:** 6,000 kg internal.
- **Lights and markings:** green formation light strips like the stock jets' (lit with the gear down or by the nav-light key), static dischargers, and service stencils on every livery.
- **Liveries:** thirteen, picked at random like the stock aircraft's.
  - PALA: Digital Navy, Black, Desert Stripe, Night Fighter.
  - BDF: Grey/Green Camouflage, Navy Camouflage, Night Fighter, Desert Digital.
  - Both factions: Pink Digital, Tiger Stripe, Alpine Splinter, Woodland Stalker, Bare Metal. These carry the logo of the side you fly for.
- **AI:** AI pilots fly the SB-3 fast and low, about 30 m over the ground on the way to and from targets, and climb when an attack needs height. The game's own AI still picks targets and weapons, and flies takeoff and landing.
- **Bases:** spawns from hangars (large and underground ones too), revetments, shelters and the deck of the Hyperion Class Carrier. It takes off from the ramp and lands on the arrestor cables with its tail hook, which is fitted by default when you start from that ship and takes the livery's colour. The hook drops by itself on approach with the gear down, below 400 km/h.
- **Missions:** *SB-3 Carrier Landing [EASY]* and *[HARD]* in the game's Missions list, single player.
- **Stock in missions:** each A-19 Brawler a factory finishes also gives its side one SB-3, and in Cold Front two PALA factories build it. Under `Aircraft stock` in `BepInEx\config\superbuccaneer.sb3.cfg` you can turn this off (`SB-3s in missions`), choose the side for each map, and set the build time in Cold Front. The host's settings count, from the next mission. Free flights always have the SB-3.

## Building from source

The DLL's code is all in [`src`](src). [`BUILDING.md`](BUILDING.md) explains how the release DLL is compiled and how the Blueprinter package is embedded in it.

## Credits

- Built with [Blueprinter](https://github.com/nikkorap/NOBlueprinter-Releases) by nikkorap.
- Runs on [BepInEx](https://github.com/BepInEx/BepInEx).
- Nuclear Option is by Shockfront Studios. This mod is not affiliated with or endorsed by Shockfront Studios.
- **Takeoff music:** "Prelude in C Major," composed by Johann Sebastian Bach. Metal arrangement and recording by **David KBD**, from [*Concerto Vol. 2: Classical Music Turned to METAL Assets Pack*](https://davidkbd.itch.io/concerto-vol2-classical-music-turned-to-metal-assets-pack). Licensed under [Creative Commons Attribution 4.0 International (CC BY 4.0)](https://creativecommons.org/licenses/by/4.0/). Changes: a fade-out added from 1:52.000 to the end (1:57.429) and the volume lowered by 5 %; arrangement and tempo unchanged; re-encoded as Ogg Vorbis. The same credit is embedded in the release DLL as `CREDITS.txt`.
- **Telemetry screen lettering:** drawn from the Cascadia Mono typeface, Copyright (c) 2019 - Present, Microsoft Corporation, under the [SIL Open Font License 1.1](https://openfontlicense.org). Only a rasterised glyph sheet ships, not the font; the sheet stays under that licence.
- **AGR-50 launch sounds:** original, synthesised for this mod (no third-party or game audio).

## Usage rights

**Code: free to use.** The source code in this repository ([`src`](src) and [`tools`](tools)) may be read, used, changed and shared, in other mods too. A credit back to this project is appreciated.

**Aircraft art: all rights reserved.** The 3D model, textures, liveries, cockpit art and the Blueprinter package built from them, inside the release DLL, belong to the author. You may download the mod and play with it. Do not re-upload, redistribute, modify or reuse the model or any of its art, in whole or in part, without the author's written permission.

**Takeoff music.** The takeoff music inside the release DLL is not covered by the reservation above. It is David KBD's recording, under [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/) (see Credits).

**Game content.** Nuclear Option and its assets belong to Shockfront Studios. All game content the mod uses (materials, textures, shaders, the pilots, the ejection seats and the HUD) is loaded from your own copy of the game through Blueprinter, not shipped.
