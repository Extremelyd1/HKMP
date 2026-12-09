// Part of the HKMP Steam P2P fork (2026-12), licensed under LGPL-2.1 like HKMP. See FORK_CHANGES.md.
using System.Threading;

namespace Hkmp.Networking.Server;

/// <summary>
/// A raw datagram channel on which the DTLS server listens: a UDP socket or Steam P2P messages. The DTLS server
/// may listen on several channels at once (e.g. UDP for the local host client and Steam for remote friends).
/// </summary>
internal interface IServerChannel {
    /// <summary>
    /// Human-readable name of the channel for logging.
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Receive a single datagram. Blocks for a short time when no data is available.
    /// </summary>
    /// <param name="buffer">The buffer to store the datagram in. Its length is the maximum datagram size.</param>
    /// <param name="peer">The peer that sent the datagram.</param>
    /// <param name="cancellationToken">Token to cancel the wait.</param>
    /// <returns>The number of bytes received, 0 if no data was received, or <see cref="ServerChannelResult.ChannelClosed"/> if the
    /// channel was closed and the receive loop should stop.</returns>
    int Receive(byte[] buffer, out PeerId peer, CancellationToken cancellationToken);

    /// <summary>
    /// Send a datagram to the given peer.
    /// </summary>
    void Send(PeerId peer, byte[] buffer, int offset, int length);

    /// <summary>
    /// Release resources associated with the given peer (e.g. close a Steam session).
    /// </summary>
    void DisconnectPeer(PeerId peer);

    /// <summary>
    /// Close the channel. Subsequent calls to <see cref="Receive"/> return <see cref="ServerChannelResult.ChannelClosed"/>.
    /// </summary>
    void Close();
}

/// <summary>
/// Constants for <see cref="IServerChannel"/>.
/// </summary>
internal static class ServerChannelResult {
    /// <summary>
    /// Returned by <see cref="IServerChannel.Receive"/> when the channel is closed.
    /// </summary>
    public const int ChannelClosed = -1;
}
