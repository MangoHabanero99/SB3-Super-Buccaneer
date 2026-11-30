# Changelog

## 1.1.0

Damage and crashes
- The aircraft no longer dies when its belly touches the ground. Like stock aircraft it has no "critical" parts, and belly impacts are rated against the whole aircraft's weight
- Once the cockpit breaks away, the rest of the airframe can no longer be flown: the controls freeze where they were and the wreck goes down. AI crews eject
- Landing-gear doors tear off when they hit the ground, and a broken-off gear leg falls naturally instead of spinning around its wheel
- Engines are harder to kill. Losing a nozzle costs 40 % of that engine's power and losing an intake 20 %, instead of stopping the engine. Intakes are 20 % tougher, nacelles and nozzles 10 %
- The tail assembly is better armoured
- Breakup debris cut to stock levels
- The ENG FIRE lamp lights when an engine fails, like the game's own engine fire warning

Visuals
- The inner canopy glass cracks as the cockpit takes damage, like stock aircraft
- Wing vapor uses the stock wing vapor effect
- Lighter wheel dust, matching the stock preset
- The open airbrake shows a pocket with interior structure either side of the hinge instead of a gap or a painted plate, and the hinge spar has the interior texture
- Restored the exterior paint on the spine and the channels beside the nacelles, and gave internal surfaces an interior texture
- Fixed the cockpit's back wall, which could be seen through

Performance
- The bomb-bay camera runs only in your own cockpit view
- Gear, airbrake and bomb-bay animations update only while they move
- Damage skins stop casting shadows beyond 300 m; lower cost during breakups

Other
- Removed debugging code and per-event log lines; the plugin logs only one line per system when the aircraft spawns, plus warnings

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
