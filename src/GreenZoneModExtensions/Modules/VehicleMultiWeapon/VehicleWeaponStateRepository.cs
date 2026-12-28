using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using GreenZone.ModExtensions.Contracts;
using GreenZone.ModExtensions.Core;

namespace GreenZone.ModExtensions.Modules.VehicleMultiWeapon
{
    /// <summary>
    /// In-memory and JSON-persisted repository for secondary turret weapon states (slots <c>1..N</c>)
    /// and active weapon slot indices keyed by <see cref="VehicleSeatKey"/>.
    /// Slot 0 state remains owned exclusively by vanilla <c>Passenger.state</c> for backport safety.
    /// </summary>
    public sealed class VehicleWeaponStateRepository
    {
        /// <summary>Relative subdirectory containing persisted module data.</summary>
        public const string DataDirectoryName = "Data";

        /// <summary>Persisted JSON filename for secondary vehicle weapon states.</summary>
        public const string StateFileName = "vehicle-multi-weapon-state.json";

        /// <summary>Current persisted state schema version.</summary>
        public const int CurrentSchemaVersion = 2;

        private readonly string stateFilePath;
        private readonly string moduleId;
        private readonly Dictionary<VehicleSeatKey, SeatStateRecord> records =
            new Dictionary<VehicleSeatKey, SeatStateRecord>();

        /// <summary>Creates a state repository backed by <paramref name="pluginDirectory"/>.</summary>
        public VehicleWeaponStateRepository(string pluginDirectory, string moduleId = "vehicle-multi-weapon")
        {
            if (string.IsNullOrWhiteSpace(pluginDirectory))
            {
                throw new ArgumentException("Plugin directory must not be empty.", nameof(pluginDirectory));
            }

            stateFilePath = GetStatePath(pluginDirectory);
            this.moduleId = string.IsNullOrWhiteSpace(moduleId) ? "vehicle-multi-weapon" : moduleId.Trim();
        }

        /// <summary>Resolved absolute path to <c>vehicle-multi-weapon-state.json</c>.</summary>
        public string StateFilePath => stateFilePath;

        /// <summary>True when in-memory state has unflushed changes pending disk persistence.</summary>
        public bool IsDirty { get; private set; }

        /// <summary>Number of vehicle seat entries currently tracked in memory.</summary>
        public int SeatRecordCount => records.Count;

        /// <summary>Computes the canonical path for <c>vehicle-multi-weapon-state.json</c>.</summary>
        public static string GetStatePath(string pluginDirectory) =>
            Path.Combine(pluginDirectory, DataDirectoryName, StateFileName);

