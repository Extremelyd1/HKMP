// Part of the HKMP Steam P2P fork (2026-12), licensed under LGPL-2.1 like HKMP. See FORK_CHANGES.md.
using System.Threading;
using Hkmp.Logging;
using Hkmp.Networking.Client;
using Steamworks;

namespace Hkmp.Networking.Steam;

/// <summary>
/// Client datagram transport over Steam P2P (ISteamNetworking). Sends to the host's
/// <see cref="SteamP2P.ServerChannel"/> and receives on <see cref="SteamP2P.ClientChannel"/>. NAT traversal and
/// relaying are handled by Steam, so no port forwarding is needed.
/// </summary>
internal sealed class SteamClientDatagramTransport : ClientDatagramTransport {
    /// <summary>
    /// The time to wait when no message is available, in milliseconds.
    /// </summary>
    private const int IdleWaitMillis = 1;

    /// <summary>
    /// The DTLS handshake timeout over Steam. Establishing a Steam P2P session (NAT traversal, or falling back to a
    /// relay) can take several seconds, longer than the default UDP handshake timeout.
    /// </summary>
    private const int SteamHandshakeTimeoutMillis = 30000;

    /// <summary>
    /// The interval at which the session state is logged while waiting for the first packet from the host.
    /// </summary>
    private const int SessionLogIntervalMillis = 1000;

    /// <summary>
    /// Stopwatch since the transport was opened, for diagnostics while waiting for the host.
    /// </summary>
    private readonly System.Diagnostics.Stopwatch _openStopwatch = new();

    /// <summary>
    /// The elapsed time at which the session state was last logged.
    /// </summary>
    private long _lastSessionLogMillis;

    /// <summary>
    /// Whether any packet from the host was received yet.
    /// </summary>
    private bool _receivedFromHost;

    /// <summary>
    /// The Steam ID of the host to connect to.
    /// </summary>
    private readonly ulong _hostSteamId;

    /// <summary>
    /// Reader for incoming messages on the client channel.
    /// </summary>
    private readonly SteamMessageReader _reader = new(SteamP2P.ClientChannel);

    /// <summary>
    /// Callback for incoming session requests, to accept the session from the host if it initiates one (e.g. after
    /// a session restart). Kept as a field so it is not garbage collected.
    /// </summary>
    private Callback<P2PSessionRequest_t> _sessionRequestCallback;

    /// <summary>
    /// Whether the transport is open.
    /// </summary>
    private volatile bool _open;

    public SteamClientDatagramTransport(ulong hostSteamId) {
        _hostSteamId = hostSteamId;
    }

    /// <inheritdoc />
    public override string Description => PeerId.SteamPrefix + _hostSteamId;

    /// <inheritdoc />
    public override int HandshakeTimeoutMillis => SteamHandshakeTimeoutMillis;

    /// <inheritdoc />
    public override void Open() {
        _sessionRequestCallback = Callback<P2PSessionRequest_t>.Create(OnSessionRequest);
        _open = true;
        _openStopwatch.Restart();
        _lastSessionLogMillis = 0;
        _receivedFromHost = false;

        // No explicit connect is needed: the session is established by the first packet (the DTLS ClientHello)
        Logger.Info($"Opening Steam P2P transport to host {_hostSteamId}");
    }

    /// <summary>
    /// Callback for when a remote user wants to start a session with us. Only sessions from the host are accepted.
    /// </summary>
    private void OnSessionRequest(P2PSessionRequest_t request) {
        if (!_open) {
            return;
        }

        var remote = request.m_steamIDRemote;
        if (remote.m_SteamID != _hostSteamId) {
            Logger.Debug($"Ignoring Steam P2P session request from non-host user {remote.m_SteamID}");
            return;
        }

        SteamNative.AcceptSession(remote);
    }

    /// <inheritdoc />
    public override int ReceiveFromNetwork(byte[] buffer, CancellationToken cancellationToken) {
        if (!_open) {
            return TransportClosed;
        }

        if (_reader.TryRead(buffer, out var length, out var sender)) {
            if (sender != _hostSteamId) {
                // A server in the same process uses a different channel, so this should not happen; drop it
                Logger.Debug($"Dropping Steam message from non-host user {sender}");
                return 0;
            }

            if (!_receivedFromHost) {
                _receivedFromHost = true;
                Logger.Info(
                    $"First packet from Steam host after {_openStopwatch.ElapsedMilliseconds} ms " +
                    $"({SteamNative.DescribeSession(_hostSteamId)})");
            }

            return length;
        }

        if (!_receivedFromHost) {
            var elapsed = _openStopwatch.ElapsedMilliseconds;
            if (elapsed - _lastSessionLogMillis >= SessionLogIntervalMillis) {
                _lastSessionLogMillis = elapsed;
                Logger.Info(
                    $"Waiting for Steam host ({elapsed} ms): {SteamNative.DescribeSession(_hostSteamId)}");
            }
        }

        cancellationToken.WaitHandle.WaitOne(IdleWaitMillis);
        return 0;
    }

    /// <inheritdoc />
    public override void Send(byte[] buf, int off, int len) {
        if (!_open) {
            return;
        }

        SteamNative.Send(_hostSteamId, buf, off, len, SteamP2P.ServerChannel);
    }

    /// <inheritdoc />
    public override void Shutdown() {
        if (!_open) {
            return;
        }

        _open = false;
        _sessionRequestCallback?.Dispose();
        _sessionRequestCallback = null;

        SteamNative.CloseSession(_hostSteamId);
    }
}
