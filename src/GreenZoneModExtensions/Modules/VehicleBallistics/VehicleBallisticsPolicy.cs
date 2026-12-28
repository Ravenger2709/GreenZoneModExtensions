using System;
using System.Collections.Generic;

namespace GreenZone.ModExtensions.Modules.VehicleBallistics
{
    /// <summary>Generalized shell/ordnance classification resolved dynamically without hardcoded item IDs.</summary>
    public enum OrdnanceShellCategory
    {
        Neutral = 0,
        He = 1,
        Ap = 2,
        Sam = 3,
        Atgm = 4,
        Rpg = 5,
        Heat = 6
    }

    /// <summary>Normalized Unturned damage origin subset relevant to vehicle ballistics.</summary>
    public enum BallisticsDamageOriginKind
    {
        Other = 0,
        UseableGun = 1,
        BulletExplosion = 2,
        RocketExplosion = 3,
        GrenadeOrCharge = 4
    }

    /// <summary>Metadata snapshot captured dynamically from Unturned's equipped gun and loaded magazine when fired.</summary>
    public readonly struct FiredShotDescriptor
    {
        public FiredShotDescriptor(
            ushort gunItemId,
            string gunAssetName,
            string gunDisplayName,
            ushort magazineItemId,
            string magazineAssetName,
            string magazineDisplayName,
            bool isTurretWeapon,
            bool isMagazineExplosive,
            bool isRocketAction)
        {
            GunItemId = gunItemId;
            GunAssetName = gunAssetName ?? string.Empty;
            GunDisplayName = gunDisplayName ?? string.Empty;
            MagazineItemId = magazineItemId;
            MagazineAssetName = magazineAssetName ?? string.Empty;
            MagazineDisplayName = magazineDisplayName ?? string.Empty;
            IsTurretWeapon = isTurretWeapon;
            IsMagazineExplosive = isMagazineExplosive;
            IsRocketAction = isRocketAction;
        }

        public ushort GunItemId { get; }
        public string GunAssetName { get; }
        public string GunDisplayName { get; }
        public ushort MagazineItemId { get; }
        public string MagazineAssetName { get; }
        public string MagazineDisplayName { get; }
        public bool IsTurretWeapon { get; }
        public bool IsMagazineExplosive { get; }
        public bool IsRocketAction { get; }

        public bool HasAnyAsset => GunItemId != 0 || MagazineItemId != 0 ||
            !string.IsNullOrEmpty(GunAssetName) || !string.IsNullOrEmpty(MagazineAssetName);

        public static FiredShotDescriptor Empty => default;
    }

    /// <summary>Result of evaluating vehicle damage scaling for an incoming hit.</summary>
    public readonly struct VehicleDamageEvaluation
    {
        public VehicleDamageEvaluation(OrdnanceShellCategory category, float multiplier, ushort adjustedDamage)
        {
            Category = category;
            Multiplier = multiplier;
            AdjustedDamage = adjustedDamage;
        }

        public OrdnanceShellCategory Category { get; }
        public float Multiplier { get; }
        public ushort AdjustedDamage { get; }
    }

    /// <summary>Result of evaluating crew explosion protection for a seated passenger.</summary>
    public readonly struct CrewProtectionDecision
    {
        public CrewProtectionDecision(
            bool isProtected,
            bool shouldBlock,
            bool isLowHealthSpall,
            float damageMultiplier,
            bool suppressBleeding,
            bool inflictBleeding,
            bool suppressBrokenBones,
            bool inflictBrokenBones)
        {
            IsProtected = isProtected;
            ShouldBlock = shouldBlock;
            IsLowHealthSpall = isLowHealthSpall;
            DamageMultiplier = damageMultiplier;
            SuppressBleeding = suppressBleeding;
            InflictBleeding = inflictBleeding;
            SuppressBrokenBones = suppressBrokenBones;
            InflictBrokenBones = inflictBrokenBones;
        }

        public bool IsProtected { get; }
        public bool ShouldBlock { get; }
        public bool IsLowHealthSpall { get; }
        public float DamageMultiplier { get; }
        public bool SuppressBleeding { get; }
        public bool InflictBleeding { get; }
        public bool SuppressBrokenBones { get; }
        public bool InflictBrokenBones { get; }

        public static CrewProtectionDecision Unprotected => new CrewProtectionDecision(false, false, false, 1f, false, false, false, false);
    }

