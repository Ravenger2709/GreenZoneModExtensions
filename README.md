# GreenZoneModExtensions

![GreenZone: Combined Arms](docs/media/cover_preview.jpg)

A modular, zero-Harmony **RocketMod** plugin for **Unturned** designed to unlock advanced multi-weapon vehicle turrets, multi-tube smoke salvos, retractable roof turret hatches, and underbarrel grenade launchers (UBGL) for modded content — while keeping mods **100% playable standalone** without the plugin installed.

> **Companion Steam Workshop Mod:** [**GreenZone: Combined Arms**](https://steamcommunity.com/sharedfiles/filedetails/?id=3857648737) (Workshop ID `3857648737`) — 17 military vehicles (T-90, T-72, T-55, T-34-85, BMP-3, BTR-90, BTR-60PB, BRDM-2 family, GAZ-39371 Vodnik family, Armored SUV M134D, Mi-24V/P Hind) + M16A3+M203 & AK-74+GP-25 UBGL rifles.
>
> **Try It Live (PvE AI bots server):** `178.168.208.14:43000`

---

## Key Features

### 1. Vehicle Multi-Weapon Switching (`V` key) & 902V / 902B Tucha Smoke Salvo
- Toggle coax machine guns, autocannons, tank cannons, gun-launched ATGMs, rocket pods, and smoke dispensers on any configured vehicle turret seat (`VehicleMultiWeapon` module).
- Each weapon keeps its own independent magazine, ammo count, and attachments seamlessly when switching back and forth.
- **Pre-configured out of the box for GreenZone: Combined Arms:**
  - **T-90 MBT** (`18995`) — Gunner: 125mm 2A46M-2 (`31016`) ↔ 9M119M Refleks GLATGM (`49429`) ↔ 7.62mm Coaxial PKT (`49430`); Commander: 12.7mm Kord 6P49 (`49431`) ↔ 902B Tucha 6-tube smoke (`49432`)
  - **T-72 MBT** (`47716`) — Gunner: 125mm 2A46M (`49426`) ↔ 7.62mm Coaxial PKT (`49427`); Commander: 12.7mm NSVT (`49428`) ↔ 902B Tucha 6-tube smoke (`49432`)
  - **T-55 MBT** (`47715`) — Gunner: 100mm D-10T2S (`49424`) ↔ 7.62mm Coaxial PKT (`49425`)
  - **T-34-85 Medium Tank** (`47717`) — Gunner: 85mm ZiS-S-53 (`49422`) ↔ 7.62mm Coaxial DT (`49423`)
  - **BTR-90 Rostok** (`403`) — Gunner 4-way cycle: 30mm 2A42 (`15455`) ↔ 7.62mm Coaxial PKT (`49417`) ↔ 30mm AG-17 (`49418`) ↔ 9M113 Konkurs ATGM (`49419`), plus Commander 902V Tucha (`24301`) smoke salvo
  - **BTR-60PB APC** (`402`) — 14.5mm KPVT (`12345`) ↔ 7.62mm Coaxial PKT (`49420`)
  - **GAZ-39371 Vodnik KPVT** (`47714`) — 14.5mm KPVT (`12345`) ↔ 7.62mm Coaxial PKT (`49420`)
  - **BMP-3 IFV** (`18994`) — Gunner 4-way cycle: 100mm 2A70 (`20501`) ↔ 30mm 2A72 (`49412`) ↔ 9M117M1 Bastion ATGM (`49413`) ↔ 7.62mm Coaxial PKT (`49414`), plus Commander 902V Tucha (`24301`) smoke salvo
  - **BRDM-2** (`4401`) — 14.5mm KPVT (`12345`) ↔ 7.62mm Coaxial PKT (`49410`)
  - **GAZ-39371 Vodnik BPPU** (`401`) — 30mm 2A42 (`15455`) ↔ 7.62mm Coaxial PKT (`49411`)
  - **Mi-24V Hind** (`12004`) — Gunner: 12.7mm YakB-12.7 (`55823`) ↔ 9M114 Shturm-V ATGM (`55834`)
  - **Mi-24P Hind** (`12003`) — Pilot: 30mm GSh-30-2K (`55830`) ↔ 57mm S-5M Rockets (`55832`)
- **Zero-Harmony, Official APIs only:** Uses native Unturned turret state & `SDG.Unturned` events — safe across game updates.
- **Garage Persistence Ready:** Ships `GreenZoneVehicleState.Contracts.dll` so compatible garage plugins automatically save and restore alternate weapon ammo/state when storing vehicles.

### 2. Underbarrel Grenade Launchers (`V` key)
- Toggle rifle ↔ 40mm UBGL mode (`UnderbarrelLauncher` module) with **zero item loss and anti-dupe protection**:
  - **M16A3 + M203** (`49600` ↔ `49601`, 40×46mm M406 HE `49602`)
  - **AK-74 + GP-25 Koster** (`49610` ↔ `49611`, 40mm VOG-25 HE `49612`)
- Preserves rifle magazine, barrel, tactical, grip, sight, and firemode state across every toggle.
- Atomic crash-recovery journal automatically reverts active GL mode on drop, storage move, death, disconnect, or server restart.

### 3. Retractable Roof Turret Hatch Guard (`Left Ctrl` / Sirens)
- Coordinates retractable roof turret hatches (`RetractableTurretHatch` module) using native Unturned vehicle events:
  - **Armored SUV (M134D)** (`47712`) — Driver toggles the split clamshell armored roof hatch and 3-stage vertical M134D lift via **Left Ctrl**.
- **Closed-Hatch Gunner Guard:** Automatically blocks players from entering or seat-swapping into the gunner turret seat while the roof hatch is closed.
- **Safe Retract Relocation:** When the driver retracts the hatch, an active gunner is seamlessly relocated to an available cabin seat (or safely exited if the cabin is full).

### 4. PvE AI Bot Server Compatibility (`SyntheticPlayerGuard`)
- Automatically detects and excludes server-simulated AI players (such as `UnturnedPvEBots` using anonymous `k_EAccountTypeAnonUser` SteamIDs or loopback port-0 transports) across all three modules (`VehicleMultiWeapon`, `UnderbarrelLauncher`, and `RetractableTurretHatch`).
- Zero per-bot components, zero bot inventory/seat interference, and zero persistence pollution on high-bot-count PvE servers.

### 5. Easy Mod Integration (Plug in your own mods!)
- `Modules/VehicleMultiWeapon.json`, `Modules/UnderbarrelLauncher.json`, and `Modules/RetractableTurretHatch.json` are generated automatically on first boot.
- Add any custom vehicle turret profile, retractable hatch rule, or rifle/UBGL pair by ID + GUID — no C# recompilation required!
- Mods remain **backwards-compatible** without this plugin: vehicles still fire their primary turret (and Armored SUV hatch still opens/closes natively on Left Ctrl), and rifles still work as normal assault rifles.

---

## Fleet Showcase by Category

### 1. Armored Cars (Armored SUV & GAZ-39371 Vodnik Family)
![Armored Cars](docs/media/01_cars.jpg)

### 2. APCs (BTR-90, BTR-60PB, BRDM-2 & 9P148 Konkurs)
![APCs](docs/media/02_apc.jpg)

### 3. Tracked Vehicles / IFVs (BMP-3)
![Tracked IFVs](docs/media/03_tracked.jpg)

### 4. Tanks (T-90, T-72, T-55 & T-34-85)
![Tanks](docs/media/04_tanks.jpg)

### 6. Helicopters (Mi-24V & Mi-24P Hind)
![Helicopters](docs/media/06_helicopters.jpg)

### 8. Weapons (M16A3+M203 & AK-74+GP-25)
![Weapons](docs/media/08_weapons.jpg)

### Gameplay Previews
![Armored SUV Retractable Hatch Deploy](docs/media/armored_suv_hatch_deploy.gif)

| Mi-24P GSh-30-2K Cockpit HUD | Mi-24P S-5M Rocket Salvo |
| :---: | :---: |
| ![Mi-24P Cockpit HUD](docs/media/mi24p_gsh30_cockpit.gif) | ![Mi-24P Rocket Salvo](docs/media/mi24p_s5_salvo.gif) |

| AK-74 + GP-25 Koster | M16A3 + M203 |
| :---: | :---: |
| ![AK-74 GP-25](docs/media/ak74_gp25_1pp.gif) | ![M16A3 M203](docs/media/m16a3_m203_1pp.gif) |

---

## Installation

1. Download the latest release ZIP from [**Releases**](https://github.com/Ravenger2709/GreenZoneModExtensions/releases).
2. Copy `GreenZoneModExtensions.dll` to:
   ```text
   Servers/<ServerName>/Rocket/Plugins/GreenZoneModExtensions.dll
   ```
3. Copy `GreenZoneVehicleState.Contracts.dll` to:
   ```text
   Servers/<ServerName>/Rocket/Libraries/GreenZoneVehicleState.Contracts.dll
   ```
4. Restart your Unturned server. Default configs are generated automatically under:
   - `Rocket/Plugins/GreenZoneModExtensions/GreenZoneModExtensions.configuration.xml`
   - `Rocket/Plugins/GreenZoneModExtensions/Modules/VehicleMultiWeapon.json`
   - `Rocket/Plugins/GreenZoneModExtensions/Modules/UnderbarrelLauncher.json`
   - `Rocket/Plugins/GreenZoneModExtensions/Modules/RetractableTurretHatch.json`

### Admin Commands
- `/gzmodext status` — Show loaded modules and active session counts.
- `/gzmodext reload` — Hot-reload module JSON configs without restarting the server.

---

## Building From Source

Requires **.NET 8 SDK** (or newer) and references to your Unturned server's `Managed` and `Rocket.Unturned` folders:

```bash
dotnet build src/GreenZoneModExtensions/GreenZoneModExtensions.csproj -c Release \
  -p:UnturnedManagedDirectory=/path/to/Unturned/Unturned_Headless_Data/Managed \
  -p:UnturnedRocketDirectory=/path/to/Unturned/Modules/Rocket.Unturned
```

Run unit & contract tests (no Unturned install required):
```bash
dotnet run --project tests/GreenZoneModExtensions.Tests/GreenZoneModExtensions.Tests.csproj -c Release
dotnet run --project tests/GreenZoneModExtensions.UnderbarrelTests/GreenZoneModExtensions.UnderbarrelTests.csproj -c Release
```

## License

MIT License — see [LICENSE](LICENSE).
