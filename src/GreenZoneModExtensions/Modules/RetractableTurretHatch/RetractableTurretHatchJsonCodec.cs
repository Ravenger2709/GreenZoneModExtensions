using System;
using System.Collections.Generic;
using GreenZone.ModExtensions.Contracts;
using GreenZone.ModExtensions.Core;

namespace GreenZone.ModExtensions.Modules.RetractableTurretHatch
{
    /// <summary>
    /// Reflection-free JSON serializer and deserializer for <see cref="RetractableTurretHatchConfig"/>
    /// built on top of <see cref="MinimalJson"/>.
    /// </summary>
    public static class RetractableTurretHatchJsonCodec
    {
        /// <summary>Serializes <paramref name="config"/> into deterministic pretty-printed UTF-8 JSON.</summary>
        public static string Serialize(RetractableTurretHatchConfig config)
        {
            if (config == null)
            {
                throw new ArgumentNullException(nameof(config));
            }

            var root = new JsonObject();
            root.Set(
                "schemaVersion",
                JsonValue.FromInteger(config.SchemaVersion > 0
                    ? config.SchemaVersion
                    : RetractableTurretHatchConfig.CurrentSchemaVersion));
            root.Set(
                "reconcileIntervalSeconds",
                JsonValue.FromDouble(config.ReconcileIntervalSeconds > 0f
                    ? config.ReconcileIntervalSeconds
                    : RetractableTurretHatchConfig.DefaultReconcileIntervalSeconds));
            root.Set("blockedEntryMessage", JsonValue.FromString(config.BlockedEntryMessage ?? string.Empty));
            root.Set("cabinFullReopenMessage", JsonValue.FromString(config.CabinFullReopenMessage ?? string.Empty));
            root.Set("gunnerRelocatedMessage", JsonValue.FromString(config.GunnerRelocatedMessage ?? string.Empty));
            root.Set("gunnerEjectedMessage", JsonValue.FromString(config.GunnerEjectedMessage ?? string.Empty));

            var rulesArray = new JsonArray();
            if (config.Rules != null)
            {
                for (var i = 0; i < config.Rules.Count; i++)
                {
                    var rule = config.Rules[i];
                    if (rule == null)
                    {
                        continue;
                    }

                    var ruleObj = new JsonObject();
                    ruleObj.Set("ruleId", JsonValue.FromString(rule.RuleId ?? string.Empty));
                    ruleObj.Set("enabled", JsonValue.FromBoolean(rule.Enabled));
                    ruleObj.Set("vehicleId", JsonValue.FromInteger(rule.VehicleId));
                    ruleObj.Set("vehicleGuid", JsonValue.FromString(rule.VehicleGuid ?? string.Empty));
                    ruleObj.Set("gunnerSeatIndex", JsonValue.FromInteger(rule.GunnerSeatIndex));

                    var fallbackArray = new JsonArray();
                    if (rule.FallbackCabinSeatIndices != null)
                    {
                        for (var j = 0; j < rule.FallbackCabinSeatIndices.Count; j++)
                        {
                            fallbackArray.Add(JsonValue.FromInteger(rule.FallbackCabinSeatIndices[j]));
                        }
                    }

                    ruleObj.Set("fallbackCabinSeatIndices", JsonValue.FromArray(fallbackArray));
                    ruleObj.Set("requireRoofOpenForGunner", JsonValue.FromBoolean(rule.RequireRoofOpenForGunner));
                    ruleObj.Set("autoSwapGunnerOnClose", JsonValue.FromBoolean(rule.AutoSwapGunnerOnClose));
                    ruleObj.Set("reopenIfCabinFull", JsonValue.FromBoolean(rule.ReopenIfCabinFull));
                    rulesArray.Add(JsonValue.FromObject(ruleObj));
                }
            }

            root.Set("rules", JsonValue.FromArray(rulesArray));
            return MinimalJson.Serialize(JsonValue.FromObject(root), indented: true);
        }

