using System;
using System.Collections.Generic;
using Rocket.API;
using Rocket.Unturned.Chat;
using Rocket.Unturned.Player;
using UnityEngine;

namespace GreenZone.ModExtensions.Core
{
    /// <summary>
    /// Administrative and console command (<c>/gzmodext reload</c>, <c>/gzmodext status</c>)
    /// for inspecting and reloading <c>GreenZoneModExtensions</c> modules.
    /// </summary>
    public sealed class CommandGzModExt : IRocketCommand
    {
        /// <summary>Permission required to invoke <c>/gzmodext</c> from in-game chat.</summary>
        public const string ReloadPermission = "greenzone.modextensions.reload";

        public AllowedCaller AllowedCaller => AllowedCaller.Both;

        public string Name => "gzmodext";

        public string Help => "Reload or inspect GreenZoneModExtensions modules.";

        public string Syntax => "<reload|status>";

        public List<string> Aliases => new List<string> { "modext" };

        public List<string> Permissions => new List<string> { ReloadPermission };

        public void Execute(IRocketPlayer caller, string[] command)
        {
            try
            {
                if (caller is UnturnedPlayer uPlayer && SyntheticPlayerGuard.ShouldExclude(uPlayer.CSteamID))
                {
                    return;
                }

                if (caller != null && !(caller is ConsolePlayer) && !caller.HasPermission(ReloadPermission))
                {
                    SendReply(caller, "You do not have permission to manage GreenZoneModExtensions.", Color.red);
                    return;
                }

                var plugin = GreenZoneModExtensionsPlugin.Instance;
                if (plugin == null)
                {
                    SendReply(caller, "GreenZoneModExtensions is not currently loaded.", Color.red);
                    return;
                }

                var subcommand = command != null && command.Length > 0
                    ? command[0]?.Trim().ToLowerInvariant()
                    : "status";

                switch (subcommand)
                {
                    case "reload":
                    {
                        var result = plugin.ReloadModules();
                        var activeList = result.ActiveCount > 0
                            ? string.Join(", ", result.ActiveModuleIds)
                            : "none";
                        var message =
                            $"GreenZoneModExtensions reloaded: active={result.ActiveCount} [{activeList}], " +
                            $"disabled={result.DisabledCount}, failed={result.FailedCount}.";
                        SendReply(caller, message, result.FailedCount == 0 ? Color.green : Color.yellow);
                        break;
                    }
                    case "status":
                    {
                        var status = plugin.GetModuleStatus();
                        var activeList = status.ActiveCount > 0
                            ? string.Join(", ", status.ActiveModuleIds)
                            : "none";
                        var disabledList = status.DisabledCount > 0
                            ? string.Join(", ", status.DisabledModuleIds)
                            : "none";
                        var failedList = status.FailedCount > 0
                            ? string.Join(", ", status.FailedModuleIds)
                            : "none";
                        SendReply(
                            caller,
                            $"GreenZoneModExtensions status: active=[{activeList}], disabled=[{disabledList}], failed=[{failedList}]. Usage: /gzmodext <reload|status>",
                            Color.cyan);
                        break;
                    }
                    default:
                        SendReply(caller, "Usage: /gzmodext <reload|status>", Color.yellow);
                        break;
                }
            }
            catch (Exception ex)
            {
                Rocket.Core.Logging.Logger.LogError(
                    $"[GreenZoneModExtensions/core] /gzmodext command failed ({ex.GetType().Name}: {ex.Message})");
                Rocket.Core.Logging.Logger.LogException(ex);
                SendReply(caller, "GreenZoneModExtensions command failed; check server logs.", Color.red);
            }
        }

        private static void SendReply(IRocketPlayer caller, string message, Color color)
        {
            if (caller == null || caller is ConsolePlayer)
            {
                Rocket.Core.Logging.Logger.Log(message);
                return;
            }

            UnturnedChat.Say(caller, message, color);
        }
    }
}
