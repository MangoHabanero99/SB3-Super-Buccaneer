# SB-3 Super Buccaneer

A Blueprinter aircraft mod for **Nuclear Option**: the SB-3 Super Buccaneer, a transonic, low-level strike jet.

> The SB-3 Super Buccaneer is a transonic, low-level strike aircraft developed by MH Industries to address the need for a fast dedicated air to ground attacker that could operate from frontline airbases. Upgraded twin afterburning Speys provide extra thrust, while a digital cockpit and flexible weapons loadout make it equally efficient at striking inland targets or hunting ships along the coast. MH Industries prioritized payload delivery over VTOL capabilities that are demanded from modern day naval jets, leaving the jet stuck on dry land now that it can’t launch from modern carriers.

## AI disclaimer

Exterior Blender model and animations made by me from scratch, interior models (spars, ribs) and cockpit primarily designed with AI and tweaked as needed. No external assets were borrowed for the mod creation. Once I completed my model, I used AI to reduce vertex count on vertex-heavy areas (curves on canopy and fuselage/wings) and assist with designing damage model and damage model states in Blender. Coding of project entirely done with AI. Testing and verification done by me.

## Requirements

| | Version |
| --- | --- |
| Nuclear Option | 0.34.6 |
| BepInEx | 5 |
| [Blueprinter](https://github.com/nikkorap/NOBlueprinter-Releases) | 2.1.2 or newer |

## Installation

### With NOMNOM

Install *SB-3 Super Buccaneer* from the mod list. NOMNOM installs Blueprinter with it.

### By hand

1. Close the game.
2. If the game has no `BepInEx` folder yet, install [BepInEx 5](https://github.com/BepInEx/BepInEx/releases) (the Windows x64 build): unzip it into the game folder, the one that holds `NuclearOption.exe`, then start the game once and close it. This creates `BepInEx\plugins`.
3. Download Blueprinter 2.1.2 or newer from [its releases](https://github.com/nikkorap/NOBlueprinter-Releases/releases) and put the DLL in `BepInEx\plugins`.
4. Delete any older Super Buccaneer folder or files from `BepInEx\plugins`. Older builds came as three files (a loader DLL, a runtime DLL and a `.nobp`), and BepInEx will not load this version while the old loader is present.
5. Download `SB-3_Super_Buccaneer_<version>.dll` from [Releases](../../releases) and put it anywhere under `BepInEx\plugins`.
6. Start the game. The SB-3 Super Buccaneer appears in the aircraft list.

To update, replace the old `SB-3_Super_Buccaneer_<version>.dll` with the new one. To uninstall, delete it.

The single DLL holds the aircraft's code and its Blueprinter package. Blueprinter finds the package inside the DLL when the game loads. Check `BepInEx\LogOutput.log` or `Player.log` for:

```
Super Buccaneer S.1A 1.3.2: runtime loaded, package SuperBuccaneerS1A_1.3.2.nobp embedded.
```

## What's in it

- **Weapons:** a rotating internal bomb bay and six wing pylons with standardised racks. The bay can also carry a 57mm cannon (150 rounds). The *AGR-50 Heart Piercer*, a six-round silo of fast laser-guided rockets, goes on the inner and middle pylons. The *SB-3 Pave Spike* laser designator pod can go on either outer pylon; each pod adds one laser target (2 without pods, up to 4 with two) and raises ground spotting range to 15 km.
- **Damage:** the airframe breaks up into 29 sections. Each section's skin shows stock-style damage (holes, tears and soot) that grows with its damage stage, the refuel probe can snap off, and wing roots and outer wings can fail from overstress.
- **Engines:** twin Spey turbofans with reheat plumes, and blown flaps (BLC) for short takeoffs.
- **Cockpit:** a digital cockpit with a bomb-bay camera, a radar display (RADAR DMG once the radar is hit), an overhead LED stores and laser display, MSL missile-warning panels, an RWR lamp with a lock tone and engine fire lamps.
- **Fuel:** 6,000 kg internal.
- **Lights and markings:** green formation light strips like the stock jets' (lit with the gear down or by the nav-light key), static dischargers, and service stencils on every livery.
- **Liveries:** twelve, picked at random like the stock aircraft's.
  - PALA: Digital Navy, Black, Desert Stripe, Night Fighter.
  - BDF: Grey/Green Camouflage, Navy Camouflage, Night Fighter, Desert Digital.
  - Both factions: Pink Digital, Tiger Stripe, Alpine Splinter, Woodland Stalker.
- **AI:** AI pilots fly the game's own AI, like stock aircraft.
- **Land-based only:** spawns from hangars, revetments and shelters. No carrier spawn and no tail hook.

## Building from source

The DLL's code is all in [`src`](src). [`BUILDING.md`](BUILDING.md) explains how the release DLL is compiled and how the Blueprinter package is embedded in it.

## Credits

- Built with [Blueprinter](https://github.com/nikkorap/NOBlueprinter-Releases) by nikkorap.
- Runs on [BepInEx](https://github.com/BepInEx/BepInEx).
- Nuclear Option is by Shockfront Studios. This mod is not affiliated with or endorsed by Shockfront Studios.
- **Takeoff music:** "Prelude in C Major," composed by Johann Sebastian Bach. Metal arrangement and recording by **David KBD**, from [*Concerto Vol. 2: Classical Music Turned to METAL Assets Pack*](https://davidkbd.itch.io/concerto-vol2-classical-music-turned-to-metal-assets-pack). Licensed under [Creative Commons Attribution 4.0 International (CC BY 4.0)](https://creativecommons.org/licenses/by/4.0/). Changes: a fade-out added from 1:52.000 to the end (1:57.429); arrangement and tempo unchanged; re-encoded as Ogg Vorbis. The same credit is embedded in the release DLL as `CREDITS.txt`.
- **AGR-50 launch sounds:** original, synthesised for this mod (no third-party or game audio).

## Usage rights

**Code: free to use.** The source code in this repository ([`src`](src) and [`tools`](tools)) may be read, used, changed and shared, in other mods too. A credit back to this project is appreciated.

**Aircraft art: all rights reserved.** The 3D model, textures, liveries, cockpit art and the Blueprinter package built from them, inside the release DLL, belong to the author. You may download the mod and play with it. Do not re-upload, redistribute, modify or reuse the model or any of its art, in whole or in part, without the author's written permission.

**Takeoff music.** The takeoff music inside the release DLL is not covered by the reservation above. It is David KBD's recording, under [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/) (see Credits).

**Game content.** Nuclear Option and its assets belong to Shockfront Studios. All game content the mod uses (materials, textures, shaders, the pilots and the ejection seats) is loaded from your own copy of the game through Blueprinter, not shipped.
