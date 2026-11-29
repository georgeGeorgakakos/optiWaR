# Changelog

## v0.11.0: Classic look and battle-scarred maps

### Fixes
- `get-assets.ps1` now finds colour maps Poly Haven names `_diffuse` or `_col` (the autumn leaf litter and the tundra's aerial snow failed before).
- `get-assets.ps1` reports model packs that are already installed as "already there" instead of "not downloaded yet", and doesn't unzip them again.
- Ground textures with similar names no longer mix up (`rock_face` could pick up `rock_face_03`).

### Picture style (Settings → Video → Picture style)
- **Classic** (new default): rich colours that don't bleach in bright sun (Filmic tone mapping instead of AgX), slightly lower exposure, a warmer sun, shadows tinted blue by the sky, crisper shadow edges, half the haze and a steeper, narrower camera so units and buildings read big, in the spirit of 2000s RTS games.
- **Natural:** the previous softer, photographic light.
- Switches instantly during a battle.

### Fullscreen
- **Display mode** (Settings → Video): Windowed, **Fullscreen** (borderless, the new default, instant Alt+Tab) or **Exclusive fullscreen** (the game owns the screen; can be slightly faster).
- **F11** or **Alt+Enter** switches between window and fullscreen anywhere, in menus, battles and replays, and is remembered.
- Command line: `--fullscreen` or `--windowed` for one run.

### Battle damage
- **Craters:** shells and bombs now leave real craters (a dark bowl with a rim of thrown-up earth that catches the light) instead of a flat scorch. Bomb craters stay for the whole battle.
- **Scarred maps:** every map starts with signs of earlier fighting between the bases: clusters of old shell craters, scorch marks and burnt-out hulks of tanks and trucks from all three factions, some with the turret blown off beside them and a few still smoking. Nothing is placed near bases, oil, towns or water. Cosmetic only, the same every game.
- Maps set the amount with `"battleDamage"` (0 to 1; default 0.5). City Siege is the most battered (0.85); Alpine Pass the least (0.3).

## v0.10.0: Ten new battlefields

### New maps (16 in total)
All 160×112, mirrored for a fair start, each with 3–6 towns:
- **Aegean Isles** (Mediterranean): two sun-baked islands with white villages, a deep strait and a bridge; fleets fight in the middle.
- **Rhine Valley** (autumn): a navigable river through russet beech woods, riverside towns, two bridges.
- **Jungle Delta** (rainforest, rain): braided brown rivers to the sea, dense jungle, stilt villages.
- **Siberian Tundra** (snow): Y-shaped frozen lakes, spruce on the permafrost, a mining town.
- **Volcanic Highlands** (land only): black basalt and ash around a glowing lava crater with an ash plume.
- **Savanna Plains** (land only): tall golden grass, red earth, flat-topped acacias, waterholes.
- **Alpine Pass** (land only): flowered meadows and spruce between snow-capped peaks, glacier lakes, plateaus with ramps.
- **Steppe Crossroads** (land only): open feather-grass steppe, two streams, four farming towns. Tank country.
- **Marshlands** (fog, land only): reed beds, black pools and puddles; infantry wade the fords, vehicles slow in the mud.
- **City Siege** (urban): four city districts on a river with three bridges and a harbour.

### Terrain themes
- Ten new looks (mediterranean, autumn, jungle, tundra, volcanic, savanna, alpine, steppe, wetland, urban), each with its own ground colours, snow line, parched patches or puddles, trees (olives and cypresses, autumn beeches, rainforest canopy, acacias, birches, willows, spruce), grass height and colour, water colour, clear-day haze, colour grade, vehicle dust and minimap colours. Defined in `scripts/Presentation/ThemeLook.cs`.
- **Photo textures per theme:** `data/terrain_textures.json` now lists a Poly Haven (CC0) set for each theme (red laterite soil, autumn leaf litter, black volcanic rock, asphalt, aerial snow, …). `get-assets.ps1` downloads every texture named there. A theme whose textures aren't installed uses its own procedural colours, never another climate's photos.
- Snow cover can use a real snow texture (`snow_02`).
- Volcanic: glowing fissures in the rock and a lava lake with a churning crust.
- Sim: tundra counts as snow for movement, marsh ground slows units a little (×0.88), jungle ×0.94.

### Fixes
- Ultra was washed out with global illumination on: GI is now gentler and the sky's ambient light is reduced while it's on; it is off by default.

## v0.9.0: Graphics

### Engine features (Settings → Video → Advanced)
- **Anti-aliasing:** FXAA, SMAA, MSAA 2×/4× or TAA (Auto follows the quality preset: FXAA, SMAA, MSAA 2×, MSAA 4×).
- **Upscaling:** native, AMD FSR 1 or **FSR 2**, with a render-scale choice; Medium now uses FSR 2 at 77%.
- **Reflections** (screen-space) on lakes, rivers and wet ground, on by default from High.
- **Global illumination** (SDFGI): sunlight bouncing off sand, snow and walls; on by default on Ultra.
- **HDR output** on HDR monitors (shown only when the display supports it).
- **Colour grading** with 3D lookup tables generated per map theme, time of day and weather: golden desert, cold snow, green temperate, moody night, flat grey rain.
- Mesh detail levels switch sooner on lower settings; debanding from Medium.

### Water
- New water shader: real depth from the depth buffer, so the bed shows through clear shallows and colour is absorbed with depth; refraction bent by the waves; foam lines along every bank; **rivers visibly flow downstream** (flow maps from the map's river lines); lakes and sea drift with the wind; per-theme colours.
- Low quality keeps the cheaper look.

### Ground and weather
- **Grass fields:** tufts and the odd wild flower on open ground, swaying in the map's wind, flattened under buildings, by vehicles and by blasts. Medium and up; dry tufts in the desert, none on snow.
- **Cloud shadows** drifting over the battlefield on clear days.
- **Battle marks:** worn ruts where vehicles drive and scorch from explosions, wrecks and burning wells, painted into the ground and fading over minutes.
- **Dust** behind vehicles on sand, dirt and snow, coloured per map, drifting with the wind; none on paved streets.

### Effects
- Star-shaped **muzzle flashes**, glowing **tracer rounds** that fly to the target, and a rising **smoke mushroom** on big explosions.

## v0.8.0

### The ground matters
- **High ground:** units on hills, plateaus and mesas get extra weapon range (up to +2.5) and hit 15% harder firing down; firing uphill does 15% less.
- **Cover:** infantry in or next to forest, rocks, buildings or mountain rock take 30% less damage from bullets, flak and rockets.
- **Terrain speed:** paved streets are faster; sand, oil fields, fords and snow are slower (infantry less affected than vehicles).
- All tunable in the new `battlefield` block of `rules.json`.

### Submarines
- One per faction: **Seawolf** (Helios), **Shark** (Ferrum, heavy torpedoes), **Midget Sub** (Sable, cheap, can use rivers other subs can't).
- Invisible to the enemy while submerged, also on the minimap. Firing torpedoes surfaces them for 4 seconds, with "Enemy submarine detected!" and a minimap ping.
- Frigates, destroyers and bomb boats carry sonar (`antiSub`) and can hunt them at any time.
- Torpedoes run along the surface with a bubble trail and throw up a column of water.

### Realism touches
- **Overheating:** machine guns and autocannons fire in bursts and pause to cool (`burst`, `burstRest` on weapons).
- **Ricochets:** shells and bullets glance off the front of heavy armour with sparks and a ping.
- **Burning oil wells:** a destroyed derrick leaves the well on fire under a black smoke column for about a minute.
- **Wind:** every map has its own wind; smoke, dust, fires and snow drift with it.
- **Air-raid warning:** a siren and "Enemy aircraft approaching!" when enemy planes near your base.
- **Deer** graze at the edges of the woods and bolt when the shooting starts (not on desert maps).
- New announcer lines in English and Greek.

### Other
- Sim tests: high ground, cover, terrain speed, overheating and submarine detection (25 groups, all pass).

## v0.7.1

### Camera
- Middle-button drag now moves the camera the way you move the mouse (mouse up scrolls north), as in Generals. The old "grab the map" behaviour is a setting: **Settings → Controls → Middle-drag pulls the map**.
- During a battle the mouse stays inside the game window (**Keep the mouse inside the window**, on by default), so pushing it against any edge scrolls, also in windowed mode and on multi-monitor setups. It's released in menus and when you switch to another app.
- Edge scrolling still works when the pointer slips just past the edge of the window.

## v0.7.0

### Third faction: the Sable Front
- Guerrillas with 9 structures and 11 units: Militia, RPG Trooper, **Technical** (pickup with a machine gun, the fastest vehicle in the war), Scorpion Tank, Quad Cannon, **Rocket Buggy**, Scrap Hauler, Old MiG, **Crop Duster** bomber, **Bomb Boat** and Armed Freighter.
- **Salvage:** every enemy unit they destroy pays 20% of its cost back as oil (`salvage` in `rules.json`).
- **Bomb boats** ram a ship and blow up with it; weapons can now be `suicide` and have `splash` damage.
- Their own look: sun-bleached sand paint, rust and scrap metal, and a new pickup-truck model.
- Pick them in Skirmish for either side; the AI plays them too.

### Crossing rivers
- **Fords are for infantry only:** soldiers wade across on the stepping stones; tanks and trucks have to use a bridge.
- **Ships by size:** frigates, patrol boats and bomb boats sail any navigable channel; destroyers, battleships and freighters (`deepDraft`) need deep water, the darker middle of lakes, wide rivers and the sea.
- Mixed groups plan their route for their least nimble member.

### Other
- Dev options `--faction=ID` and `--enemy-faction=ID`.
- Sim tests: two more AI wars (Sable vs Helios, Ferrum vs Sable), a Sable traits test and a crossings test; the map test checks that both sides' big ships have deep water.
- Saves and replays from v0.6.0 or older are marked as older versions, since route planning changed.

## v0.6.0

### Three new maps
- **Twin Lakes** (temperate): two deep lakes joined by a navigable river, a bridge in the middle, and streams with a ford and a footbridge in front of each base.
- **Frostfall** (snow): a frozen plateau with oil on top, reached by two ramps; a waterfall pours off its cliffs into a river that runs to a half-frozen lake. Played in falling snow by default.
- **Canyon Delta** (desert): sandstone mesas and a gorge; the river splits around an oil-rich delta island on its way to the sea. Bridges cross the gorge and reach the island.

### Terrain features
- Maps can now have **lakes, rivers, mountains, plateaus with ramps, bridges, fords and waterfalls**, and a **theme** (temperate, snow or desert).
- Ships sail lakes and rivers as well as the sea and pass **under bridges**; fords and the white water under a waterfall stop them. Land units cross on bridge decks and wade through fords.
- Mountain cores and cliffs are impassable; slopes and ramps are open, so every part of every map can be reached.
- Snow maps: snow on the ground and on the trees, shelf ice and floes on the water. Desert maps: dunes, red sandstone and dry acacias. High peaks get snowcaps on any map.
- New **Snow** weather. Maps can suggest their own weather in Skirmish setup; you can still change it.
- The minimap and map previews show the new terrain.

### Living battlefield (animation)
- Guns **recoil** and hulls rock back when they fire; vehicles dip when they brake and lift when they pull away.
- Two in three destroyed tanks **throw their turret** into the air, trailing smoke, before it lands next to the burning hulk.
- Ships leave a **foam wake** and throw **bow spray** when under way.
- Jets have **afterburners** and **wingtip contrails**; helicopter rotors show a **motion blur disc**; new aircraft **take off** from the airfield instead of appearing at altitude.
- New tanks and soldiers **roll out of their factory** instead of appearing at the door.
- New buildings rise inside **scaffolding** with welding sparks; the scaffolding drops away when they're done.
- **Team flags wave**, naval yards have a working **crane**, trees **sway** in the wind and **fall** when shells and bombs land among them.
- **Bird flocks** cross the battlefield by day and scatter when the shooting starts.

### Other
- Dev options `--map=NAME` and `--view=DISTANCE,YAW,PITCH` for screenshots.
- Sim tests: new check that every map has a land route between the bases, reachable oil, working bridges and fords, and water both navies can reach.

## v0.5.1

### Night and weather
- New battle conditions in Skirmish setup: **Day, Dusk or Night**, and **Clear, Rain, Fog or Sandstorm**. Campaign missions now have their own (Hold the Line is fought at night in the rain).
- Night: moonlight, vehicle headlights, lamps on buildings and in town, navigation lights on ships and aircraft; muzzle flashes, tracers and explosions light up the field.
- Rain with lightning and distant thunder; ground fog (volumetric on High and Ultra); a sandstorm with orange haze and blowing dust.
- Conditions are visual only and are saved with saves and replays.

### Garrisons
- Infantry can occupy the town's buildings: select them and right-click a building. Each building holds 2 to 6 soldiers depending on its size.
- Inside, they shoot 2 cells further and take damage as a building would: rifles barely scratch them; cannon, rockets and bombs clear them out.
- Left-click a held building to select the soldiers inside; **U** or the Evacuate button brings them out; any move order does too.
- Pips over the roof show who holds a building and how full it is; held buildings are outlined on the minimap; right-click an enemy-held building to attack it.

### Parallel production
- Factories build **3 units at the same time** (`productionLines` in `rules.json`); each rolls out the moment it's done. Queues hold up to 9.
- The info panel shows each production line's progress.

### Linux
- New **Linux** export preset; `build-release.ps1 -Platform Linux` builds a Linux release.
- Added the missing `optiWaR.sln`, which Godot needs to export C# projects (Windows releases too).

### Other
- Menu panels no longer drop to the bottom of the screen when opened; tall panels shrink to fit small windows.
- Saves and replays now record a rules version; ones from v0.5.0 are marked as older in the Replays list, since parallel production changes how they play out.

## v0.5.0

### Veterancy
- Units earn experience equal to the value of what they destroy and rise from Rookie to Veteran, Elite and Heroic (at 1×, 2.5× and 5× their own cost).
- Each rank adds damage (+15/30/50%), armour (−10/20/30% damage taken) and faster reloads; Elite and Heroic units repair themselves (0.5% and 1.5% of max health a second).
- Gold chevrons over ranked units, a rank badge and experience bar in the info panel, and a gold burst on promotion.
- All numbers are in `veterancy` in `rules.json`.

### Replays
- Every finished skirmish and mission is recorded automatically (newest 25 kept): Main menu → Replays, or Watch replay on the victory/defeat screen.
- Playback with a clickable timeline, pause, ½× to 8× speed, ±30 s jumps and a free camera. Player orders are locked during playback.
- A replay is the settings plus the player's orders; the deterministic simulation rebuilds the rest (about 10–15 KB for 15 minutes).

### Battle announcer
- 16 radio-filtered voice lines in English and Greek: base or units under attack, construction complete, unit ready, structure and unit lost, enemy structure destroyed, promotions, low power, insufficient funds, victory, defeat.
- Priorities and cooldowns stop it chattering; attacks on things already on screen aren't announced.
- Alerts pulse on the minimap; Space jumps the camera to the latest one (again for older ones).
- Settings → Audio: announcer on/off and its own volume.

### Destruction and explosions
- Buildings show damage in stages: smoke below two thirds of their health, black smoke from several spots below half, fires, sparks and flickering firelight below a quarter.
- Destroyed buildings shudder, collapse into a cloud of dust with secondary explosions, and leave burning, then smoking, rubble that stays until something is built on the spot.
- Big explosions send a shockwave ring over the ground and throw glowing embers; building explosions add a fireball column and a mushroom of smoke.
- Shells and bombs leave small craters; nearby blasts shake the camera (Settings → Interface: Screen shake).

### Fixes and tidying
- The map test no longer fails on the old prototype map; `retire-old-assets.ps1` now also removes the v0.1 prototype data, the v0.3 screenshots and the `.csproj.old` backups.
- Version shown in the menu, project and Windows executable is now 0.5.0 everywhere.
- The main-menu intel ticker no longer mentions the retired VUH-90 model.

### GitHub
- New README with gameplay clips, screenshots, diagrams and full unit rosters.
- `docs/` is a GitHub Pages site: an interactive field manual (unit dossiers, damage calculator, veterancy, tech trees, armour matrix) built from `rules.json`; refresh it with `update-field-manual.ps1`.
- Two models as STL files that GitHub shows in an interactive 3D viewer (`docs/models`).
- New dev options for trailers and screenshots: `--director`, `--cinematic`, `--replay`, `--record-replay`, `--damage`, `--promote`, `--destroy`, `--alert-at`, `--export-icons`.

## v0.4.0

### Models
- Every cartoon (voxel, low-poly toy) and game-extracted model is replaced by realistic CC BY 4.0 models: 18 vehicles, aircraft and ships and 18 buildings. Each folder has a `license.txt`; all are credited in `data/credits.txt` and on the About screen.
- Ferrum buildings use the Winyunq WW2 RTS Buildings Pack; Helios buildings use modern military structures.
- Units that carried real equipment names now have fictional ones: Longbow Howitzer, Hornet Gunship, Ram Assault Tank, Boar Assault Carrier, Corsair Frigate, Barracuda Frigate, C-RAM Point Defense.
- New `glbSink` model setting lowers ship hulls and docks to the waterline.
- `retire-old-assets.ps1` moves the old models to `_to_delete/`.

### Realism
- Land vehicles tilt to follow the slope of the ground.
- Grass and scrub scattered over open ground.
- Battle audio: distance muffling, outdoor echo, compressor and limiter on the effects bus.
- Optional directional armour (`armorFacing` in `rules.json`, on by default): side hits x1.25, rear hits x1.6 for vehicles and ships.

### Orders and stances
- Generals-style orders: waypoints (Shift), guard area or escort (G), force fire on units or ground (Ctrl+right-click / F), scatter (X), plus attack-move and stop.
- Stances: Aggressive, Guard (default), Hold Ground, Hold Fire, with buttons on the command bar, Alt+1-4 and a tag over selected units.
- Guard and Aggressive units answer fire from enemies they can hit.

### Unit scale
- Units sized from their real dimensions with a compression curve (`unitScale` in `rules.json`): infantry smaller, tanks larger, aircraft and warships much larger. Buildings drawn 1.4x their footprint, and the camera zooms closer.

### Release
- Windows export preset (`export_presets.cfg`) and `build-release.ps1`, which exports `optiWaR.exe` and zips it for GitHub Releases.
