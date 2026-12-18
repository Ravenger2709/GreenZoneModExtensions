namespace GreenZone.PlayerSessions;

/// <summary>
/// Pure classification rules that distinguish real Steam individual player accounts
/// from server-simulated actors (such as PvE bots using anonymous SteamIDs or
/// loopback port-0 synthetic transports).
/// </summary>
public static class SyntheticPlayerFilterPolicy
{
    private const uint UniversePublic = 1;
    private const uint UniverseMaxExclusive = 5;
    private const uint AccountTypeIndividual = 1;
    private const uint MaxIndividualInstance = 4;

    /// <summary>
    /// Returns true only when <paramref name="steamId"/> encodes a valid Steam
    /// individual user account (<c>EAccountType.k_EAccountTypeIndividual</c>) with
    /// a valid universe, non-zero account ID, and individual instance range.
    /// Rejects zero, <c>k_EAccountTypeAnonUser</c> (including PvE bot compatibility
    /// IDs), and all non-individual Steam account types.
    /// </summary>
    public static bool IsIndividualSteamAccount(ulong steamId)
    {
        if (steamId == 0) return false;
        var accountId = (uint)(steamId & 0xFFFFFFFFUL);
        if (accountId == 0) return false;
        var instance = (uint)((steamId >> 32) & 0xFFFFFUL);
        if (instance > MaxIndividualInstance) return false;
        var accountType = (uint)((steamId >> 52) & 0xFUL);
        if (accountType != AccountTypeIndividual) return false;
        var universe = (uint)((steamId >> 56) & 0xFFUL);
        return universe >= UniversePublic && universe < UniverseMaxExclusive;
    }

    /// <summary>
    /// Classifies transport facts without treating synthetic identity as Steam
    /// authentication: a loopback transport on port 0 whose transport SteamID
    /// (when reported) matches the player's owner SteamID is a server-simulated actor.
    /// </summary>
    public static bool IsServerSimulatedTransport(
        bool hasSteamId,
        ulong transportSteamId,
        ulong ownerSteamId,
        bool hasPort,
        ushort port,
        bool isLoopback)
    {
        if (ownerSteamId == 0 || !hasPort || port != 0 || !isLoopback) return false;
        return !hasSteamId || transportSteamId == ownerSteamId;
    }

    /// <summary>
    /// Returns true when a player should be excluded from player-only plugin
    /// lifecycles because their SteamID is not an individual Steam account or
    /// their transport is server-simulated.
    /// </summary>
    public static bool ShouldExcludePlayer(
        ulong ownerSteamId,
        bool hasTransport,
        bool hasTransportSteamId,
        ulong transportSteamId,
        bool hasPort,
        ushort port,
        bool isLoopback)
    {
        if (!IsIndividualSteamAccount(ownerSteamId)) return true;
        return hasTransport && IsServerSimulatedTransport(
            hasTransportSteamId,
            transportSteamId,
            ownerSteamId,
            hasPort,
            port,
            isLoopback);
    }

    /// <summary>
    /// Returns true when a combat/death instigator should be excluded from player
    /// kill rewards because it is not a real individual Steam player.
    /// </summary>
    public static bool ShouldExcludeInstigator(
        ulong instigatorSteamId,
        bool hasTransport,
        bool hasTransportSteamId,
        ulong transportSteamId,
        bool hasPort,
        ushort port,
        bool isLoopback)
    {
        return ShouldExcludePlayer(
            instigatorSteamId,
            hasTransport,
            hasTransportSteamId,
            transportSteamId,
            hasPort,
            port,
            isLoopback);
    }
}
