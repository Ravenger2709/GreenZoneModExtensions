using System;
using System.Collections.Generic;

namespace GreenZone.ModExtensions.Core
{
    /// <summary>
    /// Low-level UI transport abstraction for the shared <c>53095</c> combat HUD prefab
    /// (zero Unity dependency so <see cref="CombatHud53095Manager"/> is 100% unit-testable).
    /// </summary>
    public interface ICombatHud53095Transport
    {
        /// <summary>Instantiates the shared <c>53095</c> UI effect for <paramref name="playerId"/>. Returns <see langword="true"/> only when sent.</summary>
        bool SendEffect(ulong playerId, ushort effectId, short effectKey);

        /// <summary>Tears down the shared <c>53095</c> UI effect for <paramref name="playerId"/> via <c>ClearEffectByGuid</c>.</summary>
        void ClearEffect(ulong playerId, ushort effectId);

        /// <summary>Updates child element visibility on the active <c>53095</c> UI instance.</summary>
        void SetVisibility(ulong playerId, short effectKey, string childName, bool visible, bool reliable);

        /// <summary>Updates child text element on the active <c>53095</c> UI instance.</summary>
        void SetText(ulong playerId, short effectKey, string childName, string text, bool reliable);
    }

    /// <summary>
    /// Single unified per-player owner for the shared <c>53095</c> (<c>GreenZone_TargetingHUD</c>) UI effect,
    /// coordinating all three consumers (<c>GuidedTargeting</c>, <c>GuidedLrf</c>, <c>Mortar</c>) under ONE effect key
    /// and ONE element cache so no consumer can ever tear down another consumer's active HUD via <c>ClearEffectByGuid</c>.
    /// </summary>
    public sealed class CombatHud53095Manager
    {
        public const ushort DefaultHudEffectId = 53095;
        public const short DefaultSharedEffectKey = 24810;

        private readonly ICombatHud53095Transport transport;
        private readonly Dictionary<ulong, PlayerHudState> states = new Dictionary<ulong, PlayerHudState>();

        public CombatHud53095Manager(
            ICombatHud53095Transport transport,
            ushort effectId = DefaultHudEffectId,
            short sharedEffectKey = DefaultSharedEffectKey)
        {
            this.transport = transport ?? throw new ArgumentNullException(nameof(transport));
            EffectId = effectId != 0 ? effectId : DefaultHudEffectId;
            SharedEffectKey = sharedEffectKey;
        }

        public ushort EffectId { get; }
        public short SharedEffectKey { get; }

        public bool IsEffectOpenForPlayer(ulong playerId) =>
            states.TryGetValue(playerId, out var s) && s.IsEffectOpen;

        public bool HasActiveConsumers(ulong playerId) =>
            states.TryGetValue(playerId, out var s) && s.HasAnyActiveConsumer;

        /// <summary>Updates guided targeting HUD elements (brackets, sector, status pill / red LOCK · SHOOT, target label).</summary>
        public bool UpdateGuidedTargeting(
            ulong playerId,
            int bracketStageIndex,
            int sectorCol,
            int sectorRow,
            bool isLocked,
            string statusText,
            string targetName)
        {
            if (playerId == 0UL || !TryEnsureEffectOpen(playerId, out var state))
            {
                return false;
            }

            state.GuidedTargetingActive = true;

            if (state.LastStage != bracketStageIndex)
            {
                if (state.LastStage >= 0)
                {
                    transport.SetVisibility(playerId, SharedEffectKey, $"Bracket_Stage_{state.LastStage}", false, reliable: true);
                }

                if (bracketStageIndex >= 0)
                {
                    transport.SetVisibility(playerId, SharedEffectKey, $"Bracket_Stage_{bracketStageIndex}", true, reliable: true);
                }

                state.LastStage = bracketStageIndex;
            }

            if (state.LastCol != sectorCol || state.LastRow != sectorRow)
            {
                if (state.LastCol >= 0 && state.LastRow >= 0)
                {
                    transport.SetVisibility(playerId, SharedEffectKey, $"Sector_{state.LastCol}_{state.LastRow}", false, reliable: true);
                }

                if (sectorCol >= 0 && sectorRow >= 0)
                {
                    transport.SetVisibility(playerId, SharedEffectKey, $"Sector_{sectorCol}_{sectorRow}", true, reliable: true);
                }

                state.LastCol = sectorCol;
                state.LastRow = sectorRow;
            }

            if (state.LastLocked != isLocked)
            {
                transport.SetVisibility(playerId, SharedEffectKey, "LockedIndicator", isLocked, reliable: true);
                state.LastLocked = isLocked;
            }

            var safeStatus = isLocked ? string.Empty : (statusText ?? string.Empty);
            var showStatusPill = !isLocked && !string.IsNullOrEmpty(safeStatus);
            if (state.LastStatusPillVisible != showStatusPill)
            {
                transport.SetVisibility(playerId, SharedEffectKey, "StatusPill", showStatusPill, reliable: true);
                state.LastStatusPillVisible = showStatusPill;
            }

            if (!string.Equals(state.LastStatus, safeStatus, StringComparison.Ordinal))
            {
                transport.SetText(playerId, SharedEffectKey, "StatusLabel", safeStatus, reliable: true);
                state.LastStatus = safeStatus;
            }

            var safeTarget = targetName ?? string.Empty;
            if (!string.Equals(state.LastTargetName, safeTarget, StringComparison.Ordinal))
            {
                transport.SetText(playerId, SharedEffectKey, "TargetLabel", safeTarget, reliable: true);
                state.LastTargetName = safeTarget;
            }

            return true;
        }

