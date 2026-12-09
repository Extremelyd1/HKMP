// Part of the HKMP Steam P2P fork (2026-12), licensed under LGPL-2.1 like HKMP. See FORK_CHANGES.md.
using System;
using System.Runtime.CompilerServices;
using Hkmp.Networking.Client;
using Hkmp.Networking.Server;

namespace Hkmp.Networking.Steam;

/// <summary>
/// Entry point for Steam P2P networking. This class intentionally does not reference any Steamworks types in its
/// signatures or bodies: all Steamworks calls go through non-inlined methods in other classes and are wrapped in
/// try/catch here. This way HKMP.dll keeps working in environments without Steamworks (e.g. the standalone server
/// or the GOG version of the game), where those calls fail with a load exception that is caught.
/// </summary>
internal static class SteamP2P {
    /// <summary>
    /// The Steam P2P channel the server receives on (client sends to it).
    /// </summary>
    public const int ServerChannel = 7;

    /// <summary>
    /// The Steam P2P channel the client receives on (server sends to it). Different from the server
    /// channel, so a client and a server in the same process never read each other's messages.
    /// </summary>
    public const int ClientChannel = 8;

    /// <summary>
    /// The Steam ID of the local user, or 0 if Steam was not initialized successfully.
    /// </summary>
    public static ulong LocalSteamId { get; private set; }

    /// <summary>
    /// The address other players can use to connect to this user ("steam:&lt;SteamID64&gt;"), or null.
    /// </summary>
    public static string LocalSteamAddress => LocalSteamId == 0 ? null : PeerId.SteamPrefix + LocalSteamId;

    /// <summary>
    /// Check whether Steam is available and allow P2P relaying.
    /// </summary>
    /// <param name="error">The reason Steam is not available, if it is not.</param>
    /// <returns>True if Steam P2P can be used, false otherwise.</returns>
    public static bool TryInitialize(out string error) {
        try {
            if (!SteamNative.Initialize(out var steamId, out error)) {
                return false;
            }

            LocalSteamId = steamId;
            return true;
        } catch (Exception e) {
            error = $"Steamworks unavailable ({e.GetType().Name}: {e.Message})";
            return false;
        }
    }

    /// <summary>
    /// Try to create a server channel that accepts connections over Steam P2P.
    /// </summary>
    /// <param name="channel">The created channel if successful.</param>
    /// <param name="error">The reason it failed, if it did.</param>
    /// <returns>True if the channel was created, false otherwise.</returns>
    public static bool TryCreateServerChannel(out IServerChannel channel, out string error) {
        channel = null;
        if (!TryInitialize(out error)) {
            return false;
        }

        try {
            channel = CreateServerChannel();
            return true;
        } catch (Exception e) {
            error = $"Could not create Steam server channel ({e.GetType().Name}: {e.Message})";
            return false;
        }
    }

    /// <summary>
    /// Try to create a client transport that connects to the given host over Steam P2P.
    /// </summary>
    /// <param name="hostSteamId">The Steam ID of the host.</param>
    /// <param name="transport">The created transport if successful.</param>
    /// <param name="error">The reason it failed, if it did.</param>
    /// <returns>True if the transport was created, false otherwise.</returns>
    public static bool TryCreateClientTransport(
        ulong hostSteamId,
        out ClientDatagramTransport transport,
        out string error
    ) {
        transport = null;
        if (!TryInitialize(out error)) {
            return false;
        }

        if (hostSteamId == LocalSteamId) {
            error = "Cannot connect to yourself over Steam, use 127.0.0.1 instead";
            return false;
        }

        try {
            transport = CreateClientTransport(hostSteamId);
            return true;
        } catch (Exception e) {
            error = $"Could not create Steam client transport ({e.GetType().Name}: {e.Message})";
            return false;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static IServerChannel CreateServerChannel() => new SteamServerChannel();

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static ClientDatagramTransport CreateClientTransport(ulong hostSteamId) =>
        new SteamClientDatagramTransport(hostSteamId);
}
