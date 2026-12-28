using System;
using System.Collections.Generic;

namespace GreenZone.ModExtensions.Modules.VehicleMultiWeapon
{
    /// <summary>
    /// Declarative configuration for a single weapon slot inside a vehicle turret profile.
    /// </summary>
    public sealed class WeaponSlotConfig
    {
        /// <summary>Unturned semi-automatic firemode byte (<c>EFiremode.SEMI = 1</c>).</summary>
        public const byte SemiFiremode = 1;

        /// <summary>Default Unturned firemode byte (<c>EFiremode.AUTO = 2</c>).</summary>
        public const byte DefaultAutoFiremode = 2;

        /// <summary>Unturned burst firemode byte (<c>EFiremode.BURST = 3</c>).</summary>
        public const byte BurstFiremode = 3;

        /// <summary>Maximum valid Unturned <c>EFiremode</c> byte (<c>EFiremode.BURST = 3</c>).</summary>
        public const byte MaxValidFiremode = 3;

        /// <summary>Default cooldown between weapon switches in milliseconds.</summary>
        public const int DefaultSwitchCooldownMs = 550;

        private string itemGuid = string.Empty;

        /// <summary>Stable key identifying this slot inside persisted state (e.g. <c>kpvt</c>, <c>coax_pkt</c>).</summary>
        public string SlotKey { get; set; } = string.Empty;

        /// <summary>Legacy Unturned <c>ItemAsset</c> ID for this weapon slot.</summary>
        public ushort ItemId { get; set; }

        /// <summary>Optional <c>ItemAsset</c> GUID (takes precedence over <see cref="ItemId"/> when valid).</summary>
        public string ItemGuid
        {
            get => itemGuid;
            set
            {
                itemGuid = value?.Trim() ?? string.Empty;
                ParsedItemGuid = Guid.TryParse(itemGuid, out var parsed) ? parsed : Guid.Empty;
            }
        }

        /// <summary>Parsed <see cref="ItemGuid"/>, or <see cref="Guid.Empty"/> if omitted/invalid.</summary>
        public Guid ParsedItemGuid { get; private set; }

        /// <summary>Default Unturned <c>EFiremode</c> byte enforced on equip and restored after switch.</summary>
        public byte DefaultFiremode { get; set; } = DefaultAutoFiremode;

        /// <summary>Minimum delay between weapon switches in milliseconds.</summary>
        public int SwitchCooldownMs { get; set; } = DefaultSwitchCooldownMs;
    }

    /// <summary>
    /// Declarative multi-weapon configuration for one turret seat of a vehicle type.
    /// </summary>
    public sealed class VehicleWeaponProfileConfig
    {
        private string vehicleGuid = string.Empty;

        /// <summary>Human-readable unique profile identifier.</summary>
        public string ProfileId { get; set; } = string.Empty;

        /// <summary>Enables or disables this profile without deleting it from JSON.</summary>
        public bool Enabled { get; set; } = true;

        /// <summary>Legacy Unturned <c>VehicleAsset</c> ID (fallback when GUID is empty or unmatched).</summary>
        public ushort VehicleId { get; set; }

        /// <summary>Optional Unturned <c>VehicleAsset</c> GUID (takes precedence over <see cref="VehicleId"/>).</summary>
        public string VehicleGuid
        {
            get => vehicleGuid;
            set
            {
                vehicleGuid = value?.Trim() ?? string.Empty;
                ParsedVehicleGuid = Guid.TryParse(vehicleGuid, out var parsed) ? parsed : Guid.Empty;
            }
        }

        /// <summary>Parsed <see cref="VehicleGuid"/>, or <see cref="Guid.Empty"/> if omitted/invalid.</summary>
        public Guid ParsedVehicleGuid { get; private set; }

        /// <summary>Zero-based seat index owning the turret (e.g. <c>0</c> for Mi-24P pilot, <c>1</c> for BRDM-2 gunner).</summary>
        public byte SeatIndex { get; set; }

        /// <summary>
        /// Ordered list of weapon slots. Index <c>0</c> is the stock vehicle turret weapon from <c>VehicleAsset</c>;
        /// indices <c>1..N</c> are additional switchable weapons.
        /// </summary>
        public List<WeaponSlotConfig> Weapons { get; set; } = new List<WeaponSlotConfig>();
    }

    /// <summary>
    /// Root JSON configuration document for the <c>vehicle-multi-weapon</c> module.
    /// </summary>
    public sealed class VehicleMultiWeaponConfig
    {
        /// <summary>Current JSON configuration schema version.</summary>
        public const int CurrentSchemaVersion = 6;

        /// <summary>Default debounce window in seconds before flushing dirty secondary ammo state to disk.</summary>
        public const float DefaultPersistDebounceSeconds = 5.0f;

        /// <summary>Default interval in seconds between periodic orphan-vehicle cleanup passes.</summary>
        public const float DefaultOrphanCleanupIntervalSeconds = 60.0f;

        /// <summary>Canonical 902V Tucha 81mm smoke launcher turret item ID (APC/IFV).</summary>
        public const ushort TuchaSmokeLauncherItemId = 24301;