    /// <summary>
    /// Thread-local ambient scope pushed by server-authoritative weapon systems (<c>GuidedOrdnance</c>,
    /// <c>MortarArtillery</c>) around <c>DamageTool.explode</c> so server-simulated SAM/ATGM/Mortar hits
    /// carry their exact <see cref="OrdnanceShellCategory"/> with zero ID hardcoding.
    /// </summary>
    public static class OrdnanceBallisticsScopeContext
    {
        [ThreadStatic]
        private static Stack<OrdnanceShellCategory> scopeStack;

        public static bool TryGetCurrent(out OrdnanceShellCategory category)
        {
            var stack = scopeStack;
            if (stack != null && stack.Count > 0)
            {
                category = stack.Peek();
                return true;
            }

            category = OrdnanceShellCategory.Neutral;
            return false;
        }

        public static void Execute(OrdnanceShellCategory category, Action action)
        {
            if (action == null)
            {
                return;
            }

            var stack = scopeStack ??= new Stack<OrdnanceShellCategory>(4);
            stack.Push(category);
            try
            {
                action();
            }
            finally
            {
                stack.Pop();
            }
        }
    }

    /// <summary>
    /// Pure, Unity-free ballistics &amp; crew-armor protection policy.
    /// Classifies any existing or newly-added modded shell dynamically via ambient guidance scope,
    /// token/keyword matching, and turret explosive fallback — with zero hardcoded ammo IDs.
    /// </summary>
    public sealed class VehicleBallisticsPolicy
    {
        private static readonly HashSet<string> WholeTokenLongKeywords = new HashSet<string>(StringComparer.Ordinal)
        {
            "штурм", "shturm", "корнет", "конкурс", "бастион", "рефлекс",
            "kornet", "konkurs", "bastion", "refleks", "sabot"
        };

        private readonly VehicleBallisticsConfig config;
        private readonly Dictionary<ulong, RecentShotRecord> recentBulletShots = new Dictionary<ulong, RecentShotRecord>(32);
        private readonly Dictionary<ulong, RecentShotRecord> recentProjectileShots = new Dictionary<ulong, RecentShotRecord>(32);
        private readonly Dictionary<ulong, double> lastSpallInjurySeconds = new Dictionary<ulong, double>(32);

        public VehicleBallisticsPolicy(VehicleBallisticsConfig config)
        {
            this.config = config ?? VehicleBallisticsConfig.CreateDefault();
            this.config.Normalize();
        }

        public VehicleBallisticsConfig Config => config;

        public void RecordShot(ulong playerId, FiredShotDescriptor shot, double nowSeconds)
        {
            if (shot.IsRocketAction)
            {
                RecordProjectileShot(playerId, shot, nowSeconds);
            }
            else
            {
                RecordBulletShot(playerId, shot, nowSeconds);
            }
        }

        public void RecordBulletShot(ulong playerId, FiredShotDescriptor shot, double nowSeconds)
        {
            if (playerId == 0 || !shot.HasAnyAsset || config.RecentShotWindowSeconds <= 0f)
            {
                return;
            }

            recentBulletShots[playerId] = new RecentShotRecord(shot, nowSeconds + config.RecentShotWindowSeconds);
        }

        public void RecordProjectileShot(ulong playerId, FiredShotDescriptor shot, double nowSeconds)
        {
            if (playerId == 0 || !shot.HasAnyAsset || config.RecentShotWindowSeconds <= 0f)
            {
                return;
            }

            recentProjectileShots[playerId] = new RecentShotRecord(shot, nowSeconds + config.RecentShotWindowSeconds);
        }

        public void ClearPlayer(ulong playerId)
        {
            if (playerId != 0)
            {
                recentBulletShots.Remove(playerId);
                recentProjectileShots.Remove(playerId);
                lastSpallInjurySeconds.Remove(playerId);
            }
        }

        public void ClearPlayerSpallCooldown(ulong playerId)
        {
            if (playerId != 0)
            {
                lastSpallInjurySeconds.Remove(playerId);
            }
        }

