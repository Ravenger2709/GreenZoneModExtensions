using System;
using System.Collections.Generic;
using GreenZone.ModExtensions.Contracts;
using GreenZone.ModExtensions.Modules.GuidedOrdnance;
using GreenZone.ModExtensions.Modules.VehicleBallistics;
using GreenZone.ModExtensions.Modules.VehicleRaidProtection;

namespace GreenZone.ModExtensions.Modules.MortarArtillery
{
    /// <summary>
    /// Deterministic Arma 2 OA-style zero-port native uGUI Mortar Artillery Computer coordinator:
    /// renders static range rings + native 24×24 dotted trajectories, target crosshair, stepping flying shell icons,
    /// impact flashes, and a 5-slot per-shell Salvo ETA Tracker strictly over Unturned's built-in Steam UI RPCs
    /// (zero HTTP server, zero router port forwarding), re-validates live mortar origin/hatch/ammo on FIRE,
    /// triggers incoming mortar whistle 1.65s before impact, and executes server-authoritative high-angle impacts (>500m!).
    /// </summary>
    public sealed class MortarArtilleryCoordinator
    {
        public const string CellButtonPrefix = "ArtCell_";
        public const string FireButtonName = "ArtFire";
        public const string CancelButtonName = "ArtCancel";
        public const string UseMarkerButtonName = "ArtUseMarker";

        private const float CooldownExpireEpsilonSeconds = 0.0005f;
        private const double CooldownNotifyThrottleSeconds = 0.75;

        private readonly MortarArtilleryConfig config;
        private readonly IMortarArtilleryAdapter adapter;
        private readonly IModExtensionsHost host;
        private readonly string moduleId;

        private readonly Dictionary<ulong, MortarOperatorSession> sessions =
            new Dictionary<ulong, MortarOperatorSession>();

        private readonly Dictionary<uint, float> vehicleReloadCooldowns =
            new Dictionary<uint, float>();

        private readonly Dictionary<uint, PendingReloadReadyNotice> pendingReloadReadyByVehicle =
            new Dictionary<uint, PendingReloadReadyNotice>();

        private readonly Dictionary<(uint VehicleInstanceId, string ProfileId), int> nextDisplayNumberByVehicle =
            new Dictionary<(uint VehicleInstanceId, string ProfileId), int>();

        private readonly Dictionary<ulong, MortarOperatorSnapshot> activeOperatorsByIdScratch =
            new Dictionary<ulong, MortarOperatorSnapshot>(16);

        private readonly List<ulong> staleOperatorIdsScratch = new List<ulong>(8);
        private readonly HashSet<ulong> immediateUpdatePlayersScratch = new HashSet<ulong>();
        private readonly HashSet<ulong> activeShellPlayersScratch = new HashSet<ulong>();
        private readonly List<(ulong ShellId, string RowText)> salvoStackEntriesScratch = new List<(ulong ShellId, string RowText)>(12);
        private readonly List<uint> cooldownKeysBuffer = new List<uint>();
        private readonly List<ActiveMortarShell> activeShells = new List<ActiveMortarShell>();
        private readonly List<ActiveMortarShell> operatorShellScratch = new List<ActiveMortarShell>();
        private readonly HashSet<ulong> suspendedTempGpsForSave = new HashSet<ulong>();
        private ulong nextShellId = 1UL;
        private double simClockSeconds;
        private bool isShuttingDown;

        public MortarArtilleryCoordinator(
            MortarArtilleryConfig config,
            IMortarArtilleryAdapter adapter,
            IModExtensionsHost host = null,
            string moduleId = "mortar-artillery")
        {
            this.config = config ?? throw new ArgumentNullException(nameof(config));
            this.adapter = adapter ?? throw new ArgumentNullException(nameof(adapter));
            this.host = host;
            this.moduleId = string.IsNullOrWhiteSpace(moduleId) ? "mortar-artillery" : moduleId;
        }

        public MortarArtilleryConfig Config => config;
        public IReadOnlyList<ActiveMortarShell> ActiveShells => activeShells;

        public bool IsComputerOpen(ulong playerId) =>
            sessions.TryGetValue(playerId, out var s) && s.IsUiOpen;

        public bool IsNonModalHudOpen(ulong playerId) =>
            sessions.TryGetValue(playerId, out var s) && s.IsNonModalHudOpen;

        public bool HasTemporaryGps(ulong playerId) =>
            sessions.TryGetValue(playerId, out var s) && s.HasTemporaryGps;

        public string GetLastAppliedMarkerLabel(ulong playerId) =>
            sessions.TryGetValue(playerId, out var s) && s.HasAppliedMarkerLabel ? s.LastAppliedMarkerLabel : string.Empty;

        public MortarFiringSolution GetSelectedSolution(ulong playerId) =>
            sessions.TryGetValue(playerId, out var s) ? s.SelectedSolution : null;

        public void OnFixedTick(float deltaTime)
        {
            if (!adapter.IsWorldLoaded || deltaTime <= 0f || float.IsNaN(deltaTime) || float.IsInfinity(deltaTime))
            {
                return;
            }

            var dt = Math.Min(deltaTime, 0.25f);
            simClockSeconds += dt;

            var operators = adapter.GetSeatedOperators() ?? Array.Empty<MortarOperatorSnapshot>();
            UpdateReloadCooldowns(dt, operators);

            var activeById = activeOperatorsByIdScratch;
            activeById.Clear();

            for (var i = 0; i < operators.Count; i++)
            {
                var op = operators[i];
                if (op == null || op.PlayerId == 0)
                {
                    continue;
                }

                activeById[op.PlayerId] = op;
                ProcessOperatorTick(op, dt);
            }

            PruneInactiveOperators(activeById);
            UpdateActiveShellsAndImpacts(dt);
        }

        /// <summary>Handles a UI button click from the Artillery Computer panel (<c>ArtCell_R_C</c>, <c>ArtFire</c>, <c>ArtCancel</c>, <c>ArtUseMarker</c>).</summary>
        public bool OnUiButtonClicked(ulong playerId, string buttonName)
        {
            if (string.IsNullOrWhiteSpace(buttonName) || !sessions.TryGetValue(playerId, out var session) || !session.IsUiOpen)
            {
                return false;
            }

            var trimmed = buttonName.Trim();
            if (string.Equals(trimmed, CancelButtonName, StringComparison.OrdinalIgnoreCase))
            {
                CloseComputerForSession(session);
                return true;
            }

            if (string.Equals(trimmed, FireButtonName, StringComparison.OrdinalIgnoreCase))
            {
                TryFireSelectedSolution(session);
                return true;
            }

            if (string.Equals(trimmed, UseMarkerButtonName, StringComparison.OrdinalIgnoreCase))
            {
                SelectMapMarkerTarget(session);
                return true;
            }

            if (trimmed.StartsWith(CellButtonPrefix, StringComparison.OrdinalIgnoreCase))
            {
                var rest = trimmed.Substring(CellButtonPrefix.Length);
                var sep = rest.IndexOf('_');
                if (sep > 0 && sep < rest.Length - 1 &&
                    int.TryParse(rest.Substring(0, sep), out var row) &&
                    int.TryParse(rest.Substring(sep + 1), out var col))
                {
                    SelectGridCellTarget(session, row, col);
                    return true;
                }
            }

            return false;
        }

