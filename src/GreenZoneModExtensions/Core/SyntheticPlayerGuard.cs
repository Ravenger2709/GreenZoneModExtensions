using System;
using System.Net;
using GreenZone.PlayerSessions;
using SDG.NetTransport;
using SDG.Unturned;
using Steamworks;

namespace GreenZone.ModExtensions.Core
{
    /// <summary>
    /// Excludes server-simulated players (such as UnturnedPvEBots using anonymous SteamIDs
    /// or loopback port-0 synthetic transports) from all <c>GreenZoneModExtensions</c> modules
    /// using strictly public U3-SDK APIs (zero Harmony, zero reflection).
    /// </summary>
    internal static class SyntheticPlayerGuard
    {
        internal static bool ShouldExclude(Player gamePlayer)
        {
            if (gamePlayer == null)
            {
                return true;
            }

            var owner = TryGetOwner(gamePlayer);
            return owner is null || ShouldExclude(owner);
        }

        internal static bool ShouldExclude(SteamPlayer client)
        {
            if (client is null)
            {
                return true;
            }

            var playerId = client.playerID;
            if (ReferenceEquals(playerId, null))
            {
                return true;
            }

            var steamId = playerId.steamID;
            if (!IsIndividualSteamId(steamId))
            {
                return true;
            }

            var connection = client.transportConnection ?? TryGetTransportConnection(client.player, steamId);
            return ShouldExcludeWithTransport(steamId.m_SteamID, connection);
        }

        internal static bool ShouldExclude(CSteamID steamId, ITransportConnection connection = null)
        {
            if (!IsIndividualSteamId(steamId))
            {
                return true;
            }

            if (connection == null)
            {
                var client = TryGetSteamPlayer(steamId);
                if (client is not null)
                {
                    return ShouldExclude(client);
                }

                connection = TryFindTransportConnection(steamId);
            }

            return ShouldExcludeWithTransport(steamId.m_SteamID, connection);
        }

        internal static bool ShouldExclude(ulong steamId)
        {
            if (!SyntheticPlayerFilterPolicy.IsIndividualSteamAccount(steamId))
            {
                return true;
            }

            return ShouldExclude(new CSteamID(steamId));
        }

        internal static bool TryResolveRealPlayer(Player gamePlayer, out ulong steamId)
        {
            steamId = 0UL;
            if (gamePlayer == null)
            {
                return false;
            }

            var owner = TryGetOwner(gamePlayer);
            if (owner is null)
            {
                return false;
            }

            return TryResolveRealPlayer(owner, out steamId, out _);
        }

        internal static bool TryResolveRealPlayer(SteamPlayer client, out ulong steamId, out Player gamePlayer)
        {
            steamId = 0UL;
            gamePlayer = null;

            if (client is null)
            {
                return false;
            }

            var playerId = client.playerID;
            if (ReferenceEquals(playerId, null))
            {
                return false;
            }

            var candidateSteamId = playerId.steamID;
            if (!IsIndividualSteamId(candidateSteamId))
            {
                return false;
            }

            var player = client.player;
            if (player == null)
            {
                return false;
            }

            var connection = client.transportConnection ?? TryGetTransportConnection(player, candidateSteamId);
            if (ShouldExcludeWithTransport(candidateSteamId.m_SteamID, connection))
            {
                return false;
            }

            steamId = candidateSteamId.m_SteamID;
            gamePlayer = player;
            return true;
        }

        /// <summary>
        /// Resolves any live <see cref="Player"/> (real human OR server-simulated PvE bot) to its
        /// non-zero SteamID for server-authoritative gameplay pipelines (e.g. GuidedOrdnance).
        /// Never use this for client-targeted RPCs/UI/HUD/audio/chat — use <see cref="ShouldExclude"/>
        /// or <see cref="TryResolveRealPlayer"/> there.
        /// </summary>
        internal static bool TryResolvePlayerOrBot(Player gamePlayer, out ulong steamId)
        {
            steamId = 0UL;
            if (gamePlayer == null)
            {
                return false;
            }

            var owner = TryGetOwner(gamePlayer);
            if (owner is null)
            {
                return false;
            }

            return TryResolvePlayerOrBot(owner, out steamId, out _);
        }