        /// <summary>Parses and validates a JSON configuration document.</summary>
        public static RetractableTurretHatchConfig Deserialize(
            string json,
            IModExtensionsHost host = null,
            string moduleId = "retractable-turret-hatch")
        {
            var rootVal = MinimalJson.Parse(json);
            var rootObj = rootVal.AsObject();
            if (rootObj == null)
            {
                throw new FormatException("Configuration root must be a JSON object.");
            }

            var config = new RetractableTurretHatchConfig
            {
                SchemaVersion = RetractableTurretHatchConfig.CurrentSchemaVersion,
                ReconcileIntervalSeconds = RetractableTurretHatchConfig.DefaultReconcileIntervalSeconds,
                BlockedEntryMessage = RetractableTurretHatchConfig.DefaultBlockedEntryMessage,
                CabinFullReopenMessage = RetractableTurretHatchConfig.DefaultCabinFullReopenMessage,
                GunnerRelocatedMessage = RetractableTurretHatchConfig.DefaultGunnerRelocatedMessage,
                GunnerEjectedMessage = RetractableTurretHatchConfig.DefaultGunnerEjectedMessage,
                Rules = new List<RetractableTurretHatchRule>()
            };

            if (rootObj.TryGetValue("schemaVersion", out var schemaVal) &&
                schemaVal.TryGetInt32(out var schemaVer) &&
                schemaVer > 0)
            {
                config.SchemaVersion = schemaVer;
            }

            if (rootObj.TryGetValue("reconcileIntervalSeconds", out var intervalVal) &&
                intervalVal.TryGetDouble(out var intervalSec))
            {
                config.ReconcileIntervalSeconds = ClampFloat(
                    intervalSec,
                    0.05f,
                    10.0f,
                    RetractableTurretHatchConfig.DefaultReconcileIntervalSeconds);
            }

            config.BlockedEntryMessage = ReadOptionalMessage(
                rootObj,
                "blockedEntryMessage",
                RetractableTurretHatchConfig.DefaultBlockedEntryMessage);
            config.CabinFullReopenMessage = ReadOptionalMessage(
                rootObj,
                "cabinFullReopenMessage",
                RetractableTurretHatchConfig.DefaultCabinFullReopenMessage);
            config.GunnerRelocatedMessage = ReadOptionalMessage(
                rootObj,
                "gunnerRelocatedMessage",
                RetractableTurretHatchConfig.DefaultGunnerRelocatedMessage);
            config.GunnerEjectedMessage = ReadOptionalMessage(
                rootObj,
                "gunnerEjectedMessage",
                RetractableTurretHatchConfig.DefaultGunnerEjectedMessage);

            if (!rootObj.TryGetValue("rules", out var rulesVal) || rulesVal.Kind == JsonValueKind.Null)
            {
                return config;
            }

            var rulesArr = rulesVal.AsArray();
            if (rulesArr == null)
            {
                throw new FormatException("'rules' property must be a JSON array.");
            }

            var seenRuleIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < rulesArr.Count; i++)
            {
                var ruleObj = rulesArr[i].AsObject();
                if (ruleObj == null)
                {
                    host?.LogWarning(moduleId, $"Skipping rule entry #{i}: expected JSON object.");
                    continue;
                }

                var rule = ParseRule(ruleObj, i, host, moduleId);
                if (rule == null)
                {
                    continue;
                }

                if (!seenRuleIds.Add(rule.RuleId))
                {
                    host?.LogWarning(moduleId, $"Skipping duplicate ruleId '{rule.RuleId}'.");
                    continue;
                }

                config.Rules.Add(rule);
            }

            return config;
        }