        /// <summary>Maps Unturned's <c>SteamPlayer.language</c> string to <see cref="MortarUiLanguage"/>.</summary>
        public static MortarUiLanguage ResolveLanguageFromClientLocale(string clientLanguage)
        {
            if (string.IsNullOrWhiteSpace(clientLanguage))
            {
                return MortarUiLanguage.English;
            }

            var trimmed = clientLanguage.Trim();
            if (trimmed.StartsWith("Russian", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(trimmed, "ru", StringComparison.OrdinalIgnoreCase) ||
                trimmed.StartsWith("ru-", StringComparison.OrdinalIgnoreCase) ||
                trimmed.StartsWith("ru_", StringComparison.OrdinalIgnoreCase))
            {
                return MortarUiLanguage.Russian;
            }

            return MortarUiLanguage.English;
        }

        /// <summary>Explicitly toggles the Artillery Computer for an operator (used by keybind or chat command).</summary>
        public bool TryToggleComputer(MortarOperatorSnapshot op)
        {
            if (op == null || !op.IsAlive)
            {
                return false;
            }

            if (!sessions.TryGetValue(op.PlayerId, out var session))
            {
                session = new MortarOperatorSession(op.PlayerId);
                sessions[op.PlayerId] = session;
            }

            session.LastOperator = op;

            if (session.IsUiOpen)
            {
                CloseComputerForSession(session);
                return true;
            }

            var profile = config.FindMatchingProfile(op.VehicleAssetGuid, op.VehicleAssetId, op.SeatIndex);
            if (profile == null)
            {
                return false;
            }

            if (profile.RequireHatchOpen && !op.IsHatchOpen)
            {
                adapter.NotifyPlayer(
                    op.PlayerId,
                    op.Language == MortarUiLanguage.Russian
                        ? "Сначала открой люк миномётного отсека (Left Ctrl)."
                        : "Open the mortar bay hatch first (Left Ctrl).");
                return false;
            }

            session.ActiveProfile = profile;
            session.ActiveVehicleInstanceId = op.VehicleInstanceId;
            session.Viewport = MortarBallisticsEngine.CreateViewport(
                profile,
                new Vec2(op.VehiclePosition.X, op.VehiclePosition.Z),
                adapter.GetMapSizeMeters());

            // Auto-sync active native RMB map marker when opening the manual fire-control grid UI.
            session.SelectedSolution = (config.EnableNativeMapMarkerWorkflow && op.HasMapMarker)
                ? MortarBallisticsEngine.ComputeFiringSolution(profile, session.Viewport, op.MapMarkerWorld)
                : null;
            session.IsUiOpen = true;
            session.UiRefreshAccumulator = 0f;
            session.LastCellClickClock = -10.0;

            ClearNonModalHudForSession(session);

            var shells = CollectShellsForOperator(op.PlayerId, op.VehicleInstanceId, profile.ProfileId);
            var state = BuildUiState(session, shells);
            adapter.OpenArtilleryUi(op.PlayerId, state);
            return true;
        }

        /// <summary>Fires directly at the operator's active native <c>M</c> map RMB marker (via hotkey or <c>/mortar fire</c>).</summary>
        public bool TryFireAtActiveMarker(ulong playerId, out string feedback)
        {
            feedback = string.Empty;
            if (!adapter.TryGetLiveOperatorSnapshot(playerId, out var op) || op == null || !op.IsAlive)
            {
                feedback = "You must be seated in the mortar operator position.";
                return false;
            }

            var isRu = op.Language == MortarUiLanguage.Russian;
            var profile = config.FindMatchingProfile(op.VehicleAssetGuid, op.VehicleAssetId, op.SeatIndex);
            if (profile == null)
            {
                feedback = isRu ? "Эта позиция не оснащена миномётом." : "This seat is not equipped with a mortar.";
                return false;
            }

            if (!sessions.TryGetValue(playerId, out var session))
            {
                session = new MortarOperatorSession(playerId);
                sessions[playerId] = session;
            }

            session.LastOperator = op;
            session.ActiveProfile = profile;
            EnsureSeatInitialized(session, op, profile);

            if (!op.HasMapMarker)
            {
                feedback = isRu
                    ? "Поставь метку ПКМ на карте (M) перед выстрелом."
                    : "Place a RMB marker on your map (M) before firing.";
                adapter.NotifyPlayer(playerId, feedback);
                return false;
            }

            if (!ExecuteMortarShot(session, op, profile, op.MapMarkerWorld, consumeAmmo: true, playMuzzleEffect: true, notifyOnLaunch: false, out var error))
            {
                feedback = error;
                return false;
            }

            var sol = session.SelectedSolution;
            var cooldownSeconds = Math.Max(0.5f, profile.ReloadCooldownSeconds);
            feedback = FormatShotFiredMessage(sol, cooldownSeconds, op.Language);
            return true;
        }

        /// <summary>
        /// Computes the exact restored ammo byte when cancelling a vanilla LMB shot synchronously inside
        /// <c>UseableGun.onProjectileSpawned</c> (where <c>eq.state[10]</c> still holds the pre-fire count <c>N</c>,
        /// while private <c>UseableGun.ammo</c> has already been decremented to <c>N - 1</c>).
        /// Never adds <c>+1</c>; clamps to <paramref name="maxMagazineAmmo"/> and returns <see langword="false"/> only when <c>0</c>.
        /// </summary>
        public static bool TryComputeRefundedPreFireAmmo(byte preFireAmmo, byte maxMagazineAmmo, out byte restoredAmmo)
        {
            restoredAmmo = 0;
            if (preFireAmmo == 0)
            {
                return false;
            }

            var cap = maxMagazineAmmo > 0 ? maxMagazineAmmo : byte.MaxValue;
            restoredAmmo = preFireAmmo > cap ? cap : preFireAmmo;
            return restoredAmmo > 0;
        }

        /// <summary>
        /// Intercepts vanilla turret LMB firing (<c>UseableGun.onProjectileSpawned</c>) when the operator has an active
        /// native RMB map marker: suppresses the short-range vanilla rocket and fires the authoritative high-angle shell
        /// directly to the map marker, returning a structured <see cref="MortarProjectileHandleOutcome"/> and logging a
        /// warning if shell refund fails on rejection.
        /// </summary>
        public MortarProjectileHandleOutcome HandleTurretProjectileFired(
            MortarOperatorSnapshot op,
            byte preFireAmmo,
            out string failureReason)
        {
            failureReason = string.Empty;
            if (op == null || !op.IsAlive)
            {
                return MortarProjectileHandleOutcome.Ignored;
            }

            var profile = config.FindMatchingProfile(op.VehicleAssetGuid, op.VehicleAssetId, op.SeatIndex);
            if (profile == null)
            {
                return MortarProjectileHandleOutcome.Ignored;
            }

            // Direct-fire path (no active map marker or native marker workflow disabled):
            // Leave the vanilla projectile untouched (Firerate=150 enforces 3.0s on client & server),
            // while starting the synchronized reload timer + ready chat notification so direct-fire,
            // /mortar fire, HUD telemetry, and chat stay strictly in sync.
            if (!config.EnableNativeMapMarkerWorkflow || !op.HasMapMarker)
            {
                if (op.AvailableShells > 0 || preFireAmmo > 0)
                {
                    if (!sessions.TryGetValue(op.PlayerId, out var directSession))
                    {
                        directSession = new MortarOperatorSession(op.PlayerId);
                        sessions[op.PlayerId] = directSession;
                    }

                    directSession.LastOperator = op;
                    directSession.ActiveProfile = profile;
                    EnsureSeatInitialized(directSession, op, profile);
                    StartVehicleReloadCooldown(directSession, op, profile);
                    if (config.EnableNonModalHud && !directSession.IsUiOpen)
                    {
                        PushNonModalHudIfChanged(directSession, op, profile, 0f, forceImmediate: true);
                    }
                }

                return MortarProjectileHandleOutcome.Ignored;
            }

            if (!sessions.TryGetValue(op.PlayerId, out var session))
            {
                session = new MortarOperatorSession(op.PlayerId);
                sessions[op.PlayerId] = session;
            }

            session.LastOperator = op;
            session.ActiveProfile = profile;
            EnsureSeatInitialized(session, op, profile);

            // Check out-of-ammo FIRST: at 0 shells (including empty/unloaded LoadedMagazineItemId == 0),
            // NEVER report an incompatible/wrong magazine type!
            if (op.AvailableShells <= 0 && preFireAmmo == 0)
            {
                failureReason = FormatOutOfAmmoMessage(op.Language);
                adapter.NotifyPlayer(op.PlayerId, failureReason);
                return MortarProjectileHandleOutcome.RejectedRefunded;
            }

            // A9: Report incompatible magazine ONLY when a non-zero incompatible magazine is actually loaded!
            if (HasIncompatibleLoadedMagazine(op))
            {
                failureReason = FormatIncompatibleMagazineMessage(op.Language);
                adapter.NotifyPlayer(op.PlayerId, failureReason);
                var magRefunded = adapter.TryRefundMortarShell(
                    op.PlayerId,
                    op.VehicleInstanceId,
                    profile.SeatIndex,
                    profile.TurretWeaponItemId,
                    profile.TurretMagazineItemId,
                    preFireAmmo);
                if (!magRefunded)
                {
                    host?.LogWarning(
                        moduleId,
                        $"Failed to refund mortar shell after incompatible magazine rejection (player={op.PlayerId}, vehicle={op.VehicleInstanceId}, seat={profile.SeatIndex}, mag={op.LoadedMagazineItemId}, preFireAmmo={preFireAmmo}).");
                    return MortarProjectileHandleOutcome.RejectedRefundFailed;
                }

                return MortarProjectileHandleOutcome.RejectedRefunded;
            }

            // Vanilla UseableGun already decremented private ammo (N -> N-1) and played Shoot.ogg + silent 53012 flash on LMB.
            // If shot is rejected, restore preFireAmmo (N) immediately via sendUpdateState() BEFORE fire() writes state[10]!
            if (!ExecuteMortarShot(session, op, profile, op.MapMarkerWorld, consumeAmmo: false, playMuzzleEffect: false, notifyOnLaunch: true, out failureReason))
            {
                var refunded = adapter.TryRefundMortarShell(
                    op.PlayerId,
                    op.VehicleInstanceId,
                    profile.SeatIndex,
                    profile.TurretWeaponItemId,
                    profile.TurretMagazineItemId,
                    preFireAmmo);
                if (!refunded)
                {
                    host?.LogWarning(
                        moduleId,
                        $"Failed to refund mortar shell after LMB rejection (player={op.PlayerId}, vehicle={op.VehicleInstanceId}, seat={profile.SeatIndex}, preFireAmmo={preFireAmmo}, reason='{failureReason}').");
                    return MortarProjectileHandleOutcome.RejectedRefundFailed;
                }

                return MortarProjectileHandleOutcome.RejectedRefunded;
            }

            return MortarProjectileHandleOutcome.Accepted;
        }

        /// <summary>
        /// Backwards-compatible wrapper around <see cref="HandleTurretProjectileFired"/> returning <see langword="true"/>
        /// whenever the vanilla LMB projectile should be suppressed.
        /// </summary>
        public bool TryHandleTurretProjectileFired(MortarOperatorSnapshot op, byte preFireAmmo, out bool shouldRefundShell)
        {
            var outcome = HandleTurretProjectileFired(op, preFireAmmo, out _);
            shouldRefundShell = outcome == MortarProjectileHandleOutcome.RejectedRefunded ||
                                outcome == MortarProjectileHandleOutcome.RejectedRefundFailed;
            return outcome != MortarProjectileHandleOutcome.Ignored;
        }

        /// <summary>Convenience overload using <see cref="MortarOperatorSnapshot.AvailableShells"/> as <c>preFireAmmo</c>.</summary>
        public bool TryHandleTurretProjectileFired(MortarOperatorSnapshot op, out bool shouldRefundShell)
        {
            var preFireAmmo = op != null
                ? (byte)Math.Max(0, Math.Min(byte.MaxValue, op.AvailableShells))
                : (byte)0;
            return TryHandleTurretProjectileFired(op, preFireAmmo, out shouldRefundShell);
        }

        /// <summary>Returns a human-readable single-line telemetry summary for <c>/mortar status</c>.</summary>
        public string DescribeOperatorStatus(ulong playerId)
        {
            if (!adapter.TryGetLiveOperatorSnapshot(playerId, out var op) || op == null)
            {
                return "Not seated in a mortar operator position.";
            }

            var isRu = op.Language == MortarUiLanguage.Russian;
            var profile = config.FindMatchingProfile(op.VehicleAssetGuid, op.VehicleAssetId, op.SeatIndex);
            if (profile == null)
            {
                return isRu ? "Эта позиция не поддерживает миномётную систему." : "This seat does not support the mortar system.";
            }

            var vp = MortarBallisticsEngine.CreateViewport(profile, new Vec2(op.VehiclePosition.X, op.VehiclePosition.Z), adapter.GetMapSizeMeters());
            if (isRu)
            {
                var hatchRu = (!profile.RequireHatchOpen || op.IsHatchOpen) ? "люк открыт" : "ЛЮК ЗАКРЫТ (LCtrl)";
                if (!op.HasMapMarker)
                {
                    return $"M121 120мм: {hatchRu} | БК {op.AvailableShells} | дальность {vp.EffectiveMinRangeMeters:F0}-{vp.EffectiveMaxRangeMeters:F0}м | метка карты (M) не задана.";
                }

                var solRu = MortarBallisticsEngine.ComputeFiringSolution(profile, vp, op.MapMarkerWorld);
                var targetDescRu = solRu.IsValid
                    ? $"OK {solRu.DistanceMeters:F0}м, АЗ {solRu.AzimuthDegrees:F0}°, ETA ~{solRu.FlightTimeSeconds:F1}с"
                    : FormatSolutionValidationError(solRu, vp, MortarUiLanguage.Russian);
                return $"M121 120мм: {hatchRu} | БК {op.AvailableShells} | Цель: {targetDescRu}";
            }

            var hatchEn = (!profile.RequireHatchOpen || op.IsHatchOpen) ? "hatch open" : "HATCH CLOSED (LCtrl)";
            if (!op.HasMapMarker)
            {
                return $"M121 120mm: {hatchEn} | HE {op.AvailableShells} | range {vp.EffectiveMinRangeMeters:F0}-{vp.EffectiveMaxRangeMeters:F0}m | no map marker (M).";
            }

            var solEn = MortarBallisticsEngine.ComputeFiringSolution(profile, vp, op.MapMarkerWorld);
            var targetDescEn = solEn.IsValid
                ? $"OK {solEn.DistanceMeters:F0}m, AZ {solEn.AzimuthDegrees:F0}°, ETA ~{solEn.FlightTimeSeconds:F1}s"
                : FormatSolutionValidationError(solEn, vp, MortarUiLanguage.English);
            return $"M121 120mm: {hatchEn} | HE {op.AvailableShells} | Target: {targetDescEn}";
        }

        /// <summary>Emergency escape hatch (<c>/mortarclose</c>) closing modal UI even if the client lacks the uGUI bundle.</summary>
        public bool ForceCloseComputer(ulong playerId)
        {
            if (sessions.TryGetValue(playerId, out var session) && session.IsUiOpen)
            {
                CloseComputerForSession(session);
                return true;
            }

            adapter.CloseArtilleryUi(playerId);
            return false;
        }

        public void OnPlayerRemoved(ulong playerId, bool saveInventory = false)
        {
            if (sessions.TryGetValue(playerId, out var session))
            {
                CleanupOperatorSession(session, saveInventory);
                sessions.Remove(playerId);
            }
            else
            {
                adapter.RevokeTemporaryGps(playerId, saveInventory);
            }
        }

        public void OnVehicleDestroyed(uint vehicleInstanceId)
        {
            vehicleReloadCooldowns.Remove(vehicleInstanceId);
            pendingReloadReadyByVehicle.Remove(vehicleInstanceId);
            RemoveVehicleDisplayCounters(vehicleInstanceId);
            List<ulong> affectedPlayers = null;
            foreach (var session in sessions.Values)
            {
                if (session.ActiveVehicleInstanceId == vehicleInstanceId ||
                    (session.LastOperator != null && session.LastOperator.VehicleInstanceId == vehicleInstanceId))
                {
                    affectedPlayers ??= new List<ulong>();
                    affectedPlayers.Add(session.PlayerId);
                }
            }

            if (affectedPlayers != null)
            {
                for (var i = 0; i < affectedPlayers.Count; i++)
                {
                    OnPlayerRemoved(affectedPlayers[i], saveInventory: false);
                }
            }
        }

        /// <summary>
        /// Invoked on <c>SaveManager.onPreSave</c>: strips all active temporary GPS items from live inventories
        /// BEFORE Unturned serializes <c>Inventory.dat</c> so temporary GPS items can never be persisted to disk.
        /// </summary>
        public void OnPreWorldSave()
        {
            foreach (var session in sessions.Values)
            {
                if (session.HasTemporaryGps)
                {
                    suspendedTempGpsForSave.Add(session.PlayerId);
                    session.HasTemporaryGps = false;
                }
            }

            var stripped = adapter.SuspendTemporaryGpsForSave();
            if (stripped != null)
            {
                for (var i = 0; i < stripped.Count; i++)
                {
                    if (stripped[i] != 0UL)
                    {
                        suspendedTempGpsForSave.Add(stripped[i]);
                    }
                }
            }
        }

        /// <summary>
        /// Invoked on <c>SaveManager.onPostSave</c>: re-grants temporarily stripped GPS items to operators
        /// still alive and seated in a mortar seat (skipped completely when the server is shutting down).
        /// </summary>
        public void OnPostWorldSave()
        {
            if (suspendedTempGpsForSave.Count == 0)
            {
                return;
            }

            if (isShuttingDown || !config.GrantTemporaryGps || config.TemporaryGpsItemId == 0)
            {
                suspendedTempGpsForSave.Clear();
                adapter.DiscardSuspendedTempGps();
                return;
            }

            var toRestore = new List<ulong>(suspendedTempGpsForSave);
            suspendedTempGpsForSave.Clear();

            for (var i = 0; i < toRestore.Count; i++)
            {
                var playerId = toRestore[i];
                if (!sessions.TryGetValue(playerId, out var session))
                {
                    continue;
                }

                if (!adapter.TryGetLiveOperatorSnapshot(playerId, out var op) || op == null || !op.IsAlive)
                {
                    CleanupOperatorSession(session, saveInventory: false);
                    sessions.Remove(playerId);
                    continue;
                }

                var profile = config.FindMatchingProfile(op.VehicleAssetGuid, op.VehicleAssetId, op.SeatIndex);
                if (profile == null)
                {
                    CleanupOperatorSession(session, saveInventory: false);
                    sessions.Remove(playerId);
                    continue;
                }

                var status = adapter.TryGrantTemporaryGps(playerId, config.TemporaryGpsItemId);
                if (status == TempGpsGrantStatus.Granted)
                {
                    session.HasTemporaryGps = true;
                    session.TempGpsFullNotified = false;
                }
                else if (status == TempGpsGrantStatus.InventoryFull)
                {
                    session.TempGpsFullNotified = true;
                    session.TempGpsRetryAccumulator = 0f;
                }
            }
        }

        /// <summary>
        /// Invoked on <c>Provider.onCommenceShutdown</c> / <c>Provider.onServerShutdown</c>:
        /// prevents any post-save GPS restoration and revokes all active temporary GPS items while flushing <c>Inventory.dat</c>.
        /// </summary>
        public void OnServerShutdown()
        {
            isShuttingDown = true;
            suspendedTempGpsForSave.Clear();
            adapter.DiscardSuspendedTempGps();

            foreach (var session in sessions.Values)
            {
                CleanupOperatorSession(session, saveInventory: true);
            }

            sessions.Clear();
            vehicleReloadCooldowns.Clear();
            pendingReloadReadyByVehicle.Clear();
            nextDisplayNumberByVehicle.Clear();
            activeShells.Clear();
        }

        public void Shutdown()
        {
            OnServerShutdown();
        }

        private void ProcessOperatorTick(MortarOperatorSnapshot op, float dt)
        {
            if (!sessions.TryGetValue(op.PlayerId, out var session))
            {
                session = new MortarOperatorSession(op.PlayerId);
                sessions[op.PlayerId] = session;
            }

            session.LastOperator = op;

            var profile = config.FindMatchingProfile(op.VehicleAssetGuid, op.VehicleAssetId, op.SeatIndex);
            if (!op.IsAlive || profile == null)
            {
                CleanupOperatorSession(session, saveInventory: false);
                session.PrevOpenKeyDown = op.OpenComputerKeyDown;
                return;
            }

            EnsureSeatInitialized(session, op, profile);
            session.ActiveProfile = profile;

            // P2-2: If player entered Seat 2 with a full inventory and later frees a 1x1 slot, retry temp GPS every ~1.0s!
            if (!isShuttingDown &&
                session.TempGpsFullNotified &&
                !session.HasTemporaryGps &&
                config.GrantTemporaryGps &&
                config.TemporaryGpsItemId != 0)
            {
                session.TempGpsRetryAccumulator += dt;
                if (session.TempGpsRetryAccumulator >= 1.0f)
                {
                    session.TempGpsRetryAccumulator = 0f;
                    var retryStatus = adapter.TryGrantTemporaryGps(op.PlayerId, config.TemporaryGpsItemId);
                    if (retryStatus == TempGpsGrantStatus.Granted)
                    {
                        session.HasTemporaryGps = true;
                        session.TempGpsFullNotified = false;
                        adapter.NotifyPlayer(
                            op.PlayerId,
                            op.Language == MortarUiLanguage.Russian
                                ? "Бортовой GPS миномёта выдан — открой карту (M) и поставь метку ПКМ."
                                : "Onboard mortar GPS issued — open Map (M) and place a RMB marker.");
                    }
                    else if (retryStatus == TempGpsGrantStatus.AlreadyOwned)
                    {
                        session.TempGpsFullNotified = false;
                    }
                }
            }

            var hatchBlocked = profile.RequireHatchOpen && !op.IsHatchOpen;
            if (hatchBlocked && session.IsUiOpen)
            {
                CloseComputerForSession(session);
            }

            // Recompute live mortar viewport around current vehicle position.
            session.Viewport = MortarBallisticsEngine.CreateViewport(
                profile,
                new Vec2(op.VehiclePosition.X, op.VehiclePosition.Z),
                adapter.GetMapSizeMeters());

            // 1. Live native M-map RMB marker readout & auto-sync (runs even while hatch is closed so gunner can prep target!).
            SyncNativeMapMarker(session, op, profile);

            // 2. Optional admin opt-in hotkey handling (DISABLED by default: SHIFT never fires or opens mortar UI; ONLY LMB & /mortar fire!).
            if ((config.DirectFireMarkerOnKey || config.EnableOpenComputerHotkey) &&
                op.OpenComputerKeyDown && !session.PrevOpenKeyDown)
            {
                if (!session.IsUiOpen && config.EnableNativeMapMarkerWorkflow && config.DirectFireMarkerOnKey && op.HasMapMarker)
                {
                    ExecuteMortarShot(session, op, profile, op.MapMarkerWorld, consumeAmmo: true, playMuzzleEffect: true, notifyOnLaunch: true, out _);
                }
                else if (config.EnableOpenComputerHotkey)
                {
                    if (!hatchBlocked)
                    {
                        TryToggleComputer(op);
                    }
                    else
                    {
                        adapter.NotifyPlayer(
                            op.PlayerId,
                            op.Language == MortarUiLanguage.Russian
                                ? "Сначала открой люк миномётного отсека (Left Ctrl)."
                                : "Open the mortar bay hatch first (Left Ctrl).");
                    }
                }
            }

            session.PrevOpenKeyDown = op.OpenComputerKeyDown;

            // 3. Compact non-modal HUD when legacy modal UI is not open.
            if (config.EnableNonModalHud && !session.IsUiOpen)
            {
                PushNonModalHudIfChanged(session, op, profile, dt, forceImmediate: false);
            }
            else if (session.IsNonModalHudOpen)
            {
                ClearNonModalHudForSession(session);
            }
        }

        private void EnsureSeatInitialized(MortarOperatorSession session, MortarOperatorSnapshot op, MortarVehicleProfile profile)
        {
            if (session.SeatEntryProcessed &&
                session.ActiveVehicleInstanceId == op.VehicleInstanceId &&
                session.ActiveSeatIndex == op.SeatIndex)
            {
                return;
            }

            if (session.SeatEntryProcessed)
            {
                CleanupOperatorSession(session, saveInventory: false);
            }

            session.ActiveVehicleInstanceId = op.VehicleInstanceId;
            session.ActiveSeatIndex = op.SeatIndex;
            session.ActiveProfile = profile;
            session.SeatEntryProcessed = true;
            // Latch current key state on seat entry so sprinting (holding Shift) while boarding Seat 2 NEVER fires a shot on frame 1!
            session.PrevOpenKeyDown = op.OpenComputerKeyDown;

            if (config.GrantTemporaryGps && config.TemporaryGpsItemId != 0)
            {
                var status = adapter.TryGrantTemporaryGps(op.PlayerId, config.TemporaryGpsItemId);
                if (status == TempGpsGrantStatus.Granted)
                {
                    session.HasTemporaryGps = true;
                }
                else if (status == TempGpsGrantStatus.InventoryFull && !session.TempGpsFullNotified)
                {
                    session.TempGpsFullNotified = true;
                    adapter.NotifyPlayer(
                        op.PlayerId,
                        op.Language == MortarUiLanguage.Russian
                            ? "Инвентарь полон — освободи 1 слот (1x1) для бортового GPS миномёта (M)."
                            : "Inventory full — free one 1x1 slot for the onboard mortar GPS (Map M).");
                }
            }
        }

        private void SyncNativeMapMarker(MortarOperatorSession session, MortarOperatorSnapshot op, MortarVehicleProfile profile)
        {
            if (!config.EnableNativeMapMarkerWorkflow)
            {
                if (session.HasAppliedMarkerLabel)
                {
                    ClearMarkerLabelForSession(session);
                }

                return;
            }

            if (!op.HasMapMarker)
            {
                if (session.HasAppliedMarkerLabel)
                {
                    session.HasAppliedMarkerLabel = false;
                    session.LastAppliedMarkerLabel = string.Empty;
                    session.OriginalMarkerText = string.Empty;
                    session.HasOriginalMarkerSnapshot = false;
                }

                if (session.HasSyncedMarkerTarget && !session.IsUiOpen)
                {
                    session.SelectedSolution = null;
                    session.HasSyncedMarkerTarget = false;
                }

                return;
            }

            var markerSol = MortarBallisticsEngine.ComputeFiringSolution(profile, session.Viewport, op.MapMarkerWorld);
            var markerMoved = !session.HasSyncedMarkerTarget ||
                              Vec2.Distance(op.MapMarkerWorld, session.LastSyncedMarkerPos) > 0.5f;
            if (!session.IsUiOpen || markerMoved)
            {
                session.SelectedSolution = markerSol;
                session.HasSyncedMarkerTarget = true;
                session.LastSyncedMarkerPos = op.MapMarkerWorld;
            }

            var reloadCd = GetReloadCooldown(op.VehicleInstanceId);
            var label = BuildNativeMarkerLabel(profile, session.Viewport, op, markerSol, reloadCd);

            var posChanged = !session.HasAppliedMarkerLabel ||
                             Vec2.Distance(session.LastAppliedMarkerPos, op.MapMarkerWorld) > 0.5f;

            // A11: Capture each marker's own original non-managed text when first seen OR whenever the player places
            // a new marker at a different position, so exiting NEVER restores Marker A's old text onto Marker B!
            if (!session.HasAppliedMarkerLabel || posChanged)
            {
                var existingText = op.MapMarkerText ?? string.Empty;
                session.OriginalMarkerText = IsMortarManagedMarkerLabel(existingText) ? string.Empty : existingText;
                session.OriginalMarkerPos = op.MapMarkerWorld;
                session.HasOriginalMarkerSnapshot = true;
            }

            if (!session.HasAppliedMarkerLabel ||
                posChanged ||
                !string.Equals(session.LastAppliedMarkerLabel, label, StringComparison.Ordinal))
            {
                session.HasAppliedMarkerLabel = true;
                session.LastAppliedMarkerLabel = label;
                session.LastAppliedMarkerPos = op.MapMarkerWorld;
                adapter.UpdateMapMarkerLabel(
                    op.PlayerId,
                    new Vec3(op.MapMarkerWorld.X, op.MapMarkerWorldY, op.MapMarkerWorld.Z),
                    label);
            }
        }

        private static string BuildNativeMarkerLabel(
            MortarVehicleProfile profile,
            MortarMapViewport viewport,
            MortarOperatorSnapshot op,
            MortarFiringSolution sol,
            float reloadCooldownSeconds)
        {
            var isRu = op.Language == MortarUiLanguage.Russian;
            var dist = Math.Round(sol.DistanceMeters);
            if (sol.IsValid)
            {
                return isRu ? $"{dist:F0}м · OK" : $"{dist:F0}m · OK";
            }

            if (sol.DistanceMeters < viewport.EffectiveMinRangeMeters)
            {
                return isRu ? $"{dist:F0}м · БЛИЗКО" : $"{dist:F0}m · TOO CLOSE";
            }

            return isRu ? $"{dist:F0}м · ДАЛЕКО" : $"{dist:F0}m · TOO FAR";
        }

        private static string FormatSolutionValidationError(
            MortarFiringSolution sol,
            MortarMapViewport viewport,
            MortarUiLanguage lang)
        {
            if (sol == null)
            {
                return string.Empty;
            }

            if (lang == MortarUiLanguage.Russian && viewport != null)
            {
                if (sol.DistanceMeters < viewport.EffectiveMinRangeMeters)
                {
                    return $"Слишком близко ({sol.DistanceMeters:F0}м < {viewport.EffectiveMinRangeMeters:F0}м)";
                }

                if (sol.DistanceMeters > viewport.EffectiveMaxRangeMeters)
                {
                    return $"Вне зоны ({sol.DistanceMeters:F0}м > {viewport.EffectiveMaxRangeMeters:F0}м)";
                }
            }

            return sol.ValidationError ?? string.Empty;
        }

        public static bool IsMortarManagedMarkerLabel(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return false;
            }

            return text.EndsWith("м · OK", StringComparison.Ordinal) ||
                   text.EndsWith("м · ДАЛЕКО", StringComparison.Ordinal) ||
                   text.EndsWith("м · БЛИЗКО", StringComparison.Ordinal) ||
                   text.EndsWith("m · OK", StringComparison.Ordinal) ||
                   text.EndsWith("m · TOO FAR", StringComparison.Ordinal) ||
                   text.EndsWith("m · TOO CLOSE", StringComparison.Ordinal) ||
                   text.StartsWith("МИНОМЁТ", StringComparison.Ordinal) ||
                   text.StartsWith("ВНЕ ЗОНЫ (", StringComparison.Ordinal) ||
                   text.StartsWith("СЛИШКОМ БЛИЗКО (", StringComparison.Ordinal) ||
                   text.StartsWith("MORTAR", StringComparison.Ordinal) ||
                   text.StartsWith("OUT OF RANGE (", StringComparison.Ordinal) ||
                   text.StartsWith("TOO CLOSE (", StringComparison.Ordinal);
        }

