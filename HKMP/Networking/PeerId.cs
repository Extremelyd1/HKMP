// Part of the HKMP Steam P2P fork (2026-12), licensed under LGPL-2.1 like HKMP. See FORK_CHANGES.md.
using System;
using System.Net;

namespace Hkmp.Networking;

/// <summary>
/// Transport-agnostic identifier of a remote peer. Either an IP end-point (UDP transport) or a Steam ID (Steam P2P
/// transport). This class deliberately does not reference any Steamworks types, so that it can be used by the
/// standalone server that does not ship with Steamworks.
/// </summary>
internal sealed class PeerId : IEquatable<PeerId> {
    /// <summary>
    /// The prefix used for addresses that denote a Steam peer, e.g. "steam:76561198000000000".
    /// </summary>
    public const string SteamPrefix = "steam:";

    /// <summary>
    /// The IP end-point of the peer if this is a UDP peer, otherwise null.
    /// </summary>
    public IPEndPoint IPEndPoint { get; }

    /// <summary>
    /// The 64-bit Steam ID of the peer if this is a Steam peer, otherwise 0.
    /// </summary>
    public ulong SteamId { get; }

    /// <summary>
    /// Whether this peer is connected over Steam P2P.
    /// </summary>
    public bool IsSteam => SteamId != 0;

    private PeerId(IPEndPoint ipEndPoint, ulong steamId) {
        IPEndPoint = ipEndPoint;
        SteamId = steamId;
    }

    /// <summary>
    /// Create a peer ID from an IP end-point.
    /// </summary>
    public static PeerId FromIp(IPEndPoint ipEndPoint) {
        if (ipEndPoint == null) {
            throw new ArgumentNullException(nameof(ipEndPoint));
        }

        return new PeerId(ipEndPoint, 0);
    }

    /// <summary>
    /// Create a peer ID from a 64-bit Steam ID.
    /// </summary>
    public static PeerId FromSteam(ulong steamId) {
        if (steamId == 0) {
            throw new ArgumentException("Steam ID cannot be 0", nameof(steamId));
        }

        return new PeerId(null, steamId);
    }

    /// <summary>
    /// The address of the peer without port: the IP address for UDP peers, or "steam:&lt;id&gt;" for Steam peers.
    /// Used for bans and throttling.
    /// </summary>
    public string Address => IsSteam ? SteamPrefix + SteamId : IPEndPoint.Address.ToString();

    /// <summary>
    /// Try to parse an address of the form "steam:&lt;SteamID64&gt;".
    /// </summary>
    /// <param name="address">The address string.</param>
    /// <param name="steamId">The parsed Steam ID if successful.</param>
    /// <returns>True if the address is a valid Steam address, false otherwise.</returns>
    public static bool TryParseSteamAddress(string address, out ulong steamId) {
        steamId = 0;
        if (string.IsNullOrEmpty(address)) {
            return false;
        }

        address = address.Trim();
        if (!address.StartsWith(SteamPrefix, StringComparison.OrdinalIgnoreCase)) {
            return false;
        }

        return ulong.TryParse(address.Substring(SteamPrefix.Length).Trim(), out steamId) && steamId != 0;
    }

    /// <inheritdoc />
    public bool Equals(PeerId other) {
        if (other is null) {
            return false;
        }

        if (IsSteam || other.IsSteam) {
            return SteamId == other.SteamId;
        }

        return IPEndPoint.Equals(other.IPEndPoint);
    }

    /// <inheritdoc />
    public override bool Equals(object obj) => obj is PeerId other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => IsSteam ? SteamId.GetHashCode() : IPEndPoint.GetHashCode();

    /// <inheritdoc />
    public override string ToString() => IsSteam ? SteamPrefix + SteamId : IPEndPoint.ToString();
}
