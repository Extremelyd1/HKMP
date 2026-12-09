// Part of the HKMP Steam P2P fork (2026-12), licensed under LGPL-2.1 like HKMP. See FORK_CHANGES.md.
using System;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using Hkmp.Logging;

namespace Hkmp.Networking.Client;

/// <summary>
/// Client datagram transport that sends and receives data using a UDP socket directly. This is the original HKMP
/// transport.
/// </summary>
internal class UdpClientDatagramTransport : ClientDatagramTransport {
    /// <summary>
    /// The address of the server.
    /// </summary>
    private readonly string _address;

    /// <summary>
    /// The port of the server.
    /// </summary>
    private readonly int _port;

    /// <summary>
    /// The socket with which to send and over which to receive data.
    /// </summary>
    private Socket _socket;

    public UdpClientDatagramTransport(string address, int port) {
        _address = address;
        _port = port;
    }

    /// <inheritdoc />
    public override string Description => $"{_address}:{_port}";

    /// <inheritdoc />
    public override void Open() {
        _socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);

        try {
            _socket.Connect(_address, _port);
        } catch (SocketException e) {
            Logger.Error($"Socket exception when connecting UDP socket:\n{e}");
            throw;
        }
    }

    /// <inheritdoc />
    public override int ReceiveFromNetwork(byte[] buffer, CancellationToken cancellationToken) {
        var socket = _socket;
        if (socket == null) {
            return TransportClosed;
        }

        EndPoint endPoint = new IPEndPoint(IPAddress.Any, 0);
        try {
            return socket.ReceiveFrom(buffer, SocketFlags.None, ref endPoint);
        } catch (SocketException e) when (e.SocketErrorCode == SocketError.Interrupted) {
            // SocketError Interrupted happens when the socket is closed during the receive call
            // We close the socket when the client disconnects, thus this exception is expected
            Logger.Debug("SocketException with error code interrupted");
            return TransportClosed;
        } catch (SocketException e) {
            Logger.Error(
                $"UDP Socket exception, ErrorCode: {e.ErrorCode}, Socket ErrorCode: {e.SocketErrorCode}, Exception:\n{e}");
            return 0;
        } catch (ObjectDisposedException) {
            return TransportClosed;
        }
    }

    /// <inheritdoc />
    /// The implementation simply sends the data in the buffer over the network using the socket.
    public override void Send(byte[] buf, int off, int len) {
        _socket?.Send(buf, off, len, SocketFlags.None);
    }

    /// <inheritdoc />
    public override void Shutdown() {
        _socket?.Close();
        _socket = null;
    }
}
