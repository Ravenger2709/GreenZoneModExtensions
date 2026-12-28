using System;
using System.Threading;

namespace GreenZone.ModExtensions.Modules.GuidedOrdnance
{
    /// <summary>
    /// Zero-reflection, zero-Harmony static bridge exposing handheld guided-ordnance classification
    /// and live shooter guidance state to external bot plugins (e.g. <c>UnturnedPvEBots</c>) under
    /// Contract v1 without requiring a compile-time assembly reference.
    /// </summary>
    public static class GuidedOrdnanceBotBridge
    {
        public const int TargetMaskGround = 1 << 0;      // Car, Train
        public const int TargetMaskSea = 1 << 1;         // Boat
        public const int TargetMaskHelicopter = 1 << 2;  // Helicopter, Blimp
        public const int TargetMaskPlane = 1 << 3;       // Plane

        private static BridgeBinding activeBinding;

        public static int ContractVersion => 1;

        public static bool IsReady()
        {
            var binding = Volatile.Read(ref activeBinding);
            return binding != null &&
                   binding.Coordinator != null &&
                   !binding.Coordinator.IsShutdown &&
                   binding.Coordinator.Config != null;
        }

        public static bool TryClassifyHandheldWeapon(
            ushort weaponItemId,
            out int targetMask,
            out bool isSam,
            out bool requiresLock,
            out bool allowTargetLock,
            out float lockDurationSeconds,
            out float minRangeMeters,
            out float maxRangeMeters,
            out float seekerHalfAngleDeg)
        {
            targetMask = 0;
            isSam = false;
            requiresLock = false;
            allowTargetLock = false;
            lockDurationSeconds = 0f;
            minRangeMeters = 0f;
            maxRangeMeters = 0f;
            seekerHalfAngleDeg = 0f;

            if (weaponItemId == 0)
            {
                return false;
            }

            var binding = Volatile.Read(ref activeBinding);
            if (binding == null ||
                binding.Coordinator == null ||
                binding.Coordinator.IsShutdown ||
                binding.Coordinator.Config == null)
            {
                return false;
            }

            var cfg = binding.Coordinator.Config;
            if (cfg.FindSmokeRule(weaponItemId) != null)
            {
                return false;
            }

            var probeSnapshot = binding.HandheldWeaponResolver != null
                ? binding.HandheldWeaponResolver(weaponItemId)
                : null;
            if (probeSnapshot != null && probeSnapshot.EquippedWeaponIsTurret)
            {
                return false;
            }

            var weaponGuid = probeSnapshot != null ? probeSnapshot.EquippedWeaponGuid : Guid.Empty;
            GuidedWeaponProfile profile = null;

            if (cfg.TryFindWeaponProfile(
                weaponItemId,
                weaponGuid,
                vehicleId: 0,
                vehicleGuid: Guid.Empty,
                isInVehicle: false,
                out var explicitProfile,
                out var matchedExplicitlyDisabled))
            {
                var classRule = cfg.GetClassRule(explicitProfile.WeaponClass);
                if (classRule != null && !classRule.Enabled)
                {
                    return false;
                }

                profile = explicitProfile;
            }
            else if (matchedExplicitlyDisabled)
            {
                return false;
            }
            else
            {
                if (HasVehicleOnlyExplicitProfile(cfg, weaponItemId, weaponGuid))
                {
                    return false;
                }

                if (probeSnapshot != null && cfg.AutoClassifyUnknownWeapons)
                {
                    GuidedWeaponClassifier.TryClassifyAuto(probeSnapshot, cfg, out profile);
                }
            }

            if (profile == null)
            {
                return false;
            }

            // Bridge exposes ONLY handheld guided weapons (AaManpads / AtHandheld), never vehicle turrets.
            if (profile.WeaponClass != GuidedWeaponClass.AaManpads &&
                profile.WeaponClass != GuidedWeaponClass.AtHandheld)
            {
                return false;
            }

            var effectiveFilter = cfg.GetEffectiveTargetFilter(profile);
            var resolvedMask = MapTargetFilterToMask(effectiveFilter);
            if (resolvedMask == 0)
            {
                return false;
            }

            var resolvedIsSam = profile.WeaponClass == GuidedWeaponClass.AaManpads;
            var resolvedAllowLock = cfg.GetEffectiveAllowTargetLock(profile);
            if ((resolvedIsSam || profile.GuidanceKind == WeaponGuidanceKind.SamAircraftOnly) && !resolvedAllowLock)
            {
                return false;
            }

            // CRITICAL: MANPADS (AaManpads) ALWAYS requires lock for bots even when live players have
            // AllowUnguidedShotWithoutLock = true, so a bot never wastes an unguided rocket before 6s lock.
            // Handheld ATGMs (AtHandheld) only require lock when the profile cannot fire without lock.
            var resolvedRequiresLock = resolvedIsSam ||
                (resolvedAllowLock &&
                 profile.RequireLockToGuide &&
                 !profile.AllowUnguidedShotWithoutLock);

            var resolvedLockDuration = cfg.GetEffectiveLockDurationSeconds(profile);
            var resolvedMinRange = SanitizeNonNegative(profile.MinRangeMeters);
            var resolvedMaxRange = ComputeEffectiveMaxRangeMeters(cfg, profile, resolvedMask, resolvedMinRange);
            var resolvedSeekerHalfAngle = SanitizeNonNegative(profile.SeekerConeHalfAngleDeg);

            targetMask = resolvedMask;
            isSam = resolvedIsSam;
            requiresLock = resolvedRequiresLock;
            allowTargetLock = resolvedAllowLock;
            lockDurationSeconds = resolvedLockDuration;
            minRangeMeters = resolvedMinRange;
            maxRangeMeters = resolvedMaxRange;
            seekerHalfAngleDeg = resolvedSeekerHalfAngle;
            return true;
        }

