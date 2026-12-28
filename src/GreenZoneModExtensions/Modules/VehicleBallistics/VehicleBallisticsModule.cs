using System;
using GreenZone.ModExtensions.Contracts;
using GreenZone.ModExtensions.Core;
using SDG.Unturned;
using Steamworks;
using UnityEngine;

namespace GreenZone.ModExtensions.Modules.VehicleBallistics
{
    /// <summary>
    /// Feature module implementing generalized (zero-hardcoded-ID) ordnance damage multipliers against vehicles
    /// (HE -20%, AP +20%, SAM -20% vs ground armor / +20% vs aircraft, RPG &amp; ATGM no penalty)
    /// and configurable explosion protection for players seated inside armored vehicles.
    /// Uses strictly public Unturned SDK events (zero Harmony, zero reflection).
    /// </summary>
    public sealed class VehicleBallisticsModule : IModFeatureModule
    {
        public const string DefaultModuleId = "vehicle-ballistics";

        private readonly bool isEnabled;
        private readonly System.Random rng = new System.Random();
        private IModExtensionsHost host;
        private VehicleBallisticsConfig config;
        private VehicleBallisticsPolicy policy;
        private double elapsedSeconds;
        private double pruneAccumulator;
        private bool subscribed;

        public VehicleBallisticsModule(bool isEnabled = true)
        {
            this.isEnabled = isEnabled;
        }

        public string ModuleId => DefaultModuleId;

        public bool IsEnabled => isEnabled;

        public void Initialize(IModExtensionsHost host)
        {
            this.host = host ?? throw new ArgumentNullException(nameof(host));
            var store = new VehicleBallisticsConfigStore(host.PluginDirectory, ModuleId);
            config = store.LoadOrCreate(host);
            policy = new VehicleBallisticsPolicy(config);
            elapsedSeconds = 0d;
            pruneAccumulator = 0d;
            SubscribeEvents();

            var crew = config.CrewExplosionProtection;
            host.LogInfo(
                ModuleId,
                $"Initialized: multipliers={config.EnableOrdnanceMultipliers} (HE={config.HeVehicleDamageMultiplier:0.00}, AP={config.ApVehicleDamageMultiplier:0.00}, SAM_armor={config.SamArmorDamageMultiplier:0.00}, SAM_air={config.SamAircraftDamageMultiplier:0.00}, ATGM={config.AtgmVehicleDamageMultiplier:0.00}, RPG={config.RpgVehicleDamageMultiplier:0.00}), crewExplosionProtection={crew.Enabled} (armoredOnly={crew.ProtectOnlyArmoredVehicles}, intactMult={crew.CrewExplosionDamageMultiplier:0.00}, lowHpThresh={crew.LowHealthSpallThresholdPercent:0.#}%, lowHpMult={crew.LowHealthCrewExplosionDamageMultiplier:0.00}, spallBleed={crew.SpallBleedingChance:P0}, spallBones={crew.SpallBrokenBonesChance:P0}).");
        }

        public void Shutdown()
        {
            UnsubscribeEvents();
            policy?.Reset();
            policy = null;
            config = null;
            host = null;
        }

        public void OnFixedTick(float deltaTime)
        {
            if (policy == null)
            {
                return;
            }

            var dt = deltaTime > 0f && !float.IsNaN(deltaTime) ? deltaTime : 0f;
            elapsedSeconds += dt;
            pruneAccumulator += dt;
            if (pruneAccumulator >= 10d)
            {
                pruneAccumulator = 0d;
                policy.PruneExpired(elapsedSeconds);
            }
        }

        private void SubscribeEvents()
        {
            if (subscribed)
            {
                return;
            }

            UseableGun.onBulletSpawned += OnBulletSpawned;
            UseableGun.onBulletHit += OnBulletHit;
            UseableGun.onProjectileSpawned += OnProjectileSpawned;
            VehicleManager.onDamageVehicleRequested += OnDamageVehicleRequested;
            DamageTool.damagePlayerRequested += OnDamagePlayerRequested;
            Provider.onServerDisconnected += OnPlayerDisconnected;
            subscribed = true;
        }