        private MortarHudRenderState BuildNonModalHudState(
            MortarOperatorSession session,
            MortarOperatorSnapshot op,
            MortarVehicleProfile profile,
            IReadOnlyList<ActiveMortarShell> operatorShells)
        {
            var isRu = op.Language == MortarUiLanguage.Russian;
            var vp = session.Viewport;
            var minR = vp != null ? vp.EffectiveMinRangeMeters : profile.MinRangeMeters;
            var maxR = vp != null ? vp.EffectiveMaxRangeMeters : profile.MaxRangeMeters;
            var hatchClosed = profile.RequireHatchOpen && !op.IsHatchOpen;
            var reloadCd = GetReloadCooldown(op.VehicleInstanceId);

            var headerText = ResolveMortarHeaderText(profile, op, isRu);
            var ammoText = FormatMortarAmmoText(op.AvailableShells, op.MaxShells, isRu);

            string statusText;
            string solutionText;
            string topText;

            if (hatchClosed)
            {
                statusText = isRu ? "ОТКРОЙ ЛЮК (LCtrl)" : "OPEN HATCH (LCtrl)";
                solutionText = isRu
                    ? $"Дальность: {minR:F0}–{maxR:F0}м\nЛюк миномёта закрыт"
                    : $"Range: {minR:F0}–{maxR:F0}m\nMortar bay hatch closed";
                topText = isRu
                    ? $"{headerText} · ОТКРОЙ ЛЮК (LCtrl) · {ammoText}"
                    : $"{headerText} · OPEN HATCH (LCtrl) · {ammoText}";
            }
            else if (!op.HasMapMarker || session.SelectedSolution == null)
            {
                statusText = isRu ? "ОЖИДАНИЕ МЕТКИ (M)" : "AWAITING MARKER (M)";
                solutionText = isRu
                    ? $"Дальность: {minR:F0}–{maxR:F0}м\nПоставь метку ПКМ на карте"
                    : $"Range: {minR:F0}–{maxR:F0}m\nPlace RMB marker on map";
                topText = isRu
                    ? $"{headerText} · КАРТА [M] → ПКМ МЕТКА ({minR:F0}–{maxR:F0}м) · {ammoText}"
                    : $"{headerText} · MAP [M] → RMB MARK ({minR:F0}–{maxR:F0}m) · {ammoText}";
            }
            else if (session.SelectedSolution.IsValid)
            {
                var s = session.SelectedSolution;
                if (op.AvailableShells <= 0)
                {
                    statusText = isRu ? "НЕТ БОЕПРИПАСОВ" : "OUT OF AMMO";
                }
                else if (HasIncompatibleLoadedMagazine(op))
                {
                    statusText = isRu ? "НЕСОВМЕСТИМЫЙ МАГАЗИН" : "WRONG MAGAZINE";
                }
                else if (reloadCd > 0f)
                {
                    var qReload = Math.Max(0.5, QuantizeDisplayEtaSeconds(reloadCd));
                    statusText = isRu ? $"ПЕРЕЗАРЯДКА {qReload:F1}с" : $"RELOADING {qReload:F1}s";
                }
                else
                {
                    statusText = isRu ? "ЦЕЛЬ В ЗОНЕ · ГОТОВ" : "TARGET READY";
                }

                solutionText = isRu
                    ? $"Дистанция: {s.DistanceMeters:F0}м ({minR:F0}–{maxR:F0}м)\nАзимут: {s.AzimuthDegrees:F0}°  |  Полёт ~{s.FlightTimeSeconds:F0}с"
                    : $"Range: {s.DistanceMeters:F0}m ({minR:F0}–{maxR:F0}m)\nAzimuth: {s.AzimuthDegrees:F0}°  |  ETA ~{s.FlightTimeSeconds:F0}s";
                topText = isRu
                    ? $"{headerText} OK · {s.DistanceMeters:F0}м | АЗ {s.AzimuthDegrees:F0}° | ETA ~{s.FlightTimeSeconds:F0}с · {ammoText}"
                    : $"{headerText} OK · {s.DistanceMeters:F0}m | AZ {s.AzimuthDegrees:F0}° | ETA ~{s.FlightTimeSeconds:F0}s · {ammoText}";
            }
            else
            {
                var s = session.SelectedSolution;
                var tooClose = s.DistanceMeters < minR;
                statusText = isRu
                    ? (tooClose ? "СЛИШКОМ БЛИЗКО" : "ВНЕ ЗОНЫ")
                    : (tooClose ? "TOO CLOSE" : "OUT OF RANGE");
                solutionText = isRu
                    ? $"Дистанция: {s.DistanceMeters:F0}м ({minR:F0}–{maxR:F0}м)\nАзимут: {s.AzimuthDegrees:F0}°"
                    : $"Range: {s.DistanceMeters:F0}m ({minR:F0}–{maxR:F0}m)\nAzimuth: {s.AzimuthDegrees:F0}°";
                topText = isRu
                    ? $"{headerText} {statusText} · {s.DistanceMeters:F0}м ({minR:F0}–{maxR:F0}м) | АЗ {s.AzimuthDegrees:F0}° · {ammoText}"
                    : $"{headerText} {statusText} · {s.DistanceMeters:F0}m ({minR:F0}–{maxR:F0}m) | AZ {s.AzimuthDegrees:F0}° · {ammoText}";
            }

            var salvoText = BuildNonModalSalvoStackText(session, operatorShells, op.VehicleInstanceId, profile.ProfileId, isRu);
            var flyingCount = operatorShells != null ? operatorShells.Count : 0;
            string bottomText;
            if (flyingCount > 0)
            {
                var soonest = operatorShells[0];
                for (var i = 1; i < operatorShells.Count; i++)
                {
                    if (operatorShells[i].RemainingSeconds < soonest.RemainingSeconds)
                    {
                        soonest = operatorShells[i];
                    }
                }

                var quantizedSoonest = QuantizeDisplayEtaSeconds(soonest.RemainingSeconds);
                bottomText = isRu
                    ? $"В ПОЛЁТЕ ({flyingCount}) · ETA {quantizedSoonest:F1}с · [ЛКМ] ОГОНЬ"
                    : $"IN FLIGHT ({flyingCount}) · ETA {quantizedSoonest:F1}s · [LMB] FIRE";
            }
            else if (session.RecentImpacts.Count > 0)
            {
                bottomText = isRu
                    ? "РАЗРЫВ! · [ЛКМ] ПОВТОРНЫЙ ЗАЛП"
                    : "IMPACT! · [LMB] FIRE AGAIN";
            }
            else if (op.AvailableShells <= 0)
            {
                bottomText = isRu
                    ? "НЕТ МИН (0) · ПЕРЕЗАРЯДИ [R]"
                    : "OUT OF AMMO (0) · RELOAD [R]";
            }
            else if (reloadCd > 0f)
            {
                var qReload = Math.Max(0.5, QuantizeDisplayEtaSeconds(reloadCd));
                bottomText = isRu
                    ? $"ПЕРЕЗАРЯДКА {qReload:F1}с · {ammoText}"
                    : $"RELOADING {qReload:F1}s · {ammoText}";
            }
            else
            {
                bottomText = isRu
                    ? (op.HasMapMarker && session.SelectedSolution != null && session.SelectedSolution.IsValid && !hatchClosed
                        ? "[ЛКМ] ОГОНЬ ПО МЕТКЕ · Карта [M]"
                        : $"Карта [M] → ПКМ цель ({minR:F0}–{maxR:F0}м) · [ЛКМ] Огонь")
                    : (op.HasMapMarker && session.SelectedSolution != null && session.SelectedSolution.IsValid && !hatchClosed
                        ? "[LMB] FIRE ON MARKER · Map [M]"
                        : $"Map [M] → RMB target ({minR:F0}–{maxR:F0}m) · [LMB] Fire");
            }

            var controlsText = isRu
                ? $"Карта [M] → ПКМ метка ({minR:F0}–{maxR:F0}м)\n[ЛКМ] Огонь по метке"
                : $"Map [M] → RMB mark ({minR:F0}–{maxR:F0}m)\n[LMB] Fire on marker";

            return new MortarHudRenderState
            {
                PlayerId = session.PlayerId,
                Language = op.Language,
                HeaderText = headerText,
                AmmoText = ammoText,
                StatusText = statusText,
                SolutionText = solutionText,
                SalvoText = salvoText,
                ControlsText = controlsText,
                TopText = topText,
                BottomText = bottomText
            };
        }

