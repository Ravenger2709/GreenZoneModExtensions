using System;
using System.Collections.Generic;
using System.Globalization;
using GreenZone.PlayerSessions;

namespace GreenZone.ModExtensions.Modules.UnderbarrelLauncher
{
    /// <summary>
    /// Pure, Unity-independent state machine and anti-dupe/anti-loss coordinator for integral underbarrel
    /// grenade launchers (<c>*_rifle &lt;-&gt; *_gl</c>).
    /// </summary>
    public sealed class UnderbarrelLauncherCoordinator
    {
        private readonly UnderbarrelLauncherConfig _config;
        private readonly IPlayerWeaponInventoryAdapter _adapter;
        private readonly RecoveryJournalStore _journal;
        private readonly IClock _clock;
        private readonly Action<string> _logInfo;
        private readonly Action<string> _logWarning;
        private readonly Action<string, Exception> _logError;

        private readonly Dictionary<ushort, UnderbarrelWeaponPairConfig> _pairByRifleId = new Dictionary<ushort, UnderbarrelWeaponPairConfig>();
        private readonly Dictionary<ushort, UnderbarrelWeaponPairConfig> _pairByLauncherId = new Dictionary<ushort, UnderbarrelWeaponPairConfig>();
        private readonly Dictionary<ulong, ActiveLauncherSession> _activeSessions = new Dictionary<ulong, ActiveLauncherSession>();
        private readonly Dictionary<(ulong SteamId, ushort RifleItemId), GrenadeChamberState> _chamberCache = new Dictionary<(ulong, ushort), GrenadeChamberState>();
        private readonly Dictionary<(ulong SteamId, ushort RifleItemId), byte> _lastObservedRifleFiremode = new Dictionary<(ulong, ushort), byte>();
        private readonly Dictionary<ulong, long> _lastToggleMsByPlayer = new Dictionary<ulong, long>();
        private readonly HashSet<ulong> _internalMutationPlayers = new HashSet<ulong>();
        private readonly HashSet<ulong> _pendingCheckPlayers = new HashSet<ulong>();
        private readonly HashSet<ulong> _pendingAuditRemovedPlayers = new HashSet<ulong>();

        private bool _started;

        public UnderbarrelLauncherCoordinator(
            UnderbarrelLauncherConfig config,
            IPlayerWeaponInventoryAdapter adapter,
            RecoveryJournalStore journal,
            IClock clock,
            Action<string> logInfo = null,
            Action<string> logWarning = null,
            Action<string, Exception> logError = null)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _adapter = adapter ?? throw new ArgumentNullException(nameof(adapter));
            _journal = journal ?? throw new ArgumentNullException(nameof(journal));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            _logInfo = logInfo;
            _logWarning = logWarning;
            _logError = logError;

            BuildPairIndexes();
        }

        public int RegisteredPairCount => _pairByRifleId.Count;
        public int ActiveSessionCount => _activeSessions.Count;

        public bool HasActiveSession(ulong steamId) => _activeSessions.ContainsKey(steamId);

        public bool TryGetCachedChamber(ulong steamId, ushort rifleItemId, out GrenadeChamberState chamber)
        {
            return _chamberCache.TryGetValue((steamId, rifleItemId), out chamber);
        }

        /// <summary>Starts listening to player events and runs crash-recovery for any already-connected players.</summary>
        public void Start()
        {
            if (_started)
            {
                return;
            }

            _started = true;
            _adapter.PlayerConnected += OnPlayerConnected;
            _adapter.PlayerDisconnected += OnPlayerDisconnected;
            _adapter.PlayerPreDeath += OnPlayerPreDeath;
            _adapter.PlayerDied += OnPlayerDied;
            _adapter.UseableChanged += OnUseableChanged;
            _adapter.InventoryStateUpdated += OnInventoryStateUpdated;
            _adapter.DequipRequested += OnDequipRequested;
            _adapter.DropItemRequested += OnDropItemRequested;
            _adapter.InventoryItemRemoved += OnInventoryItemRemoved;
            _adapter.InventoryItemAdded += OnInventoryItemAdded;

            _adapter.StartListening();

            IReadOnlyList<ulong> connected = _adapter.GetConnectedPlayerIds();
            for (int i = 0; i < connected.Count; i++)
            {
                RecoverPlayerOnJoin(connected[i]);
            }
        }

