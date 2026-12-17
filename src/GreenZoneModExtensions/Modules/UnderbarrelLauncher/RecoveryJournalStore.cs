using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace GreenZone.ModExtensions.Modules.UnderbarrelLauncher
{
    /// <summary>
    /// Durable, atomic JSON journal at <c>&lt;PluginDirectory&gt;/Data/underbarrel-recovery-journal.json</c>.
    /// Entries are flushed to disk BEFORE swapping a rifle into <c>*_gl</c> so server crashes never lose
    /// player sights, magazines, or loaded 40mm grenades.
    /// </summary>
    public sealed class RecoveryJournalStore
    {
        public const string RelativeJournalPath = "Data/underbarrel-recovery-journal.json";

        private readonly string _journalPath;
        private readonly object _sync = new object();
        private readonly Dictionary<ulong, RecoveryJournalEntry> _entries = new Dictionary<ulong, RecoveryJournalEntry>();

        public RecoveryJournalStore(string pluginDirectory)
        {
            if (string.IsNullOrWhiteSpace(pluginDirectory))
            {
                throw new ArgumentException("Plugin directory is required.", nameof(pluginDirectory));
            }

            _journalPath = Path.Combine(pluginDirectory, "Data", "underbarrel-recovery-journal.json");
        }

        public string JournalPath => _journalPath;

        /// <summary>Loads any unclosed crash-recovery entries from disk into memory.</summary>
        public int LoadFromDisk(Action<string> logWarning = null)
        {
            lock (_sync)
            {
                _entries.Clear();
                if (!File.Exists(_journalPath))
                {
                    return 0;
                }

                try
                {
                    string raw = File.ReadAllText(_journalPath, Encoding.UTF8);
                    if (string.IsNullOrWhiteSpace(raw))
                    {
                        return 0;
                    }

                    Dictionary<string, object> root = UnderbarrelJsonCodec.ExpectObject(
                        UnderbarrelJsonCodec.Parse(raw),
                        "underbarrel-recovery-journal.json");

                    if (!UnderbarrelJsonCodec.TryGetCaseInsensitive(root, "entries", out object entriesRaw) || entriesRaw == null)
                    {
                        return 0;
                    }

                    List<object> list = UnderbarrelJsonCodec.ExpectArray(entriesRaw, "entries");
                    for (int i = 0; i < list.Count; i++)
                    {
                        Dictionary<string, object> obj = UnderbarrelJsonCodec.ExpectObject(list[i], $"entries[{i}]");
                        ulong steamId = UnderbarrelJsonCodec.GetUInt64(obj, "steamId", 0);
                        ushort rifleId = UnderbarrelJsonCodec.GetUInt16(obj, "rifleItemId", 0);
                        ushort launcherId = UnderbarrelJsonCodec.GetUInt16(obj, "launcherItemId", 0);
                        if (steamId == 0 || rifleId == 0 || launcherId == 0)
                        {
                            continue;
                        }

                        string stateB64 = UnderbarrelJsonCodec.GetString(obj, "savedRifleStateBase64", string.Empty);
                        byte[] stateBytes = new byte[GunAttachmentState.StateLength];
                        if (!string.IsNullOrEmpty(stateB64))
                        {
                            try
                            {
                                stateBytes = GunAttachmentState.NormalizeBytes(Convert.FromBase64String(stateB64));
                            }
                            catch (FormatException)
                            {
                                logWarning?.Invoke($"Recovery journal entry for {steamId} has malformed base64 state; using empty state.");
                            }
                        }

                        var entry = new RecoveryJournalEntry
                        {
                            SteamId = steamId,
                            RifleItemId = rifleId,
                            LauncherItemId = launcherId,
                            Page = UnderbarrelJsonCodec.GetByte(obj, "page", 0),
                            X = UnderbarrelJsonCodec.GetByte(obj, "x", 0),
                            Y = UnderbarrelJsonCodec.GetByte(obj, "y", 0),
                            Rotation = UnderbarrelJsonCodec.GetByte(obj, "rotation", 0),
                            RifleQuality = UnderbarrelJsonCodec.GetByte(obj, "rifleQuality", 100),
                            PreviousFiremode = UnderbarrelJsonCodec.GetByte(obj, "previousFiremode", GunAttachmentState.FiremodeSemi),
                            SavedRifleState = stateBytes,
                            LoadedGrenadeMagId = UnderbarrelJsonCodec.GetUInt16(obj, "loadedGrenadeMagId", 0),
                            LoadedGrenadeAmmo = UnderbarrelJsonCodec.GetByte(obj, "loadedGrenadeAmmo", 0),
                            LoadedGrenadeQuality = UnderbarrelJsonCodec.GetByte(obj, "loadedGrenadeQuality", 0),
                            CreatedAtUtc = UnderbarrelJsonCodec.GetString(obj, "createdAtUtc", string.Empty)
                        };

                        _entries[steamId] = entry;
                    }

                    return _entries.Count;
                }
                catch (Exception ex)
                {
                    logWarning?.Invoke($"Failed to parse recovery journal '{_journalPath}': {ex.Message}");
                    _entries.Clear();
                    return 0;
                }
            }
        }

        /// <summary>Gets a snapshot of a pending recovery entry for a player, if one exists.</summary>
        public bool TryGet(ulong steamId, out RecoveryJournalEntry entry)
        {
            lock (_sync)
            {
                return _entries.TryGetValue(steamId, out entry);
            }
        }

        /// <summary>Returns the current count of open journal entries.</summary>
        public int Count
        {
            get
            {
                lock (_sync)
                {
                    return _entries.Count;
                }
            }
        }

        /// <summary>Writes or updates a player's crash-recovery entry and flushes atomically to disk.</summary>
        public void UpsertAndFlush(RecoveryJournalEntry entry)
        {
            if (entry == null)
            {
                throw new ArgumentNullException(nameof(entry));
            }

            lock (_sync)
            {
                _entries[entry.SteamId] = CloneEntry(entry);
                FlushUnsafe();
            }
        }

        /// <summary>Removes a player's recovery entry and flushes atomically to disk.</summary>
        public bool RemoveAndFlush(ulong steamId)
        {
            lock (_sync)
            {
                if (!_entries.Remove(steamId))
                {
                    return false;
                }

                FlushUnsafe();
                return true;
            }
        }

        private void FlushUnsafe()
        {
            string dir = Path.GetDirectoryName(_journalPath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var orderedIds = new List<ulong>(_entries.Keys);
            orderedIds.Sort();

            var entriesOut = new List<object>(orderedIds.Count);
            for (int i = 0; i < orderedIds.Count; i++)
            {
                RecoveryJournalEntry e = _entries[orderedIds[i]];
                entriesOut.Add(new Dictionary<string, object>
                {
                    ["steamId"] = e.SteamId.ToString(CultureInfo.InvariantCulture),
                    ["rifleItemId"] = e.RifleItemId,
                    ["launcherItemId"] = e.LauncherItemId,
                    ["page"] = e.Page,
                    ["x"] = e.X,
                    ["y"] = e.Y,
                    ["rotation"] = e.Rotation,
                    ["rifleQuality"] = e.RifleQuality,
                    ["previousFiremode"] = e.PreviousFiremode,
                    ["savedRifleStateBase64"] = Convert.ToBase64String(GunAttachmentState.NormalizeBytes(e.SavedRifleState)),
                    ["loadedGrenadeMagId"] = e.LoadedGrenadeMagId,
                    ["loadedGrenadeAmmo"] = e.LoadedGrenadeAmmo,
                    ["loadedGrenadeQuality"] = e.LoadedGrenadeQuality,
                    ["createdAtUtc"] = e.CreatedAtUtc ?? string.Empty
                });
            }

            var root = new Dictionary<string, object>
            {
                ["schemaVersion"] = 1,
                ["entries"] = entriesOut
            };

            string json = UnderbarrelJsonCodec.Serialize(root);
            string tmpPath = _journalPath + ".tmp";
            File.WriteAllText(tmpPath, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            if (File.Exists(_journalPath))
            {
                File.Delete(_journalPath);
            }

            File.Move(tmpPath, _journalPath);
        }

        private static RecoveryJournalEntry CloneEntry(RecoveryJournalEntry source)
        {
            return new RecoveryJournalEntry
            {
                SteamId = source.SteamId,
                RifleItemId = source.RifleItemId,
                LauncherItemId = source.LauncherItemId,
                Page = source.Page,
                X = source.X,
                Y = source.Y,
                Rotation = source.Rotation,
                RifleQuality = source.RifleQuality,
                PreviousFiremode = source.PreviousFiremode,
                SavedRifleState = GunAttachmentState.NormalizeBytes(source.SavedRifleState),
                LoadedGrenadeMagId = source.LoadedGrenadeMagId,
                LoadedGrenadeAmmo = source.LoadedGrenadeAmmo,
                LoadedGrenadeQuality = source.LoadedGrenadeQuality,
                CreatedAtUtc = source.CreatedAtUtc ?? string.Empty
            };
        }
    }
}