        public static string ResolveMortarHeaderText(MortarVehicleProfile profile, MortarOperatorSnapshot op, bool isRu)
        {
            if (profile != null)
            {
                var preferred = isRu ? profile.DisplayNameRu : profile.DisplayNameEn;
                if (!string.IsNullOrWhiteSpace(preferred))
                {
                    return preferred.Trim();
                }

                var alternate = isRu ? profile.DisplayNameEn : profile.DisplayNameRu;
                if (!string.IsNullOrWhiteSpace(alternate))
                {
                    return alternate.Trim();
                }
            }

            if (op != null && !string.IsNullOrWhiteSpace(op.WeaponDisplayName))
            {
                return op.WeaponDisplayName.Trim().ToUpperInvariant();
            }

            if (op != null && !string.IsNullOrWhiteSpace(op.VehicleDisplayName))
            {
                return op.VehicleDisplayName.Trim().ToUpperInvariant();
            }

            return isRu ? "МИНОМЁТ" : "MORTAR";
        }

        public static string FormatMortarAmmoText(int currentShells, int maxShells, bool isRu)
        {
            var cur = Math.Max(0, currentShells);
            if (maxShells > 0)
            {
                return isRu ? $"БК: {cur}/{maxShells}" : $"AMMO: {cur}/{maxShells}";
            }

            return isRu ? $"БК: {cur}" : $"AMMO: {cur}";
        }

