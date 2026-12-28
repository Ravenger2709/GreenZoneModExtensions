using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using GreenZone.ModExtensions.Core;

namespace GreenZone.ModExtensions.Tests
{
    internal static class CombatHud53095Tests
    {
        private const ulong PlayerA = 76561198000090001UL;

        public static void RunAll()
        {
            TestAstraA1_Shared53095OwnershipMortarToLrfNeverTearsDownActiveHud();
            TestAstraA1_FailedSendEffectDoesNotPoisonCacheAndReopenResendsAllElements();
            TestAstraA10_CommandGzKeyHidesDisabledMortarShiftAndHasZeroTabletText();
        }

        private static void TestAstraA1_Shared53095OwnershipMortarToLrfNeverTearsDownActiveHud()
        {
            var transport = new FakeCombatHud53095Transport();
            var mgr = new CombatHud53095Manager(transport);

            // 1. Player sits in Stryker M1129 Seat 2 (Mortar): opens shared 53095 ONCE with key 24810.
            AssertEx.Require(
                mgr.UpdateMortarHud(PlayerA, "МИНОМЁТ M121", "БК: 16/16", "ЦЕЛЬ В ЗОНЕ", "540м", "ЗАЛП", "[ЛКМ]"),
                "Mortar UpdateMortarHud succeeds");
            AssertEx.Equal(1, transport.SendEffectCalls.Count, "53095 instantiated exactly once");
            AssertEx.Equal(CombatHud53095Manager.DefaultSharedEffectKey, transport.SendEffectCalls[0].EffectKey, "Uses single shared effect key");
            AssertEx.Equal(0, transport.ClearEffectCalls.Count, "No ClearEffect yet");
            AssertEx.Require(mgr.IsEffectOpenForPlayer(PlayerA), "Effect open for PlayerA");

            // 2. Player switches to Seat 1 CROWS (.50cal M2HB LRF) BEFORE delayed Mortar cleanup fires!
            AssertEx.Require(mgr.UpdateGuidedLrf(PlayerA, "LRF 0642M"), "LRF attaches to existing shared 53095");
            AssertEx.Equal(1, transport.SendEffectCalls.Count, "LRF reuses already-open 53095 (no duplicate SendUIEffect)");
            AssertEx.Require(transport.VisibilityCalls.Any(v => v.Child == "LrfRangePanel" && v.Visible), "LrfRangePanel shown");
            AssertEx.Require(transport.TextCalls.Any(t => t.Child == "LrfRangeText" && t.Text == "LRF 0642M"), "LrfRangeText populated");

            // 3. Delayed Mortar cleanup runs -> MUST hide ONLY MortarRightPanel and MUST NOT call ClearEffectByGuid while LRF is active!
            mgr.ReleaseMortarHud(PlayerA);
            AssertEx.Equal(0, transport.ClearEffectCalls.Count, "A1 CRITICAL: delayed Mortar release MUST NOT call ClearEffect while LRF is active");
            AssertEx.Require(mgr.IsEffectOpenForPlayer(PlayerA), "53095 remains open for LRF");
            AssertEx.Require(transport.VisibilityCalls.Any(v => v.Child == "MortarRightPanel" && !v.Visible),
                "MortarRightPanel cleanly hidden while preserving LRF");
            AssertEx.Require(!transport.VisibilityCalls.Any(v => v.Child == "LrfRangePanel" && !v.Visible),
                "LrfRangePanel remains visible after Mortar release");

            // 4. Guided targeting opens alongside LRF, then closes -> still zero ClearEffect while LRF stays active.
            AssertEx.Require(mgr.UpdateGuidedTargeting(PlayerA, 3, 3, 2, isLocked: false, "SCANNING AIR", "Mi-24V"),
                "GuidedTargeting attaches alongside LRF");
            AssertEx.Equal(1, transport.SendEffectCalls.Count, "Still single 53095 instance");

            mgr.ReleaseGuidedTargeting(PlayerA);
            AssertEx.Equal(0, transport.ClearEffectCalls.Count, "Releasing GuidedTargeting keeps 53095 alive for LRF");
            AssertEx.Require(transport.VisibilityCalls.Any(v => v.Child == "Bracket_Stage_3" && !v.Visible),
                "Guided brackets hidden on GuidedTargeting release");

            // 5. Player exits CROWS -> LRF is the LAST active consumer -> NOW ClearEffectByGuid fires exactly ONCE!
            mgr.ReleaseGuidedLrf(PlayerA);
            AssertEx.Equal(1, transport.ClearEffectCalls.Count, "ClearEffect fires once when ALL consumers are inactive");
            AssertEx.Require(!mgr.IsEffectOpenForPlayer(PlayerA), "Effect marked closed after last consumer releases");
        }