        /// <summary>Loads persisted state from disk if present.</summary>
        public void Load(IModExtensionsHost host = null)
        {
            records.Clear();
            IsDirty = false;

            if (!File.Exists(stateFilePath))
            {
                return;
            }

            try
            {
                var raw = File.ReadAllText(stateFilePath, Encoding.UTF8);
                var rootVal = MinimalJson.Parse(raw);
                var rootObj = rootVal.AsObject();
                if (rootObj == null)
                {
                    throw new FormatException("State file root must be a JSON object.");
                }

                var loadedSchemaVersion = 1;
                if (rootObj.TryGetValue("schemaVersion", out var schemaVal) &&
                    schemaVal.TryGetInt32(out var parsedSchema) &&
                    parsedSchema > 0)
                {
                    loadedSchemaVersion = parsedSchema;
                }

                if (!rootObj.TryGetValue("seats", out var seatsVal) || seatsVal.Kind == JsonValueKind.Null)
                {
                    return;
                }

                var seatsArr = seatsVal.AsArray();
                if (seatsArr == null)
                {
                    throw new FormatException("'seats' property must be a JSON array.");
                }

                for (var i = 0; i < seatsArr.Count; i++)
                {
                    var seatObj = seatsArr[i].AsObject();
                    if (seatObj == null)
                    {
                        continue;
                    }

                    if (!seatObj.TryGetValue("vehicleInstanceId", out var vidVal) || !vidVal.TryGetUInt32(out var vehicleInstanceId) ||
                        vehicleInstanceId == 0)
                    {
                        continue;
                    }

                    if (!seatObj.TryGetValue("seatIndex", out var seatIdxVal) || !seatIdxVal.TryGetByte(out var seatIndex))
                    {
                        continue;
                    }

                    var profileId = seatObj.TryGetValue("profileId", out var pidVal) && pidVal.Kind == JsonValueKind.String
                        ? pidVal.AsString()?.Trim() ?? string.Empty
                        : string.Empty;

                    var activeSlotIndex = 0;
                    if (seatObj.TryGetValue("activeSlotIndex", out var slotVal) && slotVal.TryGetInt32(out var parsedSlot) &&
                        parsedSlot >= 0)
                    {
                        activeSlotIndex = parsedSlot;
                    }

                    var activeSlotKey = seatObj.TryGetValue("activeSlotKey", out var slotKeyVal) && slotKeyVal.Kind == JsonValueKind.String
                        ? slotKeyVal.AsString()?.Trim() ?? string.Empty
                        : string.Empty;

                    ushort activeItemId = 0;
                    if (seatObj.TryGetValue("activeItemId", out var itemIdVal) && itemIdVal.TryGetUInt16(out var parsedItemId))
                    {
                        activeItemId = parsedItemId;
                    }

                    var secondarySlots = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
                    if (seatObj.TryGetValue("secondarySlots", out var slotsVal) && slotsVal.AsObject() != null)
                    {
                        var entries = slotsVal.AsObject().Entries;
                        for (var j = 0; j < entries.Count; j++)
                        {
                            var slotKey = entries[j].Key?.Trim();
                            var b64 = entries[j].Value.AsString();
                            if (string.IsNullOrEmpty(slotKey) || string.IsNullOrEmpty(b64))
                            {
                                continue;
                            }

                            try
                            {
                                var bytes = Convert.FromBase64String(b64);
                                if (bytes.Length >= 18)
                                {
                                    secondarySlots[slotKey] = bytes;
                                }
                            }
                            catch (FormatException)
                            {
                                host?.LogWarning(
                                    moduleId,
                                    $"Ignored malformed Base64 weapon state for vehicle {vehicleInstanceId} seat {seatIndex} slot '{slotKey}'.");
                            }
                        }
                    }

                    if (activeSlotIndex == 0 && string.IsNullOrEmpty(activeSlotKey) && secondarySlots.Count == 0)
                    {
                        continue;
                    }

                    var key = new VehicleSeatKey(vehicleInstanceId, seatIndex);
                    records[key] = new SeatStateRecord(
                        profileId,
                        activeSlotIndex,
                        activeSlotKey,
                        activeItemId,
                        loadedSchemaVersion,
                        secondarySlots);
                }

                host?.LogInfo(moduleId, $"Loaded persisted weapon state for {records.Count} vehicle seat(s).");
            }
            catch (Exception ex)
            {
                records.Clear();
                IsDirty = false;
                host?.LogError(
                    moduleId,
                    $"Failed to load persisted weapon state from '{stateFilePath}'; starting with clean memory state.",
                    ex);
            }
        }

        /// <summary>Persists in-memory state to disk atomically when <see cref="IsDirty"/> is true.</summary>
        public bool SaveIfDirty(IModExtensionsHost host = null)
        {
            if (!IsDirty)
            {
                return false;
            }

            try
            {
                var json = Serialize();
                MinimalJson.AtomicWriteUtf8(stateFilePath, json);
                IsDirty = false;
                return true;
            }
            catch (Exception ex)
            {
                host?.LogError(moduleId, $"Failed to persist weapon state to '{stateFilePath}'.", ex);
                return false;
            }
        }

        /// <summary>Tries to read the last active weapon slot index for <paramref name="key"/>.</summary>
        public bool TryGetActiveSlotIndex(VehicleSeatKey key, out int activeSlotIndex)
        {
            if (records.TryGetValue(key, out var record))
            {
                activeSlotIndex = record.ActiveSlotIndex;
                return true;
            }

            activeSlotIndex = 0;
            return false;
        }

        /// <summary>
        /// Tries to read full active weapon slot identity (<c>activeSlotIndex</c>, <c>activeSlotKey</c>, <c>activeItemId</c>)
        /// for <paramref name="key"/>, indicating whether the entry originated from a legacy v1 index-only file.
        /// </summary>
        public bool TryGetActiveSlot(
            VehicleSeatKey key,
            out int activeSlotIndex,
            out string activeSlotKey,
            out ushort activeItemId,
            out bool isLegacyIndexOnly)
        {
            if (records.TryGetValue(key, out var record))
            {
                activeSlotIndex = record.ActiveSlotIndex;
                activeSlotKey = record.ActiveSlotKey ?? string.Empty;
                activeItemId = record.ActiveItemId;
                isLegacyIndexOnly = string.IsNullOrEmpty(activeSlotKey) &&
                                    activeItemId == 0 &&
                                    record.LoadedSchemaVersion < 2;
                return true;
            }

            activeSlotIndex = 0;
            activeSlotKey = string.Empty;
            activeItemId = 0;
            isLegacyIndexOnly = false;
            return false;
        }

