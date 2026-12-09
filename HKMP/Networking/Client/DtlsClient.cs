// Modified 2026-12 in the HKMP Steam P2P fork (Steam P2P transport and co-op features). See FORK_CHANGES.md.
using System;
using System.IO;
using System.Net.Sockets;
using System.Threading;
using Hkmp.Logging;
using Org.BouncyCastle.Tls;
using Org.BouncyCastle.Tls.Crypto.Impl.BC;

namespace Hkmp.Networking.Client;

/// <summary>
/// DTLS implementation for a client-side peer for networking.
/// </summary>
internal class DtlsClient {
    /// <summary>
    /// The maximum packet size for sending and receiving DTLS packets.
    /// </summary>
    public const int MaxPacketSize = 1400;

    /// <summary>
    /// The maximum time the DTLS handshake can take in milliseconds before timing out.
    /// </summary>
    public const int DtlsHandshakeTimeoutMillis = 5000;

    /// <summary>
    /// The TLS client for communicating supported cipher suites and handling certificates.
    /// </summary>
    private ClientTlsClient _tlsClient;
    /// <summary>
    /// The client datagram transport that provides networking to the DTLS client (UDP or Steam P2P).
    /// </summary>
    private ClientDatagramTransport _clientDatagramTransport;

    /// <summary>
    /// Token source for cancellation tokens for the receive task.
    /// </summary>
    private CancellationTokenSource _receiveTaskTokenSource;

    /// <summary>
    /// DTLS transport instance from establishing a connection to a server.
    /// </summary>
    public DtlsTransport DtlsTransport { get; private set; }
    
    /// <summary>
    /// Event that is called when data is received from the server. 
    /// </summary>
    public event Action<byte[], int> DataReceivedEvent;

    /// <summary>
    /// Try to establish a connection to a server over the given datagram transport.
    /// </summary>
    /// <param name="transport">The (not yet opened) datagram transport to connect over.</param>
    /// <exception cref="SocketException">Thrown when the underlying socket fails to connect to the server.</exception>
    /// <exception cref="IOException">Thrown when the DTLS protocol fails to connect to the server.</exception>
    public void Connect(ClientDatagramTransport transport) {
        if (_tlsClient != null ||
            _clientDatagramTransport != null || 
            DtlsTransport != null ||
            _receiveTaskTokenSource != null
        ) {
            Disconnect();
        }

        _clientDatagramTransport = transport;

        try {
            transport.Open();
        } catch (Exception e) when (e is SocketException or IOException) {
            Disconnect();
            throw;
        }
        
        var clientProtocol = new DtlsClientProtocol();
        _tlsClient = new ClientTlsClient(new BcTlsCrypto()) {
            HandshakeTimeoutMillis = transport.HandshakeTimeoutMillis
        };
        
        // Create the token source, because we need the token for the receive loop
        _receiveTaskTokenSource = new CancellationTokenSource();
        var cancellationToken = _receiveTaskTokenSource.Token;
        
        // Start the network receive loop, since during the DTLS connection, it needs to receive data
        new Thread(() => NetworkReceiveLoop(transport, cancellationToken)).Start();

        try {
            DtlsTransport = clientProtocol.Connect(_tlsClient, transport);
        } catch (TlsTimeoutException) {
            Disconnect();
            throw;
        } catch (IOException e) {
            Logger.Error($"IO exception when connecting DTLS client:\n{e}");
            Disconnect();
            throw;
        }
        
        Logger.Debug($"Successfully connected DTLS client to: {transport.Description}");

        new Thread(() => DtlsReceiveLoop(cancellationToken)).Start();
    }

    /// <summary>
    /// Disconnect the DTLS client from the server. This will cancel, dispose, or close all internal objects to
    /// clean up potential previous connection attempts.
    /// </summary>
    public void Disconnect() {
        _receiveTaskTokenSource?.Cancel();
        _receiveTaskTokenSource?.Dispose();
        _receiveTaskTokenSource = null;
        
        DtlsTransport?.Close();
        DtlsTransport = null;

        var transport = _clientDatagramTransport;
        _clientDatagramTransport = null;
        if (transport != null) {
            try {
                transport.Shutdown();
            } catch (Exception e) {
                Logger.Error($"Exception while shutting down datagram transport:\n{e}");
            }

            transport.Dispose();
        }
        
        _tlsClient?.Cancel();
        _tlsClient = null;
    }

    /// <summary>
    /// Continuously tries to receive data from the network until cancellation is requested.
    /// </summary>
    /// <param name="transport">The transport to receive from.</param>
    /// <param name="cancellationToken">The cancellation token to cancel the loop.</param>
    private void NetworkReceiveLoop(ClientDatagramTransport transport, CancellationToken cancellationToken) {
        while (!cancellationToken.IsCancellationRequested) {
            var buffer = new byte[MaxPacketSize];

            int numReceived;
            try {
                numReceived = transport.ReceiveFromNetwork(buffer, cancellationToken);
            } catch (Exception e) {
                Logger.Error($"Exception while receiving from {transport.Description}:\n{e}");
                continue;
            }

            if (numReceived == ClientDatagramTransport.TransportClosed) {
                break;
            }

            if (cancellationToken.IsCancellationRequested) {
                Logger.Debug("Cancellation requested");
                break;
            }

            if (numReceived == 0) {
                continue;
            }

            try {
                transport.ReceivedDataCollection.Add(new UdpDatagramTransport.ReceivedData {
                    Buffer = buffer,
                    Length = numReceived
                }, cancellationToken);
            } catch (OperationCanceledException) {
                Logger.Debug("OperationCanceledException");
                break;
            } catch (ObjectDisposedException) {
                break;
            }
        }
        
        Logger.Debug("Receive loop cancelled");
    }

    /// <summary>
    /// Continuously tries to receive data from the DTLS transport until cancellation is requested.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token to cancel the loop.</param>
    private void DtlsReceiveLoop(CancellationToken cancellationToken) {
        while (!cancellationToken.IsCancellationRequested && DtlsTransport != null) {
            var buffer = new byte[MaxPacketSize];
            var length = DtlsTransport.Receive(buffer, 0, buffer.Length, 5);
            if (length >= 0) {
                DataReceivedEvent?.Invoke(buffer, length);
            }
        }
    }
}