        public void Reset()
        {
            recentBulletShots.Clear();
            recentProjectileShots.Clear();
            lastSpallInjurySeconds.Clear();
        }

        public void PruneExpired(double nowSeconds)
        {
            PruneShotDict(recentBulletShots, nowSeconds);
            PruneShotDict(recentProjectileShots, nowSeconds);

            var spallCd = config.CrewExplosionProtection?.SpallInjuryCooldownSeconds ?? 1.25f;
            if (lastSpallInjurySeconds.Count > 0)
            {
                List<ulong> staleSpall = null;
                foreach (var kv in lastSpallInjurySeconds)
                {
                    if (nowSeconds - kv.Value > Math.Max(10d, spallCd * 4d))
                    {
                        staleSpall ??= new List<ulong>(4);
                        staleSpall.Add(kv.Key);
                    }
                }

                if (staleSpall != null)
                {
                    for (var i = 0; i < staleSpall.Count; i++)
                    {
                        lastSpallInjurySeconds.Remove(staleSpall[i]);
                    }
                }
            }
        }

        private static void PruneShotDict(Dictionary<ulong, RecentShotRecord> dict, double nowSeconds)
        {
            if (dict.Count == 0)
            {
                return;
            }

            List<ulong> expired = null;
            foreach (var kv in dict)
            {
                if (nowSeconds > kv.Value.ExpiresAtSeconds)
                {
                    expired ??= new List<ulong>(4);
                    expired.Add(kv.Key);
                }
            }

            if (expired != null)
            {
                for (var i = 0; i < expired.Count; i++)
                {
                    dict.Remove(expired[i]);
                }
            }
        }

        public bool TryGetRecentShot(ulong playerId, double nowSeconds, out FiredShotDescriptor shot)
        {
            return TryGetRecentShot(playerId, BallisticsDamageOriginKind.Other, nowSeconds, out shot);
        }

        public bool TryGetRecentShot(
            ulong playerId,
            BallisticsDamageOriginKind origin,
            double nowSeconds,
            out FiredShotDescriptor shot)
        {
            if (playerId == 0)
            {
                shot = FiredShotDescriptor.Empty;
                return false;
            }

            if (origin == BallisticsDamageOriginKind.RocketExplosion)
            {
                return TryReadFromDict(recentProjectileShots, playerId, nowSeconds, out shot);
            }

            if (origin == BallisticsDamageOriginKind.UseableGun || origin == BallisticsDamageOriginKind.BulletExplosion)
            {
                return TryReadFromDict(recentBulletShots, playerId, nowSeconds, out shot);
            }

            return TryReadFromDict(recentBulletShots, playerId, nowSeconds, out shot) ||
                TryReadFromDict(recentProjectileShots, playerId, nowSeconds, out shot);
        }

        private static bool TryReadFromDict(
            Dictionary<ulong, RecentShotRecord> dict,
            ulong playerId,
            double nowSeconds,
            out FiredShotDescriptor shot)
        {
            if (dict.TryGetValue(playerId, out var rec))
            {
                if (nowSeconds <= rec.ExpiresAtSeconds)
                {
                    shot = rec.Shot;
                    return true;
                }

                dict.Remove(playerId);
            }

            shot = FiredShotDescriptor.Empty;
            return false;
        }

