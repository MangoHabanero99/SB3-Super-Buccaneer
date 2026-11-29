# Super Buccaneer SB-3

A Blueprinter aircraft mod for **Nuclear Option**: the SB-3 Super Buccaneer, a transonic, low-level strike jet.

> The SB-3 Super Buccaneer is a transonic, low-level strike aircraft developed by MH Industries to address the need for a fast dedicated air to ground attacker that could operate from frontline airbases. Upgraded twin afterburning Speys provide extra thrust, while a digital cockpit and flexible weapons loadout make it equally efficient at striking inland targets or hunting ships along the coast. MH Industries prioritized payload delivery over VTOL capabilities that are demanded from modern day naval jets, leaving the jet stuck on dry land now that it can’t launch from modern carriers.

## Requirements

| | Version |
| --- | --- |
| Nuclear Option | 0.34.6 |
| BepInEx | 5 |
| [Blueprinter](https://github.com/nikkorap/NOBlueprinter-Releases) | 2.1.2 or newer |

## Install

**With NOMNOM:** install *Super Buccaneer SB-3*. NOMNOM installs Blueprinter with it.

**By hand:**

1. Close the game.
2. Delete any older Super Buccaneer folder from `BepInEx\plugins`. Older builds came as three files (a loader DLL, a runtime DLL and a `.nobp`), and BepInEx will not load this version while the old loader is present.
3. Download `SuperBuccaneer_SB-3_<version>.dll` from [Releases](../../releases) and put it anywhere under `BepInEx\plugins`.

The single DLL holds the aircraft's code and its Blueprinter package. Blueprinter finds the package inside the DLL when the game loads. Check `BepInEx\LogOutput.log` or `Player.log` for:

```
Super Buccaneer S.1A 0.11.35: runtime loaded, package SuperBuccaneerS1A_0.11.35.nobp embedded.
```

## What's in it

- **Weapons:** a rotating internal bomb bay and six wing pylons with standardised racks. The *Pave Spike* laser designator pod can go on either outer pylon, and each pod adds one laser target (2 without pods, up to 4 with two).
- **Damage:** the airframe breaks up into 29 sections. Each section's skin shows progressive damage, and wing roots and outer wings can fail from overstress.
- **Engines:** twin Spey turbofans with reheat plumes, and blown flaps (BLC) for short takeoffs.
- **Cockpit:** a digital cockpit with a bomb-bay camera, an overhead LED stores and laser display, and engine fire lamps.
- **Fuel:** 6,000 kg internal.
- **Liveries:** eight, by faction.
  - PALA: Digital Navy (default), Black, Desert Stripe, Nightfighter.
  - BDF: Grey/Green Camouflage (default), Navy Camouflage, Nightfighter, Desert Digital.
- **AI:** AI pilots fly low-level attack profiles, 30-60 m above the ground or sea.
- **Land-based only:** spawns from hangars, revetments and shelters. No carrier spawn and no tail hook.

## Building from source

The DLL's code is all in [`src`](src). [`BUILDING.md`](BUILDING.md) explains how the release DLL is compiled and how the Blueprinter package is embedded in it.

## Credits

- Built with [Blueprinter](https://github.com/nikkorap/NOBlueprinter-Releases) by nikkorap.
- Runs on [BepInEx](https://github.com/BepInEx/BepInEx).
- Nuclear Option is by Shockfront Studios. This mod is not affiliated with or endorsed by Shockfront Studios.

## AI assistance

AI tools (Claude Code) were used substantially to write the runtime code, the build tooling and the Unity/Blender build steps. This is declared in the NOMNOM listing (`isAiAssisted`).

## Usage rights

**Code: free to use.** The source code in this repository ([`src`](src) and [`tools`](tools)) may be read, used, changed and shared, in other mods too. A credit back to this project is appreciated.

**Aircraft art: all rights reserved.** The 3D model, textures, liveries, cockpit art and the Blueprinter package built from them, inside the release DLL, belong to the author. You may download the mod and play with it. Do not re-upload, redistribute, modify or reuse the model or any of its art, in whole or in part, without the author's written permission.

**Game content.** Nuclear Option and its assets belong to Shockfront Studios. Most game content the mod uses (materials, textures, shaders, the pilots and the ejection seats) is loaded from your own copy of the game through Blueprinter, not shipped. Any part derived from the game's assets stays Shockfront's and is not covered above.
