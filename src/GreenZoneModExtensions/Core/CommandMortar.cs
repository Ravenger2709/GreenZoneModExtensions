using System.Collections.Generic;
using GreenZone.ModExtensions.Modules.MortarArtillery;
using Rocket.API;
using Rocket.Unturned.Chat;
using Rocket.Unturned.Player;
using UnityEngine;

namespace GreenZone.ModExtensions.Core
{
    /// <summary>
    /// Player command (<c>/mortar [fire|ui|close|status]</c>) supporting quick RMB-marker firing
    /// and fallback toggle/close of the modal Artillery Fire-Control UI.
    /// </summary>
    public sealed class CommandMortar : IRocketCommand
    {
        public AllowedCaller AllowedCaller => AllowedCaller.Player;
        public string Name => "mortar";
        public string Help => "Mortar controls: fire at map marker, check status, or toggle fire-control UI.";
        public string Syntax => "[fire|ui|close|status]";
        public List<string> Aliases => new List<string> { "arty" };
        public List<string> Permissions => new List<string> { "greenzone.modextensions.keys" };

        public void Execute(IRocketPlayer caller, string[] command)
        {
            if (!(caller is UnturnedPlayer uPlayer) || SyntheticPlayerGuard.ShouldExclude(uPlayer.CSteamID))
            {
                return;
            }

            var steamId = uPlayer.CSteamID.m_SteamID;
            var isRu = MortarArtilleryCoordinator.ResolveLanguageFromClientLocale(uPlayer.SteamPlayer()?.language) == MortarUiLanguage.Russian;
            var mortar = MortarArtilleryModule.ActiveInstance;
            if (mortar == null)
            {
                UnturnedChat.Say(caller, isRu ? "Модуль миномёта отключён." : "Mortar module is disabled.", Color.yellow);
                return;
            }

            var sub = command != null && command.Length > 0
                ? (command[0]?.Trim().ToLowerInvariant() ?? string.Empty)
                : string.Empty;

            switch (sub)
            {
                case "fire":
                case "f":
                case "shoot":
                {
                    var ok = mortar.TryFireMarkerForPlayer(steamId, out var reply);
                    UnturnedChat.Say(caller, reply, ok ? Color.green : Color.yellow);
                    return;
                }
                case "close":
                case "cancel":
                {
                    mortar.ForceCloseUi(steamId);
                    UnturnedChat.Say(
                        caller,
                        isRu ? "Панель управления миномётом закрыта, курсор разблокирован." : "Mortar fire-control UI closed, cursor unlocked.",
                        Color.cyan);
                    return;
                }
                case "status":
                case "info":
                {
                    UnturnedChat.Say(caller, mortar.DescribeStatusForPlayer(steamId), Color.cyan);
                    return;
                }
                case "":
                case "ui":
                {
                    var ok = mortar.TryToggleComputerForPlayer(steamId, out var reply);
                    UnturnedChat.Say(caller, reply, ok ? Color.cyan : Color.yellow);
                    return;
                }
                default:
                    UnturnedChat.Say(
                        caller,
                        isRu ? "Использование: /mortar [fire|ui|close|status]" : "Usage: /mortar [fire|ui|close|status]",
                        Color.yellow);
                    return;
            }
        }
    }
}