        /// <summary>
        /// Dynamically classifies a shot into <see cref="OrdnanceShellCategory"/>.
        /// Priority:
        /// 1. Ambient <see cref="OrdnanceBallisticsScopeContext"/> (GuidedOrdnance SAM/ATGM, Mortar HE);
        /// 2. Explicit admin override ID lists (empty by default);
        /// 3. Generalized keyword classification (SAM -&gt; RPG -&gt; ATGM -&gt; AP -&gt; HE, magazine checked before gun);
        /// 4. Automatic turret explosive ammo fallback (any vehicle turret explosive round -&gt; HE).
        /// </summary>
        public OrdnanceShellCategory ClassifyShot(FiredShotDescriptor shot, BallisticsDamageOriginKind origin)
        {
            if (OrdnanceBallisticsScopeContext.TryGetCurrent(out var scoped))
            {
                return scoped;
            }

            if (origin == BallisticsDamageOriginKind.Other || origin == BallisticsDamageOriginKind.GrenadeOrCharge)
            {
                return OrdnanceShellCategory.Neutral;
            }

            if (!shot.HasAnyAsset)
            {
                return OrdnanceShellCategory.Neutral;
            }

            // Optional explicit admin ID overrides (checked magazine first, then gun).
            if (TryMatchOverride(shot.MagazineItemId, out var magOverride)) return magOverride;
            if (TryMatchOverride(shot.GunItemId, out var gunOverride)) return gunOverride;

            var magText = CombineLower(shot.MagazineAssetName, shot.MagazineDisplayName);
            var gunText = CombineLower(shot.GunAssetName, shot.GunDisplayName);
            var combinedText = CombineLower(magText, gunText);

            // 1. SAM / AA missiles (both turret SAMs and handheld MANPADS).
            if (MatchesAnyKeyword(combinedText, config.SamKeywords))
            {
                return OrdnanceShellCategory.Sam;
            }

            // 2. Unguided manual-aim anti-tank RPG launchers (no penalty).
            if (MatchesAnyKeyword(combinedText, config.RpgKeywords))
            {
                return OrdnanceShellCategory.Rpg;
            }

            // 3. Guided ATGMs (no penalty; high anti-armor base damage in .dat).
            if (MatchesAnyKeyword(combinedText, config.AtgmKeywords))
            {
                return OrdnanceShellCategory.Atgm;
            }

            // 4. Armor-piercing (AP / APDS / APFSDS / APHE) — check magazine BEFORE HEAT/HE and BEFORE explosive fallback,
            //    because tank APFSDS/APHE crates may have Explosive=true for impact spark VFX.
            if (MatchesAnyKeyword(magText, config.ApKeywords))
            {
                return OrdnanceShellCategory.Ap;
            }

            // 4b. Shaped-charge anti-tank HEAT / HEAT-FS / 3BK / M830 (1.00x default — must NOT suffer HE -20% penalty).
            if (MatchesAnyKeyword(magText, config.HeatKeywords))
            {
                return OrdnanceShellCategory.Heat;
            }

            // 5. High-explosive / fragmentation / mortar / HEDP / HEP rounds (magazine or turret gun name).
            if (MatchesAnyKeyword(magText, config.HeKeywords) ||
                (shot.IsTurretWeapon && MatchesAnyKeyword(gunText, config.HeKeywords)))
            {
                return OrdnanceShellCategory.He;
            }

            // 6. Gun-level AP / HEAT match (only when magazine wasn't HE).
            if (MatchesAnyKeyword(gunText, config.ApKeywords))
            {
                return OrdnanceShellCategory.Ap;
            }

            if (MatchesAnyKeyword(gunText, config.HeatKeywords))
            {
                return OrdnanceShellCategory.Heat;
            }

            // 7. Automatic fallback for ANY existing or future modded vehicle turret explosive ammo -> HE (ОФС),
            //    excluding light/heavy machine guns (e.g. YakB-12.7 using Explosive=true strictly for dust VFX).
            if (config.AutoClassifyExplosiveTurretAmmoAsHe &&
                shot.IsTurretWeapon &&
                !MatchesAnyKeyword(combinedText, config.ExcludedAutoHeKeywords) &&
                (shot.IsMagazineExplosive ||
                 origin == BallisticsDamageOriginKind.BulletExplosion ||
                 origin == BallisticsDamageOriginKind.RocketExplosion))
            {
                return OrdnanceShellCategory.He;
            }

            return OrdnanceShellCategory.Neutral;
        }

        /// <summary>Evaluates the damage multiplier and scaled <see cref="ushort"/> damage against a target vehicle.</summary>
        public VehicleDamageEvaluation EvaluateVehicleDamage(
            ushort pendingTotalDamage,
            FiredShotDescriptor shot,
            BallisticsDamageOriginKind origin,
            string targetVehicleEngine,
            bool targetVehicleIsArmored)
        {
            if (!config.EnableOrdnanceMultipliers || pendingTotalDamage == 0)
            {
                return new VehicleDamageEvaluation(OrdnanceShellCategory.Neutral, 1f, pendingTotalDamage);
            }

            var category = ClassifyShot(shot, origin);
            var multiplier = ResolveMultiplier(category, targetVehicleEngine, targetVehicleIsArmored);
            var adjusted = ScaleDamage(pendingTotalDamage, multiplier);
            return new VehicleDamageEvaluation(category, multiplier, adjusted);
        }

