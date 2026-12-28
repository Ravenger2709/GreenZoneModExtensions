using System.Collections.Generic;

namespace GreenZone.ModExtensions.Modules.GuidedOrdnance
{
    /// <summary>
    /// Engine-independent world and UI adapter contract for <see cref="GuidedOrdnanceCoordinator"/>.
    /// </summary>
    public interface IGuidedOrdnanceWorldAdapter
    {
        bool IsWorldLoaded { get; }

        /// <summary>Returns all active real human players holding a weapon or seated in a vehicle.</summary>
        IReadOnlyList<OrdnanceShooterSnapshot> GetActiveShooters();

        /// <summary>Returns all live vehicles in the world (used for SAM aircraft acquisition and PN intercept).</summary>
        IReadOnlyList<TrackedVehicleSnapshot> GetTrackedVehicles();

        /// <summary>Returns <see langword="true"/> if solid world geometry (terrain/buildings/trees) does NOT occlude the ray.</summary>
        bool HasWorldLineOfSight(Vec3 from, Vec3 to, uint ignoreSourceVehicleId, uint ignoreTargetVehicleId);

        /// <summary>Raycasts the shooter's aim ray into the world and returns the crosshair aim point.</summary>
        Vec3 RaycastAimPoint(Vec3 origin, Vec3 forward, float maxDistanceMeters, uint ignoreVehicleId);

        /// <summary>Raycasts a Laser Rangefinder (LRF) beam up to <paramref name="maxDistanceMeters"/>, ignoring own vehicle colliders.</summary>
        bool TryRaycastLaserRange(Vec3 origin, Vec3 forward, float maxDistanceMeters, uint ignoreVehicleId, out float distanceMeters);

        /// <summary>Advances a missile collision step with <c>Physics.SphereCastNonAlloc</c>, ignoring its launch vehicle and shooter.</summary>
        MissileHitResult ProbeMissileStep(Vec3 from, Vec3 to, float radiusMeters, uint ignoreSourceVehicleId, ulong ignoreShooterPlayerId);

        /// <summary>Spawns a directional or point Unturned <c>EffectAsset</c> visible within <paramref name="relevantDistance"/>.</summary>
        void TriggerWorldEffect(ushort effectId, Vec3 position, Vec3 direction, float relevantDistance, bool reliable);

        /// <summary>Plays a private 2D/cockpit audio cue for a single player (SAM seeker/lock tones, RWR warnings).</summary>
        void TriggerPlayerAudioCue(ulong playerId, ushort effectId, OrdnanceAudioCue cue);

        /// <summary>Immediately clears/silences a private player audio effect via <c>EffectManager.ClearEffectByGuid</c>.</summary>
        void StopPlayerAudioCue(ulong playerId, ushort effectId);

        /// <summary>Updates the digital targeting HUD (closing square brackets + lock readout) for a player. Returns <see langword="true"/> only when actually sent.</summary>
        bool UpdateTargetingHud(ulong playerId, HudBracketState state);

        /// <summary>Clears any open targeting HUD for a player (preserving live LRF or Mortar panels if active).</summary>
        void ClearTargetingHud(ulong playerId);

        /// <summary>Updates the compact bottom-center Laser Rangefinder readout (<c>LrfRangeText</c>) on <c>53095</c>. Returns <see langword="true"/> only when actually sent.</summary>
        bool UpdateLaserRangefinderHud(ulong playerId, string lrfText);

        /// <summary>Hides the Laser Rangefinder readout (<c>LrfRangePanel</c>) and tears down <c>53095</c> only if no other consumer remains active.</summary>
        void ClearLaserRangefinderHud(ulong playerId);

        /// <summary>Executes authoritative blast damage (<c>DamageTool.explode</c>) credited to <paramref name="instigatorPlayerId"/>.</summary>
        void TriggerExplosion(
            Vec3 position,
            float blastRadiusMeters,
            ulong instigatorPlayerId,
            ushort explosionEffectId,
            float playerDamage,
            float zombieDamage,
            float vehicleDamage,
            float barricadeDamage,
            float structureDamage);

        /// <summary>Sends a lightweight chat/toast notification to a player.</summary>
        void NotifyPlayer(ulong playerId, string message);

        /// <summary>Returns a deterministic [0..1) random value (injectable in unit tests).</summary>
        float NextRandom01();
    }
}