        /// <summary>
        /// Reverts every active launcher session back to its base rifle, refunds chambered grenades,
        /// and unsubscribes from all events.
        /// </summary>
        public void Shutdown()
        {
            if (!_started)
            {
                return;
            }

            var revertedActiveIds = new HashSet<ulong>();
            var activeIds = new List<ulong>(_activeSessions.Keys);
            for (int i = 0; i < activeIds.Count; i++)
            {
                ulong sid = activeIds[i];
                if (RevertActiveSession(
                    sid,
                    RevertTrigger.ModuleShutdown,
                    equipRifleAfter: false,
                    refundGrenadeToInventory: true,
                    allowDropGrenadeIfFull: true,
                    deferJournalClear: true))
                {
                    revertedActiveIds.Add(sid);
                }
            }

            var playersToFlush = new HashSet<ulong>(revertedActiveIds);
            IReadOnlyList<ulong> connected = _adapter.GetConnectedPlayerIds();
            for (int i = 0; i < connected.Count; i++)
            {
                ulong sid = connected[i];
                if (!SyntheticPlayerFilterPolicy.IsIndividualSteamAccount(sid))
                {
                    continue;
                }

                bool refunded = RefundAllCachedChambersForPlayer(sid, allowDropIfFull: true);
                bool cleaned = CleanupOrphanLaunchers(sid, allowDropGrenadeIfFull: true);
                if (refunded || cleaned)
                {
                    playersToFlush.Add(sid);
                }
            }

            foreach (ulong sid in playersToFlush)
            {
                bool saved = TrySaveInventorySafe(sid, "module shutdown");
                if (revertedActiveIds.Contains(sid))
                {
                    if (saved)
                    {
                        SafeRemoveJournal(sid);
                    }
                    else
                    {
                        _logWarning?.Invoke(
                            $"Retained underbarrel recovery journal entry for {sid} on module shutdown because PlayerInventory.save() did not confirm persistence.");
                    }
                }
            }

            _adapter.StopListening();
            _adapter.PlayerConnected -= OnPlayerConnected;
            _adapter.PlayerDisconnected -= OnPlayerDisconnected;
            _adapter.PlayerPreDeath -= OnPlayerPreDeath;
            _adapter.PlayerDied -= OnPlayerDied;
            _adapter.UseableChanged -= OnUseableChanged;
            _adapter.InventoryStateUpdated -= OnInventoryStateUpdated;
            _adapter.DequipRequested -= OnDequipRequested;
            _adapter.DropItemRequested -= OnDropItemRequested;
            _adapter.InventoryItemRemoved -= OnInventoryItemRemoved;
            _adapter.InventoryItemAdded -= OnInventoryItemAdded;

            _pendingCheckPlayers.Clear();
            _pendingAuditRemovedPlayers.Clear();
            _lastObservedRifleFiremode.Clear();
            _lastToggleMsByPlayer.Clear();
            _started = false;
        }

        /// <summary>
        /// Periodic fixed-tick evaluation: handles queued firemode toggles, audits active sessions for
        /// consistency, and keeps crash-recovery journal grenade state synchronized.
        /// </summary>
        public void Tick()
        {
            if (!_started || !_config.Enabled || _pairByRifleId.Count == 0)
            {
                return;
            }

            if (_pendingAuditRemovedPlayers.Count > 0)
            {
                var auditIds = new List<ulong>(_pendingAuditRemovedPlayers);
                _pendingAuditRemovedPlayers.Clear();
                for (int i = 0; i < auditIds.Count; i++)
                {
                    AuditActiveSessionIntegrity(auditIds[i], RevertTrigger.InventoryRemovedOrMoved);
                }
            }

            _pendingCheckPlayers.Clear();

            IReadOnlyList<ulong> connected = _adapter.GetConnectedPlayerIds();
            for (int i = 0; i < connected.Count; i++)
            {
                EvaluatePlayer(connected[i]);
            }
        }

        private void BuildPairIndexes()
        {
            if (_config.Pairs == null)
            {
                return;
            }

            for (int i = 0; i < _config.Pairs.Count; i++)
            {
                UnderbarrelWeaponPairConfig pair = _config.Pairs[i];
                if (pair == null)
                {
                    continue;
                }

                if (!pair.IsValid(out string reason))
                {
                    _logWarning?.Invoke($"Skipping invalid underbarrel pair '{pair.Name}': {reason}");
                    continue;
                }

                if (_pairByRifleId.ContainsKey(pair.RifleItemId) || _pairByLauncherId.ContainsKey(pair.LauncherItemId))
                {
                    _logWarning?.Invoke($"Skipping duplicate underbarrel pair '{pair.Name}' ({pair.RifleItemId} <-> {pair.LauncherItemId}).");
                    continue;
                }

                _pairByRifleId[pair.RifleItemId] = pair;
                _pairByLauncherId[pair.LauncherItemId] = pair;
            }
        }