        /// <summary>Evaluates whether a player seated inside a vehicle is shielded from an incoming explosion hit.</summary>
        public CrewProtectionDecision EvaluateCrewExplosionProtection(
            ushort vehicleAssetId,
            bool vehicleIsArmored,
            bool vehicleIsDestroyed,
            float vehicleHealthPercent,
            int seatIndex,
            string deathCauseName,
            double bleedingRoll = 1.0,
            double brokenBonesRoll = 1.0,
            bool vehicleHatchOpen = false,
            ulong playerId = 0,
            double nowSeconds = 0d,
            string vehicleAssetName = null,
            string vehicleDisplayName = null)
        {
            var crewCfg = config.CrewExplosionProtection;
            if (crewCfg == null || !crewCfg.Enabled || vehicleAssetId == 0 || seatIndex < 0)
            {
                return CrewProtectionDecision.Unprotected;
            }

            // Never protect crew when their own vehicle has exploded.
            if (vehicleIsDestroyed)
            {
                return CrewProtectionDecision.Unprotected;
            }

            if (string.IsNullOrWhiteSpace(deathCauseName) || !ContainsIgnoreCase(crewCfg.ProtectedDamageCauses, deathCauseName))
            {
                return CrewProtectionDecision.Unprotected;
            }

            var alwaysProtected = crewCfg.AlwaysProtectedVehicleIds != null &&
                crewCfg.AlwaysProtectedVehicleIds.Contains(vehicleAssetId);

            if (crewCfg.ExcludedVehicleIds != null && crewCfg.ExcludedVehicleIds.Contains(vehicleAssetId))
            {
                return CrewProtectionDecision.Unprotected;
            }

            if (!alwaysProtected &&
                crewCfg.ExcludedVehicleNameKeywords != null &&
                crewCfg.ExcludedVehicleNameKeywords.Count > 0)
            {
                var vehicleText = CombineLower(vehicleAssetName, vehicleDisplayName);
                if (MatchesAnyKeyword(vehicleText, crewCfg.ExcludedVehicleNameKeywords))
                {
                    return CrewProtectionDecision.Unprotected;
                }
            }

            if (seatIndex >= 0 &&
                crewCfg.ExcludedVehicleSeats != null &&
                crewCfg.ExcludedVehicleSeats.TryGetValue(vehicleAssetId, out var excludedSeats) &&
                excludedSeats.Contains(seatIndex))
            {
                return CrewProtectionDecision.Unprotected;
            }

            if (vehicleHatchOpen &&
                seatIndex >= 0 &&
                crewCfg.OpenHatchExcludedVehicleSeats != null &&
                crewCfg.OpenHatchExcludedVehicleSeats.TryGetValue(vehicleAssetId, out var openHatchSeats) &&
                openHatchSeats.Contains(seatIndex))
            {
                return CrewProtectionDecision.Unprotected;
            }

            if (!alwaysProtected && crewCfg.ProtectOnlyArmoredVehicles && !vehicleIsArmored)
            {
                return CrewProtectionDecision.Unprotected;
            }

            var isLowHpSpall = crewCfg.LowHealthSpallThresholdPercent > 0f &&
                vehicleHealthPercent < crewCfg.LowHealthSpallThresholdPercent;

            var mult = isLowHpSpall
                ? crewCfg.LowHealthCrewExplosionDamageMultiplier
                : crewCfg.CrewExplosionDamageMultiplier;
            var block = mult <= 0.0001f;

            var bleedChance = isLowHpSpall ? crewCfg.SpallBleedingChance : crewCfg.IntactArmorBleedingChance;
            var bonesChance = isLowHpSpall ? crewCfg.SpallBrokenBonesChance : crewCfg.IntactArmorBrokenBonesChance;

            // Per-player spall injury cooldown prevents rapid autocannon bursts from rolling bleeding/bones 25x/s.
            var injuryRollAllowed = true;
            if (isLowHpSpall && playerId != 0 && crewCfg.SpallInjuryCooldownSeconds > 0f)
            {
                if (lastSpallInjurySeconds.TryGetValue(playerId, out var lastSec) &&
                    (nowSeconds - lastSec) < crewCfg.SpallInjuryCooldownSeconds)
                {
                    injuryRollAllowed = false;
                }
            }

            var inflictBleed = !block && injuryRollAllowed && bleedChance > 0f && bleedingRoll < bleedChance;
            var inflictBones = !block && injuryRollAllowed && bonesChance > 0f && brokenBonesRoll < bonesChance;

            // P1-B: Record cooldown on EVERY permitted spall roll attempt (including misses) so a 25 rps
            // autocannon burst truly rolls spall bleeding/bones at most once per SpallInjuryCooldownSeconds!
            if (isLowHpSpall && !block && injuryRollAllowed && playerId != 0 &&
                crewCfg.SpallInjuryCooldownSeconds > 0f && (bleedChance > 0f || bonesChance > 0f))
            {
                lastSpallInjurySeconds[playerId] = nowSeconds;
            }

            var suppressBleed = crewCfg.BlockBleedingAndBonesWhenProtected && !inflictBleed;
            var suppressBones = crewCfg.BlockBleedingAndBonesWhenProtected && !inflictBones;

            return new CrewProtectionDecision(
                isProtected: true,
                shouldBlock: block,
                isLowHealthSpall: isLowHpSpall,
                damageMultiplier: block ? 0f : mult,
                suppressBleeding: suppressBleed,
                inflictBleeding: inflictBleed,
                suppressBrokenBones: suppressBones,
                inflictBrokenBones: inflictBones);
        }