        /// <summary>Quantizes live countdown ETA to 0.5s increments to eliminate >10 Hz reliable RPC churn.</summary>
        public static double QuantizeDisplayEtaSeconds(float remainingSeconds)
        {
            if (remainingSeconds <= 0f || float.IsNaN(remainingSeconds) || float.IsInfinity(remainingSeconds))
            {
                return 0.0;
            }

            return Math.Round(remainingSeconds * 2.0, MidpointRounding.AwayFromZero) * 0.5;
        }

        private string BuildNonModalSalvoStackText(
            MortarOperatorSession session,
            IReadOnlyList<ActiveMortarShell> operatorShells,
            uint vehicleInstanceId,
            string profileId,
            bool isRu)
        {
            const int MaxVisibleSalvoRows = 4;
            var entries = salvoStackEntriesScratch;
            entries.Clear();

            if (session.RecentImpacts != null)
            {
                for (var i = 0; i < session.RecentImpacts.Count; i++)
                {
                    var imp = session.RecentImpacts[i];
                    if (imp.VehicleInstanceId != vehicleInstanceId ||
                        (!string.IsNullOrEmpty(profileId) && !string.Equals(imp.ProfileId, profileId, StringComparison.Ordinal)))
                    {
                        continue;
                    }

                    var az = ((int)Math.Round(imp.AzimuthDegrees) % 360 + 360) % 360;
                    var row = isRu
                        ? $"#{imp.ShellNumber}  {imp.DistanceMeters:F0}м АЗ {az:D3}°  ·  РАЗРЫВ!"
                        : $"#{imp.ShellNumber}  {imp.DistanceMeters:F0}m AZ {az:D3}°  ·  IMPACT!";
                    entries.Add((imp.ShellId, row));
                }
            }

            if (operatorShells != null)
            {
                for (var i = 0; i < operatorShells.Count; i++)
                {
                    var sh = operatorShells[i];
                    var az = ((int)Math.Round(sh.AzimuthDegrees) % 360 + 360) % 360;
                    var qEta = QuantizeDisplayEtaSeconds(sh.RemainingSeconds);
                    var row = isRu
                        ? $"#{sh.ShellNumber}  {sh.DistanceMeters:F0}м АЗ {az:D3}°  ·  ETA {qEta:F1}с"
                        : $"#{sh.ShellNumber}  {sh.DistanceMeters:F0}m AZ {az:D3}°  ·  ETA {qEta:F1}s";
                    entries.Add((sh.ShellId, row));
                }
            }

            if (entries.Count == 0)
            {
                return isRu ? "ЗАЛП: НЕТ АКТИВНЫХ МИН" : "SALVO: NO ROUNDS IN FLIGHT";
            }

            // A8: Sort deterministically by monotonic ShellId so salvo rows stay stably ordered and never collide!
            entries.Sort((a, b) => a.ShellId.CompareTo(b.ShellId));

            // Keep up to 4 visible rows cleanly without overflowing MortarRightPanel.
            var startIdx = entries.Count > MaxVisibleSalvoRows ? entries.Count - MaxVisibleSalvoRows : 0;
            var sb = new System.Text.StringBuilder(192);
            for (var i = startIdx; i < entries.Count; i++)
            {
                if (i > startIdx)
                {
                    sb.Append('\n');
                }

                sb.Append(entries[i].RowText);
            }

            return sb.ToString();
        }

        private void PushNonModalHudIfChanged(
            MortarOperatorSession session,
            MortarOperatorSnapshot op,
            MortarVehicleProfile profile,
            float dt,
            bool forceImmediate)
        {
            var shells = CollectShellsForOperator(session.PlayerId, op.VehicleInstanceId, profile.ProfileId);
            var hud = BuildNonModalHudState(session, op, profile, shells);

            // A12: Separate structural HUD changes (new shot, impact, ammo, reload state flip, marker, controls)
            // from pure countdown timers (ETA & reload seconds) so structural transitions push immediately while
            // countdown ticks stay quantized to 0.5s and rate-limited (<= 2-4 Hz, zero >10 Hz reliable RPC spam)!
            var isReloading = GetReloadCooldown(op.VehicleInstanceId) > 0f;
            var statusStructural = isReloading ? "__RELOADING__" : hud.StatusText;
            var structuralDigest = $"{(int)hud.Language}|{hud.HeaderText}|{hud.AmmoText}|{statusStructural}|{hud.SolutionText}|{hud.ControlsText}|{shells.Count}|{session.RecentImpacts.Count}";
            var fullDigest = $"{structuralDigest}|{hud.StatusText}|{hud.SalvoText}|{hud.TopText}|{hud.BottomText}";

            if (session.IsNonModalHudOpen &&
                string.Equals(session.LastHudDigest, fullDigest, StringComparison.Ordinal))
            {
                session.NonModalEtaRefreshAccumulator += dt;
                return;
            }

            var isStructuralChange = !session.IsNonModalHudOpen ||
                                     forceImmediate ||
                                     !string.Equals(session.LastStructuralHudDigest, structuralDigest, StringComparison.Ordinal);

            if (!isStructuralChange)
            {
                var etaMinInterval = Math.Max(0.25f, config.UiRefreshSeconds);
                session.NonModalEtaRefreshAccumulator += dt;
                if (session.NonModalEtaRefreshAccumulator < etaMinInterval)
                {
                    return;
                }
            }

            // A1: Only mark IsNonModalHudOpen / cache digest when the shared 53095 HUD manager confirms send succeeded!
            if (adapter.UpdateNonModalHud(session.PlayerId, hud))
            {
                session.IsNonModalHudOpen = true;
                session.LastStructuralHudDigest = structuralDigest;
                session.LastHudDigest = fullDigest;
                session.LastHudTopText = hud.TopText;
                session.LastHudBottomText = hud.BottomText;
                session.NonModalEtaRefreshAccumulator = 0f;
            }
        }

        private float GetReloadCooldown(uint vehicleInstanceId) =>
            vehicleReloadCooldowns.TryGetValue(vehicleInstanceId, out var cd) && cd > 0f ? cd : 0f;

        private void SelectGridCellTarget(MortarOperatorSession session, int row, int col)
        {
            if (session.Viewport == null || session.ActiveProfile == null)
            {
                return;
            }

            var minClickInterval = Math.Max(0f, config.ClickRateLimitSeconds);
            if (minClickInterval > 0f && (simClockSeconds - session.LastCellClickClock) < minClickInterval)
            {
                return;
            }

            session.LastCellClickClock = simClockSeconds;

            if (session.LastOperator != null)
            {
                var liveCenter = new Vec2(session.LastOperator.VehiclePosition.X, session.LastOperator.VehiclePosition.Z);
                if (Vec2.Distance(liveCenter, session.Viewport.CenterWorld) > 1f)
                {
                    session.Viewport = MortarBallisticsEngine.CreateViewport(
                        session.ActiveProfile,
                        liveCenter,
                        adapter.GetMapSizeMeters());
                }
            }

            var targetWorld = MortarBallisticsEngine.GridCellToWorld(
                session.Viewport,
                row,
                col,
                config.GridRows,
                config.GridCols);

            session.SelectedSolution = MortarBallisticsEngine.ComputeFiringSolution(
                session.ActiveProfile,
                session.Viewport,
                targetWorld);

            var state = BuildUiState(session, CollectShellsForOperator(session.PlayerId, session.ActiveVehicleInstanceId, session.ActiveProfile.ProfileId));
            adapter.UpdateArtilleryUi(session.PlayerId, state);
        }

        private void SelectMapMarkerTarget(MortarOperatorSession session)
        {
            if (session.Viewport == null || session.ActiveProfile == null || session.LastOperator == null)
            {
                return;
            }

            if (!session.LastOperator.HasMapMarker)
            {
                adapter.NotifyPlayer(session.PlayerId, "Place a marker on your map (M) first.");
                return;
            }

            session.Viewport = MortarBallisticsEngine.CreateViewport(
                session.ActiveProfile,
                new Vec2(session.LastOperator.VehiclePosition.X, session.LastOperator.VehiclePosition.Z),
                adapter.GetMapSizeMeters());

            session.SelectedSolution = MortarBallisticsEngine.ComputeFiringSolution(
                session.ActiveProfile,
                session.Viewport,
                session.LastOperator.MapMarkerWorld);

            var state = BuildUiState(session, CollectShellsForOperator(session.PlayerId, session.ActiveVehicleInstanceId, session.ActiveProfile.ProfileId));
            adapter.UpdateArtilleryUi(session.PlayerId, state);
        }

        private void TryFireSelectedSolution(MortarOperatorSession session)
        {
            var profile = session.ActiveProfile;
            var prevSol = session.SelectedSolution;

            // P0-4: Always re-verify LIVE operator state right on Update() button click so exiting the vehicle,
            // closing the mortar hatch, or equipping a sidearm between FixedUpdate ticks can never fire or dupe shells!
            if (profile == null || !adapter.TryGetLiveOperatorSnapshot(session.PlayerId, out var op) || op == null || !op.IsAlive)
            {
                CloseComputerForSession(session);
                return;
            }

            if (session.LastOperator != null &&
                (op.VehicleInstanceId != session.LastOperator.VehicleInstanceId || op.SeatIndex != profile.SeatIndex))
            {
                CloseComputerForSession(session);
                return;
            }

            session.LastOperator = op;

            if (profile.RequireHatchOpen && !op.IsHatchOpen)
            {
                adapter.NotifyPlayer(op.PlayerId, "Cannot fire: mortar bay roof doors are closed.");
                CloseComputerForSession(session);
                return;
            }

            if (prevSol == null)
            {
                adapter.NotifyPlayer(op.PlayerId, "Select a valid target inside the green firing ring first.");
                return;
            }

            ExecuteMortarShot(session, op, profile, prevSol.TargetWorld, consumeAmmo: true, playMuzzleEffect: true, notifyOnLaunch: true, out _);
        }