        private void EvaluatePlayer(ulong steamId)
        {
            if (!SyntheticPlayerFilterPolicy.IsIndividualSteamAccount(steamId) || _internalMutationPlayers.Contains(steamId))
            {
                return;
            }

            EquippedWeaponSnapshot equipped = _adapter.GetEquippedWeapon(steamId);

            if (_activeSessions.TryGetValue(steamId, out ActiveLauncherSession activeSession))
            {
                // Player has an active GL session. Verify they are still holding that exact launcher.
                if (equipped == null || equipped.IsDead)
                {
                    RevertActiveSession(
                        steamId,
                        equipped != null && equipped.IsDead ? RevertTrigger.PlayerDied : RevertTrigger.UseableChanged,
                        equipRifleAfter: false,
                        refundGrenadeToInventory: equipped != null && equipped.IsDead,
                        allowDropGrenadeIfFull: equipped != null && equipped.IsDead);
                    return;
                }

                if (equipped.ItemId != activeSession.LauncherItemId || !equipped.Slot.SameSlotPosition(activeSession.Slot))
                {
                    RevertActiveSession(
                        steamId,
                        RevertTrigger.UseableChanged,
                        equipRifleAfter: false,
                        refundGrenadeToInventory: false,
                        allowDropGrenadeIfFull: false);
                    return;
                }

                GunAttachmentState launcherState = GunAttachmentState.FromBytes(equipped.State);
                SyncJournalLiveGrenadeIfChanged(steamId, activeSession, launcherState);

                // In launcher mode (Semi + Auto), any firemode change off SEMI triggers instant return to rifle.
                if (launcherState.Firemode != GunAttachmentState.FiremodeSemi)
                {
                    if (!equipped.IsBusy && equipped.CanEquip && IsCooldownElapsed(steamId, activeSession.LauncherItemId))
                    {
                        RevertActiveSession(
                            steamId,
                            RevertTrigger.ToggleFiremode,
                            equipRifleAfter: true,
                            refundGrenadeToInventory: false,
                            allowDropGrenadeIfFull: false);
                    }
                }

                return;
            }

            if (equipped == null || equipped.IsDead)
            {
                return;
            }

            // If a player somehow equipped a launcher item without an active session (e.g. admin /give), revert it immediately.
            if (_pairByLauncherId.ContainsKey(equipped.ItemId))
            {
                ConvertOrphanLauncherAtSlot(steamId, equipped.Slot, equipped.ItemId, allowDropGrenadeIfFull: true);
                return;
            }

            if (!_pairByRifleId.TryGetValue(equipped.ItemId, out UnderbarrelWeaponPairConfig pair))
            {
                return;
            }

            GunAttachmentState rifleState = GunAttachmentState.FromBytes(equipped.State);
            if (rifleState.Firemode != pair.TriggerFiremode)
            {
                _lastObservedRifleFiremode[(steamId, pair.RifleItemId)] = rifleState.Firemode;
                return;
            }

            if (equipped.IsBusy || !equipped.CanEquip)
            {
                return;
            }

            if (!IsCooldownElapsed(steamId, pair.RifleItemId))
            {
                return;
            }

            SwitchRifleToLauncher(steamId, equipped, pair, rifleState);
        }

        private void SwitchRifleToLauncher(
            ulong steamId,
            EquippedWeaponSnapshot equipped,
            UnderbarrelWeaponPairConfig pair,
            GunAttachmentState rifleState)
        {
            byte previousFiremode = _lastObservedRifleFiremode.TryGetValue((steamId, pair.RifleItemId), out byte observed)
                ? observed
                : GunAttachmentState.FiremodeAuto;

            GrenadeChamberState chamber = _chamberCache.TryGetValue((steamId, pair.RifleItemId), out GrenadeChamberState cached)
                ? cached
                : GrenadeChamberState.Empty;

            byte[] savedRifleBytes = rifleState.ToBytes();
            byte[] launcherBytes = GunAttachmentState.BuildLauncherState(rifleState, chamber);

            var journalEntry = new RecoveryJournalEntry
            {
                SteamId = steamId,
                RifleItemId = pair.RifleItemId,
                LauncherItemId = pair.LauncherItemId,
                Page = equipped.Slot.Page,
                X = equipped.Slot.X,
                Y = equipped.Slot.Y,
                Rotation = equipped.Slot.Rotation,
                RifleQuality = equipped.Quality,
                PreviousFiremode = previousFiremode,
                SavedRifleState = savedRifleBytes,
                LoadedGrenadeMagId = chamber.IsLoaded ? chamber.MagazineId : (ushort)0,
                LoadedGrenadeAmmo = chamber.IsLoaded ? chamber.Ammo : (byte)0,
                LoadedGrenadeQuality = chamber.IsLoaded ? chamber.Quality : (byte)0,
                CreatedAtUtc = _clock.UtcNow.ToString("O", CultureInfo.InvariantCulture)
            };

            // CRITICAL: Persist crash-recovery journal BEFORE mutating player inventory.
            try
            {
                _journal.UpsertAndFlush(journalEntry);
            }
            catch (Exception ex)
            {
                _logError?.Invoke($"Aborted rifle->launcher switch for {steamId}: failed to persist recovery journal.", ex);
                return;
            }

            bool replaced;
            WeaponSlotLocation actualSlot;
            _internalMutationPlayers.Add(steamId);
            try
            {
                replaced = _adapter.TryReplaceItemAtSlot(
                    steamId,
                    equipped.Slot,
                    pair.RifleItemId,
                    pair.LauncherItemId,
                    equipped.Quality,
                    launcherBytes,
                    dequipFirst: true,
                    equipAfter: true,
                    out actualSlot);
            }
            finally
            {
                _internalMutationPlayers.Remove(steamId);
            }

            if (!replaced)
            {
                try
                {
                    _journal.RemoveAndFlush(steamId);
                }
                catch (Exception ex)
                {
                    _logError?.Invoke($"Failed to roll back recovery journal for {steamId} after unsuccessful switch.", ex);
                }

                return;
            }

            // Conservation of mass: grenade now physically lives inside *_gl state, so clear in-memory cache copy.
            _chamberCache.Remove((steamId, pair.RifleItemId));

            var session = new ActiveLauncherSession(
                steamId,
                pair.RifleItemId,
                pair.LauncherItemId,
                actualSlot,
                rifleState,
                equipped.Quality,
                previousFiremode,
                _clock.UtcNow);

            _activeSessions[steamId] = session;
            _lastToggleMsByPlayer[steamId] = _clock.MonotonicMs;

            if (!actualSlot.Equals(equipped.Slot))
            {
                journalEntry.Page = actualSlot.Page;
                journalEntry.X = actualSlot.X;
                journalEntry.Y = actualSlot.Y;
                journalEntry.Rotation = actualSlot.Rotation;
                SafeUpsertJournal(journalEntry);
            }

            _logInfo?.Invoke(
                $"Switched {steamId} rifle {pair.RifleItemId} -> launcher {pair.LauncherItemId} at {actualSlot} " +
                $"(chamberedMag={(chamber.IsLoaded ? chamber.MagazineId : 0)}, ammo={(chamber.IsLoaded ? chamber.Ammo : 0)}).");
        }