        /// <summary>
        /// Compensates for Unturned's pre-applied <c>vehicle.asset.passengerExplosionArmor</c> in
        /// <c>Player.ApplyExplosionDamage</c> (<c>parameters.times = (1-(d/R)^2) * passengerExplosionArmor * playerExplosionArmor</c>)
        /// so low-HP spall delivers the configured <paramref name="targetMultiplier"/> (e.g. 15%) instead of
        /// truncating to 0 in <c>DamageTool.damagePlayer</c> and skipping bleeding/broken bones.
        /// Safely avoids over-amplifying direct non-explosion paths where <paramref name="times"/> exceeds
        /// <paramref name="passengerExplosionArmor"/>, bounds final damage by
        /// <c>max(1.25, rawDamage * targetMultiplier)</c>, and guarantees at least 1 HP for any real
        /// positive <paramref name="times"/> (&gt;= 1e-4) so spall injuries never silently skip.
        /// </summary>
        public static float ComputeCompensatedCrewDamage(
            float rawDamage,
            float times,
            float passengerExplosionArmor,
            float targetMultiplier)
        {
            if (rawDamage <= 0f || targetMultiplier <= 0f ||
                float.IsNaN(rawDamage) || float.IsInfinity(rawDamage) ||
                float.IsNaN(times) || float.IsInfinity(times) || times <= 0f)
            {
                return 0f;
            }

            var armorAlreadyApplied = passengerExplosionArmor > 0.001f &&
                passengerExplosionArmor < 1f &&
                times <= (passengerExplosionArmor + 0.001f);

            var effectiveMult = armorAlreadyApplied
                ? (targetMultiplier / passengerExplosionArmor)
                : targetMultiplier;

            var compensated = rawDamage * effectiveMult;

            // Hard upper cap: final damage (compensated * times) must NEVER exceed rawDamage * targetMultiplier!
            var maxFinalDamage = rawDamage * targetMultiplier;
            if (compensated * times > maxFinalDamage)
            {
                compensated = maxFinalDamage / times;
            }

            // Guarantee FloorToInt(compensated * times) >= 1 for any real positive times so injuries apply.
            if (times >= 1e-4f && (compensated * times) < 1.25f)
            {
                compensated = 1.25f / times;
            }

            return compensated;
        }