        private void UnsubscribeEvents()
        {
            if (!subscribed)
            {
                return;
            }

            UseableGun.onBulletSpawned -= OnBulletSpawned;
            UseableGun.onBulletHit -= OnBulletHit;
            UseableGun.onProjectileSpawned -= OnProjectileSpawned;
            VehicleManager.onDamageVehicleRequested -= OnDamageVehicleRequested;
            DamageTool.damagePlayerRequested -= OnDamagePlayerRequested;
            Provider.onServerDisconnected -= OnPlayerDisconnected;
            subscribed = false;
        }

        private void OnBulletSpawned(UseableGun gun, BulletInfo bullet)
        {
            CaptureShot(gun, bullet?.magazineAsset, isProjectile: false);
        }

        private void OnBulletHit(UseableGun gun, BulletInfo bullet, InputInfo hit, ref bool shouldAllow)
        {
            if (!shouldAllow)
            {
                return;
            }

            // Re-capture on exact impact frame so magazineAsset matches this specific bullet even if player reloaded/switched mid-flight.
            CaptureShot(gun, bullet?.magazineAsset, isProjectile: false);
        }

        private void OnProjectileSpawned(UseableGun gun, GameObject projectile)
        {
            CaptureShot(gun, ResolveEquippedMagazine(gun?.player), isProjectile: true);
        }

        private void CaptureShot(UseableGun gun, ItemMagazineAsset explicitMagazine, bool isProjectile)
        {
            if (policy == null || gun?.player == null)
            {
                return;
            }

            var player = gun.player;
            if (!SyntheticPlayerGuard.TryResolveRealPlayer(player, out var steamId))
            {
                return;
            }

            var gunAsset = gun.equippedGunAsset;
            var magAsset = explicitMagazine ?? ResolveEquippedMagazine(player);
            var isTurret = (player.equipment != null && player.equipment.isTurret) ||
                (gunAsset != null && gunAsset.isTurret);
            var isRocket = isProjectile || (gunAsset != null && gunAsset.action == EAction.Rocket);

            var descriptor = new FiredShotDescriptor(
                gunItemId: gunAsset?.id ?? 0,
                gunAssetName: gunAsset?.name ?? string.Empty,
                gunDisplayName: gunAsset?.itemName ?? string.Empty,
                magazineItemId: magAsset?.id ?? 0,
                magazineAssetName: magAsset?.name ?? string.Empty,
                magazineDisplayName: magAsset?.itemName ?? string.Empty,
                isTurretWeapon: isTurret,
                isMagazineExplosive: magAsset != null && magAsset.isExplosive,
                isRocketAction: isRocket);

            if (isProjectile)
            {
                policy.RecordProjectileShot(steamId, descriptor, elapsedSeconds);
            }
            else
            {
                policy.RecordBulletShot(steamId, descriptor, elapsedSeconds);
            }
        }

        private void OnDamageVehicleRequested(
            CSteamID instigatorSteamID,
            InteractableVehicle vehicle,
            ref ushort pendingTotalDamage,
            ref bool canRepair,
            ref bool shouldAllow,
            EDamageOrigin damageOrigin)
        {
            if (!shouldAllow || pendingTotalDamage == 0 || policy == null || vehicle?.asset == null)
            {
                return;
            }

            var originKind = ClassifyOrigin(damageOrigin);
            var shot = ResolveShotForInstigator(instigatorSteamID, originKind);
            var isArmored = !vehicle.asset.isVulnerable;
            var engineName = vehicle.asset.engine.ToString();

            var eval = policy.EvaluateVehicleDamage(
                pendingTotalDamage,
                shot,
                originKind,
                engineName,
                isArmored);

            if (eval.AdjustedDamage != pendingTotalDamage)
            {
                var before = pendingTotalDamage;
                pendingTotalDamage = eval.AdjustedDamage;
                if (pendingTotalDamage == 0)
                {
                    shouldAllow = false;
                }

                if (config != null && config.LogAdjustments)
                {
                    host?.LogInfo(
                        ModuleId,
                        $"Scaled vehicle damage: {eval.Category} (x{eval.Multiplier:0.00}) {before} -> {pendingTotalDamage} on vehicle={vehicle.asset.id}({engineName}, armored={isArmored}) [gun={shot.GunItemId}, mag={shot.MagazineItemId}, origin={damageOrigin}].");
                }
            }
        }