        private static void TestAstraA1_FailedSendEffectDoesNotPoisonCacheAndReopenResendsAllElements()
        {
            var transport = new FakeCombatHud53095Transport { AllowSendEffect = false };
            var mgr = new CombatHud53095Manager(transport);

            // When SendEffect fails (e.g. bundle not loaded or player transiently missing), Update* returns false and caches nothing!
            AssertEx.Require(!mgr.UpdateGuidedLrf(PlayerA, "LRF 0500M"), "UpdateGuidedLrf returns false when SendEffect fails");
            AssertEx.Require(!mgr.UpdateMortarHud(PlayerA, "H", "A", "S", "Sol", "Sal", "C"), "UpdateMortarHud returns false when SendEffect fails");
            AssertEx.Require(!mgr.UpdateGuidedTargeting(PlayerA, 0, 3, 2, false, "READY", "STINGER"), "UpdateGuidedTargeting returns false when SendEffect fails");
            AssertEx.Require(!mgr.IsEffectOpenForPlayer(PlayerA), "Effect not marked open after failed SendEffect");
            AssertEx.Equal(0, transport.TextCalls.Count, "Zero text RPCs sent when effect instantiation failed");

            // Once transport succeeds, identical text is sent cleanly!
            transport.AllowSendEffect = true;
            AssertEx.Require(mgr.UpdateGuidedLrf(PlayerA, "LRF 0500M"), "Retry succeeds once SendEffect returns true");
            AssertEx.Equal(1, transport.TextCalls.Count(t => t.Child == "LrfRangeText" && t.Text == "LRF 0500M"),
                "LRF text transmitted cleanly after retry");

            // Close and reopen with IDENTICAL text -> cache must be reset on reopen so full element state is resent!
            mgr.ReleaseGuidedLrf(PlayerA);
            AssertEx.Equal(1, transport.ClearEffectCalls.Count, "Teardown executed");

            AssertEx.Require(mgr.UpdateGuidedLrf(PlayerA, "LRF 0500M"), "Reopen succeeds");
            AssertEx.Equal(2, transport.SendEffectCalls.Count, "Second SendEffect executed on reopen");
            AssertEx.Equal(2, transport.VisibilityCalls.Count(v => v.Child == "LrfRangePanel" && v.Visible),
                "LrfRangePanel visibility resent after reopen");
            AssertEx.Equal(2, transport.TextCalls.Count(t => t.Child == "LrfRangeText" && t.Text == "LRF 0500M"),
                "Identical LRF text resent after reopen (no stale cache suppression)");
        }

        private static void TestAstraA10_CommandGzKeyHidesDisabledMortarShiftAndHasZeroTabletText()
        {
            var srcCore = Path.GetFullPath(Path.Combine(
                AppContext.BaseDirectory, "..", "..", "..", "..", "..",
                "src", "GreenZoneModExtensions", "Core", "CommandGzKey.cs"));
            var srcMortarMod = Path.GetFullPath(Path.Combine(
                AppContext.BaseDirectory, "..", "..", "..", "..", "..",
                "src", "GreenZoneModExtensions", "Modules", "MortarArtillery", "MortarArtilleryModule.cs"));

            var gzKeyCode = File.ReadAllText(srcCore, Encoding.UTF8);
            var mortarModCode = File.ReadAllText(srcMortarMod, Encoding.UTF8);

            AssertEx.Require(gzKeyCode.Contains("IsMortarHotkeyEnabled", StringComparison.Ordinal),
                "A10: CommandGzKey gates mortar/shift advertising on IsMortarHotkeyEnabled");
            AssertEx.Require(!gzKeyCode.Contains("Планшет", StringComparison.OrdinalIgnoreCase),
                "A10: CommandGzKey has zero stale 'Планшет' references");
            AssertEx.Require(mortarModCode.Contains("public bool IsMortarHotkeyEnabled", StringComparison.Ordinal),
                "A10: MortarArtilleryModule exposes IsMortarHotkeyEnabled");
            AssertEx.Require(mortarModCode.Contains("if (!IsMortarHotkeyEnabled)", StringComparison.Ordinal),
                "A10: TrySetPlayerMortarKey rejects binding when mortar hotkeys are disabled");
        }

        private sealed class FakeCombatHud53095Transport : ICombatHud53095Transport
        {
            public bool AllowSendEffect { get; set; } = true;
            public List<(ulong PlayerId, ushort EffectId, short EffectKey)> SendEffectCalls { get; } = new();
            public List<(ulong PlayerId, ushort EffectId)> ClearEffectCalls { get; } = new();
            public List<(ulong PlayerId, short EffectKey, string Child, bool Visible, bool Reliable)> VisibilityCalls { get; } = new();
            public List<(ulong PlayerId, short EffectKey, string Child, string Text, bool Reliable)> TextCalls { get; } = new();

            public bool SendEffect(ulong playerId, ushort effectId, short effectKey)
            {
                if (!AllowSendEffect) return false;
                SendEffectCalls.Add((playerId, effectId, effectKey));
                return true;
            }

            public void ClearEffect(ulong playerId, ushort effectId) =>
                ClearEffectCalls.Add((playerId, effectId));

            public void SetVisibility(ulong playerId, short effectKey, string childName, bool visible, bool reliable) =>
                VisibilityCalls.Add((playerId, effectKey, childName, visible, reliable));

            public void SetText(ulong playerId, short effectKey, string childName, string text, bool reliable) =>
                TextCalls.Add((playerId, effectKey, childName, text, reliable));
        }
    }
}