        private float ResolveMultiplier(
            OrdnanceShellCategory category,
            string targetVehicleEngine,
            bool targetVehicleIsArmored)
        {
            switch (category)
            {
                case OrdnanceShellCategory.He:
                    if (config.ApplyHePenaltyOnlyToArmoredVehicles && !targetVehicleIsArmored)
                    {
                        return 1f;
                    }
                    return config.HeVehicleDamageMultiplier;

                case OrdnanceShellCategory.Ap:
                    if (config.ApplyApBonusOnlyToArmoredVehicles && !targetVehicleIsArmored)
                    {
                        return 1f;
                    }
                    return config.ApVehicleDamageMultiplier;

                case OrdnanceShellCategory.Heat:
                    return config.HeatVehicleDamageMultiplier;

                case OrdnanceShellCategory.Sam:
                    return config.IsAircraftEngine(targetVehicleEngine)
                        ? config.SamAircraftDamageMultiplier
                        : config.SamArmorDamageMultiplier;

                case OrdnanceShellCategory.Atgm:
                    return config.AtgmVehicleDamageMultiplier;

                case OrdnanceShellCategory.Rpg:
                    return config.RpgVehicleDamageMultiplier;

                default:
                    return 1f;
            }
        }

        private bool TryMatchOverride(ushort itemId, out OrdnanceShellCategory category)
        {
            if (itemId == 0)
            {
                category = OrdnanceShellCategory.Neutral;
                return false;
            }

            if (config.OverrideNeutralItemIds.Contains(itemId)) { category = OrdnanceShellCategory.Neutral; return true; }
            if (config.OverrideSamItemIds.Contains(itemId)) { category = OrdnanceShellCategory.Sam; return true; }
            if (config.OverrideRpgItemIds.Contains(itemId)) { category = OrdnanceShellCategory.Rpg; return true; }
            if (config.OverrideAtgmItemIds.Contains(itemId)) { category = OrdnanceShellCategory.Atgm; return true; }
            if (config.OverrideApItemIds.Contains(itemId)) { category = OrdnanceShellCategory.Ap; return true; }
            if (config.OverrideHeatItemIds.Contains(itemId)) { category = OrdnanceShellCategory.Heat; return true; }
            if (config.OverrideHeItemIds.Contains(itemId)) { category = OrdnanceShellCategory.He; return true; }

            category = OrdnanceShellCategory.Neutral;
            return false;
        }

        internal static ushort ScaleDamage(ushort pendingDamage, float multiplier)
        {
            if (pendingDamage == 0 || multiplier <= 0f)
            {
                return 0;
            }

            if (Math.Abs(multiplier - 1f) < 0.0001f)
            {
                return pendingDamage;
            }

            var scaled = Math.Round((double)pendingDamage * multiplier, MidpointRounding.AwayFromZero);
            if (scaled < 1.0)
            {
                return 1;
            }

            if (scaled >= ushort.MaxValue)
            {
                return ushort.MaxValue;
            }

            return (ushort)scaled;
        }