        /// <summary>Updates the active weapon slot index for <paramref name="key"/>.</summary>
        public void SetActiveSlotIndex(VehicleSeatKey key, string profileId, int activeSlotIndex)
        {
            SetActiveSlot(key, profileId, activeSlotIndex, string.Empty, 0);
        }

        /// <summary>Updates active weapon slot index, stable <c>slotKey</c>, and resolved <c>itemId</c> for <paramref name="key"/>.</summary>
        public void SetActiveSlot(
            VehicleSeatKey key,
            string profileId,
            int activeSlotIndex,
            string activeSlotKey,
            ushort activeItemId)
        {
            if (key.VehicleInstanceId == 0)
            {
                return;
            }

            var normalizedSlot = Math.Max(0, activeSlotIndex);
            var normalizedProfile = profileId?.Trim() ?? string.Empty;
            var normalizedSlotKey = activeSlotKey?.Trim() ?? string.Empty;

            if (!records.TryGetValue(key, out var record))
            {
                if (normalizedSlot == 0)
                {
                    return;
                }

                record = new SeatStateRecord(
                    normalizedProfile,
                    normalizedSlot,
                    normalizedSlotKey,
                    activeItemId,
                    CurrentSchemaVersion,
                    new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase));
                records[key] = record;
                IsDirty = true;
                return;
            }

            if (record.ActiveSlotIndex != normalizedSlot ||
                !string.Equals(record.ActiveSlotKey, normalizedSlotKey, StringComparison.OrdinalIgnoreCase) ||
                record.ActiveItemId != activeItemId ||
                record.LoadedSchemaVersion < CurrentSchemaVersion ||
                (!string.IsNullOrEmpty(normalizedProfile) &&
                 !string.Equals(record.ProfileId, normalizedProfile, StringComparison.Ordinal)))
            {
                record.ActiveSlotIndex = normalizedSlot;
                record.ActiveSlotKey = normalizedSlotKey;
                record.ActiveItemId = activeItemId;
                record.LoadedSchemaVersion = CurrentSchemaVersion;
                if (!string.IsNullOrEmpty(normalizedProfile))
                {
                    record.ProfileId = normalizedProfile;
                }

                if (record.ActiveSlotIndex == 0 && record.SecondarySlots.Count == 0)
                {
                    records.Remove(key);
                }

                IsDirty = true;
            }
        }

        /// <summary>
        /// Tries to fetch a defensive copy of the saved <c>byte[]</c> weapon state for secondary slot <paramref name="slotKey"/>.
        /// </summary>
        public bool TryGetSecondarySlotState(VehicleSeatKey key, string slotKey, out byte[] stateCopy)
        {
            if (!string.IsNullOrWhiteSpace(slotKey) &&
                records.TryGetValue(key, out var record) &&
                record.SecondarySlots.TryGetValue(slotKey.Trim(), out var existing) &&
                existing != null &&
                existing.Length >= 18)
            {
                stateCopy = CloneBytes(existing);
                return true;
            }

            stateCopy = null;
            return false;
        }

        /// <summary>
        /// Stores a defensive copy of a secondary weapon slot state (slots <c>1..N</c>).
        /// Returns <c>true</c> if the persisted bytes changed and marked the repository dirty.
        /// </summary>
        public bool SetSecondarySlotState(VehicleSeatKey key, string profileId, string slotKey, byte[] state)
        {
            if (key.VehicleInstanceId == 0 || string.IsNullOrWhiteSpace(slotKey) || state == null || state.Length < 18)
            {
                return false;
            }

            var normalizedSlotKey = slotKey.Trim();
            var normalizedProfile = profileId?.Trim() ?? string.Empty;

            if (!records.TryGetValue(key, out var record))
            {
                record = new SeatStateRecord(
                    normalizedProfile,
                    0,
                    string.Empty,
                    0,
                    CurrentSchemaVersion,
                    new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase));
                records[key] = record;
            }