        /// <summary>
        /// Resolves any live <see cref="SteamPlayer"/> (real human OR server-simulated PvE bot,
        /// including anonymous SteamIDs or null/loopback transports) for server-authoritative gameplay.
        /// </summary>
        internal static bool TryResolvePlayerOrBot(SteamPlayer client, out ulong steamId, out Player gamePlayer)
        {
            steamId = 0UL;
            gamePlayer = null;

            if (client is null)
            {
                return false;
            }

            var playerId = client.playerID;
            if (ReferenceEquals(playerId, null))
            {
                return false;
            }

            var candidateSteamId = playerId.steamID.m_SteamID;
            if (candidateSteamId == 0UL)
            {
                return false;
            }

            var player = client.player;
            if (player == null)
            {
                return false;
            }

            steamId = candidateSteamId;
            gamePlayer = player;
            return true;
        }

        internal static bool TryFindRealPlayer(ulong steamId, out Player player)
        {
            player = null;
            if (!SyntheticPlayerFilterPolicy.IsIndividualSteamAccount(steamId))
            {
                return false;
            }

            var candidate = TryGetPlayer(new CSteamID(steamId));
            if (candidate == null || ShouldExclude(candidate))
            {
                return false;
            }

            player = candidate;
            return true;
        }

        internal static bool TryFindRealSteamPlayer(ulong steamId, out SteamPlayer steamPlayer)
        {
            steamPlayer = null;
            if (!SyntheticPlayerFilterPolicy.IsIndividualSteamAccount(steamId))
            {
                return false;
            }

            var candidate = TryGetSteamPlayer(new CSteamID(steamId));
            if (candidate is null || ShouldExclude(candidate))
            {
                return false;
            }

            steamPlayer = candidate;
            return true;
        }

        private static bool IsIndividualSteamId(CSteamID steamId)
        {
            return steamId.IsValid()
                && steamId.GetEAccountType() == EAccountType.k_EAccountTypeIndividual
                && SyntheticPlayerFilterPolicy.IsIndividualSteamAccount(steamId.m_SteamID);
        }

        private static SteamPlayer TryGetOwner(Player gamePlayer)
        {
            try
            {
                return gamePlayer.channel?.owner;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static Player TryGetPlayer(CSteamID steamId)
        {
            try
            {
                return PlayerTool.getPlayer(steamId);
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static SteamPlayer TryGetSteamPlayer(CSteamID steamId)
        {
            try
            {
                return PlayerTool.getSteamPlayer(steamId);
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static ITransportConnection TryGetTransportConnection(Player gamePlayer, CSteamID steamId)
        {
            if (gamePlayer != null)
            {
                try
                {
                    var connection = gamePlayer.channel?.GetOwnerTransportConnection();
                    if (connection != null)
                    {
                        return connection;
                    }
                }
                catch (Exception)
                {
                }
            }

            return TryFindTransportConnection(steamId);
        }

        private static ITransportConnection TryFindTransportConnection(CSteamID steamId)
        {
            try
            {
                return Provider.findTransportConnection(steamId);
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static bool ShouldExcludeWithTransport(ulong ownerSteamId, ITransportConnection connection)
        {
            if (connection == null)
            {
                return !SyntheticPlayerFilterPolicy.IsIndividualSteamAccount(ownerSteamId);
            }

            try
            {
                var hasSteamId = connection.TryGetSteamId(out var transportSteamId);
                var hasPort = connection.TryGetPort(out var port);
                var isLoopback = IsLoopbackConnection(connection);
                return SyntheticPlayerFilterPolicy.ShouldExcludePlayer(
                    ownerSteamId,
                    hasTransport: true,
                    hasTransportSteamId: hasSteamId,
                    transportSteamId: transportSteamId,
                    hasPort: hasPort,
                    port: port,
                    isLoopback: isLoopback);
            }
            catch (Exception)
            {
                return !SyntheticPlayerFilterPolicy.IsIndividualSteamAccount(ownerSteamId);
            }
        }

        private static bool IsLoopbackConnection(ITransportConnection connection)
        {
            var address = connection.GetAddress();
            if (address != null)
            {
                return IPAddress.IsLoopback(address);
            }

            // Fallback when a synthetic transport reports only IPv4 loopback (host or network byte order).
            if (connection.TryGetIPv4Address(out var ipv4))
            {
                return (ipv4 & 0xFF000000U) == 0x7F000000U || (ipv4 & 0x000000FFU) == 0x0000007FU;
            }

            return false;
        }
    }
}