        /// <summary>Releases the <c>GuidedTargeting</c> consumer; tears down <c>53095</c> ONLY when no other consumer remains active.</summary>
        public void ReleaseGuidedTargeting(ulong playerId)
        {
            if (!states.TryGetValue(playerId, out var state))
            {
                return;
            }

            state.GuidedTargetingActive = false;
            if (!state.HasAnyActiveConsumer)
            {
                TeardownEffect(playerId);
                return;
            }

            HideGuidedTargetingElements(playerId, state);
        }

        /// <summary>Updates the unified bottom-center Laser Rangefinder panel (<c>LrfRangePanel</c> / <c>LrfRangeText</c>).</summary>
        public bool UpdateGuidedLrf(ulong playerId, string lrfText)
        {
            if (playerId == 0UL || !TryEnsureEffectOpen(playerId, out var state))
            {
                return false;
            }

            state.GuidedLrfActive = true;

            if (!state.LastLrfVisible)
            {
                transport.SetVisibility(playerId, SharedEffectKey, "LrfRangePanel", true, reliable: true);
                state.LastLrfVisible = true;
            }

            var safeText = lrfText ?? string.Empty;
            if (!string.Equals(state.LastLrfText, safeText, StringComparison.Ordinal))
            {
                transport.SetText(playerId, SharedEffectKey, "LrfRangeText", safeText, reliable: true);
                state.LastLrfText = safeText;
            }

            return true;
        }

        /// <summary>Releases the <c>GuidedLrf</c> consumer; tears down <c>53095</c> ONLY when no other consumer remains active.</summary>
        public void ReleaseGuidedLrf(ulong playerId)
        {
            if (!states.TryGetValue(playerId, out var state))
            {
                return;
            }

            state.GuidedLrfActive = false;
            if (!state.HasAnyActiveConsumer)
            {
                TeardownEffect(playerId);
                return;
            }

            if (state.LastLrfVisible)
            {
                transport.SetVisibility(playerId, SharedEffectKey, "LrfRangePanel", false, reliable: true);
                state.LastLrfVisible = false;
            }

            if (!string.IsNullOrEmpty(state.LastLrfText))
            {
                transport.SetText(playerId, SharedEffectKey, "LrfRangeText", string.Empty, reliable: true);
                state.LastLrfText = string.Empty;
            }
        }

        /// <summary>Updates the compact right-side mortar telemetry panel (<c>MortarRightPanel</c>) without disturbing active Guided/LRF state.</summary>
        public bool UpdateMortarHud(
            ulong playerId,
            string headerText,
            string ammoText,
            string statusText,
            string solutionText,
            string salvoText,
            string controlsText)
        {
            if (playerId == 0UL || !TryEnsureEffectOpen(playerId, out var state))
            {
                return false;
            }

            state.MortarActive = true;

            if (!state.LastMortarPanelVisible)
            {
                transport.SetVisibility(playerId, SharedEffectKey, "MortarRightPanel", true, reliable: true);
                state.LastMortarPanelVisible = true;
            }

            PushTextIfChanged(playerId, "MortarHeaderText", headerText ?? string.Empty, ref state.LastMortarHeader);
            PushTextIfChanged(playerId, "MortarAmmoText", ammoText ?? string.Empty, ref state.LastMortarAmmo);
            PushTextIfChanged(playerId, "MortarStatusText", statusText ?? string.Empty, ref state.LastMortarStatus);
            PushTextIfChanged(playerId, "MortarSolutionText", solutionText ?? string.Empty, ref state.LastMortarSolution);
            PushTextIfChanged(playerId, "MortarSalvoText", salvoText ?? string.Empty, ref state.LastMortarSalvo);
            PushTextIfChanged(playerId, "MortarControlsText", controlsText ?? string.Empty, ref state.LastMortarControls);
            return true;
        }

        /// <summary>Releases the <c>Mortar</c> consumer; if Guided/LRF is active (e.g. Seat 2 -&gt; Seat 1 CROWS), hides ONLY <c>MortarRightPanel</c>.</summary>
        public void ReleaseMortarHud(ulong playerId)
        {
            if (!states.TryGetValue(playerId, out var state))
            {
                return;
            }

            state.MortarActive = false;
            if (!state.HasAnyActiveConsumer)
            {
                TeardownEffect(playerId);
                return;
            }

            if (state.LastMortarPanelVisible)
            {
                transport.SetVisibility(playerId, SharedEffectKey, "MortarRightPanel", false, reliable: true);
                state.LastMortarPanelVisible = false;
            }

            PushTextIfChanged(playerId, "MortarHeaderText", string.Empty, ref state.LastMortarHeader);
            PushTextIfChanged(playerId, "MortarAmmoText", string.Empty, ref state.LastMortarAmmo);
            PushTextIfChanged(playerId, "MortarStatusText", string.Empty, ref state.LastMortarStatus);
            PushTextIfChanged(playerId, "MortarSolutionText", string.Empty, ref state.LastMortarSolution);
            PushTextIfChanged(playerId, "MortarSalvoText", string.Empty, ref state.LastMortarSalvo);
            PushTextIfChanged(playerId, "MortarControlsText", string.Empty, ref state.LastMortarControls);
        }