        private bool ExecuteMortarShot(
            MortarOperatorSession session,
            MortarOperatorSnapshot op,
            MortarVehicleProfile profile,
            Vec2 targetWorld,
            bool consumeAmmo,
            bool playMuzzleEffect,
            bool notifyOnLaunch,
            out string errorReason)
        {
            errorReason = string.Empty;
            var isRu = op.Language == MortarUiLanguage.Russian;
            if (profile.RequireHatchOpen && !op.IsHatchOpen)
            {
                errorReason = isRu
                    ? "Нельзя стрелять: люк миномётного отсека закрыт (Left Ctrl)."
                    : "Cannot fire: mortar bay roof doors are closed (Left Ctrl).";
                adapter.NotifyPlayer(op.PlayerId, errorReason);
                if (session.IsUiOpen)
                {
                    CloseComputerForSession(session);
                }

                return false;
            }

            // P1-8: Recompute live mortar origin & re-validate firing range right at FIRE time!
            var liveCenter = new Vec2(op.VehiclePosition.X, op.VehiclePosition.Z);
            session.Viewport = MortarBallisticsEngine.CreateViewport(profile, liveCenter, adapter.GetMapSizeMeters());
            var liveSol = MortarBallisticsEngine.ComputeFiringSolution(profile, session.Viewport, targetWorld);
            session.SelectedSolution = liveSol;

            if (!liveSol.IsValid)
            {
                errorReason = FormatSolutionValidationError(liveSol, session.Viewport, op.Language);
                adapter.NotifyPlayer(op.PlayerId, errorReason);
                if (session.IsUiOpen)
                {
                    var updatedState = BuildUiState(session, CollectShellsForOperator(op.PlayerId, op.VehicleInstanceId, profile.ProfileId));
                    adapter.UpdateArtilleryUi(op.PlayerId, updatedState);
                }

                return false;
            }

            // Consistent check order across LMB, /mortar fire, and UI ArtFire:
            // 1. Out-of-ammo FIRST (0 shells or unloaded magazine NEVER reports incompatible magazine!).
            // 2. Non-zero incompatible magazine SECOND.
            // 3. Reload cooldown THIRD.
            if (consumeAmmo)
            {
                if (op.AvailableShells <= 0)
                {
                    errorReason = FormatOutOfAmmoMessage(op.Language);
                    adapter.NotifyPlayer(op.PlayerId, errorReason);
                    return false;
                }

                if (HasIncompatibleLoadedMagazine(op))
                {
                    errorReason = FormatIncompatibleMagazineMessage(op.Language);
                    adapter.NotifyPlayer(op.PlayerId, errorReason);
                    return false;
                }
            }

            if (vehicleReloadCooldowns.TryGetValue(op.VehicleInstanceId, out var cd) && cd > 0f)
            {
                errorReason = FormatReloadRemainingMessage(cd, op.Language);
                if ((simClockSeconds - session.LastCooldownNotifyClock) >= CooldownNotifyThrottleSeconds)
                {
                    session.LastCooldownNotifyClock = simClockSeconds;
                    adapter.NotifyPlayer(op.PlayerId, errorReason);
                }

                return false;
            }

            if (consumeAmmo && !adapter.TryConsumeMortarShell(
                op.PlayerId,
                op.VehicleInstanceId,
                profile.SeatIndex,
                profile.RequireHatchOpen,
                profile.TurretWeaponItemId,
                profile.TurretMagazineItemId))
            {
                errorReason = op.AvailableShells <= 0
                    ? FormatOutOfAmmoMessage(op.Language)
                    : (isRu
                        ? "Не удалось зарядить мину: проверь миномётную турель и боезапас."
                        : "Out of 120mm mortar shells or mortar turret unavailable.");
                adapter.NotifyPlayer(op.PlayerId, errorReason);
                return false;
            }

            EmitMortarLaunchEffects(profile, op.MuzzlePosition, playMuzzleEffect);

            var actualImpact = MortarBallisticsEngine.ApplyCepScatter(
                liveSol.TargetWorld,
                profile.CepRadiusMeters,
                adapter.NextRandom01(),
                adapter.NextRandom01());

            var shell = new ActiveMortarShell
            {
                ShellId = nextShellId++,
                ShellNumber = AllocateNextShellDisplayNumber(op.VehicleInstanceId, profile.ProfileId),
                ShooterPlayerId = op.PlayerId,
                VehicleInstanceId = op.VehicleInstanceId,
                SourceVehicleAssetId = op.VehicleAssetId,
                SourceVehicleEngine = string.IsNullOrWhiteSpace(op.VehicleEngine) ? "CAR" : op.VehicleEngine,
                ProfileId = profile.ProfileId,
                OriginWorld = liveSol.OriginWorld,
                AimedTargetWorld = liveSol.TargetWorld,
                ActualImpactWorld = actualImpact,
                DistanceMeters = liveSol.DistanceMeters,
                AzimuthDegrees = liveSol.AzimuthDegrees,
                TotalFlightSeconds = liveSol.FlightTimeSeconds,
                ElapsedSeconds = 0f,
                WhistleLeadSeconds = Math.Max(0.25f, profile.WhistleLeadSeconds),
                WhistleEffectId = profile.WhistleEffectId,
                ExplosionEffectId = profile.ExplosionEffectId,
                BlastRadiusMeters = profile.BlastRadiusMeters,
                PlayerDamage = profile.PlayerDamage,
                ZombieDamage = profile.ZombieDamage,
                VehicleDamage = profile.VehicleDamage,
                BarricadeDamage = profile.BarricadeDamage,
                StructureDamage = profile.StructureDamage
            };
            activeShells.Add(shell);
            var cooldownSeconds = StartVehicleReloadCooldown(session, op, profile);
            session.UiRefreshAccumulator = 0f;

            if (notifyOnLaunch)
            {
                adapter.NotifyPlayer(op.PlayerId, FormatShotFiredMessage(liveSol, cooldownSeconds, op.Language));
            }

            if (session.IsUiOpen)
            {
                var state = BuildUiState(session, CollectShellsForOperator(op.PlayerId, op.VehicleInstanceId, profile.ProfileId));
                adapter.UpdateArtilleryUi(op.PlayerId, state);
            }
            else if (config.EnableNonModalHud)
            {
                PushNonModalHudIfChanged(session, op, profile, 0f, forceImmediate: true);
            }

            return true;
        }

        private void EmitMortarLaunchEffects(MortarVehicleProfile profile, Vec3 muzzlePosition, bool playMuzzleEffect)
        {
            if (!playMuzzleEffect)
            {
                // Vanilla UseableGun LMB already played turret_m121_120mm_mortar/Shoot.ogg & 53012 muzzle flash!
                return;
            }

            if (profile.LaunchMuzzleEffectId != 0)
            {
                adapter.TriggerWorldEffect(
                    profile.LaunchMuzzleEffectId,
                    muzzlePosition,
                    new Vec3(0f, 1f, 0f),
                    900f,
                    reliable: true);
            }

            if (profile.LaunchAudioEffectId != 0 && profile.LaunchAudioEffectId != profile.LaunchMuzzleEffectId)
            {
                adapter.TriggerWorldEffect(
                    profile.LaunchAudioEffectId,
                    muzzlePosition,
                    new Vec3(0f, 1f, 0f),
                    900f,
                    reliable: true);
            }
        }

        private void UpdateActiveShellsAndImpacts(float dt)
        {
            immediateUpdatePlayersScratch.Clear();
            activeShellPlayersScratch.Clear();
            var impactHold = Math.Max(0.5f, config.ImpactDisplayHoldSeconds);

            // 1. Decay existing post-impact highlights (2.5s green ★ IMPACT! flash on map & salvo tracker).
            foreach (var session in sessions.Values)
            {
                if (session.RecentImpacts.Count == 0)
                {
                    continue;
                }

                var anyExpired = false;
                for (var j = session.RecentImpacts.Count - 1; j >= 0; j--)
                {
                    session.RecentImpacts[j].RemainingDisplaySeconds -= dt;
                    if (session.RecentImpacts[j].RemainingDisplaySeconds <= 0f)
                    {
                        session.RecentImpacts.RemoveAt(j);
                        anyExpired = true;
                    }
                }

                if (anyExpired && (session.IsUiOpen || session.IsNonModalHudOpen))
                {
                    immediateUpdatePlayersScratch.Add(session.PlayerId);
                }
            }

            // 2. Advance flying shells & trigger whistles / authoritative impacts (>500m!).
            for (var i = activeShells.Count - 1; i >= 0; i--)
            {
                var shell = activeShells[i];
                shell.ElapsedSeconds += dt;

                if (!shell.WhistlePlayed && shell.RemainingSeconds <= shell.WhistleLeadSeconds)
                {
                    shell.WhistlePlayed = true;
                    if (shell.WhistleEffectId != 0)
                    {
                        var impactY = adapter.ResolveSurfaceHeight(shell.ActualImpactWorld.X, shell.ActualImpactWorld.Z);
                        adapter.TriggerWorldEffect(
                            shell.WhistleEffectId,
                            new Vec3(shell.ActualImpactWorld.X, impactY + 18f, shell.ActualImpactWorld.Z),
                            new Vec3(0f, -1f, 0f),
                            550f,
                            reliable: true);
                    }
                }

                if (shell.ElapsedSeconds >= shell.TotalFlightSeconds)
                {
                    var impactY = adapter.ResolveSurfaceHeight(shell.ActualImpactWorld.X, shell.ActualImpactWorld.Z);
                    var impactPos = new Vec3(shell.ActualImpactWorld.X, impactY + 0.15f, shell.ActualImpactWorld.Z);

                    OrdnanceBallisticsScopeContext.Execute(
                        OrdnanceShellCategory.He,
                        () => VehicleExplosionScopeContext.Execute(
                            shell.SourceVehicleEngine,
                            shell.SourceVehicleAssetId,
                            () => adapter.TriggerMortarExplosion(
                                impactPos,
                                shell.BlastRadiusMeters,
                                shell.ShooterPlayerId,
                                shell.ExplosionEffectId,
                                shell.PlayerDamage,
                                shell.ZombieDamage,
                                shell.VehicleDamage,
                                shell.BarricadeDamage,
                                shell.StructureDamage)));

                    // A8: Scope recorded impact strictly to the matching (VehicleInstanceId, ProfileId)!
                    if (sessions.TryGetValue(shell.ShooterPlayerId, out var shooterSession) &&
                        shooterSession.ActiveVehicleInstanceId == shell.VehicleInstanceId &&
                        (shooterSession.ActiveProfile == null ||
                         string.Equals(shooterSession.ActiveProfile.ProfileId, shell.ProfileId, StringComparison.Ordinal)))
                    {
                        if (shooterSession.RecentImpacts.Count >= MortarUiRenderState.SalvoSlotCount)
                        {
                            shooterSession.RecentImpacts.RemoveAt(0);
                        }

                        shooterSession.RecentImpacts.Add(new RecentMortarImpact
                        {
                            ShellId = shell.ShellId,
                            ShellNumber = shell.ShellNumber,
                            VehicleInstanceId = shell.VehicleInstanceId,
                            ProfileId = shell.ProfileId ?? string.Empty,
                            DistanceMeters = shell.DistanceMeters,
                            AzimuthDegrees = shell.AzimuthDegrees,
                            ImpactWorld = shell.AimedTargetWorld,
                            RemainingDisplaySeconds = impactHold
                        });
                    }

                    activeShells.RemoveAt(i);
                    immediateUpdatePlayersScratch.Add(shell.ShooterPlayerId);
                    continue;
                }

                activeShellPlayersScratch.Add(shell.ShooterPlayerId);
            }

            // 3. Push immediate updates on impact / impact-expiry.
            if (immediateUpdatePlayersScratch.Count > 0)
            {
                foreach (var playerId in immediateUpdatePlayersScratch)
                {
                    if (!sessions.TryGetValue(playerId, out var session))
                    {
                        continue;
                    }

                    var activeProfileId = session.ActiveProfile?.ProfileId ?? string.Empty;
                    if (session.IsUiOpen)
                    {
                        session.UiRefreshAccumulator = 0f;
                        var remaining = CollectShellsForOperator(playerId, session.ActiveVehicleInstanceId, activeProfileId);
                        var state = BuildUiState(session, remaining);
                        if (remaining.Count == 0 && session.RecentImpacts.Count > 0)
                        {
                            var isRuImpact = session.LastOperator != null && session.LastOperator.Language == MortarUiLanguage.Russian;
                            state.EtaText = isRuImpact ? "ПОПАДАНИЕ!" : "IMPACT!";
                        }

                        adapter.UpdateArtilleryUi(playerId, state);
                    }
                    else if (session.IsNonModalHudOpen && session.LastOperator != null && session.ActiveProfile != null)
                    {
                        session.UiRefreshAccumulator = 0f;
                        PushNonModalHudIfChanged(session, session.LastOperator, session.ActiveProfile, 0f, forceImmediate: true);
                    }
                }
            }

            // 4. Push throttled 4 Hz updates for active moving shell icons on modal Artillery UI
            //    (non-modal HUD ETA ticks are already quantized & rate-limited inside ProcessOperatorTick!).
            var refreshInterval = Math.Max(0.1f, config.UiRefreshSeconds);
            if (activeShellPlayersScratch.Count > 0)
            {
                foreach (var playerId in activeShellPlayersScratch)
                {
                    if (immediateUpdatePlayersScratch.Contains(playerId))
                    {
                        continue;
                    }

                    if (!sessions.TryGetValue(playerId, out var session) || !session.IsUiOpen)
                    {
                        continue;
                    }

                    session.UiRefreshAccumulator += dt;
                    if (session.UiRefreshAccumulator < refreshInterval)
                    {
                        continue;
                    }

                    session.UiRefreshAccumulator = 0f;
                    var shells = CollectShellsForOperator(playerId, session.ActiveVehicleInstanceId, session.ActiveProfile?.ProfileId ?? string.Empty);
                    var state = BuildUiState(session, shells);
                    adapter.UpdateArtilleryUi(playerId, state);
                }
            }
        }

