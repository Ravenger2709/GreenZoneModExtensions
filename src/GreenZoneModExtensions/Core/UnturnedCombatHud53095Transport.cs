using System.Collections.Generic;
using SDG.Unturned;
using Steamworks;

namespace GreenZone.ModExtensions.Core
{
    /// <summary>
    /// Unturned U3-SDK transport implementation for <see cref="CombatHud53095Manager"/>,
    /// exposing a single plugin-wide shared <c>53095</c> HUD manager instance so GuidedOrdnance
    /// and MortarArtillery share ONE effect key, ONE cache, and ref-counted teardown.
    /// </summary>
    public sealed class UnturnedCombatHud53095Transport : ICombatHud53095Transport
    {
        private readonly Dictionary<ushort, EffectAsset> effectCache = new Dictionary<ushort, EffectAsset>();

        public static CombatHud53095Manager Shared { get; } =
            new CombatHud53095Manager(new UnturnedCombatHud53095Transport());

        public bool SendEffect(ulong playerId, ushort effectId, short effectKey)
        {
            if (!TryResolveSteamPlayer(playerId, out var sp))
            {
                return false;
            }

            var asset = ResolveEffectAsset(effectId);
            if (asset == null)
            {
                return false;
            }

            EffectManager.SendUIEffect(asset, effectKey, sp.transportConnection, reliable: true);
            return true;
        }

        public void ClearEffect(ulong playerId, ushort effectId)
        {
            if (!TryResolveSteamPlayer(playerId, out var sp))
            {
                return;
            }

            var asset = ResolveEffectAsset(effectId);
            if (asset != null)
            {
                EffectManager.ClearEffectByGuid(asset.GUID, sp.transportConnection);
            }
        }

        public void SetVisibility(ulong playerId, short effectKey, string childName, bool visible, bool reliable)
        {
            if (!TryResolveSteamPlayer(playerId, out var sp))
            {
                return;
            }

            EffectManager.sendUIEffectVisibility(effectKey, sp.transportConnection, reliable, childName, visible);
        }

        public void SetText(ulong playerId, short effectKey, string childName, string text, bool reliable)
        {
            if (!TryResolveSteamPlayer(playerId, out var sp))
            {
                return;
            }

            EffectManager.sendUIEffectText(effectKey, sp.transportConnection, reliable, childName, text ?? string.Empty);
        }

        private EffectAsset ResolveEffectAsset(ushort effectId)
        {
            if (effectId == 0)
            {
                return null;
            }

            if (effectCache.TryGetValue(effectId, out var cached) && cached != null)
            {
                return cached;
            }

            var found = Assets.find(EAssetType.EFFECT, effectId) as EffectAsset;
            if (found != null)
            {
                effectCache[effectId] = found;
            }

            return found;
        }

        private static bool TryResolveSteamPlayer(ulong steamId, out SteamPlayer steamPlayer)
        {
            steamPlayer = null;
            if (steamId == 0UL)
            {
                return false;
            }

            var sp = PlayerTool.getSteamPlayer(new CSteamID(steamId));
            if (sp == null || sp.player == null || sp.transportConnection == null || SyntheticPlayerGuard.ShouldExclude(sp))
            {
                return false;
            }

            steamPlayer = sp;
            return true;
        }
    }
}