        private bool RevertActiveSession(
            ulong steamId,
            RevertTrigger trigger,
            bool equipRifleAfter,
            bool refundGrenadeToInventory,
            bool allowDropGrenadeIfFull,
            bool deferJournalClear = false)
        {
            if (!_activeSessions.TryGetValue(steamId, out ActiveLauncherSession session))
            {
                return false;
            }

            InventoryItemSnapshot liveLauncher = _adapter.GetItemAtSlot(steamId, session.Slot);
            if (liveLauncher == null || liveLauncher.ItemId != session.LauncherItemId)
            {
                IReadOnlyList<InventoryItemSnapshot> matches = _adapter.FindItemsById(
                    steamId,
                    session.LauncherItemId,
                    includeOpenStorage: true);
                liveLauncher = matches.Count > 0 ? matches[0] : null;
            }

            if (liveLauncher == null)
            {
                // Launcher item disappeared externally; close session cleanly without duplicating rifle/attachments.
                _activeSessions.Remove(steamId);
                SafeRemoveJournal(steamId);
                _logWarning?.Invoke(
                    $"Active launcher session for {steamId} ({session.LauncherItemId}) closed on {trigger}: item no longer present.");
                return false;
            }

            GunAttachmentState liveLauncherState = GunAttachmentState.FromBytes(liveLauncher.State);
            GrenadeChamberState liveChamber = liveLauncherState.ExtractChamberState();
            byte[] restoredRifleBytes = GunAttachmentState.BuildRestoredRifleState(
                session.SavedRifleState,
                liveLauncherState,
                GunAttachmentState.FiremodeSemi);

            bool replaced;
            _internalMutationPlayers.Add(steamId);
            try
            {
                replaced = _adapter.TryReplaceItemAtSlot(
                    steamId,
                    liveLauncher.Slot,
                    session.LauncherItemId,
                    session.RifleItemId,
                    liveLauncher.Quality,
                    restoredRifleBytes,
                    dequipFirst: equipRifleAfter,
                    equipAfter: equipRifleAfter,
                    out _);
            }
            finally
            {
                _internalMutationPlayers.Remove(steamId);
            }

            if (!replaced)
            {
                _logWarning?.Invoke(
                    $"Failed to revert launcher {session.LauncherItemId} -> {session.RifleItemId} for {steamId} on {trigger}.");
                return false;
            }

            _activeSessions.Remove(steamId);
            if (!deferJournalClear)
            {
                SafeRemoveJournal(steamId);
            }

            if (liveChamber.IsLoaded)
            {
                if (refundGrenadeToInventory)
                {
                    _chamberCache.Remove((steamId, session.RifleItemId));
                    _internalMutationPlayers.Add(steamId);
                    try
                    {
                        _adapter.TryGiveOrDropGrenade(steamId, liveChamber, allowDropGrenadeIfFull);
                    }
                    finally
                    {
                        _internalMutationPlayers.Remove(steamId);
                    }
                }
                else
                {
                    _chamberCache[(steamId, session.RifleItemId)] = liveChamber;
                }
            }
            else
            {
                _chamberCache.Remove((steamId, session.RifleItemId));
            }

            _lastObservedRifleFiremode[(steamId, session.RifleItemId)] = GunAttachmentState.FiremodeSemi;
            if (trigger == RevertTrigger.ToggleFiremode)
            {
                _lastToggleMsByPlayer[steamId] = _clock.MonotonicMs;
            }

            _logInfo?.Invoke(
                $"Reverted {steamId} launcher {session.LauncherItemId} -> rifle {session.RifleItemId} on {trigger} " +
                $"(chamberedMag={(liveChamber.IsLoaded ? liveChamber.MagazineId : 0)}, ammo={(liveChamber.IsLoaded ? liveChamber.Ammo : 0)}, refunded={refundGrenadeToInventory}).");
            return true;
        }