        private MortarUiRenderState BuildUiState(
            MortarOperatorSession session,
            IReadOnlyList<ActiveMortarShell> operatorShells)
        {
            var gridRows = Math.Max(1, config.GridRows);
            var gridCols = Math.Max(1, config.GridCols);
            var markers = new List<string>(32);
            var markerSet = new HashSet<string>(StringComparer.Ordinal);

            void AddMarker(string name)
            {
                if (markerSet.Add(name))
                {
                    markers.Add(name);
                }
            }

            var viewport = session.Viewport;
            var sol = session.SelectedSolution;

            // 1. Native dotted trajectory (Bresenham) + target crosshair on 24×24 tactical radar.
            if (viewport != null && sol != null &&
                MortarBallisticsEngine.TryWorldToGridCell(viewport, sol.TargetWorld, gridRows, gridCols, out var tgtRow, out var tgtCol))
            {
                if (sol.IsValid)
                {
                    var centerRow = tgtRow < (gridRows / 2) ? (gridRows / 2) - 1 : (gridRows / 2);
                    var centerCol = tgtCol < (gridCols / 2) ? (gridCols / 2) - 1 : (gridCols / 2);
                    var line = MortarBallisticsEngine.ComputeBresenhamLine(centerRow, centerCol, tgtRow, tgtCol);
                    for (var i = 1; i < line.Count - 1; i++)
                    {
                        if (i % 2 == 1)
                        {
                            AddMarker($"Dot_{line[i].Row}_{line[i].Col}");
                        }
                    }
                }

                AddMarker($"Target_{tgtRow}_{tgtCol}");
            }

            // 2. Native stepping shell markers along each flying shell's world path.
            if (viewport != null && operatorShells != null)
            {
                for (var i = 0; i < operatorShells.Count; i++)
                {
                    var sh = operatorShells[i];
                    var pos = sh.OriginWorld + ((sh.AimedTargetWorld - sh.OriginWorld) * sh.Progress01);
                    if (MortarBallisticsEngine.TryWorldToGridCell(viewport, pos, gridRows, gridCols, out var shRow, out var shCol))
                    {
                        AddMarker($"Shell_{shRow}_{shCol}");
                    }
                }
            }

            // 3. Native post-impact flash rings on the radar for 2.5s.
            if (viewport != null && session.RecentImpacts.Count > 0)
            {
                for (var i = 0; i < session.RecentImpacts.Count; i++)
                {
                    var imp = session.RecentImpacts[i];
                    if (MortarBallisticsEngine.TryWorldToGridCell(viewport, imp.ImpactWorld, gridRows, gridCols, out var imRow, out var imCol))
                    {
                        AddMarker($"Impact_{imRow}_{imCol}");
                    }
                }
            }

            // 4. Fixed 5-slot Salvo Tracker rows (in-flight shells + recent ★ IMPACT! rows).
            var salvoSlots = new MortarSalvoSlotState[MortarUiRenderState.SalvoSlotCount];
            var slotIdx = 0;
            if (operatorShells != null)
            {
                for (var i = 0; i < operatorShells.Count && slotIdx < salvoSlots.Length; i++)
                {
                    var sh = operatorShells[i];
                    var bar = BuildProgressBar(sh.Progress01, 8);
                    salvoSlots[slotIdx++] = new MortarSalvoSlotState
                    {
                        Mode = MortarSalvoSlotMode.InFlight,
                        ShellNumber = sh.ShellNumber,
                        DistanceMeters = sh.DistanceMeters,
                        AzimuthDegrees = sh.AzimuthDegrees,
                        Progress01 = sh.Progress01,
                        RemainingSeconds = sh.RemainingSeconds,
                        DisplayText = $"#{sh.ShellNumber} {sh.DistanceMeters:F0}m [{bar}] {sh.RemainingSeconds:F1}s"
                    };
                }
            }

            for (var i = session.RecentImpacts.Count - 1; i >= 0 && slotIdx < salvoSlots.Length; i--)
            {
                var imp = session.RecentImpacts[i];
                salvoSlots[slotIdx++] = new MortarSalvoSlotState
                {
                    Mode = MortarSalvoSlotMode.Impact,
                    ShellNumber = imp.ShellNumber,
                    DistanceMeters = imp.DistanceMeters,
                    AzimuthDegrees = imp.AzimuthDegrees,
                    Progress01 = 1f,
                    RemainingSeconds = 0f,
                    DisplayText = $"#{imp.ShellNumber} {imp.DistanceMeters:F0}m [████████] IMPACT!"
                };
            }

            var isRu = session.LastOperator != null && session.LastOperator.Language == MortarUiLanguage.Russian;
            while (slotIdx < salvoSlots.Length)
            {
                salvoSlots[slotIdx] = new MortarSalvoSlotState
                {
                    Mode = MortarSalvoSlotMode.Empty,
                    DisplayText = isRu ? $"— слот #{slotIdx + 1} свободен —" : $"— slot #{slotIdx + 1} free —"
                };
                slotIdx++;
            }

            var solutionText = sol == null
                ? (isRu
                    ? $"Кликни внутри зелёного круга ({viewport?.EffectiveMinRangeMeters:F0}-{viewport?.EffectiveMaxRangeMeters:F0}м)"
                    : $"Click inside the green ring ({viewport?.EffectiveMinRangeMeters:F0}-{viewport?.EffectiveMaxRangeMeters:F0}m)")
                : (sol.IsValid
                    ? (isRu
                        ? $"ДИСТ {sol.DistanceMeters:F0}м | АЗ {sol.AzimuthDegrees:F0}° | ETA {sol.FlightTimeSeconds:F1}с"
                        : $"DIST {sol.DistanceMeters:F0}m | AZ {sol.AzimuthDegrees:F0}° | ETA {sol.FlightTimeSeconds:F1}s")
                    : FormatSolutionValidationError(sol, viewport, isRu ? MortarUiLanguage.Russian : MortarUiLanguage.English));

            string etaText;
            var flyingCount = operatorShells != null ? operatorShells.Count : 0;
            if (flyingCount > 0)
            {
                var soonest = operatorShells[0];
                for (var i = 1; i < operatorShells.Count; i++)
                {
                    if (operatorShells[i].RemainingSeconds < soonest.RemainingSeconds)
                    {
                        soonest = operatorShells[i];
                    }
                }

                etaText = isRu
                    ? (flyingCount == 1
                        ? $"В ПОЛЁТЕ · ETA {soonest.RemainingSeconds:F1}с"
                        : $"В ПОЛЁТЕ ({flyingCount}) · СЛЕД. ETA {soonest.RemainingSeconds:F1}с")
                    : (flyingCount == 1
                        ? $"IN FLIGHT · ETA {soonest.RemainingSeconds:F1}s"
                        : $"IN FLIGHT ({flyingCount}) · NEXT ETA {soonest.RemainingSeconds:F1}s");
            }
            else if (session.RecentImpacts.Count > 0)
            {
                etaText = isRu ? "ПОПАДАНИЕ!" : "IMPACT!";
            }
            else
            {
                etaText = sol != null && sol.IsValid
                    ? (isRu ? $"ГОТОВ · ETA {sol.FlightTimeSeconds:F1}с" : $"READY · ETA {sol.FlightTimeSeconds:F1}s")
                    : (isRu ? "ОЖИДАНИЕ" : "STANDBY");
            }

            var shellsLeft = session.LastOperator != null ? session.LastOperator.AvailableShells : 0;
            var shellsMax = session.LastOperator != null ? session.LastOperator.MaxShells : 0;

            return new MortarUiRenderState
            {
                PlayerId = session.PlayerId,
                CanFire = sol != null && sol.IsValid,
                HeaderText = ResolveMortarHeaderText(session.ActiveProfile, session.LastOperator, isRu),
                SolutionText = solutionText,
                EtaText = etaText,
                AmmoText = FormatMortarAmmoText(shellsLeft, shellsMax, isRu),
                MaxRangeLabelText = viewport != null
                    ? $"{viewport.EffectiveMaxRangeMeters:F0}m"
                    : $"{(session.ActiveProfile != null ? session.ActiveProfile.MaxRangeMeters : 1200f):F0}m",
                SalvoHeaderText = isRu
                    ? $"ЗАЛП В ВОЗДУХЕ ({flyingCount}/{MortarUiRenderState.SalvoSlotCount})"
                    : $"SALVO IN FLIGHT ({flyingCount}/{MortarUiRenderState.SalvoSlotCount})",
                ActiveMarkers = markers,
                SalvoSlots = salvoSlots
            };
        }

        private static string BuildProgressBar(float progress01, int width)
        {
            var clamped = Math.Max(0f, Math.Min(1f, progress01));
            var filled = (int)Math.Round(clamped * width);
            return new string('█', filled) + new string('░', Math.Max(0, width - filled));
        }

        private int AllocateNextShellDisplayNumber(uint vehicleInstanceId, string profileId)
        {
            var key = (vehicleInstanceId, profileId ?? string.Empty);
            var next = nextDisplayNumberByVehicle.TryGetValue(key, out var current) ? current : 1;
            nextDisplayNumberByVehicle[key] = next + 1;
            return next;
        }

        private void RemoveVehicleDisplayCounters(uint vehicleInstanceId)
        {
            if (nextDisplayNumberByVehicle.Count == 0) return;
            List<(uint, string)> toRemove = null;
            foreach (var k in nextDisplayNumberByVehicle.Keys)
            {
                if (k.VehicleInstanceId == vehicleInstanceId)
                {
                    toRemove ??= new List<(uint, string)>();
                    toRemove.Add(k);
                }
            }

            if (toRemove == null) return;
            for (var i = 0; i < toRemove.Count; i++)
            {
                nextDisplayNumberByVehicle.Remove(toRemove[i]);
            }
        }

