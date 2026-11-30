# Changelog

## 1.0.2

- Fixed the game freezing (picture stops, sound keeps playing) while the bomb-bay camera was on, for example when releasing the internal AGM-48 load
- The bomb-bay camera shows the airframe and stores again
- Added the AIR-2 Genie (x1) to the inner and middle wing pylons (event content, like the stock Genie)

## 1.0.1

- Fixed visual bug with smoke after crash
- Tuned Flight Assist (aka Fly by Wire) to now limit max negative Gs to -3.5. Turning off will provide high negative G control at the risk of snapping
- Fixed ambient "thump" sound in cockpit at high speeds

## 1.0.0

First public release.

- One DLL: the runtime and the Blueprinter package ship together as one BepInEx plugin (`superbuccaneer.sb3`).
- Name: SB-3 Super Buccaneer. Internal fuel 6,000 kg.
- Eleven liveries. PALA: Digital Navy, Black, Desert Stripe and Nightfighter. BDF: Grey/Green Camouflage, Navy Camouflage, Nightfighter and Desert Digital. Both factions: Pink Digital, Tiger Stripe and Alpine Splinter. Liveries are picked at random, as for stock aircraft.
- SB-3 Pave Spike laser designator pod, offered on both outer pylons, with its own entry in the weapons menu. Each pod adds one laser target.
- New landing gear and wheels, and a new cockpit with polished switchgear, a fighter stick and MSL missile-warning panels.
- The cockpit radar display sweeps a forward cone, as on the stock radar aircraft.
- The targeting camera no longer shows the aircraft's own airframe.
- Other aircraft draw a simple exterior cockpit instead of the full interior, as stock jets do.
- Steadier cockpit shadows in daylight.
- Cockpit break-off: the cockpit view, stick and throttles leave with the forward fuselage. In a nose breakup, the cockpit keeps the radar dish and the torn nose structure.
- Land-based only: spawns from hangars, revetments and shelters. No carrier spawn and no tail hook.
- The ejection seats are loaded from the game instead of shipped.
