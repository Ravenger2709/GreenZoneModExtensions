using System;
using System.Collections.Generic;
using GreenZone.ModExtensions.Contracts;
using GreenZone.ModExtensions.Modules.VehicleBallistics;
using GreenZone.ModExtensions.Modules.VehicleRaidProtection;
using GreenZone.PlayerSessions;

namespace GreenZone.ModExtensions.Modules.GuidedOrdnance
{
    /// <summary>
    /// Deterministic, engine-independent core state machine and physics coordinator for:
    /// <list type="bullet">
    ///   <item><description>Aircraft-only SAM acquisition (8.0s IRL timer, instant reset on LOS/cone/smoke/flare loss, USA vs RU audio, digital closing brackets vs audio-only).</description></item>
    ///   <item><description>ATGM guided mode on <c>SHIFT</c> (SACLOS server-authoritative steering + digital HUD + smoke disruption).</description></item>
    ///   <item><description>Helicopter IR flares on <c>X</c> (all current and future helicopters, breaks lock &amp; decoys incoming SAMs).</description></item>
    ///   <item><description>Smoke-screen countermeasure clouds (3D6 Tucha / M257) breaking both SAM and ATGM tracking.</description></item>
    /// </list>
    /// </summary>
    public sealed class GuidedOrdnanceCoordinator
    {
        public const float DefaultFlareRippleIntervalSeconds = 0.11f;

        private readonly GuidedOrdnanceConfig config;
        private readonly IGuidedOrdnanceWorldAdapter adapter;
        private readonly IModExtensionsHost host;
        private readonly string moduleId;

        private readonly Dictionary<ulong, ShooterGuidanceSession> sessions =
            new Dictionary<ulong, ShooterGuidanceSession>();

        private readonly Dictionary<AutoClassifyCacheKey, GuidedWeaponProfile> autoClassifiedCache =
            new Dictionary<AutoClassifyCacheKey, GuidedWeaponProfile>(32);

        private readonly Dictionary<uint, HelicopterFlareState> helicopterFlares =
            new Dictionary<uint, HelicopterFlareState>();

        private readonly Dictionary<uint, HelicopterWarningTimers> helicopterWarningTimers =
            new Dictionary<uint, HelicopterWarningTimers>();

        private readonly Dictionary<uint, GroundWarningTimers> groundWarningTimers =
            new Dictionary<uint, GroundWarningTimers>();

        private readonly HashSet<ulong> notifiedGroundAtgmPairs = new HashSet<ulong>();

        private readonly List<ActiveGuidedMissile> activeMissiles = new List<ActiveGuidedMissile>();
        private readonly List<ActiveSmokeCloud> activeSmokeClouds = new List<ActiveSmokeCloud>();
        private readonly List<PendingSmokeBurst> pendingSmokeBursts = new List<PendingSmokeBurst>();
        private readonly List<ActiveFlareDecoy> activeFlares = new List<ActiveFlareDecoy>();

        private readonly Dictionary<uint, float> smokeSalvoCooldownByVehicle = new Dictionary<uint, float>();
        private readonly Dictionary<uint, Vec3> prevVehiclePositions = new Dictionary<uint, Vec3>();
        private readonly Dictionary<uint, Vec3> computedVehicleVelocities = new Dictionary<uint, Vec3>();
        private readonly Dictionary<uint, TrackedVehicleSnapshot> lastVehiclesById = new Dictionary<uint, TrackedVehicleSnapshot>();
        private readonly Dictionary<uint, TrackedVehicleSnapshot> vehiclesByIdScratch = new Dictionary<uint, TrackedVehicleSnapshot>(64);
        private readonly Dictionary<ulong, OrdnanceShooterSnapshot> shootersByIdScratch = new Dictionary<ulong, OrdnanceShooterSnapshot>(32);
        private readonly Dictionary<ulong, CachedAimRaycast> aimRaycastCacheScratch = new Dictionary<ulong, CachedAimRaycast>(16);
        private readonly HashSet<uint> inboundTargetsScratch = new HashSet<uint>();
        private readonly HashSet<ulong> evaluatedMissileFlarePairs = new HashSet<ulong>();
        private readonly List<uint> staleVehicleKeysScratch = new List<uint>();
        private readonly List<ulong> stalePairKeysScratch = new List<ulong>();
        private readonly List<ulong> staleSessionsScratch = new List<ulong>();
        private readonly List<uint> smokeCooldownKeysScratch = new List<uint>();

        private ulong nextEntityId = 1UL;
        private double simClockSeconds;
        private volatile bool isShutdown;

        public GuidedOrdnanceCoordinator(
            GuidedOrdnanceConfig config,
            IGuidedOrdnanceWorldAdapter adapter,
            IModExtensionsHost host = null,
            string moduleId = "guided-ordnance")
        {
            this.config = config ?? throw new ArgumentNullException(nameof(config));
            this.adapter = adapter ?? throw new ArgumentNullException(nameof(adapter));
            this.host = host;
            this.moduleId = string.IsNullOrWhiteSpace(moduleId) ? "guided-ordnance" : moduleId;
        }

        public GuidedOrdnanceConfig Config => config;
        public bool IsShutdown => isShutdown;
        public IReadOnlyList<ActiveGuidedMissile> ActiveMissiles => activeMissiles;
        public IReadOnlyList<ActiveSmokeCloud> ActiveSmokeClouds => activeSmokeClouds;
        public IReadOnlyList<ActiveFlareDecoy> ActiveFlares => activeFlares;

        /// <summary>Gets current flare ammo remaining for a helicopter instance (or default max if untouched).</summary>
        public int GetRemainingFlares(uint vehicleInstanceId)
        {
            if (helicopterFlares.TryGetValue(vehicleInstanceId, out var state))
            {
                return state.RemainingCartridges;
            }

            return config.Flares != null ? config.Flares.MaxCartridges : 0;
        }

        /// <summary>Gets a read-only view of a shooter's current SAM lock progress in seconds (0 if none).</summary>
        public float GetPlayerLockElapsedSeconds(ulong playerId)
        {
            return sessions.TryGetValue(playerId, out var s) ? s.LockElapsedSeconds : 0f;
        }

        /// <summary>Returns whether a shooter currently has a completed SAM lock.</summary>
        public bool IsPlayerLocked(ulong playerId)
        {
            return sessions.TryGetValue(playerId, out var s) && s.IsLocked && s.LockedTargetVehicleId != 0;
        }

        /// <summary>Returns whether a shooter currently has ATGM guided mode active.</summary>
        public bool IsPlayerAtgmGuidedActive(ulong playerId)
        {
            return sessions.TryGetValue(playerId, out var s) && s.AtgmGuidedModeActive;
        }

        /// <summary>
        /// Queries live guidance / lock / SACLOS / smoke-occlusion state for <paramref name="playerId"/>.
        /// Returns <see langword="false"/> when the shooter has no active lock/acquisition/smoke session
        /// and no active manual SACLOS missile in flight.
        /// </summary>
        public bool TryGetShooterGuidanceState(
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

            if (isShutdown || playerId == 0UL)
            {
                return false;
            }

            var hasSaclos = HasActiveSaclosMissileForShooter(playerId, out var saclosWeaponItemId);
            var hasSession = sessions.TryGetValue(playerId, out var session) &&
                             session != null &&
                             !string.IsNullOrEmpty(session.ActiveProfileId);

            if (!hasSession && !hasSaclos)
            {
                return false;
            }

            if (hasSession)
            {
                var locked = session.IsLocked && session.LockedTargetVehicleId != 0U;
                var trackingId = locked
                    ? (session.TargetVehicleId != 0U ? session.TargetVehicleId : session.LockedTargetVehicleId)
                    : session.TargetVehicleId;
                var acquiring = !locked && trackingId != 0U;
                var smokeBlocked = !locked && !acquiring && session.BlockedBySmoke;

                if (!locked && !acquiring && !smokeBlocked && !hasSaclos)
                {
                    return false;
                }

                float progress = 0f;
                if (locked)
                {
                    progress = 1f;
                }
                else if (acquiring && session.RequiredLockDurationSeconds > 0f)
                {
                    var raw = session.LockElapsedSeconds / session.RequiredLockDurationSeconds;
                    if (!float.IsNaN(raw) && !float.IsInfinity(raw))
                    {
                        progress = Math.Max(0f, Math.Min(1f, raw));
                    }
                }

                weaponItemId = session.ActiveContext.WeaponItemId != 0
                    ? session.ActiveContext.WeaponItemId
                    : saclosWeaponItemId;
                trackingVehicleInstanceId = trackingId;
                lockedVehicleInstanceId = locked ? session.LockedTargetVehicleId : 0U;
                isAcquiring = acquiring;
                isLocked = locked;
                lockProgress01 = progress;
                hasActiveSaclosMissile = hasSaclos;
                blockedBySmoke = smokeBlocked;
                return true;
            }

            weaponItemId = saclosWeaponItemId;
            hasActiveSaclosMissile = true;
            return true;
        }

        /// <summary>Advances locks, flares, smoke clouds, and in-flight guided missiles by <paramref name="deltaTime"/>.</summary>
        public void OnFixedTick(float deltaTime)
        {
            if (isShutdown || !adapter.IsWorldLoaded || deltaTime <= 0f || float.IsNaN(deltaTime) || float.IsInfinity(deltaTime))
            {
                return;
            }

            // Clamp large hitch deltas to keep simulation stable.
            var dt = Math.Min(deltaTime, 0.25f);
            simClockSeconds += dt;
            aimRaycastCacheScratch.Clear();

            UpdateSmokeClouds(dt);
            UpdatePendingSmokeBursts(dt);
            UpdateSmokeSalvoCooldowns(dt);
            UpdateFlareDecoys(dt);

            var shooters = adapter.GetActiveShooters() ?? Array.Empty<OrdnanceShooterSnapshot>();
            var vehicles = adapter.GetTrackedVehicles() ?? Array.Empty<TrackedVehicleSnapshot>();

            UpdateFlareCooldowns(shooters, dt);

            var vehiclesById = vehiclesByIdScratch;
            vehiclesById.Clear();
            for (var i = 0; i < vehicles.Count; i++)
            {
                var v = vehicles[i];
                if (v != null && v.InstanceId != 0 && !v.IsDead && v.HealthFraction01 > 0f)
                {
                    // P1-4 + P2: Compute true world velocity from position delta with EMA smoothing (alpha=0.25)
                    // to avoid network packet jitter on lead pursuit while handling kinematic client aircraft!
                    if (prevVehiclePositions.TryGetValue(v.InstanceId, out var prevPos) && dt > 1e-4f)
                    {
                        var rawVel = (v.Position - prevPos) * (1f / dt);
                        var smoothedVel = computedVehicleVelocities.TryGetValue(v.InstanceId, out var prevVel)
                            ? (prevVel * 0.75f) + (rawVel * 0.25f)
                            : rawVel;
                        computedVehicleVelocities[v.InstanceId] = smoothedVel;
                        if (v.Velocity.SqrMagnitude < 0.01f && smoothedVel.SqrMagnitude > 0.01f)
                        {
                            v.Velocity = smoothedVel;
                        }
                    }

                    prevVehiclePositions[v.InstanceId] = v.Position;
                    vehiclesById[v.InstanceId] = v;
                }
            }

            // P2: Prune vehicles that disappeared from snapshot (unoccupied ground armor / despawned aircraft)
            // so re-entering later never triggers a bogus velocity spike!
            staleVehicleKeysScratch.Clear();
            foreach (var vid in prevVehiclePositions.Keys)
            {
                if (!vehiclesById.ContainsKey(vid))
                {
                    staleVehicleKeysScratch.Add(vid);
                }
            }

            for (var i = 0; i < staleVehicleKeysScratch.Count; i++)
            {
                var staleId = staleVehicleKeysScratch[i];
                prevVehiclePositions.Remove(staleId);
                computedVehicleVelocities.Remove(staleId);
            }

            lastVehiclesById.Clear();
            foreach (var kvp in vehiclesById)
            {
                lastVehiclesById[kvp.Key] = kvp.Value;
            }

            // Advance any in-progress 0.11s flare dispenser ripples from LIVE aircraft hull pose BEFORE processing new keypresses
            // so a newly pressed salvo always dispenses Cartridge #0 at t = 0.00s and queues remaining cartridges for subsequent ticks!
            UpdatePendingFlareRipples(shooters, vehiclesById, dt);

            var shootersById = shootersByIdScratch;
            shootersById.Clear();
            for (var i = 0; i < shooters.Count; i++)
            {
                var sh = shooters[i];
                if (sh == null || sh.PlayerId == 0)
                {
                    continue;
                }

                shootersById[sh.PlayerId] = sh;
                ProcessShooterTick(sh, vehicles, vehiclesById, dt);
            }

            PruneInactiveSessions(shootersById);
            UpdateActiveMissiles(shootersById, vehiclesById, dt);
            UpdateHelicopterCockpitWarnings(vehiclesById, dt);
            UpdateGroundAtgmWarnings(shootersById, vehiclesById, dt);
        }

        /// <summary>
        /// Called when a player fires a projectile (intercepted from <c>UseableGun.onProjectileSpawned</c>).
        /// Returns <see langword="true"/> if the coordinator took authoritative server-side control of the missile
        /// (meaning the vanilla unsteered projectile should be suppressed/destroyed).
        /// </summary>
        public bool OnProjectileFired(
            OrdnanceShooterSnapshot shooter,
            Vec3 muzzlePosition,
            Vec3 launchDirection,
            out ulong spawnedMissileId)
        {
            spawnedMissileId = 0UL;
            if (shooter == null || shooter.PlayerId == 0 || !shooter.IsAlive)
            {
                return false;
            }

            // 1. Check if the weapon is a smoke screen launcher (3D6 Tucha / M257 NATO smoke).
            var smokeRule = config.FindSmokeRule(shooter.EquippedWeaponId);
            if (smokeRule != null)
            {
                RegisterSmokeSalvoFromLauncher(shooter, smokeRule, muzzlePosition, launchDirection);
                return false; // Keep vanilla smoke grenades flying visually!
            }

            // 2. Resolve guided SAM or ATGM profile (explicit override OR zero-ID class auto-classifier).
            var profile = ResolveWeaponProfile(shooter);
            if (profile == null)
            {
                return false;
            }

            var fireContext = new ShooterContextKey(
                shooter.VehicleInstanceId,
                shooter.SeatIndex,
                shooter.EquippedWeaponId,
                profile.ProfileId);

            sessions.TryGetValue(shooter.PlayerId, out var session);
            // A3: Validate session context BEFORE reading IsLocked / AtgmGuidedModeActive so a weapon/seat/vehicle
            // change between FixedTick and OnProjectileFired can NEVER inherit a stale lock or ATGM latch!
            var contextMatches = session != null && session.ActiveContext.Equals(fireContext);
            if (session != null && !contextMatches)
            {
                if (!string.IsNullOrEmpty(session.ActiveProfileId))
                {
                    DropActiveAtgmGuidanceForShooter(shooter.PlayerId);
                }

                ClearSessionHudAndLock(session);
                session.LockedOrTrackedTargetDistanceMeters = null;
                session.ActiveContext = fireContext;
                session.ActiveProfileId = profile.ProfileId;
                session.ActiveVehicleInstanceId = shooter.VehicleInstanceId;
                session.ActiveGuidanceKind = profile.GuidanceKind;
                session.AtgmGuidedModeActive = false;
                session.AtgmLockInputEngaged = false;
                session.GuidanceToggleLatch = false;
            }

            var dir = launchDirection.SqrMagnitude > 1e-6f ? launchDirection.Normalized : shooter.AimForward.Normalized;
            if (dir.SqrMagnitude < 1e-6f)
            {
                dir = Vec3.Forward;
            }

            if (profile.GuidanceKind == WeaponGuidanceKind.SamAircraftOnly)
            {
                var hasLock = contextMatches &&
                              config.GetEffectiveAllowTargetLock(profile) &&
                              session != null &&
                              session.IsLocked &&
                              session.LockedTargetVehicleId != 0;
                if (!hasLock && !profile.AllowUnguidedShotWithoutLock)
                {
                    return false;
                }

                var missile = CreateMissile(shooter, profile, muzzlePosition, dir);
                missile.IsGuidanceActive = hasLock;
                missile.TargetVehicleInstanceId = hasLock ? session.LockedTargetVehicleId : 0U;
                activeMissiles.Add(missile);
                spawnedMissileId = missile.MissileId;

                if (hasLock)
                {
                    NotifyTargetPilotLaunchWarning(session.LockedTargetVehicleId, isSam: true);
                }

                // Always reset lock and silence seeker/lock audio immediately on SAM fire.
                if (session != null)
                {
                    ResetLock(session);
                }

                EmitMissileTrailEffect(missile);
                return true;
            }

            if (profile.GuidanceKind == WeaponGuidanceKind.AtgmSaclos)
            {
                var guidedActive = config.AtgmDefaultBeamRiding ||
                                   !profile.RequireGuidanceKeyForAtgm ||
                                   (contextMatches && session != null && session.AtgmGuidedModeActive);
                if (session == null && guidedActive)
                {
                    session = new ShooterGuidanceSession(shooter.PlayerId)
                    {
                        IsSyntheticPlayer = IsSyntheticShooter(shooter),
                        ActiveContext = fireContext,
                        ActiveProfileId = profile.ProfileId,
                        ActiveVehicleInstanceId = shooter.VehicleInstanceId,
                        ActiveGuidanceKind = profile.GuidanceKind,
                        AtgmGuidedModeActive = true
                    };
                    sessions[shooter.PlayerId] = session;
                }
                else if (session != null && guidedActive && !session.AtgmGuidedModeActive)
                {
                    session.IsSyntheticPlayer = IsSyntheticShooter(shooter);
                    session.AtgmGuidedModeActive = true;
                }

                var hasLock = contextMatches &&
                              config.GetEffectiveAllowTargetLock(profile) &&
                              session != null &&
                              session.AtgmLockInputEngaged &&
                              session.IsLocked &&
                              session.LockedTargetVehicleId != 0;
                var missile = CreateMissile(shooter, profile, muzzlePosition, dir);
                missile.IsGuidanceActive = guidedActive || hasLock;
                missile.TargetVehicleInstanceId = hasLock ? session.LockedTargetVehicleId : 0U;
                activeMissiles.Add(missile);
                spawnedMissileId = missile.MissileId;

                if (hasLock)
                {
                    NotifyTargetPilotLaunchWarning(session.LockedTargetVehicleId, isSam: false);
                    ResetLock(session);
                }
                else if (session != null)
                {
                    StopSessionAudio(session);
                }

                EmitMissileTrailEffect(missile);
                return true;
            }

            return false;
        }

