using System;
using System.Collections.Generic;
using System.Linq;
using GreenZone.ModExtensions.Contracts;
using GreenZone.ModExtensions.Modules.UnderbarrelLauncher;

namespace GreenZoneModExtensions.UnderbarrelTests
{
    internal sealed class FakeClock : IClock
    {
        public long MonotonicMs { get; set; } = 10_000;
        public DateTime UtcNow { get; set; } = new DateTime(2026, 12, 16, 12, 0, 0, DateTimeKind.Utc);

        public void AdvanceMs(long deltaMs)
        {
            MonotonicMs += deltaMs;
            UtcNow = UtcNow.AddMilliseconds(deltaMs);
        }
    }

    internal sealed class FakeModExtensionsHost : IModExtensionsHost
    {
        public string PluginDirectory { get; }
        public List<string> InfoLogs { get; } = new();
        public List<string> WarningLogs { get; } = new();
        public List<(string Message, Exception Ex)> ErrorLogs { get; } = new();

        public FakeModExtensionsHost(string pluginDirectory)
        {
            PluginDirectory = pluginDirectory;
        }

        public void LogInfo(string moduleId, string message) => InfoLogs.Add($"[{moduleId}] {message}");
        public void LogWarning(string moduleId, string message) => WarningLogs.Add($"[{moduleId}] {message}");
        public void LogError(string moduleId, string message, Exception ex = null) => ErrorLogs.Add(($"[{moduleId}] {message}", ex));
    }

    internal sealed class FakeItemRecord
    {
        public ushort ItemId { get; set; }
        public byte Amount { get; set; }
        public byte Quality { get; set; }
        public byte[] State { get; set; }
        public WeaponSlotLocation Slot { get; set; }
    }

    internal sealed class FakePlayerState
    {
        public ulong SteamId { get; }
        public List<FakeItemRecord> Items { get; } = new();
        public List<FakeItemRecord> OpenStorageItems { get; } = new();
        public List<FakeItemRecord> DroppedItems { get; } = new();
        public WeaponSlotLocation? EquippedSlot { get; set; }
        public bool IsBusy { get; set; }
        public bool CanEquip { get; set; } = true;
        public bool IsDead { get; set; }
        public bool InventoryFullForGrenades { get; set; }

        public FakePlayerState(ulong steamId)
        {
            SteamId = steamId;
        }
    }

    internal sealed class FakeWeaponInventoryAdapter : IPlayerWeaponInventoryAdapter
    {
        public const byte StoragePage = 7;

        private readonly Dictionary<ulong, FakePlayerState> _players = new();
        private byte _nextBackpackX;

        public bool IsListening { get; private set; }
        public Action<ulong, ushort, ushort> OnBeforeReplaceItem { get; set; }
        public bool ForceReplaceFailure { get; set; }
        public bool ForceSaveFailure { get; set; }
        public int SaveInventoryCallCount { get; private set; }
        public Dictionary<ulong, List<FakeItemRecord>> SavedInventoryOnDisk { get; } = new();

        public event Action<ulong> PlayerConnected;
        public event Action<ulong> PlayerDisconnected;
        public event Action<ulong> PlayerPreDeath;
        public event Action<ulong> PlayerDied;
        public event Action<ulong> UseableChanged;
        public event Action<ulong> InventoryStateUpdated;
        public event DequipWeaponRequestHandler DequipRequested;
        public event DropWeaponRequestHandler DropItemRequested;
        public event Action<ulong, byte, ushort, WeaponSlotLocation> InventoryItemRemoved;
        public event Action<ulong, byte, ushort, WeaponSlotLocation> InventoryItemAdded;

        public void StartListening() => IsListening = true;
        public void StopListening() => IsListening = false;

        public FakePlayerState AddPlayer(ulong steamId, bool fireConnectedEvent = false)
        {
            var player = new FakePlayerState(steamId);
            _players[steamId] = player;
            if (fireConnectedEvent)
            {
                PlayerConnected?.Invoke(steamId);
            }

            return player;
        }

        public FakePlayerState GetPlayer(ulong steamId) => _players[steamId];

        public void PlaceAndEquipWeapon(ulong steamId, ushort itemId, byte quality, byte[] state, WeaponSlotLocation slot)
        {
            FakePlayerState p = _players[steamId];
            p.Items.RemoveAll(i => i.Slot.SameSlotPosition(slot));
            p.Items.Add(new FakeItemRecord
            {
                ItemId = itemId,
                Amount = 1,
                Quality = quality,
                State = GunAttachmentState.NormalizeBytes(state),
                Slot = slot
            });
            p.EquippedSlot = slot;
        }

