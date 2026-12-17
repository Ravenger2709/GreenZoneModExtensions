# GreenZoneModExtensions

![GreenZone: Combined Arms](docs/media/cover_preview.jpg)

A modular, zero-Harmony **RocketMod** plugin for **Unturned** designed to unlock advanced multi-weapon vehicle turrets, multi-tube smoke salvos, and underbarrel grenade launchers (UBGL) for modded content — while keeping mods **100% playable standalone** without the plugin installed.

> **Companion Steam Workshop Mod:** [**GreenZone: Combined Arms**](https://steamcommunity.com/sharedfiles/filedetails/?id=3857648737) (Workshop ID `3857648737`) (Mi-24V/P Hind, BMP-3 IFV, BRDM-2, GAZ-39371 Vodnik, M16A3+M203, AK-74+GP-25)
>
> **Try It Live (PvE AI bots server):** `178.168.208.14:43000`

---

## Key Features

### 1. Vehicle Multi-Weapon Switching (`V` key) & 902V Tucha Smoke Salvo
- Toggle coax machine guns, autocannons, gun-launchers, rocket pods, and ATGMs on any configured vehicle turret seat (`VehicleMultiWeapon` module).
- Each weapon keeps its own independent magazine, ammo count, and attachments seamlessly when switching back and forth.
- **Pre-configured out of the box for GreenZone: Combined Arms:**
  - **BMP-3 IFV** (`18994`) — Gunner 4-way cycle: 100mm 2A70 (`20501`) ↔ 30mm 2A72 (`49412`) ↔ 9M117M1 Bastion ATGM (`49413`) ↔ 7.62mm Coaxial PKT (`49414`), plus Commander 6-tube 902V Tucha (`24301`) volumetric smoke salvo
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

### 3. Easy Mod Integration (Plug in your own mods!)
- Both `Modules/VehicleMultiWeapon.json` and `Modules/UnderbarrelLauncher.json` are generated automatically on first boot.
- Add any custom vehicle turret profile or rifle/UBGL pair by ID + GUID — no C# recompilation required!
- Mods remain **backwards-compatible** without this plugin: vehicles still fire their primary turret, and rifles still work as normal assault rifles.

---

## Showcase & Gameplay Preview

![BMP-3 IFV Showcase](docs/media/card_08_bmp3.jpg)

| Mi-24P GSh-30-2K Cockpit HUD | Mi-24P S-5M Rocket Salvo |
| :---: | :---: |
| ![Mi-24P Cockpit HUD](docs/media/mi24p_gsh30_cockpit.gif) | ![Mi-24P Rocket Salvo](docs/media/mi24p_s5_salvo.gif) |

| BRDM-2 KShM Tunnel Rush | GAZ Vodnik BPPU Night Patrol |
| :---: | :---: |
| ![BRDM-2 Tunnel](docs/media/brdm2_tunnel_rush.gif) | ![Vodnik Night](docs/media/vodnik_night_patrol.gif) |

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