        public static bool TryGetShooterGuidanceState(
            ulong playerId,
            out ushort weaponItemId,
            out uint trackingVehicleInstanceId,
            out uint lockedVehicleInstanceId,
            out bool isAcquiring,
            out bool isLocked,
            out float lockProgress01,
            out bool hasActiveSaclosMissile,
            out bool blockedBySmoke)
        {
            weaponItemId = 0;
            trackingVehicleInstanceId = 0U;
            lockedVehicleInstanceId = 0U;
            isAcquiring = false;
            isLocked = false;
            lockProgress01 = 0f;
            hasActiveSaclosMissile = false;
            blockedBySmoke = false;

            if (playerId == 0UL)
            {
                return false;
            }

            var binding = Volatile.Read(ref activeBinding);
            if (binding == null ||
                binding.Coordinator == null ||
                binding.Coordinator.IsShutdown)
            {
                return false;
            }

            return binding.Coordinator.TryGetShooterGuidanceState(
                playerId,
                out weaponItemId,
                out trackingVehicleInstanceId,
                out lockedVehicleInstanceId,
                out isAcquiring,
                out isLocked,
                out lockProgress01,
                out hasActiveSaclosMissile,
                out blockedBySmoke);
        }

        internal static void Attach(
            GuidedOrdnanceCoordinator coordinator,
            Func<ushort, OrdnanceShooterSnapshot> handheldWeaponResolver = null)
        {
            if (coordinator == null || coordinator.IsShutdown || coordinator.Config == null)
            {
                Volatile.Write(ref activeBinding, null);
                return;
            }

            Volatile.Write(ref activeBinding, new BridgeBinding(coordinator, handheldWeaponResolver));
        }

        internal static void Detach(GuidedOrdnanceCoordinator coordinator = null)
        {
            if (coordinator == null)
            {
                Volatile.Write(ref activeBinding, null);
                return;
            }

            var current = Volatile.Read(ref activeBinding);
            if (current != null && ReferenceEquals(current.Coordinator, coordinator))
            {
                Interlocked.CompareExchange(ref activeBinding, null, current);
            }
        }

