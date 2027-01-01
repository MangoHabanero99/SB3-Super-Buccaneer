# Changelog

## 1.4.5

Requires Nuclear Option 0.35 and Blueprinter 2.2.0 or newer.

Bug Fixes
- Multiplayer slowdown: an SB-3 flying near you used to cost about twice as much frame time as the average stock jet. Now it costs about 1.4 times, so most of the extra cost is gone. With eight of them nearby, our test PC went from about 130 to 155 FPS
- Servers: the work for each SB-3 went from about 1.7 times the average stock jet's to about 1.2 times
- The struts that stuck out inside both engine nozzles are gone

## 1.4.4

Requires Nuclear Option 0.35 and Blueprinter 2.2.0 or newer.

New Features
- Bare Metal skin, for both factions
- All skins redrawn: sharper paint, thin panel lines and even rivets. Custom skins made for earlier versions no longer line up
- Every painted skin has bare metal intake rings and leading edges, and the skins both factions share carry the logo of the side you fly for
- New throttle quadrant and stick, and reworked side consoles, back panels, walls and dash
- Deeper engine sound, a clearer afterburner, and a quieter radar lock tone
- The nose breaks off with torn skin, snapped frames and a visible radar dish, and the engines have a detailed casing
- AGR-50: new six-tube pod with a launch door on each tube
- New loads: PAB-250LR x6 in the bomb bay, PAB-125 x4 on the inner pylons, PAB-125 x3 on the middle pylons

Bug Fixes
- Weapons of one kind leave the outer pylons first, then the middle and inner ones, and the bomb bay last
- The random static in the cockpit is gone
- The front pilot no longer hits the airframe when ejecting
- The STORES page shows LOST for a pylon that has broken off
- The gear lever flips when you use it instead of creeping along with the legs, and the pedals move properly
- Flickering surfaces and small gaps in the cockpit and on the airframe
- Holes shot through the wings can be seen through
- No more errors every frame after the dash has broken away
- The AGR-50's aiming circle on the 3D HUD has its right size, and its range ring fills with distance

Balance Changes
- AGR-50: top speed Mach 3.2 (was 3), armor penetration 2,100 (was 2,000), a 10-second motor (was 20) and slightly less agile. A full pod costs $1.3M (was $1.0M)
- Intakes survive harder bumps, in line with the AB-4's
- The tail hook is fitted by default only when you start from the Hyperion
- Removed from the middle pylons: AGM-48 x3, AGM-68 x2, GPO-500 x2, PAB-250LR x2 and, with Aryx's weapon pack, PGM-400LR x1 and ARAD-45 x1
- Removed from the outer pylons: PAB-80LR x3

## 1.4.3

Requires Nuclear Option 0.35 and Blueprinter 2.2.0 or newer.

Fixes
- The static noise when you pick the SB-3 in the aircraft menu is gone (since 1.4.2)

Factories and stock
- The SB-3 no longer shares its stock with the A-19. Each time a factory finishes an A-19, its side also gets one SB-3, in a stock of its own. A mission's starting A-19s count the same way
- Cold Front: PALA now gets the SB-3 instead of BDF. It starts with one, and two of its factories (at Pathara and Kramenka) build two more every 7 minutes
- New settings, the host's count, from the next mission: turn SB-3s in missions on or off, choose which side gets them on each map, and set the build time in Cold Front. They replace "Share stock with the A-19"

Cockpit
- The world outside is drawn from the same distance as in the game's own aircraft, so far terrain keeps its detail. The cockpit is drawn by the game's cockpit camera, so nothing close to your head should be cut open

## 1.4.2

Requires Nuclear Option 0.35 and Blueprinter 2.2.0 or newer.

