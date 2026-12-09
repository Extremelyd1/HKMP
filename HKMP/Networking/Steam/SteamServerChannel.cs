// Part of the HKMP Steam P2P fork (2026-12), licensed under LGPL-2.1 like HKMP. See FORK_CHANGES.md.
using System.Threading;
using Hkmp.Logging;
using Hkmp.Networking.Server;
using Steamworks;

namespace Hkmp.Networking.Steam;

/// <summary>
/// Server channel over Steam P2P (ISteamNetworking: NAT traversal with Steam relay fallback).
/// Clients send to <see cref="SteamP2P.ServerChannel"/>, the server replies on <see cref="SteamP2P.ClientChannel"/>.
/// </summary>
internal sealed class SteamServerChannel : IServerChannel {
    /// <summary>
    /// The time to wait when no message is available, in milliseconds.
    /// </summary>
    private const int IdleWaitMillis = 1;

    /// <summary>
    /// Reader for incoming messages on the server channel.
    /// </summary>
    private readonly SteamMessageReader _reader = new(SteamP2P.ServerChannel);

    /// <summary>
    /// Callback for incoming session requests. Kept as a field so it is not garbage collected.
    /// </summary>
    private readonly Callback<P2PSessionRequest_t> _sessionRequestCallback;

    /// <summary>
    /// Callback for failed sessions, for logging.
    /// </summary>
    private readonly Callback<P2PSessionConnectFail_t> _sessionFailedCallback;

    /// <summary>
    /// Whether the channel is closed.
    /// </summary>
    private volatile bool _closed;

    /// <summary>
    /// Steam IDs from which a packet was already received, to log the first packet of each peer.
    /// </summary>
    private readonly System.Collections.Concurrent.ConcurrentDictionary<ulong, byte> _seenPeers = new();

    /// <inheritdoc />
    public string Name { get; }

    public SteamServerChannel() {
        Name = $"Steam:{SteamP2P.LocalSteamId}";

        _sessionRequestCallback = Callback<P2PSessionRequest_t>.Create(OnSessionRequest);
        _sessionFailedCallback = Callback<P2PSessionConnectFail_t>.Create(OnSessionFailed);
    }

    /// <summary>
    /// Callback for when a remote user wants to start a session with us. Called on the thread that runs Steam
    /// callbacks (the game's main thread).
    /// </summary>
    private void OnSessionRequest(P2PSessionRequest_t request) {
        if (_closed) {
            return;
        }

        var remote = request.m_steamIDRemote;
        // TODO: once lobbies are implemented, only accept users that are in our lobby
        Logger.Info($"Accepting Steam P2P session from {remote.m_SteamID}");
        SteamNative.AcceptSession(remote);
    }

    /// <summary>
    /// Callback for when a session failed.
    /// </summary>
    private void OnSessionFailed(P2PSessionConnectFail_t failure) {
        var steamId = failure.m_steamIDRemote.m_SteamID;
        Logger.Warn(
            $"Steam P2P session with {steamId} failed: {(EP2PSessionError) failure.m_eP2PSessionError} " +
            $"(packets received from peer: {_seenPeers.ContainsKey(steamId)})");
    }

    /// <inheritdoc />
    public int Receive(byte[] buffer, out PeerId peer, CancellationToken cancellationToken) {
        peer = null;
        if (_closed) {
            return ServerChannelResult.ChannelClosed;
        }

        if (_reader.TryRead(buffer, out var length, out var sender) && sender != 0) {
            if (_seenPeers.TryAdd(sender, 0)) {
                Logger.Info($"First Steam packet from {sender} ({SteamNative.DescribeSession(sender)})");
            }

            peer = PeerId.FromSteam(sender);
            return length;
        }

        // No data, wait a little to avoid burning a CPU core; returns early when cancelled
        cancellationToken.WaitHandle.WaitOne(IdleWaitMillis);
        return 0;
    }

    /// <inheritdoc />
    public void Send(PeerId peer, byte[] buffer, int offset, int length) {
        if (_closed || peer == null || !peer.IsSteam) {
            return;
        }

        SteamNative.Send(peer.SteamId, buffer, offset, length, SteamP2P.ClientChannel);
    }

    /// <inheritdoc />
    public void DisconnectPeer(PeerId peer) {
        if (peer is { IsSteam: true }) {
            _seenPeers.TryRemove(peer.SteamId, out _);
            SteamNative.CloseSession(peer.SteamId);
        }
    }

    /// <inheritdoc />
    public void Close() {
        _closed = true;
        _sessionRequestCallback.Dispose();
        _sessionFailedCallback.Dispose();
    }
}