        /// <summary>Explicitly registers a volumetric smoke cloud at an impact or burst position.</summary>
        public ActiveSmokeCloud RegisterSmokeCloud(
            uint sourceVehicleInstanceId,
            Vec3 center,
            float radiusMeters,
            float durationSeconds,
            bool breaksSamLock = true,
            bool breaksAtgmGuidance = true)
        {
            var cloud = new ActiveSmokeCloud
            {
                CloudId = nextEntityId++,
                SourceVehicleInstanceId = sourceVehicleInstanceId,
                Center = center,
                RadiusMeters = Math.Max(1f, radiusMeters),
                RemainingSeconds = Math.Max(0.5f, durationSeconds),
                BreaksSamLock = breaksSamLock,
                BreaksAtgmGuidance = breaksAtgmGuidance
            };
            activeSmokeClouds.Add(cloud);
            return cloud;
        }

        /// <summary>Deploys an IR flare salvo from a helicopter (pilot/co-pilot seats only, relative to vehicle hull).</summary>
        public bool TryDeployHelicopterFlares(OrdnanceShooterSnapshot shooter)
        {
            var flareCfg = config.Flares;
            if (!CanOperateFlares(shooter, flareCfg))
            {
                return false;
            }

            if (!helicopterFlares.TryGetValue(shooter.VehicleInstanceId, out var state))
            {
                state = new HelicopterFlareState(flareCfg.MaxCartridges);
                helicopterFlares[shooter.VehicleInstanceId] = state;
            }

            if (state.CooldownRemainingSeconds > 0f)
            {
                return false;
            }

            if (state.RemainingCartridges <= 0)
            {
                if (!IsSyntheticShooter(shooter))
                {
                    adapter.NotifyPlayer(shooter.PlayerId, "IR Flares depleted (rearming...).");
                }
                return false;
            }

            var count = Math.Min(Math.Max(1, flareCfg.FlaresPerSalvo), state.RemainingCartridges);
            state.RemainingCartridges -= count;
            state.CooldownRemainingSeconds = Math.Max(0.25f, flareCfg.SalvoCooldownSeconds);
            state.LockSuppressionRemainingSeconds = Math.Max(
                state.LockSuppressionRemainingSeconds,
                Math.Max(0f, flareCfg.FlareLockSuppressionSeconds));

            // Resolve live hull pose and forward velocity (never player camera free-look!).
            var hullPos = shooter.VehiclePosition.SqrMagnitude > 1e-4f ? shooter.VehiclePosition : shooter.AimOrigin;
            var forward = shooter.VehicleForward.SqrMagnitude > 1e-6f ? shooter.VehicleForward.Normalized
                : (shooter.AimForward.SqrMagnitude > 1e-6f ? shooter.AimForward.Normalized : Vec3.Forward);
            var up = shooter.VehicleUp.SqrMagnitude > 1e-6f ? shooter.VehicleUp.Normalized : Vec3.Up;
            var right = shooter.VehicleRight.SqrMagnitude > 1e-6f ? shooter.VehicleRight.Normalized
                : Vec3.Cross(up, forward).Normalized;
            if (right.SqrMagnitude < 1e-6f)
            {
                right = new Vec3(1f, 0f, 0f);
            }

            var hullVel = shooter.VehicleVelocity;
            if (hullVel.SqrMagnitude < 0.01f &&
                lastVehiclesById.TryGetValue(shooter.VehicleInstanceId, out var liveVeh) &&
                liveVeh.Velocity.SqrMagnitude >= 0.01f)
            {
                hullVel = liveVeh.Velocity;
            }
            else if (hullVel.SqrMagnitude < 0.01f &&
                     computedVehicleVelocities.TryGetValue(shooter.VehicleInstanceId, out var derivedVel) &&
                     derivedVel.SqrMagnitude >= 0.01f)
            {
                hullVel = derivedVel;
            }

            // Dispense Cartridge #0 immediately at t = 0.00s from live starboard cheek (+1) and queue remaining
            // cartridges onto a 0.11s staggered ripple so every flare pops flush from the moving aircraft!
            var salvoId = nextEntityId++;
            DispenseSingleFlareCartridge(
                shooter.VehicleInstanceId,
                salvoId,
                side: 1f,
                hullPos,
                forward,
                right,
                up,
                hullVel,
                flareCfg,
                playAudio: true);

            state.ActiveSalvoId = salvoId;
            state.RemainingRippleCount = Math.Max(0, count - 1);
            state.RippleTimerSeconds = DefaultFlareRippleIntervalSeconds;
            state.NextRippleSide = -1f;
            state.LastHullPos = hullPos;
            state.LastHullForward = forward;
            state.LastHullRight = right;
            state.LastHullUp = up;
            state.LastHullVelocity = hullVel;

            // P1-2: Immediately break active IR SAM locks acquiring or locked onto this aircraft at t = 0.00s —
            // NEVER break optical/laser ATGM locks (FlaresCanDecoy == false)!
            if (flareCfg.BreaksActiveSamLock)
            {
                foreach (var kvp in sessions)
                {
                    var s = kvp.Value;
                    if ((s.TargetVehicleId == shooter.VehicleInstanceId || s.LockedTargetVehicleId == shooter.VehicleInstanceId) &&
                        s.ActiveFlaresCanDecoy)
                    {
                        var hudWasOpen = s.HudOpen;
                        var isSamMode = s.ActiveGuidanceKind == WeaponGuidanceKind.SamAircraftOnly;
                        var requiredLock = s.RequiredLockDurationSeconds;
                        ResetLock(s);
                        s.FlareDecoyedHudRemainingSeconds = 1.5f;
                        if (!s.IsSyntheticPlayer)
                        {
                            adapter.NotifyPlayer(s.PlayerId, "[ПВО/ГСН] Цель сбросила захват тепловыми ловушками!");
                            if (hudWasOpen && isSamMode)
                            {
                                var decoyedHud = new HudBracketState
                                {
                                    IsVisible = true,
                                    Mode = WeaponGuidanceKind.SamAircraftOnly,
                                    IsAcquiring = false,
                                    IsLocked = false,
                                    LockProgress01 = 0f,
                                    LockElapsedSeconds = 0f,
                                    LockDurationSeconds = requiredLock,
                                    BracketStageIndex = 0,
                                    SectorCol = HudBracketState.GridColumns / 2,
                                    SectorRow = HudBracketState.GridRows / 2,
                                    TargetName = "DECOYED",
                                    StatusText = "DECOYED (FLARES)"
                                };
                                adapter.UpdateTargetingHud(s.PlayerId, decoyedHud);
                            }
                        }
                    }
                }
            }

            // Low-flares cockpit alert when flares drop to threshold or empty!
            if (!IsSyntheticShooter(shooter))
            {
                var warnCfg = config.HelicopterWarnings;
                if (warnCfg != null && warnCfg.Enabled && state.RemainingCartridges <= warnCfg.LowFlaresThreshold)
                {
                    adapter.TriggerPlayerAudioCue(shooter.PlayerId, warnCfg.LowFlaresEffectId, OrdnanceAudioCue.HeliLowFlaresAlert);
                }

                adapter.NotifyPlayer(shooter.PlayerId, $"Flares deployed ({state.RemainingCartridges}/{flareCfg.MaxCartridges} left).");
            }
            return true;
        }

        private void DispenseSingleFlareCartridge(
            uint vehicleInstanceId,
            ulong salvoId,
            float side,
            Vec3 hullPos,
            Vec3 forward,
            Vec3 right,
            Vec3 up,
            Vec3 hullVel,
            HelicopterFlareConfig flareCfg,
            bool playAudio)
        {
            // Flush alternating port/starboard cheek dispenser origin (±0.92m lateral, -0.35m below hull, +0.08s velocity lead).
            var flarePos = hullPos + (hullVel * 0.08f) - (forward * 1.45f) + (right * (side * 0.92f)) - (up * 0.35f);

            // Velocity-compensated outward-downward ejection vector (leans with live aircraft motion + ±right + -0.65*up).
            var flareVel = (hullVel * 0.60f) + (right * (side * 14.5f)) - (up * 9.4f) - (forward * 2.5f);

            var decoy = new ActiveFlareDecoy
            {
                FlareId = nextEntityId++,
                SalvoId = salvoId,
                SourceVehicleInstanceId = vehicleInstanceId,
                Position = flarePos,
                Velocity = flareVel,
                RemainingSeconds = Math.Max(0.5f, flareCfg.DecoyLifetimeSeconds),
                DecoyRadiusMeters = Math.Max(5f, flareCfg.DecoyRadiusMeters)
            };
            activeFlares.Add(decoy);

            if (flareCfg.FlareVisualEffectId != 0)
            {
                // Send reliable so pilot, crew, and SAM gunners up to 1200m never miss decoy visual bursts!
                adapter.TriggerWorldEffect(flareCfg.FlareVisualEffectId, flarePos, flareVel.Normalized, 1200f, reliable: true);
            }

            if (playAudio && flareCfg.FlareAudioEffectId != 0)
            {
                adapter.TriggerWorldEffect(flareCfg.FlareAudioEffectId, hullPos, -forward, 450f, reliable: true);
            }
        }

        /// <summary>Rearms helicopter flare cartridges (e.g. at helipad/rearm zone).</summary>
        public void RearmHelicopterFlares(uint vehicleInstanceId)
        {
            if (vehicleInstanceId != 0 && config.Flares != null)
            {
                helicopterFlares[vehicleInstanceId] = new HelicopterFlareState(config.Flares.MaxCartridges);
            }
        }

        /// <summary>Cleans up state for a destroyed or removed vehicle.</summary>
        public void OnVehicleDestroyed(uint vehicleInstanceId)
        {
            if (vehicleInstanceId == 0)
            {
                return;
            }

            helicopterFlares.Remove(vehicleInstanceId);
            helicopterWarningTimers.Remove(vehicleInstanceId);
            groundWarningTimers.Remove(vehicleInstanceId);
            smokeSalvoCooldownByVehicle.Remove(vehicleInstanceId);
            prevVehiclePositions.Remove(vehicleInstanceId);
            computedVehicleVelocities.Remove(vehicleInstanceId);
            lastVehiclesById.Remove(vehicleInstanceId);
            PruneGroundWarningPairsForVehicle(vehicleInstanceId);
            foreach (var kvp in sessions)
            {
                if (kvp.Value.TargetVehicleId == vehicleInstanceId || kvp.Value.LockedTargetVehicleId == vehicleInstanceId)
                {
                    ResetLock(kvp.Value);
                }
            }

            // Immediately cease homing on any in-flight missile locked onto this destroyed/exploded vehicle.
            // Preserve TargetVehicleInstanceId so P1-3 manual SACLOS reacquire cannot hijack a broken target-lock missile.
            for (var i = 0; i < activeMissiles.Count; i++)
            {
                var m = activeMissiles[i];
                if (m.TargetVehicleInstanceId == vehicleInstanceId)
                {
                    m.IsGuidanceActive = false;
                }
            }
        }

        /// <summary>Cleans up session, audio, and HUD for a disconnected or dead player.</summary>
        public void OnPlayerRemoved(ulong playerId)
        {
            if (sessions.TryGetValue(playerId, out var session))
            {
                StopSessionAudio(session);
                if (session.HudOpen && !session.IsSyntheticPlayer)
                {
                    adapter.ClearTargetingHud(playerId);
                }

                if (session.LrfOpen && !session.IsSyntheticPlayer)
                {
                    adapter.ClearLaserRangefinderHud(playerId);
                }

                sessions.Remove(playerId);
            }
        }

        /// <summary>Shuts down the coordinator and clears all active audio and HUDs.</summary>
        public void Shutdown()
        {
            isShutdown = true;
            GuidedOrdnanceBotBridge.Detach(this);

            foreach (var kvp in sessions)
            {
                StopSessionAudio(kvp.Value);
                if (kvp.Value.HudOpen && !kvp.Value.IsSyntheticPlayer)
                {
                    adapter.ClearTargetingHud(kvp.Key);
                }

                if (kvp.Value.LrfOpen && !kvp.Value.IsSyntheticPlayer)
                {
                    adapter.ClearLaserRangefinderHud(kvp.Key);
                }
            }

            sessions.Clear();
            autoClassifiedCache.Clear();
            helicopterFlares.Clear();
            helicopterWarningTimers.Clear();
            groundWarningTimers.Clear();
            notifiedGroundAtgmPairs.Clear();
            evaluatedMissileFlarePairs.Clear();
            smokeSalvoCooldownByVehicle.Clear();
            prevVehiclePositions.Clear();
            computedVehicleVelocities.Clear();
            lastVehiclesById.Clear();
            activeMissiles.Clear();
            activeSmokeClouds.Clear();
            pendingSmokeBursts.Clear();
            activeFlares.Clear();
        }

        /// <summary>
        /// Projects a 3D target point onto the digital sight's discrete <c>7x5</c> bracket grid
        /// and maps lock progress <c>[0..1]</c> to closing square-bracket stage <c>[0..7]</c>.
        /// </summary>
        public static void ComputeHudBrackets(
            Vec3 aimOrigin,
            Vec3 aimForward,
            Vec3 aimUp,
            Vec3 aimRight,
            Vec3 targetPos,
            float sightFovDegrees,
            float lockProgress01,
            bool isLocked,
            out int stageIndex,
            out int sectorCol,
            out int sectorRow)
        {
            var clamped = Math.Max(0f, Math.Min(1f, lockProgress01));
            stageIndex = isLocked
                ? HudBracketState.BracketStageCount - 1
                : Math.Min(HudBracketState.BracketStageCount - 2, (int)Math.Floor(clamped * (HudBracketState.BracketStageCount - 1)));

            var toTarget = (targetPos - aimOrigin).Normalized;
            var fwd = aimForward.Normalized;
            var right = aimRight.SqrMagnitude > 1e-6f ? aimRight.Normalized : Vec3.Cross(Vec3.Up, fwd).Normalized;
            var up = aimUp.SqrMagnitude > 1e-6f ? aimUp.Normalized : Vec3.Cross(fwd, right).Normalized;

            var zProj = Math.Max(0.05f, Vec3.Dot(toTarget, fwd));
            var xAngleDeg = (float)(Math.Atan2(Vec3.Dot(toTarget, right), zProj) * (180.0 / Math.PI));
            var yAngleDeg = (float)(Math.Atan2(Vec3.Dot(toTarget, up), zProj) * (180.0 / Math.PI));

            var halfFov = Math.Max(4f, sightFovDegrees * 0.5f);
            var nx = Math.Max(-1f, Math.Min(1f, xAngleDeg / halfFov));
            var ny = Math.Max(-1f, Math.Min(1f, yAngleDeg / (halfFov * 0.72f)));

            sectorCol = (int)Math.Round(((nx + 1f) * 0.5f) * (HudBracketState.GridColumns - 1));
            sectorRow = (int)Math.Round(((1f - ny) * 0.5f) * (HudBracketState.GridRows - 1));
            sectorCol = Math.Max(0, Math.Min(HudBracketState.GridColumns - 1, sectorCol));
            sectorRow = Math.Max(0, Math.Min(HudBracketState.GridRows - 1, sectorRow));
        }

        /// <summary>Formats a Laser Rangefinder measurement as <c>LRF 0642M</c> or <c>LRF ----M</c> when out of range / sky.</summary>
        public static string FormatLaserRangefinderText(float? distanceMeters, float maxRangeMeters, int roundingStepMeters = 1)
        {
            if (!distanceMeters.HasValue)
            {
                return "LRF ----M";
            }

            var d = distanceMeters.Value;
            if (float.IsNaN(d) || float.IsInfinity(d) || d <= 0f || d > maxRangeMeters)
            {
                return "LRF ----M";
            }

            var step = Math.Max(1, roundingStepMeters);
            var rounded = (int)Math.Round(d / step) * step;
            rounded = Math.Max(1, Math.Min(9999, rounded));
            return $"LRF {rounded:0000}M";
        }

        private void ProcessShooterTick(
            OrdnanceShooterSnapshot shooter,
            IReadOnlyList<TrackedVehicleSnapshot> vehicles,
            Dictionary<uint, TrackedVehicleSnapshot> vehiclesById,
            float dt)
        {
            if (!sessions.TryGetValue(shooter.PlayerId, out var session))
            {
                session = new ShooterGuidanceSession(shooter.PlayerId);
                sessions[shooter.PlayerId] = session;
            }

            session.IsSyntheticPlayer = IsSyntheticShooter(shooter);

            if (!shooter.IsAlive)
            {
                ClearSessionHudAndLock(session);
                ClearSessionLrf(session);
                session.PrevFlareKeyDown = false;
                session.PrevGuidanceKeyDown = false;
                return;
            }

            var effectiveFlareLabel = !string.IsNullOrWhiteSpace(shooter.EffectiveFlareKeyLabel)
                ? shooter.EffectiveFlareKeyLabel
                : (config.FlareKey?.ToDisplayName() ?? "SPACE");
            session.EffectiveFlareKeyLabel = effectiveFlareLabel;

            // Rising-edge helicopter/plane flare deployment (default SPACE / Jump or custom key).
            if (shooter.FlareKeyDown && !session.PrevFlareKeyDown)
            {
                TryDeployHelicopterFlares(shooter);
            }
            session.PrevFlareKeyDown = shooter.FlareKeyDown;

            var profile = ResolveWeaponProfile(shooter);

            if (profile == null)
            {
                // Seamless V-switch handling (pilot Seat_0 or gunner Seat_1): switching from SAM/ATGM to cannon/Hydra
                // immediately clears HUD/lock and drops active ATGM guidance cleanly!
                if (!string.IsNullOrEmpty(session.ActiveProfileId))
                {
                    DropActiveAtgmGuidanceForShooter(shooter.PlayerId);
                }

                ClearSessionHudAndLock(session);
                session.LockedOrTrackedTargetDistanceMeters = null;
                session.RequiredLockDurationSeconds = 0f;
                session.ActiveContext = default;
                session.ActiveProfileId = string.Empty;
                session.ActiveVehicleInstanceId = shooter.VehicleInstanceId;
                session.AtgmGuidedModeActive = false;
                session.AtgmLockInputEngaged = false;
                session.GuidanceToggleLatch = false;
                session.PrevGuidanceKeyDown = shooter.GuidanceKeyDown;
                ProcessLaserRangefinder(shooter, session, isDigitalGuidedWeapon: false, dt);
                return;
            }

            var currentContext = new ShooterContextKey(
                shooter.VehicleInstanceId,
                shooter.SeatIndex,
                shooter.EquippedWeaponId,
                profile.ProfileId);

            if (!session.ActiveContext.Equals(currentContext))
            {
                if (!string.IsNullOrEmpty(session.ActiveProfileId))
                {
                    DropActiveAtgmGuidanceForShooter(shooter.PlayerId);
                }

                // P2-3 + A3: Close any open DigitalBrackets HUD cleanly when switching vehicle/seat/weapon/profile.
                ClearSessionHudAndLock(session);
                session.LockedOrTrackedTargetDistanceMeters = null;
                session.ActiveContext = currentContext;
                session.ActiveProfileId = profile.ProfileId;
                session.ActiveVehicleInstanceId = shooter.VehicleInstanceId;
                session.ActiveGuidanceKind = profile.GuidanceKind;
                session.AtgmGuidedModeActive = false;
                session.AtgmLockInputEngaged = false;
                session.GuidanceToggleLatch = false;
            }

            var adsOnly = profile.AutoAcquireOnAds && profile.IgnoreGuidanceKeyWhenAdsOnly;
            var keyGuidanceEngaged = adsOnly ? false : EvaluateGuidanceKey(session, profile, shooter.GuidanceKeyDown);
            var adsGuidanceEngaged = (profile.AutoAcquireOnAds || session.IsSyntheticPlayer) && shooter.IsAimingDownSights;
            var guidanceEngaged = keyGuidanceEngaged || adsGuidanceEngaged;
            session.PrevGuidanceKeyDown = shooter.GuidanceKeyDown;
            session.LockedOrTrackedTargetDistanceMeters = null;

            if (profile.GuidanceKind == WeaponGuidanceKind.SamAircraftOnly)
            {
                ProcessSamAcquisition(shooter, session, profile, guidanceEngaged, vehicles, vehiclesById, dt);
            }
            else if (profile.GuidanceKind == WeaponGuidanceKind.AtgmSaclos)
            {
                ProcessAtgmMode(shooter, session, profile, guidanceEngaged, vehicles, vehiclesById, dt);
            }

            ProcessLaserRangefinder(
                shooter,
                session,
                isDigitalGuidedWeapon: profile.HudMode == GuidanceHudMode.DigitalBrackets,
                dt);
        }