        internal static int MapTargetFilterToMask(GuidedTargetFilter filter)
        {
            return filter switch
            {
                GuidedTargetFilter.AircraftOnly =>
                    TargetMaskHelicopter | TargetMaskPlane,
                GuidedTargetFilter.GroundAndSeaOnly =>
                    TargetMaskGround | TargetMaskSea,
                GuidedTargetFilter.GroundAndHelicopters =>
                    TargetMaskGround | TargetMaskSea | TargetMaskHelicopter,
                GuidedTargetFilter.GroundAndAircraft =>
                    TargetMaskGround | TargetMaskSea | TargetMaskHelicopter | TargetMaskPlane,
                _ => 0
            };
        }

        private static bool HasVehicleOnlyExplicitProfile(
            GuidedOrdnanceConfig cfg,
            ushort weaponItemId,
            Guid weaponGuid)
        {
            var weapons = cfg.Weapons;
            if (weapons == null || weapons.Count == 0)
            {
                return false;
            }

            for (var i = 0; i < weapons.Count; i++)
            {
                var p = weapons[i];
                if (p == null)
                {
                    continue;
                }

                var weaponMatchesGuid = weaponGuid != Guid.Empty &&
                                        p.ParsedWeaponGuid != Guid.Empty &&
                                        p.ParsedWeaponGuid == weaponGuid;
                var weaponMatchesId = weaponItemId != 0 && p.WeaponItemId == weaponItemId;
                if (!weaponMatchesGuid && !weaponMatchesId)
                {
                    continue;
                }

                if (p.VehicleId != 0 || p.ParsedVehicleGuid != Guid.Empty)
                {
                    return true;
                }
            }

            return false;
        }

        private static float ComputeEffectiveMaxRangeMeters(
            GuidedOrdnanceConfig cfg,
            GuidedWeaponProfile profile,
            int targetMask,
            float minRangeMeters)
        {
            var maxRange = SanitizeNonNegative(profile.MaxRangeMeters);
            var allowsAir = (targetMask & (TargetMaskHelicopter | TargetMaskPlane)) != 0;
            var allowsGround = (targetMask & (TargetMaskGround | TargetMaskSea)) != 0;

            if (allowsAir && !allowsGround)
            {
                maxRange = ApplyPositiveCap(maxRange, cfg.MaxAircraftTargetLockRangeMeters);
            }
            else if (allowsGround && !allowsAir)
            {
                maxRange = ApplyPositiveCap(maxRange, cfg.MaxGroundTargetLockRangeMeters);
            }
            else if (allowsAir && allowsGround)
            {
                // Apply both global LOD caps conservatively so bots never attempt locks beyond
                // the ground target visibility cap enforced by GuidedOrdnanceCoordinator.
                maxRange = ApplyPositiveCap(maxRange, cfg.MaxGroundTargetLockRangeMeters);
                maxRange = ApplyPositiveCap(maxRange, cfg.MaxAircraftTargetLockRangeMeters);
            }

            return Math.Max(minRangeMeters, maxRange);
        }

        private static float ApplyPositiveCap(float currentMax, float cap)
        {
            if (cap > 0f && !float.IsNaN(cap) && !float.IsInfinity(cap))
            {
                return currentMax > 0f ? Math.Min(currentMax, cap) : cap;
            }

            return currentMax;
        }

        private static float SanitizeNonNegative(float value)
        {
            return (float.IsNaN(value) || float.IsInfinity(value) || value < 0f) ? 0f : value;
        }

        private sealed class BridgeBinding
        {
            public BridgeBinding(
                GuidedOrdnanceCoordinator coordinator,
                Func<ushort, OrdnanceShooterSnapshot> handheldWeaponResolver)
            {
                Coordinator = coordinator;
                HandheldWeaponResolver = handheldWeaponResolver;
            }

            public GuidedOrdnanceCoordinator Coordinator { get; }
            public Func<ushort, OrdnanceShooterSnapshot> HandheldWeaponResolver { get; }
        }
    }
}
