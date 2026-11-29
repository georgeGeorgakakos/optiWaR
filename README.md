<div align="center">

<img src="docs/media/hero.jpg" alt="optiWaR main menu with the Replays list over a live battle" width="100%">

# optiWaR

**A real-time strategy game in the spirit of C&C Generals, created by George Georgakakos with Godot 4.7 and C#.**
Three factions, sixteen battlefields in eleven climates and a war for oil, fought in a deterministic simulation where every tank can become a hero.

[![Version](https://img.shields.io/badge/version-0.11.0-f5c457?style=for-the-badge&labelColor=101712)](CHANGELOG.md)
[![Godot](https://img.shields.io/badge/Godot-4.7.2%20.NET-478cbf?style=for-the-badge&logo=godotengine&logoColor=white&labelColor=101712)](https://godotengine.org)
[![C#](https://img.shields.io/badge/C%23%2012-.NET%208-512bd4?style=for-the-badge&logo=dotnet&logoColor=white&labelColor=101712)](https://dotnet.microsoft.com)
[![Platform](https://img.shields.io/badge/platform-Windows%20%7C%20Linux-0a7cc1?style=for-the-badge&labelColor=101712)](#-getting-started)
[![Sim tests](https://img.shields.io/badge/sim%20tests-passing-72f27f?style=for-the-badge&labelColor=101712)](#-tests)
[![License: MIT](https://img.shields.io/badge/license-MIT-a6ae9c?style=for-the-badge&labelColor=101712)](LICENSE)

**[🎖 Interactive field manual](https://georgegeorgakakos.github.io/optiWaR/)** ·
[Features](#-features) · [Battlefields](#-battlefields) · [Animation](#-living-battlefield) · [Veterancy](#-veterancy) · [Replays](#-replays) · [Announcer](#-battle-announcer) ·
[Units](#-order-of-battle) · [Getting started](#-getting-started) · [Architecture](#-architecture)

</div>

---

<div align="center">
<img src="docs/media/battle.webp" alt="Battle footage: armour and aircraft clash, a building is hit, burns and collapses into rubble" width="100%">
<sub><i>Recorded in-game with Godot's Movie Maker: the camera follows the fighting; a struck structure burns, collapses and stays on the field as rubble.</i></sub>
</div>

## ✦ Features

<table>
<tr>
<td width="50%" valign="top">

### 🏗 Build a base, run an oil economy
Derricks pump oil from wells; tankers haul crude from black oil fields to refineries. Power plants keep production at full speed. Low power halves it.

</td>
<td width="50%" valign="top">

### ⚔️ Combined arms
Infantry, armour, artillery, anti-air, gunships, bombers and warships. Directional armour makes flank and rear hits count (×1.25 and ×1.6).

</td>
</tr>
<tr>
<td valign="top">

### 🎖 Veterancy
Kills earn experience. Units rise from **Rookie** to **Veteran**, **Elite** and **Heroic**, hit harder, take less damage and, at the top, repair themselves. [More ↓](#-veterancy)

</td>
<td valign="top">

### 🎬 Replays
Every finished battle is recorded automatically. Watch it back at ½× to 8×, pause, scrub the timeline and fly the camera anywhere. [More ↓](#-replays)

</td>
</tr>
<tr>
<td valign="top">

### 📻 Battle announcer
*"Our base is under attack!"* A field-radio voice in **English or Greek**. Alerts ping on the minimap; **Space** jumps to the latest one. [More ↓](#-battle-announcer)

</td>
<td valign="top">

### 💥 Destruction
Buildings smoke, then burn, then come down in a cloud of dust and secondary blasts, leaving rubble for the rest of the battle. Big blasts send out shockwaves and shake the camera.

</td>
</tr>
</table>

<div align="center">
<img src="docs/media/collapse.webp" alt="A damaged building bursts into flames, explodes and collapses" width="49%">
<img src="docs/media/damage.jpg" alt="A base under heavy fire: smoke and flames rise from damaged buildings" width="49%">
</div>

<table>
<tr>
<td width="50%" valign="top">

### 🌧 Night and weather
Fight by day, at dusk or at night, in clear skies, rain with lightning, fog, snow or a sandstorm. At night, headlights, lamps, tracers and explosions light the field.

</td>
<td width="50%" valign="top">

### 🏢 Garrisons
Right-click a town building with infantry selected and they move in: longer range from the windows, and only cannon, rockets and bombs really hurt them. **U** evacuates.

</td>
</tr>
<tr>
<td colspan="2" valign="top">

### 🏭 Parallel production
Each factory builds three units at once and rolls each out the moment it's ready, so a queue of tanks arrives together instead of one by one.

</td>
</tr>
<tr>
<td valign="top">

### ⛰ The ground matters
**High ground** gives extra range (up to +2.5) and hits harder downhill; firing uphill is weaker. Infantry by **trees, rocks and buildings** take 30% less from bullets, flak and rockets. Paved streets are fast, sand, snow and fords slow.

</td>
<td valign="top">

### 🌊 Submarines
Invisible while submerged. A sub shows itself for a few seconds when it fires torpedoes ("Enemy submarine detected"); frigates and destroyers find it with sonar at any time.

</td>
</tr>
<tr>
<td valign="top">

### 🏴 Three factions
**Helios** (high-tech air power), **Ferrum** (heavy armour) and the new **Sable Front**: guerrillas with technicals, rocket buggies, crop-duster bombers and bomb boats, paid in oil salvaged from every enemy they destroy.

</td>
<td valign="top">

### 🌊 Rivers that matter
Infantry wade across fords on the stepping stones; tanks and trucks have to find a bridge. Frigates and bomb boats sail any channel; destroyers, battleships and freighters need the deep (darker) water.

</td>
</tr>
</table>

<table>
<tr>
<td width="50%" valign="top">

### 🏔 Eleven climates
Mediterranean islands, autumn river valleys, rainforest, tundra, savanna, Alpine passes, steppe, marsh, a volcano and a besieged city. Each has its own photo-textured ground, trees, grass, water, haze and light. [More ↓](#-battlefields)

</td>
<td width="50%" valign="top">

### 🎨 Classic look
A punchy picture in the spirit of 2000s RTS games: rich colours, warm sun, blue-tinted shadows and a steep camera. Prefer softer, photographic light? Switch to **Natural** in Settings → Video.

</td>
</tr>
<tr>
<td colspan="2" valign="top">

### 🕳 Scarred battlefields
Every map starts marked by earlier fighting: clusters of shell craters, old scorch and burnt-out tanks with their turrets blown off beside them. Shells and bombs dig new craters as you fight.

</td>
</tr>
</table>

<div align="center">
<img src="docs/media/climates.jpg" alt="Six of the new battlefields: Aegean Isles, Volcanic Highlands, Jungle Delta, Savanna Plains, Siberian Tundra and City Siege" width="100%">
<sub><i>Six of the sixteen battlefields, in-game.</i></sub>
</div>

<div align="center">
<img src="docs/media/night-rain.jpg" alt="Night battle in the rain: the town lit by lamps, a garrisoned building under attack" width="100%">
<sub><i>Night and rain in the town: soldiers hold the buildings (pips over the roof) while armour moves in.</i></sub>
</div>

## 🗺 Battlefields

Sixteen skirmish maps across eleven climates, from Aegean islands and autumn river valleys to rainforest, tundra, savanna, a volcano and a besieged city. Many have **lakes, rivers, waterfalls, mountains and bridges**: fleets sail from lake to lake and pass under the bridges, fords and white water stop them, and every plateau has a ramp up to it.

<table>
<tr>
<td width="33%" align="center"><img src="docs/media/maps/aegean_isles.png" alt="Aegean Isles map"><br><b>Aegean Isles</b><br><sub>Whitewashed villages on two sun-baked islands, a strait of deep blue sea between them and a causeway bridge in the middle.</sub></td>
<td width="33%" align="center"><img src="docs/media/maps/rhine_valley.png" alt="Rhine Valley map"><br><b>Rhine Valley</b><br><sub>Autumn in a wide river valley: vineyard hills, three riverside towns and two bridges.</sub></td>
<td width="33%" align="center"><img src="docs/media/maps/jungle_delta.png" alt="Jungle Delta map"><br><b>Jungle Delta</b> 🌴<br><sub>Steaming rainforest cut by braided rivers.</sub></td>
</tr>
<tr>
<td width="33%" align="center"><img src="docs/media/maps/siberian_tundra.png" alt="Siberian Tundra map"><br><b>Siberian Tundra</b> ❄️<br><sub>Frozen lakes, birch and pine forests and a mining town on the permafrost.</sub></td>
<td width="33%" align="center"><img src="docs/media/maps/volcanic_highlands.png" alt="Volcanic Highlands map"><br><b>Volcanic Highlands</b> 🌋<br><sub>Black ash fields around a smoking volcano with a crater lake.</sub></td>
<td width="33%" align="center"><img src="docs/media/maps/savanna_plains.png" alt="Savanna Plains map"><br><b>Savanna Plains</b><br><sub>Golden grassland under a big sky, scattered acacia groves, a winding waterhole river and a trading town in the middle.</sub></td>
</tr>
<tr>
<td width="33%" align="center"><img src="docs/media/maps/alpine_pass.png" alt="Alpine Pass map"><br><b>Alpine Pass</b><br><sub>Snow-capped peaks on both flanks and a green valley pass with two glacier lakes.</sub></td>
<td width="33%" align="center"><img src="docs/media/maps/steppe_crossroads.png" alt="Steppe Crossroads map"><br><b>Steppe Crossroads</b><br><sub>Endless flat steppe where four farming towns meet at a crossroads.</sub></td>
<td width="33%" align="center"><img src="docs/media/maps/marshlands.png" alt="Marshlands map"><br><b>Marshlands</b><br><sub>Low wetlands of reed beds, black pools and shallow streams.</sub></td>
</tr>
<tr>
<td width="33%" align="center"><img src="docs/media/maps/city_siege.png" alt="City Siege map"><br><b>City Siege</b> 🏙<br><sub>A big city on a river: blocks of flats, a harbour district and parks, three bridges.</sub></td>
</tr>
<tr>
<td width="33%" align="center"><img src="docs/media/maps/twin_lakes.png" alt="Twin Lakes map"><br><b>Twin Lakes</b><br><sub>Two deep lakes joined by a navigable river, one bridge in the middle, a ford and a footbridge in front of each base.</sub></td>
<td width="33%" align="center"><img src="docs/media/maps/frostfall.png" alt="Frostfall map"><br><b>Frostfall</b> ❄️<br><sub>A waterfall pours off a frozen plateau into a river and a half-frozen lake. Oil on top, two ramps up.</sub></td>
<td width="33%" align="center"><img src="docs/media/maps/canyon_delta.png" alt="Canyon Delta map"><br><b>Canyon Delta</b> 🏜<br><sub>Sandstone mesas and a gorge; the river splits around an oil-rich island on its way to the sea.</sub></td>
</tr>
<tr>
<td align="center"><img src="docs/media/maps/coastal_front.png" alt="Coastal Front map"><br><b>Coastal Front</b></td>
<td align="center"><img src="docs/media/maps/iron_valley.png" alt="Iron Valley map"><br><b>Iron Valley</b></td>
<td align="center"><img src="docs/media/maps/harbour_strait.png" alt="Harbour Strait map"><br><b>Harbour Strait</b></td>
</tr>
</table>

<div align="center">
<img src="docs/media/frostfall.jpg" alt="Frostfall: a waterfall pours off the snowy plateau towards the river; a bridge crosses below" width="49%">
<img src="docs/media/twin-lakes.jpg" alt="Twin Lakes: warships in the river below the town, the bridge in the middle" width="49%">
<br><sub><i>Frostfall in falling snow, and a Legion fleet sailing the Twin Lakes river below the town.</i></sub>
</div>

<details>
<summary><b>Making your own map</b></summary>

Maps are JSON files in `data/maps/`. Besides bases, oil, forests, rocks and a town, a map can have:

| Key | What it makes |
|---|---|
| `"theme"` | `temperate`, `snow`, `desert`, `mediterranean`, `autumn`, `jungle`, `tundra`, `volcanic`, `savanna`, `alpine`, `steppe`, `wetland` or `urban` ground, trees, grass and water |
| `"battleDamage"` | 0 to 1: old craters, scorch and wrecks laid on the map (default 0.5) |
| `"weather"` | Weather suggested in Skirmish setup (`Snow`, `Rain`, …) |
| `"lakes"` | `{ x, y, rx, ry, rotation, wobble }`: deep water ships can sail |
| `"rivers"` | `{ points, width, meander, navigable }`: 8+ wide is navigable; `"navigable": false` makes a shallow stream |
| `"mountains"` | `{ x, y, r, height, core, stretch }` peaks with an impassable core, or `"plateau": true` with `"ramps": [degrees]` |
| `"bridges"` | `{ x1, y1, x2, y2, width, kind }`: `"bridge"` (ships pass under) or `"ford"` (blocks ships) |
| `"waterfalls"` | `{ x, y, dir, width }` at the foot of a cliff |

With `"mirror": true`, everything in the west half is mirrored to the east. `dotnet run --project tests/SimTests` checks that the bases are joined by land, every oil well can be reached and both navies can meet.
</details>

<div align="center">
<img src="docs/media/graphics-desert.jpg" alt="Canyon Delta at High quality: clear river shallows over sand, flowing water, dry grass and drifting cloud shadows" width="100%">
<sub><i>v0.9 graphics on Canyon Delta (High): the river bed shows through the clear shallows, the water flows downstream, dry grass tufts and cloud shadows drift across the sand.</i></sub>
</div>

## 🎞 Living battlefield

Everything on the field moves, all of it driven by code (no animation files):

<table>
<tr>
<td width="50%" valign="top"><img src="docs/media/anim-tanks.webp" alt="Tanks trade fire at a treeline; an air strike knocks the trees down" width="100%"><br><b>Armour.</b> Guns recoil and hulls rock back, an air strike flattens the treeline, and destroyed tanks burn (two in three throw their turret).</td>
<td width="50%" valign="top"><img src="docs/media/anim-naval.webp" alt="Warships with foam wakes sail under a bridge; a helicopter and jets with contrails pass over" width="100%"><br><b>Water and air.</b> Foam wakes and bow spray, rotor blur, afterburners and contrails; birds scatter when the shooting starts.</td>
</tr>
<tr>
<td valign="top"><img src="docs/media/anim-build.webp" alt="Buildings rise inside scaffolding with welding sparks" width="100%"><br><b>Base building.</b> Structures rise inside scaffolding with welding sparks, and the scaffolding drops away when they're done. (In play, new tanks also drive out of the factory and team flags wave.)</td>
<td valign="top"><img src="docs/media/anim-waterfall.webp" alt="Frostfall's waterfall in the snow, ships in the river, tanks crossing the bridge" width="100%"><br><b>Frostfall.</b> The waterfall, falling snow, ice along the banks, frigates coming up the river and armour crossing the bridge.</td>
</tr>
</table>

<details>
<summary><b>Everything else in the box</b></summary>

- **Campaign:** 5 missions with objectives (earn oil, survive, destroy the HQ, wipe out the enemy) that unlock in order.
- **Skirmish:** 16 maps in 11 terrain themes, any of 3 factions, aggressive or defensive AI, 4 difficulty levels, starting oil.
- **Save and load:** 3 slots plus an autosave every two minutes. A save is the game settings plus your orders; loading replays them through the deterministic simulation.
- **Generals-style orders:** waypoints, attack-move, guard and escort, force fire on units or ground, scatter, and four stances.
- **Encyclopedia:** every unit and building turning in 3D with live stats.
- **Realistic models:** 36 CC BY 4.0 vehicles, aircraft, ships and buildings, sized from their real dimensions.
- **Graphics:** Classic or Natural picture style; water with real depth, refraction, shore foam and flowing rivers; wind-swept grass that tanks flatten; drifting cloud shadows; tracks and scorch painted into the ground; dust trails; colour grading per map and time of day; FSR 2, TAA/SMAA, screen-space reflections, global illumination and HDR output in Settings → Video.
- **Realism touches:** machine guns fire in bursts and overheat, shells ricochet off the front of heavy armour, destroyed derricks leave the well burning, smoke and dust drift with each map's wind, sirens and a radio warning when enemy aircraft approach your base, and deer that bolt from the gunfire.
- **Look and feel:** photo textures per climate and HDR sky, tank tracks, scorch marks, shell and bomb craters, old wrecks on every map, burning wrecks, dust, muzzle flashes and lights, ships riding the swell, aircraft banking into turns.
- **Sound:** 3D positional effects with distance muffling and outdoor echo, generated music, radio-filtered announcer.
- **Languages:** English and Greek.
- **Quality presets:** Low to Ultra with AMD FSR upscaling, plus an FPS and performance readout.
- **Fullscreen** by default (borderless or exclusive); **F11** or **Alt+Enter** switches to a window.

</details>

## 🎖 Veterancy

A unit earns experience equal to the value of what it destroys and is promoted when that reaches a multiple of its **own** cost, so a cheap rifleman rises faster than a battleship. Gold chevrons over the unit show its rank; the info panel shows the rank and progress to the next one.

| Rank | Insignia | Promoted at | Damage | Damage taken | Reload | Self-repair |
|---|:-:|:-:|:-:|:-:|:-:|:-:|
| Rookie | — | start | — | — | — | — |
| Veteran | ⌄ | 1× own cost | **+15%** | **−10%** | −5% | — |
| Elite | ⌄⌄ | 2.5× own cost | **+30%** | **−20%** | −10% | 0.5% HP/s |
| Heroic | ★⌄⌄ | 5× own cost | **+50%** | **−30%** | −20% | 1.5% HP/s |

In the simulation tests, a Heroic Paladin wins a duel against a Ferrum heavy tank with **78%** of its health left, against **25%** for a rookie. Every number lives in `veterancy` in [`data/rules.json`](data/rules.json).

```mermaid
stateDiagram-v2
    direction LR
    [*] --> Rookie
    Rookie --> Veteran: XP ≥ 1 × cost
    Veteran --> Elite: XP ≥ 2.5 × cost
    Elite --> Heroic: XP ≥ 5 × cost
    note right of Heroic
        +50% damage, −30% damage taken,
        repairs 1.5% of max health a second
    end note
```

> 🧮 **Try it:** the [field manual](https://georgegeorgakakos.github.io/optiWaR/#vet) shows how many kills of any enemy a unit needs for each rank, and its [damage calculator](https://georgegeorgakakos.github.io/optiWaR/#calc) includes ranks and hit angles.

## 🎬 Replays

<img src="docs/media/replay.png" alt="Replay viewer with timeline, speed buttons and free camera" width="100%">

Every skirmish and mission you finish is saved to **Main menu → Replays** (the newest 25 are kept), and the victory or defeat screen has a **Watch replay** button.

| While watching | |
|---|---|
| Timeline | Click anywhere to jump there |
| **P** | Pause or play |
| **+** / **−** | Speed: ½×, 1×, 2×, 4×, 8× |
| **,** / **.** | Jump 30 seconds back or ahead |
| Camera | Free: pan, zoom, rotate, minimap; select units to see their stats |

<details>
<summary><b>How a replay can be a few kilobytes</b></summary>

The simulation is deterministic: the same orders on the same tick always give the same battle. So a replay is only the game settings plus *your* orders, each stamped with its tick. The computer's orders don't need saving; it makes the same decisions again. A 15-minute battle takes about 10–15 KB.

```mermaid
sequenceDiagram
    autonumber
    participant R as Replay file
    participant P as Player side
    participant AI as Enemy AI
    participant W as World (sim)
    loop every tick (20 a second)
        R->>P: orders recorded at this tick
        P->>W: Issue(order)
        AI->>W: Issue(order)
        W->>W: Step(): economy, targeting, movement, combat
    end
    Note over W: The final state hash matches the original battle,<br/>checked by the ReplayPlayback test
```

During playback the player's side ignores clicks (`World.LockedTeam`) and takes orders only from the recording. Jumping back restarts the recording and fast-forwards to the chosen moment in well under a second.
</details>

## 📻 Battle announcer

A field-radio voice for the moments that matter, in the menu language. Each line has a priority and a cooldown, so urgent news cuts in and a long fight doesn't become chatter. Lines about things already on screen are skipped. Alerts also pulse on the minimap; press **Space** to jump to the latest (again for older ones).

<details>
<summary><b>All 16 lines (English · Ελληνικά)</b></summary>

| Event | English | Ελληνικά |
|---|---|---|
| Battle starts | Battle control online. | Έλεγχος μάχης σε λειτουργία. |
| Building hit (off screen) | Our base is under attack! | Η βάση μας δέχεται επίθεση! |
| Units hit (off screen) | Our forces are under attack. | Οι δυνάμεις μας δέχονται επίθεση. |
| Harvester hit | Harvester under attack. | Το βυτιοφόρο δέχεται επίθεση. |
| Structure ready | Construction complete. | Η κατασκευή ολοκληρώθηκε. |
| Unit ready | Unit ready. | Η μονάδα είναι έτοιμη. |
| Building destroyed | Structure lost. | Χάσαμε ένα κτίριο. |
| Unit destroyed (off screen) | Unit lost. | Χάσαμε μια μονάδα. |
| You destroy a building | Enemy structure destroyed. | Εχθρικό κτίριο καταστράφηκε. |
| Promotion | Unit promoted. | Η μονάδα προήχθη. |
| Heroic rank | A unit has achieved heroic status! | Μια μονάδα έγινε ηρωική! |
| Power drops | Low power. | Χαμηλή ενέργεια. |
| Not enough oil | Insufficient funds. | Ανεπαρκή κεφάλαια. |
| Victory | Mission accomplished. | Η αποστολή ολοκληρώθηκε. |
| Defeat | Mission failed. | Η αποστολή απέτυχε. |
| Replay starts | Replay started. | Έναρξη επανάληψης. |

The voices were generated with the open [Kokoro](https://github.com/thewh1teagle/kokoro-onnx) text-to-speech model (Apache 2.0) and given a radio treatment. They live in `assets/audio/voice/en` and `assets/audio/voice/el`; drop in your own recordings with the same names (`.ogg`, `.wav` or `.mp3`) to replace them. Turn the announcer off or change its volume in **Settings → Audio**.
</details>

## 🪖 Order of battle

Three factions, each with 9 structures: Helios fields 13 units, Ferrum 12, the Sable Front 12. Click a faction to open its roster, or explore them in the **[interactive field manual](https://georgegeorgakakos.github.io/optiWaR/)**: unit dossiers, a damage calculator with hit angles and ranks, veterancy, tech trees and the armour matrix.

<details>
<summary><b>Helios Directorate</b> — Fast, precise, high-tech. Strong air power and long-range missiles.</summary>

| | Unit | Type | Cost | HP | Armor | Weapon | DPS | Range | Speed |
|---|---|---|--:|--:|---|---|--:|--:|--:|
| <img src="docs/media/units/helios_ranger.png" width="44"> | **Ranger** | Infantry | 130 | 70 | Infantry | Bullet → Ground/Sea | 16.0 | 6.0 | 2.7 |
| <img src="docs/media/units/helios_lancer.png" width="44"> | **Lancer Trooper** | Infantry | 300 | 70 | Infantry | Rocket → Ground/Sea | 18.2 | 8.0 | 2.5 |
| <img src="docs/media/units/helios_tanker.png" width="44"> | **Oil Tanker** | Vehicle | 1,200 | 600 | Heavy | — | — | — | 4.5 |
| <img src="docs/media/units/helios_swift.png" width="44"> | **Swift Tank** | Vehicle | 550 | 260 | Light | Cannon → Ground/Sea | 20.0 | 8.0 | 6.2 |
| <img src="docs/media/units/helios_paladin.png" width="44"> | **Paladin MBT** | Vehicle | 850 | 500 | Heavy | Cannon → Ground/Sea | 25.0 | 9.5 | 4.6 |
| <img src="docs/media/units/helios_skyguard.png" width="44"> | **Skyguard** | Vehicle | 700 | 240 | Light | Flak → Air | 36.0 | 12.0 | 5.2 |
| <img src="docs/media/units/helios_vpm120.png" width="44"> | **Longbow Howitzer** | Vehicle | 900 | 220 | Light | Cannon → Ground | 15.6 | 18.0 | 4.5 |
| <img src="docs/media/units/helios_falcon.png" width="44"> | **Falcon Fighter** | Aircraft | 1,300 | 180 | Aircraft | Rocket → Air/Ground/Sea | 25.0 | 9.0 | 14 |
| <img src="docs/media/units/helios_vuh90.png" width="44"> | **Hornet Gunship** | Aircraft | 1,100 | 280 | Aircraft | Rocket → Ground/Sea | 27.3 | 9.0 | 8 |
| <img src="docs/media/units/helios_stormwing.png" width="44"> | **Stormwing Bomber** | Aircraft | 1,800 | 320 | Aircraft | Bomb → Ground/Sea | 40.0 | 3.5 | 10 |
| <img src="docs/media/units/helios_corsair.png" width="44"> | **Corsair Frigate** | Ship | 900 | 320 | Ship | Flak → Air/Sea/Ground | 35.0 | 9.0 | 7 |
| <img src="docs/media/units/helios_trident.png" width="44"> | **Trident Destroyer** | Ship | 2,200 | 1,000 | Ship | Cannon → Ground/Sea | 30.0 | 17.0 | 4.5 |
| <img src="docs/media/units/helios_seawolf.png" width="44"> | **Seawolf Submarine** | Submarine | 1,400 | 450 | Ship | Torpedo → Sea | 42.5 | 11.0 | 5.5 |

| | Structure | Cost | HP | Power | Unlocks / role |
|---|---|--:|--:|--:|---|
| <img src="docs/media/units/helios_hq.png" width="44"> | **Command Nexus** | 0 | 3,000 | +30 | builds structure |
| <img src="docs/media/units/helios_power.png" width="44"> | **Fusion Reactor** | 600 | 900 | +100 |  |
| <img src="docs/media/units/helios_refinery.png" width="44"> | **Oil Refinery** | 1,800 | 1,500 | -20 | needs Fusion Reactor; tankers unload here |
| <img src="docs/media/units/helios_derrick.png" width="44"> | **Oil Derrick** | 600 | 500 | -5 | pumps 8 oil/s |
| <img src="docs/media/units/helios_barracks.png" width="44"> | **Training Center** | 500 | 1,000 | -15 | builds infantry; needs Fusion Reactor |
| <img src="docs/media/units/helios_factory.png" width="44"> | **Vehicle Foundry** | 1,800 | 1,800 | -30 | builds vehicle; needs Oil Refinery |
| <img src="docs/media/units/helios_airfield.png" width="44"> | **Airbase** | 1,600 | 1,400 | -30 | builds aircraft; needs Vehicle Foundry |
| <img src="docs/media/units/helios_shipyard.png" width="44"> | **Naval Yard** | 1,500 | 1,600 | -25 | builds ship; needs Vehicle Foundry |
| <img src="docs/media/units/helios_turret.png" width="44"> | **C-RAM Point Defense** | 800 | 1,100 | -15 | needs Training Center; cannon defence, range 11.0 |

</details>

<details>
<summary><b>Ferrum Legion</b> — Heavy armour, cheap power and brute force. Slow but hard to stop.</summary>

| | Unit | Type | Cost | HP | Armor | Weapon | DPS | Range | Speed |
|---|---|---|--:|--:|---|---|--:|--:|--:|
| <img src="docs/media/units/ferrum_conscript.png" width="44"> | **Conscript** | Infantry | 120 | 65 | Infantry | Bullet → Ground/Sea | 15.6 | 6.0 | 2.6 |
| <img src="docs/media/units/ferrum_grenadier.png" width="44"> | **Grenadier** | Infantry | 250 | 80 | Infantry | Rocket → Ground/Sea | 18.8 | 7.0 | 2.4 |
| <img src="docs/media/units/ferrum_hauler.png" width="44"> | **Crude Hauler** | Vehicle | 1,100 | 700 | Heavy | — | — | — | 4.2 |
| <img src="docs/media/units/ferrum_boar.png" width="44"> | **Boar Assault Carrier** | Vehicle | 550 | 300 | Light | Cannon → Ground/Sea | 18.8 | 8.0 | 5.6 |
| <img src="docs/media/units/ferrum_mammoth.png" width="44"> | **Mammoth Tank** | Vehicle | 1,250 | 600 | Heavy | Cannon → Ground/Sea | 26.8 | 9.0 | 3.6 |
| <img src="docs/media/units/ferrum_raam.png" width="44"> | **Ram Assault Tank** | Vehicle | 1,500 | 750 | Heavy | Cannon → Ground/Sea | 29.7 | 10.0 | 3.2 |
| <img src="docs/media/units/ferrum_flaktrack.png" width="44"> | **Flak Track** | Vehicle | 650 | 280 | Light | Flak → Air | 36.0 | 10.0 | 4.8 |
| <img src="docs/media/units/ferrum_vulture.png" width="44"> | **Vulture Interceptor** | Aircraft | 1,200 | 200 | Aircraft | Bullet → Air/Ground/Sea | 46.7 | 8.0 | 13 |
| <img src="docs/media/units/ferrum_condor.png" width="44"> | **Condor Heavy Bomber** | Aircraft | 1,900 | 380 | Aircraft | Bomb → Ground/Sea | 40.0 | 3.5 | 9 |
| <img src="docs/media/units/ferrum_barracuda.png" width="44"> | **Barracuda Frigate** | Ship | 800 | 360 | Ship | Flak → Air/Sea/Ground | 35.6 | 9.0 | 6.5 |
| <img src="docs/media/units/ferrum_leviathan.png" width="44"> | **Leviathan Battleship** | Ship | 2,800 | 1,200 | Ship | Cannon → Ground/Sea | 32.5 | 17.0 | 3.8 |
| <img src="docs/media/units/ferrum_shark.png" width="44"> | **Shark Submarine** | Submarine | 1,500 | 520 | Ship | Torpedo → Sea | 40.0 | 11.0 | 4.8 |

| | Structure | Cost | HP | Power | Unlocks / role |
|---|---|--:|--:|--:|---|
| <img src="docs/media/units/ferrum_hq.png" width="44"> | **Iron Citadel** | 0 | 3,400 | +30 | builds structure |
| <img src="docs/media/units/ferrum_power.png" width="44"> | **Diesel Power Station** | 600 | 1,000 | +80 |  |
| <img src="docs/media/units/ferrum_refinery.png" width="44"> | **Crude Refinery** | 1,700 | 1,700 | -20 | needs Diesel Power Station; tankers unload here |
| <img src="docs/media/units/ferrum_derrick.png" width="44"> | **Oil Pump** | 550 | 600 | -5 | pumps 8 oil/s |
| <img src="docs/media/units/ferrum_barracks.png" width="44"> | **Barracks** | 450 | 1,100 | -15 | builds infantry; needs Diesel Power Station |
| <img src="docs/media/units/ferrum_factory.png" width="44"> | **Heavy Works** | 1,800 | 2,000 | -30 | builds vehicle; needs Crude Refinery |
| <img src="docs/media/units/ferrum_airfield.png" width="44"> | **Airstrip** | 1,600 | 1,500 | -30 | builds aircraft; needs Heavy Works |
| <img src="docs/media/units/ferrum_shipyard.png" width="44"> | **Dockyard** | 1,500 | 1,700 | -25 | builds ship; needs Heavy Works |
| <img src="docs/media/units/ferrum_turret.png" width="44"> | **Bastion Gun** | 850 | 1,300 | -15 | needs Barracks; cannon defence, range 11.0 |

</details>

<details>
<summary><b>Sable Front</b> — Guerrillas: cheap, fast and everywhere. Salvage the enemy's wrecks to pay for the war.</summary>

Guerrilla traits: **salvage** (every enemy unit they destroy pays 20% of its cost back in oil), cheap and quick to build, the fastest vehicles in the war, and **bomb boats** that ram a ship and go down with it.

| | Unit | Type | Cost | HP | Armor | Weapon | DPS | Range | Speed |
|---|---|---|--:|--:|---|---|--:|--:|--:|
| <img src="docs/media/units/sable_militia.png" width="44"> | **Militia** | Infantry | 100 | 60 | Infantry | Bullet → Ground/Sea | 15.6 | 6.0 | 2.8 |
| <img src="docs/media/units/sable_rpg.png" width="44"> | **RPG Trooper** | Infantry | 220 | 70 | Infantry | Rocket → Ground/Sea | 18.8 | 7.0 | 2.6 |
| <img src="docs/media/units/sable_hauler.png" width="44"> | **Scrap Hauler** | Vehicle | 1,000 | 550 | Heavy | — | — | — | 4.6 |
| <img src="docs/media/units/sable_technical.png" width="44"> | **Technical** | Vehicle | 400 | 200 | Light | Bullet → Ground/Sea | 36.0 | 7.0 | 7.6 |
| <img src="docs/media/units/sable_scorpion.png" width="44"> | **Scorpion Tank** | Vehicle | 700 | 380 | Heavy | Cannon → Ground/Sea | 21.2 | 8.0 | 5 |
| <img src="docs/media/units/sable_quad.png" width="44"> | **Quad Cannon** | Vehicle | 550 | 230 | Light | Flak → Air/Ground | 43.3 | 9.0 | 5.4 |
| <img src="docs/media/units/sable_rocketbuggy.png" width="44"> | **Rocket Buggy** | Vehicle | 750 | 160 | Light | Rocket → Ground | 12.0 | 14.0 | 7 |
| <img src="docs/media/units/sable_mig.png" width="44"> | **Old MiG** | Aircraft | 1,000 | 160 | Aircraft | Bullet → Air/Ground/Sea | 37.1 | 8.0 | 12.5 |
| <img src="docs/media/units/sable_duster.png" width="44"> | **Crop Duster** | Aircraft | 1,500 | 260 | Aircraft | Bomb → Ground/Sea | 32.9 | 3.5 | 9 |
| <img src="docs/media/units/sable_bombboat.png" width="44"> | **Bomb Boat** | Ship | 450 | 150 | Ship | Bomb → Sea/Ground · suicide | 520.0 | 1.4 | 9.5 |
| <img src="docs/media/units/sable_freighter.png" width="44"> | **Armed Freighter** | Ship | 1,800 | 900 | Ship | Rocket → Ground/Sea | 21.9 | 15.0 | 4 |
| <img src="docs/media/units/sable_midget.png" width="44"> | **Midget Sub** | Submarine | 900 | 300 | Ship | Torpedo → Sea | 34.3 | 8.5 | 6 |

| | Structure | Cost | HP | Power | Unlocks / role |
|---|---|--:|--:|--:|---|
| <img src="docs/media/units/sable_hq.png" width="44"> | **Command Bunker** | 0 | 2,800 | +30 | builds structure |
| <img src="docs/media/units/sable_power.png" width="44"> | **Diesel Generator** | 350 | 700 | +70 |  |
| <img src="docs/media/units/sable_refinery.png" width="44"> | **Scrap Refinery** | 1,500 | 1,300 | -15 | needs Diesel Generator; haulers unload here |
| <img src="docs/media/units/sable_derrick.png" width="44"> | **Oil Rig** | 500 | 450 | -5 | pumps 8 oil/s |
| <img src="docs/media/units/sable_barracks.png" width="44"> | **Militia Camp** | 400 | 900 | -10 | builds infantry; needs Diesel Generator |
| <img src="docs/media/units/sable_factory.png" width="44"> | **Arms Workshop** | 1,400 | 1,600 | -20 | builds vehicle; needs Scrap Refinery |
| <img src="docs/media/units/sable_airfield.png" width="44"> | **Dirt Airstrip** | 1,400 | 1,200 | -20 | builds aircraft; needs Arms Workshop |
| <img src="docs/media/units/sable_shipyard.png" width="44"> | **Smuggler Dock** | 1,200 | 1,400 | -15 | builds ship; needs Arms Workshop |
| <img src="docs/media/units/sable_turret.png" width="44"> | **Rocket Nest** | 700 | 1,000 | -10 | needs Militia Camp; rocket defence, range 9.5 |

</details>


> 🧊 **Rotate them in 3D:** GitHub shows these as interactive models: [Paladin MBT](docs/models/paladin-m1a2.stl) · [Leviathan cruiser](docs/models/leviathan-kirov.stl).

<details>
<summary><b>Armour matrix</b> (damage multiplier by weapon type)</summary>

| Armour \ Weapon | Bullet | Cannon | Rocket | Flak | Bomb |
|---|:-:|:-:|:-:|:-:|:-:|
| Infantry | **1.0** | 0.5 | 0.35 | 0.6 | **1.0** |
| Light | 0.6 | **1.0** | **1.2** | 0.5 | **1.0** |
| Heavy | 0.15 | **1.0** | **1.4** | 0.2 | **1.0** |
| Aircraft | 0.8 | ✕ | **1.0** | **1.6** | ✕ |
| Ship | 0.25 | **1.0** | **1.1** | 0.3 | **1.2** |
| Structure | 0.1 | 0.8 | 0.9 | 0.1 | **1.6** |

Side hits on vehicles and ships ×1.25, rear hits ×1.6 (`armorFacing`).
</details>

## 🚀 Getting started

1. Install the **.NET 8 SDK** and **Godot 4.7 .NET** (the download labelled *.NET*).
2. In Godot: **Import** → `project.godot` → **Build** (hammer icon) → **F5**. The game opens fullscreen; **F11** switches to a window.
3. On **Linux** it's the same: Godot 4.7 .NET for Linux plus the .NET 8 SDK (`sudo apt install dotnet-sdk-8.0` on Ubuntu).
4. If the first build can't find `Godot.NET.Sdk`, add Godot's bundled packages as a NuGet source once:
   ```
   dotnet nuget add source "<your Godot folder>\GodotSharp\Tools\nupkgs" -n GodotOffline
   ```

5. Ground textures or the sky missing (flat-coloured ground)? On Windows run `powershell -ExecutionPolicy Bypass -File .\get-assets.ps1` in the project folder. It downloads every texture listed in `data/terrain_textures.json` from Poly Haven and skips what's already there.

> [!TIP]
> Keep the project folder out of OneDrive or Dropbox: Godot and the compiler rewrite thousands of files in `.godot/`, `bin/` and `obj/`, and syncing them causes "file in use" build errors.

### Controls

| Action | Input |
|---|---|
| Select | Left-click, or drag a box (Shift adds); double-click selects all of a type on screen |
| Move / attack | Right-click the ground / an enemy |
| Attack-move | **A**, then click (Shift: add a waypoint) |
| Waypoints | Shift + right-click |
| Guard or escort | **G**, then click an area or a friendly unit |
| Force fire | **F** then click, or Ctrl + right-click (units or ground) |
| Stop · Scatter | **S** · **X** |
| Garrison · Evacuate | Infantry → right-click a town building · **U** (or click the building to select who's inside) |
| Stances | **Alt+1** Aggressive · **Alt+2** Guard · **Alt+3** Hold Ground · **Alt+4** Hold Fire |
| Groups | **Ctrl+1–9** to assign, **1–9** to recall (twice to centre the camera) |
| Latest alert | **Space** (again for older ones; with no recent alert it centres on the selection) |
| Harvest · Rally point | Tankers → right-click an oil field · factory → right-click the map |
| Camera | Screen edges, arrow keys, middle-drag, minimap; wheel zoom; **Q/E** rotate; **Home** reset |
| Menu | **Esc** |
| Fullscreen | **F11** or **Alt+Enter** (window ↔ fullscreen); mode in Settings → Video |

<details>
<summary><b>How to play</b></summary>

**Building:** open **Structures**, click a building, and when it shows **READY** click it again and place it: green fits, red doesn't. Buildings go near your base, except **derricks** (on gold oil-well markers anywhere) and **shipyards** (touching the sea).

**Units:** Infantry, Vehicles, Aircraft and Navy tabs; each needs its production building. Shift-click queues 5; right-click cancels one.

**Economy:** oil pays for everything. Derricks pump it steadily; tankers carry it from the black oil fields to a refinery (each refinery comes with one free tanker). Every building except power plants uses power; low power halves production speed.

**Winning:** destroy all of the enemy's buildings and armed units, or complete the mission objective.
</details>

## 🏛 Architecture

The game is split into a **pure C# simulation**, which knows nothing about Godot and is tested headless, and a **Godot presentation** layer that only reads the simulation and sends it commands. The same command path serves the player, the AI, saved games and replays.

```mermaid
flowchart LR
    subgraph Input
        P[🖱 Player<br/>SelectionController · CommandBar]
        AI[🤖 BaseAi]
        RP[🎬 Replay file]
    end
    subgraph Sim["scripts/Sim · pure C#, deterministic, 20 ticks/s"]
        CMD[[Commands]]
        W[(World)]
        EV[[SimEvents<br/>Shot · Death · Promoted · Attacked …]]
        CMD --> W --> EV
    end
    subgraph View["scripts/Presentation + UI · Godot"]
        EVW[EntityView<br/>interpolated models]
        FX[Effects · Battlefield<br/>explosions, collapse, rubble]
        HUD[HUD · Minimap · chevrons]
        ANN[📻 Announcer]
    end
    DATA[/data/rules.json<br/>data/maps/*.json/] --> W
    P --> CMD
    AI --> CMD
    RP --> CMD
    W -. state .-> EVW
    EV --> FX
    EV --> HUD
    EV --> ANN
```

<details>
<summary><b>One simulation tick</b></summary>

```mermaid
flowchart LR
    A[Snapshot<br/>positions] --> B[Commands] --> C[Economy<br/>oil · power · production] --> D[Targeting] --> E[Harvesting] --> F[Movement<br/>flow fields] --> G[Collisions] --> H[Combat<br/>damage · XP] --> I[Veterans<br/>self-repair] --> J[Remove dead] --> K[Defeat check]
```
</details>

<details>
<summary><b>Project layout</b></summary>

```
data/rules.json              every gameplay number: factions, units, buildings, weapons, armour, veterancy
data/maps/*.json             battlefields (coast, hills, town, oil wells and fields, bases)
data/campaign.json           the five missions
assets/models/               CC BY 4.0 models, each with a license.txt
assets/audio/voice/en|el/    announcer lines
scripts/Sim/                 game logic, pure C#: World (tick, movement, combat, economy), Terrain,
                             NavGrid + FlowField pathfinding, BaseAi, SaveGame (saves and replays)
scripts/Presentation/        3D view: GameRoot, EntityView, Effects, Battlefield, RtsCamera, Announcer, HUD
scripts/UI/                  menus, command bar, minimap, replay bar, replays list, settings
tests/SimTests/              headless tests, including full AI-vs-AI wars and replay playback
docs/                        this README's media and the field manual website (GitHub Pages)
```
</details>

**Balancing** is data only: edit [`data/rules.json`](data/rules.json) and restart. **Models** are swapped the same way: point an entity's `glb` at a `.glb`/`.gltf` file, with `glbYaw`, `glbScale` and `glbSink` to fit it.

## 🧪 Tests

```bash
dotnet run --project tests/SimTests -c Release                     # 25 test groups incl. 4 full AI wars, map access, crossings, high ground and cover, submarines, veterancy, replays and garrisons
godot --headless --path . res://scenes/Main.tscn -- --autotest     # a full AI-vs-AI war inside Godot
```

<details>
<summary><b>Dev options for screenshots and trailers</b> (after <code>--</code>)</summary>

| Option | What it does |
|---|---|
| `--screenshot=PATH` `--shot-frame=N` | Save a screenshot after N frames and quit |
| `--fast-forward=SECONDS` | Skip ahead (both sides played by the AI) |
| `--director` `--cinematic` | Camera follows the fighting and stages a collapse; hide the command bar. Pair with Godot's `--write-movie clip.avi --fixed-fps 30` |
| `--replay=FILE` `--replay-at=SECONDS` | Watch a replay file from a given moment |
| `--record-replay=FILE` | Save what was fast-forwarded as a replay |
| `--damage=0.2` `--promote=3` `--destroy=factory` | Set building health, hand out ranks, blow up a building |
| `--alert-at=X,Y` | Show alert pings on the minimap |
| `--export-icons=DIR` | Save every unit and building portrait as PNG (used by the field manual) |
| `--select=army\|factory\|hq` `--tab=Vehicle` `--focus=X,Y` `--ghost=ID` `--pause` `--quality=0-3` | Set up the shot |
| `--fullscreen` `--windowed` | Display mode for this run only |
| `--map=NAME` `--view=DISTANCE,YAW,PITCH` | Pick the map (file name in `data/maps`) and the camera angle |
| `--stage=tanks\|naval\|build\|waterfall` | Staged scenes for the animation clips (record with `--write-movie`) |
</details>

## 📦 Making a release

1. Install the Godot 4.7.2 .NET export templates once (Editor → Manage Export Templates).
2. Run `./build-release.ps1` (add `-Godot "C:\path\to\Godot_v4.7.2-stable_mono_win64.exe"` if Godot isn't on PATH).
3. For Linux, run `./build-release.ps1 -Platform Linux` (from Windows, or with `pwsh` on Linux).
4. Upload `build/optiWaR-v0.11.0-windows.zip` and `build/optiWaR-v0.11.0-linux.zip` to a GitHub Release.

The field manual is a single page in `docs/`. Turn it on in **Settings → Pages → Deploy from a branch → `/docs`**. After changing `rules.json`, run `./update-field-manual.ps1` to refresh it.

## ⚠️ Known limits

- In computer-vs-computer games **Ferrum usually wins**: its bombers and battleships wreck Helios's derricks early.
- The AI is scripted (build order, waves, base defence); it doesn't scout or adapt.
- No fog of war yet.
- Some models are one merged mesh, so their turret doesn't turn (M1A2, T-90AM, T-80U, BTR-80, Patriot, C-RAM) and the Apache's and Tu-95's rotors don't spin.
- The simulation uses `float` maths: deterministic on one machine (saves and replays), but online play will need fixed-point maths.

## 🙏 Creator and credits

**optiWaR is created by George Georgakakos** (Γιώργος Γεωργακάκος): game design, code, data, effects and the announcer.

Third-party assets keep their own licences, listed in [`THIRD_PARTY_NOTICES.md`](THIRD_PARTY_NOTICES.md): 3D models by the Sketchfab artists in [`data/credits.txt`](data/credits.txt) (CC BY 4.0), photo textures and sky from [Poly Haven](https://polyhaven.com) (CC0), town textures from Quaternius (CC0), and the fonts Rajdhani and Fira Sans Condensed (SIL Open Font License).

## 📄 License

The optiWaR code and content are released under the [MIT License](LICENSE), © 2026 George Georgakakos.

<div align="center"><sub>© 2026 George Georgakakos · optiWaR</sub></div>