        public void PlaceItem(ulong steamId, ushort itemId, byte amount, byte quality, byte[] state, WeaponSlotLocation slot)
        {
            FakePlayerState p = _players[steamId];
            List<FakeItemRecord> targetList = slot.Page == StoragePage ? p.OpenStorageItems : p.Items;
            targetList.RemoveAll(i => i.Slot.SameSlotPosition(slot));
            targetList.Add(new FakeItemRecord
            {
                ItemId = itemId,
                Amount = amount,
                Quality = quality,
                State = GunAttachmentState.NormalizeBytes(state),
                Slot = slot
            });
        }

        public void SimulatePlayerConnected(ulong steamId) => PlayerConnected?.Invoke(steamId);

        public void SimulateFiremodePress(ulong steamId, byte newFiremode)
        {
            FakePlayerState p = _players[steamId];
            if (!p.EquippedSlot.HasValue)
            {
                throw new InvalidOperationException("Player has no equipped item.");
            }

            FakeItemRecord item = p.Items.First(i => i.Slot.SameSlotPosition(p.EquippedSlot.Value));
            item.State[11] = newFiremode;
            InventoryStateUpdated?.Invoke(steamId);
        }

        public void SimulateLoadGrenadeInEquippedLauncher(ulong steamId, ushort magId, byte ammo, byte quality)
        {
            FakePlayerState p = _players[steamId];
            FakeItemRecord item = p.Items.First(i => i.Slot.SameSlotPosition(p.EquippedSlot.Value));
            GunAttachmentState cur = GunAttachmentState.FromBytes(item.State);
            var updated = new GunAttachmentState(
                cur.SightId, cur.SightQuality,
                cur.TacticalId, cur.TacticalQuality,
                cur.GripId, cur.GripQuality,
                cur.BarrelId, cur.BarrelQuality,
                magId, ammo, quality,
                cur.Firemode, cur.TacticalActive);
            item.State = updated.ToBytes();
            InventoryStateUpdated?.Invoke(steamId);
        }

        public void SimulateFireEquippedLauncher(ulong steamId)
        {
            SimulateLoadGrenadeInEquippedLauncher(steamId, 0, 0, 0);
        }

        public void SimulateUpdateTacticalAndBarrelOnEquipped(
            ulong steamId,
            ushort tacticalId,
            byte tacticalQuality,
            byte tacticalActive,
            ushort barrelId,
            byte barrelQuality)
        {
            FakePlayerState p = _players[steamId];
            FakeItemRecord item = p.Items.First(i => i.Slot.SameSlotPosition(p.EquippedSlot.Value));
            GunAttachmentState cur = GunAttachmentState.FromBytes(item.State);
            var updated = new GunAttachmentState(
                cur.SightId, cur.SightQuality,
                tacticalId, tacticalQuality,
                cur.GripId, cur.GripQuality,
                barrelId, barrelQuality,
                cur.MagazineId, cur.Ammo, cur.MagazineQuality,
                cur.Firemode, tacticalActive);
            item.State = updated.ToBytes();
            InventoryStateUpdated?.Invoke(steamId);
        }

        public bool SimulateDequipRequest(ulong steamId)
        {
            bool shouldAllow = true;
            DequipRequested?.Invoke(steamId, ref shouldAllow);
            if (shouldAllow)
            {
                _players[steamId].EquippedSlot = null;
                UseableChanged?.Invoke(steamId);
            }

            return shouldAllow;
        }

        public void SimulateSwitchToSlot(ulong steamId, WeaponSlotLocation newSlot)
        {
            _players[steamId].EquippedSlot = newSlot;
            UseableChanged?.Invoke(steamId);
        }

        public bool SimulateDropRequest(ulong steamId, WeaponSlotLocation slot)
        {
            FakePlayerState p = _players[steamId];
            FakeItemRecord rec = p.Items.FirstOrDefault(i => i.Slot.SameSlotPosition(slot));
            if (rec == null)
            {
                return false;
            }

            bool shouldAllow = true;
            DropItemRequested?.Invoke(steamId, rec.ItemId, ref shouldAllow);
            if (shouldAllow)
            {
                p.Items.Remove(rec);
                if (p.EquippedSlot.HasValue && p.EquippedSlot.Value.SameSlotPosition(slot))
                {
                    p.EquippedSlot = null;
                }

                p.DroppedItems.Add(rec);
                InventoryItemRemoved?.Invoke(steamId, slot.Page, rec.ItemId, slot);
            }

            return shouldAllow;
        }