        private IReadOnlyList<ActiveMortarShell> CollectShellsForOperator(ulong playerId, uint vehicleInstanceId, string profileId)
        {
            operatorShellScratch.Clear();
            for (var i = 0; i < activeShells.Count; i++)
            {
                var sh = activeShells[i];
                if (sh.ShooterPlayerId == playerId &&
                    sh.VehicleInstanceId == vehicleInstanceId &&
                    (string.IsNullOrEmpty(profileId) || string.Equals(sh.ProfileId, profileId, StringComparison.Ordinal)))
                {
                    operatorShellScratch.Add(sh);
                }
            }

            if (operatorShellScratch.Count > 1)
            {
                operatorShellScratch.Sort((a, b) => a.ShellId.CompareTo(b.ShellId));
            }

            return operatorShellScratch;
        }

        private void CloseComputerForSession(MortarOperatorSession session)
        {
            if (!session.IsUiOpen)
            {
                return;
            }

            session.IsUiOpen = false;
            if (!session.HasSyncedMarkerTarget)
            {
                session.SelectedSolution = null;
            }

            adapter.CloseArtilleryUi(session.PlayerId);
        }

        private void ClearNonModalHudForSession(MortarOperatorSession session)
        {
            if (!session.IsNonModalHudOpen)
            {
                return;
            }

            session.IsNonModalHudOpen = false;
            session.LastStructuralHudDigest = string.Empty;
            session.LastHudDigest = string.Empty;
            session.LastHudTopText = string.Empty;
            session.LastHudBottomText = string.Empty;
            session.NonModalEtaRefreshAccumulator = 0f;
            adapter.ClearNonModalHud(session.PlayerId);
        }

        private void ClearMarkerLabelForSession(MortarOperatorSession session)
        {
            if (!session.HasAppliedMarkerLabel)
            {
                return;
            }

            var restore = session.HasOriginalMarkerSnapshot ? (session.OriginalMarkerText ?? string.Empty) : string.Empty;
            var expectedPos = session.LastAppliedMarkerPos;
            var lastManaged = session.LastAppliedMarkerLabel ?? string.Empty;
            session.HasAppliedMarkerLabel = false;
            session.LastAppliedMarkerLabel = string.Empty;
            session.OriginalMarkerText = string.Empty;
            session.HasOriginalMarkerSnapshot = false;
            adapter.ClearMapMarkerLabel(session.PlayerId, restore, expectedPos, lastManaged);
        }

        private void CleanupOperatorSession(MortarOperatorSession session, bool saveInventory)
        {
            CloseComputerForSession(session);
            ClearNonModalHudForSession(session);
            ClearMarkerLabelForSession(session);

            if (session.HasTemporaryGps)
            {
                session.HasTemporaryGps = false;
                adapter.RevokeTemporaryGps(session.PlayerId, saveInventory);
            }

            session.SeatEntryProcessed = false;
            session.TempGpsFullNotified = false;
            session.TempGpsRetryAccumulator = 0f;
            session.HasSyncedMarkerTarget = false;
            session.SelectedSolution = null;
            session.RecentImpacts.Clear();
            session.ActiveVehicleInstanceId = 0U;
            session.ActiveSeatIndex = 0;
            suspendedTempGpsForSave.Remove(session.PlayerId);
        }

        private static bool HasIncompatibleLoadedMagazine(MortarOperatorSnapshot op) =>
            op != null && op.LoadedMagazineItemId != 0 && !op.IsLoadedMagazineCompatible;

        private static string FormatOutOfAmmoMessage(MortarUiLanguage lang) =>
            lang == MortarUiLanguage.Russian
                ? "Миномёт пуст (0 мин) — перезаряди (R)."
                : "Mortar empty (0 shells) — reload (R).";

        private static string FormatIncompatibleMagazineMessage(MortarUiLanguage lang) =>
            lang == MortarUiLanguage.Russian
                ? "Заряжен несовместимый магазин миномёта."
                : "Incompatible mortar magazine loaded.";

        private static string FormatReloadRemainingMessage(float remainingSeconds, MortarUiLanguage lang) =>
            lang == MortarUiLanguage.Russian
                ? $"Перезарядка миномёта: осталось {remainingSeconds:F1}с."
                : $"Mortar reloading: {remainingSeconds:F1}s left.";

        private static string FormatReloadReadyMessage(float cooldownDurationSeconds, MortarUiLanguage lang) =>
            lang == MortarUiLanguage.Russian
                ? $"Миномёт перезаряжен ({cooldownDurationSeconds:F1}с) — готов к выстрелу."
                : $"Mortar reloaded ({cooldownDurationSeconds:F1}s) — ready to fire.";

        private static string FormatShotFiredMessage(MortarFiringSolution sol, float cooldownDurationSeconds, MortarUiLanguage lang)
        {
            if (lang == MortarUiLanguage.Russian)
            {
                return sol != null
                    ? $"Миномёт: выстрел по метке ({sol.DistanceMeters:F0}м, АЗ {sol.AzimuthDegrees:F0}°, ETA ~{sol.FlightTimeSeconds:F1}с). Перезарядка {cooldownDurationSeconds:F1}с."
                    : $"Миномёт: выстрел выполнен. Перезарядка {cooldownDurationSeconds:F1}с.";
            }

            return sol != null
                ? $"Mortar: fired on marker ({sol.DistanceMeters:F0}m, AZ {sol.AzimuthDegrees:F0}°, ETA ~{sol.FlightTimeSeconds:F1}s). Reloading {cooldownDurationSeconds:F1}s."
                : $"Mortar: round fired. Reloading {cooldownDurationSeconds:F1}s.";
        }

        private float StartVehicleReloadCooldown(
            MortarOperatorSession session,
            MortarOperatorSnapshot op,
            MortarVehicleProfile profile)
        {
            var cooldownSeconds = Math.Max(0.5f, profile.ReloadCooldownSeconds);
            vehicleReloadCooldowns[op.VehicleInstanceId] = cooldownSeconds;
            pendingReloadReadyByVehicle[op.VehicleInstanceId] = new PendingReloadReadyNotice
            {
                VehicleInstanceId = op.VehicleInstanceId,
                SeatIndex = profile.SeatIndex,
                CooldownDurationSeconds = cooldownSeconds
            };
            if (session != null)
            {
                // Reset throttle so the first blocked click after a new shot ALWAYS notifies immediately!
                session.LastCooldownNotifyClock = -10.0;
            }

            return cooldownSeconds;
        }

        private void UpdateReloadCooldowns(float dt, IReadOnlyList<MortarOperatorSnapshot> operators)
        {
            if (vehicleReloadCooldowns.Count == 0) return;

            cooldownKeysBuffer.Clear();
            foreach (var k in vehicleReloadCooldowns.Keys)
            {
                cooldownKeysBuffer.Add(k);
            }

            for (var i = 0; i < cooldownKeysBuffer.Count; i++)
            {
                var k = cooldownKeysBuffer[i];
                var next = vehicleReloadCooldowns[k] - dt;
                if (next <= CooldownExpireEpsilonSeconds)
                {
                    vehicleReloadCooldowns.Remove(k);
                    if (pendingReloadReadyByVehicle.TryGetValue(k, out var notice))
                    {
                        pendingReloadReadyByVehicle.Remove(k);
                        NotifySeatedOperatorReloadComplete(notice, operators);
                    }
                }
                else
                {
                    vehicleReloadCooldowns[k] = next;
                }
            }
        }

        private void NotifySeatedOperatorReloadComplete(
            PendingReloadReadyNotice notice,
            IReadOnlyList<MortarOperatorSnapshot> operators)
        {
            if (notice == null || operators == null || operators.Count == 0)
            {
                return;
            }

            for (var i = 0; i < operators.Count; i++)
            {
                var op = operators[i];
                if (op == null ||
                    !op.IsAlive ||
                    op.VehicleInstanceId != notice.VehicleInstanceId ||
                    op.SeatIndex != notice.SeatIndex)
                {
                    continue;
                }

                if (config.FindMatchingProfile(op.VehicleAssetGuid, op.VehicleAssetId, op.SeatIndex) == null)
                {
                    continue;
                }

                var msg = op.AvailableShells <= 0
                    ? FormatOutOfAmmoMessage(op.Language)
                    : FormatReloadReadyMessage(notice.CooldownDurationSeconds, op.Language);
                adapter.NotifyPlayer(op.PlayerId, msg);
                break;
            }
        }

        private void PruneInactiveOperators(Dictionary<ulong, MortarOperatorSnapshot> activeById)
        {
            if (sessions.Count == 0) return;

            staleOperatorIdsScratch.Clear();
            foreach (var kvp in sessions)
            {
                if (!activeById.ContainsKey(kvp.Key))
                {
                    staleOperatorIdsScratch.Add(kvp.Key);
                }
            }

            for (var i = 0; i < staleOperatorIdsScratch.Count; i++)
            {
                OnPlayerRemoved(staleOperatorIdsScratch[i]);
            }
        }

        private sealed class RecentMortarImpact
        {
            public ulong ShellId { get; set; }
            public int ShellNumber { get; set; }
            public uint VehicleInstanceId { get; set; }
            public string ProfileId { get; set; } = string.Empty;
            public float DistanceMeters { get; set; }
            public float AzimuthDegrees { get; set; }
            public Vec2 ImpactWorld { get; set; }
            public float RemainingDisplaySeconds { get; set; }
        }

        private sealed class PendingReloadReadyNotice
        {
            public uint VehicleInstanceId { get; set; }
            public byte SeatIndex { get; set; }
            public float CooldownDurationSeconds { get; set; }
        }

        private sealed class MortarOperatorSession
        {
            public MortarOperatorSession(ulong playerId) => PlayerId = playerId;

            public ulong PlayerId { get; }
            public bool SeatEntryProcessed { get; set; }
            public bool HasTemporaryGps { get; set; }
            public bool TempGpsFullNotified { get; set; }
            public float TempGpsRetryAccumulator { get; set; }
            public uint ActiveVehicleInstanceId { get; set; }
            public byte ActiveSeatIndex { get; set; }
            public bool IsUiOpen { get; set; }
            public bool IsNonModalHudOpen { get; set; }
            public string LastStructuralHudDigest { get; set; } = string.Empty;
            public string LastHudDigest { get; set; } = string.Empty;
            public string LastHudTopText { get; set; } = string.Empty;
            public string LastHudBottomText { get; set; } = string.Empty;
            public float NonModalEtaRefreshAccumulator { get; set; }
            public bool HasAppliedMarkerLabel { get; set; }
            public bool HasOriginalMarkerSnapshot { get; set; }
            public Vec2 OriginalMarkerPos { get; set; }
            public string OriginalMarkerText { get; set; } = string.Empty;
            public string LastAppliedMarkerLabel { get; set; } = string.Empty;
            public Vec2 LastAppliedMarkerPos { get; set; }
            public bool HasSyncedMarkerTarget { get; set; }
            public Vec2 LastSyncedMarkerPos { get; set; }
            public bool PrevOpenKeyDown { get; set; }
            public float UiRefreshAccumulator { get; set; }
            public double LastCellClickClock { get; set; } = -10.0;
            public double LastCooldownNotifyClock { get; set; } = -10.0;
            public MortarVehicleProfile ActiveProfile { get; set; }
            public MortarMapViewport Viewport { get; set; }
            public MortarFiringSolution SelectedSolution { get; set; }
            public MortarOperatorSnapshot LastOperator { get; set; }
            public List<RecentMortarImpact> RecentImpacts { get; } = new List<RecentMortarImpact>(MortarUiRenderState.SalvoSlotCount);
        }
    }
}
