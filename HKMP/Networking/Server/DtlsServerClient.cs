// Modified 2026-12 in the HKMP Steam P2P fork (Steam P2P transport and co-op features). See FORK_CHANGES.md.
using System.Threading;
using Org.BouncyCastle.Tls;

namespace Hkmp.Networking.Server;

/// <summary>
/// Data class containing the related object instances for a DTLS server client.
/// </summary>
internal class DtlsServerClient {
    /// <summary>
    /// The DTLS transport instance.
    /// </summary>
    public DtlsTransport DtlsTransport { get; init; }
    /// <summary>
    /// The server datagram transport.
    /// </summary>
    public ServerDatagramTransport DatagramTransport { get; init; }
    /// <summary>
    /// The identifier of the client (IP end-point or Steam ID).
    /// </summary>
    public PeerId Peer { get; init; }
    /// <summary>
    /// The channel (UDP or Steam) the client is connected over.
    /// </summary>
    public IServerChannel Channel { get; init; }

    /// <summary>
    /// The cancellation token source for the "receive loop".
    /// </summary>
    public CancellationTokenSource ReceiveLoopTokenSource { get; init; }
}