        private void OnPlayerConnected(ulong steamId)
        {
            if (!_config.Enabled || !SyntheticPlayerFilterPolicy.IsIndividualSteamAccount(steamId))
            {
                return;
            }

            RecoverPlayerOnJoin(steamId);
        }

        private void RecoverPlayerOnJoin(ulong steamId)
        {
            if (!SyntheticPlayerFilterPolicy.IsIndividualSteamAccount(steamId))
            {
                return;
            }

            if (_journal.TryGet(steamId, out RecoveryJournalEntry entry))
            {
                InventoryItemSnapshot liveLauncher = _adapter.GetItemAtSlot(steamId, entry.GetSlot());
                if (liveLauncher == null || liveLauncher.ItemId != entry.LauncherItemId)
                {
                    IReadOnlyList<InventoryItemSnapshot> found = _adapter.FindItemsById(
                        steamId,
                        entry.LauncherItemId,
                        includeOpenStorage: false);
                    liveLauncher = found.Count > 0 ? found[0] : null;
                }

                if (liveLauncher != null)
                {
                    GunAttachmentState savedRifle = GunAttachmentState.FromBytes(entry.SavedRifleState);
                    GunAttachmentState liveLauncherState = GunAttachmentState.FromBytes(liveLauncher.State);
                    GrenadeChamberState liveChamber = liveLauncherState.ExtractChamberState();
                    byte[] restoredRifleBytes = GunAttachmentState.BuildRestoredRifleState(
                        savedRifle,
                        liveLauncherState,
                        GunAttachmentState.FiremodeSemi);

                    bool replaced;
                    _internalMutationPlayers.Add(steamId);
                    try
                    {
                        replaced = _adapter.TryReplaceItemAtSlot(
                            steamId,
                            liveLauncher.Slot,
                            entry.LauncherItemId,
                            entry.RifleItemId,
                            liveLauncher.Quality,
                            restoredRifleBytes,
                            dequipFirst: false,
                            equipAfter: false,
                            out _);

                        if (replaced && liveChamber.IsLoaded)
                        {
                            _adapter.TryGiveOrDropGrenade(steamId, liveChamber, allowDropIfFull: true);
                        }
                    }
                    finally
                    {
                        _internalMutationPlayers.Remove(steamId);
                    }

                    if (replaced)
                    {
                        SafeRemoveJournal(steamId);
                        _logInfo?.Invoke(
                            $"Crash-recovered underbarrel weapon for {steamId}: restored rifle {entry.RifleItemId} " +
                            $"at {liveLauncher.Slot} (grenadeReturned={liveChamber.IsLoaded}).");
                    }
                }
                else
                {
                    // Stale recovery entry (weapon was not persisted as *_gl before crash); clean without spawning duplicates.
                    SafeRemoveJournal(steamId);
                    _logInfo?.Invoke(
                        $"Cleared stale underbarrel recovery entry for {steamId}: launcher {entry.LauncherItemId} not found in inventory.");
                }
            }

            CleanupOrphanLaunchers(steamId, allowDropGrenadeIfFull: true);
        }

        private void OnPlayerDisconnected(ulong steamId)
        {
            if (!SyntheticPlayerFilterPolicy.IsIndividualSteamAccount(steamId))
            {
                return;
            }

            bool reverted = RevertActiveSession(
                steamId,
                RevertTrigger.PlayerDisconnected,
                equipRifleAfter: false,
                refundGrenadeToInventory: true,
                allowDropGrenadeIfFull: false,
                deferJournalClear: true);

            bool refundedCached = RefundAllCachedChambersForPlayer(steamId, allowDropIfFull: false);
            bool cleanedOrphans = CleanupOrphanLaunchers(steamId, allowDropGrenadeIfFull: false);

            if (reverted || refundedCached || cleanedOrphans)
            {
                // SaveManager.onServerDisconnected runs before plugin listeners, so re-save Inventory.dat
                // after reverting *_gl -> *_rifle / refunding grenades. Only clear the recovery journal
                // once disk persistence succeeds so a failed/late save still recovers safely on reconnect.
                bool saved = TrySaveInventorySafe(steamId, "disconnect");
                if (reverted)
                {
                    if (saved)
                    {
                        SafeRemoveJournal(steamId);
                    }
                    else
                    {
                        _logWarning?.Invoke(
                            $"Retained underbarrel recovery journal entry for {steamId} on disconnect because PlayerInventory.save() did not confirm persistence.");
                    }
                }
            }

            _activeSessions.Remove(steamId);
            ClearEphemeralPlayerTracking(steamId);
        }

