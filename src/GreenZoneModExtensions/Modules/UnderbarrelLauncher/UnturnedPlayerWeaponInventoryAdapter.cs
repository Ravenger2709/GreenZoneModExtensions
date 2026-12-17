using System;
using System.Collections.Generic;
using SDG.Unturned;
using Steamworks;
using UnityEngine;

namespace GreenZone.ModExtensions.Modules.UnderbarrelLauncher
{
    /// <summary>
    /// Strictly public-API Unturned adapter (zero Harmony, zero reflection) bridging
    /// <see cref="PlayerEquipment"/>, <see cref="PlayerInventory"/>, <see cref="PlayerLife"/>,
    /// <see cref="Provider"/>, and <see cref="ItemManager"/> to <see cref="IPlayerWeaponInventoryAdapter"/>.
    /// </summary>
    public sealed class UnturnedPlayerWeaponInventoryAdapter : IPlayerWeaponInventoryAdapter
    {
        private readonly Dictionary<ulong, PlayerHookBinding> _playerBindings = new Dictionary<ulong, PlayerHookBinding>();
        private readonly HashSet<ulong> _disconnectHandledPlayers = new HashSet<ulong>();
        private bool _listening;

        /// <summary>Creates the production Unturned public-API adapter.</summary>
        public static IPlayerWeaponInventoryAdapter CreateDefault() => new UnturnedPlayerWeaponInventoryAdapter();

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

        public void StartListening()
        {
            if (_listening)
            {
                return;
            }

            _listening = true;
            _disconnectHandledPlayers.Clear();
            Provider.onEnemyConnected += HandleEnemyConnected;
            Provider.onServerDisconnected += HandleServerDisconnected;
            Provider.onEnemyDisconnected += HandleEnemyDisconnected;
            PlayerEquipment.OnUseableChanged_Global += HandleUseableChangedGlobal;
            PlayerLife.OnPreDeath += HandlePreDeath;
            PlayerLife.onPlayerDied += HandlePlayerDied;

            if (Provider.clients != null)
            {
                for (int i = 0; i < Provider.clients.Count; i++)
                {
                    SteamPlayer sp = Provider.clients[i];
                    if (IsRealOnlinePlayer(sp))
                    {
                        BindPlayerHooks(sp.player, sp.playerID.steamID.m_SteamID);
                    }
                }
            }
        }

        public void StopListening()
        {
            if (!_listening)
            {
                return;
            }

            Provider.onEnemyConnected -= HandleEnemyConnected;
            Provider.onServerDisconnected -= HandleServerDisconnected;
            Provider.onEnemyDisconnected -= HandleEnemyDisconnected;
            PlayerEquipment.OnUseableChanged_Global -= HandleUseableChangedGlobal;
            PlayerLife.OnPreDeath -= HandlePreDeath;
            PlayerLife.onPlayerDied -= HandlePlayerDied;

            var keys = new List<ulong>(_playerBindings.Keys);
            for (int i = 0; i < keys.Count; i++)
            {
                UnbindPlayerHooks(keys[i]);
            }

            _disconnectHandledPlayers.Clear();
            _listening = false;
        }

        public IReadOnlyList<ulong> GetConnectedPlayerIds()
        {
            var ids = new List<ulong>();
            if (Provider.clients == null)
            {
                return ids;
            }

            for (int i = 0; i < Provider.clients.Count; i++)
            {
                SteamPlayer sp = Provider.clients[i];
                if (IsRealOnlinePlayer(sp))
                {
                    ids.Add(sp.playerID.steamID.m_SteamID);
                }
            }

            return ids;
        }

        public EquippedWeaponSnapshot GetEquippedWeapon(ulong steamId)
        {
            Player player = FindRealPlayer(steamId);
            if (player == null || player.equipment == null || player.inventory == null || player.life == null)
            {
                return null;
            }

            PlayerEquipment eq = player.equipment;
            if (!eq.HasValidUseable || eq.asset == null || !(eq.useable is UseableGun))
            {
                return null;
            }

            byte page = eq.equippedPage;
            byte x = eq.equipped_x;
            byte y = eq.equipped_y;
            if (page >= PlayerInventory.STORAGE)
            {
                return null;
            }

            byte rot = 0;
            byte quality = eq.quality;
            byte[] state = eq.state;

            Items container = player.inventory.items[page];
            if (container != null)
            {
                byte index = container.getIndex(x, y);
                if (index != byte.MaxValue)
                {
                    ItemJar jar = container.getItem(index);
                    if (jar != null && jar.item != null)
                    {
                        rot = jar.rot;
                        quality = jar.item.quality;
                    }
                }
            }

            return new EquippedWeaponSnapshot(
                steamId: steamId,
                itemId: eq.itemID,
                quality: quality,
                state: state,
                slot: new WeaponSlotLocation(page, x, y, rot),
                isBusy: eq.isBusy,
                canEquip: eq.canEquip,
                isDead: player.life.isDead);
        }