        private bool EvaluateGuidanceKey(ShooterGuidanceSession session, GuidedWeaponProfile profile, bool keyDown)
        {
            var isToggle = (profile.GuidanceKind == WeaponGuidanceKind.AtgmSaclos && profile.AtgmToggleGuidanceOnPress)
                || (config.GuidanceKey != null && config.GuidanceKey.ToggleMode);
            if (isToggle)
            {
                if (keyDown && !session.PrevGuidanceKeyDown)
                {
                    session.GuidanceToggleLatch = !session.GuidanceToggleLatch;
                }

                return session.GuidanceToggleLatch;
            }

            return keyDown;
        }

        private void ProcessSamAcquisition(
            OrdnanceShooterSnapshot shooter,
            ShooterGuidanceSession session,
            GuidedWeaponProfile profile,
            bool guidanceEngaged,
            IReadOnlyList<TrackedVehicleSnapshot> vehicles,
            Dictionary<uint, TrackedVehicleSnapshot> vehiclesById,
            float dt)
        {
            ResolveWeaponHudTitles(profile, out var weaponTitle, out var shortCallout);
            var requiredLock = config.GetEffectiveLockDurationSeconds(profile);
            session.RequiredLockDurationSeconds = requiredLock;

            if (!guidanceEngaged || !config.GetEffectiveAllowTargetLock(profile))
            {
                session.FlareDecoyedHudRemainingSeconds = 0f;
                ResetLock(session);
                if (!session.IsSyntheticPlayer && profile.HudMode == GuidanceHudMode.DigitalBrackets)
                {
                    var standbyHud = new HudBracketState
                    {
                        IsVisible = true,
                        Mode = WeaponGuidanceKind.SamAircraftOnly,
                        IsAcquiring = false,
                        IsLocked = false,
                        LockProgress01 = 0f,
                        LockElapsedSeconds = 0f,
                        LockDurationSeconds = requiredLock,
                        BracketStageIndex = -1,
                        SectorCol = -1,
                        SectorRow = -1,
                        TargetName = weaponTitle,
                        StatusText = $"{shortCallout} READY"
                    };
                    if (adapter.UpdateTargetingHud(shooter.PlayerId, standbyHud))
                    {
                        session.HudOpen = true;
                    }
                }
                else if (session.HudOpen)
                {
                    if (!session.IsSyntheticPlayer)
                    {
                        adapter.ClearTargetingHud(shooter.PlayerId);
                    }
                    session.HudOpen = false;
                }

                return;
            }

            session.ActiveFlaresCanDecoy = config.GetEffectiveFlaresCanDecoy(profile);

            // Validate existing target first; if ANY condition breaks -> IMMEDIATE RESET to 0 (Requirement #1 & #6)!
            TrackedVehicleSnapshot candidate = null;
            var obscuredBySmoke = false;

            if (session.TargetVehicleId != 0)
            {
                if (vehiclesById.TryGetValue(session.TargetVehicleId, out var currentTarget))
                {
                    // Two-cone IRL seeker physics:
                    // - While acquiring (0..6s/2s): must stay inside acquisition cone.
                    // - Once locked (uncaged seeker): gimbal tracks target up to TrackingGimbalHalfAngleDeg (e.g. ±38° on AIM-9M),
                    //   but flying behind the aircraft (>38°) or behind terrain/building/smoke drops lock IMMEDIATELY!
                    var allowedHalfAngle = session.IsLocked
                        ? Math.Max(profile.SeekerConeHalfAngleDeg, profile.TrackingGimbalHalfAngleDeg)
                        : profile.SeekerConeHalfAngleDeg;

                    if (IsValidLockTarget(shooter, profile, currentTarget, allowedHalfAngle, out var smokeBlocked))
                    {
                        candidate = currentTarget;
                    }
                    else
                    {
                        obscuredBySmoke = smokeBlocked;
                        ResetLock(session);
                    }
                }
                else
                {
                    ResetLock(session);
                }
            }

            if (candidate == null)
            {
                candidate = FindBestLockTarget(shooter, profile, vehicles, out var anySmokeBlocked);
                if (anySmokeBlocked)
                {
                    obscuredBySmoke = true;
                }

                if (candidate != null)
                {
                    session.TargetVehicleId = candidate.InstanceId;
                    session.LockElapsedSeconds = 0f;
                    session.IsLocked = false;
                    session.LockedTargetVehicleId = 0U;
                }
            }

            if (session.FlareDecoyedHudRemainingSeconds > 0f)
            {
                session.FlareDecoyedHudRemainingSeconds = Math.Max(0f, session.FlareDecoyedHudRemainingSeconds - dt);
            }

            if (candidate == null)
            {
                // Seeker active, scanning sky with no valid aircraft inside cone -> ensure no lingering lock/beep audio.
                session.BlockedBySmoke = obscuredBySmoke;
                StopSessionAudio(session);
                session.AudioPulseTimer = 0f;
                if (!session.IsSyntheticPlayer && profile.HudMode == GuidanceHudMode.DigitalBrackets)
                {
                    var searchHud = new HudBracketState
                    {
                        IsVisible = true,
                        Mode = WeaponGuidanceKind.SamAircraftOnly,
                        IsAcquiring = false,
                        IsLocked = false,
                        ObscuredBySmoke = obscuredBySmoke,
                        LockProgress01 = 0f,
                        LockElapsedSeconds = 0f,
                        LockDurationSeconds = requiredLock,
                        BracketStageIndex = 0,
                        SectorCol = HudBracketState.GridColumns / 2,
                        SectorRow = HudBracketState.GridRows / 2,
                        TargetName = weaponTitle,
                        StatusText = session.FlareDecoyedHudRemainingSeconds > 0f
                            ? "DECOYED (FLARES)"
                            : (obscuredBySmoke ? "OBSCURED (SMOKE)" : "SCANNING AIR")
                    };
                    if (adapter.UpdateTargetingHud(shooter.PlayerId, searchHud))
                    {
                        session.HudOpen = true;
                    }
                }
                else if (session.HudOpen)
                {
                    if (!session.IsSyntheticPlayer)
                    {
                        adapter.ClearTargetingHud(shooter.PlayerId);
                    }
                    session.HudOpen = false;
                }

                return;
            }

            session.FlareDecoyedHudRemainingSeconds = 0f;
            session.BlockedBySmoke = false;

            // Accumulate IRL lock timer (handheld 6s default / vehicle FCS 2s default).
            session.LockElapsedSeconds = Math.Min(requiredLock, session.LockElapsedSeconds + dt);
            var progress = session.LockElapsedSeconds / requiredLock;
            var justLocked = false;

            if (!session.IsLocked && session.LockElapsedSeconds >= requiredLock)
            {
                session.IsLocked = true;
                session.LockedTargetVehicleId = candidate.InstanceId;
                justLocked = true;
            }

            // Clean zero-overlap seeker beeps ("пик-пик-пик") -> single steady lock tone ("пииииииик").
            UpdateLockAudio(session, profile.Faction, session.IsLocked, justLocked, dt);

            // Emit immediate reliable cockpit RWR / СПО-15 threat warning audio + throttled chat alert to targeted aircraft crew!
            EmitAircraftRwrWarning(session, candidate, progress, justLocked, dt);

            // Digital HUD closing square brackets ONLY on electronic sights (NOT on Igla/Stinger iron sights!).
            if (!session.IsSyntheticPlayer && profile.HudMode == GuidanceHudMode.DigitalBrackets)
            {
                ComputeHudBrackets(
                    shooter.AimOrigin,
                    shooter.AimForward,
                    shooter.AimUp,
                    shooter.AimRight,
                    candidate.Position,
                    profile.SightFovDegrees,
                    progress,
                    session.IsLocked,
                    out var stage,
                    out var col,
                    out var row);

                var dist = Vec3.Distance(shooter.AimOrigin, candidate.Position);
                session.LockedOrTrackedTargetDistanceMeters = dist;
                var hud = new HudBracketState
                {
                    IsVisible = true,
                    Mode = WeaponGuidanceKind.SamAircraftOnly,
                    IsAcquiring = !session.IsLocked,
                    IsLocked = session.IsLocked,
                    LockProgress01 = progress,
                    LockElapsedSeconds = session.LockElapsedSeconds,
                    LockDurationSeconds = requiredLock,
                    BracketStageIndex = stage,
                    SectorCol = col,
                    SectorRow = row,
                    TargetName = string.IsNullOrWhiteSpace(candidate.DisplayName) ? "AIRCRAFT" : candidate.DisplayName,
                    TargetDistanceMeters = dist,
                    // Distance lives EXCLUSIVELY in unified LrfRangeText; red LOCK · SHOOT pill replaces SCANNING AIR on lock (zero ETA/TOF!).
                    StatusText = session.IsLocked ? "LOCK · SHOOT" : "SCANNING AIR"
                };
                if (adapter.UpdateTargetingHud(shooter.PlayerId, hud))
                {
                    session.HudOpen = true;
                }
            }
            else if (session.HudOpen)
            {
                if (!session.IsSyntheticPlayer)
                {
                    adapter.ClearTargetingHud(shooter.PlayerId);
                }
                session.HudOpen = false;
            }
        }

        private void ProcessAtgmMode(
            OrdnanceShooterSnapshot shooter,
            ShooterGuidanceSession session,
            GuidedWeaponProfile profile,
            bool guidanceEngaged,
            IReadOnlyList<TrackedVehicleSnapshot> vehicles,
            Dictionary<uint, TrackedVehicleSnapshot> vehiclesById,
            float dt)
        {
            ResolveWeaponHudTitles(profile, out var weaponTitle, out var shortCallout);
            session.AtgmLockInputEngaged = guidanceEngaged;
            session.AtgmGuidedModeActive = config.AtgmDefaultBeamRiding || !profile.RequireGuidanceKeyForAtgm || guidanceEngaged;

            if (!session.AtgmLockInputEngaged)
            {
                ResetLock(session);
            }

            var hasMissile = HasActiveMissileForShooter(
                shooter.PlayerId,
                shooter.VehicleInstanceId,
                shooter.SeatIndex,
                shooter.EquippedWeaponId,
                profile.ProfileId,
                WeaponGuidanceKind.AtgmSaclos);
            var requiredLock = config.GetEffectiveLockDurationSeconds(profile);
            session.RequiredLockDurationSeconds = requiredLock;
            TrackedVehicleSnapshot lockCandidate = null;
            var lockSmokeBlocked = false;

            if (session.AtgmLockInputEngaged && config.GetEffectiveAllowTargetLock(profile))
            {
                session.ActiveFlaresCanDecoy = config.GetEffectiveFlaresCanDecoy(profile);
                if (session.TargetVehicleId != 0)
                {
                    if (vehiclesById.TryGetValue(session.TargetVehicleId, out var currentTarget))
                    {
                        var allowedHalfAngle = session.IsLocked
                            ? Math.Max(profile.SeekerConeHalfAngleDeg, profile.TrackingGimbalHalfAngleDeg)
                            : profile.SeekerConeHalfAngleDeg;

                        if (IsValidLockTarget(shooter, profile, currentTarget, allowedHalfAngle, out var smokeBlocked))
                        {
                            lockCandidate = currentTarget;
                        }
                        else
                        {
                            lockSmokeBlocked = smokeBlocked;
                            ResetLock(session);
                        }
                    }
                    else
                    {
                        ResetLock(session);
                    }
                }

                if (lockCandidate == null)
                {
                    lockCandidate = FindBestLockTarget(shooter, profile, vehicles, out var anySmokeBlocked);
                    if (anySmokeBlocked)
                    {
                        lockSmokeBlocked = true;
                    }

                    if (lockCandidate != null)
                    {
                        session.TargetVehicleId = lockCandidate.InstanceId;
                        session.LockElapsedSeconds = 0f;
                        session.IsLocked = false;
                        session.LockedTargetVehicleId = 0U;
                    }
                }

                if (lockCandidate != null)
                {
                    session.BlockedBySmoke = false;
                    session.LockElapsedSeconds = Math.Min(requiredLock, session.LockElapsedSeconds + dt);
                    var progress = session.LockElapsedSeconds / requiredLock;
                    var justLocked = false;

                    if (!session.IsLocked && session.LockElapsedSeconds >= requiredLock)
                    {
                        session.IsLocked = true;
                        session.LockedTargetVehicleId = lockCandidate.InstanceId;
                        justLocked = true;
                    }

                    UpdateLockAudio(session, profile.Faction, session.IsLocked, justLocked, dt);

                    // If a ground ATGM locks an aircraft (e.g. hovering helicopter), warn aircraft crew via immediate cockpit RWR / СПО-15!
                    EmitAircraftRwrWarning(session, lockCandidate, progress, justLocked, dt);

                    if (!session.IsSyntheticPlayer && profile.HudMode == GuidanceHudMode.DigitalBrackets)
                    {
                        ComputeHudBrackets(
                            shooter.AimOrigin,
                            shooter.AimForward,
                            shooter.AimUp,
                            shooter.AimRight,
                            lockCandidate.Position,
                            profile.SightFovDegrees,
                            progress,
                            session.IsLocked,
                            out var stage,
                            out var col,
                            out var row);

                        var dist = Vec3.Distance(shooter.AimOrigin, lockCandidate.Position);
                        session.LockedOrTrackedTargetDistanceMeters = dist;
                        var hud = new HudBracketState
                        {
                            IsVisible = true,
                            Mode = WeaponGuidanceKind.AtgmSaclos,
                            IsGuidedModeActive = true,
                            HasActiveMissileInFlight = hasMissile,
                            IsAcquiring = !session.IsLocked,
                            IsLocked = session.IsLocked,
                            LockProgress01 = progress,
                            LockElapsedSeconds = session.LockElapsedSeconds,
                            LockDurationSeconds = requiredLock,
                            BracketStageIndex = stage,
                            SectorCol = col,
                            SectorRow = row,
                            TargetName = string.IsNullOrWhiteSpace(lockCandidate.DisplayName) ? "TARGET" : lockCandidate.DisplayName,
                            TargetDistanceMeters = dist,
                            // Distance lives EXCLUSIVELY in unified LrfRangeText; red LOCK · SHOOT pill replaces SCANNING GND on lock (zero ETA/TOF!).
                            StatusText = session.IsLocked ? "LOCK · SHOOT" : "SCANNING GND"
                        };
                        if (adapter.UpdateTargetingHud(shooter.PlayerId, hud))
                        {
                            session.HudOpen = true;
                        }
                    }
                    else if (session.HudOpen)
                    {
                        if (!session.IsSyntheticPlayer)
                        {
                            adapter.ClearTargetingHud(shooter.PlayerId);
                        }
                        session.HudOpen = false;
                    }

                    return;
                }
                else
                {
                    // No lock target in sight: keep ADS silent (zero spurious beeps while scouting through optics).
                    StopSessionAudio(session);
                }
            }
            else
            {
                StopSessionAudio(session);
            }

            var showDigitalSaclosHud = session.AtgmLockInputEngaged || hasMissile ||
                                       (!config.AtgmDefaultBeamRiding && profile.RequireGuidanceKeyForAtgm && session.AtgmGuidedModeActive);

            var aimPoint = showDigitalSaclosHud
                ? GetCachedAimPoint(shooter, ComputeMissileFlightRangeMeters(profile))
                : shooter.AimOrigin + (shooter.AimForward.Normalized * 200f);

            var smokeObscured = lockSmokeBlocked ||
                                (showDigitalSaclosHud &&
                                 IsSegmentObscuredBySmoke(shooter.AimOrigin, aimPoint, checkSam: false, checkAtgm: true));
            session.BlockedBySmoke = smokeObscured;

            if (!session.IsSyntheticPlayer && profile.HudMode == GuidanceHudMode.DigitalBrackets)
            {
                if (showDigitalSaclosHud)
                {
                    var dist = Vec3.Distance(shooter.AimOrigin, aimPoint);
                    var hud = new HudBracketState
                    {
                        IsVisible = true,
                        Mode = WeaponGuidanceKind.AtgmSaclos,
                        IsGuidedModeActive = session.AtgmGuidedModeActive,
                        HasActiveMissileInFlight = hasMissile,
                        ObscuredBySmoke = smokeObscured,
                        IsLocked = false,
                        LockDurationSeconds = requiredLock,
                        BracketStageIndex = hasMissile ? 6 : 0,
                        SectorCol = HudBracketState.GridColumns / 2,
                        SectorRow = HudBracketState.GridRows / 2,
                        TargetName = weaponTitle,
                        TargetDistanceMeters = dist,
                        // Unified LRF displays the range; bottom status pill shows clean state ONLY (zero distance / zero flight time!).
                        StatusText = smokeObscured
                            ? "OBSCURED (SMOKE)"
                            : (hasMissile ? "SACLOS GUIDING" : "SCANNING GND")
                    };
                    if (adapter.UpdateTargetingHud(shooter.PlayerId, hud))
                    {
                        session.HudOpen = true;
                    }
                }
                else
                {
                    // Clean standby HUD when equipped on Apache/Viper/Bradley digital FCS (brackets hidden until RMB lock or missile launch).
                    var standbyHud = new HudBracketState
                    {
                        IsVisible = true,
                        Mode = WeaponGuidanceKind.AtgmSaclos,
                        IsGuidedModeActive = session.AtgmGuidedModeActive,
                        HasActiveMissileInFlight = false,
                        IsLocked = false,
                        LockDurationSeconds = requiredLock,
                        BracketStageIndex = -1,
                        SectorCol = -1,
                        SectorRow = -1,
                        TargetName = weaponTitle,
                        StatusText = $"{shortCallout} READY"
                    };
                    if (adapter.UpdateTargetingHud(shooter.PlayerId, standbyHud))
                    {
                        session.HudOpen = true;
                    }
                }
            }
            else if (session.HudOpen)
            {
                if (!session.IsSyntheticPlayer)
                {
                    adapter.ClearTargetingHud(shooter.PlayerId);
                }
                session.HudOpen = false;
            }
        }

