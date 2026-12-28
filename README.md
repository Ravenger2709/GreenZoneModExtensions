# GreenZoneModExtensions — Companion Plugin for **ArmTurned**

![ArmTurned](docs/media/cover_preview.jpg)

A modular, **zero-Harmony, zero-reflection** **RocketMod** plugin for **Unturned** that unlocks multi-weapon vehicle turrets, SAM/ATGM guidance, aircraft IR flares & RWR/SPO-15 warnings, indirect-fire 120mm mortar artillery, shell-type armor ballistics, underbarrel grenade launchers (UBGL), and retractable roof hatches — while keeping the mod **100% playable standalone** without the plugin installed.

> **Companion Steam Workshop Mod:** [**ArmTurned**](https://steamcommunity.com/sharedfiles/filedetails/?id=3857648737) (Workshop ID `3857648737`, formerly *GreenZone: Combined Arms*) — **53 military vehicles** (21 NATO & 32 Soviet/Russian cars, tactical trucks, technicals, wheeled APCs, tracked IFVs/SPAAGs, main battle tanks, and attack/utility helicopters) + **4 infantry weapons** (`M16A3+M203`, `AK-74+GP-25`, `FIM-92 Stinger`, `9K38 Igla`).

---

## Gameplay Previews

| 120mm Mortar Artillery Strike (`Stryker M1129 MC`) | Aircraft IR Flares Salvo (`Space`) |
| :---: | :---: |
| ![120mm Mortar Artillery Strike](docs/media/mortar_artillery_strike.gif) | ![UH-1H Huey IR Flares Salvo](docs/media/huey_flares_salvo.gif) |

| FIM-92 Stinger MANPADS Helicopter Intercept | AK-74 + GP-25 Koster UBGL (`V`) |
| :---: | :---: |
| ![FIM-92 Stinger Helicopter Intercept](docs/media/stinger_heli_intercept.gif) | ![AK-74 GP-25 Koster](docs/media/ak74_gp25_1pp.gif) |

---

## Key Modules & Mechanics

### 1. `VehicleMultiWeapon` (`V` key) & Smoke Salvos
- Cycle coaxial machine guns, autocannons, tank cannons, gun-launched ATGMs, SAM pods, rocket pods, and 6-tube smoke dispensers (`902V/902B Tucha`, `M257`) on **29 pre-configured vehicle turret profiles** using Unturned's firemode key (**`V`**).
- Preserves independent magazine, ammo count, and attachments per weapon slot; persists secondary ammo across restarts and exposes `GreenZoneVehicleState.Contracts.dll` (`IVehicleStateExtension`) for compatible garage plugins.
- **Included NATO profiles:** `M1A2 Abrams` (`19002`), `M2A3 Bradley` (`19001`), `M6 Linebacker` (`47730`), `LAV-25` (`5802`), `LAV-AD` (`47729`), `Stryker M1126 ICV` (`5621`), `Stryker M1128 MGS` (`33023`), `M1117 ASV` (`33043`), `HMMWV Avenger` (`47736`), `AH-1Z Viper` (`12006`), `AH-64D Apache` (`47740`).
- **Included RU / Soviet profiles:** `T-90` (`18995`), `T-72` (`47716`), `T-55` (`47715`), `T-34-85` (`47717`), `BMP-3` (`18994`), `BMP-2` (`24725`), `BMP-2D` (`24726`), `BMD-3K` (`24724`), `2K22 Tunguska` (`47727`), `BTR-90` (`403`), `BTR-60PB` (`402`), `BRDM-2` (`4401`), `Vodnik BPPU` (`401`), `Vodnik KPVT` (`47714`), `Mi-24P Hind` (`12003`), `Mi-24V Hind` (`12004`).

### 2. `GuidedOrdnance` (SAM / ATGM / RWR / IR Flares `Space`)
- **RMB ADS Target Acquisition:** Hold/toggle RMB across all guided weapon classes — `6.0s` lock for handheld MANPADS (`FIM-92 Stinger 49681`, `9K38 Igla 49680`) and pintle `UAZ-452 Igla` (`49440`), `2.0s` lock for vehicle radar/FLIR FCS (`2K22 Tunguska 9M311`, `Avenger/LAV-AD/Linebacker Stinger`, `AH-1Z AIM-9M Sidewinder`, `BGM-71 TOW-2`, `AGM-114K Hellfire`, `9M114 Shturm-V`, `9M113 Konkurs`, `9M117M1 Bastion`, `9M119M Refleks`).
- **Always-On ATGM SACLOS Beam-Riding:** Fire any ATGM without a lock to guide it continuously along your live crosshair ray, or complete an RMB lock for active homing.
- **Digital FCS HUD & Audio-Only Seekers:** Closing-brackets HUD (`53095`) + laser rangefinder (LRF) on digital FCS sights; authentic US (`53080/53081`) and RU (`53082/53083`) IR seeker growl and lock tones.
- **Aircraft IR Flares (`Space`, pilot Seat 0, 20s cooldown) & Cockpit RWR / SPO-15:** Works across all ArmTurned and vanilla helicopters/planes; deploys visual magnesium flares (`53096/53097`), breaks locks, decoys incoming SAMs, and plays faction-authentic US RWR (`53084/53085`) and RU SPO-15 (`53087/53088`) warnings plus low-HP Master Caution (`53089`).
- **Modern Armor LWR & Smoke Obscuration:** Modern armored vehicles alert crew to ATGM illumination; deploying `3D6 Tucha` or `M257` smoke severs both SAM and ATGM tracking.

### 3. `MortarArtillery` (Arma-Style 120mm Indirect Fire)
- Powers the **Stryker M1129 MC** (`47728`, Seat 2, `M121 120mm Mortar 49703` with `120mm M934A1 HE Mortar Crate 49567`) beyond Unturned's 500m direct-fire cap up to **1,000m+**.
- **Native `M` Map Integration:** Automatically grants a guarded temporary GPS (`1176`) while seated if the gunner has no map item; set a standard RMB map marker on the `M` map to see live range, azimuth, ammo, and ETA in a compact EN/RU right-side HUD (`53095`), then fire with **LMB** or `/mortar fire` (or open the 24×24 grid fire-control computer via `/mortar ui` `53098`).
- Full ballistic arc audio & effects: 120mm launch blast (`53012`), incoming shell whistle (`53086`), and high-angle HE impact (`53032`).

### 4. `VehicleBallistics` (Shell Multipliers & Crew Spall Shielding)
- Generalized, zero-hardcoded-ID shell classification against vehicles: **AP/APDS/APFSDS (`1.20×`)**, **HEAT/ATGM/RPG (`1.00×`)**, **HE/HEI/Mortar (`0.80×`)**, **SAM vs Aircraft (`1.20×`)**, **SAM vs Ground Armor (`0.80×`)**.
- **Armored Crew Explosion Protection:** Shields interior crew of enclosed armored vehicles (`BRDM`, `BTR`, `Stryker`, `LAV`, `M1117`, `MT-LB`, `BMP/BMD/Bradley`, `Shilka/Tunguska`, MBTs, attack helicopters) from exterior splash (`0%` damage at `>= 20%` hull HP, `15%` spall leak below `20%` HP with bleeding/fracture chance) while leaving glass-window cars, open-top technicals, and exposed roof/door seats realistically vulnerable.

### 5. `UnderbarrelLauncher` (`V` key)
- Toggle rifle ↔ 40mm underbarrel grenade launcher mode with zero item loss, attachment/ammo preservation, and atomic crash-recovery journaling:
  - **M16A3 + M203** (`49600` ↔ `49601`, 40×46mm M406 HE `49602`, 5.56 STANAG `13303`)
  - **AK-74 + GP-25 Koster** (`49610` ↔ `49611`, 40mm VOG-25 HE `49612`, 5.45 AK-74 Mag `13310`)

### 6. `RetractableTurretHatch` (`Left Ctrl` / Sirens)
- Coordinates roof hatch / mortar door state (`sirensOn`) with gunner seat access on **Armored SUV (M134D)** (`47712`, Seat 4) and **Stryker M1129 MC** (`47728`, Seat 2).
- Blocks entering or swapping into the turret/mortar seat while the hatch is closed, and safely relocates the gunner to a cabin seat (or re-opens the hatch if the cabin is full) on retract.

### 7. `VehicleRaidProtection`, `ExplosionZombieAlert` & `SyntheticPlayerGuard`
- **`VehicleRaidProtection`:** Restricts base raiding on structures and non-vulnerable barricades (Metal Doors, Vaults, Lockers, Safes) strictly to configured vehicle engine types (default `["PLANE"]`), while allowing ground vehicles to destroy vulnerable field cover.
- **`ExplosionZombieAlert`:** Alerts nearby zombies around artillery, missile, and heavy vehicle detonations.
- **`SyntheticPlayerGuard`:** Automatically excludes server-simulated PvE AI bots (anonymous `k_EAccountTypeAnonUser` SteamIDs or loopback port-0 transports) across all modules with zero persistence pollution.

---

## ArmTurned Fleet & Weapons Catalog (53 Vehicles + 4 Infantry Weapons)

### 1. Armored Cars & Trucks (19)
![Armored Cars & Trucks](docs/media/01_cars.jpg)

| Faction | Vehicle | ID | Primary Armament / Role |
| :--- | :--- | ---: | :--- |
| NATO | HMMWV CROWS | `33013` | Remote M2HB .50 Cal CROWS |
| NATO | HMMWV TOW | `47735` | BGM-71 TOW-2 Guided ATGM (M41 ITAS) |
| NATO | HMMWV Avenger | `47736` | FIM-92 Stinger SAM ↔ M3P .50 Cal (`V`) |
| NATO | M-ATV | `33017` | MRAP with Remote M2HB .50 Cal CROWS |
| NATO | Armored SUV | `47712` | Retractable Roof M134D 7.62mm Minigun (`Left Ctrl`) |
| NATO | FMTV M1078 | `33050` | Armored 4×4 Tactical Truck with Roof M249 SAW (`31001`) |
| NATO | M949 Covered | `33049` | 6×6 5-Ton Covered Troop & Cargo Truck (10 Seats) |
| RU / Soviet | GAZ Tigr Kord | `18998` | 12.7mm Kord HMG |
| RU / Soviet | GAZ Tigr AGS-30 | `47731` | 30mm AGS-30 Automatic Grenade Launcher |
| RU / Soviet | Vodnik BPPU | `401` | 30mm 2A42 ↔ 7.62mm Coax PKT (`V`) |
| RU / Soviet | Vodnik | `47710` | Armored Transport (PKM + 30mm AGS-17) |
| RU / Soviet | Vodnik Medevac | `47711` | Armored Field Ambulance (Unarmed) |
| RU / Soviet | Vodnik KPVT | `47714` | 14.5mm KPVT ↔ 7.62mm Coax PKT (`V`) |
| RU / Soviet | UAZ-469 AGS-30 | `47722` | 30mm AGS-30 Technical |
| RU / Soviet | UAZ-469 DShKM | `47723` | 12.7mm DShKM Technical |
| RU / Soviet | UAZ-452 | `47725` | Dzhigit Twin 9M39 Igla AA Pod |
| RU / Soviet | VAZ-2106 | `47721` | Militia Technical with 12.7mm DShKM |
| RU / Soviet | Ural Sidecar | `47724` | Motorcycle with 12.7mm Kord Sidecar HMG |
| RU / Soviet | Datsun Pickup | `47726` | Technical with 7.62mm PKM Bed Mount |

### 2. Wheeled APCs & Recon (11)
![Wheeled APCs & Recon](docs/media/02_apc.jpg)

| Faction | Vehicle | ID | Primary Armament / Role |
| :--- | :--- | ---: | :--- |
| NATO | Stryker M1126 ICV | `5621` | M2HB .50 Cal ↔ M257 Smoke (`V`), Troop Carrier |
| NATO | Stryker M1128 MGS | `33023` | 105mm M68A2 Gun + Commander M2HB ↔ M257 Smoke (`V`) |
| NATO | Stryker M1129 MC | `47728` | M2HB .50 Cal + 120mm M121 Indirect-Fire Mortar (`Left Ctrl`) |
| NATO | LAV-25 | `5802` | 25mm M242 ↔ Coax M240C ↔ M257 Smoke (`V`) + Pintle M240 |
| NATO | LAV-AD | `47729` | 25mm GAU-12/U Equalizer ↔ FIM-92 Stinger SAM (`V`) + M257 |
| NATO | M1117 ASV | `33043` | 40mm Mk 19 AGL ↔ Coax M2HB .50 Cal (`V`) |
| RU / Soviet | BTR-90 | `403` | 30mm 2A42 ↔ PKT ↔ AG-17 ↔ 9M113 Konkurs (`V`) + 902V Tucha |
| RU / Soviet | BTR-60PB | `402` | 14.5mm KPVT ↔ 7.62mm Coax PKT (`V`) |
| RU / Soviet | BRDM-2 | `4401` | 14.5mm KPVT ↔ 7.62mm Coax PKT (`V`) |
| RU / Soviet | BRDM-2 KShM | `4400` | Command Recon Vehicle with Pintle PKM |
| RU / Soviet | BRDM-2 Konkurs | `47713` | 9P148 Tank Destroyer (5-Tube 9M113 Konkurs ATGM) |

### 3. Tracked IFVs, SPAAGs & Utility (11)
![Tracked IFVs & SPAAGs](docs/media/03_tracked.jpg)

| Faction | Vehicle | ID | Primary Armament / Role |
| :--- | :--- | ---: | :--- |
| NATO | M2A3 Bradley | `19001` | 25mm M242 ↔ Coax M240C ↔ BGM-71 TOW-2 (`V`) + M257 Smoke |
| NATO | M6 Linebacker | `47730` | 25mm M242 ↔ Coax M240C ↔ FIM-92 Stinger SAM (`V`) |
| RU / Soviet | BMP-3 | `18994` | 100mm 2A70 ↔ 30mm 2A72 ↔ 9M117M1 Bastion ↔ PKT (`V`) + Tucha + 2× Bow PKT |
| RU / Soviet | BMP-2 | `24725` | 30mm 2A42 ↔ 9M113 Konkurs ↔ PKT ↔ 902B Tucha (`V`) |
| RU / Soviet | BMP-2D | `24726` | Up-Armored BMP-2 (2A42 ↔ Konkurs ↔ PKT ↔ Tucha `V`) |
| RU / Soviet | BMD-3K | `24724` | Airborne IFV (2A42 ↔ Konkurs ↔ PKT ↔ Tucha `V`) |
| RU / Soviet | 2K22 Tunguska | `47727` | Dual 30mm 2A38M AA ↔ 9M311 SAM (`V`) |
| RU / Soviet | ZSU-23-4 Shilka | `23021` | Quad 23mm AZP-23 Anti-Aircraft Autocannon |
| RU / Soviet | MT-LB | `47718` | Tracked APC with 7.62mm Bow PKT |
| RU / Soviet | MT-LB ZU-23 | `47719` | Twin 23mm ZU-23-2 AA Mount + Bow PKT |
| RU / Soviet | MT-LB Ambulance | `47720` | Armored Tracked Medevac (Unarmed) |

### 4. Main Battle & Medium Tanks (5)
![Main Battle Tanks](docs/media/04_tanks.jpg)

| Faction | Vehicle | ID | Primary Armament / Role |
| :--- | :--- | ---: | :--- |
| NATO | M1A2 Abrams | `19002` | 120mm M256 Smoothbore + Cmdr M2HB ↔ M257 Smoke (`V`) + Loader M240 |
| RU / Soviet | T-90 | `18995` | 125mm 2A46M-2 ↔ 9M119M Refleks ↔ PKT (`V`) + Cmdr Kord ↔ 902B Tucha (`V`) |
| RU / Soviet | T-72 | `47716` | 125mm 2A46M ↔ PKT (`V`) + Cmdr NSVT ↔ 902B Tucha (`V`) |
| RU / Soviet | T-55 | `47715` | 100mm D-10T2S ↔ PKT (`V`) + TPKU-2B Commander Cupola |
| RU / Soviet | T-34-85 | `47717` | 85mm ZiS-S-53 ↔ Coax DT (`V`) + Bow DT-29 MG |

### 6. Helicopters (7)
![Helicopters](docs/media/06_helicopters.jpg)

| Faction | Vehicle | ID | Primary Armament / Role |
| :--- | :--- | ---: | :--- |
| NATO | AH-64D Apache | `47740` | Pilot Hydra-70 + Gunner 30mm M230 ↔ AGM-114K Hellfire (`V`) + IR Flares |
| NATO | AH-1Z Viper | `12006` | Pilot Hydra-70 + Gunner 20mm M197 ↔ Hellfire ↔ AIM-9M Sidewinder (`V`) + IR Flares |
| NATO | UH-1Y Venom | `4406` | Pilot Hydra-70 + Dual Door M134D Miniguns + BRITE Star II FLIR + IR Flares |
| NATO | UH-1H Huey Gunship | `47737` | Pilot Hydra-70 + Dual Door M134D Miniguns + IR Flares |
| NATO | UH-1H Huey Utility | `11990` | Utility Transport + Dual Door M240D MGs + IR Flares |
| RU / Soviet | Mi-24P Hind | `12003` | Pilot 30mm GSh-30-2K ↔ 57mm S-5M Rockets (`V`) + Gunner 9M114 Shturm-V + IR Flares |
| RU / Soviet | Mi-24V Hind | `12004` | Pilot 80mm S-8KO Rockets + Gunner YakB-12.7 ↔ 9M114 Shturm-V (`V`) + IR Flares |

### 8. Infantry Weapons (4)
![Infantry Weapons](docs/media/08_weapons.jpg)

| Faction | Weapon | Item ID | Ammo / Magazine IDs | Notes |
| :--- | :--- | ---: | :--- | :--- |
| NATO | M16A3 + M203 | `49600` | `13303` (5.56 STANAG 30), `49602` (40×46mm M406 HE) | Press `V` to toggle M203 GL (`49601` internal) |
| RU / Soviet | AK-74 + GP-25 Koster | `49610` | `13310` (5.45 AK-74 Mag 30), `49612` (40mm VOG-25 HE) | Press `V` to toggle GP-25 GL (`49611` internal) |
| NATO | FIM-92 Stinger MANPADS | `49681` | `49683` (FIM-92 Launch Tube) | Hold RMB `6.0s` against aircraft; US IR seeker audio |
| RU / Soviet | 9K38 Igla MANPADS | `49680` | `49682` (9M39 Launch Tube) | Hold RMB `6.0s` against aircraft; RU IR seeker audio |

---

## Installation & Configuration

1. Download the latest release ZIP from [**Releases**](https://github.com/Ravenger2709/GreenZoneModExtensions/releases).
2. Copy `GreenZoneModExtensions.dll` to `Servers/<ServerName>/Rocket/Plugins/`.
3. Copy `GreenZoneVehicleState.Contracts.dll` to `Servers/<ServerName>/Rocket/Libraries/`.
4. Start the server once to generate `GreenZoneModExtensions.configuration.xml` and `Modules/*.json`.
5. **Recommended:** To activate SAM/ATGM guidance, aircraft IR flares/RWR, and the Stryker M1129 120mm mortar computer, set:
   ```xml
   <EnableGuidedOrdnance>true</EnableGuidedOrdnance>
   <EnableMortarArtillery>true</EnableMortarArtillery>
   ```
   and grant `greenzone.modextensions.keys` to your `default` group in `Permissions.config.xml`.

### Commands & Permissions

| Command | Alias | Permission | Description |
| :--- | :--- | :--- | :--- |
| `/gzmodext status` | `/modext status` | `greenzone.modextensions.reload` | Show loaded, disabled, and failed modules. |
| `/gzmodext reload` | `/modext reload` | `greenzone.modextensions.reload` | Hot-reload XML & module JSON configs without restarting. |
| `/gzkey` | `/mortarclose` | `greenzone.modextensions.keys` | Inspect or rebind hotkeys (`space`, `shift`, `e`, `q`, `x`, `z`, `plugin0..4`). |
| `/mortar` | `/arty` | `greenzone.modextensions.keys` | Mortar controls: `/mortar fire`, `/mortar status`, `/mortar ui`, `/mortar close`. |

---

## Building From Source

Requires **.NET 8 SDK** and references to an Unturned dedicated server's `Managed` and `Rocket.Unturned` folders:

```bash
dotnet build src/GreenZoneModExtensions/GreenZoneModExtensions.csproj -c Release \
  -p:UnturnedManagedDirectory=/path/to/Unturned/Unturned_Headless_Data/Managed \
  -p:UnturnedRocketDirectory=/path/to/Unturned/Modules/Rocket.Unturned
```

Run portable unit & contract tests (no Unturned installation required):
```bash
dotnet run --project tests/GreenZoneModExtensions.Tests/GreenZoneModExtensions.Tests.csproj -c Release
dotnet run --project tests/GreenZoneModExtensions.UnderbarrelTests/GreenZoneModExtensions.UnderbarrelTests.csproj -c Release
```

## License

MIT License — see [LICENSE](LICENSE).