        public InventoryItemSnapshot GetItemAtSlot(ulong steamId, WeaponSlotLocation slot)
        {
            Player player = FindRealPlayer(steamId);
            if (player == null || player.inventory == null || player.inventory.items == null)
            {
                return null;
            }

            if (slot.Page >= PlayerInventory.AREA)
            {
                return null;
            }

            Items container = player.inventory.items[slot.Page];
            if (container == null)
            {
                return null;
            }

            byte index = container.getIndex(slot.X, slot.Y);
            if (index == byte.MaxValue)
            {
                return null;
            }

            ItemJar jar = container.getItem(index);
            if (jar == null || jar.item == null)
            {
                return null;
            }

            return new InventoryItemSnapshot(
                jar.item.id,
                jar.item.quality,
                jar.item.state,
                new WeaponSlotLocation(slot.Page, jar.x, jar.y, jar.rot));
        }

        public IReadOnlyList<InventoryItemSnapshot> FindItemsById(ulong steamId, ushort itemId, bool includeOpenStorage = false)
        {
            var results = new List<InventoryItemSnapshot>();
            Player player = FindRealPlayer(steamId);
            if (player == null || player.inventory == null || player.inventory.items == null)
            {
                return results;
            }

            int maxPageExclusive = includeOpenStorage ? PlayerInventory.AREA : PlayerInventory.STORAGE;
            for (byte page = 0; page < maxPageExclusive; page++)
            {
                Items container = player.inventory.items[page];
                if (container == null)
                {
                    continue;
                }

                byte count = container.getItemCount();
                for (byte idx = 0; idx < count; idx++)
                {
                    ItemJar jar = container.getItem(idx);
                    if (jar != null && jar.item != null && jar.item.id == itemId)
                    {
                        results.Add(new InventoryItemSnapshot(
                            jar.item.id,
                            jar.item.quality,
                            jar.item.state,
                            new WeaponSlotLocation(page, jar.x, jar.y, jar.rot)));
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
            Player player = FindRealPlayer(steamId);
            if (player == null || player.inventory == null || player.equipment == null || player.inventory.items == null)
            {
                return false;
            }

            if (slot.Page >= PlayerInventory.AREA)
            {
                return false;
            }

            Items container = player.inventory.items[slot.Page];
            if (container == null)
            {
                return false;
            }

            byte index = container.getIndex(slot.X, slot.Y);
            if (index == byte.MaxValue)
            {
                return false;
            }

            ItemJar existing = container.getItem(index);
            if (existing == null || existing.item == null || existing.item.id != expectedCurrentItemId)
            {
                return false;
            }

            byte rot = slot.Page < PlayerInventory.SLOTS ? (byte)0 : existing.rot;
            byte x = existing.x;
            byte y = existing.y;

            bool isTargetCurrentlyEquipped = player.equipment.checkSelection(slot.Page, x, y);
            if ((dequipFirst || isTargetCurrentlyEquipped) && player.equipment.HasValidUseable)
            {
                player.equipment.dequip();
            }

            player.inventory.removeItem(slot.Page, index);

            byte[] stateCopy = GunAttachmentState.NormalizeBytes(replacementState);
            var replacement = new Item(replacementItemId, 1, replacementQuality, stateCopy);

            bool placed;
            if (slot.Page == PlayerInventory.STORAGE)
            {
                placed = container.checkSpaceEmpty(x, y, replacement.GetAsset()?.size_x ?? 1, replacement.GetAsset()?.size_y ?? 1, rot);
                if (placed)
                {
                    container.addItem(x, y, rot, replacement);
                    actualSlot = new WeaponSlotLocation(slot.Page, x, y, rot);
                }
                else
                {
                    placed = container.tryAddItem(replacement);
                    if (placed)
                    {
                        actualSlot = FindLastSlotInContainer(container, slot.Page, replacementItemId, slot);
                    }
                }
            }
            else
            {
                placed = player.inventory.tryAddItem(replacement, x, y, slot.Page, rot);
                if (placed)
                {
                    actualSlot = new WeaponSlotLocation(slot.Page, x, y, rot);
                }
                else
                {
                    // Fallback so the player never loses their weapon even if dimensions differed unexpectedly.
                    player.inventory.forceAddItem(replacement, auto: false, playEffect: false);
                    IReadOnlyList<InventoryItemSnapshot> located = FindItemsById(steamId, replacementItemId, includeOpenStorage: false);
                    if (located.Count > 0)
                    {
                        actualSlot = located[located.Count - 1].Slot;
                        placed = true;
                    }
                }
            }

            if (placed && equipAfter && actualSlot.Page < PlayerInventory.STORAGE && !player.life.isDead)
            {
                player.equipment.ServerEquip(actualSlot.Page, actualSlot.X, actualSlot.Y);
            }

            return placed;
        }

        public bool TryGiveOrDropGrenade(ulong steamId, GrenadeChamberState chamber, bool allowDropIfFull)
        {
            if (!chamber.IsLoaded)
            {
                return true;
            }

            Player player = FindRealPlayer(steamId);
            if (player == null || player.inventory == null)
            {
                return false;
            }

            var grenadeItem = new Item(chamber.MagazineId, chamber.Ammo, chamber.Quality);
            if (player.inventory.tryAddItem(grenadeItem, auto: false, playEffect: false))
            {
                return true;
            }

            if (allowDropIfFull)
            {
                Vector3 dropPos = player.transform.position + player.transform.forward * 0.4f;
                ItemManager.dropItem(grenadeItem, dropPos, playEffect: false, isDropped: true, wideSpread: false);
                return true;
            }

            return false;
        }

        public bool TrySavePlayerInventory(ulong steamId)
        {
            if (!Provider.isServer || !Level.isLoaded)
            {
                return false;
            }

            if (Level.info != null && Level.info.type != ELevelType.SURVIVAL)
            {
                return true;
            }

            Player player = FindRealPlayer(steamId);
            if (player == null || player.inventory == null)
            {
                return false;
            }

            player.inventory.save();
            return true;
        }

        private void HandleEnemyConnected(SteamPlayer sp)
        {
            if (!IsRealOnlinePlayer(sp))
            {
                return;
            }

            ulong steamId = sp.playerID.steamID.m_SteamID;
            _disconnectHandledPlayers.Remove(steamId);
            BindPlayerHooks(sp.player, steamId);
            PlayerConnected?.Invoke(steamId);
        }

        private void HandleServerDisconnected(CSteamID steamID)
        {
            ulong steamId = steamID.m_SteamID;
            if (steamId == 0)
            {
                return;
            }

            // Provider.onServerDisconnected runs while the player object is still alive and in Provider.clients,
            // immediately after SaveManager.onServerDisconnected. Coordinator reverts *_gl -> *_rifle and flushes
            // PlayerInventory.save() so Inventory.dat on disk never retains *_gl after disconnect.
            _disconnectHandledPlayers.Add(steamId);
            PlayerDisconnected?.Invoke(steamId);
        }

        private void HandleEnemyDisconnected(SteamPlayer sp)
        {
            if (sp == null || ReferenceEquals(sp.playerID, null))
            {
                return;
            }

            ulong steamId = sp.playerID.steamID.m_SteamID;
            if (steamId == 0)
            {
                return;
            }

            bool alreadyHandled = _disconnectHandledPlayers.Remove(steamId);
            try
            {
                if (!alreadyHandled)
                {
                    PlayerDisconnected?.Invoke(steamId);
                }
            }
            finally
            {
                UnbindPlayerHooks(steamId);
            }
        }

        private void HandleUseableChangedGlobal(PlayerEquipment equipment)
        {
            if (equipment == null || equipment.player == null || !IsRealPlayer(equipment.player))
            {
                return;
            }

            ulong steamId = equipment.player.channel.owner.playerID.steamID.m_SteamID;
            UseableChanged?.Invoke(steamId);
        }

        private void HandlePreDeath(PlayerLife life)
        {
            if (life == null || life.player == null || !IsRealPlayer(life.player))
            {
                return;
            }

            ulong steamId = life.player.channel.owner.playerID.steamID.m_SteamID;
            PlayerPreDeath?.Invoke(steamId);
        }

        private void HandlePlayerDied(PlayerLife sender, EDeathCause cause, ELimb limb, CSteamID instigator)
        {
            if (sender == null || sender.player == null || !IsRealPlayer(sender.player))
            {
                return;
            }

            ulong steamId = sender.player.channel.owner.playerID.steamID.m_SteamID;
            PlayerDied?.Invoke(steamId);
        }

        private void BindPlayerHooks(Player player, ulong steamId)
        {
            UnbindPlayerHooks(steamId);
            if (player == null || player.equipment == null || player.inventory == null)
            {
                return;
            }

            var binding = new PlayerHookBinding(player, steamId, this);
            binding.Attach();
            _playerBindings[steamId] = binding;
        }

        private void UnbindPlayerHooks(ulong steamId)
        {
            if (_playerBindings.TryGetValue(steamId, out PlayerHookBinding binding))
            {
                binding.Detach();
                _playerBindings.Remove(steamId);
            }
        }

        private static WeaponSlotLocation FindLastSlotInContainer(Items container, byte page, ushort itemId, WeaponSlotLocation fallback)
        {
            byte count = container.getItemCount();
            for (int i = count - 1; i >= 0; i--)
            {
                ItemJar jar = container.getItem((byte)i);
                if (jar != null && jar.item != null && jar.item.id == itemId)
                {
                    return new WeaponSlotLocation(page, jar.x, jar.y, jar.rot);
                }
            }

            return fallback;
        }

        private static Player FindRealPlayer(ulong steamId)
        {
            if (steamId == 0)
            {
                return null;
            }

            Player player = PlayerTool.getPlayer(new CSteamID(steamId));
            return IsRealPlayer(player) ? player : null;
        }

        private static bool IsRealOnlinePlayer(SteamPlayer sp)
        {
            return sp != null &&
                   sp.player != null &&
                   !ReferenceEquals(sp.playerID, null) &&
                   sp.playerID.steamID.m_SteamID != 0 &&
                   sp.transportConnection != null;
        }

        private static bool IsRealPlayer(Player player)
        {
            return player != null &&
                   player.channel != null &&
                   IsRealOnlinePlayer(player.channel.owner);
        }

        private sealed class PlayerHookBinding
        {
            private readonly Player _player;
            private readonly ulong _steamId;
            private readonly UnturnedPlayerWeaponInventoryAdapter _owner;

            private readonly PlayerDequipRequestHandler _dequipHandler;
            private readonly DropItemRequestHandler _dropHandler;
            private readonly InventoryStateUpdated _stateUpdatedHandler;
            private readonly InventoryRemoved _removedHandler;
            private readonly InventoryAdded _addedHandler;

            public PlayerHookBinding(Player player, ulong steamId, UnturnedPlayerWeaponInventoryAdapter owner)
            {
                _player = player;
                _steamId = steamId;
                _owner = owner;

                _dequipHandler = OnDequip;
                _dropHandler = OnDrop;
                _stateUpdatedHandler = OnStateUpdated;
                _removedHandler = OnRemoved;
                _addedHandler = OnAdded;
            }

            public void Attach()
            {
                _player.equipment.onDequipRequested += _dequipHandler;
                _player.inventory.onDropItemRequested += _dropHandler;
                _player.inventory.onInventoryStateUpdated += _stateUpdatedHandler;
                _player.inventory.onInventoryRemoved += _removedHandler;
                _player.inventory.onInventoryAdded += _addedHandler;
            }

            public void Detach()
            {
                if (_player == null)
                {
                    return;
                }

                if (_player.equipment != null)
                {
                    _player.equipment.onDequipRequested -= _dequipHandler;
                }

                if (_player.inventory != null)
                {
                    _player.inventory.onDropItemRequested -= _dropHandler;
                    _player.inventory.onInventoryStateUpdated -= _stateUpdatedHandler;
                    _player.inventory.onInventoryRemoved -= _removedHandler;
                    _player.inventory.onInventoryAdded -= _addedHandler;
                }
            }

            private void OnDequip(PlayerEquipment equipment, ref bool shouldAllow)
            {
                _owner.DequipRequested?.Invoke(_steamId, ref shouldAllow);
            }

            private void OnDrop(PlayerInventory inventory, Item item, ref bool shouldAllow)
            {
                if (item == null)
                {
                    return;
                }

                _owner.DropItemRequested?.Invoke(_steamId, item.id, ref shouldAllow);
            }

            private void OnStateUpdated()
            {
                _owner.InventoryStateUpdated?.Invoke(_steamId);
            }

            private void OnRemoved(byte page, byte index, ItemJar jar)
            {
                if (jar == null || jar.item == null)
                {
                    return;
                }

                _owner.InventoryItemRemoved?.Invoke(_steamId, page, jar.item.id, new WeaponSlotLocation(page, jar.x, jar.y, jar.rot));
            }

            private void OnAdded(byte page, byte index, ItemJar jar)
            {
                if (jar == null || jar.item == null)
                {
                    return;
                }

                _owner.InventoryItemAdded?.Invoke(_steamId, page, jar.item.id, new WeaponSlotLocation(page, jar.x, jar.y, jar.rot));
            }
        }
    }
}