        private void OnDamagePlayerRequested(ref DamagePlayerParameters parameters, ref bool shouldAllow)
        {
            if (!shouldAllow || policy == null || parameters.player == null)
            {
                return;
            }

            var player = parameters.player;
            if (!SyntheticPlayerGuard.TryResolveRealPlayer(player, out var targetSteamId))
            {
                return;
            }

            var vehicle = player.movement?.getVehicle();
            if (vehicle?.asset == null)
            {
                return;
            }

            var maxHp = vehicle.asset.health;
            var healthPct = maxHp > 0 ? (vehicle.health * 100f / maxHp) : 0f;
            // Only drop armor protection when the vehicle has actually exploded (not merely knocked to 0 HP earlier in the same OverlapSphere frame).
            var isDestroyed = vehicle.isExploded ||
                (parameters.cause == EDeathCause.VEHICLE && (vehicle.isDead || vehicle.health == 0));
            var isArmored = !vehicle.asset.isVulnerable;
            var seatIndex = ResolveSeatIndex(vehicle, player);

            var decision = policy.EvaluateCrewExplosionProtection(
                vehicleAssetId: vehicle.asset.id,
                vehicleIsArmored: isArmored,
                vehicleIsDestroyed: isDestroyed,
                vehicleHealthPercent: healthPct,
                seatIndex: seatIndex,
                deathCauseName: parameters.cause.ToString(),
                bleedingRoll: rng.NextDouble(),
                brokenBonesRoll: rng.NextDouble(),
                vehicleHatchOpen: vehicle.sirensOn,
                playerId: targetSteamId,
                nowSeconds: elapsedSeconds,
                vehicleAssetName: vehicle.asset.name,
                vehicleDisplayName: vehicle.asset.vehicleName);

            if (!decision.IsProtected)
            {
                return;
            }

            if (decision.ShouldBlock)
            {
                shouldAllow = false;
                parameters.damage = 0f;
                if (decision.SuppressBleeding)
                {
                    parameters.bleedingModifier = DamagePlayerParameters.Bleeding.Never;
                }
                if (decision.SuppressBrokenBones)
                {
                    parameters.bonesModifier = DamagePlayerParameters.Bones.None;
                }
            }
            else
            {
                // Compensate for Unturned's pre-applied passengerExplosionArmor in parameters.times so spall damage & injuries actually apply!
                parameters.damage = VehicleBallisticsPolicy.ComputeCompensatedCrewDamage(
                    parameters.damage,
                    parameters.times,
                    vehicle.asset.passengerExplosionArmor,
                    decision.DamageMultiplier);

                if (decision.InflictBleeding)
                {
                    parameters.bleedingModifier = DamagePlayerParameters.Bleeding.Always;
                }
                else if (decision.SuppressBleeding)
                {
                    parameters.bleedingModifier = DamagePlayerParameters.Bleeding.Never;
                }

                if (decision.InflictBrokenBones)
                {
                    parameters.bonesModifier = DamagePlayerParameters.Bones.Always;
                }
                else if (decision.SuppressBrokenBones)
                {
                    parameters.bonesModifier = DamagePlayerParameters.Bones.None;
                }
            }

            if (config != null && config.LogAdjustments)
            {
                host?.LogInfo(
                    ModuleId,
                    $"Crew explosion protection: cause={parameters.cause}, vehicle={vehicle.asset.id}(hp={healthPct:0.#}%, seat={seatIndex}), lowHpSpall={decision.IsLowHealthSpall}, blocked={decision.ShouldBlock}, mult={decision.DamageMultiplier:0.00}, bleed={decision.InflictBleeding}, bones={decision.InflictBrokenBones}.");
            }
        }