        private void OnPlayerPreDeath(ulong steamId)
        {
            if (!SyntheticPlayerFilterPolicy.IsIndividualSteamAccount(steamId))
            {
                return;
            }

            RevertActiveSession(
                steamId,
                RevertTrigger.PlayerPreDeath,
                equipRifleAfter: false,
                refundGrenadeToInventory: true,
                allowDropGrenadeIfFull: true);

            RefundAllCachedChambersForPlayer(steamId, allowDropIfFull: true);
            CleanupOrphanLaunchers(steamId, allowDropGrenadeIfFull: true);
        }

        private void OnPlayerDied(ulong steamId)
        {
            if (!SyntheticPlayerFilterPolicy.IsIndividualSteamAccount(steamId))
            {
                return;
            }

            // Secondary safety guard in case OnPreDeath did not catch an edge state (e.g., Lose_Weapons=false).
            RevertActiveSession(
                steamId,
                RevertTrigger.PlayerDied,
                equipRifleAfter: false,
                refundGrenadeToInventory: true,
                allowDropGrenadeIfFull: true);

            RefundAllCachedChambersForPlayer(steamId, allowDropIfFull: true);
            CleanupOrphanLaunchers(steamId, allowDropGrenadeIfFull: true);
        }

        private void OnDequipRequested(ulong steamId, ref bool shouldAllow)
        {
            if (!SyntheticPlayerFilterPolicy.IsIndividualSteamAccount(steamId) ||
                _internalMutationPlayers.Contains(steamId) ||
                !_activeSessions.ContainsKey(steamId))
            {
                return;
            }

            RevertActiveSession(
                steamId,
                RevertTrigger.DequipRequested,
                equipRifleAfter: false,
                refundGrenadeToInventory: false,
                allowDropGrenadeIfFull: false);
        }

        private void OnUseableChanged(ulong steamId)
        {
            if (!SyntheticPlayerFilterPolicy.IsIndividualSteamAccount(steamId) || _internalMutationPlayers.Contains(steamId))
            {
                return;
            }

            if (_activeSessions.TryGetValue(steamId, out ActiveLauncherSession session))
            {
                EquippedWeaponSnapshot equipped = _adapter.GetEquippedWeapon(steamId);
                if (equipped == null ||
                    equipped.ItemId != session.LauncherItemId ||
                    !equipped.Slot.SameSlotPosition(session.Slot))
                {
                    RevertActiveSession(
                        steamId,
                        RevertTrigger.UseableChanged,
                        equipRifleAfter: false,
                        refundGrenadeToInventory: false,
                        allowDropGrenadeIfFull: false);
                }
            }
        }

        private void OnInventoryStateUpdated(ulong steamId)
        {
            if (!SyntheticPlayerFilterPolicy.IsIndividualSteamAccount(steamId) || _internalMutationPlayers.Contains(steamId))
            {
                return;
            }

            _pendingCheckPlayers.Add(steamId);
        }

        private void OnDropItemRequested(ulong steamId, ushort itemId, ref bool shouldAllow)
        {
            if (!SyntheticPlayerFilterPolicy.IsIndividualSteamAccount(steamId) || _internalMutationPlayers.Contains(steamId))
            {
                return;
            }

            if (_pairByLauncherId.ContainsKey(itemId))
            {
                // Never allow raw *_gl items to be dropped on the ground: cancel this drop and convert to *_rifle first.
                shouldAllow = false;
                if (_activeSessions.ContainsKey(steamId))
                {
                    RevertActiveSession(
                        steamId,
                        RevertTrigger.DropRequested,
                        equipRifleAfter: false,
                        refundGrenadeToInventory: true,
                        allowDropGrenadeIfFull: true);
                }
                else
                {
                    CleanupOrphanLaunchers(steamId, allowDropGrenadeIfFull: true);
                }

                return;
            }

            if (_pairByRifleId.ContainsKey(itemId) &&
                _chamberCache.TryGetValue((steamId, itemId), out GrenadeChamberState chamber) &&
                chamber.IsLoaded)
            {
                // Dropping a rifle with a chambered 40mm grenade returns/drops the grenade so it cannot become a ghost round.
                _chamberCache.Remove((steamId, itemId));
                _internalMutationPlayers.Add(steamId);
                try
                {
                    _adapter.TryGiveOrDropGrenade(steamId, chamber, allowDropIfFull: true);
                }
                finally
                {
                    _internalMutationPlayers.Remove(steamId);
                }
            }
        }