        private static RetractableTurretHatchRule ParseRule(
            JsonObject obj,
            int index,
            IModExtensionsHost host,
            string moduleId)
        {
            var ruleId = ReadTrimmedString(obj, "ruleId");
            if (string.IsNullOrWhiteSpace(ruleId))
            {
                ruleId = $"rule_{index}";
            }

            var enabled = ReadBoolean(obj, "enabled", fallback: true);

            ushort vehicleId = 0;
            if (obj.TryGetValue("vehicleId", out var vehicleIdVal) && vehicleIdVal.Kind != JsonValueKind.Null)
            {
                if (!vehicleIdVal.TryGetUInt16(out vehicleId))
                {
                    host?.LogWarning(moduleId, $"Skipping rule '{ruleId}': invalid 'vehicleId'.");
                    return null;
                }
            }

            var vehicleGuid = ReadTrimmedString(obj, "vehicleGuid");
            if (!string.IsNullOrEmpty(vehicleGuid) && !Guid.TryParse(vehicleGuid, out _))
            {
                host?.LogWarning(
                    moduleId,
                    $"Rule '{ruleId}' has malformed 'vehicleGuid' ('{vehicleGuid}'); falling back to vehicleId {vehicleId}.");
                vehicleGuid = string.Empty;
            }

            if (vehicleId == 0 && string.IsNullOrEmpty(vehicleGuid))
            {
                host?.LogWarning(
                    moduleId,
                    $"Skipping rule '{ruleId}': either 'vehicleId' or 'vehicleGuid' must be specified.");
                return null;
            }

            if (!obj.TryGetValue("gunnerSeatIndex", out var gunnerSeatVal) || !gunnerSeatVal.TryGetByte(out var gunnerSeatIndex))
            {
                host?.LogWarning(moduleId, $"Skipping rule '{ruleId}': valid 'gunnerSeatIndex' (0..255) is required.");
                return null;
            }

            var fallbackSeats = new List<byte>();
            var seenFallbackSeats = new HashSet<byte>();
            if (obj.TryGetValue("fallbackCabinSeatIndices", out var fallbackVal) && fallbackVal.Kind != JsonValueKind.Null)
            {
                var fallbackArr = fallbackVal.AsArray();
                if (fallbackArr == null)
                {
                    host?.LogWarning(
                        moduleId,
                        $"Rule '{ruleId}' has non-array 'fallbackCabinSeatIndices'; ignoring fallback list.");
                }
                else
                {
                    for (var j = 0; j < fallbackArr.Count; j++)
                    {
                        if (!fallbackArr[j].TryGetByte(out var seat))
                        {
                            host?.LogWarning(
                                moduleId,
                                $"Rule '{ruleId}' fallbackCabinSeatIndices[{j}] is not a valid byte seat index; skipping.");
                            continue;
                        }

                        if (seat == gunnerSeatIndex)
                        {
                            host?.LogWarning(
                                moduleId,
                                $"Rule '{ruleId}' fallbackCabinSeatIndices contains gunnerSeatIndex ({gunnerSeatIndex}); skipping.");
                            continue;
                        }

                        if (seenFallbackSeats.Add(seat))
                        {
                            fallbackSeats.Add(seat);
                        }
                    }
                }
            }

            var requireRoofOpen = ReadBoolean(obj, "requireRoofOpenForGunner", fallback: true);
            var autoSwapOnClose = ReadBoolean(obj, "autoSwapGunnerOnClose", fallback: true);
            var reopenIfCabinFull = ReadBoolean(obj, "reopenIfCabinFull", fallback: true);

            return new RetractableTurretHatchRule
            {
                RuleId = ruleId,
                Enabled = enabled,
                VehicleId = vehicleId,
                VehicleGuid = vehicleGuid,
                GunnerSeatIndex = gunnerSeatIndex,
                FallbackCabinSeatIndices = fallbackSeats,
                RequireRoofOpenForGunner = requireRoofOpen,
                AutoSwapGunnerOnClose = autoSwapOnClose,
                ReopenIfCabinFull = reopenIfCabinFull
            };
        }

        private static bool ReadBoolean(JsonObject obj, string key, bool fallback)
        {
            if (obj.TryGetValue(key, out var val) && val.TryGetBoolean(out var parsed))
            {
                return parsed;
            }

            return fallback;
        }

        private static string ReadTrimmedString(JsonObject obj, string key)
        {
            if (obj.TryGetValue(key, out var val) && val.Kind == JsonValueKind.String)
            {
                return val.AsString()?.Trim() ?? string.Empty;
            }

            return string.Empty;
        }

        private static string ReadOptionalMessage(JsonObject obj, string key, string fallback)
        {
            if (obj.TryGetValue(key, out var val))
            {
                if (val.Kind == JsonValueKind.String)
                {
                    return val.AsString() ?? string.Empty;
                }

                if (val.Kind == JsonValueKind.Null)
                {
                    return string.Empty;
                }
            }

            return fallback;
        }

        private static float ClampFloat(double value, float min, float max, float fallback)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
            {
                return fallback;
            }

            if (value < min)
            {
                return min;
            }

            if (value > max)
            {
                return max;
            }

            return (float)value;
        }
    }
}
