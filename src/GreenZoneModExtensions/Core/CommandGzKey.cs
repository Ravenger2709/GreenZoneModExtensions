using System;
using System.Collections.Generic;
using GreenZone.ModExtensions.Modules.GuidedOrdnance;
using GreenZone.ModExtensions.Modules.MortarArtillery;
using Rocket.API;
using Rocket.Unturned.Chat;
using Rocket.Unturned.Player;
using UnityEngine;

namespace GreenZone.ModExtensions.Core
{
    /// <summary>
    /// Player command (<c>/gzkey [flare|guidance] [space|e|q|x|z|plugin0..4]</c> or <c>/gzkey close</c>)
    /// allowing players to inspect/customize hotkeys or force-close the modal Artillery Computer UI.
    /// </summary>
    public sealed class CommandGzKey : IRocketCommand
    {
        public AllowedCaller AllowedCaller => AllowedCaller.Player;
        public string Name => "gzkey";
        public string Help => "Настроить клавиши ЛТЦ и наведения ПВО/ПТУР, либо закрыть UI миномёта.";
        public string Syntax => "[flare|guidance|close] [space|e|q|x|z|plugin0..4]";
        public List<string> Aliases => new List<string> { "mortarclose" };
        public List<string> Permissions => new List<string> { "greenzone.modextensions.keys" };

        public void Execute(IRocketPlayer caller, string[] command)
        {
            if (!(caller is UnturnedPlayer uPlayer) || SyntheticPlayerGuard.ShouldExclude(uPlayer.CSteamID))
            {
                return;
            }

            var steamId = uPlayer.CSteamID.m_SteamID;
            var guided = GuidedOrdnanceModule.ActiveInstance;
            var mortar = MortarArtilleryModule.ActiveInstance;
            var mortarHotkeyEnabled = mortar != null && mortar.IsMortarHotkeyEnabled;

            // P1-7: Emergency escape hatch (`/gzkey close` or `/gzkey mortar close` or `/mortarclose` when UI open!)
            if (command != null && command.Length >= 1)
            {
                var first = command[0]?.Trim().ToLowerInvariant() ?? string.Empty;
                var second = command.Length >= 2 ? (command[1]?.Trim().ToLowerInvariant() ?? string.Empty) : string.Empty;
                if (first == "close" || first == "cancel" ||
                    ((first == "mortar" || first == "arty") && (second == "close" || second == "cancel")))
                {
                    mortar?.ForceCloseUi(steamId);
                    UnturnedChat.Say(caller, "Панель управления миномётом закрыта, курсор разблокирован.", Color.cyan);
                    return;
                }
            }

            var usage = mortarHotkeyEnabled
                ? "/gzkey <flare|guidance|mortar> <space|shift|e|q|x|z|plugin0..4> | /gzkey close"
                : "/gzkey <flare|guidance> <space|e|q|x|z|plugin0..4> | /gzkey close";

            if (command == null || command.Length < 2)
            {
                // If invoked with 0 args while modal UI is open (e.g. via `/mortarclose`), immediately close & unlock cursor!
                if (mortar != null && (command == null || command.Length == 0))
                {
                    mortar.ForceCloseUi(steamId);
                }

                var gDesc = guided != null ? guided.DescribeBindingsForPlayer(steamId) : "Наведение=выкл";
                var mDesc = mortar != null ? mortar.DescribeBindingForPlayer(steamId) : "Миномёт=выкл";
                UnturnedChat.Say(
                    caller,
                    $"Клавиши: {gDesc}, {mDesc}. Команда: {usage}",
                    Color.cyan);
                return;
            }

            var action = command[0]?.Trim().ToLowerInvariant() ?? string.Empty;
            var keyToken = command[1]?.Trim() ?? string.Empty;

            if (action == "mortar" || action == "arty")
            {
                if (mortar == null)
                {
                    UnturnedChat.Say(caller, "Модуль миномёта отключён.", Color.yellow);
                    return;
                }

                if (!mortarHotkeyEnabled)
                {
                    UnturnedChat.Say(
                        caller,
                        "Горячая клавиша миномёта отключена — стрельба ведётся по ЛКМ (метка ПКМ на карте M) или /mortar fire.",
                        Color.yellow);
                    return;
                }

                if (!OrdnanceKeyBinding.TryParse(keyToken, out var mortarBinding))
                {
                    UnturnedChat.Say(
                        caller,
                        $"Неизвестная клавиша '{keyToken}'. Доступно: space, shift, e, q, x, z, plugin0..plugin4.",
                        Color.red);
                    return;
                }

                if (mortar.TrySetPlayerMortarKey(steamId, mortarBinding, out var reply))
                {
                    UnturnedChat.Say(caller, reply, Color.green);
                }
                else
                {
                    UnturnedChat.Say(caller, reply, Color.yellow);
                }

                return;
            }

            if (!OrdnanceKeyBinding.TryParse(keyToken, out var parsedBinding))
            {
                UnturnedChat.Say(
                    caller,
                    $"Неизвестная клавиша '{keyToken}'. Доступно: space, e, q, x, z, plugin0..plugin4.",
                    Color.red);
                return;
            }

            if (guided != null && guided.TrySetPlayerKeyBinding(steamId, action, parsedBinding, out var guidedReply))
            {
                UnturnedChat.Say(caller, guidedReply, Color.green);
                return;
            }

            UnturnedChat.Say(caller, $"Использование: {usage}", Color.yellow);
        }
    }
}