        private void OnInventoryItemRemoved(ulong steamId, byte page, ushort itemId, WeaponSlotLocation slot)
        {
            if (!SyntheticPlayerFilterPolicy.IsIndividualSteamAccount(steamId) || _internalMutationPlayers.Contains(steamId))
            {
                return;
            }

            if (_activeSessions.TryGetValue(steamId, out ActiveLauncherSession session) &&
                itemId == session.LauncherItemId)
            {
                // Defer to post-drag check (OnInventoryItemAdded handles drag into storage; Tick handles full removal).
                _pendingAuditRemovedPlayers.Add(steamId);
            }
            else if (_pairByRifleId.ContainsKey(itemId) &&
                     _chamberCache.TryGetValue((steamId, itemId), out GrenadeChamberState cached) &&
                     cached.IsLoaded)
            {
                // If the player moved/deposited their last rifle of this type out of personal inventory, refund cached grenade.
                IReadOnlyList<InventoryItemSnapshot> remaining = _adapter.FindItemsById(steamId, itemId, includeOpenStorage: false);
                if (remaining.Count == 0)
                {
                    _chamberCache.Remove((steamId, itemId));
                    _internalMutationPlayers.Add(steamId);
                    try
                    {
                        _adapter.TryGiveOrDropGrenade(steamId, cached, allowDropIfFull: true);
                    }
                    finally
                    {
                        _internalMutationPlayers.Remove(steamId);
                    }
                }
            }
        }

        private void OnInventoryItemAdded(ulong steamId, byte page, ushort itemId, WeaponSlotLocation slot)
        {
            if (!SyntheticPlayerFilterPolicy.IsIndividualSteamAccount(steamId) || _internalMutationPlayers.Contains(steamId))
            {
                return;
            }

            if (!_pairByLauncherId.ContainsKey(itemId))
            {
                return;
            }

            if (_activeSessions.TryGetValue(steamId, out ActiveLauncherSession session) &&
                session.LauncherItemId == itemId)
            {
                session.Slot = slot;
                RevertActiveSession(
                    steamId,
                    RevertTrigger.InventoryRemovedOrMoved,
                    equipRifleAfter: false,
                    refundGrenadeToInventory: true,
                    allowDropGrenadeIfFull: true);
                _pendingAuditRemovedPlayers.Remove(steamId);
                return;
            }

            ConvertOrphanLauncherAtSlot(steamId, slot, itemId, allowDropGrenadeIfFull: true);
        }

        private void AuditActiveSessionIntegrity(ulong steamId, RevertTrigger trigger)
        {
            if (!_activeSessions.ContainsKey(steamId))
            {
                return;
            }

            RevertActiveSession(
                steamId,
                trigger,
                equipRifleAfter: false,
                refundGrenadeToInventory: true,
                allowDropGrenadeIfFull: true);
        }

        private bool CleanupOrphanLaunchers(ulong steamId, bool allowDropGrenadeIfFull)
        {
            bool convertedAny = false;
            foreach (ushort launcherId in _pairByLauncherId.Keys)
            {
                IReadOnlyList<InventoryItemSnapshot> items = _adapter.FindItemsById(steamId, launcherId, includeOpenStorage: true);
                for (int i = 0; i < items.Count; i++)
                {
                    if (ConvertOrphanLauncherAtSlot(steamId, items[i].Slot, launcherId, allowDropGrenadeIfFull))
                    {
                        convertedAny = true;
                    }
                }
            }

            return convertedAny;
        }

        private bool ConvertOrphanLauncherAtSlot(ulong steamId, WeaponSlotLocation slot, ushort launcherId, bool allowDropGrenadeIfFull)
        {
            if (!_pairByLauncherId.TryGetValue(launcherId, out UnderbarrelWeaponPairConfig pair))
            {
                return false;
            }

            InventoryItemSnapshot snapshot = _adapter.GetItemAtSlot(steamId, slot);
            if (snapshot == null || snapshot.ItemId != launcherId)
            {
                return false;
            }

            GunAttachmentState liveLauncherState = GunAttachmentState.FromBytes(snapshot.State);
            GrenadeChamberState liveChamber = liveLauncherState.ExtractChamberState();
            byte[] cleanRifleBytes = GunAttachmentState.BuildOrphanRestoredRifleState(liveLauncherState);

            bool replaced;
            _internalMutationPlayers.Add(steamId);
            try
            {
                replaced = _adapter.TryReplaceItemAtSlot(
                    steamId,
                    slot,
                    launcherId,
                    pair.RifleItemId,
                    snapshot.Quality,
                    cleanRifleBytes,
                    dequipFirst: false,
                    equipAfter: false,
                    out _);

                if (replaced && liveChamber.IsLoaded)
                {
                    _adapter.TryGiveOrDropGrenade(steamId, liveChamber, allowDropGrenadeIfFull);
                }
            }
            finally
            {
                _internalMutationPlayers.Remove(steamId);
            }

            return replaced;
        }

        private bool RefundAllCachedChambersForPlayer(ulong steamId, bool allowDropIfFull)
        {
            var keysToRefund = new List<(ulong SteamId, ushort RifleItemId)>();
            foreach (KeyValuePair<(ulong SteamId, ushort RifleItemId), GrenadeChamberState> kv in _chamberCache)
            {
                if (kv.Key.SteamId == steamId && kv.Value.IsLoaded)
                {
                    keysToRefund.Add(kv.Key);
                }
            }

            bool refundedAny = false;
            for (int i = 0; i < keysToRefund.Count; i++)
            {
                (ulong SteamId, ushort RifleItemId) key = keysToRefund[i];
                GrenadeChamberState chamber = _chamberCache[key];
                _chamberCache.Remove(key);

                _internalMutationPlayers.Add(steamId);
                try
                {
                    if (_adapter.TryGiveOrDropGrenade(steamId, chamber, allowDropIfFull))
                    {
                        refundedAny = true;
                    }
                }
                finally
                {
                    _internalMutationPlayers.Remove(steamId);
                }
            }

            return refundedAny;
        }