        /// <summary>Clears all consumers and tears down <c>53095</c> for a disconnected player.</summary>
        public void ClearPlayer(ulong playerId)
        {
            if (states.ContainsKey(playerId))
            {
                TeardownEffect(playerId);
            }
        }

        /// <summary>Releases all active players for a specific consumer group during module shutdown.</summary>
        public void ReleaseAllGuided()
        {
            if (states.Count == 0) return;
            var ids = new List<ulong>(states.Keys);
            for (var i = 0; i < ids.Count; i++)
            {
                ReleaseGuidedTargeting(ids[i]);
                ReleaseGuidedLrf(ids[i]);
            }
        }

        /// <summary>Releases all active players for the mortar consumer during module shutdown.</summary>
        public void ReleaseAllMortar()
        {
            if (states.Count == 0) return;
            var ids = new List<ulong>(states.Keys);
            for (var i = 0; i < ids.Count; i++)
            {
                ReleaseMortarHud(ids[i]);
            }
        }

        private bool TryEnsureEffectOpen(ulong playerId, out PlayerHudState state)
        {
            if (states.TryGetValue(playerId, out state) && state.IsEffectOpen)
            {
                return true;
            }

            if (!transport.SendEffect(playerId, EffectId, SharedEffectKey))
            {
                state = null;
                return false;
            }

            // Fresh effect instantiation starts with prefab defaults (all panels hidden, all labels empty),
            // so create a clean cache forcing full resend of every active element!
            state = new PlayerHudState { IsEffectOpen = true };
            states[playerId] = state;
            return true;
        }

        private void TeardownEffect(ulong playerId)
        {
            states.Remove(playerId);
            transport.ClearEffect(playerId, EffectId);
        }

        private void HideGuidedTargetingElements(ulong playerId, PlayerHudState state)
        {
            if (state.LastStage >= 0)
            {
                transport.SetVisibility(playerId, SharedEffectKey, $"Bracket_Stage_{state.LastStage}", false, reliable: true);
                state.LastStage = -1;
            }

            if (state.LastCol >= 0 && state.LastRow >= 0)
            {
                transport.SetVisibility(playerId, SharedEffectKey, $"Sector_{state.LastCol}_{state.LastRow}", false, reliable: true);
                state.LastCol = -1;
                state.LastRow = -1;
            }

            if (state.LastLocked)
            {
                transport.SetVisibility(playerId, SharedEffectKey, "LockedIndicator", false, reliable: true);
                state.LastLocked = false;
            }

            if (state.LastStatusPillVisible)
            {
                transport.SetVisibility(playerId, SharedEffectKey, "StatusPill", false, reliable: true);
                state.LastStatusPillVisible = false;
            }

            if (!string.IsNullOrEmpty(state.LastStatus))
            {
                transport.SetText(playerId, SharedEffectKey, "StatusLabel", string.Empty, reliable: true);
                state.LastStatus = string.Empty;
            }

            if (!string.IsNullOrEmpty(state.LastTargetName))
            {
                transport.SetText(playerId, SharedEffectKey, "TargetLabel", string.Empty, reliable: true);
                state.LastTargetName = string.Empty;
            }
        }

        private void PushTextIfChanged(ulong playerId, string childName, string value, ref string cached)
        {
            if (string.Equals(cached, value, StringComparison.Ordinal))
            {
                return;
            }

            cached = value;
            transport.SetText(playerId, SharedEffectKey, childName, value, reliable: true);
        }

        private sealed class PlayerHudState
        {
            public bool IsEffectOpen;
            public bool GuidedTargetingActive;
            public bool GuidedLrfActive;
            public bool MortarActive;

            public bool HasAnyActiveConsumer => GuidedTargetingActive || GuidedLrfActive || MortarActive;

            // Guided targeting element cache (matches prefab initial hidden/empty state)
            public int LastStage = -1;
            public int LastCol = -1;
            public int LastRow = -1;
            public bool LastLocked;
            public bool LastStatusPillVisible;
            public string LastStatus = string.Empty;
            public string LastTargetName = string.Empty;

            // LRF element cache
            public bool LastLrfVisible;
            public string LastLrfText = string.Empty;

            // Mortar right-side panel cache
            public bool LastMortarPanelVisible;
            public string LastMortarHeader;
            public string LastMortarAmmo;
            public string LastMortarStatus;
            public string LastMortarSolution;
            public string LastMortarSalvo;
            public string LastMortarControls;
        }
    }
}