        private static void ResolveWeaponHudTitles(GuidedWeaponProfile profile, out string weaponTitle, out string shortCallout)
        {
            if (profile == null)
            {
                weaponTitle = "GUIDED FCS";
                shortCallout = "FCS";
                return;
            }

            switch (profile.WeaponItemId)
            {
                case 31014:
                    weaponTitle = "FIM-92 STINGER";
                    shortCallout = "STINGER";
                    return;
                case 49705:
                    weaponTitle = "AGM-114K HELLFIRE";
                    shortCallout = "HELLFIRE";
                    return;
                case 49706:
                    weaponTitle = "AIM-9M SIDEWINDER";
                    shortCallout = "AIM-9M";
                    return;
                case 24304:
                    weaponTitle = "BGM-71 TOW-2";
                    shortCallout = "TOW-2";
                    return;
                case 49443:
                    weaponTitle = "9M311 SAM";
                    shortCallout = "9M311";
                    return;
            }

            var pid = profile.ProfileId ?? string.Empty;
            if (pid.IndexOf("stinger", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                weaponTitle = "FIM-92 STINGER";
                shortCallout = "STINGER";
            }
            else if (pid.IndexOf("hellfire", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                weaponTitle = "AGM-114K HELLFIRE";
                shortCallout = "HELLFIRE";
            }
            else if (pid.IndexOf("aim9", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     pid.IndexOf("sidewinder", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                weaponTitle = "AIM-9M SIDEWINDER";
                shortCallout = "AIM-9M";
            }
            else if (pid.IndexOf("tow", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                weaponTitle = "BGM-71 TOW-2";
                shortCallout = "TOW-2";
            }
            else if (profile.GuidanceKind == WeaponGuidanceKind.SamAircraftOnly)
            {
                weaponTitle = "SAM FCS";
                shortCallout = "SAM";
            }
            else
            {
                weaponTitle = "ATGM FCS";
                shortCallout = "ATGM";
            }
        }

        private bool IsValidLockTarget(
            OrdnanceShooterSnapshot shooter,
            GuidedWeaponProfile profile,
            TrackedVehicleSnapshot target,
            float maxHalfAngleDeg,
            out bool blockedBySmoke)
        {
            blockedBySmoke = false;
            if (target == null || target.IsDead || target.HealthFraction01 <= 0f || target.InstanceId == 0)
            {
                return false;
            }

            if (target.InstanceId == shooter.VehicleInstanceId)
            {
                return false;
            }

            var effectiveFilter = config.GetEffectiveTargetFilter(profile);
            var normalizedTargetEngine = target.Engine == VehicleEngineKind.Blimp
                ? VehicleEngineKind.Helicopter
                : target.Engine;
            if (!GuidedOrdnanceConfig.MatchesTargetFilter(effectiveFilter, normalizedTargetEngine))
            {
                return false;
            }

            var isAirTarget = normalizedTargetEngine == VehicleEngineKind.Helicopter ||
                              normalizedTargetEngine == VehicleEngineKind.Plane;
            var lodCap = isAirTarget ? config.MaxAircraftTargetLockRangeMeters : config.MaxGroundTargetLockRangeMeters;
            var effectiveMaxLockRange = (lodCap > 0f && !float.IsNaN(lodCap) && !float.IsInfinity(lodCap))
                ? Math.Min(profile.MaxRangeMeters, lodCap)
                : profile.MaxRangeMeters;

            var dist = Vec3.Distance(shooter.AimOrigin, target.Position);
            if (dist < profile.MinRangeMeters || dist > effectiveMaxLockRange)
            {
                return false;
            }

            var angle = Vec3.AngleDegrees(shooter.AimForward, target.Position - shooter.AimOrigin);
            if (angle > maxHalfAngleDeg)
            {
                return false;
            }

            var isSam = profile.GuidanceKind == WeaponGuidanceKind.SamAircraftOnly;
            // Check smoke screen obscuration FIRST so HUD can explain smoke break.
            if (config.GetEffectiveSmokeBreaksGuidance(profile) &&
                IsSegmentObscuredBySmoke(shooter.AimOrigin, target.Position, checkSam: isSam, checkAtgm: !isSam))
            {
                blockedBySmoke = true;
                return false;
            }

            // IRL realism: IR flares break infrared SAM lock (driven by ClassMatrix.FlaresCanDecoy), NOT laser/optical/radar ATGMs!
            // Check BOTH the flare-cloud suppression duration window AND fresh flare proximity so fast-climbing/dashing aircraft
            // cannot be immediately re-locked as flares drop behind them!
            if (config.GetEffectiveFlaresCanDecoy(profile) &&
                config.Flares != null && config.Flares.BreaksActiveSamLock &&
                (HasActiveFlareSuppression(target.InstanceId) || HasFreshFlareNearVehicle(target.InstanceId, target.Position)))
            {
                return false;
            }

            return adapter.HasWorldLineOfSight(
                shooter.AimOrigin,
                target.Position,
                shooter.VehicleInstanceId,
                target.InstanceId);
        }

        private GuidedWeaponProfile ResolveWeaponProfile(OrdnanceShooterSnapshot shooter)
        {
            if (shooter == null || (shooter.EquippedWeaponId == 0 && shooter.EquippedWeaponGuid == Guid.Empty))
            {
                return null;
            }

            // A2: Never run seated turret lock/guidance when the player's seat index failed to resolve!
            if (shooter.VehicleInstanceId != 0 && shooter.EquippedWeaponIsTurret && !shooter.HasResolvedSeat)
            {
                return null;
            }

            var isVehicleMountedWeapon = shooter.VehicleInstanceId != 0 && shooter.EquippedWeaponIsTurret;
            if (config.TryFindWeaponProfile(
                shooter.EquippedWeaponId,
                shooter.EquippedWeaponGuid,
                shooter.VehicleAssetId,
                shooter.VehicleAssetGuid,
                isVehicleMountedWeapon,
                out var explicitProfile,
                out var matchedExplicitlyDisabled))
            {
                var classRule = config.GetClassRule(explicitProfile.WeaponClass);
                return (classRule == null || classRule.Enabled) ? explicitProfile : null;
            }

            // P1-1: An explicitly disabled profile MUST NOT fall back to zero-ID auto-classification!
            if (matchedExplicitlyDisabled || !config.AutoClassifyUnknownWeapons)
            {
                return null;
            }

            // P2: Early zero-alloc exit for non-projectile guns (rifles, MGs, autocannons) before building cache keys!
            if (!shooter.EquippedWeaponIsProjectile)
            {
                return null;
            }

            // A12: Allocation-free struct cache key (zero string interpolation before lookup!).
            var cacheKey = new AutoClassifyCacheKey(
                shooter.EquippedWeaponId,
                shooter.EquippedWeaponGuid,
                shooter.EquippedMagazineId,
                shooter.VehicleAssetId,
                shooter.VehicleEngine.HasValue ? (sbyte)shooter.VehicleEngine.Value : (sbyte)-1,
                isVehicleMountedWeapon,
                shooter.EquippedWeaponAssetName ?? string.Empty,
                shooter.EquippedWeaponDisplayName ?? string.Empty,
                shooter.EquippedMagazineAssetName ?? string.Empty,
                shooter.VehicleAssetName ?? string.Empty,
                shooter.VehicleDisplayName ?? string.Empty);

            if (autoClassifiedCache.TryGetValue(cacheKey, out var cached))
            {
                return cached;
            }

            GuidedWeaponClassifier.TryClassifyAuto(shooter, config, out var autoProfile);
            if (autoClassifiedCache.Count >= 512)
            {
                autoClassifiedCache.Clear();
            }

            autoClassifiedCache[cacheKey] = autoProfile;
            return autoProfile;
        }

        private TrackedVehicleSnapshot FindBestLockTarget(
            OrdnanceShooterSnapshot shooter,
            GuidedWeaponProfile profile,
            IReadOnlyList<TrackedVehicleSnapshot> vehicles,
            out bool anySmokeBlocked)
        {
            anySmokeBlocked = false;
            TrackedVehicleSnapshot best = null;
            var bestAngle = float.MaxValue;

            for (var i = 0; i < vehicles.Count; i++)
            {
                var v = vehicles[i];
                if (!IsValidLockTarget(shooter, profile, v, profile.SeekerConeHalfAngleDeg, out var smokeBlocked))
                {
                    if (smokeBlocked)
                    {
                        anySmokeBlocked = true;
                    }

                    continue;
                }

                var angle = Vec3.AngleDegrees(shooter.AimForward, v.Position - shooter.AimOrigin);
                if (angle < bestAngle)
                {
                    bestAngle = angle;
                    best = v;
                }
            }

            return best;
        }

        private void UpdateActiveMissiles(
            Dictionary<ulong, OrdnanceShooterSnapshot> shootersById,
            Dictionary<uint, TrackedVehicleSnapshot> vehiclesById,
            float dt)
        {
            for (var i = activeMissiles.Count - 1; i >= 0; i--)
            {
                var m = activeMissiles[i];
                var oldPos = m.Position;

                // P1-3 + A3: Allow manual SACLOS ATGM toggle re-acquisition mid-flight ONLY when the shooter
                // is still in the exact matching vehicle/seat/weapon/profile context!
                if (!m.IsGuidanceActive &&
                    m.GuidanceKind == WeaponGuidanceKind.AtgmSaclos &&
                    m.TargetVehicleInstanceId == 0 &&
                    !m.GuidanceLostToSmoke &&
                    shootersById.TryGetValue(m.ShooterPlayerId, out var reacquireShooter) &&
                    reacquireShooter.IsAlive &&
                    reacquireShooter.VehicleInstanceId == m.SourceVehicleInstanceId &&
                    (m.SourceVehicleInstanceId == 0 || (reacquireShooter.HasResolvedSeat && reacquireShooter.SeatIndex == m.SourceSeatIndex)) &&
                    reacquireShooter.EquippedWeaponId == m.SourceWeaponItemId &&
                    sessions.TryGetValue(m.ShooterPlayerId, out var reacquireSession) &&
                    reacquireSession.ActiveContext.Equals(new ShooterContextKey(m.SourceVehicleInstanceId, m.SourceSeatIndex, m.SourceWeaponItemId, m.ProfileId)) &&
                    reacquireSession.AtgmGuidedModeActive)
                {
                    m.IsGuidanceActive = true;
                }

                if (m.IsGuidanceActive)
                {
                    if (m.GuidanceKind == WeaponGuidanceKind.SamAircraftOnly)
                    {
                        SteerLockedTargetMissile(m, shootersById, vehiclesById, dt, isIrSam: true);
                    }
                    else if (m.GuidanceKind == WeaponGuidanceKind.AtgmSaclos && m.TargetVehicleInstanceId != 0)
                    {
                        SteerLockedTargetMissile(m, shootersById, vehiclesById, dt, isIrSam: false);
                    }
                    else if (m.GuidanceKind == WeaponGuidanceKind.AtgmSaclos)
                    {
                        SteerAtgmMissile(m, shootersById, dt);
                    }
                }

                var distBeforeStep = m.DistanceTraveledMeters;
                var stepDist = m.SpeedMps * dt;
                var newPos = oldPos + (m.Direction * stepDist);
                m.Position = newPos;
                m.DistanceTraveledMeters += stepDist;

                // On the first flight step, if Unturned spawned the rocket forward of AimOrigin (e.g. turret barrel or
                // launcher pod offset), sweep from AimOrigin's depth plane through oldPos -> newPos (still ignoring
                // SourceVehicleInstanceId and ShooterPlayerId) so point-blank targets 0.5-4m ahead cannot be tunneled!
                var probeStart = oldPos;
                var backtrackDist = 0f;
                if (m.HasInitialProbeOrigin)
                {
                    m.HasInitialProbeOrigin = false;
                    probeStart = m.InitialProbeOrigin;
                    backtrackDist = Vec3.Distance(probeStart, oldPos);
                }

                // P1-F: Evaluate BOTH obstacle collision and proximity fuse using EXACT distance along the step
                // (never pre-arming at end-of-step for a closer wall hit, and never letting proximity fuse detonate through a wall!).
                var detonated = false;
                var dudImpact = false;
                var impactPoint = newPos;

                var probe = adapter.ProbeMissileStep(probeStart, newPos, 0.35f, m.SourceVehicleInstanceId, m.ShooterPlayerId);
                var obstacleHit = probe.Hit;
                var maxProbeLen = backtrackDist + stepDist;
                var probeHitDist = obstacleHit
                    ? (probe.HitDistanceMeters >= 0f
                        ? Math.Min(maxProbeLen, probe.HitDistanceMeters)
                        : Math.Min(maxProbeLen, Vec3.Distance(probeStart, probe.HitPoint)))
                    : float.MaxValue;
                var obstacleStepDist = obstacleHit
                    ? Math.Max(0f, probeHitDist - backtrackDist)
                    : float.MaxValue;

                var proxHit = false;
                var proxStepDist = float.MaxValue;
                var proxPoint = newPos;
                TrackedVehicleSnapshot proxTarget = null;
                if (m.IsGuidanceActive &&
                    m.TargetVehicleInstanceId != 0 &&
                    !m.DivertedByFlare &&
                    vehiclesById.TryGetValue(m.TargetVehicleInstanceId, out var target) &&
                    !target.IsDead &&
                    target.HealthFraction01 > 0f &&
                    Vec3.TrySegmentSphereEntryDistance(oldPos, newPos, target.Position, m.ProximityFuseMeters, out var entryDist))
                {
                    // Proximity fuse only arms once the missile has reached ArmingDistanceMeters!
                    var minArmedStepDist = Math.Max(0f, m.ArmingDistanceMeters - distBeforeStep);
                    if (minArmedStepDist <= stepDist)
                    {
                        var armedEntryDist = Math.Max(entryDist, minArmedStepDist);
                        var candidateProxPoint = oldPos + (m.Direction * armedEntryDist);
                        if (Vec3.Distance(candidateProxPoint, target.Position) <= m.ProximityFuseMeters + 0.05f &&
                            adapter.HasWorldLineOfSight(candidateProxPoint, target.Position, m.SourceVehicleInstanceId, target.InstanceId))
                        {
                            proxHit = true;
                            proxStepDist = armedEntryDist;
                            proxPoint = candidateProxPoint;
                            proxTarget = target;
                        }
                    }
                }

                // Resolve whichever physical event occurs FIRST along the segment!
                if (obstacleHit && (!proxHit || obstacleStepDist <= proxStepDist))
                {
                    // ProbeMissileStep already excludes SourceVehicleInstanceId and ShooterPlayerId, so any direct
                    // physical impact against terrain, roads, walls, or a non-self vehicle must detonate cleanly at
                    // the impact point instead of vanishing as an unarmed dud while client trail VFX flies through
                    // the road! ArmingDistanceMeters continues to guard airburst proximity-fuse detonation above.
                    if (probe.HitVehicleInstanceId == 0U || probe.HitVehicleInstanceId != m.SourceVehicleInstanceId)
                    {
                        detonated = true;
                        impactPoint = probe.HitPoint;
                    }
                    else
                    {
                        dudImpact = true;
                    }
                }
                else if (proxHit)
                {
                    detonated = true;
                    // Detonate at locked target hull center once proximity fuse arms with verified clear world LOS
                    // so Unturned's linear explosion falloff (1 - dist/radius) never strips ~59% warhead damage on
                    // the 5.0m outer proximity sphere against fast-moving aircraft!
                    impactPoint = proxTarget != null ? proxTarget.Position : proxPoint;
                }

                // 3. Max range expiry.
                if (!detonated && !dudImpact && m.DistanceTraveledMeters >= m.MaxRangeMeters)
                {
                    detonated = true;
                    impactPoint = newPos;
                }

                if (dudImpact)
                {
                    CleanupMissileTrackingPairs(m.MissileId);
                    activeMissiles.RemoveAt(i);
                    continue;
                }

                if (detonated)
                {
                    var shellCat = m.GuidanceKind == WeaponGuidanceKind.SamAircraftOnly
                        ? OrdnanceShellCategory.Sam
                        : OrdnanceShellCategory.Atgm;
                    OrdnanceBallisticsScopeContext.Execute(
                        shellCat,
                        () => VehicleExplosionScopeContext.Execute(
                            m.SourceVehicleEngine,
                            m.SourceVehicleAssetId,
                            () => adapter.TriggerExplosion(
                                impactPoint,
                                m.BlastRadiusMeters,
                                m.ShooterPlayerId,
                                m.ExplosionEffectId,
                                m.PlayerDamage,
                                m.ZombieDamage,
                                m.VehicleDamage,
                                m.BarricadeDamage,
                                m.StructureDamage)));
                    CleanupMissileTrackingPairs(m.MissileId);
                    activeMissiles.RemoveAt(i);
                    continue;
                }

                // Emit smooth 12-14 Hz world-space 3D missile mesh + smoke trail effect without cadence drift.
                m.TrailEffectAccumulator += dt;
                if (m.TrailEffectAccumulator >= m.TrailEffectIntervalSeconds)
                {
                    m.TrailEffectAccumulator -= m.TrailEffectIntervalSeconds;
                    if (m.TrailEffectAccumulator >= m.TrailEffectIntervalSeconds)
                    {
                        m.TrailEffectAccumulator = 0f;
                    }

                    EmitMissileTrailEffect(m);
                }
            }
        }

        private void SteerLockedTargetMissile(
            ActiveGuidedMissile m,
            Dictionary<ulong, OrdnanceShooterSnapshot> shootersById,
            Dictionary<uint, TrackedVehicleSnapshot> vehiclesById,
            float dt,
            bool isIrSam)
        {
            if (isIrSam && m.DivertedByFlare)
            {
                var decoy = FindFlareById(m.DivertedFlareId);
                if (decoy == null || decoy.RemainingSeconds <= 0f)
                {
                    m.IsGuidanceActive = false;
                    return;
                }

                // P2-1: Once a diverted IR SAM passes within flare proximity (<= 8m) OR the falling flare leaves
                // the missile's forward seeker gimbal cone, drop guidance so it flies naturally past instead of
                // doing a 155 deg boomerang U-turn straight into the ground!
                var deltaToDecoy = decoy.Position - m.Position;
                var distToDecoy = deltaToDecoy.Magnitude;
                if (distToDecoy <= 8.0f || Vec3.AngleDegrees(m.Direction, deltaToDecoy) > m.TrackingGimbalHalfAngleDeg)
                {
                    m.IsGuidanceActive = false;
                    return;
                }

                var toDecoy = deltaToDecoy * (1f / distToDecoy);
                var maxRad = (float)(m.MaxTurnRateDegPerSec * (Math.PI / 180.0) * dt);
                m.Direction = Vec3.RotateTowardsDirection(m.Direction, toDecoy, maxRad);
                return;
            }

            if (m.TargetVehicleInstanceId == 0 ||
                !vehiclesById.TryGetValue(m.TargetVehicleInstanceId, out var target) ||
                target.IsDead ||
                target.HealthFraction01 <= 0f)
            {
                m.IsGuidanceActive = false;
                return;
            }

            // P1-2: Enforce physical in-flight seeker gimbal cone — once a target passes behind the missile's
            // gimbal field of view (e.g. after an overshoot/high-G break), seeker loses lock permanently (no boomerang!).
            var angleToTarget = Vec3.AngleDegrees(m.Direction, target.Position - m.Position);
            if (angleToTarget > m.TrackingGimbalHalfAngleDeg)
            {
                m.IsGuidanceActive = false;
                return;
            }

            // Smoke cloud blocking seeker/designator LOS breaks missile tracking!
            var smokeBlocked = m.SmokeBreaksGuidance &&
                               IsSegmentObscuredBySmoke(m.Position, target.Position, checkSam: isIrSam, checkAtgm: !isIrSam);
            if (m.SmokeBreaksGuidance && !smokeBlocked && !isIrSam && shootersById.TryGetValue(m.ShooterPlayerId, out var shooter) && shooter.IsAlive)
            {
                smokeBlocked = IsSegmentObscuredBySmoke(shooter.AimOrigin, target.Position, checkSam: false, checkAtgm: true);
            }

            if (smokeBlocked)
            {
                m.IsGuidanceActive = false;
                m.GuidanceLostToSmoke = true;
                if (!isIrSam && !IsPlayerSynthetic(m.ShooterPlayerId))
                {
                    var lostFx = config.HelicopterWarnings != null && config.HelicopterWarnings.MasterCautionLowHealthEffectId != 0
                        ? config.HelicopterWarnings.MasterCautionLowHealthEffectId
                        : config.UsaSamSeekerEffectId;
                    adapter.TriggerPlayerAudioCue(m.ShooterPlayerId, lostFx, OrdnanceAudioCue.AtgmGuidanceLost);
                }

                return;
            }

            // Terrain/building occlusion between missile and target drops seeker lock (cannot steer around mountains!).
            if (!adapter.HasWorldLineOfSight(m.Position, target.Position, m.SourceVehicleInstanceId, target.InstanceId))
            {
                m.IsGuidanceActive = false;
                return;
            }

            // IRL realism: IR flares decoy heat-seeking SAMs (ClassMatrix.FlaresCanDecoy), NOT laser/optical/radar ATGMs!
            if (m.FlaresCanDecoy && TryEvaluateNearbyFlareDiversion(m))
            {
                return;
            }

            // Proportional Navigation (PN) lead-intercept calculation using live/derived target velocity.
            var dist = Vec3.Distance(m.Position, target.Position);
            var targetVel = target.Velocity;
            if (targetVel.SqrMagnitude < 0.01f && computedVehicleVelocities.TryGetValue(target.InstanceId, out var derived))
            {
                targetVel = derived;
            }
            var timeToIntercept = Math.Min(3.5f, dist / Math.Max(30f, m.SpeedMps));
            var interceptPoint = target.Position + (targetVel * timeToIntercept);
            var desiredDir = (interceptPoint - m.Position).Normalized;

            var maxTurnRad = (float)(m.MaxTurnRateDegPerSec * (Math.PI / 180.0) * dt);
            m.Direction = Vec3.RotateTowardsDirection(m.Direction, desiredDir, maxTurnRad);
        }

        private void SteerAtgmMissile(
            ActiveGuidedMissile m,
            Dictionary<ulong, OrdnanceShooterSnapshot> shootersById,
            float dt)
        {
            if (!shootersById.TryGetValue(m.ShooterPlayerId, out var shooter) || !shooter.IsAlive)
            {
                m.IsGuidanceActive = false;
                return;
            }

            // A3: Exiting vehicle, swapping seat, or switching weapon immediately severs SACLOS wire/beam guidance.
            if (m.SourceVehicleInstanceId != 0 &&
                (shooter.VehicleInstanceId != m.SourceVehicleInstanceId ||
                 !shooter.HasResolvedSeat ||
                 shooter.SeatIndex != m.SourceSeatIndex))
            {
                m.IsGuidanceActive = false;
                return;
            }

            if (shooter.EquippedWeaponId != m.SourceWeaponItemId)
            {
                m.IsGuidanceActive = false;
                return;
            }

            if (!sessions.TryGetValue(m.ShooterPlayerId, out var session) ||
                !session.ActiveContext.Equals(new ShooterContextKey(m.SourceVehicleInstanceId, m.SourceSeatIndex, m.SourceWeaponItemId, m.ProfileId)) ||
                !session.AtgmGuidedModeActive)
            {
                m.IsGuidanceActive = false;
                return;
            }

            // Smoke screen intersecting launcher-to-missile command link OR sightline breaks ATGM guidance (respecting ClassMatrix.SmokeBreaksGuidance)!
            var aimPoint = GetCachedAimPoint(shooter, m.MaxRangeMeters);
            if (m.SmokeBreaksGuidance &&
                (IsSegmentObscuredBySmoke(shooter.AimOrigin, m.Position, checkSam: false, checkAtgm: true) ||
                 IsSegmentObscuredBySmoke(shooter.AimOrigin, aimPoint, checkSam: false, checkAtgm: true)))
            {
                m.IsGuidanceActive = false;
                m.GuidanceLostToSmoke = true;
                session.BlockedBySmoke = true;
                if (!IsSyntheticShooter(shooter))
                {
                    var lostFx = config.HelicopterWarnings != null && config.HelicopterWarnings.MasterCautionLowHealthEffectId != 0
                        ? config.HelicopterWarnings.MasterCautionLowHealthEffectId
                        : config.UsaSamSeekerEffectId;
                    adapter.TriggerPlayerAudioCue(shooter.PlayerId, lostFx, OrdnanceAudioCue.AtgmGuidanceLost);
                }
                return;
            }

            // Compute SACLOS beam-riding target point: pull missile onto the gunner's sightline ahead of its current depth.
            var aimFwd = shooter.AimForward.Normalized;
            var alongDepth = Vec3.Dot(m.Position - shooter.AimOrigin, aimFwd);
            var aimDist = Vec3.Distance(shooter.AimOrigin, aimPoint);
            var desiredPoint = alongDepth + 35f < aimDist
                ? shooter.AimOrigin + (aimFwd * (Math.Max(15f, alongDepth + 35f)))
                : aimPoint;

            var desiredDir = (desiredPoint - m.Position).Normalized;
            var maxTurnRad = (float)(m.MaxTurnRateDegPerSec * (Math.PI / 180.0) * dt);
            m.Direction = Vec3.RotateTowardsDirection(m.Direction, desiredDir, maxTurnRad);
        }

        private void RegisterSmokeSalvoFromLauncher(
            OrdnanceShooterSnapshot shooter,
            SmokeCountermeasureRule rule,
            Vec3 muzzlePos,
            Vec3 launchDir)
        {
            // P1-1: Deduplicate multi-tube 902V Tucha salvo (6 grenades fire synchronously) -> register ONE 3-cloud crescent per salvo!
            if (shooter.VehicleInstanceId != 0 &&
                smokeSalvoCooldownByVehicle.TryGetValue(shooter.VehicleInstanceId, out var cd) &&
                cd > 0f)
            {
                return;
            }

            if (shooter.VehicleInstanceId != 0)
            {
                smokeSalvoCooldownByVehicle[shooter.VehicleInstanceId] = Math.Max(0.25f, rule.SalvoDedupeWindowSeconds);
            }

            // Flatten forward vector horizontally so smoke blooms at ground level rather than 40m up in the sky!
            var rawFwd = launchDir.SqrMagnitude > 1e-6f ? launchDir : shooter.AimForward;
            var flatFwd = new Vec3(rawFwd.X, 0f, rawFwd.Z).Normalized;
            if (flatFwd.SqrMagnitude < 1e-6f)
            {
                flatFwd = Vec3.Forward;
            }

            var right = Vec3.Cross(Vec3.Up, flatFwd).Normalized;
            if (right.SqrMagnitude < 1e-6f)
            {
                right = new Vec3(1f, 0f, 0f);
            }

            var groundBase = shooter.VehiclePosition.SqrMagnitude > 1e-4f
                ? new Vec3(shooter.VehiclePosition.X, shooter.VehiclePosition.Y + 1.2f, shooter.VehiclePosition.Z)
                : muzzlePos;
            var centerDist = Math.Max(4f, rule.CloudForwardOffsetMeters);
            var centerBase = groundBase + (flatFwd * centerDist);
            var bloomDelay = Math.Max(0f, rule.CloudBloomDelaySeconds);

            var centers = new[]
            {
                centerBase,
                centerBase - (right * (rule.CloudRadiusMeters * 0.75f)),
                centerBase + (right * (rule.CloudRadiusMeters * 0.75f))
            };
            var radii = new[]
            {
                rule.CloudRadiusMeters,
                rule.CloudRadiusMeters * 0.9f,
                rule.CloudRadiusMeters * 0.9f
            };

            for (var i = 0; i < centers.Length; i++)
            {
                if (bloomDelay <= 0.01f)
                {
                    RegisterSmokeCloud(
                        shooter.VehicleInstanceId,
                        centers[i],
                        radii[i],
                        rule.CloudDurationSeconds,
                        rule.BreaksSamLock,
                        rule.BreaksAtgmGuidance);
                }
                else
                {
                    pendingSmokeBursts.Add(new PendingSmokeBurst
                    {
                        SourceVehicleInstanceId = shooter.VehicleInstanceId,
                        Center = centers[i],
                        RadiusMeters = radii[i],
                        DurationSeconds = rule.CloudDurationSeconds,
                        DelayRemainingSeconds = bloomDelay,
                        BreaksSamLock = rule.BreaksSamLock,
                        BreaksAtgmGuidance = rule.BreaksAtgmGuidance
                    });
                }
            }
        }

        private bool TryEvaluateNearbyFlareDiversion(ActiveGuidedMissile m)
        {
            if (config.Flares == null || activeFlares.Count == 0)
            {
                return false;
            }

            var maxCone = Math.Max(15f, config.Flares.DecoySeekerConeDeg);
            for (var f = 0; f < activeFlares.Count; f++)
            {
                var flare = activeFlares[f];
                if (flare.RemainingSeconds <= 0f)
                {
                    continue;
                }

                // Only flares within decoy radius of missile AND inside missile's forward seeker cone!
                var distToFlare = Vec3.Distance(m.Position, flare.Position);
                if (distToFlare > flare.DecoyRadiusMeters)
                {
                    continue;
                }

                var angleToFlare = Vec3.AngleDegrees(m.Direction, flare.Position - m.Position);
                if (angleToFlare > maxCone)
                {
                    continue;
                }

                // Roll ONCE per (missile, flare salvo) so a 4-flare salvo applies SeekerDivertChance once (75%, not 99.6%).
                var salvoKey = flare.SalvoId != 0UL ? flare.SalvoId : flare.FlareId;
                var pairKey = (m.MissileId << 32) ^ (salvoKey & 0xFFFFFFFFUL);
                if (!evaluatedMissileFlarePairs.Add(pairKey))
                {
                    continue;
                }

                var divertChance = config.Flares.SeekerDivertChance;
                if (divertChance > 0f && (divertChance >= 1f || adapter.NextRandom01() < divertChance))
                {
                    m.DivertedByFlare = true;
                    m.DivertedFlareId = flare.FlareId;
                    return true;
                }
            }

            return false;
        }

        private bool IsSegmentObscuredBySmoke(Vec3 from, Vec3 to, bool checkSam, bool checkAtgm)
        {
            if (activeSmokeClouds.Count == 0)
            {
                return false;
            }

            if (!checkSam && !checkAtgm)
            {
                return false;
            }

            for (var i = 0; i < activeSmokeClouds.Count; i++)
            {
                var cloud = activeSmokeClouds[i];
                if (cloud.RemainingSeconds <= 0f)
                {
                    continue;
                }

                var applies = (checkSam && cloud.BreaksSamLock) || (checkAtgm && cloud.BreaksAtgmGuidance);
                if (applies && Vec3.SegmentIntersectsSphere(from, to, cloud.Center, cloud.RadiusMeters))
                {
                    return true;
                }
            }

            return false;
        }

        private bool HasActiveFlareSuppression(uint vehicleInstanceId)
        {
            return vehicleInstanceId != 0U &&
                   helicopterFlares.TryGetValue(vehicleInstanceId, out var state) &&
                   state.LockSuppressionRemainingSeconds > 0f;
        }

        private bool HasFreshFlareNearVehicle(uint vehicleInstanceId, Vec3 vehiclePos)
        {
            for (var i = 0; i < activeFlares.Count; i++)
            {
                var f = activeFlares[i];
                if (f.RemainingSeconds > 0f &&
                    f.SourceVehicleInstanceId == vehicleInstanceId &&
                    Vec3.Distance(f.Position, vehiclePos) <= f.DecoyRadiusMeters)
                {
                    return true;
                }
            }

            return false;
        }

        private ActiveFlareDecoy FindFlareById(ulong flareId)
        {
            for (var i = 0; i < activeFlares.Count; i++)
            {
                if (activeFlares[i].FlareId == flareId)
                {
                    return activeFlares[i];
                }
            }

            return null;
        }

        private bool HasActiveSaclosMissileForShooter(ulong shooterPlayerId, out ushort missileWeaponItemId)
        {
            missileWeaponItemId = 0;
            for (var i = 0; i < activeMissiles.Count; i++)
            {
                var m = activeMissiles[i];
                if (m.ShooterPlayerId == shooterPlayerId &&
                    m.IsGuidanceActive &&
                    m.GuidanceKind == WeaponGuidanceKind.AtgmSaclos &&
                    m.TargetVehicleInstanceId == 0U)
                {
                    missileWeaponItemId = m.SourceWeaponItemId;
                    return true;
                }
            }

            return false;
        }

        private bool HasActiveMissileForShooter(
            ulong shooterPlayerId,
            uint vehicleInstanceId,
            byte seatIndex,
            ushort weaponItemId,
            string profileId,
            WeaponGuidanceKind guidanceKind)
        {
            for (var i = 0; i < activeMissiles.Count; i++)
            {
                var m = activeMissiles[i];
                if (m.ShooterPlayerId == shooterPlayerId &&
                    m.IsGuidanceActive &&
                    m.GuidanceKind == guidanceKind &&
                    m.SourceVehicleInstanceId == vehicleInstanceId &&
                    (vehicleInstanceId == 0U || m.SourceSeatIndex == seatIndex) &&
                    m.SourceWeaponItemId == weaponItemId &&
                    string.Equals(m.ProfileId, profileId, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        private ActiveGuidedMissile CreateMissile(
            OrdnanceShooterSnapshot shooter,
            GuidedWeaponProfile profile,
            Vec3 origin,
            Vec3 dir)
        {
            var isVehicleLaunch = shooter.VehicleInstanceId != 0U;
            var initialProbeOrigin = origin;
            var hasInitialProbeOrigin = false;
            if (shooter.AimOrigin.SqrMagnitude > 1e-4f || origin.SqrMagnitude > 1e-4f)
            {
                var aimToMuzzle = origin - shooter.AimOrigin;
                var forwardOffset = Vec3.Dot(aimToMuzzle, dir);
                var lateralOffsetSq = (aimToMuzzle - (dir * forwardOffset)).SqrMagnitude;
                if (forwardOffset > 0.25f && forwardOffset <= 6.0f && lateralOffsetSq <= 9.0f)
                {
                    initialProbeOrigin = origin - (dir * forwardOffset);
                    hasInitialProbeOrigin = true;
                }
            }

            return new ActiveGuidedMissile
            {
                MissileId = nextEntityId++,
                ShooterPlayerId = shooter.PlayerId,
                SourceVehicleInstanceId = shooter.VehicleInstanceId,
                SourceSeatIndex = shooter.SeatIndex,
                SourceWeaponItemId = shooter.EquippedWeaponId,
                SourceVehicleAssetId = isVehicleLaunch ? shooter.VehicleAssetId : (ushort)0,
                SourceVehicleEngine = isVehicleLaunch && shooter.VehicleEngine.HasValue
                    ? shooter.VehicleEngine.Value.ToString().ToUpperInvariant()
                    : string.Empty,
                ProfileId = profile.ProfileId,
                GuidanceKind = profile.GuidanceKind,
                FlaresCanDecoy = config.GetEffectiveFlaresCanDecoy(profile),
                SmokeBreaksGuidance = config.GetEffectiveSmokeBreaksGuidance(profile),
                Position = origin,
                InitialProbeOrigin = initialProbeOrigin,
                HasInitialProbeOrigin = hasInitialProbeOrigin,
                Direction = dir,
                SpeedMps = Math.Max(40f, profile.MissileSpeedMps),
                MaxTurnRateDegPerSec = Math.Max(5f, profile.MaxTurnRateDegPerSec),
                TrackingGimbalHalfAngleDeg = Math.Max(15f, profile.TrackingGimbalHalfAngleDeg),
                ArmingDistanceMeters = Math.Max(0f, profile.ArmingDistanceMeters),
                MaxRangeMeters = ComputeMissileFlightRangeMeters(profile),
                ProximityFuseMeters = Math.Max(0.5f, profile.ProximityFuseMeters),
                TrailEffectIntervalSeconds = Math.Max(0.04f, profile.TrailEffectIntervalSeconds),
                FlightTrailEffectId = profile.FlightTrailEffectId,
                ExplosionEffectId = profile.ExplosionEffectId,
                BlastRadiusMeters = profile.BlastRadiusMeters,
                PlayerDamage = profile.PlayerDamage,
                ZombieDamage = profile.ZombieDamage,
                VehicleDamage = profile.VehicleDamage,
                BarricadeDamage = profile.BarricadeDamage,
                StructureDamage = profile.StructureDamage
            };
        }

        private static float ComputeMissileFlightRangeMeters(GuidedWeaponProfile profile)
        {
            var baseRange = profile != null ? profile.MaxRangeMeters : 500f;
            if (profile == null || profile.GuidanceKind == WeaponGuidanceKind.SamAircraftOnly)
            {
                // Tail-chase pursuit budget (1.75x = 875m for 500m SAMs) so 120-155 m/s SAMs catch fleeing
                // 33-48 m/s helicopters and jets locked near the 450-500m Layer-26 visibility edge!
                return Math.Max(100f, Math.Max(baseRange + 150f, baseRange * 1.75f));
            }

            // Anti-heli ATGM (500m * 1.6 = 800m) and ground ATGM (450m * 1.5 = 675m) pursuit budget.
            var scale = profile.WeaponClass == GuidedWeaponClass.AgmAirAntiHeli ? 1.6f : 1.5f;
            return Math.Max(100f, Math.Max(baseRange + 150f, baseRange * scale));
        }

        private void EmitMissileTrailEffect(ActiveGuidedMissile m)
        {
            if (m.FlightTrailEffectId != 0)
            {
                adapter.TriggerWorldEffect(m.FlightTrailEffectId, m.Position, m.Direction, 1400f, reliable: false);
            }
        }

        private void UpdateLockAudio(
            ShooterGuidanceSession session,
            SeekerFaction faction,
            bool isLocked,
            bool justLocked,
            float dt)
        {
            if (session == null || session.IsSyntheticPlayer)
            {
                return;
            }

            var seekerEffectId = faction == SeekerFaction.Ru ? config.RuSamSeekerEffectId : config.UsaSamSeekerEffectId;
            var lockEffectId = faction == SeekerFaction.Ru ? config.RuSamLockEffectId : config.UsaSamLockEffectId;
            var seekerCue = faction == SeekerFaction.Ru ? OrdnanceAudioCue.RuSamSeeker : OrdnanceAudioCue.UsaSamSeeker;
            var lockCue = faction == SeekerFaction.Ru ? OrdnanceAudioCue.RuSamLock : OrdnanceAudioCue.UsaSamLock;

            if (isLocked)
            {
                var refreshInterval = Math.Max(5.0f, config.LockAudioRefreshSeconds);
                var needsStart = justLocked
                    || !session.ActiveAudioIsLockTone
                    || session.ActiveAudioEffectId != lockEffectId;
                var needsRefresh = !needsStart
                    && (simClockSeconds - session.ActiveAudioStartedAtSeconds) >= refreshInterval;

                if (needsStart || needsRefresh)
                {
                    if (session.ActiveAudioEffectId != 0)
                    {
                        adapter.StopPlayerAudioCue(session.PlayerId, session.ActiveAudioEffectId);
                    }

                    if (seekerEffectId != 0 && seekerEffectId != session.ActiveAudioEffectId)
                    {
                        adapter.StopPlayerAudioCue(session.PlayerId, seekerEffectId);
                    }

                    adapter.TriggerPlayerAudioCue(session.PlayerId, lockEffectId, lockCue);
                    session.ActiveAudioEffectId = lockEffectId;
                    session.ActiveAudioIsLockTone = true;
                    session.ActiveAudioStartedAtSeconds = simClockSeconds;
                    session.AudioPulseTimer = 0f;
                }

                return;
            }

            // Acquiring state ("пик-пик-пик"): stop any lingering lock tone or mismatched effect first.
            if (session.ActiveAudioIsLockTone || (session.ActiveAudioEffectId != 0 && session.ActiveAudioEffectId != seekerEffectId))
            {
                StopSessionAudio(session);
                session.AudioPulseTimer = 0f;
            }

            var pulseInterval = Math.Max(0.15f, config.SeekerPulseIntervalSeconds);
            if (session.ActiveAudioEffectId == 0)
            {
                adapter.TriggerPlayerAudioCue(session.PlayerId, seekerEffectId, seekerCue);
                session.ActiveAudioEffectId = seekerEffectId;
                session.ActiveAudioIsLockTone = false;
                session.ActiveAudioStartedAtSeconds = simClockSeconds;
                session.AudioPulseTimer = 0f;
                return;
            }

            session.AudioPulseTimer += dt;
            if (session.AudioPulseTimer >= pulseInterval)
            {
                session.AudioPulseTimer -= pulseInterval;
                if (session.AudioPulseTimer >= pulseInterval)
                {
                    session.AudioPulseTimer = 0f;
                }

                adapter.TriggerPlayerAudioCue(session.PlayerId, seekerEffectId, seekerCue);
                session.ActiveAudioEffectId = seekerEffectId;
                session.ActiveAudioIsLockTone = false;
                session.ActiveAudioStartedAtSeconds = simClockSeconds;
            }
        }

        private void StopSessionAudio(ShooterGuidanceSession session)
        {
            if (session == null || session.IsSyntheticPlayer || session.ActiveAudioEffectId == 0)
            {
                return;
            }

            adapter.StopPlayerAudioCue(session.PlayerId, session.ActiveAudioEffectId);
            session.ActiveAudioEffectId = 0;
            session.ActiveAudioIsLockTone = false;
            session.ActiveAudioStartedAtSeconds = 0.0;
        }

        private void NotifyTargetPilotLaunchWarning(uint targetVehicleInstanceId, bool isSam)
        {
            TrackedVehicleSnapshot targetVehicle = null;
            if (!lastVehiclesById.TryGetValue(targetVehicleInstanceId, out targetVehicle))
            {
                var vehicles = adapter.GetTrackedVehicles();
                if (vehicles != null)
                {
                    for (var i = 0; i < vehicles.Count; i++)
                    {
                        if (vehicles[i] != null && vehicles[i].InstanceId == targetVehicleInstanceId)
                        {
                            targetVehicle = vehicles[i];
                            break;
                        }
                    }
                }
            }

            if (targetVehicle == null ||
                (targetVehicle.Engine != VehicleEngineKind.Helicopter &&
                 targetVehicle.Engine != VehicleEngineKind.Plane &&
                 targetVehicle.Engine != VehicleEngineKind.Blimp))
            {
                // Ground armor receives dedicated LWR warnings via UpdateGroundAtgmWarnings (never aircraft flare alerts!).
                return;
            }

            var warnCfg = config.HelicopterWarnings;
            var isRu = warnCfg != null && IsRussianHelicopter(targetVehicle, warnCfg);
            var fxId = warnCfg != null
                ? (isRu ? warnCfg.RuSpo15LaunchEffectId : warnCfg.UsaRwrLaunchEffectId)
                : config.RwrMissileLaunchEffectId;
            var cue = isRu ? OrdnanceAudioCue.RuSpo15MissileLaunch : OrdnanceAudioCue.RwrMissileLaunch;
            BroadcastCockpitAudio(targetVehicle, fxId, cue, warnCfg == null || warnCfg.NotifyEntireCrew);

            if (targetVehicle.PilotSteamId != 0 && !IsPlayerSynthetic(targetVehicle.PilotSteamId))
            {
                if (isSam)
                {
                    var flareKeyLabel = (sessions.TryGetValue(targetVehicle.PilotSteamId, out var pilotSess) &&
                                         !string.IsNullOrWhiteSpace(pilotSess.EffectiveFlareKeyLabel))
                        ? pilotSess.EffectiveFlareKeyLabel
                        : (config.FlareKey?.ToDisplayName() ?? "SPACE");
                    adapter.NotifyPlayer(targetVehicle.PilotSteamId, $"WARNING: MISSILE LAUNCH DETECTED! Deploy Flares ({flareKeyLabel})!");
                }
                else
                {
                    adapter.NotifyPlayer(targetVehicle.PilotSteamId, "WARNING: INCOMING ATGM DETECTED! Evade / Break LOS!");
                }
            }
        }

        private void CleanupMissileTrackingPairs(ulong missileId)
        {
            var prefix = missileId << 32;
            stalePairKeysScratch.Clear();
            foreach (var key in evaluatedMissileFlarePairs)
            {
                if ((key & 0xFFFFFFFF00000000UL) == prefix)
                {
                    stalePairKeysScratch.Add(key);
                }
            }

            for (var i = 0; i < stalePairKeysScratch.Count; i++)
            {
                evaluatedMissileFlarePairs.Remove(stalePairKeysScratch[i]);
            }

            stalePairKeysScratch.Clear();
            foreach (var key in notifiedGroundAtgmPairs)
            {
                if ((key & 0xFFFFFFFF00000000UL) == prefix)
                {
                    stalePairKeysScratch.Add(key);
                }
            }

            for (var i = 0; i < stalePairKeysScratch.Count; i++)
            {
                notifiedGroundAtgmPairs.Remove(stalePairKeysScratch[i]);
            }
        }

        private void PruneGroundWarningPairsForVehicle(uint vehicleInstanceId)
        {
            var suffix = vehicleInstanceId & 0xFFFFFFFFUL;
            stalePairKeysScratch.Clear();
            foreach (var key in notifiedGroundAtgmPairs)
            {
                if ((key & 0xFFFFFFFFUL) == suffix)
                {
                    stalePairKeysScratch.Add(key);
                }
            }

            for (var i = 0; i < stalePairKeysScratch.Count; i++)
            {
                notifiedGroundAtgmPairs.Remove(stalePairKeysScratch[i]);
            }
        }

        private void UpdateHelicopterCockpitWarnings(Dictionary<uint, TrackedVehicleSnapshot> vehiclesById, float dt)
        {
            var warnCfg = config.HelicopterWarnings;
            if (warnCfg == null || !warnCfg.Enabled)
            {
                return;
            }

            // Collect helicopters currently targeted by an active, undiverted incoming guided missile.
            inboundTargetsScratch.Clear();
            for (var i = 0; i < activeMissiles.Count; i++)
            {
                var m = activeMissiles[i];
                if (m.IsGuidanceActive && !m.DivertedByFlare && m.TargetVehicleInstanceId != 0)
                {
                    inboundTargetsScratch.Add(m.TargetVehicleInstanceId);
                }
            }

            foreach (var kvp in vehiclesById)
            {
                var v = kvp.Value;
                if (v == null || v.IsDead || !config.SupportsCockpitWarnings(v.Engine, v.AssetId))
                {
                    continue;
                }

                if (!HasAnyCrew(v))
                {
                    continue;
                }

                if (!helicopterWarningTimers.TryGetValue(v.InstanceId, out var timers))
                {
                    timers = new HelicopterWarningTimers();
                    helicopterWarningTimers[v.InstanceId] = timers;
                }

                // 1. Continuous urgent missile-in-flight cockpit alarm until missile explodes or is decoyed!
                if (inboundTargetsScratch.Contains(v.InstanceId))
                {
                    timers.MissileAlarmTimer += dt;
                    if (timers.MissileAlarmTimer >= Math.Max(0.25f, warnCfg.IncomingMissileAlarmIntervalSeconds))
                    {
                        timers.MissileAlarmTimer = 0f;
                        var isRu = IsRussianHelicopter(v, warnCfg);
                        BroadcastCockpitAudio(
                            v,
                            isRu ? warnCfg.RuSpo15LaunchEffectId : warnCfg.UsaRwrLaunchEffectId,
                            isRu ? OrdnanceAudioCue.RuSpo15MissileLaunch : OrdnanceAudioCue.RwrMissileLaunch,
                            warnCfg.NotifyEntireCrew);
                    }
                }
                else
                {
                    timers.MissileAlarmTimer = 0f;
                }

                // 2. Master Caution critical aircraft hull damage alarm (HP <= 30%) for BOTH helicopters & planes (modded + vanilla)!
                if (v.HealthFraction01 > 0f &&
                    v.HealthFraction01 <= warnCfg.LowHealthThreshold01)
                {
                    timers.LowHealthAlarmTimer += dt;
                    if (timers.LowHealthAlarmTimer >= Math.Max(0.5f, warnCfg.LowHealthAlarmIntervalSeconds))
                    {
                        timers.LowHealthAlarmTimer = 0f;
                        BroadcastCockpitAudio(
                            v,
                            warnCfg.MasterCautionLowHealthEffectId,
                            OrdnanceAudioCue.HeliMasterCautionLowHealth,
                            warnCfg.NotifyEntireCrew);
                    }
                }
                else
                {
                    timers.LowHealthAlarmTimer = 0f;
                }
            }
        }

        private void DropActiveAtgmGuidanceForShooter(ulong shooterPlayerId)
        {
            for (var i = 0; i < activeMissiles.Count; i++)
            {
                var m = activeMissiles[i];
                // Drop manual mouse-steered SACLOS guidance on weapon switch; locked auto-track missiles finish tracking unless countered by smoke/LOS/gimbal.
                if (m.ShooterPlayerId == shooterPlayerId &&
                    m.GuidanceKind == WeaponGuidanceKind.AtgmSaclos &&
                    m.TargetVehicleInstanceId == 0 &&
                    m.IsGuidanceActive)
                {
                    m.IsGuidanceActive = false;
                }
            }
        }

        private void EmitAircraftRwrWarning(
            ShooterGuidanceSession session,
            TrackedVehicleSnapshot target,
            float progress,
            bool justLocked,
            float dt)
        {
            var warnCfg = config.HelicopterWarnings;
            if (warnCfg == null || !warnCfg.Enabled || target == null ||
                !config.SupportsCockpitWarnings(target.Engine, target.AssetId))
            {
                return;
            }

            var rwrThreshold = warnCfg.RwrAcquisitionThreshold01;
            if (!session.IsLocked && progress < rwrThreshold)
            {
                return;
            }

            var firstRwrTick = !session.RwrActiveForTarget;
            session.RwrActiveForTarget = true;

            var pulseInterval = session.IsLocked
                ? Math.Max(0.25f, warnCfg.RwrLockPulseSeconds)
                : Math.Max(0.35f, warnCfg.RwrAcquisitionPulseSeconds);
            session.RwrPulseTimer += dt;

            var isRuAircraft = IsRussianHelicopter(target, warnCfg);
            if (firstRwrTick || justLocked || session.RwrPulseTimer >= pulseInterval)
            {
                session.RwrPulseTimer = 0f;
                var effectId = isRuAircraft ? warnCfg.RuSpo15LockEffectId : warnCfg.UsaRwrLockEffectId;
                var cue = session.IsLocked
                    ? (isRuAircraft ? OrdnanceAudioCue.RuSpo15LockWarning : OrdnanceAudioCue.RwrLockWarning)
                    : OrdnanceAudioCue.RwrAcquisitionPulse;
                BroadcastCockpitAudio(target, effectId, cue, warnCfg.NotifyEntireCrew);
            }

            if (!HasAnyCrew(target))
            {
                return;
            }

            if (!helicopterWarningTimers.TryGetValue(target.InstanceId, out var timers))
            {
                timers = new HelicopterWarningTimers();
                helicopterWarningTimers[target.InstanceId] = timers;
            }

            var chatCooldown = Math.Max(1.0f, warnCfg.LockChatCooldownSeconds);
            var cooldownReady = (simClockSeconds - timers.LastLockChatAtSeconds) >= chatCooldown;
            if (justLocked || (firstRwrTick && cooldownReady) || cooldownReady)
            {
                timers.LastLockChatAtSeconds = simClockSeconds;
                var isLocked = session.IsLocked;
                BroadcastCockpitChat(
                    target,
                    crewId =>
                    {
                        var keyLabel = ResolveEffectiveFlareKeyLabelForRecipient(crewId, target.PilotSteamId);
                        if (isRuAircraft)
                        {
                            return isLocked
                                ? $"[СПО-15] ТРЕВОГА: ЗАХВАТ ЦЕЛИ! Отстрелите ЛТЦ ({keyLabel})!"
                                : $"[СПО-15] ВНИМАНИЕ: ОБЛУЧЕНИЕ / ЗАХВАТ ПВО! Готовьте ЛТЦ ({keyLabel})!";
                        }

                        return isLocked
                            ? $"[RWR] WARNING: MISSILE LOCK! Deploy Flares ({keyLabel})!"
                            : $"[RWR] CAUTION: SAM TRACKING! Prepare Flares ({keyLabel})!";
                    },
                    warnCfg.NotifyEntireCrew);
            }
        }

        private string ResolveEffectiveFlareKeyLabelForRecipient(ulong recipientPlayerId, ulong pilotSteamId)
        {
            if (recipientPlayerId != 0UL &&
                sessions.TryGetValue(recipientPlayerId, out var recSess) &&
                !string.IsNullOrWhiteSpace(recSess.EffectiveFlareKeyLabel))
            {
                return recSess.EffectiveFlareKeyLabel;
            }

            if (pilotSteamId != 0UL &&
                sessions.TryGetValue(pilotSteamId, out var pilotSess) &&
                !string.IsNullOrWhiteSpace(pilotSess.EffectiveFlareKeyLabel))
            {
                return pilotSess.EffectiveFlareKeyLabel;
            }

            return config.FlareKey?.ToDisplayName() ?? "SPACE";
        }

        private void BroadcastCockpitAudio(TrackedVehicleSnapshot vehicle, ushort effectId, OrdnanceAudioCue cue, bool entireCrew)
        {
            if (entireCrew && vehicle.CrewSteamIds != null && vehicle.CrewSteamIds.Length > 0)
            {
                for (var i = 0; i < vehicle.CrewSteamIds.Length; i++)
                {
                    var crewId = vehicle.CrewSteamIds[i];
                    if (crewId != 0 && !IsPlayerSynthetic(crewId))
                    {
                        adapter.TriggerPlayerAudioCue(crewId, effectId, cue);
                    }
                }

                return;
            }

            if (vehicle.PilotSteamId != 0 && !IsPlayerSynthetic(vehicle.PilotSteamId))
            {
                adapter.TriggerPlayerAudioCue(vehicle.PilotSteamId, effectId, cue);
            }
        }

        private void BroadcastCockpitChat(TrackedVehicleSnapshot vehicle, Func<ulong, string> messageFactory, bool entireCrew)
        {
            if (vehicle == null || messageFactory == null)
            {
                return;
            }

            if (entireCrew && vehicle.CrewSteamIds != null && vehicle.CrewSteamIds.Length > 0)
            {
                for (var i = 0; i < vehicle.CrewSteamIds.Length; i++)
                {
                    var crewId = vehicle.CrewSteamIds[i];
                    if (crewId != 0 && !IsPlayerSynthetic(crewId))
                    {
                        adapter.NotifyPlayer(crewId, messageFactory(crewId));
                    }
                }

                return;
            }

            if (vehicle.PilotSteamId != 0 && !IsPlayerSynthetic(vehicle.PilotSteamId))
            {
                adapter.NotifyPlayer(vehicle.PilotSteamId, messageFactory(vehicle.PilotSteamId));
            }
        }

        private static bool HasAnyCrew(TrackedVehicleSnapshot v) =>
            v.PilotSteamId != 0 || (v.CrewSteamIds != null && v.CrewSteamIds.Length > 0);

        private static bool IsRussianHelicopter(TrackedVehicleSnapshot v, HelicopterWarningConfig warnCfg)
        {
            if (v.Faction == SeekerFaction.Ru)
            {
                return true;
            }

            if (warnCfg?.RussianHelicopterIds != null && warnCfg.RussianHelicopterIds.Contains(v.AssetId))
            {
                return true;
            }

            var name = v.DisplayName;
            if (!string.IsNullOrWhiteSpace(name))
            {
                var low = name.Trim().ToLowerInvariant();
                if (low.StartsWith("mi-", StringComparison.Ordinal) ||
                    low.StartsWith("mi24", StringComparison.Ordinal) ||
                    low.StartsWith("mi8", StringComparison.Ordinal) ||
                    low.StartsWith("ka-", StringComparison.Ordinal) ||
                    low.StartsWith("ka50", StringComparison.Ordinal) ||
                    low.StartsWith("ka52", StringComparison.Ordinal) ||
                    low.StartsWith("ka60", StringComparison.Ordinal) ||
                    low.StartsWith("su-", StringComparison.Ordinal) ||
                    low.StartsWith("su25", StringComparison.Ordinal) ||
                    low.StartsWith("su34", StringComparison.Ordinal) ||
                    low.StartsWith("su39", StringComparison.Ordinal) ||
                    low.StartsWith("mig-", StringComparison.Ordinal) ||
                    low.StartsWith("yak-", StringComparison.Ordinal) ||
                    low.StartsWith("t-90", StringComparison.Ordinal) ||
                    low.StartsWith("t-72", StringComparison.Ordinal) ||
                    low.StartsWith("t-55", StringComparison.Ordinal) ||
                    low.StartsWith("t90", StringComparison.Ordinal) ||
                    low.StartsWith("t72", StringComparison.Ordinal) ||
                    low.StartsWith("bmp", StringComparison.Ordinal) ||
                    low.StartsWith("btr", StringComparison.Ordinal) ||
                    low.StartsWith("bmd", StringComparison.Ordinal) ||
                    low.StartsWith("brdm", StringComparison.Ordinal) ||
                    low.StartsWith("mt-lb", StringComparison.Ordinal) ||
                    low.StartsWith("mtlb", StringComparison.Ordinal) ||
                    low.Contains("tunguska") ||
                    low.Contains("shilka") ||
                    low.Contains("annushka") ||
                    low.Contains("hind"))
                {
                    return true;
                }
            }

            return false;
        }

        private void UpdateGroundAtgmWarnings(
            Dictionary<ulong, OrdnanceShooterSnapshot> shootersById,
            Dictionary<uint, TrackedVehicleSnapshot> vehiclesById,
            float dt)
        {
            var gwCfg = config.GroundWarnings;
            if (gwCfg == null || !gwCfg.Enabled || vehiclesById.Count == 0)
            {
                return;
            }

            var maxDist = Math.Max(100f, gwCfg.MaxWarningDistanceMeters);
            var beamCone = Math.Max(1.0f, gwCfg.BeamWarningConeHalfAngleDeg);
            var missileCone = Math.Max(4.0f, gwCfg.IncomingMissileConeHalfAngleDeg);

            foreach (var kvp in vehiclesById)
            {
                var v = kvp.Value;
                if (v == null || v.IsDead || !HasAnyCrew(v) ||
                    !config.SupportsGroundAtgmWarnings(v.Engine, v.AssetId, v.HasSmokeCountermeasures))
                {
                    continue;
                }

                if (!groundWarningTimers.TryGetValue(v.InstanceId, out var timers))
                {
                    timers = new GroundWarningTimers();
                    groundWarningTimers[v.InstanceId] = timers;
                }

                // 1. Check live ATGMs (guided OR unguided ballistic!) flying toward this armored vehicle!
                ActiveGuidedMissile inboundAtgm = null;
                for (var i = 0; i < activeMissiles.Count; i++)
                {
                    var m = activeMissiles[i];
                    if (m.GuidanceKind != WeaponGuidanceKind.AtgmSaclos || m.GuidanceLostToSmoke ||
                        m.SourceVehicleInstanceId == v.InstanceId)
                    {
                        continue;
                    }

                    var dist = Vec3.Distance(m.Position, v.Position);
                    if (dist > maxDist)
                    {
                        continue;
                    }

                    var ang = Vec3.AngleDegrees(m.Direction, v.Position - m.Position);
                    var explicitlyLockedOnUs = m.IsGuidanceActive && m.TargetVehicleInstanceId == v.InstanceId;
                    if ((explicitlyLockedOnUs || ang <= missileCone) &&
                        !IsSegmentObscuredBySmoke(m.Position, v.Position, checkSam: false, checkAtgm: true))
                    {
                        inboundAtgm = m;
                        break;
                    }
                }

                var isRu = v.AssetId == 18995 || v.AssetId == 18994 || v.AssetId == 403 || v.AssetId == 47727 ||
                           IsRussianHelicopter(v, config.HelicopterWarnings);

                if (inboundAtgm != null)
                {
                    var pairKey = (inboundAtgm.MissileId << 32) ^ (v.InstanceId & 0xFFFFFFFFUL);
                    var firstAlert = notifiedGroundAtgmPairs.Add(pairKey);
                    timers.IncomingAlarmTimer += dt;
                    if (firstAlert || timers.IncomingAlarmTimer >= Math.Max(0.25f, gwCfg.IncomingMissileAlarmIntervalSeconds))
                    {
                        timers.IncomingAlarmTimer = 0f;
                        BroadcastCockpitAudio(
                            v,
                            isRu ? gwCfg.RuLwrIncomingEffectId : gwCfg.UsaLwrIncomingEffectId,
                            isRu ? OrdnanceAudioCue.RuGroundLwrIncomingAtgm : OrdnanceAudioCue.GroundLwrIncomingAtgm,
                            gwCfg.NotifyEntireCrew);
                        if (firstAlert)
                        {
                            var incomingMsg = isRu
                                ? (v.HasSmokeCountermeasures
                                    ? "[ШТОРА/СПЗ] ТРЕВОГА: ПУСК ПТУР (ATGM)! Поставьте дымы!"
                                    : "[ШТОРА/СПЗ] ТРЕВОГА: ПУСК ПТУР (ATGM)! Маневрируйте!")
                                : (v.HasSmokeCountermeasures
                                    ? "[LWR] WARNING: INCOMING ATGM DETECTED! Deploy Smoke!"
                                    : "[LWR] WARNING: INCOMING ATGM DETECTED! Evade!");
                            BroadcastCockpitChat(v, _ => incomingMsg, gwCfg.NotifyEntireCrew);
                        }
                    }

                    timers.BeamWarningTimer = 0f;
                    timers.BeamActive = false;
                    continue;
                }

                timers.IncomingAlarmTimer = 0f;

                // 2. Check BOTH active ATGM lock acquisition/completion AND laser/SACLOS beam illumination!
                var beamIlluminated = false;
                foreach (var shKvp in sessions)
                {
                    var sess = shKvp.Value;
                    if (sess.ActiveGuidanceKind != WeaponGuidanceKind.AtgmSaclos)
                    {
                        continue;
                    }

                    var targetingUs = sess.TargetVehicleId == v.InstanceId || sess.LockedTargetVehicleId == v.InstanceId;
                    var activelyIlluminating = targetingUs ||
                                               sess.AtgmLockInputEngaged ||
                                               (!config.AtgmDefaultBeamRiding && sess.AtgmGuidedModeActive);
                    if (!activelyIlluminating || !shootersById.TryGetValue(shKvp.Key, out var sh) ||
                        !sh.IsAlive || sh.VehicleInstanceId == v.InstanceId)
                    {
                        continue;
                    }

                    var dist = Vec3.Distance(sh.AimOrigin, v.Position);
                    if (dist > maxDist || (!targetingUs && dist < 25f))
                    {
                        continue;
                    }

                    if ((targetingUs || Vec3.AngleDegrees(sh.AimForward, v.Position - sh.AimOrigin) <= beamCone) &&
                        !IsSegmentObscuredBySmoke(sh.AimOrigin, v.Position, checkSam: false, checkAtgm: true) &&
                        adapter.HasWorldLineOfSight(sh.AimOrigin, v.Position, sh.VehicleInstanceId, v.InstanceId))
                    {
                        beamIlluminated = true;
                        break;
                    }
                }

                if (beamIlluminated)
                {
                    var firstBeamTick = !timers.BeamActive;
                    timers.BeamActive = true;
                    timers.BeamWarningTimer += dt;
                    if (firstBeamTick || timers.BeamWarningTimer >= Math.Max(0.35f, gwCfg.BeamWarningIntervalSeconds))
                    {
                        timers.BeamWarningTimer = 0f;
                        BroadcastCockpitAudio(
                            v,
                            isRu ? gwCfg.RuLwrBeamEffectId : gwCfg.UsaLwrBeamEffectId,
                            isRu ? OrdnanceAudioCue.RuGroundLwrBeamWarning : OrdnanceAudioCue.GroundLwrBeamWarning,
                            gwCfg.NotifyEntireCrew);
                    }

                    var beamChatCooldown = Math.Max(1.0f, gwCfg.BeamChatCooldownSeconds);
                    if ((simClockSeconds - timers.LastBeamChatAtSeconds) >= beamChatCooldown)
                    {
                        timers.LastBeamChatAtSeconds = simClockSeconds;
                        var beamMsg = isRu
                            ? (v.HasSmokeCountermeasures
                                ? "[ШТОРА/СПЗ] ВНИМАНИЕ: ЛАЗЕРНОЕ ОБЛУЧЕНИЕ / ЗАХВАТ ПТУР! Поставьте дымы!"
                                : "[ШТОРА/СПЗ] ВНИМАНИЕ: ЛАЗЕРНОЕ ОБЛУЧЕНИЕ / ЗАХВАТ ПТУР!")
                            : (v.HasSmokeCountermeasures
                                ? "[LWR] WARNING: LASER / ATGM LOCK DETECTED! Deploy Smoke!"
                                : "[LWR] WARNING: LASER / ATGM LOCK DETECTED!");
                        BroadcastCockpitChat(v, _ => beamMsg, gwCfg.NotifyEntireCrew);
                    }
                }
                else
                {
                    timers.BeamWarningTimer = 0f;
                    timers.BeamActive = false;
                }
            }
        }

        private sealed class GroundWarningTimers
        {
            public float BeamWarningTimer;
            public bool BeamActive;
            public double LastBeamChatAtSeconds = double.NegativeInfinity;
            public float IncomingAlarmTimer;
        }

        private void UpdateSmokeClouds(float dt)
        {
            for (var i = activeSmokeClouds.Count - 1; i >= 0; i--)
            {
                activeSmokeClouds[i].RemainingSeconds -= dt;
                if (activeSmokeClouds[i].RemainingSeconds <= 0f)
                {
                    activeSmokeClouds.RemoveAt(i);
                }
            }
        }

        private void UpdateFlareDecoys(float dt)
        {
            for (var i = activeFlares.Count - 1; i >= 0; i--)
            {
                var f = activeFlares[i];
                f.RemainingSeconds -= dt;
                if (f.RemainingSeconds <= 0f)
                {
                    activeFlares.RemoveAt(i);
                    continue;
                }

                var drag = Math.Max(0f, 1f - (0.52f * dt));
                f.Velocity = new Vec3(f.Velocity.X * drag, f.Velocity.Y - (9.8f * dt), f.Velocity.Z * drag);
                f.Position = f.Position + (f.Velocity * dt);
            }
        }

        private void UpdatePendingFlareRipples(
            IReadOnlyList<OrdnanceShooterSnapshot> shooters,
            Dictionary<uint, TrackedVehicleSnapshot> vehiclesById,
            float dt)
        {
            var flareCfg = config.Flares;
            if (flareCfg == null || !flareCfg.Enabled || helicopterFlares.Count == 0)
            {
                return;
            }

            foreach (var kvp in helicopterFlares)
            {
                var vehicleInstanceId = kvp.Key;
                var state = kvp.Value;
                if (state.RemainingRippleCount <= 0)
                {
                    continue;
                }

                // Resolve LIVE aircraft pose/velocity; if vehicle is destroyed or gone, cancel remaining ripple cleanly!
                var hasLivePose = false;
                var livePos = state.LastHullPos;
                var liveFwd = state.LastHullForward;
                var liveRight = state.LastHullRight;
                var liveUp = state.LastHullUp;
                var liveVel = state.LastHullVelocity;

                if (vehiclesById.TryGetValue(vehicleInstanceId, out var liveVeh))
                {
                    if (liveVeh.IsDead || liveVeh.HealthFraction01 <= 0f)
                    {
                        state.RemainingRippleCount = 0;
                        continue;
                    }

                    hasLivePose = true;
                    livePos = liveVeh.Position;
                    if (liveVeh.Forward.SqrMagnitude > 1e-6f) liveFwd = liveVeh.Forward.Normalized;
                    if (liveVeh.Up.SqrMagnitude > 1e-6f) liveUp = liveVeh.Up.Normalized;
                    if (liveVeh.Right.SqrMagnitude > 1e-6f) liveRight = liveVeh.Right.Normalized;
                    else
                    {
                        var derivedRight = Vec3.Cross(liveUp, liveFwd).Normalized;
                        if (derivedRight.SqrMagnitude > 1e-6f) liveRight = derivedRight;
                    }

                    liveVel = liveVeh.Velocity;
                    if (liveVel.SqrMagnitude < 0.01f && computedVehicleVelocities.TryGetValue(vehicleInstanceId, out var derivedVel))
                    {
                        liveVel = derivedVel;
                    }
                }

                // Prefer exact seated pilot hull transform if available on this tick (eliminates any +0.5m aim center offset).
                if (shooters != null)
                {
                    for (var s = 0; s < shooters.Count; s++)
                    {
                        var sh = shooters[s];
                        if (sh != null && sh.IsAlive && sh.VehicleInstanceId == vehicleInstanceId && sh.SeatIndex == 0)
                        {
                            hasLivePose = true;
                            if (sh.VehiclePosition.SqrMagnitude > 1e-4f) livePos = sh.VehiclePosition;
                            if (sh.VehicleForward.SqrMagnitude > 1e-6f) liveFwd = sh.VehicleForward.Normalized;
                            if (sh.VehicleUp.SqrMagnitude > 1e-6f) liveUp = sh.VehicleUp.Normalized;
                            if (sh.VehicleRight.SqrMagnitude > 1e-6f) liveRight = sh.VehicleRight.Normalized;
                            if (sh.VehicleVelocity.SqrMagnitude >= 0.01f) liveVel = sh.VehicleVelocity;
                            break;
                        }
                    }
                }

                if (!hasLivePose)
                {
                    state.RemainingRippleCount = 0;
                    continue;
                }

                state.LastHullPos = livePos;
                state.LastHullForward = liveFwd;
                state.LastHullRight = liveRight;
                state.LastHullUp = liveUp;
                state.LastHullVelocity = liveVel;

                state.RippleTimerSeconds -= dt;
                while (state.RemainingRippleCount > 0 && state.RippleTimerSeconds <= 0f)
                {
                    state.RippleTimerSeconds += DefaultFlareRippleIntervalSeconds;
                    DispenseSingleFlareCartridge(
                        vehicleInstanceId,
                        state.ActiveSalvoId,
                        state.NextRippleSide,
                        livePos,
                        liveFwd,
                        liveRight,
                        liveUp,
                        liveVel,
                        flareCfg,
                        playAudio: true);
                    state.NextRippleSide = -state.NextRippleSide;
                    state.RemainingRippleCount--;
                }
            }
        }

        private void UpdatePendingSmokeBursts(float dt)
        {
            for (var i = pendingSmokeBursts.Count - 1; i >= 0; i--)
            {
                var b = pendingSmokeBursts[i];
                b.DelayRemainingSeconds -= dt;
                if (b.DelayRemainingSeconds <= 0f)
                {
                    RegisterSmokeCloud(
                        b.SourceVehicleInstanceId,
                        b.Center,
                        b.RadiusMeters,
                        b.DurationSeconds,
                        b.BreaksSamLock,
                        b.BreaksAtgmGuidance);
                    pendingSmokeBursts.RemoveAt(i);
                }
            }
        }

        private void UpdateSmokeSalvoCooldowns(float dt)
        {
            if (smokeSalvoCooldownByVehicle.Count == 0) return;
            smokeCooldownKeysScratch.Clear();
            foreach (var k in smokeSalvoCooldownByVehicle.Keys)
            {
                smokeCooldownKeysScratch.Add(k);
            }

            for (var i = 0; i < smokeCooldownKeysScratch.Count; i++)
            {
                var k = smokeCooldownKeysScratch[i];
                var next = smokeSalvoCooldownByVehicle[k] - dt;
                if (next <= 0f) smokeSalvoCooldownByVehicle.Remove(k);
                else smokeSalvoCooldownByVehicle[k] = next;
            }
        }

        private void UpdateFlareCooldowns(IReadOnlyList<OrdnanceShooterSnapshot> shooters, float dt)
        {
            var flareCfg = config.Flares;
            var rearmInterval = flareCfg != null ? flareCfg.AutoRearmIntervalSeconds : 0f;
            var maxCarts = flareCfg != null ? flareCfg.MaxCartridges : 24;
            var perSalvo = flareCfg != null ? Math.Max(1, flareCfg.FlaresPerSalvo) : 4;

            foreach (var kvp in helicopterFlares)
            {
                var vehicleInstanceId = kvp.Key;
                var state = kvp.Value;
                if (state.CooldownRemainingSeconds > 0f)
                {
                    state.CooldownRemainingSeconds = Math.Max(0f, state.CooldownRemainingSeconds - dt);
                }

                if (state.LockSuppressionRemainingSeconds > 0f)
                {
                    state.LockSuppressionRemainingSeconds = Math.Max(0f, state.LockSuppressionRemainingSeconds - dt);
                }

                // Gradual auto-replenish so helicopters aren't permanently out of flares for an entire session.
                if (rearmInterval > 1f && state.RemainingCartridges < maxCarts)
                {
                    state.RearmTimerSeconds += dt;
                    if (state.RearmTimerSeconds >= rearmInterval)
                    {
                        state.RearmTimerSeconds = 0f;
                        var prev = state.RemainingCartridges;
                        var next = Math.Min(maxCarts, prev + perSalvo);
                        state.RemainingCartridges = next;

                        if (next > prev && flareCfg != null && flareCfg.Enabled && shooters != null)
                        {
                            for (var i = 0; i < shooters.Count; i++)
                            {
                                var sh = shooters[i];
                                if (sh != null &&
                                    !IsSyntheticShooter(sh) &&
                                    sh.VehicleInstanceId == vehicleInstanceId &&
                                    CanOperateFlares(sh, flareCfg))
                                {
                                    adapter.NotifyPlayer(
                                        sh.PlayerId,
                                        $"IR Flares rearmed ({next}/{maxCarts}).");
                                }
                            }
                        }
                    }
                }
            }
        }

        private void PruneInactiveSessions(Dictionary<ulong, OrdnanceShooterSnapshot> activeShooters)
        {
            if (sessions.Count == 0)
            {
                return;
            }

            staleSessionsScratch.Clear();
            foreach (var kvp in sessions)
            {
                if (!activeShooters.ContainsKey(kvp.Key))
                {
                    staleSessionsScratch.Add(kvp.Key);
                }
            }

            for (var i = 0; i < staleSessionsScratch.Count; i++)
            {
                OnPlayerRemoved(staleSessionsScratch[i]);
            }
        }

        private bool CanOperateFlares(OrdnanceShooterSnapshot shooter, HelicopterFlareConfig flareCfg)
        {
            if (shooter == null || flareCfg == null || !shooter.IsAlive ||
                shooter.VehicleInstanceId == 0 || !shooter.VehicleEngine.HasValue)
            {
                return false;
            }

            // A2: Require resolved seat index; for pilot-only default (MaxFlareOperatorSeatIndex == 0),
            // explicitly require SeatIndex == 0 && IsDriver so unresolved passengers can never pass!
            if (!shooter.HasResolvedSeat)
            {
                return false;
            }

            if (!config.SupportsFlares(shooter.VehicleEngine.Value, shooter.VehicleAssetId))
            {
                return false;
            }

            return flareCfg.MaxFlareOperatorSeatIndex == 0
                ? (shooter.SeatIndex == 0 && shooter.IsDriver)
                : shooter.SeatIndex <= flareCfg.MaxFlareOperatorSeatIndex;
        }

        private Vec3 GetCachedAimPoint(OrdnanceShooterSnapshot shooter, float maxRangeMeters)
        {
            if (aimRaycastCacheScratch.TryGetValue(shooter.PlayerId, out var cached) &&
                cached.VehicleInstanceId == shooter.VehicleInstanceId &&
                cached.Origin.Equals(shooter.AimOrigin) &&
                cached.Forward.Equals(shooter.AimForward) &&
                Math.Abs(cached.MaxRangeMeters - maxRangeMeters) < 0.5f)
            {
                return cached.AimPoint;
            }

            var point = adapter.RaycastAimPoint(shooter.AimOrigin, shooter.AimForward, maxRangeMeters, shooter.VehicleInstanceId);
            aimRaycastCacheScratch[shooter.PlayerId] = new CachedAimRaycast(
                shooter.VehicleInstanceId,
                shooter.AimOrigin,
                shooter.AimForward,
                maxRangeMeters,
                point);
            return point;
        }

        private void ProcessLaserRangefinder(
            OrdnanceShooterSnapshot shooter,
            ShooterGuidanceSession session,
            bool isDigitalGuidedWeapon,
            float dt)
        {
            if (session.IsSyntheticPlayer)
            {
                return;
            }

            // A2: Skip LRF when seated in a vehicle whose seat index failed to resolve.
            if (shooter.VehicleInstanceId != 0 && !shooter.HasResolvedSeat)
            {
                ClearSessionLrf(session);
                return;
            }

            // Unified LRF readout in ONE fixed bottom-center FCS slot STRICTLY on genuine electronic FCS / LRF stations
            // (gated per-vehicle and per-seat so open mechanical/pintle mounts like 11990 UH-1H M240D never display LRF).
            var isVehicleMountedTurret = shooter.VehicleInstanceId != 0 && shooter.EquippedWeaponIsTurret;
            if (!config.SupportsLaserRangefinder(
                shooter.VehicleAssetId,
                shooter.SeatIndex,
                shooter.EquippedWeaponId,
                isVehicleMountedTurret,
                isDigitalGuidedWeapon))
            {
                ClearSessionLrf(session);
                return;
            }

            var lrfCfg = config.LaserRangefinder;
            var interval = Math.Max(0.05f, lrfCfg.UpdateIntervalSeconds);

            var weaponOrVehicleChanged =
                session.LrfVehicleInstanceId != shooter.VehicleInstanceId ||
                session.LrfSeatIndex != shooter.SeatIndex ||
                session.LrfWeaponId != shooter.EquippedWeaponId;

            if (!session.LrfOpen || weaponOrVehicleChanged)
            {
                session.LrfRefreshTimer = interval; // Fire immediately on seat/weapon entry
                session.LrfVehicleInstanceId = shooter.VehicleInstanceId;
                session.LrfSeatIndex = shooter.SeatIndex;
                session.LrfWeaponId = shooter.EquippedWeaponId;
            }
            else
            {
                session.LrfRefreshTimer += dt;
                if (session.LrfRefreshTimer < interval)
                {
                    return;
                }
            }

            session.LrfRefreshTimer = 0f;
            var maxRange = Math.Max(100f, lrfCfg.MaxRangeMeters);
            float? measured;
            if (session.LockedOrTrackedTargetDistanceMeters.HasValue)
            {
                // When tracking/locked on a target, show the exact live distance to that target in the unified LRF slot!
                measured = session.LockedOrTrackedTargetDistanceMeters.Value;
            }
            else
            {
                measured = adapter.TryRaycastLaserRange(
                    shooter.AimOrigin,
                    shooter.AimForward,
                    maxRange,
                    shooter.VehicleInstanceId,
                    out var hitDist)
                    ? hitDist
                    : (float?)null;
            }

            var formatted = FormatLaserRangefinderText(measured, maxRange, lrfCfg.RoundingStepMeters);
            if (!session.LrfOpen || !string.Equals(session.LastLrfText, formatted, StringComparison.Ordinal))
            {
                // A1: Only mark LrfOpen / LastLrfText when the shared 53095 HUD manager confirms send succeeded!
                if (adapter.UpdateLaserRangefinderHud(shooter.PlayerId, formatted))
                {
                    session.LrfOpen = true;
                    session.LastLrfText = formatted;
                }
            }
        }

        private void ClearSessionLrf(ShooterGuidanceSession session)
        {
            if (session == null)
            {
                return;
            }

            if (session.LrfOpen)
            {
                if (!session.IsSyntheticPlayer)
                {
                    adapter.ClearLaserRangefinderHud(session.PlayerId);
                }
                session.LrfOpen = false;
            }

            session.LastLrfText = string.Empty;
            session.LrfRefreshTimer = 0f;
            session.LrfVehicleInstanceId = 0U;
            session.LrfSeatIndex = 0;
            session.LrfWeaponId = 0;
        }

        private void ClearSessionHudAndLock(ShooterGuidanceSession session)
        {
            ResetLock(session);
            if (session.HudOpen)
            {
                if (!session.IsSyntheticPlayer)
                {
                    adapter.ClearTargetingHud(session.PlayerId);
                }
                session.HudOpen = false;
            }
        }

        private void ResetLock(ShooterGuidanceSession session)
        {
            StopSessionAudio(session);
            session.TargetVehicleId = 0U;
            session.LockedTargetVehicleId = 0U;
            session.LockElapsedSeconds = 0f;
            session.IsLocked = false;
            session.BlockedBySmoke = false;
            session.ActiveFlaresCanDecoy = false;
            session.AudioPulseTimer = 0f;
            session.RwrPulseTimer = 0f;
            session.RwrActiveForTarget = false;
        }

        private bool IsSyntheticShooter(OrdnanceShooterSnapshot shooter)
        {
            if (shooter == null)
            {
                return true;
            }

            return shooter.IsSyntheticPlayer ||
                   !SyntheticPlayerFilterPolicy.IsIndividualSteamAccount(shooter.PlayerId);
        }

        private bool IsPlayerSynthetic(ulong playerId)
        {
            if (!SyntheticPlayerFilterPolicy.IsIndividualSteamAccount(playerId))
            {
                return true;
            }

            return sessions.TryGetValue(playerId, out var session) && session.IsSyntheticPlayer;
        }

        private readonly struct ShooterContextKey : IEquatable<ShooterContextKey>
        {
            public ShooterContextKey(uint vehicleInstanceId, byte seatIndex, ushort weaponItemId, string profileId)
            {
                VehicleInstanceId = vehicleInstanceId;
                SeatIndex = seatIndex;
                WeaponItemId = weaponItemId;
                ProfileId = profileId ?? string.Empty;
            }

            public uint VehicleInstanceId { get; }
            public byte SeatIndex { get; }
            public ushort WeaponItemId { get; }
            public string ProfileId { get; }

            public bool Equals(ShooterContextKey other) =>
                VehicleInstanceId == other.VehicleInstanceId &&
                (VehicleInstanceId == 0U || SeatIndex == other.SeatIndex) &&
                WeaponItemId == other.WeaponItemId &&
                string.Equals(ProfileId, other.ProfileId, StringComparison.Ordinal);

            public override bool Equals(object obj) => obj is ShooterContextKey other && Equals(other);

            public override int GetHashCode() => HashCode.Combine(
                VehicleInstanceId,
                VehicleInstanceId == 0U ? (byte)0 : SeatIndex,
                WeaponItemId,
                StringComparer.Ordinal.GetHashCode(ProfileId ?? string.Empty));
        }

        private readonly struct CachedAimRaycast
        {
            public CachedAimRaycast(uint vehicleInstanceId, Vec3 origin, Vec3 forward, float maxRangeMeters, Vec3 aimPoint)
            {
                VehicleInstanceId = vehicleInstanceId;
                Origin = origin;
                Forward = forward;
                MaxRangeMeters = maxRangeMeters;
                AimPoint = aimPoint;
            }

            public uint VehicleInstanceId { get; }
            public Vec3 Origin { get; }
            public Vec3 Forward { get; }
            public float MaxRangeMeters { get; }
            public Vec3 AimPoint { get; }
        }

        private readonly struct AutoClassifyCacheKey : IEquatable<AutoClassifyCacheKey>
        {
            public AutoClassifyCacheKey(
                ushort weaponId,
                Guid weaponGuid,
                ushort magazineId,
                ushort vehicleAssetId,
                sbyte engineCode,
                bool isVehicleMounted,
                string weaponAssetName,
                string weaponDisplayName,
                string magazineAssetName,
                string vehicleAssetName,
                string vehicleDisplayName)
            {
                WeaponId = weaponId;
                WeaponGuid = weaponGuid;
                MagazineId = magazineId;
                VehicleAssetId = vehicleAssetId;
                EngineCode = engineCode;
                IsVehicleMounted = isVehicleMounted;
                WeaponAssetName = weaponAssetName;
                WeaponDisplayName = weaponDisplayName;
                MagazineAssetName = magazineAssetName;
                VehicleAssetName = vehicleAssetName;
                VehicleDisplayName = vehicleDisplayName;
            }

            public ushort WeaponId { get; }
            public Guid WeaponGuid { get; }
            public ushort MagazineId { get; }
            public ushort VehicleAssetId { get; }
            public sbyte EngineCode { get; }
            public bool IsVehicleMounted { get; }
            public string WeaponAssetName { get; }
            public string WeaponDisplayName { get; }
            public string MagazineAssetName { get; }
            public string VehicleAssetName { get; }
            public string VehicleDisplayName { get; }

            public bool Equals(AutoClassifyCacheKey other) =>
                WeaponId == other.WeaponId &&
                WeaponGuid == other.WeaponGuid &&
                MagazineId == other.MagazineId &&
                VehicleAssetId == other.VehicleAssetId &&
                EngineCode == other.EngineCode &&
                IsVehicleMounted == other.IsVehicleMounted &&
                string.Equals(WeaponAssetName, other.WeaponAssetName, StringComparison.Ordinal) &&
                string.Equals(WeaponDisplayName, other.WeaponDisplayName, StringComparison.Ordinal) &&
                string.Equals(MagazineAssetName, other.MagazineAssetName, StringComparison.Ordinal) &&
                string.Equals(VehicleAssetName, other.VehicleAssetName, StringComparison.Ordinal) &&
                string.Equals(VehicleDisplayName, other.VehicleDisplayName, StringComparison.Ordinal);

            public override bool Equals(object obj) => obj is AutoClassifyCacheKey other && Equals(other);

            public override int GetHashCode()
            {
                var h = new HashCode();
                h.Add(WeaponId);
                h.Add(WeaponGuid);
                h.Add(MagazineId);
                h.Add(VehicleAssetId);
                h.Add(EngineCode);
                h.Add(IsVehicleMounted);
                h.Add(WeaponAssetName, StringComparer.Ordinal);
                h.Add(WeaponDisplayName, StringComparer.Ordinal);
                h.Add(MagazineAssetName, StringComparer.Ordinal);
                h.Add(VehicleAssetName, StringComparer.Ordinal);
                h.Add(VehicleDisplayName, StringComparer.Ordinal);
                return h.ToHashCode();
            }
        }

        private sealed class ShooterGuidanceSession
        {
            public ShooterGuidanceSession(ulong playerId) => PlayerId = playerId;

            public ulong PlayerId { get; }
            public bool IsSyntheticPlayer { get; set; }
            public ShooterContextKey ActiveContext { get; set; }
            public string ActiveProfileId { get; set; } = string.Empty;
            public uint ActiveVehicleInstanceId { get; set; }
            public WeaponGuidanceKind ActiveGuidanceKind { get; set; }
            public string EffectiveFlareKeyLabel { get; set; } = string.Empty;
            public uint TargetVehicleId { get; set; }
            public uint LockedTargetVehicleId { get; set; }
            public float LockElapsedSeconds { get; set; }
            public float RequiredLockDurationSeconds { get; set; }
            public bool IsLocked { get; set; }
            public bool BlockedBySmoke { get; set; }
            public bool ActiveFlaresCanDecoy { get; set; }
            public bool AtgmGuidedModeActive { get; set; }
            public bool AtgmLockInputEngaged { get; set; }
            public bool GuidanceToggleLatch { get; set; }
            public bool PrevGuidanceKeyDown { get; set; }
            public bool PrevFlareKeyDown { get; set; }
            public bool HudOpen { get; set; }
            public float? LockedOrTrackedTargetDistanceMeters { get; set; }
            public bool LrfOpen { get; set; }
            public string LastLrfText { get; set; } = string.Empty;
            public float LrfRefreshTimer { get; set; }
            public uint LrfVehicleInstanceId { get; set; }
            public byte LrfSeatIndex { get; set; }
            public ushort LrfWeaponId { get; set; }
            public ushort ActiveAudioEffectId { get; set; }
            public bool ActiveAudioIsLockTone { get; set; }
            public double ActiveAudioStartedAtSeconds { get; set; }
            public float AudioPulseTimer { get; set; }
            public float RwrPulseTimer { get; set; }
            public bool RwrActiveForTarget { get; set; }
            public float FlareDecoyedHudRemainingSeconds { get; set; }
        }

        private sealed class HelicopterFlareState
        {
            public HelicopterFlareState(int cartridges) => RemainingCartridges = cartridges;
            public int RemainingCartridges { get; set; }
            public float CooldownRemainingSeconds { get; set; }
            public float LockSuppressionRemainingSeconds { get; set; }
            public float RearmTimerSeconds { get; set; }
            public int RemainingRippleCount { get; set; }
            public float RippleTimerSeconds { get; set; }
            public float NextRippleSide { get; set; } = 1f;
            public ulong ActiveSalvoId { get; set; }
            public Vec3 LastHullPos { get; set; }
            public Vec3 LastHullForward { get; set; } = Vec3.Forward;
            public Vec3 LastHullRight { get; set; } = new Vec3(1f, 0f, 0f);
            public Vec3 LastHullUp { get; set; } = Vec3.Up;
            public Vec3 LastHullVelocity { get; set; }
        }

        private sealed class PendingSmokeBurst
        {
            public uint SourceVehicleInstanceId { get; set; }
            public Vec3 Center { get; set; }
            public float RadiusMeters { get; set; }
            public float DurationSeconds { get; set; }
            public float DelayRemainingSeconds { get; set; }
            public bool BreaksSamLock { get; set; } = true;
            public bool BreaksAtgmGuidance { get; set; } = true;
        }

        private sealed class HelicopterWarningTimers
        {
            public float MissileAlarmTimer { get; set; }
            public float LowHealthAlarmTimer { get; set; }
            public double LastLockChatAtSeconds { get; set; } = double.NegativeInfinity;
        }
    }
}
