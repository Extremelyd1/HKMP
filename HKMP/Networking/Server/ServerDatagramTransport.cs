// Modified 2026-12 in the HKMP Steam P2P fork (Steam P2P transport and co-op features). See FORK_CHANGES.md.
using Hkmp.Logging;

namespace Hkmp.Networking.Server;

/// <summary>
/// Class that implements the DatagramTransport interface from DTLS for a single client on the server. Received data
/// is put in the blocking collection by the DTLS server; sent data goes out over the channel (UDP or Steam) that the
/// client connected on.
/// </summary>
internal class ServerDatagramTransport : UdpDatagramTransport {
    /// <summary>
    /// Immutable pair of channel and peer, so both can be swapped atomically by the receive loops.
    /// </summary>
    private sealed class Route {
        public IServerChannel Channel { get; init; }
        public PeerId Peer { get; init; }
    }

    /// <summary>
    /// The current route of this transport.
    /// </summary>
    private volatile Route _route;

    /// <summary>
    /// The channel that this transport sends data over, or null if not yet known.
    /// </summary>
    public IServerChannel Channel => _route?.Channel;

    /// <summary>
    /// The peer that this datagram transport belongs to, or null if not yet known.
    /// </summary>
    public PeerId Peer => _route?.Peer;

    /// <summary>
    /// Set the channel and peer that this transport communicates with.
    /// </summary>
    public void SetPeer(IServerChannel channel, PeerId peer) {
        _route = new Route { Channel = channel, Peer = peer };
    }

    /// <inheritdoc />
    public override int GetReceiveLimit() {
        return DtlsServer.MaxPacketSize;
    }

    /// <inheritdoc />
    public override int GetSendLimit() {
        return DtlsServer.MaxPacketSize;
    }

    /// <inheritdoc />
    /// The implementation sends the data in the buffer to the peer over the channel of this instance.
    public override void Send(byte[] buf, int off, int len) {
        var route = _route;
        if (route == null) {
            Logger.Error("Cannot send because transport has no peer");
            return;
        }

        route.Channel.Send(route.Peer, buf, off, len);
    }
}