        public void SimulateDragToStorage(ulong steamId, WeaponSlotLocation fromSlot, WeaponSlotLocation storageSlot)
        {
            FakePlayerState p = _players[steamId];
            FakeItemRecord rec = p.Items.First(i => i.Slot.SameSlotPosition(fromSlot));
            p.Items.Remove(rec);
            if (p.EquippedSlot.HasValue && p.EquippedSlot.Value.SameSlotPosition(fromSlot))
            {
                p.EquippedSlot = null;
            }

            InventoryItemRemoved?.Invoke(steamId, fromSlot.Page, rec.ItemId, fromSlot);

            rec.Slot = storageSlot;
            p.OpenStorageItems.Add(rec);
            InventoryItemAdded?.Invoke(steamId, storageSlot.Page, rec.ItemId, storageSlot);
        }

        public void SimulateExternalRemove(ulong steamId, WeaponSlotLocation slot)
        {
            FakePlayerState p = _players[steamId];
            FakeItemRecord rec = p.Items.First(i => i.Slot.SameSlotPosition(slot));
            p.Items.Remove(rec);
            if (p.EquippedSlot.HasValue && p.EquippedSlot.Value.SameSlotPosition(slot))
            {
                p.EquippedSlot = null;
            }

            InventoryItemRemoved?.Invoke(steamId, slot.Page, rec.ItemId, slot);
        }

        public void SimulateDeath(ulong steamId)
        {
            FakePlayerState p = _players[steamId];
            // Matches Unturned PlayerLife.doDamage: OnPreDeath fires BEFORE items drop!
            PlayerPreDeath?.Invoke(steamId);
            p.IsDead = true;
            p.EquippedSlot = null;
            p.DroppedItems.AddRange(p.Items);
            p.Items.Clear();
            PlayerDied?.Invoke(steamId);
        }

        public void SimulateAttachGrenadeFromInventory(ulong steamId, WeaponSlotLocation grenadeBackpackSlot)
        {
            FakePlayerState p = _players[steamId];
            FakeItemRecord mag = p.Items.First(i => i.Slot.SameSlotPosition(grenadeBackpackSlot));
            FakeItemRecord gun = p.Items.First(i => i.Slot.SameSlotPosition(p.EquippedSlot.Value));
            GunAttachmentState cur = GunAttachmentState.FromBytes(gun.State);
            var updated = new GunAttachmentState(
                cur.SightId, cur.SightQuality,
                cur.TacticalId, cur.TacticalQuality,
                cur.GripId, cur.GripQuality,
                cur.BarrelId, cur.BarrelQuality,
                mag.ItemId, mag.Amount, mag.Quality,
                cur.Firemode, cur.TacticalActive);
            gun.State = updated.ToBytes();
            p.Items.Remove(mag);
            InventoryItemRemoved?.Invoke(steamId, grenadeBackpackSlot.Page, mag.ItemId, grenadeBackpackSlot);
            InventoryStateUpdated?.Invoke(steamId);
        }

        public void SimulateDisconnect(ulong steamId)
        {
            // Matches Unturned SaveManager.onServerDisconnected running BEFORE plugin disconnect handlers!
            if (_players.TryGetValue(steamId, out FakePlayerState p))
            {
                SavedInventoryOnDisk[steamId] = CloneRecords(p.Items);
            }

            PlayerDisconnected?.Invoke(steamId);
            _players.Remove(steamId);
        }

        public bool TrySavePlayerInventory(ulong steamId)
        {
            SaveInventoryCallCount++;
            if (ForceSaveFailure || !_players.TryGetValue(steamId, out FakePlayerState p))
            {
                return false;
            }

            SavedInventoryOnDisk[steamId] = CloneRecords(p.Items);
            return true;
        }

        private static List<FakeItemRecord> CloneRecords(List<FakeItemRecord> source)
        {
            var copy = new List<FakeItemRecord>(source.Count);
            for (int i = 0; i < source.Count; i++)
            {
                FakeItemRecord r = source[i];
                copy.Add(new FakeItemRecord
                {
                    ItemId = r.ItemId,
                    Amount = r.Amount,
                    Quality = r.Quality,
                    State = GunAttachmentState.NormalizeBytes(r.State),
                    Slot = r.Slot
                });
            }

            return copy;
        }

        public IReadOnlyList<ulong> GetConnectedPlayerIds() => _players.Keys.ToList();

        public EquippedWeaponSnapshot GetEquippedWeapon(ulong steamId)
        {
            if (!_players.TryGetValue(steamId, out FakePlayerState p) || !p.EquippedSlot.HasValue)
            {
                return null;
            }

            FakeItemRecord rec = p.Items.FirstOrDefault(i => i.Slot.SameSlotPosition(p.EquippedSlot.Value));
            if (rec == null)
            {
                return null;
            }

            return new EquippedWeaponSnapshot(
                steamId,
                rec.ItemId,
                rec.Quality,
                rec.State,
                rec.Slot,
                p.IsBusy,
                p.CanEquip,
                p.IsDead);
        }