        /// <summary>Canonical 902B Tucha 81mm V-switchable smoke launcher turret item ID (T-72/T-90 tanks).</summary>
        public const ushort TankTuchaSmokeLauncherItemId = 49432;

        /// <summary>Returns <see langword="true"/> when <paramref name="itemId"/> fires the 6-tube Tucha smoke salvo.</summary>
        public static bool IsTuchaSmokeLauncher(ushort itemId) =>
            itemId == TuchaSmokeLauncherItemId || itemId == TankTuchaSmokeLauncherItemId;

        /// <summary>Schema version of the JSON document.</summary>
        public int SchemaVersion { get; set; } = CurrentSchemaVersion;

        /// <summary>Debounce interval in seconds for writing dirty secondary weapon states to disk.</summary>
        public float PersistDebounceSeconds { get; set; } = DefaultPersistDebounceSeconds;

        /// <summary>Interval in seconds for purging persisted entries of destroyed vehicles.</summary>
        public float OrphanCleanupIntervalSeconds { get; set; } = DefaultOrphanCleanupIntervalSeconds;

        /// <summary>Configured multi-weapon turret profiles.</summary>
        public List<VehicleWeaponProfileConfig> Profiles { get; set; } = new List<VehicleWeaponProfileConfig>();

        /// <summary>
        /// Creates the built-in GreenZone default profile set (BRDM-2, Vodnik BPPU, Mi-24P Hind-F, Mi-24V Hind-E, BMP-3, BTR-90, BTR-60PB, Vodnik KPVT, T-34-85, T-55, T-72, T-90).
        /// </summary>
        /// <remarks>
        /// Attack helicopter crew role contract (no placeholder item IDs are registered until NATO missile items ship):
        /// <list type="bullet">
        ///   <item><description>AH-1Z Viper (<c>12006</c>, GUID <c>d339b41a1df8438bb173ed94dbe4072f</c>): <c>Seat_0</c> (<c>Turret_0</c>) is Hydra-70 rockets only (<c>34700</c>); <c>Seat_1</c> (<c>Turret_1</c>, stock M197 <c>11940</c>) owns future switchable AGM-114 Hellfire ATGM and AIM-9 Sidewinder AA missile slots.</description></item>
        ///   <item><description>AH-64D Apache (<c>47740</c>, GUID <c>5fdc145b63c94de0abc88c7eec4e61cc</c>): <c>Seat_0</c> (<c>Turret_0</c>) is Hydra-70 rockets only (<c>34700</c>); <c>Seat_1</c> (<c>Turret_1</c>, stock M230 <c>11940</c>) owns future switchable AGM-114 Hellfire ATGM slot.</description></item>
        /// </list>
        /// </remarks>
        public static VehicleMultiWeaponConfig CreateDefault()
        {
            return new VehicleMultiWeaponConfig
            {
                SchemaVersion = CurrentSchemaVersion,
                PersistDebounceSeconds = DefaultPersistDebounceSeconds,
                OrphanCleanupIntervalSeconds = DefaultOrphanCleanupIntervalSeconds,
                Profiles = new List<VehicleWeaponProfileConfig>
                {
                    new VehicleWeaponProfileConfig
                    {
                        ProfileId = "brdm2_gunner",
                        Enabled = true,
                        VehicleId = 4401,
                        VehicleGuid = "78eff58bc0de4a43b80a5d974c8f74dc",
                        SeatIndex = 1,
                        Weapons = new List<WeaponSlotConfig>
                        {
                            new WeaponSlotConfig
                            {
                                SlotKey = "kpvt",
                                ItemId = 12345,
                                ItemGuid = string.Empty,
                                DefaultFiremode = WeaponSlotConfig.DefaultAutoFiremode,
                                SwitchCooldownMs = WeaponSlotConfig.DefaultSwitchCooldownMs
                            },
                            new WeaponSlotConfig
                            {
                                SlotKey = "coax_pkt",
                                ItemId = 49410,
                                ItemGuid = string.Empty,
                                DefaultFiremode = WeaponSlotConfig.DefaultAutoFiremode,
                                SwitchCooldownMs = WeaponSlotConfig.DefaultSwitchCooldownMs
                            }
                        }
                    },
                    new VehicleWeaponProfileConfig
                    {
                        ProfileId = "vodnik_bppu_gunner",
                        Enabled = true,
                        VehicleId = 401,
                        VehicleGuid = "86300534db494860af3773e2c58528b3",
                        SeatIndex = 1,
                        Weapons = new List<WeaponSlotConfig>
                        {
                            new WeaponSlotConfig
                            {
                                SlotKey = "2a42",
                                ItemId = 15455,
                                ItemGuid = string.Empty,
                                DefaultFiremode = WeaponSlotConfig.DefaultAutoFiremode,
                                SwitchCooldownMs = WeaponSlotConfig.DefaultSwitchCooldownMs
                            },
                            new WeaponSlotConfig
                            {
                                SlotKey = "coax_pkt",
                                ItemId = 49411,
                                ItemGuid = string.Empty,
                                DefaultFiremode = WeaponSlotConfig.DefaultAutoFiremode,
                                SwitchCooldownMs = WeaponSlotConfig.DefaultSwitchCooldownMs
                            }
                        }
                    },
                    new VehicleWeaponProfileConfig
                    {
                        ProfileId = "mi24p_pilot",
                        Enabled = true,
                        VehicleId = 12003,
                        VehicleGuid = "d53eb8fc18b74281a8eb53bb60c990a1",
                        SeatIndex = 0,
                        Weapons = new List<WeaponSlotConfig>
                        {
                            new WeaponSlotConfig
                            {
                                SlotKey = "gsh30_2k",
                                ItemId = 55830,
                                ItemGuid = string.Empty,
                                DefaultFiremode = WeaponSlotConfig.DefaultAutoFiremode,
                                SwitchCooldownMs = WeaponSlotConfig.DefaultSwitchCooldownMs
                            },
                            new WeaponSlotConfig
                            {
                                SlotKey = "s5_nar",
                                ItemId = 55832,
                                ItemGuid = string.Empty,
                                DefaultFiremode = WeaponSlotConfig.DefaultAutoFiremode,
                                SwitchCooldownMs = WeaponSlotConfig.DefaultSwitchCooldownMs
                            }
                        }
                    },
                    new VehicleWeaponProfileConfig
                    {
                        ProfileId = "mi24v_gunner",
                        Enabled = true,
                        VehicleId = 12004,
                        VehicleGuid = "d159d6e497084aec8e7ffbfc40ad7da1",
                        SeatIndex = 1,
                        Weapons = new List<WeaponSlotConfig>
                        {
                            new WeaponSlotConfig
                            {
                                SlotKey = "yakb_127",
                                ItemId = 55823,
                                ItemGuid = string.Empty,
                                DefaultFiremode = WeaponSlotConfig.BurstFiremode,
                                SwitchCooldownMs = WeaponSlotConfig.DefaultSwitchCooldownMs
                            },
                            new WeaponSlotConfig
                            {
                                SlotKey = "shturm_atgm",
                                ItemId = 55834,
                                ItemGuid = string.Empty,
                                DefaultFiremode = WeaponSlotConfig.SemiFiremode,
                                SwitchCooldownMs = WeaponSlotConfig.DefaultSwitchCooldownMs
                            }
                        }
                    },
                    new VehicleWeaponProfileConfig
                    {
                        ProfileId = "bmp3_gunner",
                        Enabled = true,
                        VehicleId = 18994,
                        VehicleGuid = "e0bae970910046a4847b8a30fa0f13d3",
                        SeatIndex = 1,
                        Weapons = new List<WeaponSlotConfig>
                        {
                            new WeaponSlotConfig
                            {
                                SlotKey = "2a70_100mm",
                                ItemId = 20501,
                                ItemGuid = string.Empty,
                                DefaultFiremode = WeaponSlotConfig.SemiFiremode,
                                SwitchCooldownMs = WeaponSlotConfig.DefaultSwitchCooldownMs
                            },
                            new WeaponSlotConfig
                            {
                                SlotKey = "2a72_30mm",
                                ItemId = 49412,
                                ItemGuid = string.Empty,
                                DefaultFiremode = WeaponSlotConfig.DefaultAutoFiremode,
                                SwitchCooldownMs = WeaponSlotConfig.DefaultSwitchCooldownMs
                            },
                            new WeaponSlotConfig
                            {
                                SlotKey = "9m117_atgm",
                                ItemId = 49413,
                                ItemGuid = string.Empty,
                                DefaultFiremode = WeaponSlotConfig.SemiFiremode,
                                SwitchCooldownMs = WeaponSlotConfig.DefaultSwitchCooldownMs
                            },
                            new WeaponSlotConfig
                            {
                                SlotKey = "coax_pkt",
                                ItemId = 49414,
                                ItemGuid = string.Empty,
                                DefaultFiremode = WeaponSlotConfig.DefaultAutoFiremode,
                                SwitchCooldownMs = WeaponSlotConfig.DefaultSwitchCooldownMs
                            }
                        }
                    },
                    new VehicleWeaponProfileConfig
                    {
                        ProfileId = "btr90_gunner",
                        Enabled = true,
                        VehicleId = 403,
                        VehicleGuid = "40540eef13174a238d878f42e276ce0c",
                        SeatIndex = 1,
                        Weapons = new List<WeaponSlotConfig>
                        {
                            new WeaponSlotConfig
                            {
                                SlotKey = "2a42_30mm",
                                ItemId = 15455,
                                ItemGuid = string.Empty,
                                DefaultFiremode = WeaponSlotConfig.DefaultAutoFiremode,
                                SwitchCooldownMs = WeaponSlotConfig.DefaultSwitchCooldownMs
                            },
                            new WeaponSlotConfig
                            {
                                SlotKey = "coax_pkt",
                                ItemId = 49417,
                                ItemGuid = string.Empty,
                                DefaultFiremode = WeaponSlotConfig.DefaultAutoFiremode,
                                SwitchCooldownMs = WeaponSlotConfig.DefaultSwitchCooldownMs
                            },
                            new WeaponSlotConfig
                            {
                                SlotKey = "ag17_30mm",
                                ItemId = 49418,
                                ItemGuid = string.Empty,
                                DefaultFiremode = WeaponSlotConfig.DefaultAutoFiremode,
                                SwitchCooldownMs = WeaponSlotConfig.DefaultSwitchCooldownMs
                            },
                            new WeaponSlotConfig
                            {
                                SlotKey = "9m113_konkurs",
                                ItemId = 49419,
                                ItemGuid = string.Empty,
                                DefaultFiremode = WeaponSlotConfig.SemiFiremode,
                                SwitchCooldownMs = WeaponSlotConfig.DefaultSwitchCooldownMs
                            }
                        }
                    },
                    new VehicleWeaponProfileConfig
                    {
                        ProfileId = "btr60_gunner",
                        Enabled = true,
                        VehicleId = 402,
                        VehicleGuid = "3ecf189daa334cfebc19963c8cf003f8",
                        SeatIndex = 1,
                        Weapons = new List<WeaponSlotConfig>
                        {
                            new WeaponSlotConfig
                            {
                                SlotKey = "kpvt",
                                ItemId = 12345,
                                ItemGuid = string.Empty,
                                DefaultFiremode = WeaponSlotConfig.DefaultAutoFiremode,
                                SwitchCooldownMs = WeaponSlotConfig.DefaultSwitchCooldownMs
                            },
                            new WeaponSlotConfig
                            {
                                SlotKey = "coax_pkt",
                                ItemId = 49420,
                                ItemGuid = string.Empty,
                                DefaultFiremode = WeaponSlotConfig.DefaultAutoFiremode,
                                SwitchCooldownMs = WeaponSlotConfig.DefaultSwitchCooldownMs
                            }
                        }
                    },
                    new VehicleWeaponProfileConfig
                    {
                        ProfileId = "vodnik_kpvt_gunner",
                        Enabled = true,
                        VehicleId = 47714,
                        VehicleGuid = "7c39371e8f2a4b6d90a5e14c47714002",
                        SeatIndex = 1,
                        Weapons = new List<WeaponSlotConfig>
                        {
                            new WeaponSlotConfig
                            {
                                SlotKey = "kpvt",
                                ItemId = 12345,
                                ItemGuid = string.Empty,
                                DefaultFiremode = WeaponSlotConfig.DefaultAutoFiremode,
                                SwitchCooldownMs = WeaponSlotConfig.DefaultSwitchCooldownMs
                            },
                            new WeaponSlotConfig
                            {
                                SlotKey = "coax_pkt",
                                ItemId = 49420,
                                ItemGuid = string.Empty,
                                DefaultFiremode = WeaponSlotConfig.DefaultAutoFiremode,
                                SwitchCooldownMs = WeaponSlotConfig.DefaultSwitchCooldownMs
                            }
                        }
                    },
                    new VehicleWeaponProfileConfig
                    {
                        ProfileId = "t34_85_gunner",
                        Enabled = true,
                        VehicleId = 47717,
                        VehicleGuid = "7b9a41c2f83e4d059a6e1c4b2d803485",
                        SeatIndex = 1,
                        Weapons = new List<WeaponSlotConfig>
                        {
                            new WeaponSlotConfig
                            {
                                SlotKey = "zis_s53_85mm",
                                ItemId = 49422,
                                ItemGuid = string.Empty,
                                DefaultFiremode = WeaponSlotConfig.SemiFiremode,
                                SwitchCooldownMs = WeaponSlotConfig.DefaultSwitchCooldownMs
                            },
                            new WeaponSlotConfig
                            {
                                SlotKey = "coax_dt",
                                ItemId = 49423,
                                ItemGuid = string.Empty,
                                DefaultFiremode = WeaponSlotConfig.DefaultAutoFiremode,
                                SwitchCooldownMs = WeaponSlotConfig.DefaultSwitchCooldownMs
                            }
                        }
                    },
                    new VehicleWeaponProfileConfig
                    {
                        ProfileId = "t55_gunner",
                        Enabled = true,
                        VehicleId = 47715,
                        VehicleGuid = "7b9a41c2f83e4d059a6e1c4b2d805501",
                        SeatIndex = 1,
                        Weapons = new List<WeaponSlotConfig>
                        {
                            new WeaponSlotConfig
                            {
                                SlotKey = "d10t_100mm",
                                ItemId = 49424,
                                ItemGuid = string.Empty,
                                DefaultFiremode = WeaponSlotConfig.SemiFiremode,
                                SwitchCooldownMs = WeaponSlotConfig.DefaultSwitchCooldownMs
                            },
                            new WeaponSlotConfig
                            {
                                SlotKey = "coax_pkt",
                                ItemId = 49425,
                                ItemGuid = string.Empty,
                                DefaultFiremode = WeaponSlotConfig.DefaultAutoFiremode,
                                SwitchCooldownMs = WeaponSlotConfig.DefaultSwitchCooldownMs
                            }
                        }
                    },
                    new VehicleWeaponProfileConfig
                    {
                        ProfileId = "t72_gunner",
                        Enabled = true,
                        VehicleId = 47716,
                        VehicleGuid = "7b9a41c2f83e4d059a6e1c4b2d807202",
                        SeatIndex = 1,
                        Weapons = new List<WeaponSlotConfig>
                        {
                            new WeaponSlotConfig
                            {
                                SlotKey = "2a46m_125mm",
                                ItemId = 49426,
                                ItemGuid = string.Empty,
                                DefaultFiremode = WeaponSlotConfig.SemiFiremode,
                                SwitchCooldownMs = WeaponSlotConfig.DefaultSwitchCooldownMs
                            },
                            new WeaponSlotConfig
                            {
                                SlotKey = "coax_pkt",
                                ItemId = 49427,
                                ItemGuid = string.Empty,
                                DefaultFiremode = WeaponSlotConfig.DefaultAutoFiremode,
                                SwitchCooldownMs = WeaponSlotConfig.DefaultSwitchCooldownMs
                            }
                        }
                    },
                    new VehicleWeaponProfileConfig
                    {
                        ProfileId = "t72_commander",
                        Enabled = true,
                        VehicleId = 47716,
                        VehicleGuid = "7b9a41c2f83e4d059a6e1c4b2d807202",
                        SeatIndex = 2,
                        Weapons = new List<WeaponSlotConfig>
                        {
                            new WeaponSlotConfig
                            {
                                SlotKey = "nsvt_127",
                                ItemId = 49428,
                                ItemGuid = string.Empty,
                                DefaultFiremode = WeaponSlotConfig.DefaultAutoFiremode,
                                SwitchCooldownMs = WeaponSlotConfig.DefaultSwitchCooldownMs
                            },
                            new WeaponSlotConfig
                            {
                                SlotKey = "tucha_smoke",
                                ItemId = 49432,
                                ItemGuid = string.Empty,
                                DefaultFiremode = WeaponSlotConfig.SemiFiremode,
                                SwitchCooldownMs = WeaponSlotConfig.DefaultSwitchCooldownMs
                            }
                        }
                    },
                    new VehicleWeaponProfileConfig
                    {
                        ProfileId = "t90_gunner",
                        Enabled = true,
                        VehicleId = 18995,
                        VehicleGuid = "bed2e2b5e8324bb69840d6d601ad53fa",
                        SeatIndex = 1,
                        Weapons = new List<WeaponSlotConfig>
                        {
                            new WeaponSlotConfig
                            {
                                SlotKey = "2a46m2_125mm",
                                ItemId = 31016,
                                ItemGuid = string.Empty,
                                DefaultFiremode = WeaponSlotConfig.SemiFiremode,
                                SwitchCooldownMs = WeaponSlotConfig.DefaultSwitchCooldownMs
                            },
                            new WeaponSlotConfig
                            {
                                SlotKey = "9m119_refleks",
                                ItemId = 49429,
                                ItemGuid = string.Empty,
                                DefaultFiremode = WeaponSlotConfig.SemiFiremode,
                                SwitchCooldownMs = WeaponSlotConfig.DefaultSwitchCooldownMs
                            },
                            new WeaponSlotConfig
                            {
                                SlotKey = "coax_pkt",
                                ItemId = 49430,
                                ItemGuid = string.Empty,
                                DefaultFiremode = WeaponSlotConfig.DefaultAutoFiremode,
                                SwitchCooldownMs = WeaponSlotConfig.DefaultSwitchCooldownMs
                            }
                        }
                    },
                    new VehicleWeaponProfileConfig
                    {
                        ProfileId = "t90_commander",
                        Enabled = true,
                        VehicleId = 18995,
                        VehicleGuid = "bed2e2b5e8324bb69840d6d601ad53fa",
                        SeatIndex = 2,
                        Weapons = new List<WeaponSlotConfig>
                        {
                            new WeaponSlotConfig
                            {
                                SlotKey = "kord_127",
                                ItemId = 49431,
                                ItemGuid = string.Empty,
                                DefaultFiremode = WeaponSlotConfig.DefaultAutoFiremode,
                                SwitchCooldownMs = WeaponSlotConfig.DefaultSwitchCooldownMs
                            },
                            new WeaponSlotConfig
                            {
                                SlotKey = "tucha_smoke",
                                ItemId = 49432,
                                ItemGuid = string.Empty,
                                DefaultFiremode = WeaponSlotConfig.SemiFiremode,
                                SwitchCooldownMs = WeaponSlotConfig.DefaultSwitchCooldownMs
                            }
                        }
                    },
                    new VehicleWeaponProfileConfig
                    {
                        ProfileId = "m1a2_abrams_commander",
                        Enabled = true,
                        VehicleId = 19002,
                        VehicleGuid = "7cb6137e79c74b0ba0d95a648bf8a0a1",
                        SeatIndex = 2,
                        Weapons = new List<WeaponSlotConfig>
                        {
                            new WeaponSlotConfig
                            {
                                SlotKey = "m2hb_50cal",
                                ItemId = 34703,
                                ItemGuid = string.Empty,
                                DefaultFiremode = WeaponSlotConfig.DefaultAutoFiremode,
                                SwitchCooldownMs = WeaponSlotConfig.DefaultSwitchCooldownMs
                            },
                            new WeaponSlotConfig
                            {
                                SlotKey = "m257_smoke",
                                ItemId = 31019,
                                ItemGuid = string.Empty,
                                DefaultFiremode = WeaponSlotConfig.SemiFiremode,
                                SwitchCooldownMs = WeaponSlotConfig.DefaultSwitchCooldownMs
                            }
                        }
                    },
                    new VehicleWeaponProfileConfig
                    {
                        ProfileId = "stryker_m1126_icv_commander",
                        Enabled = true,
                        VehicleId = 5621,
                        VehicleGuid = "5b8e5bfa6ab1467eaa45b875f23c36b7",
                        SeatIndex = 1,
                        Weapons = new List<WeaponSlotConfig>
                        {
                            new WeaponSlotConfig
                            {
                                SlotKey = "m2hb_50cal",
                                ItemId = 34703,
                                ItemGuid = string.Empty,
                                DefaultFiremode = WeaponSlotConfig.DefaultAutoFiremode,
                                SwitchCooldownMs = WeaponSlotConfig.DefaultSwitchCooldownMs
                            },
                            new WeaponSlotConfig
                            {
                                SlotKey = "m257_smoke",
                                ItemId = 31019,
                                ItemGuid = string.Empty,
                                DefaultFiremode = WeaponSlotConfig.SemiFiremode,
                                SwitchCooldownMs = WeaponSlotConfig.DefaultSwitchCooldownMs
                            }
                        }
                    },
                    new VehicleWeaponProfileConfig
                    {
                        ProfileId = "stryker_m1128_mgs_commander",
                        Enabled = true,
                        VehicleId = 33023,
                        VehicleGuid = "3322df3ae565455c8cff7fca0db79174",
                        SeatIndex = 2,
                        Weapons = new List<WeaponSlotConfig>
                        {
                            new WeaponSlotConfig
                            {
                                SlotKey = "m2hb_50cal",
                                ItemId = 34703,
                                ItemGuid = string.Empty,
                                DefaultFiremode = WeaponSlotConfig.DefaultAutoFiremode,
                                SwitchCooldownMs = WeaponSlotConfig.DefaultSwitchCooldownMs
                            },
                            new WeaponSlotConfig
                            {
                                SlotKey = "m257_smoke",
                                ItemId = 31019,
                                ItemGuid = string.Empty,
                                DefaultFiremode = WeaponSlotConfig.SemiFiremode,
                                SwitchCooldownMs = WeaponSlotConfig.DefaultSwitchCooldownMs
                            }
                        }
                    },
                    new VehicleWeaponProfileConfig
                    {
                        ProfileId = "lav25_gunner",
                        Enabled = true,
                        VehicleId = 5802,
                        VehicleGuid = "6495875b43da40b89f4e38f3c87d7c0c",
                        SeatIndex = 1,
                        Weapons = new List<WeaponSlotConfig>
                        {
                            new WeaponSlotConfig
                            {
                                SlotKey = "m242_25mm",
                                ItemId = 13940,
                                ItemGuid = string.Empty,
                                DefaultFiremode = WeaponSlotConfig.DefaultAutoFiremode,
                                SwitchCooldownMs = WeaponSlotConfig.DefaultSwitchCooldownMs
                            },
                            new WeaponSlotConfig
                            {
                                SlotKey = "coax_m240c",
                                ItemId = 49713,
                                ItemGuid = string.Empty,
                                DefaultFiremode = WeaponSlotConfig.DefaultAutoFiremode,
                                SwitchCooldownMs = WeaponSlotConfig.DefaultSwitchCooldownMs
                            },
                            new WeaponSlotConfig
                            {
                                SlotKey = "m257_smoke",
                                ItemId = 31019,
                                ItemGuid = string.Empty,
                                DefaultFiremode = WeaponSlotConfig.SemiFiremode,
                                SwitchCooldownMs = WeaponSlotConfig.DefaultSwitchCooldownMs
                            }
                        }
                    },
                    new VehicleWeaponProfileConfig
                    {
                        ProfileId = "tunguska_2k22_gunner",
                        Enabled = true,
                        VehicleId = 47727,
                        VehicleGuid = "a47727b2c6e14d9f8a3e51c047727001",
                        SeatIndex = 1,
                        Weapons = new List<WeaponSlotConfig>
                        {
                            new WeaponSlotConfig { SlotKey = "2a38m_30mm", ItemId = 49442, DefaultFiremode = WeaponSlotConfig.DefaultAutoFiremode },
                            new WeaponSlotConfig { SlotKey = "9m311_sam", ItemId = 49443, DefaultFiremode = WeaponSlotConfig.SemiFiremode }
                        }
                    },
                    new VehicleWeaponProfileConfig
                    {
                        ProfileId = "lav_ad_gunner",
                        Enabled = true,
                        VehicleId = 47729,
                        VehicleGuid = "93ba9c16f19a476da9edb7367677d2c7",
                        SeatIndex = 1,
                        Weapons = new List<WeaponSlotConfig>
                        {
                            new WeaponSlotConfig { SlotKey = "gau12_25mm", ItemId = 49701, DefaultFiremode = WeaponSlotConfig.DefaultAutoFiremode },
                            new WeaponSlotConfig { SlotKey = "fim92_stinger", ItemId = 31014, DefaultFiremode = WeaponSlotConfig.SemiFiremode }
                        }
                    },
                    new VehicleWeaponProfileConfig
                    {
                        ProfileId = "m2a3_bradley_gunner",
                        Enabled = true,
                        VehicleId = 19001,
                        VehicleGuid = "a66d7b95dd204953a0d0f7e5012a2ffe",
                        SeatIndex = 1,
                        Weapons = new List<WeaponSlotConfig>
                        {
                            new WeaponSlotConfig { SlotKey = "m242_25mm", ItemId = 13940, DefaultFiremode = WeaponSlotConfig.DefaultAutoFiremode },
                            new WeaponSlotConfig { SlotKey = "coax_m240c", ItemId = 49713, DefaultFiremode = WeaponSlotConfig.DefaultAutoFiremode },
                            new WeaponSlotConfig { SlotKey = "bgm71_tow2", ItemId = 24304, DefaultFiremode = WeaponSlotConfig.SemiFiremode }
                        }
                    },
                    new VehicleWeaponProfileConfig
                    {
                        ProfileId = "m6_linebacker_gunner",
                        Enabled = true,
                        VehicleId = 47730,
                        VehicleGuid = "c320f8f5e41c4f6d9addb1a4f8849066",
                        SeatIndex = 1,
                        Weapons = new List<WeaponSlotConfig>
                        {
                            new WeaponSlotConfig { SlotKey = "m242_25mm", ItemId = 13940, DefaultFiremode = WeaponSlotConfig.DefaultAutoFiremode },
                            new WeaponSlotConfig { SlotKey = "coax_m240c", ItemId = 49713, DefaultFiremode = WeaponSlotConfig.DefaultAutoFiremode },
                            new WeaponSlotConfig { SlotKey = "fim92_stinger", ItemId = 31014, DefaultFiremode = WeaponSlotConfig.SemiFiremode }
                        }
                    },
                    new VehicleWeaponProfileConfig
                    {
                        ProfileId = "hmmwv_avenger_gunner",
                        Enabled = true,
                        VehicleId = 47736,
                        VehicleGuid = "e011f79995734d69a407a20bd8a20a48",
                        SeatIndex = 2,
                        Weapons = new List<WeaponSlotConfig>
                        {
                            new WeaponSlotConfig { SlotKey = "fim92_stinger", ItemId = 31014, DefaultFiremode = WeaponSlotConfig.SemiFiremode },
                            new WeaponSlotConfig { SlotKey = "m3p_50cal", ItemId = 34703, DefaultFiremode = WeaponSlotConfig.DefaultAutoFiremode }
                        }
                    },
                    new VehicleWeaponProfileConfig
                    {
                        ProfileId = "m1117_asv_gunner",
                        Enabled = true,
                        VehicleId = 33043,
                        VehicleGuid = "7f23df5ab1a049b89a8504edfe18e77e",
                        SeatIndex = 1,
                        Weapons = new List<WeaponSlotConfig>
                        {
                            new WeaponSlotConfig { SlotKey = "mk19_40mm", ItemId = 49704, DefaultFiremode = WeaponSlotConfig.DefaultAutoFiremode },
                            new WeaponSlotConfig { SlotKey = "m2hb_50cal", ItemId = 49712, DefaultFiremode = WeaponSlotConfig.DefaultAutoFiremode }
                        }
                    },
                    new VehicleWeaponProfileConfig
                    {
                        ProfileId = "ah1z_viper_gunner",
                        Enabled = true,
                        VehicleId = 12006,
                        VehicleGuid = "d339b41a1df8438bb173ed94dbe4072f",
                        SeatIndex = 1,
                        Weapons = new List<WeaponSlotConfig>
                        {
                            new WeaponSlotConfig { SlotKey = "m197_20mm", ItemId = 11940, DefaultFiremode = WeaponSlotConfig.DefaultAutoFiremode },
                            new WeaponSlotConfig { SlotKey = "agm114_hellfire", ItemId = 49705, DefaultFiremode = WeaponSlotConfig.SemiFiremode },
                            new WeaponSlotConfig { SlotKey = "aim9m_sidewinder", ItemId = 49706, DefaultFiremode = WeaponSlotConfig.SemiFiremode }
                        }
                    },
                    new VehicleWeaponProfileConfig
                    {
                        ProfileId = "ah64d_apache_gunner",
                        Enabled = true,
                        VehicleId = 47740,
                        VehicleGuid = "5fdc145b63c94de0abc88c7eec4e61cc",
                        SeatIndex = 1,
                        Weapons = new List<WeaponSlotConfig>
                        {
                            new WeaponSlotConfig { SlotKey = "m230_30mm", ItemId = 49702, DefaultFiremode = WeaponSlotConfig.DefaultAutoFiremode },
                            new WeaponSlotConfig { SlotKey = "agm114_hellfire", ItemId = 49705, DefaultFiremode = WeaponSlotConfig.SemiFiremode }
                        }
                    },
                    new VehicleWeaponProfileConfig
                    {
                        ProfileId = "bmd3k_gunner",
                        Enabled = true,
                        VehicleId = 24724,
                        VehicleGuid = "80b8168d00a14f94a3214b8620bb34bb",
                        SeatIndex = 1,
                        Weapons = new List<WeaponSlotConfig>
                        {
                            new WeaponSlotConfig { SlotKey = "2a42_30mm", ItemId = 15455, DefaultFiremode = WeaponSlotConfig.DefaultAutoFiremode },
                            new WeaponSlotConfig { SlotKey = "9m113_konkurs", ItemId = 49419, DefaultFiremode = WeaponSlotConfig.SemiFiremode },
                            new WeaponSlotConfig { SlotKey = "coax_pkt", ItemId = 49417, DefaultFiremode = WeaponSlotConfig.DefaultAutoFiremode },
                            new WeaponSlotConfig { SlotKey = "tucha_smoke", ItemId = 49432, DefaultFiremode = WeaponSlotConfig.SemiFiremode }
                        }
                    },
                    new VehicleWeaponProfileConfig
                    {
                        ProfileId = "bmp2_gunner",
                        Enabled = true,
                        VehicleId = 24725,
                        VehicleGuid = "272cb177f4b4481aa9d40ff09ec4f0cc",
                        SeatIndex = 1,
                        Weapons = new List<WeaponSlotConfig>
                        {
                            new WeaponSlotConfig { SlotKey = "2a42_30mm", ItemId = 15455, DefaultFiremode = WeaponSlotConfig.DefaultAutoFiremode },
                            new WeaponSlotConfig { SlotKey = "9m113_konkurs", ItemId = 49419, DefaultFiremode = WeaponSlotConfig.SemiFiremode },
                            new WeaponSlotConfig { SlotKey = "coax_pkt", ItemId = 49417, DefaultFiremode = WeaponSlotConfig.DefaultAutoFiremode },
                            new WeaponSlotConfig { SlotKey = "tucha_smoke", ItemId = 49432, DefaultFiremode = WeaponSlotConfig.SemiFiremode }
                        }
                    },
                    new VehicleWeaponProfileConfig
                    {
                        ProfileId = "bmp2d_gunner",
                        Enabled = true,
                        VehicleId = 24726,
                        VehicleGuid = "80cbc839f26e41bf994c4ddb6d6f6255",
                        SeatIndex = 1,
                        Weapons = new List<WeaponSlotConfig>
                        {
                            new WeaponSlotConfig { SlotKey = "2a42_30mm", ItemId = 15455, DefaultFiremode = WeaponSlotConfig.DefaultAutoFiremode },
                            new WeaponSlotConfig { SlotKey = "9m113_konkurs", ItemId = 49419, DefaultFiremode = WeaponSlotConfig.SemiFiremode },
                            new WeaponSlotConfig { SlotKey = "coax_pkt", ItemId = 49417, DefaultFiremode = WeaponSlotConfig.DefaultAutoFiremode },
                            new WeaponSlotConfig { SlotKey = "tucha_smoke", ItemId = 49432, DefaultFiremode = WeaponSlotConfig.SemiFiremode }
                        }
                    }
                }
            };
        }