        private void SyncJournalLiveGrenadeIfChanged(
            ulong steamId,
            ActiveLauncherSession session,
            GunAttachmentState liveLauncherState)
        {
            if (!_journal.TryGet(steamId, out RecoveryJournalEntry current))
            {
                return;
            }

            GrenadeChamberState liveChamber = liveLauncherState.ExtractChamberState();
            ushort magId = liveChamber.IsLoaded ? liveChamber.MagazineId : (ushort)0;
            byte ammo = liveChamber.IsLoaded ? liveChamber.Ammo : (byte)0;
            byte quality = liveChamber.IsLoaded ? liveChamber.Quality : (byte)0;

            if (current.LoadedGrenadeMagId == magId &&
                current.LoadedGrenadeAmmo == ammo &&
                current.LoadedGrenadeQuality == quality &&
                current.Page == session.Slot.Page &&
                current.X == session.Slot.X &&
                current.Y == session.Slot.Y &&
                current.Rotation == session.Slot.Rotation)
            {
                return;
            }

            ushort prevMagId = current.LoadedGrenadeMagId;
            byte prevAmmo = current.LoadedGrenadeAmmo;

            current.LoadedGrenadeMagId = magId;
            current.LoadedGrenadeAmmo = ammo;
            current.LoadedGrenadeQuality = quality;
            current.Page = session.Slot.Page;
            current.X = session.Slot.X;
            current.Y = session.Slot.Y;
            current.Rotation = session.Slot.Rotation;
            SafeUpsertJournal(current);

            if (ammo > 0 && (prevAmmo == 0 || magId != prevMagId || ammo > prevAmmo))
            {
                _logInfo?.Invoke(
                    $"Grenade loaded for {steamId} into launcher {session.LauncherItemId} (mag={magId}, ammo={ammo}).");
            }
            else if (prevAmmo > 0 && ammo < prevAmmo)
            {
                _logInfo?.Invoke(
                    $"Grenade fired/unloaded for {steamId} from launcher {session.LauncherItemId} " +
                    $"(prevMag={prevMagId} ammo={prevAmmo} -> mag={magId} ammo={ammo}).");
            }
        }

        private bool TrySaveInventorySafe(ulong steamId, string context)
        {
            try
            {
                return _adapter.TrySavePlayerInventory(steamId);
            }
            catch (Exception ex)
            {
                _logError?.Invoke($"Failed to flush player inventory during {context} for {steamId}.", ex);
                return false;
            }
        }

        private bool IsCooldownElapsed(ulong steamId, ushort itemId)
        {
            int cooldownMs = 0;
            if (_pairByRifleId.TryGetValue(itemId, out UnderbarrelWeaponPairConfig riflePair))
            {
                cooldownMs = riflePair.SwitchCooldownMs;
            }
            else if (_pairByLauncherId.TryGetValue(itemId, out UnderbarrelWeaponPairConfig launcherPair))
            {
                cooldownMs = launcherPair.SwitchCooldownMs;
            }

            if (cooldownMs <= 0 || !_lastToggleMsByPlayer.TryGetValue(steamId, out long lastMs))
            {
                return true;
            }

            return (_clock.MonotonicMs - lastMs) >= cooldownMs;
        }

        private void ClearEphemeralPlayerTracking(ulong steamId)
        {
            _lastToggleMsByPlayer.Remove(steamId);
            _pendingCheckPlayers.Remove(steamId);
            _pendingAuditRemovedPlayers.Remove(steamId);

            var firemodeKeys = new List<(ulong, ushort)>();
            foreach ((ulong SteamId, ushort RifleItemId) key in _lastObservedRifleFiremode.Keys)
            {
                if (key.SteamId == steamId)
                {
                    firemodeKeys.Add(key);
                }
            }

            for (int i = 0; i < firemodeKeys.Count; i++)
            {
                _lastObservedRifleFiremode.Remove(firemodeKeys[i]);
            }
        }

        private void SafeUpsertJournal(RecoveryJournalEntry entry)
        {
            try
            {
                _journal.UpsertAndFlush(entry);
            }
            catch (Exception ex)
            {
                _logError?.Invoke($"Failed to update recovery journal for {entry.SteamId}.", ex);
            }
        }

        private void SafeRemoveJournal(ulong steamId)
        {
            try
            {
                _journal.RemoveAndFlush(steamId);
            }
            catch (Exception ex)
            {
                _logError?.Invoke($"Failed to remove recovery journal entry for {steamId}.", ex);
            }
        }
    }
}