        public InventoryItemSnapshot GetItemAtSlot(ulong steamId, WeaponSlotLocation slot)
        {
            if (!_players.TryGetValue(steamId, out FakePlayerState p))
            {
                return null;
            }

            List<FakeItemRecord> list = slot.Page == StoragePage ? p.OpenStorageItems : p.Items;
            FakeItemRecord rec = list.FirstOrDefault(i => i.Slot.SameSlotPosition(slot));
            return rec == null ? null : new InventoryItemSnapshot(rec.ItemId, rec.Quality, rec.State, rec.Slot);
        }

        public IReadOnlyList<InventoryItemSnapshot> FindItemsById(ulong steamId, ushort itemId, bool includeOpenStorage = false)
        {
            var results = new List<InventoryItemSnapshot>();
            if (!_players.TryGetValue(steamId, out FakePlayerState p))
            {
                return results;
            }

            foreach (FakeItemRecord rec in p.Items)
            {
                if (rec.ItemId == itemId)
                {
                    results.Add(new InventoryItemSnapshot(rec.ItemId, rec.Quality, rec.State, rec.Slot));
                }
            }

            if (includeOpenStorage)
            {
                foreach (FakeItemRecord rec in p.OpenStorageItems)
                {
                    if (rec.ItemId == itemId)
                    {
                        results.Add(new InventoryItemSnapshot(rec.ItemId, rec.Quality, rec.State, rec.Slot));
                    }
                }
            }

            return results;
        }

        public bool TryReplaceItemAtSlot(
            ulong steamId,
            WeaponSlotLocation slot,
            ushort expectedCurrentItemId,
            ushort replacementItemId,
            byte replacementQuality,
            byte[] replacementState,
            bool dequipFirst,
            bool equipAfter,
            out WeaponSlotLocation actualSlot)
        {
            actualSlot = slot;
            OnBeforeReplaceItem?.Invoke(steamId, expectedCurrentItemId, replacementItemId);
            if (ForceReplaceFailure)
            {
                return false;
            }

            if (!_players.TryGetValue(steamId, out FakePlayerState p))
            {
                return false;
            }

            List<FakeItemRecord> list = slot.Page == StoragePage ? p.OpenStorageItems : p.Items;
            int idx = list.FindIndex(i => i.Slot.SameSlotPosition(slot));
            if (idx < 0 || list[idx].ItemId != expectedCurrentItemId)
            {
                return false;
            }

            FakeItemRecord oldRec = list[idx];
            if (dequipFirst && p.EquippedSlot.HasValue && p.EquippedSlot.Value.SameSlotPosition(slot))
            {
                p.EquippedSlot = null;
                UseableChanged?.Invoke(steamId);
            }

            list.RemoveAt(idx);
            InventoryItemRemoved?.Invoke(steamId, slot.Page, oldRec.ItemId, oldRec.Slot);

            byte rot = slot.Page < 2 ? (byte)0 : oldRec.Slot.Rotation;
            var newSlot = new WeaponSlotLocation(slot.Page, oldRec.Slot.X, oldRec.Slot.Y, rot);
            var replacement = new FakeItemRecord
            {
                ItemId = replacementItemId,
                Amount = 1,
                Quality = replacementQuality,
                State = GunAttachmentState.NormalizeBytes(replacementState),
                Slot = newSlot
            };
            list.Add(replacement);
            InventoryItemAdded?.Invoke(steamId, newSlot.Page, replacementItemId, newSlot);

            if (equipAfter && newSlot.Page < StoragePage && !p.IsDead)
            {
                p.EquippedSlot = newSlot;
                UseableChanged?.Invoke(steamId);
            }

            actualSlot = newSlot;
            return true;
        }

        public bool TryGiveOrDropGrenade(ulong steamId, GrenadeChamberState chamber, bool allowDropIfFull)
        {
            if (!chamber.IsLoaded || !_players.TryGetValue(steamId, out FakePlayerState p))
            {
                return false;
            }

            var rec = new FakeItemRecord
            {
                ItemId = chamber.MagazineId,
                Amount = chamber.Ammo,
                Quality = chamber.Quality,
                State = Array.Empty<byte>(),
                Slot = new WeaponSlotLocation(4, _nextBackpackX++, 0, 0)
            };

            if (!p.InventoryFullForGrenades)
            {
                p.Items.Add(rec);
                InventoryItemAdded?.Invoke(steamId, rec.Slot.Page, rec.ItemId, rec.Slot);
                return true;
            }

            if (allowDropIfFull)
            {
                p.DroppedItems.Add(rec);
                return true;
            }

            return false;
        }
    }
}
