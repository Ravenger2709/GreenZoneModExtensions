using System.Collections.Generic;
using GreenZone.ModExtensions.Modules.GuidedOrdnance;

namespace GreenZone.ModExtensions.Modules.MortarArtillery
{
    /// <summary>
    /// Engine-independent adapter contract for <see cref="MortarArtilleryCoordinator"/>
    /// using strictly native Unturned uGUI RPCs (zero HTTP server, zero extra ports).
    /// </summary>
    public interface IMortarArtilleryAdapter
    {
        bool IsWorldLoaded { get; }

        /// <summary>Returns current level map width in meters (e.g. 512, 1024, 2048, 4096).</summary>
        float GetMapSizeMeters();

        /// <summary>Returns all real human players currently seated inside any vehicle.</summary>
        IReadOnlyList<MortarOperatorSnapshot> GetSeatedOperators();

        /// <summary>Reads a live, non-stale operator snapshot at the exact moment a UI button is clicked in <c>Update()</c>.</summary>
        bool TryGetLiveOperatorSnapshot(ulong playerId, out MortarOperatorSnapshot snapshot);

        /// <summary>Opens the modal Artillery Computer UI (enabling mouse cursor via <c>EPluginWidgetFlags.Modal</c>).</summary>
        void OpenArtilleryUi(ulong playerId, MortarUiRenderState initialState);

        /// <summary>Updates text labels, native 24×24 map markers, and 5-row salvo tracker via delta-diff RPCs.</summary>
        void UpdateArtilleryUi(ulong playerId, MortarUiRenderState state);

        /// <summary>Closes the modal Artillery Computer UI and restores normal camera control.</summary>
        void CloseArtilleryUi(ulong playerId);

        /// <summary>Updates the compact non-modal telemetry HUD (Range / Min-Max / Azimuth / Ammo / ETA). Returns <see langword="true"/> only when sent.</summary>
        bool UpdateNonModalHud(ulong playerId, MortarHudRenderState state);

        /// <summary>Clears the compact non-modal telemetry HUD (releasing only the Mortar consumer on shared <c>53095</c>).</summary>
        void ClearNonModalHud(ulong playerId);

        /// <summary>
        /// Grants a temporary guarded GPS item (<paramref name="gpsItemId"/>) if the player does not already own
        /// an <c>ItemMapAsset</c> (GPS/Chart). Cannot be dropped, stashed, or salvaged while seated.
        /// </summary>
        TempGpsGrantStatus TryGrantTemporaryGps(ulong playerId, ushort gpsItemId);

        /// <summary>Removes any temporary granted GPS for <paramref name="playerId"/> and detaches drop/storage guards.</summary>
        void RevokeTemporaryGps(ulong playerId, bool saveInventory = false);

        /// <summary>
        /// Temporarily strips all active granted temporary GPS items from live player inventories immediately
        /// before <c>SaveManager.save()</c> writes <c>Inventory.dat</c>, returning affected player IDs for restoration on post-save.
        /// </summary>
        IReadOnlyList<ulong> SuspendTemporaryGpsForSave();

        /// <summary>Discards any suspended temporary GPS tracking during server shutdown so post-save never re-grants them.</summary>
        void DiscardSuspendedTempGps();

        /// <summary>Updates the player's native <c>M</c> map RMB marker label via <c>PlayerQuests.replicateSetMarker</c>.</summary>
        void UpdateMapMarkerLabel(ulong playerId, Vec3 markerWorldPos, string label);

        /// <summary>
        /// Safely restores or clears the player's native <c>M</c> map marker text override without deleting their marker
        /// and without overwriting a newly placed custom marker at a different position.
        /// </summary>
        void ClearMapMarkerLabel(ulong playerId, string restoreLabel, Vec2 expectedMarkerPos, string lastManagedLabel);

        /// <summary>
        /// Verifies live mortar turret seat/hatch/weapon state and consumes 1 mortar round from the player's
        /// equipped mortar turret magazine (synchronizing <c>Passenger.state</c>).
        /// </summary>
        bool TryConsumeMortarShell(
            ulong playerId,
            uint vehicleInstanceId,
            byte expectedSeatIndex,
            bool requireHatchOpen,
            ushort expectedTurretWeaponItemId,
            ushort expectedTurretMagazineItemId);

        /// <summary>
        /// Restores <paramref name="preFireAmmo"/> back into the turret weapon/passenger state and unconditionally
        /// calls <c>sendUpdateState()</c> when a vanilla LMB shot is cancelled inside <c>UseableGun.onProjectileSpawned</c>
        /// (preventing both <c>1..15 -&gt; 16</c> ammo duplication and <c>16 -&gt; 15</c> shell burn).
        /// </summary>
        bool TryRefundMortarShell(
            ulong playerId,
            uint vehicleInstanceId,
            byte expectedSeatIndex,
            ushort expectedTurretWeaponItemId,
            ushort expectedTurretMagazineItemId,
            byte preFireAmmo);

        /// <summary>Resolves impact ground/roof Y elevation at arbitrary world <c>(X, Z)</c> (works beyond 500m).</summary>
        float ResolveSurfaceHeight(float worldX, float worldZ);

        /// <summary>Triggers launch muzzle flash/smoke or incoming mortar whistle <c>EffectAsset</c>.</summary>
        void TriggerWorldEffect(ushort effectId, Vec3 position, Vec3 direction, float relevantDistance, bool reliable);

        /// <summary>Executes authoritative mortar blast damage at <paramref name="impactPos"/> credited to <paramref name="shooterPlayerId"/>.</summary>
        void TriggerMortarExplosion(
            Vec3 impactPos,
            float blastRadiusMeters,
            ulong shooterPlayerId,
            ushort explosionEffectId,
            float playerDamage,
            float zombieDamage,
            float vehicleDamage,
            float barricadeDamage,
            float structureDamage);

        void NotifyPlayer(ulong playerId, string message);

        float NextRandom01();
    }
}