Loadouts
- New in the bomb bay: PGM-400LR x4, in place of the x2 (needs Aryx's weapon pack)
- New on the inner pylons: the AEC-124 Offensive Jammer, against the radars of ships and ground vehicles (needs Aryx's weapon pack)
- Shorter lists on the pylons:
  - Inner: AGM-48 x3, AGM-68 x2, GPO-500 x2, PAB-250LR x1 and x2, CBO-400 x2 removed. From Aryx's pack: AGR-37 x3, ARAD-45 x1, PGM-400LR x1
  - Middle: PAB-250LR x1 removed. From Aryx's pack: AGR-37 x3
  - Outer: PAB-80LR x1 removed. From Aryx's pack: IRM-S5 x1, AGM-27 x2, AGM-76 x2

Flight
- The overspeed warning now starts at Mach 1.02 at sea level, and higher as the air gets thinner. The cockpit view shakes while you are over it. Nothing breaks from it

Fixes
- Losing one section no longer drains the fuel tanks of the others
- The afterburner sound in the cockpit starts again after the afterburner has been off

## 1.4.1

Requires Nuclear Option 0.35 and Blueprinter 2.2.0 or newer.

Sound
- Fixed: the afterburner played another aircraft's sound since 1.3.3. It now has a proper jet afterburner, in the cockpit, outside and far away
- All engine sounds now come from one jet, the T/A-30 Compass

Looks
- Two more loading screens

## 1.4.0

Requires Nuclear Option 0.35 and Blueprinter 2.2.0 or newer.

Blown flaps (BLC)
- The BLC now runs on a scale from 0 to 100 %. By itself it stays at 100 % up to 350 km/h and fades to 0 % by 400
- Set it by hand with the game's Custom Axis 1 (up and down arrow keys by default). The automatic takes over again when you pass 400 km/h, or slow down through 350
- New gauge on the HUD, flat and 3D, and the same diagram on the airframe screen
- It now works at any engine power, idle too. Before, it needed over 60 % RPM, and the flaps lost their share once they stopped moving
- It shuts within 0.25 seconds on touchdown with the throttle at 0 %, so the wheels carry the weight for braking, and opens again when you add throttle
- Full BLC costs 10 % of dry thrust

Cockpit
- Fixed: the ENGINE L / R display was stuck at 46.0 kN and 46 % since 1.3.9
- Fixed: the lights on the dash flickered when lit
- The angle of attack indicator that came up on the HUD for landing is gone. The lights on the windscreen frame show the same
- New settings for the RWR: turn its dash light off, and set the lock tone's volume from 0 to 200 %

Sound
- Fixed: the bomb bay made no sound above 60 frames per second
- Louder wind noise from the airbrake

Looks
- All twelve skins have a finish closer to the stock jets', with airflow streaks and light weathering
- The download is about 43 MB smaller

## 1.3.9

Requires Nuclear Option 0.35 and Blueprinter 2.2.0 or newer.

Cockpit
- Redesigned buttons, knobs, switches and guards all around the cockpit
- Angle of attack lights on the windscreen now have the same symbol as the HUD
- The three lower screens sit flatter on the dash, level with the main screen

Tail hook
- New hook and bracket with a hinge pin and worn paint. The old one hung loose between its holders

Flight
- Hard contacts now damage each section by the game's own rules, as on the stock jets
- The airbrake takes 1.3 seconds to open or close
- Vapour over the wings needs a slightly harder pull before it shows

Looks
- Dark squares on the belly at both ends of the bomb bay, and dark strut doors, now match the skin around them
- A new loading screen: the SB-3 leaving the Hyperion Class Carrier

Under the hood
- The AI's low flight runs in the aircraft's own flight control code; the mod no longer patches the game

## 1.3.8

Requires Nuclear Option 0.35 and Blueprinter 2.2.0 or newer.

Highlights
- **Works with Aryx's weapon pack.** With the pack installed, the SB-3 can also carry the pack's AGM-27, AGM-76, PGM-400LR, AGR-37, ARAD-45, IRM-S5, ASD-16 and Tusko-N. Four of its loads fit the bomb bay: AGM-76 x8, AGM-27 x6, PGM-400LR x2 and Tusko-N. Its 450 kg drop tank and flare dispensers fit too. Without the pack nothing changes
- **New Pave Spike pod** with a camera ball in its nose, painted in the colour of your skin

HUD
- The stall horn now sounds at 17 degrees, just past where the wing stalls. It used to wait for 30
- At the spawn, the fuel number now waits until the tanks are filled before it shows

Sound
- Takeoff music 5 % quieter

## 1.3.7

Requires Nuclear Option 0.35 and Blueprinter 2.2.0 or newer.

Fixed
- Tail hook left hanging in mid-air after the tail broke off. It now goes with the tail
- Drag index on the telemetry screen always reading 0. It now counts the stores you carry and falls as you use them. Only the number was wrong; the drag itself was always there
- Hook height in the EASY carrier landing mission's briefing: 300 meters, not 120
- Added a safeguard against cockpit screens going blank at dawn

## 1.3.6

Requires Nuclear Option 0.35 and Blueprinter 2.2.0 or newer.

Highlights
- **Two carrier landing missions**, under Missions: *SB-3 Carrier Landing [EASY]* and *[HARD]* (storm and high wind)
- **Sturdier landing gear.** New front and rear legs, 5 % stronger, with textured gear doors
- **Tail hook drops from 400 km/h** (was 360), and a green HOOK light on the dash shows when it is down
- **More places to spawn.** Large and underground hangars now take the SB-3

Cockpit
- Landing lights on the windscreen now match the HUD's slow / on speed / fast indicator
- Throttle readout counts the afterburner from 0 to 100 %, like the HUD
- Larger text on the dash screens, with engine readouts at the top of the main screen
- Evenly spaced warning lights and textured panels

Settings
- New option to turn off sharing stock with the A-19 Brawler. It is on by default, the host's setting counts, and a change takes effect with the next mission. Find it in `BepInEx\config\superbuccaneer.sb3.cfg`

Fixed
- Canopy opening again after it had closed while parked

## 1.3.5

Requires Nuclear Option 0.35 and Blueprinter 2.2.0 or newer.

Highlights
- **The SB-3 now shows up in normal games.** It shares its stock with the A-19 Brawler, so any mission that supplies A-19s supplies SB-3s too, for you and for the AI
- **New AI behavior.** AI pilots fly the SB-3 fast and low, about 30 m off the ground, and climb only when an attack needs it
- **Carrier operations.** Spawn on the Hyperion Class Carrier, launch from the ramp and land on the cables with the new tail hook and stronger landing gear

Cockpit and engines
- New main, airframe, navball and telemetry screens that follow your HUD colour, with a live damage picture and the stores on every station
- New weapon, countermeasure and laser panels on the canopy frame
- Variable engine nozzles and a new afterburner flame, blue at light-off to amber at full power
- Reworked side panels, dash and canopy glass

Weapons
- The Pave Spike pod now reaches 20 km (was 15 km), the AGR-50's full range

Balance
- Slightly easier to see on radar: radar cross-section 0.8 (was 0.7)

Fixed
- Nose or landing gear breaking off on spawn at some airbases
- Engines not starting if you spawned with the throttle already up
- Missing bullet-hit sounds and 57mm cannon impacts
- Plane drifting off its spot in the spawn menu
- Camera error when restarting a mission

## 1.3.4

Requires Nuclear Option 0.35 and Blueprinter 2.2.0 or newer.

Changed
- The wings, tail and control surfaces now carry their own lift, like stock aircraft. Lift, stability, roll and yaw are unchanged; full back stick has a little more pitch authority, so the nose comes up at about 74 m/s light and 82 m/s with full fuel (was 80 and 94)

Fixed
- AI and distant SB-3s that lose a part or eject no longer fly off the map or flood the log with "too great a distance" errors
- Wheel dust is now stock-sized and no longer spins with the wheels
- Engine sounds on game 0.35 are taken only from stock jets

## 1.3.3

Requires Nuclear Option 0.35 and Blueprinter 2.2.0 or newer.

Game 0.35
- Updated for Nuclear Option 0.35 (Unity 6): engine, wind and cockpit sounds, control surfaces, cockpit glass, the default loadout and section damage all work again
- AI and distant SB-3s no longer break apart or fly off the map on spawn, and no longer flood the log with "too great a distance" errors

Added
- Stock-style boot sequence on the main screen: the SB-3 turns on the master screen with a spinning wireframe model and a systems-check log, and the physical HUD starts with the stock animation at the end
- The three cockpit screens turn blue with the stock error text when the nose breaks off (replaces the RADAR DMG panel)
- The overhead FLARES screen follows the selected countermeasure like the stock HUD: FLARES with the flare count, or POWER with the charge in percent when the jammer is selected

Improved
- Bomb bay loads sit in an arc that follows the round bay door: AGM-48 x16, PAB-80LR x16, PAB-125 x12, PAB-250 x8 and GPO-500 x4
- Flare, ammo, laser and weapon readouts in the cockpit update 20 times a second
- The weapon and flare/jammer readouts on the HUD are hidden in the SB-3, since the cockpit panels show them
- White divider lines and the border on the master screen are gone

Fixed
- The dash POWER gauge now reads the full 0-100 % range (it stuck at 100 % with extra capacitors)

## 1.3.2

Added
- RWR lamp in the cockpit (replaces the unused HOOK lamp): amber when a radar finds you, flashing red with a lock tone when you are locked
- Leather glare shield, black instrument frames and cleaner high-contrast dials
- Thicker gear doors with ribbed insides (they were paper-thin)

Improved
- All 12 liveries reworked: stock-like shading, gloss and metal variation, panel detail and weathering. Woodland Stalker is now a four-tone digital woodland
- Cleaner damage panel: straight part lines, panel detail, no tail side view
- New head-on weapon-panel icon drawn from the current airframe
- Afterburner toned down in daylight, closer to stock
- Canopy slides open more slowly, like the real thing

Fixed
- Removed misplaced vent panels on the fuselage and nacelles, and stray bare-metal marks between nacelle and fuselage
- Refuel probe is clean paint again; nose gear door lost a seam line that didn't fit it
- Tiny white specks on the fuselage and nacelles are gone, and the smeared paint patch on the inside of both engine nacelles is repainted

Performance
- Simpler collision hulls and fewer physics iterations, so crashes and breakups cost less
- Fewer shadows: deep internals, tiny parts and far damage skins cast none
- Canopy fasteners are drawn only from the cockpit; stores get LODs

The download is larger (about 131 MB) because of the more detailed skins.

## 1.3.1

New weapons
- AGR-50 Heart Piercer, released for the first time: a six-round silo for the inner and middle pylons firing fast laser-guided rockets. Each round slides off its rail with a launch thump, lights its motor 3 m ahead of the silo and accelerates to Mach 3. 4° launch circle, $150K a round, $1.0M a loaded silo. The silo takes the livery colour, and its launch sounds are original
- 57mm cannon (150 rounds) in the bomb bay: the game's gun pod, sealed into the bay with a fitted adapter. While it is fitted the bay stays open and the bay camera is off. Drag and radar signature are as stock, and the pod takes the livery colour like the AGR pods
- ATP-1 x6 on the inner pylons

Lights and markings
- Green formation light strips like the stock jets': under the front cockpit, two on the fin and one on each nacelle in line with the wing's trailing edge. They light with the gear down, the nav-light key turns them on with the gear up, and each goes dark when its section breaks off
- Static dischargers on the ailerons, elevators and rudder
- Service stencils on every livery: DANGER / KEEP CLEAR OF INTAKE, DANGER JET BLAST, NO PUSH, WALKWAY, FUEL F-34 and JACK points. Black lettering turns light grey on the dark liveries
- New red DANGER EJECTION SEAT markings
- The YE026 serial moved up into the tail panel and is 25 % bigger; the PALA/BDF roundel under the front cockpit moved aft by half its width

Liveries
- New livery for both factions: Woodland Stalker, a green, brown and black blob camouflage over the whole aircraft. Stores that take the livery colour are its tan brown
- The night liveries are now called PALA Night Fighter and BDF Night Fighter

Cockpit
- The tac screen shows RADAR DMG once the radar is knocked out

Performance
- The airframe has 52 fewer vertices than 1.3.0, even with the new lights

## 1.3.0

Damage
- Stock-style damage on the whole aircraft: holes, tears, ragged edges, soot, pellet marks and crinkled panels are painted into the skin as the game's own aircraft do, instead of swapping in damaged models. Holes show a dark inside, not sky
- Damage spreads onto the dorsal spines and nacelle tops from the sections around them; big panels break up into several smaller holes; the intakes tear from the front
- The gear doors and the refuel probe take damage, and the probe snaps off at severe damage
- When the aft fuselage breaks off, the main fuselage's open end is closed (it showed a 6 m tunnel)
- The wing-root glove now breaks off with its intake, with a closed metal frame at both cut ends
- Broken-off sections no longer get flung far or blow apart: each section's joints are capped like stock aircraft's

Weapons
- SB-3 Pave Spike: raises ground spotting range to 15 km (tanks to 13 km), costs $1.0M and adds a little radar signature
- New CBO-400 x3 rack on the inner pylons
- The AGM-48 x4 pod cowling takes the livery colour, like the AGR-24 pods

Cockpit
- The cockpit seen from outside: black floors and consoles, gaps closed, green screens and a picture of the real front dash. Nothing sticks out beside the windscreen or above the sill with the canopy open
- The outer canopy glass now takes shadows like the stock glass, so it no longer glares where the airframe shades it
- The THRUST gauges read correctly (they wound round more than twice)
- Takeoff music: "Prelude in C Major" (Bach), metal arrangement by David KBD, CC BY 4.0 (see Credits)

Models
- Leaner intake ducts, control-surface hardware, engine flanges and engine tubes: fewer vertices, same look
- The refuel probe's faces no longer show inside out

Fixes
- When the cockpit section breaks off, the map opens as on stock aircraft instead of a white screen
- The cockpit no longer shows white holes or full detail at a distance after a breakup
- Further double kill-feed reports fixed

Performance
- Per-frame field reads replaced by cached fast reads; dead code and repeated log lines removed

## 1.2.0

New and rebuilt models
- New nose gear modelled on the real Buccaneer's leg (trailing fork, casing, taxi lamp), same tyre size and travel
- Main gear legs redesigned in the same style (straight casing, trailing arm, torque bar); new gear paint
- Wheels repaired: the see-through hole in every hub and the notches in the main tyres' tread are gone (present since 1.0.0)
- New cockpit built from scratch: new hood, consoles, floor, walls and bulkhead, with printed ENGINES and OXY/CABIN panels and a throttle scale
- The throttles are now sliders, and the MIL mark on the scale sits where reheat lights
- A frame around the main tac screen, matching the other screens
- Open jet pipes: the old black wall is replaced by a lit pipe liner, exhaust cone and turbine face, as on stock jets
- The compressor blur now sits on the front fan blades
- Canopy frames are no longer see-through from inside or outside
- Damage skins no longer show stray strips of other livery paint (for example the line across the damaged belly)
- New low-detail distant model built like stock aircraft use: about 1,900 vertices instead of 68,000. Parts that break off switch detail on their own
- The pylon adapters now load the game's own racks and paint instead of shipped copies

Paint and effects
- Service wear on all 11 liveries: fading, dirt, seam grime, exhaust soot, walkway scuffs, erosion and paint chips. The grime is smooth (no pixel blocks) and stays the same as the aircraft takes damage
- Original cockpit wear textures (no game textures used)
- Afterburner glow toned down to stock levels and dimmer at night. Above 25 % reheat only the flame gets longer, not brighter. In the jet pipe, reheat brightens the normal engine glow
- Wing vapor is triggered by angle of attack like stock, tuned to appear at the same share of the G limit as on stock fighters; 4 emitters per wing

Fixes
- The kill feed no longer reports the SB-3 as crashed twice
- The nose no longer shoots upward when the nose gear breaks off on the ground
- Losing all three gears no longer locks out bombs and missiles: gear up now completes
- The targeting camera window switches off when the nose breaks off or the aircraft is destroyed
- Radar and targeting camera failures and the paint wear now work on aircraft spawned in the air
- Nozzle and intake damage no longer gets its thrust back when the flaps move
- The airbrake opens only at zero throttle, like stock aircraft; the brake key is the wheel brake only

AI
- AI SB-3s now fly the game's own AI. The mod's experimental low-level flight code has been removed

Performance
- The new distant model (above) cuts distant drawing cost sharply
- Cockpit instruments, levers and the overhead displays update only in your own cockpit view
- Wing vapor, wing flex and engine glow do no work while the aircraft is off screen or tiny
- Damage is evaluated when hits land and four times a second, not every frame
- Faster setup at spawn and during breakups, and less memory garbage per frame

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