            if (record.SecondarySlots.TryGetValue(normalizedSlotKey, out var existing) &&
                BytesEqual(existing, state))
            {
                return false;
            }

            record.SecondarySlots[normalizedSlotKey] = CloneBytes(state);
            if (!string.IsNullOrEmpty(normalizedProfile))
            {
                record.ProfileId = normalizedProfile;
            }

            IsDirty = true;
            return true;
        }

        /// <summary>
        /// Exports a read-only snapshot of all persisted seat records belonging to <paramref name="vehicleInstanceId"/>,
        /// ordered by <c>SeatIndex</c>. Includes seats with <c>ActiveSlotIndex == 0</c> whenever any secondary slot
        /// state is tracked (including 0-ammo states to prevent ammo duplication on respawn).
        /// Does not mutate or remove any record in memory.
        /// </summary>
        public IReadOnlyList<VehicleSeatStateSnapshot> ExportVehicleRecords(uint vehicleInstanceId)
        {
            if (vehicleInstanceId == 0 || records.Count == 0)
            {
                return Array.Empty<VehicleSeatStateSnapshot>();
            }

            List<VehicleSeatKey> matchingKeys = null;
            foreach (var pair in records)
            {
                if (pair.Key.VehicleInstanceId == vehicleInstanceId)
                {
                    if (matchingKeys == null)
                    {
                        matchingKeys = new List<VehicleSeatKey>();
                    }

                    matchingKeys.Add(pair.Key);
                }
            }

            if (matchingKeys == null || matchingKeys.Count == 0)
            {
                return Array.Empty<VehicleSeatStateSnapshot>();
            }

            matchingKeys.Sort((a, b) => a.SeatIndex.CompareTo(b.SeatIndex));

            var snapshots = new List<VehicleSeatStateSnapshot>(matchingKeys.Count);
            for (var i = 0; i < matchingKeys.Count; i++)
            {
                var key = matchingKeys[i];
                var record = records[key];
                var secondaryCopy = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);

                foreach (var slotPair in record.SecondarySlots)
                {
                    if (!string.IsNullOrWhiteSpace(slotPair.Key) &&
                        slotPair.Value != null &&
                        slotPair.Value.Length >= 18)
                    {
                        secondaryCopy[slotPair.Key] = CloneBytes(slotPair.Value);
                    }
                }

                if (record.ActiveSlotIndex == 0 && secondaryCopy.Count == 0)
                {
                    continue;
                }

                snapshots.Add(new VehicleSeatStateSnapshot(
                    key.SeatIndex,
                    record.ProfileId,
                    record.ActiveSlotIndex,
                    secondaryCopy,
                    record.ActiveSlotKey,
                    record.ActiveItemId));
            }

            return snapshots.Count == 0
                ? (IReadOnlyList<VehicleSeatStateSnapshot>)Array.Empty<VehicleSeatStateSnapshot>()
                : snapshots;
        }

        /// <summary>
        /// Imports validated seat state snapshots for <paramref name="newVehicleInstanceId"/>.
        /// Writes all secondary slot states before setting <c>ActiveSlotIndex</c> so records with
        /// <c>ActiveSlotIndex == 0</c> and 0-ammo secondary slots are preserved intact.
        /// </summary>
        public int ImportVehicleRecords(uint newVehicleInstanceId, IReadOnlyList<VehicleSeatStateSnapshot> seatSnapshots)
        {
            if (newVehicleInstanceId == 0 || seatSnapshots == null || seatSnapshots.Count == 0)
            {
                return 0;
            }

            var importedSeats = 0;
            for (var i = 0; i < seatSnapshots.Count; i++)
            {
                var snapshot = seatSnapshots[i];
                if (snapshot == null)
                {
                    continue;
                }

                var key = new VehicleSeatKey(newVehicleInstanceId, snapshot.SeatIndex);
                var hasAnySecondary = false;

                if (snapshot.SecondarySlots != null)
                {
                    foreach (var slotPair in snapshot.SecondarySlots)
                    {
                        if (string.IsNullOrWhiteSpace(slotPair.Key) ||
                            slotPair.Value == null ||
                            slotPair.Value.Length < 18)
                        {
                            continue;
                        }

                        SetSecondarySlotState(key, snapshot.ProfileId, slotPair.Key, slotPair.Value);
                        hasAnySecondary = true;
                    }
                }

                if (!hasAnySecondary && snapshot.ActiveSlotIndex <= 0)
                {
                    continue;
                }

                SetActiveSlot(
                    key,
                    snapshot.ProfileId,
                    snapshot.ActiveSlotIndex,
                    snapshot.ActiveSlotKey,
                    snapshot.ActiveItemId);
                importedSeats++;
            }

            return importedSeats;
        }

        /// <summary>Removes all persisted seat records belonging to <paramref name="vehicleInstanceId"/>.</summary>
        public int RemoveVehicle(uint vehicleInstanceId)
        {
            if (vehicleInstanceId == 0 || records.Count == 0)
            {
                return 0;
            }

            List<VehicleSeatKey> toRemove = null;
            foreach (var pair in records)
            {
                if (pair.Key.VehicleInstanceId == vehicleInstanceId)
                {
                    if (toRemove == null)
                    {
                        toRemove = new List<VehicleSeatKey>();
                    }

                    toRemove.Add(pair.Key);
                }
            }

            if (toRemove == null)
            {
                return 0;
            }

            for (var i = 0; i < toRemove.Count; i++)
            {
                records.Remove(toRemove[i]);
            }

            IsDirty = true;
            return toRemove.Count;
        }

        /// <summary>
        /// Removes all persisted seat records whose <c>VehicleInstanceId</c> is no longer present
        /// in <paramref name="activeVehicleInstanceIds"/>.
        /// </summary>
        public int PruneMissingVehicles(IReadOnlyCollection<uint> activeVehicleInstanceIds)
        {
            if (activeVehicleInstanceIds == null || records.Count == 0)
            {
                return 0;
            }

            var activeSet = activeVehicleInstanceIds as HashSet<uint> ?? new HashSet<uint>(activeVehicleInstanceIds);
            List<VehicleSeatKey> toRemove = null;

            foreach (var pair in records)
            {
                if (!activeSet.Contains(pair.Key.VehicleInstanceId))
                {
                    if (toRemove == null)
                    {
                        toRemove = new List<VehicleSeatKey>();
                    }

                    toRemove.Add(pair.Key);
                }
            }

            if (toRemove == null)
            {
                return 0;
            }

            for (var i = 0; i < toRemove.Count; i++)
            {
                records.Remove(toRemove[i]);
            }

            IsDirty = true;
            return toRemove.Count;
        }

        /// <summary>Serializes all current records to pretty-printed JSON.</summary>
        public string Serialize()
        {
            var root = new JsonObject();
            root.Set("schemaVersion", JsonValue.FromInteger(CurrentSchemaVersion));

            var orderedKeys = new List<VehicleSeatKey>(records.Keys);
            orderedKeys.Sort((a, b) =>
            {
                var cmp = a.VehicleInstanceId.CompareTo(b.VehicleInstanceId);
                return cmp != 0 ? cmp : a.SeatIndex.CompareTo(b.SeatIndex);
            });

            var seatsArray = new JsonArray();
            for (var i = 0; i < orderedKeys.Count; i++)
            {
                var key = orderedKeys[i];
                var record = records[key];
                if (record.ActiveSlotIndex == 0 && record.SecondarySlots.Count == 0)
                {
                    continue;
                }

                var seatObj = new JsonObject();
                seatObj.Set("vehicleInstanceId", JsonValue.FromInteger(key.VehicleInstanceId));
                seatObj.Set("seatIndex", JsonValue.FromInteger(key.SeatIndex));
                seatObj.Set("profileId", JsonValue.FromString(record.ProfileId ?? string.Empty));
                seatObj.Set("activeSlotIndex", JsonValue.FromInteger(record.ActiveSlotIndex));
                seatObj.Set("activeSlotKey", JsonValue.FromString(record.ActiveSlotKey ?? string.Empty));
                seatObj.Set("activeItemId", JsonValue.FromInteger(record.ActiveItemId));

                var slotsObj = new JsonObject();
                var slotKeys = new List<string>(record.SecondarySlots.Keys);
                slotKeys.Sort(StringComparer.OrdinalIgnoreCase);
                for (var j = 0; j < slotKeys.Count; j++)
                {
                    var slotKey = slotKeys[j];
                    var bytes = record.SecondarySlots[slotKey];
                    if (bytes != null && bytes.Length >= 18)
                    {
                        slotsObj.Set(slotKey, JsonValue.FromString(Convert.ToBase64String(bytes)));
                    }
                }

                seatObj.Set("secondarySlots", JsonValue.FromObject(slotsObj));
                seatsArray.Add(JsonValue.FromObject(seatObj));
            }

            root.Set("seats", JsonValue.FromArray(seatsArray));
            return MinimalJson.Serialize(JsonValue.FromObject(root), indented: true);
        }

        internal static byte[] CloneBytes(byte[] source)
        {
            if (source == null)
            {
                return null;
            }

            var copy = new byte[source.Length];
            Buffer.BlockCopy(source, 0, copy, 0, source.Length);
            return copy;
        }

        internal static bool BytesEqual(byte[] left, byte[] right)
        {
            if (ReferenceEquals(left, right))
            {
                return true;
            }

            if (left == null || right == null || left.Length != right.Length)
            {
                return false;
            }

            for (var i = 0; i < left.Length; i++)
            {
                if (left[i] != right[i])
                {
                    return false;
                }
            }

            return true;
        }

        private sealed class SeatStateRecord
        {
            public SeatStateRecord(
                string profileId,
                int activeSlotIndex,
                string activeSlotKey,
                ushort activeItemId,
                int loadedSchemaVersion,
                Dictionary<string, byte[]> secondarySlots)
            {
                ProfileId = profileId ?? string.Empty;
                ActiveSlotIndex = activeSlotIndex;
                ActiveSlotKey = activeSlotKey ?? string.Empty;
                ActiveItemId = activeItemId;
                LoadedSchemaVersion = loadedSchemaVersion > 0 ? loadedSchemaVersion : CurrentSchemaVersion;
                SecondarySlots = secondarySlots ?? new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            }

            public string ProfileId { get; set; }

            public int ActiveSlotIndex { get; set; }

            public string ActiveSlotKey { get; set; }

            public ushort ActiveItemId { get; set; }

            public int LoadedSchemaVersion { get; set; }

            public Dictionary<string, byte[]> SecondarySlots { get; }
        }
    }

    /// <summary>
    /// Immutable read-only snapshot of a single vehicle seat's persisted multi-weapon state
    /// used for cross-plugin state export and import.
    /// </summary>
    public sealed class VehicleSeatStateSnapshot
    {
        /// <summary>Creates a new seat state snapshot.</summary>
        public VehicleSeatStateSnapshot(
            byte seatIndex,
            string profileId,
            int activeSlotIndex,
            IReadOnlyDictionary<string, byte[]> secondarySlots)
            : this(seatIndex, profileId, activeSlotIndex, secondarySlots, string.Empty, 0)
        {
        }

        /// <summary>Creates a new seat state snapshot carrying stable slot identity (<c>activeSlotKey</c> / <c>activeItemId</c>).</summary>
        public VehicleSeatStateSnapshot(
            byte seatIndex,
            string profileId,
            int activeSlotIndex,
            IReadOnlyDictionary<string, byte[]> secondarySlots,
            string activeSlotKey,
            ushort activeItemId)
        {
            SeatIndex = seatIndex;
            ProfileId = profileId?.Trim() ?? string.Empty;
            ActiveSlotIndex = Math.Max(0, activeSlotIndex);
            ActiveSlotKey = activeSlotKey?.Trim() ?? string.Empty;
            ActiveItemId = activeItemId;
            SecondarySlots = secondarySlots ?? new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>Zero-based vehicle seat index owning this turret state.</summary>
        public byte SeatIndex { get; }

        /// <summary>Profile identifier that produced this seat state.</summary>
        public string ProfileId { get; }

        /// <summary>Active weapon slot index (<c>0</c> = stock turret, <c>1..N</c> = secondary slot).</summary>
        public int ActiveSlotIndex { get; }

        /// <summary>Stable weapon slot key corresponding to <see cref="ActiveSlotIndex"/> (empty for legacy v1 records).</summary>
        public string ActiveSlotKey { get; }

        /// <summary>Resolved Unturned weapon item ID for <see cref="ActiveSlotIndex"/> (0 for legacy v1 records).</summary>
        public ushort ActiveItemId { get; }

        /// <summary>Defensive copies of saved secondary weapon slot states keyed by <c>slotKey</c>.</summary>
        public IReadOnlyDictionary<string, byte[]> SecondarySlots { get; }
    }
}