        /// <summary>
        /// Matches keywords case-insensitively with strict token-boundary protection:
        /// - Short pure-alpha tokens (&lt;= 4 chars, e.g. <c>"ap"</c>, <c>"he"</c>, <c>"sam"</c>, <c>"heat"</c>) and
        ///   ambiguous standalone missile names (<c>"штурм"</c>, <c>"конкурс"</c>, etc.) require word boundaries on BOTH sides
        ///   so <c>"apache"</c>, <c>"helicopter"</c>, and <c>"штурмовая винтовка"</c> never false-match.
        /// - Hyphenated/numeric codes (e.g. <c>"s-5"</c>, <c>"aim-9"</c>, <c>"tow-2"</c>, <c>"m829"</c>) require a left boundary
        ///   and prohibit a trailing digit (so <c>"zis-s-53"</c> never matches <c>"s-5"</c>, while <c>"s-5k"</c>/<c>"aim-9m"</c>/<c>"m829a3"</c> match).
        /// - Longer stems/prefixes (e.g. <c>"бронебой"</c>, <c>"осколоч"</c>, <c>"3bm"</c>, <c>"hydra"</c>) require a left word boundary.
        /// </summary>
        internal static bool MatchesAnyKeyword(string lowerText, List<string> keywords)
        {
            if (string.IsNullOrEmpty(lowerText) || keywords == null || keywords.Count == 0)
            {
                return false;
            }

            for (var i = 0; i < keywords.Count; i++)
            {
                var kw = keywords[i];
                if (string.IsNullOrEmpty(kw))
                {
                    continue;
                }

                if (WholeTokenLongKeywords.Contains(kw) || (kw.Length <= 4 && IsAllLetters(kw)))
                {
                    if (ContainsWholeToken(lowerText, kw))
                    {
                        return true;
                    }
                }
                else if (ContainsSeparator(kw))
                {
                    if (ContainsBoundedCodeToken(lowerText, kw))
                    {
                        return true;
                    }
                }
                else
                {
                    if (ContainsLeftBoundedPrefix(lowerText, kw))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool IsAllLetters(string s)
        {
            for (var i = 0; i < s.Length; i++)
            {
                if (!char.IsLetter(s[i]))
                {
                    return false;
                }
            }

            return s.Length > 0;
        }

        private static bool ContainsSeparator(string s)
        {
            for (var i = 0; i < s.Length; i++)
            {
                if (!char.IsLetterOrDigit(s[i]))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool ContainsBoundedCodeToken(string text, string token)
        {
            var endsWithDigit = char.IsDigit(token[token.Length - 1]);
            var start = 0;
            while (start <= text.Length - token.Length)
            {
                var idx = text.IndexOf(token, start, StringComparison.Ordinal);
                if (idx < 0)
                {
                    return false;
                }

                var leftOk = idx == 0 || !char.IsLetterOrDigit(text[idx - 1]);
                var after = idx + token.Length;
                var rightOk = after >= text.Length ||
                    (endsWithDigit ? !char.IsDigit(text[after]) : !char.IsLetterOrDigit(text[after]));
                if (leftOk && rightOk)
                {
                    return true;
                }

                start = idx + 1;
            }

            return false;
        }

        private static bool ContainsLeftBoundedPrefix(string text, string token)
        {
            var endsWithDigit = char.IsDigit(token[token.Length - 1]);
            var start = 0;
            while (start <= text.Length - token.Length)
            {
                var idx = text.IndexOf(token, start, StringComparison.Ordinal);
                if (idx < 0)
                {
                    return false;
                }

                var leftOk = idx == 0 || !char.IsLetterOrDigit(text[idx - 1]);
                var after = idx + token.Length;
                var rightDigitOk = !endsWithDigit || after >= text.Length || !char.IsDigit(text[after]);
                if (leftOk && rightDigitOk)
                {
                    return true;
                }

                start = idx + 1;
            }

            return false;
        }

        private static bool ContainsWholeToken(string text, string token)
        {
            var start = 0;
            while (start <= text.Length - token.Length)
            {
                var idx = text.IndexOf(token, start, StringComparison.Ordinal);
                if (idx < 0)
                {
                    return false;
                }

                var leftOk = idx == 0 || !char.IsLetterOrDigit(text[idx - 1]);
                var after = idx + token.Length;
                var rightOk = after >= text.Length || !char.IsLetterOrDigit(text[after]);
                if (leftOk && rightOk)
                {
                    return true;
                }

                start = idx + 1;
            }

            return false;
        }

        private static bool ContainsIgnoreCase(List<string> list, string value)
        {
            if (list == null || string.IsNullOrWhiteSpace(value))
            {
                return false;
            }

            var trimmed = value.Trim();
            for (var i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i], trimmed, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private static string CombineLower(string a, string b)
        {
            var hasA = !string.IsNullOrWhiteSpace(a);
            var hasB = !string.IsNullOrWhiteSpace(b);
            if (!hasA && !hasB) return string.Empty;
            if (!hasA) return b.Trim().ToLowerInvariant();
            if (!hasB) return a.Trim().ToLowerInvariant();
            return (a.Trim() + " " + b.Trim()).ToLowerInvariant();
        }

        private readonly struct RecentShotRecord
        {
            public RecentShotRecord(FiredShotDescriptor shot, double expiresAtSeconds)
            {
                Shot = shot;
                ExpiresAtSeconds = expiresAtSeconds;
            }

            public FiredShotDescriptor Shot { get; }
            public double ExpiresAtSeconds { get; }
        }
    }
}
