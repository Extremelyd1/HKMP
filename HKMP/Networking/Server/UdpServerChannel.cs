// Part of the HKMP Steam P2P fork (2026-12), licensed under LGPL-2.1 like HKMP. See FORK_CHANGES.md.
using System.Net;
using System.Net.Sockets;
using System.Threading;
using Hkmp.Logging;

namespace Hkmp.Networking.Server;

/// <summary>
/// Server channel over a single UDP socket bound to a port. This is the original HKMP transport.
/// </summary>
internal class UdpServerChannel : IServerChannel {
    /// <summary>
    /// The socket that is used for all clients, since with UDP we cannot bind more than one socket to a port.
    /// </summary>
    private readonly Socket _socket;

    /// <summary>
    /// Whether the channel is closed.
    /// </summary>
    private volatile bool _closed;

    /// <inheritdoc />
    public string Name { get; }

    /// <summary>
    /// Create the channel and bind it to the given port.
    /// </summary>
    /// <param name="port">The port to listen on.</param>
    public UdpServerChannel(int port) {
        Name = $"UDP:{port}";

        _socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        _socket.Bind(new IPEndPoint(IPAddress.Any, port));
    }

    /// <inheritdoc />
    public int Receive(byte[] buffer, out PeerId peer, CancellationToken cancellationToken) {
        peer = null;
        if (_closed) {
            return ServerChannelResult.ChannelClosed;
        }

        EndPoint endPoint = new IPEndPoint(IPAddress.Any, 0);
        int numReceived;
        try {
            numReceived = _socket.ReceiveFrom(buffer, SocketFlags.None, ref endPoint);
        } catch (SocketException e) when (e.SocketErrorCode == SocketError.Interrupted) {
            // SocketError Interrupted happens when the socket is closed during the receive call
            return ServerChannelResult.ChannelClosed;
        } catch (SocketException e) {
            if (_closed) {
                return ServerChannelResult.ChannelClosed;
            }

            Logger.Error(
                $"UDP Socket exception, ErrorCode: {e.ErrorCode}, Socket ErrorCode: {e.SocketErrorCode}, Exception:\n{e}");
            return 0;
        } catch (System.ObjectDisposedException) {
            return ServerChannelResult.ChannelClosed;
        }

        peer = PeerId.FromIp((IPEndPoint) endPoint);
        return numReceived;
    }

    /// <inheritdoc />
    public void Send(PeerId peer, byte[] buffer, int offset, int length) {
        if (_closed || peer?.IPEndPoint == null) {
            return;
        }

        try {
            _socket.SendTo(buffer, offset, length, SocketFlags.None, peer.IPEndPoint);
        } catch (SocketException e) {
            Logger.Error($"UDP send to {peer} failed: {e.SocketErrorCode}");
        } catch (System.ObjectDisposedException) {
            // Socket was closed concurrently, ignore
        }
    }

    /// <inheritdoc />
    public void DisconnectPeer(PeerId peer) {
        // Nothing to clean up for connectionless UDP
    }

    /// <inheritdoc />
    public void Close() {
        _closed = true;
        _socket.Close();
    }
}
