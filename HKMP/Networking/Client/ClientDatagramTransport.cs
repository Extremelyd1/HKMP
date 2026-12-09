// Modified 2026-12 in the HKMP Steam P2P fork (Steam P2P transport and co-op features). See FORK_CHANGES.md.
using System.Threading;

namespace Hkmp.Networking.Client;

/// <summary>
/// Base class for client-side implementations of the DTLS DatagramTransport interface. Subclasses provide the raw
/// network (UDP socket or Steam P2P); received raw data is fed into the blocking collection by the DTLS client's
/// receive loop and read from there by DTLS.
/// </summary>
internal abstract class ClientDatagramTransport : UdpDatagramTransport {
    /// <summary>
    /// Returned by <see cref="ReceiveFromNetwork"/> when the transport is closed.
    /// </summary>
    public const int TransportClosed = -1;

    /// <summary>
    /// Human-readable description of the remote end for logging.
    /// </summary>
    public abstract string Description { get; }

    /// <summary>
    /// The maximum time the DTLS handshake may take over this transport, in milliseconds.
    /// </summary>
    public virtual int HandshakeTimeoutMillis => DtlsClient.DtlsHandshakeTimeoutMillis;

    /// <summary>
    /// Open the underlying network resources, before the DTLS handshake.
    /// </summary>
    /// <exception cref="System.Net.Sockets.SocketException">Thrown when the socket fails to connect.</exception>
    /// <exception cref="System.IO.IOException">Thrown when the transport cannot be opened.</exception>
    public abstract void Open();

    /// <summary>
    /// Receive a single raw datagram from the network. May block for a short time.
    /// </summary>
    /// <param name="buffer">The buffer to store the datagram in.</param>
    /// <param name="cancellationToken">Token to cancel the wait.</param>
    /// <returns>The number of bytes received, 0 if nothing was received, or <see cref="TransportClosed"/>.</returns>
    public abstract int ReceiveFromNetwork(byte[] buffer, CancellationToken cancellationToken);

    /// <summary>
    /// Release the underlying network resources.
    /// </summary>
    public abstract void Shutdown();

    /// <inheritdoc />
    public override int GetReceiveLimit() {
        return DtlsClient.MaxPacketSize;
    }

    /// <inheritdoc />
    public override int GetSendLimit() {
        return DtlsClient.MaxPacketSize;
    }
}