        /// <summary>
        /// Resolves the best matching enabled profile for a vehicle seat.
        /// Exact <paramref name="vehicleGuid"/> match takes highest priority, falling back to <paramref name="vehicleId"/>.
        /// </summary>
        public VehicleWeaponProfileConfig FindMatchingProfile(Guid vehicleGuid, ushort vehicleId, byte seatIndex)
        {
            if (Profiles == null || Profiles.Count == 0)
            {
                return null;
            }

            VehicleWeaponProfileConfig idMatchWithoutGuid = null;
            VehicleWeaponProfileConfig idMatchFallback = null;

            for (var i = 0; i < Profiles.Count; i++)
            {
                var profile = Profiles[i];
                if (profile == null || !profile.Enabled || profile.SeatIndex != seatIndex ||
                    profile.Weapons == null || profile.Weapons.Count < 2)
                {
                    continue;
                }

                if (vehicleGuid != Guid.Empty &&
                    profile.ParsedVehicleGuid != Guid.Empty &&
                    profile.ParsedVehicleGuid == vehicleGuid)
                {
                    return profile;
                }

                if (vehicleId != 0 && profile.VehicleId == vehicleId)
                {
                    if (profile.ParsedVehicleGuid == Guid.Empty && idMatchWithoutGuid == null)
                    {
                        idMatchWithoutGuid = profile;
                    }
                    else if (idMatchFallback == null)
                    {
                        idMatchFallback = profile;
                    }
                }
            }

            return idMatchWithoutGuid ?? idMatchFallback;
        }
    }
}