        private FiredShotDescriptor ResolveShotForInstigator(CSteamID instigatorSteamID, BallisticsDamageOriginKind originKind)
        {
            if (instigatorSteamID != CSteamID.Nil &&
                policy.TryGetRecentShot(instigatorSteamID.m_SteamID, originKind, elapsedSeconds, out var recent))
            {
                return recent;
            }

            if (instigatorSteamID == CSteamID.Nil ||
                !SyntheticPlayerGuard.TryFindRealPlayer(instigatorSteamID.m_SteamID, out var player))
            {
                return FiredShotDescriptor.Empty;
            }

            var gunAsset = player.equipment?.asset as ItemGunAsset;
            if (gunAsset == null)
            {
                return FiredShotDescriptor.Empty;
            }

            var magAsset = ResolveEquippedMagazine(player);
            return new FiredShotDescriptor(
                gunItemId: gunAsset.id,
                gunAssetName: gunAsset.name ?? string.Empty,
                gunDisplayName: gunAsset.itemName ?? string.Empty,
                magazineItemId: magAsset?.id ?? 0,
                magazineAssetName: magAsset?.name ?? string.Empty,
                magazineDisplayName: magAsset?.itemName ?? string.Empty,
                isTurretWeapon: player.equipment.isTurret || gunAsset.isTurret,
                isMagazineExplosive: magAsset != null && magAsset.isExplosive,
                isRocketAction: gunAsset.action == EAction.Rocket);
        }

        private static ItemMagazineAsset ResolveEquippedMagazine(Player player)
        {
            var state = player?.equipment?.state;
            if (state == null || state.Length < 10)
            {
                return null;
            }

            var magId = BitConverter.ToUInt16(state, 8);
            if (magId == 0)
            {
                return null;
            }

            return Assets.find(EAssetType.ITEM, magId) as ItemMagazineAsset;
        }

        private static int ResolveSeatIndex(InteractableVehicle vehicle, Player player)
        {
            var passengers = vehicle?.passengers;
            if (passengers == null || player == null)
            {
                return -1;
            }

            for (var i = 0; i < passengers.Length; i++)
            {
                if (passengers[i]?.player?.player == player)
                {
                    return i;
                }
            }

            return -1;
        }

        private static BallisticsDamageOriginKind ClassifyOrigin(EDamageOrigin origin)
        {
            return origin switch
            {
                EDamageOrigin.Useable_Gun => BallisticsDamageOriginKind.UseableGun,
                EDamageOrigin.Bullet_Explosion => BallisticsDamageOriginKind.BulletExplosion,
                EDamageOrigin.Rocket_Explosion => BallisticsDamageOriginKind.RocketExplosion,
                EDamageOrigin.Grenade_Explosion => BallisticsDamageOriginKind.GrenadeOrCharge,
                EDamageOrigin.Charge_Explosion => BallisticsDamageOriginKind.GrenadeOrCharge,
                EDamageOrigin.Charge_Self_Destruct => BallisticsDamageOriginKind.GrenadeOrCharge,
                EDamageOrigin.Trap_Explosion => BallisticsDamageOriginKind.GrenadeOrCharge,
                _ => BallisticsDamageOriginKind.Other
            };
        }

        private void OnPlayerDisconnected(CSteamID steamId)
        {
            // Keep in-flight rocket/bullet shot descriptors until RecentShotWindowSeconds expires so trade-kills/disconnects
            // retain exact ordnance multipliers; only clear per-player spall injury cooldown.
            policy?.ClearPlayerSpallCooldown(steamId.m_SteamID);
        }
    }
}
